using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-victory.py verifies persisted rewards and the real animation state machine.
public static class PantryVictoryChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    private static object Get(object game, string name) => game.GetType().GetField(name, Members)?.GetValue(game)
        ?? game.GetType().GetProperty(name, Members)?.GetValue(game);
    private static void Set(object game, string name, object value) => game.GetType().GetField(name, Members).SetValue(game, value);
    private static object Call(object game, string name, params object[] args) => game.GetType().GetMethod(name, Members).Invoke(game, args);
    private static void Check(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
    public static void Run()
    {
        var keys = new[] { "Pantry.Gold", "Pantry.Campaign.CurrentLevel", "Pantry.DailyUnlockSeen" };
        var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var host = new GameObject("Victory checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            PlayerPrefs.SetInt("Pantry.Gold", 100); PlayerPrefs.SetInt(keys[1], 1); PlayerPrefs.SetInt(keys[2], 1);
            Call(game, "OpenLevel", 30); Set(game, "atHome", false); Set(game, "levelCleared", true);
            var reference = ((Color32[])Get(game, "previewPixels")).ToArray();
            var board = (int[])Get(game, "board"); for (var i = 0; i < board.Length; i++) board[i] = -1;
            Call(game, "AwardWin");
            Check(PlayerPrefs.GetInt(keys[0]) == 140, "Win reward must persist before animation, including if app closes");
            Call(game, "BeginVictoryPresentation", 100f);
            Check(!(bool)Call(game, "VictoryButtonsReady", 100f), "Buttons appeared before coins flew");
            Check((int)Call(game, "VictoryDisplayedGold", 100f) == 100, "Top counter credited before coins arrived");
            Check((int)Call(game, "VictoryCoinsArrived", 101.2f) == 0, "Coin arrived before its flight completed");
            Check((int)Call(game, "VictoryCoinsArrived", 101.45f) == 5, "Coin flights must be staggered");
            Check((int)Call(game, "VictoryDisplayedGold", 101.45f) == 120, "Gold counter must increment with arriving coins");
            Check(!(bool)Call(game, "VictoryButtonsReady", 101.45f), "Buttons appeared before last coin arrived");
            Check((int)Call(game, "VictoryCoinsArrived", 102f) == 10 && (int)Call(game, "VictoryDisplayedGold", 102f) == 140, "All ten coins must finish at exact persisted balance");
            Check((bool)Call(game, "VictoryButtonsReady", 102f), "Buttons did not unlock after flight");
            var coinEnd = (float)Get(game, "VictoryCoinEnd");
            Check((float)Call(game, "VictoryButtonProgress", 0, coinEnd) == 0 &&
                (float)Call(game, "VictoryButtonProgress", 1, coinEnd) == 0, "Buttons appeared before reveal started");
            Check((float)Call(game, "VictoryButtonProgress", 0, coinEnd + .11f) > 0 &&
                (float)Call(game, "VictoryButtonProgress", 1, coinEnd + .11f) == 0, "x3 coin button did not appear first");
            Check((float)Call(game, "VictoryButtonProgress", 0, coinEnd + .23f) == 1 &&
                (float)Call(game, "VictoryButtonProgress", 1, coinEnd + .23f) == 0, "Next Level appeared before first button finished");
            Check(!(bool)Call(game, "VictoryNextButtonReady", coinEnd + .35f) &&
                (bool)Call(game, "VictoryNextButtonReady", coinEnd + .47f), "Next Level was clickable during its reveal animation");
            Check((float)Call(game, "VictoryPanelBottom", 102f) == (float)Call(game, "VictoryPanelBottom", 100f), "Popup frame changed size after coins");
            Check(reference.Any(c => c.a > 0) && reference.SequenceEqual((Color32[])Get(game, "previewPixels")), "Win popup lost full reference picture after clearing the board");
            Call(game, "BeginVictoryPresentation", 200f); Call(game, "AwardWin");
            Check((float)Get(game, "victoryCoinStartedAt") == 100f && PlayerPrefs.GetInt(keys[0]) == 140, "Repaint restarted animation or granted duplicate gold");
            Call(game, "ContinueAfterVictory");
            Check((int)Get(game, "level") == 30, "Next Level skipped unfinished coin animation");
            var version = (int)Get(game, "resultVersion");
            Call(game, "AwardWinAdBonus", version);
            Check(PlayerPrefs.GetInt(keys[0]) == 220 && (int)Get(game, "victoryCoinAmount") == 80, "Ad bonus must award and animate only extra80 gold");
            var now = Time.unscaledTime;
            Check((int)Call(game, "VictoryDisplayedGold", now) == 140 && !(bool)Call(game, "VictoryButtonsReady", now), "Bonus animation must withhold only pending bonus from display");
            Call(game, "AwardWinAdBonus", version);
            Check(PlayerPrefs.GetInt(keys[0]) == 220, "Repeated ad callback duplicated reward");
            Check((int)Call(game, "VictoryDisplayedGold", now + 2f) == 220 && (bool)Call(game, "VictoryButtonsReady", now + 2f), "Bonus animation did not finish at full balance");
            Set(game, "victoryCoinStartedAt", now - 10f);
            Call(game, "ContinueAfterVictory");
            Check((int)Get(game, "level") == 31 && !(bool)Get(game, "victoryPresentationStarted"), "Next Level did not advance/reset presentation after coins");
            Call(game, "AwardWinAdBonus", version);
            Check(PlayerPrefs.GetInt(keys[0]) == 220, "Stale ad callback changed next level economy");
            Set(game, "practice", true); Call(game, "OpenLevel", 1); Set(game, "levelCleared", true);
            Call(game, "AwardWin"); Call(game, "BeginVictoryPresentation", 10f);
            Check((bool)Call(game, "VictoryButtonsReady", 10f) && PlayerPrefs.GetInt(keys[0]) == 220, "Practice should not wait for nonexistent coin reward");
            Debug.Log("VICTORY_CHECK PASS: " + assertions + " assertions; ten coin flights, displayed gold, staggered button animation, fixed frame, reference, rewards and navigation.");
        }
        catch (Exception error) { code = 1; Debug.LogError("VICTORY_CHECK FAIL: " + error); }
        finally
        {
            foreach (var item in saved) if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }
}
