using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class PantryBattlePassChecks
{
    [Serializable] private sealed class SavedState { public int apples; public int bank; public int freeClaims; public bool premium; }
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static int count;
    static void Check(bool value, string label) { count++; if (!value) throw new Exception(label); }
    static object Call(object game, string name, params object[] args) => game.GetType().GetMethod(name, Flags).Invoke(game, args);
    static void Set(object game, string name, object value) => game.GetType().GetField(name, Flags).SetValue(game, value);
    public static void Run()
    {
        // This runner uses a separate project/company so these preferences are test-only.
        var host = new GameObject("BattlePassChecks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 36);
            PlayerPrefs.SetInt("Pantry.Gold", 100);
            Set(game, "level", 36);
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            var season = DateTime.UtcNow.ToString("yyyy-MM");
            Check(!(bool)Call(game, "ClaimBattlePassReward", 1, false, season), "Cannot claim unearned tier");
            Call(game, "RecordBattlePassWin");
            Call(game, "RecordBattlePassWin");
            var state = JsonUtility.FromJson<SavedState>(PlayerPrefs.GetString("Pantry.BattlePass.v1"));
            Check(state.apples == 10, "Duplicate win must not count twice");
            Check(!(bool)Call(game, "ClaimBattlePassReward", 1, true, season), "Premium requires entitlement");
            Check(!(bool)Call(game, "ClaimBattlePassReward", 0, false, season), "Reject tier zero");
            Check(!(bool)Call(game, "ClaimBattlePassReward", 31, false, season), "Reject out of range tier");
            Check(!(bool)Call(game, "ClaimBattlePassReward", 1, false, "old"), "Reject stale season");
            Check((bool)Call(game, "ClaimBattlePassReward", 1, false, season), "Free claim succeeds");
            Check(PlayerPrefs.GetInt("Pantry.Gold") == 160, "Free reward credited");
            Check(!(bool)Call(game, "ClaimBattlePassReward", 1, false, season), "No duplicate claim");
            Set(game, "battlePass", null);
            Check(!(bool)Call(game, "ClaimBattlePassReward", 1, false, season), "Claim survives reload");
            Check(!game.GrantVerifiedBattlePassPremium("old"), "Stale receipt rejected");
            Check(game.GrantVerifiedBattlePassPremium(season), "Verified entitlement accepted");
            Check(!game.GrantVerifiedBattlePassPremium(season), "Entitlement idempotent");
            Check((bool)Call(game, "ClaimBattlePassReward", 1, true, season), "Retroactive premium claim");
            Check(PlayerPrefs.GetInt("Pantry.Gold") == 385, "Premium reward credited");
            Set(game, "level", 37); Set(game, "practice", true); Call(game, "RecordBattlePassWin");
            state = JsonUtility.FromJson<SavedState>(PlayerPrefs.GetString("Pantry.BattlePass.v1"));
            Check(state.apples == 10, "Practice gives no progress");
            Set(game, "practice", false);
            PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 50); Call(game, "RecordBattlePassWin");
            state = JsonUtility.FromJson<SavedState>(PlayerPrefs.GetString("Pantry.BattlePass.v1"));
            Check(state.apples == 10, "Replayed campaign gives no progress");
            PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 37);
            for (int level = 37; level <= 65; level++) { Set(game,"level",level); Call(game,"RecordBattlePassWin"); }
            state = JsonUtility.FromJson<SavedState>(PlayerPrefs.GetString("Pantry.BattlePass.v1"));
            Check(state.apples == 300 && state.bank == 0, "30 tiers filled without premature bank credit");
            Check(!(bool)Call(game, "ClaimBattlePassBank", season), "Cannot claim incomplete bank");
            for (int level = 66; level <= 115; level++) { Set(game,"level",level); Call(game,"RecordBattlePassWin"); }
            Check((bool)Call(game, "ClaimBattlePassBank", season), "Full premium bank claim");
            Check(!(bool)Call(game, "ClaimBattlePassBank", season), "Bank only once");
            var before = PlayerPrefs.GetInt("Pantry.Gold");
            Call(game, "EnsureBattlePass", DateTime.UtcNow.AddMonths(1));
            state = JsonUtility.FromJson<SavedState>(PlayerPrefs.GetString("Pantry.BattlePass.v1"));
            Check(state.apples == 0 && !state.premium && state.freeClaims == 0, "New season resets progress and entitlement");
            Check(PlayerPrefs.GetInt("Pantry.Gold") > before, "Old earned rewards auto-collected");
            var after = PlayerPrefs.GetInt("Pantry.Gold");
            Call(game, "EnsureBattlePass", DateTime.UtcNow.AddMonths(1));
            Call(game, "EnsureBattlePass", DateTime.UtcNow);
            Check(PlayerPrefs.GetInt("Pantry.Gold") == after, "Rollover is idempotent and clock rollback does not pay twice");
            Check(Resources.Load<Texture2D>("PantryUI/BattlePass/apple") != null, "Apple artwork imported");
            Check(Resources.Load<Texture2D>("PantryUI/BattlePass/plate") != null, "Plate artwork imported");
            Debug.Log("BATTLE_PASS_CHECK PASS: " + count + " assertions");
        }
        catch (Exception e) { code = 1; Debug.LogError("BATTLE_PASS_CHECK FAIL: " + e); }
        finally { UnityEngine.Object.DestroyImmediate(host); EditorApplication.Exit(code); }
    }
}
