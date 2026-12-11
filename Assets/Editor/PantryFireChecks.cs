using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run Tools/test-fire.py against actual gameplay, with only the ads adapter stubbed.
public static class PantryFireChecks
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
        var host = new GameObject("FIRE runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CampaignData(game);
            FireOnlyAndRoutes(game);
            SimultaneousShots(game);
            BoosterInteractions(game);
            IntroductionAndPreviews(game);
            AllCampaignConfigurations(game);
            Debug.Log("FIRE_CHECK PASS: " + assertions + " assertions; fire/ice budgets, exclusive targeting, HP, routes, simultaneous projectiles, boosters, intro, practice/previews and 2000 configurations.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("FIRE_CHECK FAIL: " + error);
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

    private static List<int> FireLevels()
    {
        var levels = Resources.Load<TextAsset>("FoodHuntLevelStats064").text.Split('\n')
            .Where(row => row.Contains("|") && row.Split('|')[1].Split(';').Any(color => color.StartsWith("65:")))
            .Select(row => int.Parse(row.Split('|')[0])).ToList();
        Require(levels.Count == 191, "Original fire profile count changed");
        levels.Add(421); return levels;
    }

    private static void CampaignData(PantryGameplay game)
    {
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true);
        Set(game, "practice", false);
        foreach (var level in FireLevels())
        {
            Call(game, "OpenLevel", level);
            var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
            var walls = Ice(game); Require(walls.Length > 0, "Ice missing at " + level);
            var baseline = boardType.GetMethod("Create", All).Invoke(null, new[] { (object)level, Get(game, "referenceProfile") });
            var expected = new int[((int[])Get(baseline, "Counts")).Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var block in lane) expected[(int)Get(block, "Item1")] += (int)Get(block, "Item2");
            Require(Supply(game).SequenceEqual(expected), "Fire setup changed color ammo at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(baseline, "Counts")), "Fire setup changed target HP at " + level);
            var fireAmmo = 0;
            foreach (var b in Lanes(game).Cast<IEnumerable>().SelectMany(lane => lane.Cast<object>()))
            {
                var color = (int)Get(b, "Color"); var isFire = (bool)Call(game, "IsFireChannel", color);
                Require((Get(b, "Rule").ToString() == "Fire") == isFire, "Wrong plane assigned fire targeting at " + level);
                if (!isFire) continue;
                Require((int)Call(game, "BlockMechanicCount", b) == 1, "Fire plane carries another mechanic at " + level);
                fireAmmo += (int)Get(b, "Remaining");
            }
            Require(fireAmmo == walls.Sum(cell => hp[cell]), "Fire ammo does not match ice HP at " + level);
            foreach (var cell in walls)
            {
                Require(board[cell] >= 0 && hp[cell] > 0 && (bool)Call(game, "IsFireChannel", board[cell]), "Invalid ice target at " + level);
                Require(!(bool)Call(game, "CanEat", cell, EnumValue("BlockRule", "Normal")), "Normal plane eats ice at " + level);
                if (!(bool)Call(game, "IsWoodCovered", cell))
                    Require((bool)Call(game, "CanEat", cell, EnumValue("BlockRule", "Fire")), "Fire cannot eat uncovered ice at " + level);
            }
        }
        Debug.Log("FIRE_CHECK campaign: 191 stored fire profiles + intro421 preserve target HP and aircraft ammo; fire targeting and one-mechanic rules checked.");
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 421);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        var inventory = (int[])Get(game, "boosterInventory");
        for (var i = 1; i < inventory.Length; i++) inventory[i] = 10;
    }

    private static void FireOnlyAndRoutes(PantryGameplay game)
    {
        Fixture(game);
        Require(!(bool)Call(game, "IsExposed", 31), "Center pixel is not behind ice wall");
        foreach (var rule in Enum.GetValues(Nested("BlockRule")))
            Require((bool)Call(game, "CanEat", 40, rule) == (rule.ToString() == "Fire"), "Wrong aircraft type can break ice: " + rule);
        Call(game, "PlaceWorkerBlock", Block(1, 3));
        var ordinary = Trips(game)[0]; Set(ordinary, "Ready", -1f); Set(ordinary, "NextShot", -1f);
        Call(game, "FindNextBites");
        Require((int)Get(ordinary, "Target") == -1 && (int)Get(((Array)Get(game, "queue")).GetValue(0), "Remaining") == 3,
            "An ordinary same-color plane spent ammo on ice");

        Fixture(game); Call(game, "SendBlock", 1, 0);
        var fire = Trips(game)[0]; var hp = (int[])Get(game, "pixelHp");
        for (var hit = 1; hit <= 3; hit++)
        {
            Set(fire, "Ready", -1f); Set(fire, "NextShot", -1f); Call(game, "FindNextBites");
            Require((int)Get(fire, "Target") == 40, "Fire did not aim at reachable front ice wall");
            Set(game, "boardTextureDirty", false); Set(fire, "Hit", -1f); Set(fire, "NextShot", float.PositiveInfinity);
            Call(game, "Update");
            Require(hp[40] == 3 - hit && ((int[])Get(game, "counts"))[1] == 17 - hit, "Fire shot did not remove exactly one ice HP");
            Require((bool)Get(game, "boardTextureDirty"), "Ice HP display was not invalidated after hit");
            Require((bool)Call(game, "IsExposed", 31) == (hit == 3), "Ice opens its route before zero HP or stays blocked afterward");
        }
        Require((int)Get(game, "remaining") == 12, "Multi-HP ice reduced target count more than once");

        Fixture(game); Call(game, "SendBlock", 0, 0);
        for (var i = 0; i < 12; i++) Step(game);
        Require(((int[])Get(game, "counts"))[0] == 1 && ((int[])Get(game, "counts"))[1] == 17,
            "Normal plane shot enclosed pixel or ice before fire opened the wall");
        var stalled = Trips(game).Cast<object>().Single(trip => !(bool)Get(trip, "Exiting"));
        Require((int)Get(stalled, "Target") == -1, "Normal plane targets through closed wall");
        var frozen = Lane(game, 1)[0]; Set(frozen, "FrozenRemaining", 1); Lane(game, 1)[0] = frozen;
        Require(!(bool)Call(game, "CanSendBlock", 1, 0), "Fire plane bypasses its freeze counter");
        Debug.Log("FIRE_CHECK runtime: only fire targets ice; three hits open front wall exactly once; ordinary plane waits for enclosed pixel.");
    }

    private static void SimultaneousShots(PantryGameplay game)
    {
        Fixture(game); Lane(game, 1).Clear();
        foreach (var ammo in new[] { 1, 1, 1, 14 }) Lane(game, 1).Add(Block(1, ammo, "Fire"));
        for (var i = 0; i < 4; i++) Call(game, "SendBlock", 1, 0);
        foreach (var trip in Trips(game)) { Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); }
        Call(game, "FindNextBites");
        Require(Trips(game).Cast<object>().Count(trip => (int)Get(trip, "Target") == 40) == 3,
            "Ice reserved-hit limit overbooks or underbooks its three HP");
        Require(((int[])Get(game, "reservedHits"))[40] == 3, "Ice reservation count is wrong");
        foreach (var trip in Trips(game)) { Set(trip, "Hit", -1f); Set(trip, "NextShot", float.PositiveInfinity); }
        Call(game, "Update");
        Require(((int[])Get(game, "pixelHp"))[40] == 0 && (int)Get(game, "remaining") == 12,
            "Concurrent hits destroyed the wall more than once");
        Require(((int[])Get(game, "counts"))[1] == 13 && ((int[])Get(game, "reservedHits")).All(hit => hit == 0),
            "Concurrent ice hits lost ammo/HP or left reservations");
        Require((bool)Call(game, "IsExposed", 31), "Concurrent wall destruction did not refresh route");
    }

    private static void BoosterInteractions(PantryGameplay game)
    {
        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game); Call(game, "SendBlock", 1, 0);
            var fire = Trips(game)[0]; Set(fire, "Ready", -1f); Set(fire, "NextShot", -1f); Call(game, "FindNextBites");
            Require((int)Get(fire, "Target") == 40, "Booster fixture has no in-flight fire shot");
            var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
            var expected = ((int[])Get(game, "counts")).ToArray();
            var blast = new RectInt(3, 3, 4, 4);
            for (var cell = 0; cell < board.Length; cell++)
                if (board[cell] >= 0 && (booster == "Ufo" ? board[cell] == 1 :
                    blast.Contains(new Vector2Int(cell % 9, cell / 9)))) expected[board[cell]] -= hp[cell];
            Set(game, "booster", EnumValue("Booster", booster)); Call(game, "UseOnBoard", 40);
            Require(((int[])Get(game, "counts")).SequenceEqual(expected) && Supply(game).SequenceEqual(expected),
                booster + " did not charge exact ice/normal ammo after canceling fire shot");
            Require(((int[])Get(game, "reservedHits")).All(hit => hit == 0), booster + " left canceled fire reservations");
            Require(((int[])Get(game, "boosterInventory"))[booster == "Gun" ? 3 : 4] == 9, booster + " consumed wrong inventory");
            if (booster == "Ufo") Require(Ice(game).Length == 0 && expected[0] == 5, "UFO did not isolate fire channel");
        }
        Fixture(game); Lane(game, 1).Insert(0, Block(0, 1));
        Set(game, "booster", EnumValue("Booster", "CherryPick")); Call(game, "SendBlock", 1, 1);
        Require(Trips(game).Count == 1 && Get(Trips(game)[0], "Rule").ToString() == "Fire" &&
            ((int[])Get(game, "boosterInventory"))[2] == 9, "Cherry Pick lost fire rule or charged incorrectly");
        Debug.Log("FIRE_CHECK boosters: Gun/UFO cancel in-flight fire safely and spend exact color HP; Cherry Pick retains fire targeting.");
    }

    private static void IntroductionAndPreviews(PantryGameplay game)
    {
        Fixture(game);
        Require((int)Get(game, "total") == 13 && Ice(game).Length == 8 &&
            ((int[])Get(game, "counts")).SequenceEqual(new[] { 5, 17 }), "Intro421 HP and target budgets differ");
        Call(game, "SendBlock", 0, 0);
        for (var turn = 0; turn < 12; turn++) Step(game);
        Call(game, "SendBlock", 1, 0);
        var sawFinalShot = false; var sawRetarget = false;
        for (var turn = 0; turn < 1000 && !(bool)Get(game, "levelCleared"); turn++)
        {
            Step(game);
            sawRetarget |= Trips(game).Cast<object>().Any(trip => Get(trip, "Rule").ToString() == "Normal" && (int)Get(trip, "Target") == 31);
            if ((int)Get(game, "remaining") == 1 && Trips(game).Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            { sawFinalShot = true; Require(!(bool)Get(game, "levelCleared"), "Fire intro wins before final projectile"); }
        }
        Require(sawFinalShot && sawRetarget && (bool)Get(game, "levelCleared"), "Fire intro did not finish through actual dispatch/Update and cache refresh");
        Require(Supply(game).All(ammo => ammo == 0) && ((int[])Get(game, "counts")).All(hp => hp == 0), "Fire intro left ammo/targets");
        Call(game, "Restart");
        Require(Ice(game).Length == 8 && (int)Get(game, "remaining") == 13 && ((int[])Get(game, "pixelHp"))[40] == 3,
            "Restart does not restore ice walls and HP");
        var lesson = EnumValue("Lesson", "FireAnts");
        Set(game, "practice", true); Call(game, "OpenLevel", Convert.ToInt32(lesson) + 1);
        Require(Ice(game).Length == 8 && TargetBudget(game).SequenceEqual(Supply(game)) && (int)Get(game, "total") == 13,
            "Practice still uses one-cell prototype or miscounts multi-HP walls");
        Set(game, "practice", false);
        foreach (var level in FireLevels())
        {
            Call(game, "OpenLevel", level);
            var parts = (Array)Get(game, "parts"); var preview = Array.IndexOf(parts.Cast<object>().ToArray(), lesson);
            Require(preview > 0, "Fire lesson preview is missing at " + level);
            Set(game, "part", preview); Call(game, "Restart");
            Require(Ice(game).Length == 8 && TargetBudget(game).SequenceEqual(Supply(game)) && (int)Get(game, "remaining") == 13,
                "Fire preview budget/layout failed at " + level);
        }
        Call(game, "OpenLevel", 1); Require(Ice(game).Length == 0, "Ice leaked into ordinary level");
        Debug.Log("FIRE_CHECK intro: normal plane waits, fire opens route, cached plane retargets; real Update wins421 with exact ammo; reset/practice/all192 previews checked.");
    }

    private static void AllCampaignConfigurations(PantryGameplay game)
    {
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Target HP mismatch at " + level);
            var targets = ((int[])Get(game, "board")).Select((color, cell) => new { color, cell })
                .Count(item => item.color >= 0 && (int)Call(game, "PixelOwner", item.cell) == item.cell);
            foreach (var cave in (IEnumerable)Get(game, "pixelCaves"))
                if (!(bool)Get(cave, "Open")) targets += ((Array)Get(cave, "Pixels")).Length;
            Require(targets == (int)Get(game, "remaining"), "Logical target count mismatch at " + level);
            Require(Get(game, "lesson").ToString() == "None", "Campaign entered demo at " + level);
            if (level % 500 == 0) Debug.Log("FIRE_CHECK configurations: " + level + "/2000");
        }
    }

    private static void Step(PantryGameplay game)
    {
        foreach (var trip in Trips(game))
        { Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f); }
        Call(game, "Update");
    }
    private static int[] Ice(PantryGameplay game) => ((Array)Get(game, "pixelRules")).Cast<object>()
        .Select((rule, cell) => new { Rule = rule.ToString(), Cell = cell }).Where(item => item.Rule == "Ice").Select(item => item.Cell).ToArray();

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
