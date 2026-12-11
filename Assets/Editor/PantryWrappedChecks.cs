using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run Tools/test-wrapped.py against actual gameplay, with only the ads adapter stubbed.
public static class PantryWrappedChecks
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
        var host = new GameObject("WRAPPED runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CampaignData(game);
            KnifeAndLocks(game);
            BoosterInteractions(game);
            IntroductionAndPreviews(game);
            AllCampaignConfigurations(game);
            Debug.Log("WRAPPED_CHECK PASS: " + assertions + " assertions; campaign wraps/knives, independent unlocks, HP, boosters, intro, practice/previews and 2000 configurations.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("WRAPPED_CHECK FAIL: " + error);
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
            .Where(row => row.Contains("|") && row.Split('|')[1].Trim().Split(',').Contains("WrappedBox"))
            .Select(row => int.Parse(row.Split('|')[0])).ToList();
        Require(levels.Count == 183, "Original WrappedBox schedule changed"); levels.Add(461); return levels;
    }

    private static void CampaignData(PantryGameplay game)
    {
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true);
        Set(game, "practice", false); var deferred = 0;
        foreach (var level in Levels())
        {
            Call(game, "OpenLevel", level);
            var wrapped = Wrapped(game); var knives = Knives(game);
            Require(wrapped.Count == 1 && knives.Length == 1, "Expected one wrap and one knife at " + level);
            var item = wrapped.Single(); var color = (int)Get(item.Block, "Color"); var knife = knives.Single();
            var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
            Require(board[knife] != color && hp[knife] > 0 && (int)Call(game, "PixelOwner", knife) == knife &&
                !(bool)Call(game, "IsWoodCovered", knife) && !(bool)Call(game, "IsCaveCovered", knife), "Knife is protected or depends on its wrapped color at " + level);
            Require((int)Call(game, "BlockMechanicCount", item.Block) == 1 && !(bool)Get(item.Block, "InPipe"),
                "Wrapped plane has another mechanic at " + level);
            Set(game, "booster", EnumValue("Booster", "CherryPick"));
            Require(!(bool)Call(game, "CanTransferBlock", item.Lane, item.Row), "Cherry Pick bypasses wrap at " + level);
            Set(game, "booster", EnumValue("Booster", "None"));
            var baseline = boardType.GetMethod("Create", All).Invoke(null, new[] { (object)level, Get(game, "referenceProfile") });
            var expected = new int[((int[])Get(baseline, "Counts")).Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var b in lane) expected[(int)Get(b, "Item1")] += (int)Get(b, "Item2");
            Require(Supply(game).SequenceEqual(expected) && TargetBudget(game).SequenceEqual((int[])Get(baseline, "Counts")),
                "Wrapping/knife changed HP or ammo at " + level);
            var ready = false;
            if ((bool)Call(game, "IsExposed", knife))
                for (var lane = 0; lane < Lanes(game).Length; lane++)
                {
                    if (Lane(game, lane).Count == 0 || (int)Get(Lane(game, lane)[0], "Color") != board[knife]) continue;
                    if ((bool)Call(game, "CanTransferBlock", lane, 0) || (bool)Call(game, "CanAutoLaunch", lane)) ready = true;
                }
            if (!ready)
            {
                deferred++;
                Require(item.Row == Lane(game, item.Lane).Count - 1, "Deferred knife has another plane/tool behind wrap at " + level);
            }
            // Validate the dependency with the actual routing engine, keeping
            // all wrapped-color pixels and the knife, but clearing other colors.
            // No wrapped-color ammunition is available to this proof.
            for (var cell = 0; cell < board.Length; cell++)
                if (cell != knife && board[cell] != color) { board[cell] = -1; hp[cell] = 0; }
            Call(game, "RefreshOutside");
            Require((bool)Call(game, "IsExposed", knife), "Knife requires clearing its wrapped color at " + level);
        }
        Debug.Log("WRAPPED_CHECK campaign: 183 tagged levels + intro461; independent knife, HP/ammo and one-mechanic invariants; deferred tail placements=" + deferred);
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 461);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        var inventory = (int[])Get(game, "boosterInventory"); for (var i = 1; i < inventory.Length; i++) inventory[i] = 10;
    }

    private static void KnifeAndLocks(PantryGameplay game)
    {
        // A selectable zero-ammo tool is not a cutter aircraft and must never
        // cause the generator to mark an empty cell as an unreachable knife.
        foreach (var tool in new[] { "Clamp", "Hammer" })
        {
            Fixture(game);
            Call(game, "ReleaseWrappedPlanes");
            var rules = (Array)Get(game, "pixelRules");
            foreach (var cell in Knives(game)) rules.SetValue(EnumValue("PixelRule", "Normal"), cell);
            Lane(game, 0).Insert(0, Block(-1, 0, tool)); Set(game, "lockedClampBays", 1);
            Call(game, "PlaceWrappedPlaneAndKnife");
            var validKnife = Knives(game).Single();
            Require(((int[])Get(game, "board"))[validKnife] >= 0 && ((int[])Get(game, "pixelHp"))[validKnife] > 0,
                tool + " was treated as a shooting aircraft and created an empty knife");
        }
        Fixture(game); var knife = Knives(game).Single(); var wrap = Wrapped(game).Single();
        Set(game, "lessonUnlocked", true);
        Require(!(bool)Call(game, "CanSendBlock", wrap.Lane, wrap.Row), "Generic lesson unlock opens wrap");
        Set(game, "booster", EnumValue("Booster", "CherryPick"));
        Require(!(bool)Call(game, "CanSendBlock", wrap.Lane, wrap.Row), "Cherry Pick opens wrap");
        Set(game, "booster", EnumValue("Booster", "None"));
        Set(game, "lessonUnlocked", false);
        var hp = (int[])Get(game, "pixelHp"); hp[knife] = 2;
        var ammo = (int)Get(wrap.Block, "Remaining");
        // More than one wrap uses the same cutting event, preserving unrelated
        // locks/switches/curse sources and all aircraft capacities.
        Lane(game, 2).Add(Block(0, 3, "Wrapped"));
        var locked = Block(0, 2); Set(locked, "LockCount", 2); Lane(game, 2).Add(locked);
        var switched = Block(0, 2); Set(switched, "HasSwitch", true); Set(switched, "SwitchOpen", false); Lane(game, 2).Add(switched);
        Call(game, "DamagePixel", knife);
        Require(Wrapped(game).Count == 2 && hp[knife] == 1, "Partial knife HP released wraps too early");
        Call(game, "DamagePixel", knife);
        Require(Wrapped(game).Count == 0 && (int)Get(Lane(game, wrap.Lane)[wrap.Row], "Remaining") == ammo,
            "Knife failed to unwrap all planes or changed their ammo");
        Require((int)Get(Lane(game, 2)[1], "LockCount") == 2 && !(bool)Get(Lane(game, 2)[2], "SwitchOpen") &&
            !(bool)Get(game, "lessonUnlocked"), "Knife changes unrelated locks/switches/global unlock");
        Require((bool)Call(game, "CanTransferBlock", wrap.Lane, wrap.Row), "Released head is still unselectable");
        var queue = (Array)Get(game, "queue"); for (var i = 0; i < 5; i++) queue.SetValue(Block(0, 1), i);
        Require(!(bool)Call(game, "CanTransferBlock", wrap.Lane, wrap.Row), "Released plane ignores full tray");

        foreach (var rule in new[] { "Key", "Hammer" })
        {
            Fixture(game); var rules = (Array)Get(game, "pixelRules"); var board = (int[])Get(game, "board");
            var cell = Array.FindIndex(board, color => color == 0);
            rules.SetValue(EnumValue("PixelRule", rule), cell);
            if (rule == "Key")
            {
                var colors = Enumerable.Repeat(-1, board.Length).ToArray(); Set(game, "campaignKeyColors", colors);
            }
            Call(game, "DamagePixel", cell);
            Require(Wrapped(game).Count == 1, rule + " releases wraps");
        }
        Fixture(game); wrap = Wrapped(game).Single(); var wrappedBlock = Lane(game, wrap.Lane)[wrap.Row];
        Lane(game, wrap.Lane).RemoveAt(wrap.Row); Lane(game, wrap.Lane).Insert(0, Block(1, 1)); Lane(game, wrap.Lane).Add(wrappedBlock);
        Call(game, "DamagePixel", Knives(game).Single());
        Require(!(bool)Call(game, "CanSendBlock", wrap.Lane, 1), "Unwrapping skips an ordinary column head");
        Debug.Log("WRAPPED_CHECK unlock: only final knife HP cuts wraps; keys/hammers/Cherry Pick cannot bypass; normal tray/head and unrelated lock/switch state remain enforced.");
    }

    private static void BoosterInteractions(PantryGameplay game)
    {
        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game); var knife = Knives(game).Single(); var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
            var expected = ((int[])Get(game, "counts")).ToArray();
            var blast = new RectInt(Mathf.Clamp(knife % 9 - 1, 0, 5), Mathf.Clamp(knife / 9 - 1, 0, 5), 4, 4);
            for (var cell = 0; cell < board.Length; cell++)
                if (board[cell] >= 0 && (booster == "Ufo" ? board[cell] == board[knife] :
                    blast.Contains(new Vector2Int(cell % 9, cell / 9)))) expected[board[cell]] -= hp[cell];
            Call(game, "SendBlock", 0, 0);
            var trip = Trips(game)[0]; Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
            Require((int)Get(trip, "Target") == knife, "Ready cutter did not aim at knife first");
            Set(game, "booster", EnumValue("Booster", booster)); Call(game, "UseOnBoard", knife);
            Require(Wrapped(game).Count == 0 && ((int[])Get(game, "counts")).SequenceEqual(expected) && Supply(game).SequenceEqual(expected),
                booster + " lost unwrap event, color budget or canceled-shot refund");
            Require(((int[])Get(game, "reservedHits")).All(hit => hit == 0), booster + " left knife projectile reservations");
        }
        Fixture(game); var wrap = Wrapped(game).Single();
        Call(game, "SpendMatchingCapacity", 0);
        Require(Wrapped(game).Count == 1 && (int)Get(Lane(game, wrap.Lane)[wrap.Row], "Remaining") == 8, "Partial depletion erases wrap");
        for (var i = 0; i < 8; i++) Call(game, "SpendMatchingCapacity", 0);
        Require(Wrapped(game).Count == 0, "Fully depleted wrapped plane remains in queue");
        Call(game, "DamagePixel", Knives(game).Single());
        Require(Wrapped(game).Count == 0, "Knife recreates a depleted plane");
        Debug.Log("WRAPPED_CHECK boosters: Gun/UFO collect knife with exact color charges and safe projectile cancellation; partial/depleted wrapped ammo handled.");
    }

    private static void IntroductionAndPreviews(PantryGameplay game)
    {
        Fixture(game); var wrap = Wrapped(game).Single(); var sawCut = false; var sawFinalShot = false;
        Require((int)Get(game, "total") == 13, "Intro461 should have 13 targets");
        Call(game, "SendBlock", 0, 0);
        Require(Wrapped(game).Count == 1, "Launching cutter releases wraps before knife hit");
        for (var turn = 0; turn < 1000 && !(bool)Get(game, "levelCleared"); turn++)
        {
            sawCut |= Wrapped(game).Count == 0;
            for (var lane = 0; lane < Lanes(game).Length; lane++)
                if ((bool)Call(game, "CanSendBlock", lane, 0)) Call(game, "SendBlock", lane, 0);
            foreach (var trip in Trips(game))
            { Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f); }
            Call(game, "Update");
            if ((int)Get(game, "remaining") == 1 && Trips(game).Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            { sawFinalShot = true; Require(!(bool)Get(game, "levelCleared"), "Wrap intro won before final projectile"); }
        }
        Require(sawCut && sawFinalShot && (bool)Get(game, "levelCleared") && Supply(game).All(ammo => ammo == 0),
            "Wrap intro did not complete via real cut/dispatch/Update with exact ammo");
        Call(game, "Restart"); Require(Wrapped(game).Count == 1 && Knives(game).Length == 1 && Trips(game).Count == 0, "Restart did not restore wrap/knife");
        Set(game, "practice", true); var lesson = EnumValue("Lesson", "WrappedBox"); Call(game, "OpenLevel", Convert.ToInt32(lesson) + 1);
        Require(Wrapped(game).Count == 1 && Knives(game).Length == 1 && TargetBudget(game).SequenceEqual(Supply(game)), "Practice wrap/knife setup is wrong");
        Set(game, "practice", false);
        foreach (var level in Levels())
        {
            Call(game, "OpenLevel", level); var parts = (Array)Get(game, "parts");
            var preview = Array.IndexOf(parts.Cast<object>().ToArray(), lesson); Require(preview > 0, "Wrapped preview missing at " + level);
            Set(game, "part", preview); Call(game, "Restart");
            Require(Wrapped(game).Count == 1 && Knives(game).Length == 1 && TargetBudget(game).SequenceEqual(Supply(game)), "Wrapped preview changed budgets at " + level);
        }
        Call(game, "OpenLevel", 1); Require(Wrapped(game).Count == 0 && Knives(game).Length == 0, "Wrap/knife leaked into ordinary level");
        Debug.Log("WRAPPED_CHECK intro: actual knife hit releases plane and real Update wins461; final projectile, reset, Practice/all184 previews checked.");
    }

    private static void AllCampaignConfigurations(PantryGameplay game)
    {
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            Require((Wrapped(game).Count == 1) == (bool)Call(game, "HasRule", "WrappedBox"), "Wrap schedule mismatch at " + level);
            Require(Knives(game).Length == Wrapped(game).Count && TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Knife/HP mismatch at " + level);
            Require(Get(game, "lesson").ToString() == "None", "Campaign entered preview at " + level);
            if (level % 500 == 0) Debug.Log("WRAPPED_CHECK configurations: " + level + "/2000");
        }
    }

    private sealed class WrappedPlane { public int Lane; public int Row; public object Block; }
    private static List<WrappedPlane> Wrapped(PantryGameplay game)
    {
        var result = new List<WrappedPlane>();
        for (var lane = 0; lane < Lanes(game).Length; lane++)
            for (var row = 0; row < Lane(game, lane).Count; row++)
                if (Get(Lane(game, lane)[row], "Rule").ToString() == "Wrapped")
                    result.Add(new WrappedPlane { Lane = lane, Row = row, Block = Lane(game, lane)[row] });
        return result;
    }
    private static int[] Knives(PantryGameplay game) => ((Array)Get(game, "pixelRules")).Cast<object>()
        .Select((rule, cell) => new { Rule = rule.ToString(), Cell = cell }).Where(item => item.Rule == "Knife").Select(item => item.Cell).ToArray();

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
