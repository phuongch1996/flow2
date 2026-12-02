using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run Tools/test-lakes.py against actual gameplay, with only the ads adapter stubbed.
public static class PantryLakeChecks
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
        var host = new GameObject("LAKE runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CampaignLakes(game);
            RoutingAndHitPoints(game);
            BoosterInteractions(game);
            WaterValidation(game);
            IntroductionAndReset(game);
            AllCampaignConfigurations(game);
            Debug.Log("LAKE_CHECK PASS: " + assertions + " assertions; lake campaign budgets, dry approaches, targeting, boosters, intro, practice, reset and 2000 configurations.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("LAKE_CHECK FAIL: " + error);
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

    private static void CampaignLakes(PantryGameplay game)
    {
        var levels = Resources.Load<TextAsset>("FoodHuntMechanics064").text.Split('\n')
            .Where(row => row.Contains("|") && row.Split('|')[1].Trim().Split(',').Contains("Lake"))
            .Select(row => int.Parse(row.Split('|')[0])).ToList();
        Require(levels.Count == 108, "Original Lake schedule changed");
        levels.Add(381);
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true);
        Set(game, "practice", false);
        foreach (var level in levels)
        {
            Call(game, "OpenLevel", level);
            var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
            var water = Water(game); var rules = (Array)Get(game, "pixelRules");
            Require(water.Length > 0 && water.Length <= (level == 381 ? 5 : 3), "Lake missing/too large at " + level);
            var baseline = boardType.GetMethod("Create", All).Invoke(null, new[] { (object)level, Get(game, "referenceProfile") });
            var expected = new int[((int[])Get(baseline, "Counts")).Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var block in lane) expected[(int)Get(block, "Item1")] += (int)Get(block, "Item2");
            Require(Supply(game).SequenceEqual(expected), "Lake changed color ammo at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(baseline, "Counts")), "Lake erased/changed target HP at " + level);
            var width = (int)Get(game, "Size") + 2;
            foreach (var cell in water)
            {
                Require(board[cell] == -1 && hp[cell] == 0 && !(bool)Call(game, "IsWoodCovered", cell) &&
                    !(bool)Call(game, "IsCaveCovered", cell), "Lake overwrote a target or barrier at " + level);
                Require(((int[])Get(game, "routeDistance"))[(cell / (width - 2) + 1) * width + cell % (width - 2) + 1] == -1,
                    "Water is walkable at " + level);
                rules.SetValue(EnumValue("PixelRule", "Normal"), cell);
            }
            Call(game, "RefreshOutside");
            var before = Enumerable.Range(0, board.Length).Where(cell => board[cell] >= 0 && (bool)Call(game, "IsExposed", cell)).ToArray();
            Call(game, "AddLakeCells", (object)water);
            var hidden = before.Where(cell => !(bool)Call(game, "IsExposed", cell)).ToArray();
            Require(hidden.Length == 1, "Lake should change exactly one initially exposed pixel at " + level);
            var target = hidden.Single();
            var neighbors = ((IEnumerable)Call(game, "LakeNeighbors", target)).Cast<int>();
            var dry = neighbors.Where(cell => board[cell] == board[target] &&
                (bool)Call(game, "IsLakeLandPixel", cell) && (bool)Call(game, "IsExposed", cell)).DefaultIfEmpty(-1).First();
            Require(dry != -1, "Lake has no safe same-color dry opening at " + level);
            while (hp[dry] > 0) Call(game, "DamagePixel", dry);
            Call(game, "RefreshOutside");
            Require((bool)Call(game, "IsExposed", target), "Clearing dry neighbor did not open lake target at " + level);
            Require(Water(game).SequenceEqual(water), "Shooting land removed water at " + level);
            // Once other targets/barriers have been cleared, no target (including
            // a dormant cave pixel) may be permanently surrounded by water.
            RequireNoPermanentIslands(game, water);
        }
        Debug.Log("LAKE_CHECK campaign: 108 tagged levels + intro381 retain HP/ammo; each hides one pixel with a same-color dry opening and no permanent water islands.");
    }

    private static void RequireNoPermanentIslands(PantryGameplay game, int[] water)
    {
        var size = (int)Get(game, "Size"); var width = size + 2; var wet = new HashSet<int>(water);
        var visited = new bool[width * width]; var todo = new Queue<int>(); todo.Enqueue(0); visited[0] = true;
        while (todo.Count > 0)
        {
            var node = todo.Dequeue(); var x = node % width; var y = node / width;
            foreach (var next in new[] { x > 0 ? node - 1 : -1, x + 1 < width ? node + 1 : -1,
                y > 0 ? node - width : -1, y + 1 < width ? node + width : -1 })
            {
                if (next < 0 || visited[next]) continue;
                var nx = next % width; var ny = next / width;
                if (nx > 0 && nx <= size && ny > 0 && ny <= size && wet.Contains((ny - 1) * size + nx - 1)) continue;
                visited[next] = true; todo.Enqueue(next);
            }
        }
        for (var cell = 0; cell < size * size; cell++)
            if (!wet.Contains(cell)) Require(visited[(cell / size + 1) * width + cell % size + 1], "Lake permanently isolates land cell " + cell);
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 381);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        var inventory = (int[])Get(game, "boosterInventory");
        for (var i = 1; i < inventory.Length; i++) inventory[i] = 10;
    }

    private static void RoutingAndHitPoints(PantryGameplay game)
    {
        Fixture(game);
        const int target = 31, dry = 40;
        Require(!(bool)Call(game, "IsExposed", target) && (bool)Call(game, "IsExposed", dry), "Intro does not teach dry approach");
        var hp = (int[])Get(game, "pixelHp"); hp[dry] = 2;
        ((int[])Get(game, "counts"))[0]++;
        var b = Lane(game, 0)[0]; Set(b, "Remaining", 3); Lane(game, 0)[0] = b;
        Call(game, "SendBlock", 0, 0);
        var trip = Trips(game)[0]; Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f);
        Call(game, "FindNextBites");
        Require((int)Get(trip, "Target") == dry, "Plane targets through water before dry route exists");
        Set(trip, "Hit", -1f); Set(trip, "NextShot", float.PositiveInfinity); Call(game, "Update");
        Require(hp[dry] == 1 && !(bool)Call(game, "IsExposed", target), "Damaging a multi-HP dry pixel opens route too early");
        Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
        Require((int)Get(trip, "Target") == dry, "Second shot bypassed dry pixel HP");
        Set(trip, "Hit", -1f); Set(trip, "NextShot", float.PositiveInfinity); Call(game, "Update");
        Require(hp[dry] == 0 && (bool)Call(game, "IsExposed", target), "Dry pixel destruction did not rebuild routes");
        Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
        Require((int)Get(trip, "Target") == target, "Target cache stayed blocked after dry route opened");
        Require(Water(game).All(cell => !(bool)Call(game, "CanEat", cell, EnumValue("BlockRule", "Fire"))),
            "Fire aircraft can shoot lake water");
        Require(Water(game).All(cell => (bool)Call(game, "MapArtVisible", cell)), "Lake artwork disappeared");
        foreach (var cell in Water(game))
        {
            var color = (Color)Call(game, "GetPixelColor", cell, -1);
            Require(color.a == 1f && color.b > color.r, "Empty water cell does not render as blue water");
        }
        Debug.Log("LAKE_CHECK runtime: water-side target cannot be shot; dry pixel must lose all HP; route/cache then allow final target.");
    }

    private static void BoosterInteractions(PantryGameplay game)
    {
        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game);
            var water = Water(game); var board = ((int[])Get(game, "board")).ToArray();
            var counts = ((int[])Get(game, "counts")).ToArray(); var supply = Supply(game);
            Call(game, "SendBlock", 0, 0);
            var trip = Trips(game)[0]; Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
            var reserved = ((int[])Get(game, "reservedHits")).ToArray(); var target = (int)Get(trip, "Target");
            Set(game, "booster", EnumValue("Booster", booster));
            Call(game, "UseOnBoard", water[0]);
            Require(((int[])Get(game, "board")).SequenceEqual(board) && ((int[])Get(game, "counts")).SequenceEqual(counts),
                booster + " changes targets when clicked on water");
            Require(Get(game, "booster").ToString() == booster && ((int[])Get(game, "boosterInventory"))[booster == "Gun" ? 3 : 4] == 10,
                booster + " consumed on water");
            Require((int)Get(trip, "Target") == target && ((int[])Get(game, "reservedHits")).SequenceEqual(reserved),
                booster + " clicking water cancels live projectile");
            Call(game, "UseOnBoard", 31);
            Require(Water(game).SequenceEqual(water), booster + " destroys water");
            Require(((int[])Get(game, "counts"))[0] == 0 && Supply(game)[0] == 0, booster + " breaks ammo/HP budget around lake");
            Require(((int[])Get(game, "reservedHits")).All(value => value == 0), booster + " left reserved hits after cancellation");
            Require(Supply(game)[1] == supply[1], booster + " charged water against another color");
            Require((int)Get(game, "remaining") == 4 && !(bool)Get(game, "levelCleared"), booster + " counted water as target or won prematurely");
        }
        Debug.Log("LAKE_CHECK boosters: water clicks preserve inventory/projectiles; Gun/UFO on land retain water and exact color budgets.");
    }

    private static void WaterValidation(PantryGameplay game)
    {
        Fixture(game);
        var original = Water(game);
        foreach (var cells in new[] { new[] { 31 }, new[] { -1 }, new[] { 81 }, new[] { 0, 0 }, new int[0], new[] { 0, 31 } })
        {
            var failed = false;
            try { Call(game, "AddLakeCells", (object)cells); } catch (Exception) { failed = true; }
            Require(failed && Water(game).SequenceEqual(original), "Invalid lake placement partially mutated state");
        }
        var rules = (Array)Get(game, "pixelRules");
        rules.SetValue(EnumValue("PixelRule", "Hidden"), 0);
        var rejected = false;
        try { Call(game, "AddLakeCells", (object)new[] { 0 }); } catch (Exception) { rejected = true; }
        Require(rejected, "Lake overwrites another pixel rule");
        Fixture(game); Call(game, "AddWoodBarrier", 1, 1, 1, 0); rejected = false;
        try { Call(game, "AddLakeCells", (object)new[] { 0 }); } catch (Exception) { rejected = true; }
        Require(rejected, "Lake overwrites wood footprint");
    }

    private static void IntroductionAndReset(PantryGameplay game)
    {
        Fixture(game);
        var water = Water(game); var sawLastProjectile = false;
        Require((int)Get(game, "total") == 6 && ((int[])Get(game, "counts")).SequenceEqual(new[] { 2, 4 }), "Intro target count includes water");
        for (var turn = 0; turn < 1000 && !(bool)Get(game, "levelCleared"); turn++)
        {
            for (var lane = 0; lane < Lanes(game).Length; lane++)
                if ((bool)Call(game, "CanSendBlock", lane, 0)) Call(game, "SendBlock", lane, 0);
            foreach (var trip in Trips(game))
            { Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f); }
            Call(game, "Update");
            if ((int)Get(game, "remaining") == 1 && Trips(game).Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            { sawLastProjectile = true; Require(!(bool)Get(game, "levelCleared"), "Lake intro wins before final projectile"); }
        }
        Require(sawLastProjectile && (bool)Get(game, "levelCleared"), "Lake intro does not complete through actual dispatch/Update");
        Require(Water(game).SequenceEqual(water) && ((int[])Get(game, "counts")).All(count => count == 0) && Supply(game).All(count => count == 0),
            "Remaining water prevents victory or creates ammo shortfall");
        Call(game, "Restart"); Require(Water(game).SequenceEqual(water) && (int)Get(game, "remaining") == 6, "Restart did not restore lake/targets");
        Set(game, "practice", true); var lesson = EnumValue("Lesson", "Lake"); Call(game, "OpenLevel", Convert.ToInt32(lesson) + 1);
        Require(Water(game).Length > 0 && TargetBudget(game).SequenceEqual(Supply(game)), "Practice lake lost targets or still uses old ring");
        Set(game, "practice", false); Call(game, "OpenLevel", 381);
        var parts = (Array)Get(game, "parts"); var preview = Array.IndexOf(parts.Cast<object>().ToArray(), lesson);
        Require(preview > 0, "Lake tutorial has no Try rules preview");
        Set(game, "part", preview); Call(game, "Restart");
        Require(Water(game).Length > 0 && TargetBudget(game).SequenceEqual(Supply(game)), "Lake preview does not share safe placement");
        Call(game, "OpenLevel", 1); Require(Water(game).Length == 0, "Water leaked into ordinary level");
        Debug.Log("LAKE_CHECK intro: dispatcher/Update complete381 with persistent water and no extra ammo; final projectile, restart, Practice/Try rules checked.");
    }

    private static void AllCampaignConfigurations(PantryGameplay game)
    {
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            Require((Water(game).Length > 0) == (bool)Call(game, "HasRule", "Lake"), "Lake schedule mismatch at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Lake broke target budget at " + level);
            Require(Get(game, "lesson").ToString() == "None", "Campaign entered lake demo at " + level);
            if (level % 500 == 0) Debug.Log("LAKE_CHECK configurations: " + level + "/2000");
        }
    }

    private static int[] Water(PantryGameplay game) => ((Array)Get(game, "pixelRules")).Cast<object>()
        .Select((rule, cell) => new { Rule = rule.ToString(), Cell = cell }).Where(item => item.Rule == "Lake").Select(item => item.Cell).ToArray();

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
