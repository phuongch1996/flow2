using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-speed.py runs production speed entitlements and real aircraft timers.
public static class PantrySpeedChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Campaign = "Pantry.Campaign.CurrentLevel";
    private const string Selected = "Pantry.Speed.Selected";
    private const string Until15 = "Pantry.Speed.1_5.Until";
    private const string Until2 = "Pantry.Speed.2.Until";
    private const string Seen = "Pantry.Speed.TutorialSeen";
    private const string PurchasePending = "Pantry.Speed.TutorialPurchasePending";
    private static int assertions;
    private static long Clock => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public static void Run()
    {
        var intKeys = new[] { Campaign, "Pantry.Gold", Selected, Seen, PurchasePending };
        var stringKeys = new[] { Until15, Until2 };
        var integers = intKeys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var strings = stringKeys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetString(k) : null);
        var host = new GameObject("Speed checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); var code = 0;
        try
        {
            StartingGold(game);
            LevelGatesAndTutorial(game);
            PurchasesAndSelection(game);
            ExpiryAndPersistence(game);
            AircraftTimers(game);
            EndgamePreservesManualSpeed(game);
            RewardedAdLifecycle(game);
            Debug.Log("SPEED_CHECK PASS: " + assertions + " assertions; level3 tutorial, offers, exact expiry, persistence, real aircraft rescaling, endgame speed and ad reward lifecycle.");
        }
        catch (Exception error) { code = 1; Debug.LogError("SPEED_CHECK FAIL: " + error); }
        finally
        {
            foreach (var item in integers) if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            foreach (var item in strings) if (item.Value != null) PlayerPrefs.SetString(item.Key, item.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void Fixture(PantryGameplay game, int level = 3)
    {
        PlayerPrefs.SetInt(Campaign, level);
        PlayerPrefs.DeleteKey(PurchasePending);
        PlayerPrefs.SetInt(Selected, 0);
        PlayerPrefs.SetString(Until15, "0"); PlayerPrefs.SetString(Until2, "0");
        Set(game, "practice", false); Set(game, "atHome", false); Set(game, "settingsOpen", false);
        Set(game, "heartShopOpen", false); Set(game, "tutorialOpen", false);
        Call(game, "OpenLevel", level);
        Set(game, "tutorialOpen", false); Set(game, "speedTutorialFocus", false); Set(game, "pendingSpeedTutorial", false);
        Set(game, "speedPopupOpen", false); Set(game, "autoSpeedActive", false); Set(game, "endgameSpeedHandled", false);
        Call(game, "LoadSpeedState");
    }

    private static void StartingGold(PantryGameplay game)
    {
        PlayerPrefs.DeleteKey("Pantry.Gold");
        Call(game, "InitializeGold");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 500, "New account must start with500 gold");
        PlayerPrefs.SetInt("Pantry.Gold", 0); Call(game, "InitializeGold");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 0, "Starter gold was granted repeatedly to an existing account");
        PlayerPrefs.SetInt("Pantry.Gold", 1250); Call(game, "InitializeGold");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 1250, "Starter initialization overwrote existing savings");
    }

    private static void LevelGatesAndTutorial(PantryGameplay game)
    {
        PlayerPrefs.DeleteKey(Seen);
        Fixture(game, 2);
        Require(!(bool)Get(game, "SpeedUnlocked"), "Speed unlocked before level3");
        Require(!(bool)Call(game, "TryBuySpeed15", Clock, 100f), "Locked speed accepted gold purchase");
        Require(!(bool)Call(game, "GrantDoubleSpeed", Clock, 100f), "Locked speed accepted double-speed grant");
        Call(game, "OpenSpeedPopup");
        Require(!(bool)Get(game, "speedPopupOpen"), "Speed purchase popup opened before unlock");
        Call(game, "PrepareSpeedTutorial");
        Require(!(bool)Get(game, "pendingSpeedTutorial"), "Speed tutorial queued below unlock");
        Fixture(game);
        Require((bool)Get(game, "SpeedUnlocked"), "Speed did not unlock at level3");
        Call(game, "PrepareSpeedTutorial");
        Require((bool)Get(game, "pendingSpeedTutorial"), "Level3 did not queue speed tutorial");
        foreach (var blocker in new[] { "atHome", "settingsOpen", "tutorialOpen", "heartShopOpen" })
        {
            Set(game, blocker, true); Call(game, "TryOpenSpeedTutorial");
            Require(!(bool)Get(game, "speedTutorialFocus") && (bool)Get(game, "pendingSpeedTutorial"), "Tutorial did not defer for " + blocker);
            Set(game, blocker, false);
        }
        Call(game, "TryOpenSpeedTutorial");
        Require((bool)Get(game, "speedTutorialFocus"), "Deferred speed tutorial did not focus button");
        var gold = PlayerPrefs.GetInt("Pantry.Gold");
        Call(game, "OpenSpeedPopup");
        Require(!(bool)Get(game, "speedTutorialFocus") && (bool)Get(game, "speedPopupOpen"), "Focused speed tap did not open popup");
        Require(PlayerPrefs.GetInt(Seen) == 0 && PlayerPrefs.GetInt(PurchasePending) == 1,
            "Focused tap must persist required purchase, not complete tutorial");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == gold && (long)Get(game, "speed15Until") == 0 &&
            (long)Get(game, "speed2Until") == 0, "Tutorial granted time or spent coins automatically");
        Call(game, "CloseSpeedPopup");
        Require((bool)Get(game, "speedPopupOpen"), "Mandatory speed purchase allowed popup close");
        Require(!(bool)Call(game, "SelectSpeedTier", 0, Clock, 100f) &&
            !(bool)Call(game, "GrantDoubleSpeed", Clock, 100f), "Mandatory tutorial allowed free1x or ad2x bypass");
        Call(game, "RequestDoubleSpeedAd");
        Require((long)Get(game, "speed2Until") == 0, "Tutorial allowed ad speed instead of paid1.5x");
        var resumed = game.gameObject.AddComponent<PantryGameplay>();
        Set(resumed, "level", 3); Call(resumed, "LoadSpeedState"); Call(resumed, "PrepareSpeedTutorial");
        Call(resumed, "TryOpenSpeedTutorial");
        Require((bool)Get(resumed, "speedPopupOpen") && (bool)Get(resumed, "SpeedTutorialPurchaseRequired"),
            "Restart forgot mandatory tutorial purchase");
        PlayerPrefs.SetInt("Pantry.Gold", 499);
        Require(!(bool)Call(resumed, "TryBuySpeed15", Clock, 100f) && PlayerPrefs.GetInt(Seen) == 0,
            "Failed purchase completed tutorial");
        PlayerPrefs.SetInt("Pantry.Gold", 500);
        var purchaseClock = Clock;
        Require((bool)Call(resumed, "TryBuySpeed15", purchaseClock, 100f), "Required tutorial purchase failed");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 0 && PlayerPrefs.GetInt(Seen) == 1 &&
            PlayerPrefs.GetInt(PurchasePending) == 0 && (int)Get(resumed, "speedTier") == 1 &&
            (long)Get(resumed, "speed15Until") == purchaseClock + 900 && !(bool)Get(resumed, "speedPopupOpen"),
            "Paid tutorial did not deduct500, enable15minutes1.5x and release forced flow");
        Call(game, "CloseSpeedPopup"); Call(game, "PrepareSpeedTutorial");
        Require(!(bool)Get(game, "pendingSpeedTutorial"), "Completed paid speed tutorial replayed");
        Fixture(game, 4); PlayerPrefs.DeleteKey(Seen); Call(game, "PrepareSpeedTutorial");
        Require(!(bool)Get(game, "pendingSpeedTutorial"), "Exact-level speed tutorial appeared at later level");
        Fixture(game, 1); PlayerPrefs.SetInt(Campaign, 3);
        Require((bool)Get(game, "SpeedUnlocked"), "Replay forgot previously unlocked speed");
    }

    private static void PurchasesAndSelection(PantryGameplay game)
    {
        Fixture(game); var clock = Clock; const float now = 100f;
        PlayerPrefs.SetInt("Pantry.Gold", 499);
        Require(!(bool)Call(game, "TryBuySpeed15", clock, now), "Purchase accepted insufficient gold");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 499 && (long)Get(game, "speed15Until") == 0, "Failed purchase changed balance or entitlement");
        PlayerPrefs.SetInt("Pantry.Gold", 500); Set(game, "speedPopupOpen", true);
        Require((bool)Call(game, "TryBuySpeed15", clock, now), "500-gold purchase failed");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 0 && (long)Get(game, "speed15Until") == clock + 900, "Purchase did not deduct500 and grant exactly15minutes");
        Require((int)Get(game, "speedTier") == 1 && Near(Speed(game), 1.5f) && !(bool)Get(game, "speedPopupOpen"), "Purchase did not enable1.5x and close popup");
        Require(PlayerPrefs.GetString(Until15) == (clock + 900).ToString(CultureInfo.InvariantCulture), "Paid expiration not persisted as UTC seconds");
        PlayerPrefs.SetInt("Pantry.Gold", 1000);
        Require((bool)Call(game, "SelectSpeedTier", 0, clock + 1, now), "1x selection failed");
        Require(Near(Speed(game), 1f), "1x selection retained premium speed");
        Require((bool)Call(game, "SelectSpeedTier", 1, clock + 1, now), "Owned1.5x selection failed");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 1000 && (long)Get(game, "speed15Until") == clock + 900, "Owned speed selection charged or extended time");
        Require(!(bool)Call(game, "SelectSpeedTier", 2, clock, now), "2x selection succeeded without ad entitlement");
        Require(!(bool)Call(game, "SelectSpeedTier", -1, clock, now) && !(bool)Call(game, "SelectSpeedTier", 3, clock, now), "Invalid speed tier was accepted");
        Set(game, "speedPopupOpen", true);
        Require((bool)Call(game, "GrantDoubleSpeed", clock, now), "Ad entitlement grant failed");
        Require((int)Get(game, "speedTier") == 2 && Near(Speed(game), 2f) && (long)Get(game, "speed2Until") == clock + 900,
            "Ad grant did not enable2x for exactly15minutes");
        Require(!(bool)Get(game, "speedPopupOpen") && PlayerPrefs.GetInt("Pantry.Gold") == 1000, "Ad grant charged gold or left popup open");
    }

    private static void ExpiryAndPersistence(PantryGameplay game)
    {
        Fixture(game); var clock = Clock;
        Set(game, "speed15Until", clock + 1800); Set(game, "speed2Until", clock + 900);
        Require((bool)Call(game, "SelectSpeedTier", 2, clock, 100f), "Valid2x entitlement could not be selected");
        Call(game, "RefreshSpeedEntitlements", clock + 899, 100f);
        Require((int)Get(game, "speedTier") == 2 && Near(Speed(game), 2f), "2x expired one second early");
        Call(game, "RefreshSpeedEntitlements", clock + 900, 100f);
        Require((int)Get(game, "speedTier") == 1 && Near(Speed(game), 1.5f), "2x expiry did not fall back to valid1.5x");
        Call(game, "RefreshSpeedEntitlements", clock + 1800, 100f);
        Require((int)Get(game, "speedTier") == 0 && Near(Speed(game), 1f), "Both entitlements expired without returning to1x");
        PlayerPrefs.SetInt(Selected, 2);
        PlayerPrefs.SetString(Until15, (clock + 1500).ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.SetString(Until2, (clock + 800).ToString(CultureInfo.InvariantCulture));
        var restarted = game.gameObject.AddComponent<PantryGameplay>();
        Set(restarted, "level", 3); Call(restarted, "LoadSpeedState");
        Require((int)Get(restarted, "speedTier") == 2 && (long)Get(restarted, "speed2Until") == clock + 800 && Near(Speed(restarted), 2f),
            "Restart lost selected entitlement or reset deadline");
        PlayerPrefs.SetString(Until2, (clock - 1).ToString(CultureInfo.InvariantCulture));
        Call(restarted, "LoadSpeedState");
        Require((int)Get(restarted, "speedTier") == 1, "Restart did not fall back from expired2x");
        PlayerPrefs.SetString(Until15, "invalid"); PlayerPrefs.SetString(Until2, "invalid"); PlayerPrefs.SetInt(Selected, 99);
        Call(restarted, "LoadSpeedState");
        Require((int)Get(restarted, "speedTier") == 0 && Near(Speed(restarted), 1f), "Malformed stored speed data did not safely restore1x");
    }

    private static void AircraftTimers(PantryGameplay game)
    {
        Fixture(game); var clock = Clock; const float anchor = 1000f;
        var sent = false;
        for (var lane = 0; lane < ((Array)Get(game, "pending")).Length && !sent; lane++)
            if ((bool)Call(game, "CanSendBlock", lane, 0)) { Call(game, "SendBlock", lane, 0); sent = Trips(game).Count > 0; }
        Require(sent, "Timer test needs a real dispatched aircraft");
        var trip = Trips(game)[0];
        var slot = (Rect)Call(game, "TraySlotBounds", Get(trip, "Bay"));
        var transferStart = (float)Get(trip, "TransferStart");
        var takeoff = (float)Get(trip, "Start");
        var ready = (float)Get(trip, "Ready");
        Require(!(bool)Call(game, "WorkerClearedSlot", trip, slot, transferStart) &&
            !(bool)Call(game, "WorkerClearedSlot", trip, slot, takeoff),
            "The block must stay hidden while the aircraft enters or waits in the slot");
        Require(Enumerable.Range(1, 99).Any(frame =>
                (bool)Call(game, "WorkerClearedSlot", trip, slot, Mathf.Lerp(takeoff, ready, frame / 100f))),
            "The block must appear during takeoff as soon as the aircraft clears the slot");
        var fields = new[] { "TransferStart", "TransferEnd", "Start", "Ready", "NextShot", "ShotAt", "Hit", "ExitStart", "ExitEnd" };
        for (var i = 0; i < fields.Length; i++) Set(trip, fields[i], anchor + 2f * (i + 1));
        Set(game, "speed2Until", clock + 900);
        Call(game, "SelectSpeedTier", 2, clock, anchor);
        for (var i = 0; i < fields.Length; i++)
            Require(Near((float)Get(trip, fields[i]), anchor + i + 1), "2x did not rescale active aircraft " + fields[i]);
        Call(game, "RefreshSpeedEntitlements", clock + 900, anchor);
        for (var i = 0; i < fields.Length; i++)
            Require(Near((float)Get(trip, fields[i]), anchor + 2f * (i + 1)), "Expiry did not restore active aircraft timing " + fields[i]);
        Set(trip, "Hit", anchor + 20);
        Set(game, "speed2Until", clock + 900);
        Call(game, "SelectSpeedTier", 2, clock, anchor);
        Set(game, "speedPopupOpen", true); Set(game, "speedPopupOpenedAt", anchor);
        Call(game, "RefreshSpeedEntitlements", clock + 900, anchor + 50);
        Require(Near((float)Get(trip, "Hit"), anchor + 20), "Expiry behind paused speed popup rescaled aircraft around the wrong time");
        Set(game, "speedPopupOpen", false);
    }

    private static void EndgamePreservesManualSpeed(PantryGameplay game)
    {
        Fixture(game); var lanes = (Array)Get(game, "pending");
        foreach (IList lane in lanes) lane.Clear();
        Array.Clear((Array)Get(game, "queue"), 0, ((Array)Get(game, "queue")).Length);
        var lane0 = (IList)lanes.GetValue(0);
        for (var i = 0; i < 6; i++) lane0.Add(Block(0, 10));
        Call(game, "UpdateEndgameSpeed", 100f);
        Require(!(bool)Get(game, "autoSpeedActive") && Near(Speed(game), 1f), "Automatic speed enabled with six remaining aircraft");
        lane0.RemoveAt(5); Call(game, "UpdateEndgameSpeed", 100f);
        Require((bool)Get(game, "autoSpeedActive") && Near(Speed(game), 1.5f), "Five remaining aircraft did not enable free1.5x");
        Require((long)Get(game, "speed15Until") == 0 && (long)Get(game, "speed2Until") == 0, "Automatic endgame boost granted a timed entitlement");
        Set(game, "speed2Until", Clock + 900); Call(game, "SelectSpeedTier", 2, Clock, 100f);
        Set(game, "endgameSpeedHandled", false); Call(game, "UpdateEndgameSpeed", 100f);
        Require(Near(Speed(game), 2f), "Automatic endgame boost downgraded selected2x");
        Call(game, "SelectSpeedTier", 0, Clock, 100f);
        Require(Near(Speed(game), 1f), "Explicit1x selection did not override endgame speed");
    }

    private static void RewardedAdLifecycle(PantryGameplay game)
    {
        // The isolated runner controls reward delivery; production PantryAds stays unchanged.
        if (typeof(PantryAds).GetField("SpeedTestAvailable", Members) == null)
        {
            Debug.Log("SPEED_CHECK ad lifecycle requires the isolated runner stub");
            return;
        }
        Fixture(game); PlayerPrefs.SetInt("Pantry.Gold", 123);
        var ad = game.gameObject.AddComponent<PantryAds>(); Set(game, "ads", ad);
        SetAdStub("Available", false); SetAdStub("AutoReward", false);
        SetAdStub("PendingReward", null);
        Call(game, "RequestDoubleSpeedAd");
        Require((long)Get(game, "speed2Until") == 0 && (int)Get(game, "speedTier") == 0, "Unavailable ad granted speed");
        SetAdStub("Available", true);
        Call(game, "RequestDoubleSpeedAd");
        Require(GetAdStub("PendingReward") != null && (long)Get(game, "speed2Until") == 0,
            "Opening ad granted speed before rewarded callback");
        var callback = (Action)GetAdStub("PendingReward"); var before = Clock;
        callback();
        Require((int)Get(game, "speedTier") == 2 && (long)Get(game, "speed2Until") >= before + 900 &&
            (long)Get(game, "speed2Until") <= Clock + 900, "Rewarded callback did not grant15minutes2x");
        Require(PlayerPrefs.GetInt("Pantry.Gold") == 123, "Rewarded ad changed gold balance");
        var retainedDeadline = (long)Get(game, "speed2Until") + 17;
        Set(game, "speed2Until", retainedDeadline);
        callback();
        Require((long)Get(game, "speed2Until") == retainedDeadline, "Duplicate rewarded callback granted the same ad twice");
        Set(game, "ads", null);
        SetAdStub("Available", true); SetAdStub("AutoReward", true); SetAdStub("PendingReward", null);
    }

    private static object GetAdStub(string name) => typeof(PantryAds).GetField("SpeedTest" + name, Members).GetValue(null);
    private static void SetAdStub(string name, object value) => typeof(PantryAds).GetField("SpeedTest" + name, Members).SetValue(null, value);
    private static object Block(int color, int ammo) => Activator.CreateInstance(typeof(PantryGameplay).GetNestedType("AntBlock", Members), Members, null,
        new[] { (object)color, ammo, Enum.Parse(typeof(PantryGameplay).GetNestedType("BlockRule", Members), "Normal") }, null);
    private static IList Trips(PantryGameplay game) => (IList)Get(game, "workerTrips");
    private static float Speed(PantryGameplay game) => (float)Get(game, "GameplaySpeed");
    private static bool Near(float left, float right) => Mathf.Abs(left - right) < .001f;
    private static object Get(object target, string name) => target.GetType().GetField(name, Members)?.GetValue(target)
        ?? target.GetType().GetProperty(name, Members)?.GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
    private static object Call(object target, string name, params object[] args)
    {
        try { return target.GetType().GetMethod(name, Members).Invoke(target, args); }
        catch (TargetInvocationException error) { throw new Exception(name + " failed", error.InnerException); }
    }
    private static void Require(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
}
