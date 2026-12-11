using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-home-unlock.py exercises production startup, win progression and daily state.
public static class PantryHomeUnlockChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Campaign = "Pantry.Campaign.CurrentLevel";
    private const string RankedCampaign = "Pantry.Campaign.HighestRankedLevel";
    private const string UnlockSeen = "Pantry.DailyUnlockSeen";
    private static int assertions;
    private static object Get(object target, string name) => target.GetType().GetField(name, Members)?.GetValue(target)
        ?? target.GetType().GetProperty(name, Members)?.GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Members).Invoke(target, args);
    private static void Require(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }

    public static void Run()
    {
        var intKeys = new[] { Campaign, RankedCampaign, "Pantry.Mechanics.CurrentLevel", UnlockSeen, "Pantry.DailyUnlockClaimPending", "Pantry.DailyBox", "Pantry.DailyAmount", "Pantry.Gold", "Pantry.Hearts", "Pantry.Booster.Introduction.1", "Pantry.Hearts.Initialized" };
        var stringKeys = new[] { "Pantry.DailyClaim", "Pantry.DailyShown", "Pantry.HeartDue", "Pantry.UnlimitedHeartsUntil" };
        var integers = intKeys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var strings = stringKeys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetString(k) : null);
        var host = new GameObject("Home unlock checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            PlayerPrefs.DeleteKey(UnlockSeen);
            PlayerPrefs.DeleteKey("Pantry.DailyUnlockClaimPending");
            PlayerPrefs.DeleteKey("Pantry.Booster.Introduction.1");
            PlayerPrefs.DeleteKey("Pantry.DailyClaim");
            PlayerPrefs.DeleteKey("Pantry.DailyShown");
            for (var level = 1; level <= 5; level++)
            {
                Fixture(game, level);
                Call(game, "StartSession");
                Require(!(bool)Get(game, "atHome") && (bool)Get(game, "attemptActive"), "Level " + level + " must start directly ingame");
                Call(game, "ReturnHome");
                Require(!(bool)Get(game, "atHome") && (int)Get(game, "hearts") == 5, "Locked Home must not open or charge an attempt");
                Call(game, "ShowDailyRewardIfDue");
                Require(!(bool)Get(game, "dailyOpen") && !PlayerPrefs.HasKey("Pantry.DailyShown"), "Daily opened or marked seen before unlock");
            }

            Fixture(game, 5);
            PlayerPrefs.DeleteKey(RankedCampaign);
            Call(game, "InitializeLeaderboard");
            Require(PlayerPrefs.GetInt(RankedCampaign) == 4, "Legacy saves must rank the last cleared level");
            Require(!(bool)Get(game, "HomeUnlocked"), "Entering level5 must not unlock Home");
            ClearBoardAndWin(game);
            Require(PlayerPrefs.GetInt(Campaign) == 6 && (bool)Get(game, "HomeUnlocked"), "Winning level5 must persist level6/Home unlock");
            Require(PlayerPrefs.GetInt(RankedCampaign) == 5, "Campaign win must rank the cleared level");
            var gold = PlayerPrefs.GetInt("Pantry.Gold");
            Set(game, "hearts", 0);
            Call(game, "BeginVictoryPresentation", Time.unscaledTime);
            Require(!(bool)Call(game, "TryShowDailyUnlockAfterVictory"), "Unlock popup interrupted coin flight");
            Set(game, "victoryCoinStartedAt", Time.unscaledTime - 3f);
            Require((bool)Call(game, "TryShowDailyUnlockAfterVictory"), "Win5 did not automatically open unlock popup after coins");
            Require(!(bool)Get(game, "atHome") && (bool)Get(game, "DailyUnlockOpen"), "Win5 unlock popup must stay on ingame even without hearts");
            Require((int)Get(game, "level") == 5, "Unlock flow skipped directly into level6");
            Call(game, "ShowDailyRewardIfDue");
            Require(!(bool)Get(game, "dailyOpen") && !PlayerPrefs.HasKey("Pantry.DailyShown"), "Daily reward covered unlock introduction");
            Call(game, "ResumeFromHome");
            Require(!(bool)Get(game, "atHome") && (bool)Get(game, "DailyUnlockOpen"), "Play bypassed ingame unlock introduction");
            Require(!(bool)Call(game, "ClaimDailyGift", 0), "Gift claim bypassed Go To");
            var beforeGoTo = host.AddComponent<PantryGameplay>();
            Fixture(beforeGoTo, 6); Call(beforeGoTo, "StartSession");
            Require(!(bool)Get(beforeGoTo, "atHome") && (bool)Get(beforeGoTo, "DailyUnlockOpen"),
                "Restart before Go To must retain unlock popup on ingame");
            Call(beforeGoTo, "TryOpenBoosterIntroduction");
            Require(Get(beforeGoTo, "boosterIntroduction").ToString() == "None", "Booster covered ingame daily unlock popup");
            Call(game, "CompleteDailyUnlock");
            Require(PlayerPrefs.GetInt(UnlockSeen) == 1 && !(bool)Get(game, "DailyUnlockOpen") && (bool)Get(game, "atHome"),
                "Go To must persist unlock and only then switch to Home");
            Require(PlayerPrefs.GetInt("Pantry.Gold") == gold && !PlayerPrefs.HasKey("Pantry.DailyClaim"), "Unlock introduction claimed a gift automatically");
            Call(game, "ShowDailyRewardIfDue");
            Require((bool)Get(game, "dailyOpen") && PlayerPrefs.HasKey("Pantry.DailyShown") && (bool)Get(game, "DailyClaimRequired"), "Go To must open mandatory daily gift");
            Set(game, "dailyOpen", false);
            Call(game, "ShowDailyRewardIfDue");
            Require((bool)Get(game, "dailyOpen"), "Mandatory gift allowed dismissal before claim");
            Call(game, "ResumeFromHome");
            Require((bool)Get(game, "atHome") && (int)Get(game, "level") == 5, "Play bypassed mandatory gift claim");
            Call(game, "ContinueAfterVictory");
            Require((bool)Get(game, "atHome") && (int)Get(game, "level") == 5, "Next Level bypassed mandatory gift claim");
            var interrupted = host.AddComponent<PantryGameplay>();
            Fixture(interrupted, 6); Call(interrupted, "StartSession");
            Call(interrupted, "ShowDailyRewardIfDue");
            Require(!(bool)Get(interrupted, "DailyUnlockOpen") && (bool)Get(interrupted, "dailyOpen") &&
                (bool)Get(interrupted, "DailyClaimRequired"), "Restart forgot mandatory gift step after Go To");
            Require(!(bool)Call(interrupted, "ClaimDailyGift", -1) && !(bool)Call(interrupted, "ClaimDailyGift", 9), "Invalid gift selection was accepted");
            Require((bool)Call(interrupted, "ClaimDailyGift", 2), "Gift click failed to claim reward");
            var amount = PlayerPrefs.GetInt("Pantry.DailyAmount");
            Require(amount >= 100 && amount <= 200 && PlayerPrefs.GetInt("Pantry.Gold") == gold + amount &&
                PlayerPrefs.GetInt("Pantry.DailyBox") == 2, "Gift did not award/persist selected reward exactly once");
            Require(!(bool)Get(interrupted, "DailyClaimRequired") && PlayerPrefs.GetInt("Pantry.DailyUnlockClaimPending") == 0, "Claim did not release forced flow");
            Require((bool)Get(interrupted, "DailyGoldFlightActive") && (int)Call(interrupted, "DailyPendingGold", 0f) == amount,
                "Daily counter credited before gift opened and coins arrived");
            var launch = .56f + .30f + .18f;
            Require((int)Call(interrupted, "DailyPendingGold", launch + .64f) == amount,
                "Daily gold credited before first coin landed");
            var pendingHalf = (int)Call(interrupted, "DailyPendingGold", launch + .80f);
            Require(pendingHalf > 0 && pendingHalf < amount, "Daily gold counter did not advance with arriving coins");
            Require((int)Call(interrupted, "DailyPendingGold", 3f) == 0, "Daily flight did not finish at full saved balance");
            var bounds = (Rect)Call(interrupted, "DailyGiftBounds", 2);
            Require(Mathf.Approximately(bounds.center.x, 311.5f), "Daily coin flight uses wrong selected gift origin");
            Require(!(bool)Call(interrupted, "ClaimDailyGift", 3) && PlayerPrefs.GetInt("Pantry.Gold") == gold + amount &&
                (int)Get(interrupted, "dailyCoinBox") == 2, "Repeated click duplicated gift reward or restarted animation");
            Set(interrupted, "dailyGiftOpenedAt", Time.unscaledTimeAsDouble - 3);
            Require(!(bool)Get(interrupted, "DailyGoldFlightActive"), "Daily animation did not finish");
            Set(game, "dailyOpen", false); Call(game, "ShowDailyRewardIfDue");
            Require(!(bool)Get(game, "dailyOpen"), "Gift reopened after completed first claim");
            Set(game, "hearts", 5);
            Call(game, "ResumeFromHome");
            Require(!(bool)Get(game, "atHome") && (int)Get(game, "level") == 6, "Home Play must enter level6 after win5");
            Call(game, "TryOpenBoosterIntroduction");
            Require(Get(game, "boosterIntroduction").ToString() == "AddSlot", "Level6 must retain Add Slot introduction");

            var restarted = host.AddComponent<PantryGameplay>();
            Fixture(restarted, 6);
            Call(restarted, "StartSession");
            Require((bool)Get(restarted, "atHome") && !(bool)Get(restarted, "DailyUnlockOpen"), "Restart forgot unlocked Home or repeated unlock popup");
            Call(restarted, "ShowDailyRewardIfDue");
            Require(!(bool)Get(restarted, "dailyOpen"), "Restart repeated today's automatic daily popup");
            PlayerPrefs.SetString("Pantry.DailyShown", "20000101");
            PlayerPrefs.SetString("Pantry.DailyClaim", "20000101");
            Call(restarted, "ShowDailyRewardIfDue");
            Require((bool)Get(restarted, "dailyOpen"), "Daily reward did not reopen on a new day");

            Fixture(game, 1);
            Set(game, "hearts", 0);
            Set(game, "nextHeartAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1800);
            Call(game, "StartSession");
            Require(!(bool)Get(game, "waitingForEntryHeart") && !(bool)Get(game, "heartShopOpen") &&
                (bool)Get(game, "attemptActive"), "Locked hearts must allow empty-heart startup directly ingame");
            var version = (int)Get(game, "resultVersion");
            Set(game, "waitingForEntryHeart", true); Set(game, "restartAfterEntryHeart", true);
            Require((bool)Call(game, "ResumeAfterEntryHeart"), "Locked hearts blocked replay");
            Require((int)Get(game, "resultVersion") > version && !(bool)Get(game, "restartAfterEntryHeart"),
                "Free replay failed to restart before Home unlock");

            Fixture(game, 1);
            Set(game, "practice", true); Call(game, "OpenLevel", 5);
            ClearBoardAndWin(game);
            Require(!(bool)Get(game, "HomeUnlocked") && PlayerPrefs.GetInt(Campaign) == 1, "Practice win unlocked campaign Home");
            Require(PlayerPrefs.GetInt(RankedCampaign) == 5, "Practice must not increase Campaign rank");
            Fixture(game, 6);
            Call(game, "OpenLevel", 8);
            ClearBoardAndWin(game);
            Require(PlayerPrefs.GetInt(RankedCampaign) == 5, "A test jump over unfinished levels must not increase Campaign rank");
            Call(game, "InitializeLeaderboard");
            Require(PlayerPrefs.GetInt(RankedCampaign) == 5, "Reload must preserve ranked progress after a test jump");
            Debug.Log("HOME_UNLOCK_CHECK PASS: " + assertions + " assertions; direct startup1-5, win5 unlock, persistence, forced Go To/claim, daily sequencing, hearts and practice.");
        }
        catch (Exception error) { code = 1; Debug.LogError("HOME_UNLOCK_CHECK FAIL: " + error); }
        finally
        {
            foreach (var item in integers) if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            foreach (var item in strings) if (item.Value != null) PlayerPrefs.SetString(item.Key, item.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void Fixture(PantryGameplay game, int level)
    {
        PlayerPrefs.SetInt(Campaign, level);
        Set(game, "practice", false); Set(game, "atHome", false); Set(game, "attemptActive", false);
        Set(game, "hearts", 5); Set(game, "unlimitedHeartsUntil", 0L);
        Set(game, "heartShopOpen", false); Set(game, "dailyOpen", false); Set(game, "waitingForEntryHeart", false);
        Call(game, "OpenSavedLevel");
    }

    private static void ClearBoardAndWin(PantryGameplay game)
    {
        var board = (int[])Get(game, "board");
        for (var i = 0; i < board.Length; i++) board[i] = -1;
        ((IList)Get(game, "pixelCaves")).Clear(); ((IList)Get(game, "workerTrips")).Clear();
        Set(game, "remaining", 0); Call(game, "CheckLevelClear");
    }
}
