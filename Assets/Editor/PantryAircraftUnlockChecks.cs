using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-aircraft-unlock.py checks actual campaign completion and feature entry points.
public static class PantryAircraftUnlockChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    private static object Get(object target, string name) => target.GetType().GetField(name, Members)?.GetValue(target)
        ?? target.GetType().GetProperty(name, Members)?.GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Members).Invoke(target, args);
    private static void Check(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
    public static void Run()
    {
        var keys = new[] { "Pantry.Campaign.CurrentLevel", "Pantry.Mechanics.CurrentLevel", "Pantry.Gold", "Pantry.DailyUnlockSeen",
            "Pantry.DailyUnlockClaimPending", "Pantry.Aircraft.UnlockSeen", "Pantry.Aircraft.Owned.Swift" };
        var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var host = new GameObject("Aircraft unlock checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            PlayerPrefs.SetInt("Pantry.DailyUnlockSeen", 1);
            PlayerPrefs.SetInt("Pantry.DailyUnlockClaimPending", 0);
            PlayerPrefs.DeleteKey("Pantry.Aircraft.UnlockSeen");
            PlayerPrefs.DeleteKey("Pantry.Aircraft.Owned.Swift");
            PlayerPrefs.SetInt("Pantry.Gold", 1000);
            foreach (var progress in new[] { 1, 6, 14, 15 })
            {
                PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", progress);
                Check(!(bool)Get(game, "AircraftUnlocked"), "Aircraft unlocked before winning15");
                Check(!(bool)Call(game, "OpenAircraftGallery"), "Locked aircraft gallery opened");
                Call(game, "BuyAircraft", 1); Call(game, "UnlockAircraft", 1);
                Check(PlayerPrefs.GetInt("Pantry.Gold") == 1000 && !PlayerPrefs.HasKey("Pantry.Aircraft.Owned.Swift"),
                    "Locked aircraft could be purchased or granted");
            }
            Call(game, "OpenLevel", 15); Set(game, "atHome", false);
            Check(!(bool)Get(game, "AircraftUnlocked"), "Entering15 unlocked aircraft before winning");
            ClearAndWin(game);
            Check(PlayerPrefs.GetInt("Pantry.Campaign.CurrentLevel") == 16 && (bool)Get(game, "AircraftUnlocked"),
                "Actual win15 did not unlock aircraft at saved16");
            Call(game, "BeginVictoryPresentation", Time.unscaledTime);
            Check(!(bool)Call(game, "TryShowAircraftUnlockAfterVictory"), "Aircraft popup interrupted coin animation");
            Set(game, "victoryCoinStartedAt", Time.unscaledTime - 3f);
            Check((bool)Call(game, "TryShowAircraftUnlockAfterVictory") && (bool)Get(game, "AircraftUnlockOpen") && !(bool)Get(game, "atHome"),
                "Aircraft unlock popup did not open on ingame after coins");
            Check(!(bool)Call(game, "OpenAircraftGallery"), "Gallery skipped required unlock popup");
            Call(game, "ResumeFromHome");
            Check((bool)Get(game, "AircraftUnlockOpen") && !(bool)Get(game, "atHome"), "Play skipped aircraft unlock popup");
            var restart = host.AddComponent<PantryGameplay>();
            Call(restart, "OpenSavedLevel"); Call(restart, "StartSession");
            Check((bool)Get(restart, "AircraftUnlockOpen") && !(bool)Get(restart, "atHome"), "Restart forgot pending ingame aircraft unlock popup");
            var gold = PlayerPrefs.GetInt("Pantry.Gold");
            Call(game, "CompleteAircraftUnlock");
            Check(PlayerPrefs.GetInt("Pantry.Aircraft.UnlockSeen") == 1 && !(bool)Get(game, "AircraftUnlockOpen") &&
                (bool)Get(game, "atHome") && (bool)Get(game, "aircraftGalleryOpen"), "Go To did not persist unlock and open Home aircraft gallery");
            Check(PlayerPrefs.GetInt("Pantry.Gold") == gold, "Opening aircraft gallery spent coins");
            Call(game, "BuyAircraft", 1);
            Check(PlayerPrefs.GetInt("Pantry.Gold") == gold - 500 && PlayerPrefs.GetInt("Pantry.Aircraft.Owned.Swift") == 1,
                "Unlocked aircraft purchase did not work");
            Call(game, "BuyAircraft", 1);
            Check(PlayerPrefs.GetInt("Pantry.Gold") == gold - 500, "Duplicate purchase charged again");
            var acknowledged = host.AddComponent<PantryGameplay>();
            Call(acknowledged, "OpenSavedLevel"); Call(acknowledged, "StartSession");
            Check((bool)Get(acknowledged, "atHome") && !(bool)Get(acknowledged, "AircraftUnlockOpen"), "Acknowledged aircraft popup replayed on restart");
            PlayerPrefs.DeleteKey("Pantry.Aircraft.UnlockSeen");
            Check(!(bool)Call(acknowledged, "OpenAircraftGallery") && (bool)Get(acknowledged, "AircraftUnlockOpen") &&
                !(bool)Get(acknowledged, "atHome"), "Opening gallery bypassed an unseen aircraft introduction");
            Call(acknowledged, "CompleteAircraftUnlock");
            PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 1);
            Set(acknowledged, "practice", true); Call(acknowledged, "OpenLevel", 15); ClearAndWin(acknowledged);
            Check(!(bool)Get(acknowledged, "AircraftUnlocked"), "Practice completion unlocked aircraft");
            Debug.Log("AIRCRAFT_UNLOCK_CHECK PASS: " + assertions + " assertions; win15 gate, locked purchases, ingame unlock, Go To, persistence and practice.");
        }
        catch (Exception error) { code = 1; Debug.LogError("AIRCRAFT_UNLOCK_CHECK FAIL: " + error); }
        finally
        {
            foreach (var item in saved) if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }
    private static void ClearAndWin(PantryGameplay game)
    {
        var board = (int[])Get(game, "board"); for (var i = 0; i < board.Length; i++) board[i] = -1;
        ((IList)Get(game, "pixelCaves")).Clear(); ((IList)Get(game, "workerTrips")).Clear();
        Set(game, "remaining", 0); Call(game, "CheckLevelClear");
    }
}
