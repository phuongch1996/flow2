using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run through Tools/test-hearts.py --streak in a disposable Unity project.
public static class PantryWinStreakChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const string Campaign = "Pantry.Campaign.CurrentLevel";
    private static PantryGameplay game;
    private static int checks;
    private static object Get(string name) => typeof(PantryGameplay).GetField(name, Flags)?.GetValue(game)
        ?? typeof(PantryGameplay).GetProperty(name, Flags).GetValue(game);
    private static void Set(string name, object value) => typeof(PantryGameplay).GetField(name, Flags).SetValue(game, value);
    private static object Call(string name, params object[] args) => typeof(PantryGameplay).GetMethod(name, Flags).Invoke(game, args);
    private static bool Claim(int index) => (bool)Call("ClaimStreakPrize", index);
    private static int Pending => (int)Get("PendingStreakPrizes");
    private static int Wins => (int)Get("WinStreak");
    private static int Best => (int)Get("BestWinStreak");
    private static int Hearts => (int)Get("hearts");
    private static int Gold => PlayerPrefs.GetInt("Pantry.Gold");
    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok) throw new Exception(message);
    }

    public static void Run()
    {
        if (!Application.isBatchMode || PlayerSettings.companyName != "CodexIsolatedChecks")
            throw new InvalidOperationException("Requires a disposable test project.");
        var host = new GameObject("Win streak checks");
        host.SetActive(false);
        int status = 0;
        try
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.SetInt(Campaign, 29);
            PlayerPrefs.SetInt("Pantry.BattlePass.UnlockSeen", 1);
            PlayerPrefs.SetInt("Pantry.DailyUnlockSeen", 1);
            PlayerPrefs.SetInt("Pantry.Aircraft.UnlockSeen", 1);
            PlayerPrefs.SetInt("Pantry.Speed.TutorialSeen", 1);
            PlayerPrefs.SetInt("Pantry.Gold", 1000);
            game = host.AddComponent<PantryGameplay>();
            Call("LoadHearts");
            Call("LoadBoosterInventory");
            Start(29); Win();
            Call("OpenWinStreak");
            Check(!(bool)Get("WinStreakUnlocked") && !(bool)Get("streakOpen") && Wins == 0 && Pending == 0,
                "Streak must be hidden before completing level 30");
            Start(30); FillTray();
            Check(!(bool)Get("StreakAtRisk") && PlayerPrefs.GetInt("Pantry.WinStreak.Attempt") == 2,
                "Heart recovery must still track failures before Streak unlock");
            Call("Revive"); Win();
            Check((bool)Get("WinStreakUnlocked") && (bool)Get("StreakUnlockDue") && Wins == 0 && Best == 0 &&
                (int)Get("victoryStreak") == 0 && Pending == 0, "Unlock win must not grant a chest");
            Call("CompleteStreakUnlock", true);
            Check((bool)Get("streakOpen") && !(bool)Get("StreakUnlockDue"), "Unlock introduction did not open once");
            Set("streakOpen", false);
            PlayerPrefs.SetInt("Pantry.Gold", 1000);
            Start(31);
            Win();
            Check(Wins == 1 && Best == 1 && Gold == 1040 && Pending == 1, "First chest should wait for Claim");
            Check(!Claim(-1) && !Claim(11) && !Claim(1), "Invalid or locked chest granted");
            Call("OpenWinStreak");
            Check(Pending == 1 && (int)Call("FirstPendingStreakPrize") == 0, "Opening the screen cleared the red dot");
            Set("streakOpen", false);
            Check(Claim(0) && !Claim(0) && Pending == 0 && Gold == 1090, "First chest must pay once and clear its dot");
            Call("AwardWin");
            Call("AwardWinAdBonus", Get("resultVersion"));
            Check(Wins == 1 && Gold == 1170, "Duplicate or ad tripled a chest");
            Call("ReturnHome");
            Check(Wins == 1 && Hearts == 5, "Home after a win broke the streak");
            Call("ResumeFromHome");
            Check((int)Get("level") == 32 && (bool)Get("StreakAtRisk"), "Streak missing on next attempt");
            FillTray();
            Check(Wins == 1 && Hearts == 5 && !(bool)Get("attemptCharged"), "Provisional loss took rewards");
            Call("RequestReturnHome");
            Check((bool)Get("AttemptExitOpen"), "Loss offered no warning");
            Call("CancelAttemptExit");
            Call("Revive");
            Check((bool)Get("revived") && !(bool)Get("lost") && Hearts == 5 && Wins == 1, "Revive must preserve the attempt");
            Check(PlayerPrefs.GetInt("Pantry.WinStreak.Attempt") == 1, "Revive left pending loss");
            Win();
            Check(Wins == 2 && Hearts == 5, "Revived win was not credited");
            int slots = ((int[])Get("boosterInventory"))[1];
            Start(33); Win();
            Check(Wins == 3 && Pending == 2 && ((int[])Get("boosterInventory"))[1] == slots, "Third chest auto-claimed");
            Start(34);
            Call("RequestReturnHome");
            Check((bool)Get("AttemptExitOpen") && Wins == 3, "Before-dispatch exit must warn for streak");
            Call("ConfirmAttemptExit");
            Check(Wins == 0 && Best == 3 && Hearts == 5, "Before-dispatch exit should cost only streak");
            Call("RecoverAbandonedAttempt");
            Check(Pending == 2 && Claim(1) && !Claim(1) && Pending == 0 &&
                ((int[])Get("boosterInventory"))[1] == slots + 1, "Unclaimed prize did not survive reset");
            var gold = Gold;
            Start(34); Win(); Start(35); Win(); Start(36); Win();
            Check(Gold == gold + 120 && Pending == 0 && ((int[])Get("boosterInventory"))[1] == slots + 1, "Re-earned chests after reset");
            Start(37); FillTray();
            Call("RequestReplay");
            Check((bool)Get("AttemptExitOpen") && Hearts == 5, "Lost retry skipped warning");
            Call("ConfirmAttemptExit"); Call("ConfirmAttemptExit");
            Check(Hearts == 4 && Wins == 0 && Best == 3 && !(bool)Get("lost"), "Retry charged incorrectly");
            Win(); Start(38); FillTray();
            Call("RequestReturnHome"); Call("ConfirmAttemptExit"); Call("Revive");
            Check(Hearts == 3 && Wins == 0 && (bool)Get("atHome") && !(bool)Get("revived"), "Loss home / late revive");
            Start(38); Win(); Start(39);
            Set("unlimitedHeartsUntil", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600);
            Call("RequestReplay");
            Check((bool)Get("AttemptExitOpen"), "Unlimited hearts must still warn for streak");
            Call("ConfirmAttemptExit");
            Check(Hearts == 3 && Wins == 0, "Unlimited hearts should lose only streak");
            Set("unlimitedHeartsUntil", 0L);
            Win(); Start(40); FillTray();
            Call("RecoverAbandonedAttempt"); Call("RecoverAbandonedAttempt");
            Check(Hearts == 2 && Wins == 0 && Best == 3, "Cold start after failure must settle once");
            Start(40); Win(); Start(41);
            Call("RecoverAbandonedAttempt");
            Check(Wins == 0 && Best == 3, "Cold start after quitting did not reset streak");
            Start(41); Win();
            Start(41); Win();
            Check(Wins == 1 && Best == 3, "Replaying a beaten level counted");
            Set("practice", true); Call("ResetVictoryPresentation"); Set("winRewardGranted", false); Call("AwardWin");
            Check(Wins == 1 && (int)Get("victoryStreak") == 0, "Practice counted");
            Set("practice", false); Start(42);
            Set("hearts", 1); Set("playerDispatchedBlock", true);
            Call("RequestReplay"); Call("ConfirmAttemptExit");
            Check(Wins == 0 && Hearts == 0 && (bool)Get("heartShopOpen") && (bool)Get("atHome"), "Last-heart replay");
            CheckAllMilestones();
            Debug.Log("WIN_STREAK_CHECK PASS: " + checks + " assertions");
        }
        catch (Exception ex) { Debug.LogError("WIN_STREAK_CHECK FAIL: " + ex); status = 1; }
        finally { UnityEngine.Object.DestroyImmediate(host); PlayerPrefs.DeleteAll(); PlayerPrefs.Save(); }
        EditorApplication.Exit(status);
    }

    private static void Start(int number)
    {
        Set("attemptActive", true);
        Set("atHome", false);
        Call("OpenLevel", number);
        if ((bool)Get("tutorialOpen")) Call("CloseTutorial");
    }

    private static void Win() => Call("AutoWinTestLevel");

    private static void FillTray()
    {
        var tray = (Array)Get("queue");
        for (int i = 0; i < (int)Get("OpenBayCount"); ++i)
        {
            var block = tray.GetValue(i);
            block.GetType().GetField("Remaining").SetValue(block, 5);
            tray.SetValue(block, i);
        }
        Set("playerDispatchedBlock", true);
        Call("FindNextBites");
        Check((bool)Get("lost"), "Full tray fixture must trigger actual loss");
    }

    private static void CheckAllMilestones()
    {
        Set("attemptActive", true);
        Set("atHome", false);
        int chests = 0;
        for (int i = 1; i <= 51; ++i)
        {
            Set("level", 41 + i);
            Call("ResetVictoryPresentation");
            Call("RecordStreakWin");
            Check(Wins == i, "Streak progression at " + i);
            if ((int)Get("victoryPrize") >= 0) ++chests;
        }
        Check(chests == 9 && Best == 51 && (int)Call("FirstPendingStreakPrize") == 2, "Only nine remaining prizes should open");
        for (int index = 2; index < 11; index++)
        {
            Check(Claim(index) && !Claim(index), "Claim must be idempotent at " + index);
            Check((Pending != 0) == (index < 10), "Red dot should stay until the last claim");
        }
        int gold = Gold;
        PlayerPrefs.SetInt("Pantry.WinStreak.Count", 0);
        for (int i = 1; i <= 51; ++i)
        {
            Set("level", 92 + i);
            Call("ResetVictoryPresentation");
            Call("RecordStreakWin");
            Check((int)Get("victoryPrize") == -1 && Pending == 0 && Gold == gold, "Duplicate prize at " + i);
        }
    }
}
