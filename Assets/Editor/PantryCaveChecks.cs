using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run with Tools/test-caves.py. Uses the actual runtime through reflection so the
// checks do not require public production APIs or a test-only gameplay branch.
public static class PantryCaveChecks
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    private static readonly int[] StoredCells = { 16, 17, 23, 24 };
    private static readonly int[] StoredColors = { 0, 1, 0, 1 };
    private static readonly int[] StoredHp = { 1, 2, 1, 3 };

    public static void Run()
    {
        var preferences = new SavedPreferences();
        var host = new GameObject("Cave runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CampaignData(game);
            IntroductionThroughDispatcher(game);
            TargetingAndRestoration(game);
            GuardHitPoints(game);
            SimultaneousProjectiles(game);
            BoosterIsolation(game);
            PendingVictory(game);
            ResetAndPractice(game);
            CampaignConfigurationSmoke(game);
            Debug.Log("CAVE_CHECK PASS: " + assertions + " assertions; 2000 campaign configurations, 164 scheduled cave levels (including introduction 211); runtime targeting, boosters, guards, projectile batching, victory and reset.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("CAVE_CHECK FAIL: " + error);
        }
        finally
        {
            preferences.Restore();
            UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void IntroductionThroughDispatcher(PantryGameplay game)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", 211);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        var sawCaveOpen = false; var sawLastProjectile = false; var waitedForExit = false;
        for (var turn = 0; turn < 100 && !(bool)Get(game, "levelCleared"); turn++)
        {
            var lanes = (Array)Get(game, "pending");
            for (var lane = 0; lane < lanes.Length; lane++)
                if ((bool)Call(game, "CanSendBlock", lane, 0)) Call(game, "SendBlock", lane, 0);
            var trips = (IList)Get(game, "workerTrips");
            foreach (var trip in trips)
            {
                Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f);
                Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f);
            }
            Call(game, "Update");
            sawCaveOpen |= (bool)Get(Caves(game)[0], "Open");
            if ((int)Get(game, "remaining") == 1 && trips.Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            {
                sawLastProjectile = true;
                Require(!(bool)Get(game, "levelCleared"), "Intro won while its final projectile was still in flight");
            }
            if ((int)Get(game, "remaining") == 0 && trips.Count > 0)
            {
                waitedForExit = true;
                Require(!(bool)Get(game, "levelCleared"), "Intro won before aircraft/projectile cleanup completed");
            }
        }
        Require((bool)Get(game, "levelCleared"), "Intro 211 cannot be completed through SendBlock/Update");
        Require(sawCaveOpen && sawLastProjectile && waitedForExit, "Intro simulation did not exercise cave opening/final projectile/cleanup timing");
        Require(((int[])Get(game, "counts")).All(count => count == 0) && Supply(game).All(count => count == 0),
            "Intro victory left unspent target/ammunition budget");
        Debug.Log("CAVE_CHECK intro: real dispatcher and Update complete level 211; final projectile and aircraft cleanup delay victory.");
    }

    private static void CampaignData(PantryGameplay game)
    {
        var schedule = Resources.Load<TextAsset>("FoodHuntMechanics064").text.Split('\n');
        var levels = schedule.Where(line => line.Contains("|"))
            .Where(line => line.Split('|')[1].Trim().Split(',').Contains("Cave"))
            .Select(line => int.Parse(line.Split('|')[0])).ToList();
        Require(levels.Count == 164, "Expected 164 extracted Cave schedule entries");
        if (!levels.Contains(211)) levels.Add(211);
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true);
        foreach (var level in levels)
        {
            Set(game, "practice", false);
            Call(game, "OpenLevel", level);
            var baseline = boardType.GetMethod("Create", All).Invoke(null,
                new[] { (object)level, Get(game, "referenceProfile") });
            var expected = (int[])Get(baseline, "Counts");
            var caves = Caves(game).Cast<object>().Where(cave => (bool)Get(cave, "IsRegular")).ToArray();
            Require(caves.Length > 0, "Campaign cave missing at level " + level);
            var budget = TargetBudget(game);
            Require(budget.SequenceEqual(expected), "Per-color HP changed at level " + level);
            Require(((int[])Get(game, "counts")).SequenceEqual(expected), "Count budget changed at level " + level);
            var supply = Supply(game);
            var expectedSupply = new int[expected.Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var block in lane)
                    expectedSupply[(int)Get(block, "Item1")] += (int)Get(block, "Item2");
            Require(supply.SequenceEqual(expectedSupply), "Aircraft ammo changed at level " + level);
            var stored = new HashSet<int>();
            foreach (var cave in caves)
            {
                Require(!(bool)Get(cave, "Open"), "Cave starts open at level " + level);
                var guards = (int[])Get(cave, "Blockers");
                Require(guards.Length >= 1 && guards.Length <= 3, "Invalid marked guard count at " + level);
                foreach (var pixel in (IEnumerable)Get(cave, "Pixels"))
                {
                    var cell = (int)Get(pixel, "Cell");
                    Require(stored.Add(cell), "Overlapping dormant targets at " + level);
                    Require(Board(game)[cell] == -1 && Hp(game)[cell] == 0, "Dormant target remains active at " + level);
                    Require((bool)Call(game, "IsCaveCovered", cell), "Dormant cell not covered at " + level);
                    Require(guards.All(guard => Board(game)[guard] == (int)Get(pixel, "Color")),
                        "Production cave introduced a guard color dependency at " + level);
                }
                foreach (var guard in guards)
                    Require(Board(game)[guard] >= 0 && Hp(game)[guard] > 0,
                        "Marked guard is not a live pixel at " + level);
            }
            Require(LogicalTargets(game) == (int)Get(game, "remaining"), "Remaining count excludes dormant targets at " + level);
            if (level == 211)
            {
                Require(LogicalTargets(game) == 13 && expected.Length == 2, "Intro 211 must remain a small two-color, 13-target level");
                Require(caves.Length == 1, "Intro 211 should contain one cave");
            }
        }
        Debug.Log("CAVE_CHECK campaign: " + levels.Count + " levels preserve per-color HP, aircraft ammo and dormant target counts.");
    }

    private static void CampaignConfigurationSmoke(PantryGameplay game)
    {
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            Require(Get(game, "lesson").ToString() == "None", "Campaign main board no longer selects Lesson.None at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Campaign color HP budget mismatch at " + level);
            Require(LogicalTargets(game) == (int)Get(game, "remaining"), "Campaign remaining targets mismatch at " + level);
            Require(Caves(game).Cast<object>().Count(cave => (bool)Get(cave, "IsRegular")) ==
                ((bool)Call(game, "HasRule", "Cave") ? 1 : 0), "Cave leaked into an untagged level " + level);
            if (level % 500 == 0) Debug.Log("CAVE_CHECK configuration smoke: " + level + "/2000");
        }
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", 211);
        Call(game, "ResetCaves");
        Call(game, "ResetWood");
        typeof(PantryGameplay).GetProperty("Size", All).SetValue(game, 7);
        var board = Enumerable.Repeat(-1, 49).ToArray();
        var hp = new int[49];
        for (var i = 0; i < StoredCells.Length; i++)
        { board[StoredCells[i]] = StoredColors[i]; hp[StoredCells[i]] = StoredHp[i]; }
        board[15] = board[18] = board[40] = 0;
        hp[15] = 2; hp[18] = hp[40] = 1;
        Set(game, "board", board); Set(game, "pixelHp", hp);
        Set(game, "pixelRules", Array.CreateInstance(Nested("PixelRule"), 49));
        Set(game, "pixelOwners", null); Set(game, "bigWidths", null); Set(game, "bigHeights", null);
        Set(game, "bigPixel", -1); Set(game, "counts", new[] { 6, 5 });
        Set(game, "reservedHits", new int[49]); Set(game, "total", 7); Set(game, "remaining", 7);
        Set(game, "lesson", Enum.Parse(Nested("Lesson"), "None"));
        Set(game, "levelCleared", false); Set(game, "atHome", false);
        Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        Set(game, "lockedClampBays", 0); Set(game, "booster", Rule("Booster", "None"));
        ((IList)Get(game, "workerTrips")).Clear();
        var queue = (Array)Get(game, "queue"); Array.Clear(queue, 0, queue.Length);
        var lanes = (Array)Get(game, "pending");
        foreach (IList lane in lanes) lane.Clear();
        ((IList)lanes.GetValue(0)).Add(Block(0, 6));
        ((IList)lanes.GetValue(1)).Add(Block(1, 5));
        Call(game, "AddPixelCave", 16, 2, 2, new[] { 15, 18 });
        Call(game, "UpdateBoardView");
        Call(game, "RefreshOutside");
        Require(Caves(game).Count == 1 && TargetBudget(game).SequenceEqual(new[] { 6, 5 }), "Fixture setup lost target HP");
    }

    private static void TargetingAndRestoration(PantryGameplay game)
    {
        Fixture(game);
        Call(game, "PlaceWorkerBlock", Block(1, 5));
        var trip = ((IList)Get(game, "workerTrips"))[0];
        Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f);
        Call(game, "FindNextBites");
        Require((int)Get(trip, "Target") == -1, "Aircraft can target dormant cave pixels");
        var routes = (int[])Get(game, "routeDistance");
        foreach (var cell in StoredCells)
            Require(routes[(cell / 7 + 1) * 9 + cell % 7 + 1] < 0, "Closed cave is traversable");
        ClearGuard(game, 15); ClearGuard(game, 18);
        Require(!(bool)Get(Caves(game)[0], "Open"), "Cave opened before projectile batch refresh");
        Call(game, "RefreshOutside");
        Restored(game);
        Call(game, "FindNextBites");
        Require(StoredCells.Contains((int)Get(trip, "Target")), "Aircraft does not resume targeting restored cave pixels");
        Require(!(bool)Call(game, "OpenReadyCaves"), "Already open cave restored twice");
        Debug.Log("CAVE_CHECK targeting: closed cells block movement/shots; stored HP and targeting restore once after guards fall.");
    }

    private static void GuardHitPoints(PantryGameplay game)
    {
        Fixture(game);
        var initial = (int)Get(game, "remaining");
        Call(game, "DamagePixel", 15);
        Require(Hp(game)[15] == 1 && (int)Get(game, "remaining") == initial,
            "Guard HP damage incorrectly counts as destruction");
        ClearGuard(game, 18); Call(game, "RefreshOutside");
        Require(!(bool)Get(Caves(game)[0], "Open"), "Cave opened with a surviving marked guard HP");
        ClearGuard(game, 15); Call(game, "RefreshOutside");
        Restored(game);
        Require((int)Get(game, "remaining") == 5, "Opening changed logical target count");
    }

    private static void SimultaneousProjectiles(PantryGameplay game)
    {
        Fixture(game);
        Call(game, "DamagePixel", 15);
        foreach (var target in new[] { 15, 18 })
        {
            Call(game, "PlaceWorkerBlock", Block(0, 1));
            var trips = (IList)Get(game, "workerTrips");
            var trip = trips[trips.Count - 1];
            Set(trip, "Target", target); Set(trip, "Hit", -1f);
            Set(trip, "Exiting", true); Set(trip, "ExitEnd", float.PositiveInfinity);
            ((int[])Get(game, "reservedHits"))[target] = 1;
        }
        Set(game, "hasTargets", true);
        Call(game, "Update");
        Restored(game);
        Require(((int[])Get(game, "reservedHits")).All(value => value == 0), "Projectile reservations leaked across cave opening");
        Require((int)Get(game, "remaining") == 5 && !(bool)Get(game, "levelCleared"),
            "Final guard projectiles caused premature victory or double count");
        Debug.Log("CAVE_CHECK projectile batch: two last guards hit in one Update; cave restores once without reserved-hit leaks.");
    }

    private static void BoosterIsolation(PantryGameplay game)
    {
        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game);
            Set(game, "booster", Rule("Booster", booster));
            Call(game, "UseOnBoard", StoredCells[0]);
            Require(TargetBudget(game).SequenceEqual(new[] { 6, 5 }), booster + " directly damaged a dormant target");
            Require(Get(game, "booster").ToString() == booster, booster + " consumed on an invalid dormant target");
            var inventory = (int[])Get(game, "boosterInventory");
            for (var i = 1; i < inventory.Length; i++) inventory[i] = 2;
            Call(game, "UseOnBoard", 15);
            foreach (var pixel in (IEnumerable)Get(Caves(game)[0], "Pixels"))
            {
                var cell = (int)Get(pixel, "Cell");
                Require((bool)Get(Caves(game)[0], "Open") ? Hp(game)[cell] == (int)Get(pixel, "Hp") : Board(game)[cell] == -1,
                    booster + " damaged a dormant or newly opened target in the same action");
            }
            if (booster == "Ufo") Restored(game);
        }
        Debug.Log("CAVE_CHECK boosters: Gun/UFO ignore dormant cells and do not retroactively damage targets opened by their own action.");
    }

    private static void PendingVictory(PantryGameplay game)
    {
        Fixture(game);
        ClearGuard(game, 15); ClearGuard(game, 18); ClearGuard(game, 40);
        Set(game, "remaining", 0); // Exercise the live-board recount fallback.
        Call(game, "CheckLevelClear");
        Require(!(bool)Get(game, "levelCleared"), "Victory ignored unopened stored pixels");
        Require((int)Get(game, "remaining") == 4, "Victory recount omitted dormant targets");
        Call(game, "RefreshOutside");
        Restored(game);
        foreach (var cell in StoredCells) ClearGuard(game, cell);
        Call(game, "CheckLevelClear");
        Require((bool)Get(game, "levelCleared"), "Level cannot win after stored pixels are destroyed");
    }

    private static void ResetAndPractice(PantryGameplay game)
    {
        Fixture(game);
        Call(game, "OpenLevel", 1);
        Require(Caves(game).Count == 0, "Caves leaked into a subsequent ordinary campaign level");
        Set(game, "practice", true);
        var caveLesson = Enum.Parse(Nested("Lesson"), "Cave");
        Call(game, "OpenLevel", Convert.ToInt32(caveLesson) + 1);
        Require(Caves(game).Count == 1, "Practice cave still uses a rescue-plane prototype");
        Require(TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Practice cave changed color HP budget");
        Set(game, "practice", false);
        Call(game, "OpenLevel", 211);
        var parts = (Array)Get(game, "parts");
        var preview = Array.IndexOf(parts.Cast<object>().ToArray(), caveLesson);
        Require(preview > 0, "Cave introduction has no mechanic preview");
        Set(game, "part", preview); Call(game, "Restart");
        Require(Caves(game).Count == 1, "Mechanic preview has no actual cave");
        Set(game, "part", 0); Call(game, "Restart");
        Require(Caves(game).Count == 1 && !(bool)Get(Caves(game)[0], "Open"), "Restart did not reset the campaign cave");
    }

    private static int[] TargetBudget(PantryGameplay game)
    {
        var budget = new int[((int[])Get(game, "counts")).Length];
        var board = Board(game); var hp = Hp(game);
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] >= 0 && (int)Call(game, "PixelOwner", cell) == cell) budget[board[cell]] += hp[cell];
        foreach (var cave in Caves(game))
            if (!(bool)Get(cave, "Open"))
                foreach (var pixel in (IEnumerable)Get(cave, "Pixels"))
                    budget[(int)Get(pixel, "Color")] += (int)Get(pixel, "Hp");
        return budget;
    }

    private static int LogicalTargets(PantryGameplay game)
    {
        var count = 0; var board = Board(game);
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] >= 0 && (int)Call(game, "PixelOwner", cell) == cell) count++;
        foreach (var cave in Caves(game))
            if (!(bool)Get(cave, "Open")) count += ((Array)Get(cave, "Pixels")).Length;
        return count;
    }

    private static int[] Supply(PantryGameplay game)
    {
        var supply = new int[((int[])Get(game, "counts")).Length];
        foreach (IEnumerable lane in (IEnumerable)Get(game, "pending"))
            foreach (var block in lane)
            {
                var color = (int)Get(block, "Color");
                if (color >= 0) supply[color] += (int)Get(block, "Remaining");
            }
        return supply;
    }

    private static void Restored(PantryGameplay game)
    {
        Require((bool)Get(Caves(game)[0], "Open"), "Cave failed to open after all marked guards were destroyed");
        for (var i = 0; i < StoredCells.Length; i++)
        {
            var cell = StoredCells[i];
            Require(Board(game)[cell] == StoredColors[i] && Hp(game)[cell] == StoredHp[i], "Stored pixel color/HP did not restore exactly");
            Require(!(bool)Call(game, "IsCaveCovered", cell), "Open cave still blocks its contents");
        }
    }

    private static void ClearGuard(PantryGameplay game, int cell)
    { while (Board(game)[cell] >= 0 && Hp(game)[cell] > 0) Call(game, "DamagePixel", cell); }
    private static IList Caves(PantryGameplay game) => (IList)Get(game, "pixelCaves");
    private static int[] Board(PantryGameplay game) => (int[])Get(game, "board");
    private static int[] Hp(PantryGameplay game) => (int[])Get(game, "pixelHp");
    private static Type Nested(string name) => typeof(PantryGameplay).GetNestedType(name, All);
    private static object Rule(string type, string name) => Enum.Parse(Nested(type), name);
    private static object Block(int color, int ammo) => Activator.CreateInstance(Nested("AntBlock"), All, null,
        new[] { (object)color, ammo, Rule("BlockRule", "Normal") }, null);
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

    private sealed class SavedPreferences
    {
        private readonly Dictionary<string, int?> values = new Dictionary<string, int?>();
        public SavedPreferences()
        {
            foreach (var key in new[] { "Pantry.Gold", "Pantry.Campaign.CurrentLevel", "Pantry.Mechanics.CurrentLevel",
                "Pantry.Booster.1", "Pantry.Booster.2", "Pantry.Booster.3", "Pantry.Booster.4" })
                values[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        }
        public void Restore()
        {
            foreach (var item in values)
                if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save();
        }
    }
}
