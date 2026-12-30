using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class PantryBattlePassChecks
{
    [Serializable] private sealed class SavedState
    {
        public int apples;
        public int bank;
        public int freeClaims;
        public bool premium;
        public bool starterClaimed;
        public int rewardVersion;
    }
    private const string SaveKey = "Pantry.BattlePass.v1";
    private static readonly Type IapLedger = typeof(PantryGameplay).Assembly.GetType("PantryIapLedger", true);
    private static readonly Type IapService = typeof(PantryGameplay).Assembly.GetType("PantryIap", true);
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static int count;
    static void Check(bool value, string label) { count++; if (!value) throw new Exception(label); }
    static object Call(object game, string name, params object[] args) => game.GetType().GetMethod(name, Flags).Invoke(game, args);
    static object Get(object game, string name) => game.GetType().GetField(name, Flags).GetValue(game);
    static void Set(object game, string name, object value) => game.GetType().GetField(name, Flags).SetValue(game, value);
    public static void Run()
    {
        // This runner uses a separate project/company so these preferences are test-only.
        var host = new GameObject("BattlePassChecks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            PlayerPrefs.DeleteAll();
            var unlocked = typeof(PantryGameplay).GetProperty("BattlePassUnlocked", Flags);
            PlayerPrefs.SetInt("Pantry.DailyUnlockSeen", 1);
            PlayerPrefs.SetInt("Pantry.Aircraft.UnlockSeen", 1);
            PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 24);
            Call(game, "OpenLevel", 24);
            Call(game, "ReturnHome");
            Call(game, "DrawHomeBattlePass");
            Call(game, "OpenBattlePass");
            Check(!(bool)unlocked.GetValue(null), "Battle Pass must be locked before winning level 24");
            Check(!(bool)Get(game, "battlePassOpen") && Get(game, "battlePass") == null, "Locked Home Battle Pass rendered or opened");
            Set(game, "atHome", false);
            Array.Fill((int[])Get(game, "board"), -1);
            ((IList)Get(game, "pixelCaves")).Clear();
            Set(game, "remaining", 0);
            Call(game, "CheckLevelClear");
            Check(PlayerPrefs.GetInt("Pantry.Campaign.CurrentLevel") == 25 && (bool)unlocked.GetValue(null),
                "Winning level 24 must unlock Battle Pass at saved level 25");
            Check(VictoryPass(game) == default, "The unlock win must not show a Core reward");
            Call(game, "BeginVictoryPresentation", Time.unscaledTime);
            Check(!(bool)Call(game, "TryShowBattlePassUnlockAfterVictory"), "Battle Pass popup interrupted victory coins");
            Set(game, "victoryCoinStartedAt", Time.unscaledTime - 3f);
            Check((bool)Call(game, "TryShowBattlePassUnlockAfterVictory") && (bool)Get(game, "battlePassUnlockOpen") && !(bool)Get(game, "atHome"),
                "Level 24 victory did not show Battle Pass unlock after coins");
            Check((bool)Call(host.AddComponent<PantryGameplay>(), "TryOpenBattlePassUnlock"), "An unseen introduction must still be available after restart");
            Call(game, "CompleteBattlePassUnlock");
            Check((bool)Get(game, "atHome") && (bool)Get(game, "battlePassOpen") && !(bool)Get(game, "battlePassUnlockOpen"),
                "Go To did not open Battle Pass on Home");
            Call(game, "ResumeFromHome");
            Check((bool)Get(game, "atHome") && (bool)Get(game, "battlePassOpen"), "The Home play action escaped the pass screen");
            Set(game, "battlePassPremiumDetails", true);
            Call(game, "CloseBattlePass");
            Check((bool)Get(game, "battlePassOpen") && !(bool)Get(game, "battlePassPremiumDetails"),
                "Back from Premium did not return to the rewards screen");
            Call(game, "CloseBattlePass");
            Check((bool)Get(game, "atHome") && !(bool)Get(game, "battlePassOpen"), "Back from Orbit Pass did not return to Home");
            Check(!(bool)Call(host.AddComponent<PantryGameplay>(), "TryOpenBattlePassUnlock"), "Acknowledged introduction reappeared after restart");
            PlayerPrefs.SetInt("Pantry.Gold", 100);
            Set(game, "level", 25);
            Call(game, "ResetVictoryPresentation");
            Call(game, "LoadBoosterInventory");
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            var season = DateTime.UtcNow.ToString("yyyy-MM");
            Check(!(bool)Call(game, "ClaimBattlePassReward", 1, false, season), "Cannot claim unearned tier");
            Check((int)Call(game, "FirstUnclaimedBattlePassTier") == 0, "Welcome reward missing red dot");
            Check(Claim(game, 0, false, season) && State().starterClaimed, "Welcome reward unavailable at zero cores");
            Check((int)Call(game, "FirstUnclaimedBattlePassTier") == -1, "Welcome red dot not cleared");
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var heartEnd = long.Parse(PlayerPrefs.GetString("Pantry.UnlimitedHeartsUntil"));
            Check(heartEnd - now >= 899 && heartEnd - now <= 900, "Welcome reward did not grant 15 minutes of unlimited hearts");
            Check(!Claim(game, 0, false, season) && !Claim(game, 0, true, season), "Starter reward repeated or granted Premium");
            Call(game, "RecordBattlePassWin");
            Call(game, "RecordBattlePassWin");
            Check(State().apples == 1, "Duplicate win must not count twice");
            Check((int)Call(game, "FirstUnclaimedBattlePassTier") == 1, "Earned free tier missing red dot");
            Check(VictoryPass(game) == (1, 1), "First Core must show tier 1 full instead of tier 2 empty");
            Call(game, "BeginVictoryPresentation", 10f);
            Check((float)Call(game, "VictoryDisplayedCores", 10f) == 0 &&
                (float)Call(game, "VictoryDisplayedCores", 10.3f) is > 0f and < 1f &&
                (float)Call(game, "VictoryDisplayedCores", 10.7f) == 1, "Core did not animate during coin hold");
            Call(game, "StartVictoryCoinFlight", 80, 12f);
            Check((float)Call(game, "VictoryDisplayedCores", 12f) == 1, "Bonus coins restarted Core animation");
            Call(game, "ResetVictoryPresentation");
            Check(VictoryPass(game) == default, "Core reward leaked into next level");
            Check(!Claim(game, 1, true, season), "Premium requires entitlement");
            Check(!Claim(game, 31, false, season) && !Claim(game, -1, false, season), "Reject out of range tier");
            Check(!Claim(game, 1, false, "old"), "Reject stale season");
            Check(Claim(game, 1, false, season) && PlayerPrefs.GetInt("Pantry.Gold") == 200, "Tier 1 Free must credit 100 coins");
            Check(!Claim(game, 1, false, season), "No duplicate claim");
            Check((int)Call(game, "FirstUnclaimedBattlePassTier") == -1, "Locked premium triggered red dot");
            Set(game, "battlePass", null);
            Check(!Claim(game, 1, false, season) && !Claim(game, 0, false, season), "Claims survive reload");
            Check(DeliverOrbitPass("pass-order-1") && OrbitPassCredits == 1, "Verified order must grant one pass credit");
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            Check(State().premium && OrbitPassCredits == 0, "Opening the pass must activate the fulfilled credit");
            Check((int)Call(game, "FirstUnclaimedBattlePassTier") == 1, "Premium reward missing red dot");
            Check(!DeliverOrbitPass("pass-order-1") && OrbitPassCredits == 0, "Retry duplicated an activated purchase");
            Check(Claim(game, 1, true, season) && PlayerPrefs.GetInt("Pantry.Gold") == 400, "Retroactive Premium must credit 200 coins");
            Check((int)Call(game, "FirstUnclaimedBattlePassTier") == -1, "Claimed premium kept red dot");
            Set(game, "level", 26); Set(game, "practice", true); Call(game, "RecordBattlePassWin");
            Check(State().apples == 1, "Practice gives no progress");
            Set(game, "practice", false);
            PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 50); Call(game, "RecordBattlePassWin");
            Check(State().apples == 1, "Replayed campaign gives no progress");
            Check(VictoryPass(game) == default, "Practice or replay displayed a Core reward");
            PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 26);
            RecordWins(game, 26, 26);
            Check(VictoryPass(game) == (2, 1), "Second tier should start at one of two Cores");
            Check(!Claim(game, 2, false, season), "Tier 2 requires three cumulative cores");
            RecordWins(game, 27, 27);
            Check(VictoryPass(game) == (2, 2), "Win popup lost the just-completed tier");
            Check(Claim(game, 2, false, season), "Tier 2 Free speed reward unavailable");
            var speedEnd = long.Parse(PlayerPrefs.GetString("Pantry.Speed.2.Until"));
            Check(Claim(game, 2, true, season) && long.Parse(PlayerPrefs.GetString("Pantry.Speed.2.Until")) == speedEnd + 1200,
                "Premium time must stack on the Free speed entitlement");
            RecordWins(game, 28, 39);
            var slotBefore = ((int[])Get(game, "boosterInventory"))[1];
            Check(Claim(game, 5, true, season) && PlayerPrefs.GetInt("Pantry.Gold") == 600 &&
                PlayerPrefs.GetInt("Pantry.Booster.1") == slotBefore + 2 &&
                long.Parse(PlayerPrefs.GetString("Pantry.Speed.2.Until")) == speedEnd + 1800,
                "Tier 5 Premium must grant its entire coin, booster and speed bundle");
            Check(!Claim(game, 5, true, season), "A bundle can only be claimed once");
            RecordWins(game, 40, 423);
            Check(State().apples == 399 && !Claim(game, 30, true, season), "Final tier must require 400 cores");
            RecordWins(game, 424, 424);
            Check(State().apples == 400, "Reaching the final tier must fill the Core meter");
            Check(VictoryPass(game) == (30, 25), "Final tier did not fill");
            Check(Claim(game, 30, true, season) && PlayerPrefs.GetInt("Pantry.Gold") == 1600 &&
                PlayerPrefs.GetInt("Pantry.Booster.3") == 3 && PlayerPrefs.GetInt("Pantry.Booster.4") == 3,
                "Final Premium bundle must grant coins, Star Blaster and Saucer Beam");
            Call(game, "ResetVictoryPresentation");
            RecordWins(game, 425, 425);
            Check(VictoryPass(game) == default, "Full pass displayed an extra Core");
            Check(State().apples == 400 && State().bank == 0 && PlayerPrefs.GetInt("Pantry.Gold") == 1600,
                "Wins after the last tier must stop at the Core cap without building a bank");
            var before = PlayerPrefs.GetInt("Pantry.Gold");
            Call(game, "EnsureBattlePass", DateTime.UtcNow.AddMonths(1));
            var state = State();
            Check(state.apples == 0 && !state.premium && state.freeClaims == 0 && !state.starterClaimed,
                "New season resets progress and entitlement");
            Check(PlayerPrefs.GetInt("Pantry.Gold") > before, "Old earned rewards auto-collected");
            Check(long.Parse(PlayerPrefs.GetString("Pantry.UnlimitedHeartsUntil")) > heartEnd,
                "Season rollover must include earned non-coin rewards");
            var after = PlayerPrefs.GetInt("Pantry.Gold");
            Call(game, "EnsureBattlePass", DateTime.UtcNow.AddMonths(1));
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            Check(PlayerPrefs.GetInt("Pantry.Gold") == after, "Rollover is idempotent and clock rollback does not pay twice");
            PlayerPrefs.SetString(SaveKey, $"{{\"season\":\"{season}\",\"apples\":50,\"freeClaims\":1,\"lastCompletedLevel\":36}}");
            Set(game, "battlePass", null);
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            Check(State().rewardVersion == 1 && State().apples == 15 && State().freeClaims == 1,
                "Old save must keep its fifth tier and previously claimed reward after migration");
            Check(!Claim(game, 1, false, season) && Claim(game, 5, false, season), "Migrated tiers must enforce the old claim flags");
            Check(DeliverOrbitPass("pass-order-2"), "A separate verified purchase must grant its own credit");
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            Check(State().premium && OrbitPassCredits == 1, "An already active season must leave the extra credit available");
            Call(game, "EnsureBattlePass", DateTime.UtcNow.AddMonths(1));
            Check(State().premium && OrbitPassCredits == 0, "The next season did not activate the reserved credit");
            var previousSeason = DateTime.UtcNow.AddMonths(-1).ToString("yyyy-MM");
            PlayerPrefs.SetString(SaveKey, $"{{\"season\":\"{previousSeason}\",\"rewardVersion\":1,\"premium\":true,\"starterClaimed\":true,\"bank\":2700}}");
            Set(game, "battlePass", null);
            var goldBeforeLegacyBank = PlayerPrefs.GetInt("Pantry.Gold");
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            Set(game, "battlePass", null);
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            Check(PlayerPrefs.GetInt("Pantry.Gold") == goldBeforeLegacyBank + 2700 && State().bank == 0,
                "Saved Premium bank balances must be paid once at rollover");
            Check(Resources.Load<Texture2D>("PantryUI/BattlePass/orbitCore") != null, "Orbit Core artwork imported");
            Check(Resources.Load<Texture2D>("PantryUI/BattlePass/plate") != null, "Plate artwork imported");
            Check(Resources.Load<Texture2D>("PantryUI/BattlePass/seasonHero") != null, "Orbit Pass screen artwork imported");
            Check(Resources.Load<Texture2D>("PantryUI/BattlePass/seasonBackdrop") != null, "Full-screen Orbit Pass background imported");
            Check(Resources.Load<Texture2D>("PantryUI/BattlePass/premiumCard") != null, "Premium reward card background imported");
            Debug.Log("BATTLE_PASS_CHECK PASS: " + count + " assertions");
        }
        catch (Exception e) { code = 1; Debug.LogError("BATTLE_PASS_CHECK FAIL: " + e); }
        finally { UnityEngine.Object.DestroyImmediate(host); EditorApplication.Exit(code); }
    }

    private static (int Tier, int Cores) VictoryPass(PantryGameplay game) => ((int, int))Get(game, "victoryPass");

    private static bool Claim(PantryGameplay game, int tier, bool premium, string season) =>
        (bool)Call(game, "ClaimBattlePassReward", tier, premium, season);

    private static SavedState State() => JsonUtility.FromJson<SavedState>(PlayerPrefs.GetString(SaveKey));

    private static int OrbitPassCredits => (int)IapLedger.GetProperty("OrbitPassCredits", Flags).GetValue(null);

    private static bool DeliverOrbitPass(string transaction) => (bool)IapLedger.GetMethod("Grant", Flags).Invoke(null,
        new[] { IapService.GetField("OrbitPassId", Flags).GetValue(null), transaction, (object)1 });

    private static void RecordWins(PantryGameplay game, int start, int end)
    {
        for (var level = start; level <= end; level++)
        {
            Set(game, "level", level);
            Call(game, "RecordBattlePassWin");
        }
    }
}
