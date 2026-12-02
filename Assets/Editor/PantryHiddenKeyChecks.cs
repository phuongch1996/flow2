using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run Tools/test-hidden-keys.py against actual gameplay, with only the ads adapter stubbed.
public static class PantryHiddenKeyChecks
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;

    public static void Run()
    {
        var preferences = new Dictionary<string, int?>();
        foreach (var key in new[] { "Pantry.Gold", "Pantry.Campaign.CurrentLevel", "Pantry.Mechanics.CurrentLevel",
            "Pantry.Booster.1", "Pantry.Booster.2", "Pantry.Booster.3", "Pantry.Booster.4" })
            preferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        var host = new GameObject("HIDDEN_KEY runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CampaignData(game);
            RevealAndCollect(game);
            LockIsolation(game);
            BoosterInteractions(game);
            IntroductionAndPreviews(game);
            AllCampaignConfigurations(game);
            Debug.Log("HIDDEN_KEY_CHECK PASS: " + assertions + " assertions; campaign budgets/dependencies, conceal/reveal/collect, lock isolation, boosters, intro, practice/previews and 2000 configurations.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("HIDDEN_KEY_CHECK FAIL: " + error);
        }
        finally
        {
            foreach (var item in preferences)
                if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save();
            UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static List<int> Levels()
    {
        var levels = Resources.Load<TextAsset>("FoodHuntMechanics064").text.Split('\n')
            .Where(row => row.Contains("|") && row.Split('|')[1].Trim().Split(',').Contains("HiddenKey"))
            .Select(row => int.Parse(row.Split('|')[0])).ToList();
        Require(levels.Count == 184, "Stored HiddenKey schedule changed"); levels.Add(501); return levels;
    }

    private static void CampaignData(PantryGameplay game)
    {
        Set(game, "practice", false);
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true); var splitLevels = 0;
        foreach (var level in Levels())
        {
            Call(game, "OpenLevel", level);
            var key = Keys(game).Single(); var code = ((int[])Get(game, "campaignKeyColors"))[key];
            var locked = OwnLocks(game); var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
            Require(locked.Count == 1 && code == 10000 + level, "Hidden key has no unique matching lock at " + level);
            var target = locked.Single(); var color = (int)Get(target.Block, "Color");
            Require((int)Get(target.Block, "LockCount") == 1 && target.Row == Lane(game, target.Lane).Count - 1 &&
                (int)Call(game, "BlockMechanicCount", target.Block) == 1, "Hidden lock blocks another plane or shares mechanics at " + level);
            Require(board[key] >= 0 && board[key] != color && hp[key] > 0 && (int)Call(game, "PixelOwner", key) == key &&
                !(bool)Call(game, "IsWoodCovered", key) && !(bool)Call(game, "IsCaveCovered", key), "Key overwrote a protected target at " + level);
            Require(!(bool)Call(game, "IsExposed", key) && (bool)Call(game, "IsHiddenKeyConcealed", key) &&
                Call(game, "DisplayPixelRule", key).ToString() == "Hidden", "Key starts visible at " + level);
            var baseline = boardType.GetMethod("Create", All).Invoke(null, new[] { (object)level, Get(game, "referenceProfile") });
            var expected = new int[((int[])Get(baseline, "Counts")).Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var block in lane) expected[(int)Get(block, "Item1")] += (int)Get(block, "Item2");
            Require(Supply(game).SequenceEqual(expected) && TargetBudget(game).SequenceEqual((int[])Get(baseline, "Counts")),
                "Hidden key placement changed per-color ammo/HP at " + level);
            if ((int)Get(target.Block, "Remaining") == 1) splitLevels++;
            var knife = Enumerable.Range(0, board.Length).Where(cell => ((Array)Get(game, "pixelRules")).GetValue(cell).ToString() == "Knife").DefaultIfEmpty(-1).First();
            if (knife >= 0)
            {
                if ((bool)Call(game, "IsExposed", knife)) Require(color != board[knife], "Hidden lock blocks exposed knife's cutter at " + level);
                else
                {
                    var wrap = Lanes(game).Cast<IEnumerable>().SelectMany(lane => lane.Cast<object>())
                        .Single(block => Get(block, "Rule").ToString() == "Wrapped");
                    Require(color == (int)Get(wrap, "Color"), "Deferred knife gets a new color dependency at " + level);
                }
            }
            // Check dependency using real game routes while every pixel of the
            // locked color remains, without spending any of its locked ammo.
            for (var cell = 0; cell < board.Length; cell++)
                if (cell != key && board[cell] != color) { board[cell] = -1; hp[cell] = 0; }
            Call(game, "RefreshOutside");
            Require((bool)Call(game, "IsExposed", key) && !(bool)Call(game, "IsHiddenKeyConcealed", key),
                "Key cannot reveal without locked-color ammo at " + level);
            Require((int)Get(Lane(game, target.Lane)[target.Row], "LockCount") == 1, "Reveal alone collects key at " + level);
        }
        Debug.Log("HIDDEN_KEY_CHECK campaign: 184 tagged levels + intro501; unique locks, buried keys, independent routes, wrap/knife ordering and unchanged budgets; one-ammo lock tails=" + splitLevels);
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 501);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        var inventory = (int[])Get(game, "boosterInventory"); for (var i = 1; i < inventory.Length; i++) inventory[i] = 10;
    }

    private static void RevealAndCollect(PantryGameplay game)
    {
        Fixture(game); var key = Keys(game).Single(); var locked = OwnLocks(game).Single();
        Require(key == 30 && (bool)Call(game, "IsHiddenKeyConcealed", key), "Intro key is not buried at center");
        var hiddenColor = (Color)Call(game, "GetPixelColor", key, ((int[])Get(game, "board"))[key]);
        Require(hiddenColor.Equals((Color)Get(game, "Sand")) && Call(game, "DisplayPixelRule", key).ToString() == "Hidden",
            "Hidden key leaks its color/key artwork before exposure");
        Require(!(bool)Call(game, "CanSendBlock", locked.Lane, locked.Row), "Hidden-key lock starts open");
        Set(game, "booster", EnumValue("Booster", "CherryPick"));
        Require(!(bool)Call(game, "CanSendBlock", locked.Lane, locked.Row), "Cherry Pick bypasses hidden-key lock");
        Set(game, "booster", EnumValue("Booster", "None"));
        Call(game, "DamagePixel", 39); Call(game, "RefreshOutside");
        Require(!(bool)Call(game, "IsHiddenKeyConcealed", key) && Call(game, "DisplayPixelRule", key).ToString() == "Key" &&
            (int)Get(Lane(game, locked.Lane)[locked.Row], "LockCount") == 1, "Exposure fails to reveal, or unlocks before key hit");
        Require(!((Color)Call(game, "GetPixelColor", key, 0)).Equals(hiddenColor), "Revealed key remains color-masked");
        ((int[])Get(game, "pixelHp"))[key] = 2;
        Call(game, "DamagePixel", key);
        Require((int)Get(Lane(game, locked.Lane)[locked.Row], "LockCount") == 1, "Partial key HP collects key early");
        Call(game, "DamagePixel", key);
        Require((int)Get(Lane(game, locked.Lane)[locked.Row], "LockCount") == 0 &&
            ((int[])Get(game, "campaignKeyColors"))[key] == -1 && ((int[])Get(game, "board"))[key] == -1,
            "Final key hit does not consume key and unlock matching plane");
        Require((bool)Call(game, "CanTransferBlock", locked.Lane, locked.Row), "Matching lock remains closed after collection");

        Fixture(game); key = Keys(game).Single(); Call(game, "DamagePixel", 39); Call(game, "RefreshOutside");
        ((int[])Get(game, "board"))[39] = 0; ((int[])Get(game, "pixelHp"))[39] = 1; Call(game, "RefreshOutside");
        Require(!(bool)Call(game, "IsExposed", key) && !(bool)Call(game, "IsHiddenKeyConcealed", key), "Revealed key hides again when path closes");
        Debug.Log("HIDDEN_KEY_CHECK reveal: question/color mask before exposure; key art on exposure; final HP collects once; reveal persists and Cherry Pick cannot bypass lock.");
    }

    private static void LockIsolation(PantryGameplay game)
    {
        foreach (var rule in new[] { "Key", "Knife", "Hammer" })
        {
            Fixture(game); var own = OwnLocks(game).Single(); var key = Keys(game).Single();
            var other = Block(1, 2); Set(other, "LockColor", 777); Set(other, "LockCount", 2); Lane(game, 2).Add(other);
            var wrapped = Block(1, 2, "Wrapped"); Lane(game, 2).Add(wrapped);
            var cell = 20; ((Array)Get(game, "pixelRules")).SetValue(EnumValue("PixelRule", rule), cell);
            ((int[])Get(game, "campaignKeyColors"))[cell] = 777;
            Call(game, "DamagePixel", cell);
            Require((int)Get(Lane(game, own.Lane)[own.Row], "LockCount") == 1, rule + " incorrectly opens hidden-key lock");
            if (rule == "Key") Require((int)Get(Lane(game, 2)[0], "LockCount") == 1, "Legacy key behavior was lost");
            Call(game, "DamagePixel", key);
            Require((int)Get(Lane(game, own.Lane)[own.Row], "LockCount") == 0 &&
                (int)Get(Lane(game, 2)[0], "LockCount") == (rule == "Key" ? 1 : 2), "Hidden key modifies unrelated lock code");
            if (rule != "Knife") Require(Get(Lane(game, 2)[1], "Rule").ToString() == "Wrapped", "Hidden key cuts aircraft wraps");
        }
    }

    private static void BoosterInteractions(PantryGameplay game)
    {
        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game); var key = Keys(game).Single(); var own = OwnLocks(game).Single();
            Call(game, "SendBlock", 0, 0);
            var trip = Trips(game)[0]; Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
            Require((int)Get(trip, "Target") >= 0 && (bool)Call(game, "IsHiddenKeyConcealed", key), "Booster fixture lacks flight/concealed key");
            Set(game, "booster", EnumValue("Booster", booster)); Call(game, "UseOnBoard", key);
            Require((int)Get(Lane(game, own.Lane)[own.Row], "LockCount") == 0 && Keys(game).Length == 0,
                booster + " fails to collect concealed key");
            Require(((int[])Get(game, "counts")).SequenceEqual(new[] { 0, 4 }) && Supply(game).SequenceEqual(new[] { 0, 4 }) &&
                ((int[])Get(game, "reservedHits")).All(hit => hit == 0), booster + " corrupts color budget or canceled flight");
            Require(((int[])Get(game, "boosterInventory"))[booster == "Gun" ? 3 : 4] == 9, booster + " consumed wrong inventory");
        }
        Fixture(game); for (var i = 0; i < 4; i++) Call(game, "SpendMatchingCapacity", 1);
        Require(OwnLocks(game).Count == 0, "Depleted locked plane remains");
        Call(game, "DamagePixel", Keys(game).Single()); Require(OwnLocks(game).Count == 0, "Key recreates depleted plane");
        Debug.Log("HIDDEN_KEY_CHECK boosters: concealed keys collected by Gun/UFO with exact ammo, inventory and canceled-shot accounting; no depleted-plane respawn.");
    }

    private static void IntroductionAndPreviews(PantryGameplay game)
    {
        Fixture(game); var sawReveal = false; var sawOpen = false; var sawFinal = false;
        Require((int)Get(game, "total") == 13 && ((int[])Get(game, "counts")).SequenceEqual(new[] { 9, 4 }), "Intro501 target/ammo budget differs");
        for (var turn = 0; turn < 1000 && !(bool)Get(game, "levelCleared"); turn++)
        {
            for (var lane = 0; lane < Lanes(game).Length; lane++) if ((bool)Call(game, "CanSendBlock", lane, 0)) Call(game, "SendBlock", lane, 0);
            foreach (var trip in Trips(game))
            { Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f); }
            Call(game, "Update");
            sawReveal |= Keys(game).Any(cell => !(bool)Call(game, "IsHiddenKeyConcealed", cell));
            sawOpen |= OwnLocks(game).Any(item => (int)Get(item.Block, "LockCount") == 0);
            if ((int)Get(game, "remaining") == 1 && Trips(game).Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            { sawFinal = true; Require(!(bool)Get(game, "levelCleared"), "Intro501 wins before last projectile"); }
        }
        Require(sawReveal && sawOpen && sawFinal && (bool)Get(game, "levelCleared") && Supply(game).All(ammo => ammo == 0),
            "Intro501 did not reveal/collect/unlock/win through real dispatcher/Update");
        Call(game, "Restart"); Require(Keys(game).Length == 1 && (bool)Call(game, "IsHiddenKeyConcealed", Keys(game).Single()) &&
            OwnLocks(game).Single().Block != null && (int)Get(OwnLocks(game).Single().Block, "LockCount") == 1, "Restart leaked reveal/unlock state");
        var lesson = EnumValue("Lesson", "HiddenKey"); Require(Convert.ToInt32(lesson) == 20 && Convert.ToInt32(EnumValue("Lesson", "Pipe")) == 19,
            "New practice lesson changed previous ordinals");
        Set(game, "practice", true); Call(game, "OpenLevel", 21);
        Require(Keys(game).Length == 1 && (bool)Call(game, "IsHiddenKeyConcealed", Keys(game).Single()) && TargetBudget(game).SequenceEqual(Supply(game)), "Practice21 hidden key setup is wrong");
        Call(game, "DamagePixel", Keys(game).Single()); Require((int)Get(OwnLocks(game).Single().Block, "LockCount") == 0, "Practice key collection still depends on reference-board mode");
        Set(game, "practice", false);
        foreach (var level in Levels())
        {
            Call(game, "OpenLevel", level); var parts = (Array)Get(game, "parts");
            var preview = Array.IndexOf(parts.Cast<object>().ToArray(), lesson); Require(preview > 0, "Hidden key preview missing at " + level);
            Set(game, "part", preview); Call(game, "Restart");
            Require(Keys(game).Length == 1 && TargetBudget(game).SequenceEqual(Supply(game)), "Hidden key preview changes budget at " + level);
        }
        Call(game, "OpenLevel", 1); Require(Keys(game).Length == 0 && Get(game, "hiddenKeyRevealed") == null && Get(game, "campaignKeyColors") == null,
            "Hidden key/map state leaks into ordinary level");
        Debug.Log("HIDDEN_KEY_CHECK intro: real reveal/collect/unlock/Update finish501; restart, Practice21 and all185 previews verified.");
    }

    private static void AllCampaignConfigurations(PantryGameplay game)
    {
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            Require((Keys(game).Length == 1) == (bool)Call(game, "HasRule", "HiddenKey"), "Hidden-key schedule mismatch at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Hidden key changed HP budget at " + level);
            Require(Get(game, "lesson").ToString() == "None", "Campaign entered demo at " + level);
            if (level % 500 == 0) Debug.Log("HIDDEN_KEY_CHECK configurations: " + level + "/2000");
        }
    }

    private sealed class Lock { public int Lane; public int Row; public object Block; }
    private static List<Lock> OwnLocks(PantryGameplay game)
    {
        var result = new List<Lock>(); var code = 10000 + (int)Get(game, "level");
        for (var lane = 0; lane < Lanes(game).Length; lane++)
            for (var row = 0; row < Lane(game, lane).Count; row++)
                if ((int)Get(Lane(game, lane)[row], "LockColor") == code) result.Add(new Lock { Lane = lane, Row = row, Block = Lane(game, lane)[row] });
        return result;
    }
    private static int[] Keys(PantryGameplay game) => ((Array)Get(game, "pixelRules")).Cast<object>()
        .Select((rule, cell) => new { Rule = rule.ToString(), Cell = cell }).Where(item => item.Rule == "HiddenKey").Select(item => item.Cell).ToArray();

    private static int[] Supply(PantryGameplay game)
    {
        var result = new int[((int[])Get(game, "counts")).Length];
        foreach (var b in Lanes(game).Cast<IEnumerable>().SelectMany(lane => lane.Cast<object>()).Concat(((Array)Get(game, "queue")).Cast<object>()))
        { var color = (int)Get(b, "Color"); if (color >= 0) result[color] += (int)Get(b, "Remaining"); }
        return result;
    }
    private static int[] TargetBudget(PantryGameplay game)
    {
        var result = new int[((int[])Get(game, "counts")).Length]; var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] >= 0 && (int)Call(game, "PixelOwner", cell) == cell) result[board[cell]] += hp[cell];
        foreach (var cave in (IEnumerable)Get(game, "pixelCaves"))
            if (!(bool)Get(cave, "Open")) foreach (var pixel in (IEnumerable)Get(cave, "Pixels")) result[(int)Get(pixel, "Color")] += (int)Get(pixel, "Hp");
        return result;
    }
    private static Array Lanes(PantryGameplay game) => (Array)Get(game, "pending");
    private static IList Lane(PantryGameplay game, int lane) => (IList)Lanes(game).GetValue(lane);
    private static IList Trips(PantryGameplay game) => (IList)Get(game, "workerTrips");
    private static Type Nested(string name) => typeof(PantryGameplay).GetNestedType(name, All);
    private static object EnumValue(string type, string name) => Enum.Parse(Nested(type), name);
    private static object Block(int color, int ammo, string rule = "Normal") => Activator.CreateInstance(Nested("AntBlock"), All, null,
        new[] { (object)color, ammo, EnumValue("BlockRule", rule) }, null);
    private static object Get(object target, string field) => target.GetType().GetField(field, All)?.GetValue(target)
        ?? target.GetType().GetProperty(field, All)?.GetValue(target);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, All).SetValue(target, value);
    private static object Call(object target, string name, params object[] args)
    {
        try { return target.GetType().GetMethod(name, All).Invoke(target, args); }
        catch (TargetInvocationException error) { throw new Exception(name + " failed", error.InnerException); }
    }
    private static void Require(bool condition, string message)
    { assertions++; if (!condition) throw new InvalidOperationException(message); }
}
