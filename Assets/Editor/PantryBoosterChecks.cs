using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run Tools/test-boosters.py: real game code, isolated project, only ads stubbed.
public static class PantryBoosterChecks
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string CampaignKey = "Pantry.Campaign.CurrentLevel";
    private static readonly string[] Names = { "None", "AddSlot", "CherryPick", "Gun", "Ufo" };
    private static readonly int[] Unlocks = { 0, 3, 4, 5, 6 };
    private static int assertions;

    public static void Run()
    {
        var keys = new List<string> { CampaignKey, "Pantry.Mechanics.CurrentLevel", "Pantry.Gold", "Pantry.Tutorial.8" };
        for (var index = 1; index <= 4; index++)
        {
            keys.Add("Pantry.Booster." + index);
            keys.Add("Pantry.Booster.Introduction." + index);
        }
        var saved = keys.ToDictionary(key => key, key => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null);
        var host = new GameObject("BOOSTER runtime checks");
        host.SetActive(false); // Do not invoke production Awake/ads or load user progress.
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            PlayerPrefs.SetInt(CampaignKey, 1);
            BoundariesAndLockedActions(game);
            IntroductionDeferralAndPause(game);
            FreeActivationAndReward(game);
            MechanicTutorialOrdering(game);
            PersistenceAndPractice(game);
            Debug.Log("BOOSTER_CHECK PASS: " + assertions + " assertions; level gates, locked actions, queued introductions, paused gameplay, free real effects, rewards and persistence.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("BOOSTER_CHECK FAIL: " + error);
        }
        finally
        {
            foreach (var item in saved)
                if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save();
            UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void Fixture(PantryGameplay game, int level)
    {
        Set(game, "practice", false);
        Set(game, "atHome", false);
        Set(game, "settingsOpen", false);
        Set(game, "heartShopOpen", false);
        Set(game, "purchaseBooster", Option(0));
        Call(game, "OpenLevel", level);
        Set(game, "tutorialOpen", false);
        Array.Clear(Inventory(game), 0, Inventory(game).Length);
        for (var index = 1; index <= 4; index++) PlayerPrefs.SetInt("Pantry.Booster." + index, 0);
    }

    private static void BoundariesAndLockedActions(PantryGameplay game)
    {
        for (var index = 1; index <= 4; index++)
        {
            var option = Option(index);
            Fixture(game, Unlocks[index] - 1);
            Require(!(bool)Call(game, "IsBoosterUnlocked", option), Names[index] + " unlocked below threshold");
            Call(game, "OpenBoosterPurchase", option);
            Call(game, "SelectBooster", option);
            Require(Is(game, "purchaseBooster", 0) && Is(game, "booster", 0), "Locked booster can be selected or purchased: " + Names[index]);
            Set(game, "levelCleared", true);
            PlayerPrefs.SetInt(CampaignKey, Unlocks[index]);
            Require(!(bool)Call(game, "IsBoosterUnlocked", option), "Winning the previous level showed " + Names[index]);
            Fixture(game, Unlocks[index]);
            Require((bool)Call(game, "IsBoosterUnlocked", option), Names[index] + " did not unlock at threshold");
            Fixture(game, Unlocks[index] + 1);
            Require((bool)Call(game, "IsBoosterUnlocked", option), Names[index] + " relocked above threshold");
            Require(!Is(game, "pendingBoosterIntroduction", index), "Introduction appeared after exact unlock level");
            PlayerPrefs.SetInt(CampaignKey, Unlocks[index]);
            Fixture(game, 1);
            Require((bool)Call(game, "IsBoosterUnlocked", option), "Replay forgot unlocked booster: " + Names[index]);
            PlayerPrefs.SetInt(CampaignKey, 1);
        }
        Debug.Log("BOOSTER_CHECK boundaries: 3/4/5/6; boosters appear on level entry; replay retains unlocked features.");
    }

    private static void IntroductionDeferralAndPause(PantryGameplay game)
    {
        PlayerPrefs.DeleteKey("Pantry.Booster.Introduction.1");
        Fixture(game, Unlocks[1]);
        Require(Is(game, "pendingBoosterIntroduction", 1), "Exact unlock did not queue Add Slot");
        foreach (var blocker in new[] { "atHome", "settingsOpen", "tutorialOpen", "heartShopOpen", "waitingForEntryHeart", "levelCleared", "lost" })
        {
            Set(game, blocker, true);
            Call(game, "TryOpenBoosterIntroduction");
            Require(Is(game, "boosterIntroduction", 0) && Is(game, "pendingBoosterIntroduction", 1), "Introduction failed to defer for " + blocker);
            Set(game, blocker, false);
        }
        Set(game, "purchaseBooster", Option(1));
        Call(game, "TryOpenBoosterIntroduction");
        Require(Is(game, "boosterIntroduction", 0), "Purchase popup did not defer introduction");
        Set(game, "purchaseBooster", Option(0));
        var dispatched = false;
        for (var lane = 0; lane < Lanes(game).Length && !dispatched; lane++)
            if ((bool)Call(game, "CanSendBlock", lane, 0))
            {
                Call(game, "SendBlock", lane, 0);
                dispatched = Trips(game).Count > 0;
            }
        Require(dispatched, "Pause fixture must have real active aircraft");
        foreach (var trip in Trips(game))
        {
            Set(trip, "Hit", -1f);
            Set(trip, "Ready", -1f);
            Set(trip, "NextShot", -1f);
        }
        var board = ((int[])Get(game, "board")).ToArray();
        var ammo = ((Array)Get(game, "queue")).Cast<object>().Select(block => (int)Get(block, "Remaining")).ToArray();
        Call(game, "Update");
        Require(Is(game, "boosterIntroduction", 1) && Is(game, "pendingBoosterIntroduction", 0), "Update did not open queued introduction");
        Require(board.SequenceEqual((int[])Get(game, "board")), "Projectiles advanced behind introduction popup");
        Require(ammo.SequenceEqual(((Array)Get(game, "queue")).Cast<object>().Select(block => (int)Get(block, "Remaining"))), "Aircraft fired behind introduction popup");
        Call(game, "ContinueBoosterIntroduction");
        Call(game, "Update");
        Require(Is(game, "boosterIntroductionFocus", 1) && board.SequenceEqual((int[])Get(game, "board")), "Gameplay advanced while waiting for highlighted booster tap");
    }

    private static void FreeActivationAndReward(PantryGameplay game)
    {
        for (var index = 1; index <= 4; index++)
        {
            var key = "Pantry.Booster.Introduction." + index;
            PlayerPrefs.DeleteKey(key);
            Fixture(game, Unlocks[index]);
            Call(game, "TryOpenBoosterIntroduction");
            Require(Is(game, "boosterIntroduction", index), "Missing introduction popup for " + Names[index]);
            Call(game, "ContinueBoosterIntroduction");
            Require(Inventory(game)[index] == 0 && PlayerPrefs.GetInt("Pantry.Booster." + index) == 0, "Continue granted inventory before tutorial tap");
            Require(PlayerPrefs.GetInt(key) == 1 && Is(game, "boosterIntroductionFocus", index), "Continue did not persist introduction or focus booster");
            Call(game, "SelectBooster", Option(index));
            Require(Is(game, "booster", 0) && Is(game, "purchaseBooster", 0) && Is(game, "boosterIntroductionFocus", index),
                "Normal controls bypassed the required highlighted tutorial tap");
            Call(game, "ActivateIntroducedBooster");
            Require(Inventory(game)[index] == 1 && PlayerPrefs.GetInt("Pantry.Booster." + index) == 1, "Free introduction consumed reward or failed with zero inventory: " + Names[index]);
            Require(Is(game, "purchaseBooster", 0) && Is(game, "boosterIntroductionFocus", 0), "Tutorial opened purchase or left focus active");
            if (index == 1)
            {
                Require(((bool[])Get(game, "boosterUsed"))[index] && Is(game, "freeTutorialBooster", 0), "Add Slot did not apply immediately for free");
                Require((int)Get(game, "DisplayedBayCount") == 6, "Add Slot did not add a tray slot");
            }
            else
            {
                Require(Is(game, "booster", index) && Is(game, "freeTutorialBooster", index), "Tutorial did not enter free target selection");
                if (index == 2)
                {
                    var picked = false;
                    for (var lane = 0; lane < Lanes(game).Length && !picked; lane++)
                        for (var row = 1; row < ((IList)Lanes(game).GetValue(lane)).Count && !picked; row++)
                            if ((bool)Call(game, "CanSendBlock", lane, row))
                            {
                                Call(game, "SendBlock", lane, row);
                                picked = true;
                            }
                    Require(picked, "Cherry Pick must dispatch a real non-front aircraft");
                }
                else
                {
                    var board = (int[])Get(game, "board");
                    var remaining = (int)Get(game, "remaining");
                    for (var cell = 0; cell < board.Length && Is(game, "booster", index); cell++)
                        if (board[cell] >= 0) Call(game, "UseOnBoard", cell);
                    Require((int)Get(game, "remaining") < remaining, "Board booster did not affect actual pixels: " + Names[index]);
                }
                Require(Is(game, "freeTutorialBooster", 0) && Is(game, "booster", 0), "Free use did not end after real effect");
                Require(Inventory(game)[index] == 1, "Real tutorial effect spent the awarded booster");
                Call(game, "ConsumeBooster", Option(index));
                Require(Inventory(game)[index] == 0, "A second use incorrectly remained free");
            }
            var rewarded = Inventory(game)[index];
            Call(game, "ActivateIntroducedBooster");
            Require(Inventory(game)[index] == rewarded, "Repeated activation duplicated tutorial reward");
            Call(game, "Restart");
            Require(Is(game, "pendingBoosterIntroduction", 0), "Restart replayed completed introduction");
        }
        Debug.Log("BOOSTER_CHECK tutorials: Continue grants nothing; real Add Slot/Cherry/Gun/UFO actions are free, award +1 once, later use consumes normally.");
    }

    private static void MechanicTutorialOrdering(PantryGameplay game)
    {
        PlayerPrefs.DeleteKey("Pantry.Booster.Introduction.2");
        Fixture(game, Unlocks[2]);
        Set(game, "tutorialOpen", true);
        Require(Is(game, "pendingBoosterIntroduction", 2), "Level4 must queue Priority Launch");
        Call(game, "Update");
        Require(Is(game, "boosterIntroduction", 0), "Booster introduction covered mechanic tutorial");
        Call(game, "CloseTutorial");
        Call(game, "Update");
        Require(Is(game, "boosterIntroduction", 2), "Queued Cherry Pick introduction did not follow mechanic tutorial");
    }

    private static void PersistenceAndPractice(PantryGameplay game)
    {
        PlayerPrefs.SetInt("Pantry.Booster.Introduction.3", 1);
        var second = game.gameObject.AddComponent<PantryGameplay>();
        Fixture(second, Unlocks[3]);
        Require(Is(second, "pendingBoosterIntroduction", 0), "New game instance replayed persisted introduction");
        Fixture(game, Unlocks[1]);
        Set(game, "practice", true);
        Call(game, "PrepareBoosterIntroduction");
        Require(Is(game, "pendingBoosterIntroduction", 0), "Practice queued campaign booster introduction");
        Set(game, "level", 1);
        for (var index = 1; index <= 4; index++)
            Require((bool)Call(game, "IsBoosterUnlocked", Option(index)), "Practice did not allow booster " + Names[index]);
        Set(game, "practice", false);
    }

    private static int[] Inventory(PantryGameplay game) => (int[])Get(game, "boosterInventory");
    private static Array Lanes(PantryGameplay game) => (Array)Get(game, "pending");
    private static IList Trips(PantryGameplay game) => (IList)Get(game, "workerTrips");
    private static object Option(int index) => Enum.Parse(typeof(PantryGameplay).GetNestedType("Booster", All), Names[index]);
    private static bool Is(PantryGameplay game, string field, int option) => Equals(Get(game, field), Option(option));
    private static object Get(object target, string field) => target.GetType().GetField(field, All)?.GetValue(target)
        ?? target.GetType().GetProperty(field, All)?.GetValue(target);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, All).SetValue(target, value);
    private static object Call(object target, string method, params object[] args)
    {
        try { return target.GetType().GetMethod(method, All).Invoke(target, args); }
        catch (TargetInvocationException error) { throw new Exception(method + " failed", error.InnerException); }
    }
    private static void Require(bool condition, string message)
    { assertions++; if (!condition) throw new InvalidOperationException(message); }
}
