using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-hearts.py runs the production heart economy in an isolated project.
public static class PantryHeartChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Campaign = "Pantry.Campaign.CurrentLevel";
    private const string Initialized = "Pantry.Hearts.Initialized";
    private static int assertions;
    private static object Get(object target, string name) => target.GetType().GetField(name, Members)?.GetValue(target)
        ?? target.GetType().GetProperty(name, Members)?.GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
    private static object Call(object target, string name, params object[] args)
    {
        try { return target.GetType().GetMethod(name, Members).Invoke(target, args); }
        catch (TargetInvocationException error) { throw new Exception(name + " failed", error.InnerException); }
    }
    private static void Require(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }

    public static void Run()
    {
        var intKeys = new[] { Campaign, "Pantry.Mechanics.CurrentLevel", "Pantry.Gold", "Pantry.Hearts", Initialized, "Pantry.DailyUnlockSeen" };
        var stringKeys = new[] { "Pantry.HeartDue", "Pantry.UnlimitedHeartsUntil" };
        var integers = intKeys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var strings = stringKeys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetString(k) : null);
        var host = new GameObject("Heart unlock checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); var code = 0;
        try
        {
            LockedLevelsHaveUnlimitedAttempts(game);
            FirstUnlockAndRestart(game);
            ChargesAndRecovery(game);
            ConfirmReplayAndHome(game);
            Debug.Log("HEART_CHECK PASS: " + assertions + " assertions; free levels 1-10, heart recovery, and Replay/Home confirmations.");
        }
        catch (Exception error) { code = 1; Debug.LogError("HEART_CHECK FAIL: " + error); }
        finally
        {
            foreach (var item in integers) if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            foreach (var item in strings) if (item.Value != null) PlayerPrefs.SetString(item.Key, item.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void LockedLevelsHaveUnlimitedAttempts(PantryGameplay game)
    {
        PlayerPrefs.DeleteKey(Initialized);
        PlayerPrefs.SetInt("Pantry.Gold", 1000);
        for (var level = 1; level <= 10; level++)
        {
            PlayerPrefs.SetInt(Campaign, level);
            PlayerPrefs.SetInt("Pantry.Hearts", 0);
            PlayerPrefs.SetString("Pantry.HeartDue", "1");
            Set(game, "practice", false); Set(game, "atHome", false); Set(game, "heartShopOpen", false);
            Call(game, "LoadHearts"); Call(game, "OpenSavedLevel"); Call(game, "StartSession");
            Require(!(bool)Get(game, "HeartsUnlocked") && (bool)Get(game, "attemptActive"), "Level" + level + " blocked direct start with zero hearts");
            Require(!(bool)Get(game, "waitingForEntryHeart") && !(bool)Get(game, "heartShopOpen"), "Locked hearts opened entry shop");
            Require((int)Get(game, "hearts") == 0 && (long)Get(game, "nextHeartAt") == 0, "Locked hearts restored or ran recovery timer");
            Require(!PlayerPrefs.HasKey(Initialized) && PlayerPrefs.GetString("Pantry.HeartDue") == "1", "Locked heart system wrote initialization/recovery preferences");
            Require((bool)Call(game, "RequireHeart"), "Locked heart system denied gameplay");
            for (var attempt = 0; attempt < 8; attempt++)
            {
                Set(game, "lost", true); Set(game, "attemptCharged", false);
                Call(game, "ChargeAttempt");
                Require((int)Get(game, "hearts") == 0 && (bool)Call(game, "RequireHeart"), "Empty hearts prevented repeated loss/replay before Home unlock");
                Call(game, "Restart");
            }
            Set(game, "hearts", 3); Set(game, "attemptCharged", false);
            Call(game, "ChargeAttempt");
            Require((int)Get(game, "hearts") == 3 && !(bool)Get(game, "attemptCharged"), "Locked system spent a stored heart");
            Call(game, "OpenHeartShop");
            Call(game, "DrawHeartCounter", new Rect(0, 0, 100, 40), true);
            Call(game, "DrawHeartShop"); // Must return before touching GUI outside OnGUI.
            Require(!(bool)Get(game, "heartShopOpen") && (string)Call(game, "HeartRefillTime") == string.Empty, "Locked heart UI or timer remained available");
            Call(game, "AddHeart", 100);
            Require((int)Get(game, "hearts") == 3 && PlayerPrefs.GetInt("Pantry.Gold") == 1000, "Hidden heart shop accepted a purchase");
        }
    }

    private static void FirstUnlockAndRestart(PantryGameplay game)
    {
        PlayerPrefs.SetInt(Campaign, 11);
        PlayerPrefs.DeleteKey(Initialized);
        PlayerPrefs.SetInt("Pantry.Hearts", 0);
        PlayerPrefs.SetString("Pantry.HeartDue", "1");
        PlayerPrefs.SetString("Pantry.UnlimitedHeartsUntil", "0");
        Call(game, "LoadHearts");
        Require((bool)Get(game, "HeartsUnlocked") && (int)Get(game, "hearts") == 5, "First Home unlock did not initialize five full hearts");
        Require(PlayerPrefs.GetInt(Initialized) == 1 && PlayerPrefs.GetInt("Pantry.Hearts") == 5 &&
            PlayerPrefs.GetString("Pantry.HeartDue") == "0", "Heart unlock initialization was not persisted");
        Set(game, "attemptActive", true); Set(game, "attemptCharged", false); Set(game, "levelCleared", false);
        Call(game, "ChargeAttempt");
        Require((int)Get(game, "hearts") == 4, "First unlocked loss did not cost one heart");
        var due = (long)Get(game, "nextHeartAt");
        Require(due > DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "First spent heart did not start recovery timer");
        Call(game, "ChargeAttempt");
        Require((int)Get(game, "hearts") == 4 && (long)Get(game, "nextHeartAt") == due, "Same attempt was charged twice");
        Call(game, "LoadHearts"); Call(game, "RefreshHearts", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Require((int)Get(game, "hearts") == 4, "Reload repeated initial five-heart refill");
        var restarted = game.gameObject.AddComponent<PantryGameplay>();
        Call(restarted, "LoadHearts");
        Require((int)Get(restarted, "hearts") == 4 && (long)Get(restarted, "nextHeartAt") == due, "New session refilled hearts or reset recovery timer");
    }

    private static void ChargesAndRecovery(PantryGameplay game)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Set(game, "hearts", 0); Set(game, "nextHeartAt", now + 1800); Set(game, "heartShopOpen", false);
        Require(!(bool)Call(game, "RequireHeart") && (bool)Get(game, "heartShopOpen"), "Unlocked zero-heart system must require refill");
        Set(game, "heartShopOpen", false);
        Call(game, "RefreshHearts", now + 1800);
        Require((int)Get(game, "hearts") == 1 && (long)Get(game, "nextHeartAt") == now + 3600, "Recovery did not restore exactly one heart");
        Call(game, "RefreshHearts", now + 1800);
        Require((int)Get(game, "hearts") == 1, "Repeated refresh duplicated recovery");
        Call(game, "RefreshHearts", now + 1800 * 8);
        Require((int)Get(game, "hearts") == 5 && (long)Get(game, "nextHeartAt") == 0, "Offline recovery exceeded cap or retained timer at full hearts");
        Set(game, "attemptCharged", false); Set(game, "levelCleared", true);
        Call(game, "ChargeAttempt");
        Require((int)Get(game, "hearts") == 5, "Successful level spent a heart");
        Set(game, "levelCleared", false); Set(game, "unlimitedHeartsUntil", now + 3600);
        Call(game, "ChargeAttempt");
        Require((int)Get(game, "hearts") == 5, "Unlimited hearts lost a heart");
        Set(game, "unlimitedHeartsUntil", 0L); Set(game, "attemptCharged", false); Set(game, "attemptActive", false);
        Call(game, "ChargeAttempt");
        Require((int)Get(game, "hearts") == 5, "Inactive attempt spent a heart");
    }

    private static void ConfirmReplayAndHome(PantryGameplay game)
    {
        PlayerPrefs.SetInt(Campaign, 12);
        PlayerPrefs.SetInt("Pantry.DailyUnlockSeen", 1);
        Set(game, "atHome", false);
        Set(game, "attemptActive", true);
        Call(game, "OpenSavedLevel");
        Call(game, "RequestReturnHome");
        Require((bool)Get(game, "atHome") && !(bool)Get(game, "AttemptExitOpen") && (int)Get(game, "hearts") == 5,
            "Leaving before dispatch must open Home without confirmation or heart cost");
        Call(game, "ResumeFromHome");
        var version = (int)Get(game, "resultVersion");

        Call(game, "RequestReplay");
        Require((bool)Get(game, "AttemptExitOpen") && Get(game, "pendingAttemptExit").ToString() == "Replay" &&
            (int)Get(game, "hearts") == 5 && (int)Get(game, "resultVersion") == version,
            "Replay spent a heart or restarted before confirmation");
        Call(game, "CancelAttemptExit");
        Require(!(bool)Get(game, "AttemptExitOpen") && (int)Get(game, "hearts") == 5 &&
            (int)Get(game, "resultVersion") == version, "Cancel must keep the current attempt and its heart");

        var lanes = (Array)Get(game, "pending");
        var lane = Enumerable.Range(0, lanes.Length).First(i => (bool)Call(game, "CanSendBlock", i, 0));
        Call(game, "SendBlock", lane, 0);
        Call(game, "RequestReturnHome");
        Require(Get(game, "pendingAttemptExit").ToString() == "Home" && (int)Get(game, "hearts") == 5,
            "Home must ask before charging a heart after a dispatch");
        Call(game, "CancelAttemptExit");
        Call(game, "RequestReplay");
        Call(game, "ConfirmAttemptExit");
        Call(game, "ConfirmAttemptExit");
        Require(!(bool)Get(game, "AttemptExitOpen") && !(bool)Get(game, "atHome") && (int)Get(game, "hearts") == 4 &&
            (int)Get(game, "resultVersion") == version + 1 && (int)Get(game, "level") == 12,
            "Confirmed Replay must spend exactly one heart and restart the same level once");

        Set(game, "lost", true);
        Call(game, "ChargeAttempt");
        Call(game, "RequestReplay");
        Require(!(bool)Get(game, "AttemptExitOpen") && (int)Get(game, "hearts") == 3 &&
            (int)Get(game, "resultVersion") == version + 2, "Replay must not charge an already lost attempt again");

        Set(game, "unlimitedHeartsUntil", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600);
        Call(game, "RequestReplay");
        Require(!(bool)Get(game, "AttemptExitOpen") && (int)Get(game, "hearts") == 3 &&
            (int)Get(game, "resultVersion") == version + 3, "Unlimited hearts must allow immediate Replay");

        Set(game, "unlimitedHeartsUntil", 0L);
        Set(game, "hearts", 1);
        Call(game, "RequestReplay");
        Require((bool)Get(game, "AttemptExitOpen") && (int)Get(game, "hearts") == 1,
            "Replay must warn before spending the last heart");
        Call(game, "ConfirmAttemptExit");
        Require((int)Get(game, "hearts") == 0 && (bool)Get(game, "atHome") && (bool)Get(game, "heartShopOpen") &&
            (int)Get(game, "resultVersion") == version + 3, "Last-heart Replay must keep the refill flow");
    }
}
