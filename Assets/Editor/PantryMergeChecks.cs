using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Reflection checks exercise the actual dispatcher and level configuration.
// Run with Tools/test-merges.py; only the ad SDK adapter is stubbed there.
public static class PantryMergeChecks
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;

    public static void Run()
    {
        var preferences = new SavedPreferences();
        var host = new GameObject("Merge runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var exitCode = 0;
        try
        {
            CampaignGroups(game);
            ThirdLaneDispatch(game);
            GroupEligibility(game);
            FrozenCampaignOpening(game);
            DispatchAtomically(game);
            OneSelection(game);
            FrozenSwitchOpening(game);
            BoosterDepletion(game);
            IntroductionThroughDispatcher(game);
            ResetAndPractice(game);
            AllCampaignConfigurations(game);
            Debug.Log("MERGE_CHECK PASS: " + assertions + " assertions; campaign groups, atomic dispatch, blockers, boosters, intro, practice/preview and 2000 configurations.");
        }
        catch (Exception error)
        {
            exitCode = 1;
            Debug.LogError("MERGE_CHECK FAIL: " + error);
        }
        finally
        {
            preferences.Restore();
            UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(exitCode);
    }

    private static void CampaignGroups(PantryGameplay game)
    {
        var schedule = Resources.Load<TextAsset>("FoodHuntMechanics064").text.Split('\n');
        var levels = schedule.Where(line => line.Contains("|"))
            .Where(line => line.Split('|')[1].Trim().Split(',').Contains("MatchThree"))
            .Select(line => int.Parse(line.Split('|')[0])).ToList();
        Require(levels.Count == 205, "APK schedule must retain 205 MatchThree rows");
        levels.Add(271);
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true);
        foreach (var level in levels)
        {
            Set(game, "practice", false); Call(game, "OpenLevel", level);
            var groups = Groups(game);
            Require(groups.Count == 1, "Expected one campaign merge group at " + level);
            var members = groups.Values.Single();
            Require(members.Count == 3, "Merge group does not have exactly three members at " + level);
            Require(members.Select(member => member.Lane).Distinct().Count() == 3,
                "Campaign merge group shares a lane at " + level);
            Require(members.Select(member => (int)Get(member.Block, "Color")).Distinct().Count() == 1,
                "Merge colors differ at " + level);
            foreach (var member in members)
            {
                Require(Get(member.Block, "Rule").ToString() == "Merge", "Merge marker missing at " + level);
                Require((int)Get(member.Block, "Remaining") > 0, "Zero-ammo merge member at " + level);
                Require((int)Get(member.Block, "LinkGroup") == 0 && (int)Get(member.Block, "SwapGroup") == 0 &&
                    !(bool)Get(member.Block, "InPipe") && (int)Get(member.Block, "FrozenRemaining") == 0 &&
                    (int)Get(member.Block, "LockCount") == 0 && !(bool)Get(member.Block, "HasSwitch"),
                    "Generated merge aircraft has another mechanic at " + level);
            }
            var baseline = boardType.GetMethod("Create", All).Invoke(null,
                new[] { (object)level, Get(game, "referenceProfile") });
            var expected = new int[((int[])Get(baseline, "Counts")).Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var block in lane) expected[(int)Get(block, "Item1")] += (int)Get(block, "Item2");
            Require(Supply(game).SequenceEqual(expected), "Merge construction changed per-color aircraft ammo at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(baseline, "Counts")), "Merge construction changed target HP at " + level);
        }
        Debug.Log("MERGE_CHECK campaign: all205 tagged levels + intro271 have valid groups and unchanged color/ammo budgets.");
    }

    private static void ThirdLaneDispatch(PantryGameplay game)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", 295);
        var members = Groups(game).Values.Single();
        Require(members.Count == 3 && members.Any(member => member.Lane == 2), "Level 295 did not add its third merge lane");
        var second = (Vector2)Call(game, "PendingAircraftPosition", 1, 0);
        var third = (Vector2)Call(game, "PendingAircraftPosition", 2, 0);
        Require(third.x != second.x, "Level 295 third merge lane overlaps its neighbor");
        Require((bool)Call(game, "CanSendBlock", 2, 0), "Level 295 third merge lane cannot launch");
        var before = Supply(game);
        Call(game, "SendBlock", 2, 0);
        Require(Groups(game).Count == 0 && ((IList)Get(game, "workerTrips")).Count == 1,
            "Level 295 did not launch a single merged aircraft from the added lane");
        var trip = ((IList)Get(game, "workerTrips"))[0];
        Require((Vector2)Get(trip, "QueueOrigin") == third, "Merged plane did not launch from the tapped column");
        Require(Supply(game, true).SequenceEqual(before), "Level 295 third-lane dispatch changed ammunition");
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 271);
        Call(game, "ResetCaves"); Call(game, "ResetWood");
        typeof(PantryGameplay).GetProperty("Size", All).SetValue(game, 7);
        var board = Enumerable.Repeat(-1, 49).ToArray();
        var hp = new int[49];
        for (var i = 0; i < 6; i++) { board[15 + i] = i % 2; hp[15 + i] = 20; }
        Set(game, "board", board); Set(game, "pixelHp", hp);
        Set(game, "pixelRules", Array.CreateInstance(Nested("PixelRule"), 49));
        Set(game, "pixelOwners", null); Set(game, "bigWidths", null); Set(game, "bigHeights", null);
        Set(game, "bigPixel", -1); Set(game, "reservedHits", new int[49]);
        Set(game, "counts", new[] { 60, 60 }); Set(game, "total", 6); Set(game, "remaining", 6);
        Set(game, "lesson", EnumValue("Lesson", "None"));
        Set(game, "levelCleared", false); Set(game, "atHome", false); Set(game, "lost", false);
        Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false); Set(game, "lockedClampBays", 0);
        Set(game, "booster", EnumValue("Booster", "None"));
        ((IList)Get(game, "workerTrips")).Clear();
        var queue = (Array)Get(game, "queue"); Array.Clear(queue, 0, queue.Length);
        var oldLanes = (Array)Get(game, "pending");
        var laneType = oldLanes.GetType().GetElementType();
        var lanes = Array.CreateInstance(laneType, 5);
        for (var i = 0; i < lanes.Length; i++) lanes.SetValue(Activator.CreateInstance(laneType), i);
        Set(game, "pending", lanes);
        Lane(game, 0).Add(Block(0, 2, 11));
        Lane(game, 1).Add(Block(0, 3, 11));
        Lane(game, 2).Add(Block(0, 5, 11));
        Call(game, "UpdateBoardView"); Call(game, "RefreshOutside");
    }

    private static void GroupEligibility(PantryGameplay game)
    {
        Fixture(game);
        Require((bool)Call(game, "CanTransferBlock", 0, 0), "Three eligible heads cannot merge with empty tray");
        var queue = (Array)Get(game, "queue");
        for (var i = 0; i < 5; i++) queue.SetValue(Block(1, 2), i);
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge can enter a full tray");
        queue.SetValue(Activator.CreateInstance(Nested("AntBlock")), 4);
        Require((bool)Call(game, "CanTransferBlock", 0, 0), "Merge requires more than one free tray slot");

        Fixture(game); Lane(game, 1).Insert(0, Block(1, 1));
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge ignores a partner waiting behind another plane");
        Set(game, "booster", EnumValue("Booster", "CherryPick"));
        Require(!(bool)Call(game, "CanSendBlock", 1, 1), "CherryPick bypasses merge partner head requirement");

        foreach (var field in new[] { "LockCount", "FrozenRemaining", "LinkGroup", "SwapGroup" })
        {
            Fixture(game); var partner = Lane(game, 1)[0]; Set(partner, field, 1); Lane(game, 1)[0] = partner;
            Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge ignores partner " + field);
        }
        Fixture(game); var switched = Lane(game, 1)[0];
        Set(switched, "HasSwitch", true); Set(switched, "SwitchOpen", false); Lane(game, 1)[0] = switched;
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge ignores a closed switch on its partner");
        Fixture(game); var piped = Lane(game, 1)[0]; Set(piped, "InPipe", true); Lane(game, 1)[0] = piped;
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge ignores a partner in a pipe");
        Fixture(game); Lane(game, 3).Add(Block(1, 3, 0, "Curse"));
        Require((bool)Call(game, "CanTransferBlock", 0, 0), "Adjacent curse stacks on a merge partner");
        Lane(game, 4).Add(Block(1, 3));
        Require((bool)Call(game, "IsCursedByAdjacentSource", 4, 0) &&
            !(bool)Call(game, "CanTransferBlock", 4, 0), "Adjacent curse no longer locks a plain plane");
        Fixture(game); Lane(game, 2)[0] = Block(1, 5, 11);
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge accepts mixed colors");
        Fixture(game); Lane(game, 2)[0] = Block(0, 5, 22);
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge combines unrelated group IDs");
        Fixture(game); Lane(game, 3).Add(Block(0, 1, 11));
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge accepts four group members");
        Fixture(game); var sameLane = Lane(game, 2)[0]; Lane(game, 2).RemoveAt(0); Lane(game, 1).Add(sameLane);
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Merge accepts two partners in the same lane");
        Debug.Log("MERGE_CHECK eligibility: exact group/color/head/lane requirements, partner blockers, CherryPick and one-free-slot checked.");
    }

    private static void FrozenCampaignOpening(PantryGameplay game)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", 242);
        var lanes = (Array)Get(game, "pending");
        var aircraft = lanes.Cast<IEnumerable>().SelectMany(lane => lane.Cast<object>()).ToArray();
        Require(aircraft.Count(block => (int)Get(block, "FrozenRemaining") > 0) == 10 &&
            aircraft.Count(block => Get(block, "Rule").ToString() == "Curse") == 10 &&
            TargetBudget(game).SequenceEqual(Supply(game)), "Campaign 242 changed its aircraft mechanics or ammo budget");
        var openingLane = Enumerable.Range(0, lanes.Length).Single(lane => (bool)Call(game, "CanSendBlock", lane, 0));
        var color = (int)Get(Lane(game, openingLane)[0], "Color");
        Require(Enumerable.Range(0, Board(game).Length).Any(cell =>
            Board(game)[cell] == color && (bool)Call(game, "IsExposed", cell)), "Opening plane cannot fire");
        Call(game, "SendBlock", openingLane, 0);
        Require(Enumerable.Range(0, lanes.Length).All(lane =>
            (int)Get(Lane(game, lane)[0], "FrozenRemaining") == 0) &&
            (bool)Call(game, "HasPlayableBlock", false), "First launch did not unlock the four waiting heads");
    }

    private static void DispatchAtomically(PantryGameplay game)
    {
        Fixture(game);
        Lane(game, 0).Add(Block(1, 4, 22)); Lane(game, 1).Add(Block(1, 5, 22)); Lane(game, 2).Add(Block(1, 6, 22));
        var before = Supply(game);
        Call(game, "SendBlock", 1, 0);
        Require(((IList)Get(game, "workerTrips")).Count == 1, "Merge dispatched more than one aircraft");
        var active = ((Array)Get(game, "queue")).Cast<object>().Where(block => (int)Get(block, "Remaining") > 0).ToList();
        Require(active.Count == 1 && (int)Get(active[0], "Remaining") == 10, "Merged aircraft ammo is not exact sum2+3+5");
        Require(Get(active[0], "Rule").ToString() == "Normal" && (int)Get(active[0], "MergeGroup") == 0,
            "Merged output retained merge mechanics");
        Require(Groups(game).Count == 1 && Groups(game).ContainsKey(22) && Groups(game)[22].Count == 3,
            "Dispatch consumed or dissolved another merge group");
        Require(Supply(game, true).SequenceEqual(before), "Atomic merge lost or added ammunition");
        var trip = ((IList)Get(game, "workerTrips"))[0];
        Require((int)Get(trip, "Color") == 0 && Get(trip, "Rule").ToString() == "Normal", "Merged worker type differs from output");
    }

    private static void OneSelection(PantryGameplay game)
    {
        Fixture(game);
        var frozen = Block(1, 4); Set(frozen, "FrozenRemaining", 3); Lane(game, 3).Add(frozen);
        var switched = Block(1, 4); Set(switched, "HasSwitch", true); Set(switched, "SwitchOpen", false); Lane(game, 4).Add(switched);
        Call(game, "SendBlock", 0, 0);
        Require((int)Get(Lane(game, 3)[0], "FrozenRemaining") == 2, "Merging three aircraft counts as multiple freeze selections");
        Require((bool)Get(Lane(game, 4)[0], "SwitchOpen"), "Merge did not toggle switch exactly once");
    }

    private static void FrozenSwitchOpening(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 746);
        var before = ((Array)Get(game, "pending")).Cast<IEnumerable>()
            .Select(lane => lane.Cast<object>().Where(block => (int)Get(block, "MergeGroup") == 0).ToArray()).ToArray();
        var ammo = Supply(game);
        var merging = Groups(game).Values.Single();
        Require(merging.Sum(member => (int)Get(member.Block, "Remaining")) == 54,
            "746 must preserve its playable ordinary head's 54 ammo");
        Require((bool)Call(game, "CanSendBlock", merging[0].Lane, 0), "746 has no playable opening merge");
        Call(game, "SendBlock", merging[0].Lane, 0);
        Require(Groups(game).Count == 0 && ((IList)Get(game, "workerTrips")).Count == 1,
            "746 opening merge did not create exactly one aircraft");
        Require(Supply(game, true).SequenceEqual(ammo), "746 opening changed color ammo totals");
        for (var lane = 0; lane < before.Length; lane++)
        {
            Require(Lane(game, lane).Count == before[lane].Length, "746 opening lost another aircraft");
            for (var row = 0; row < before[lane].Length; row++)
            {
                var oldBlock = before[lane][row]; var block = Lane(game, lane)[row];
                foreach (var field in new[] { "Color", "Remaining", "Rule", "LinkGroup", "SwapGroup", "InPipe", "LockCount", "HasSwitch" })
                    Require(Equals(Get(oldBlock, field), Get(block, field)), "746 opening moved or erased mechanic " + field);
                Require((int)Get(block, "FrozenRemaining") == Math.Max(0, (int)Get(oldBlock, "FrozenRemaining") - 1),
                    "746 opening reduced freeze more than once");
                Require((bool)Get(block, "SwitchOpen") == ((bool)Get(oldBlock, "HasSwitch") ?
                    !(bool)Get(oldBlock, "SwitchOpen") : (bool)Get(oldBlock, "SwitchOpen")),
                    "746 opening did not toggle switches exactly once");
            }
        }
        Require(Enumerable.Range(0, before.Length).Any(lane => Lane(game, lane).Cast<object>()
            .Any(block => (bool)Get(block, "HasSwitch") && (bool)Get(block, "SwitchOpen"))),
            "746 opening did not unlock a switch plane");
        Debug.Log("MERGE_CHECK 746: legal 54-ammo opening preserves other planes and advances freeze/switches once.");
    }

    private static void BoosterDepletion(PantryGameplay game)
    {
        Fixture(game);
        Lane(game, 0).Add(Block(0, 4, 22)); Lane(game, 1).Add(Block(0, 5, 22)); Lane(game, 2).Add(Block(0, 6, 22));
        Call(game, "SpendMatchingCapacity", 0);
        Require((int)Get(Lane(game, 0)[0], "Remaining") == 1 && Groups(game)[11].Count == 3,
            "Partial booster ammo removal dissolved its merge group");
        Call(game, "SpendMatchingCapacity", 0);
        Require(!Groups(game).ContainsKey(11) && Groups(game)[22].Count == 3,
            "Depletion did not dissolve only the affected merge group");
        Require(Get(Lane(game, 1)[0], "Rule").ToString() == "Normal" && Get(Lane(game, 2)[0], "Rule").ToString() == "Normal",
            "Depletion left orphaned merge markers");

        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game);
            var board = Board(game); var hp = Hp(game);
            Array.Fill(board, -1); Array.Clear(hp, 0, hp.Length);
            board[16] = 0; hp[16] = 2; board[40] = 1; hp[40] = 4;
            Set(game, "counts", new[] { 2, 4 }); Set(game, "remaining", 2); Set(game, "total", 2);
            Lane(game, 0).Add(Block(1, 4, 22)); Lane(game, 1).Add(Block(1, 5, 22)); Lane(game, 2).Add(Block(1, 6, 22));
            Set(game, "booster", EnumValue("Booster", booster));
            var inventory = (int[])Get(game, "boosterInventory");
            for (var i = 1; i < inventory.Length; i++) inventory[i] = 2;
            Call(game, "RefreshOutside"); Call(game, "UseOnBoard", 16);
            Require(!Groups(game).ContainsKey(11) && Groups(game).ContainsKey(22), booster + " broke group isolation on depletion");
            Require(Get(Lane(game, 1)[0], "Rule").ToString() == "Normal", booster + " left an unselectable orphan merge member");
        }
        Debug.Log("MERGE_CHECK boosters: partial ammo preserves groups; Gun/UFO depletion dissolves only its own group.");
    }

    private static void IntroductionThroughDispatcher(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 271);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        var sawMerge = false; var sawFinalProjectile = false;
        for (var turn = 0; turn < 1000 && !(bool)Get(game, "levelCleared"); turn++)
        {
            var lanes = (Array)Get(game, "pending");
            for (var lane = 0; lane < lanes.Length; lane++)
                if ((bool)Call(game, "CanSendBlock", lane, 0))
                {
                    var merging = (int)Get(Lane(game, lane)[0], "MergeGroup") > 0;
                    Call(game, "SendBlock", lane, 0); sawMerge |= merging;
                }
            var trips = (IList)Get(game, "workerTrips");
            foreach (var trip in trips)
            {
                Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f);
                Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f);
            }
            Call(game, "Update");
            if ((int)Get(game, "remaining") == 1 && trips.Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            { sawFinalProjectile = true; Require(!(bool)Get(game, "levelCleared"), "Intro won with final projectile in flight"); }
        }
        Require(sawMerge && sawFinalProjectile && (bool)Get(game, "levelCleared"), "Intro271 did not complete through actual merge dispatch and Update");
        Require(((int[])Get(game, "counts")).All(count => count == 0) && Supply(game, true).All(count => count == 0),
            "Intro victory left target/ammo budget");
        Debug.Log("MERGE_CHECK intro: real merge dispatch and Update finish271; final projectile delays victory.");
    }

    private static void ResetAndPractice(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 271);
        Call(game, "SendBlock", 0, 0); Call(game, "Restart");
        Require(Groups(game).Count == 1 && Groups(game).Values.Single().Count == 3, "Restart did not reset intro merge group");
        Call(game, "OpenLevel", 1); Require(Groups(game).Count == 0, "Merge group leaked into ordinary level");
        Set(game, "practice", true);
        var lesson = EnumValue("Lesson", "MatchThree");
        Call(game, "OpenLevel", Convert.ToInt32(lesson) + 1);
        Require(Groups(game).Count == 1 && Groups(game).Values.Single().Count == 3, "Practice still uses ungrouped merge prototype");
        Require(TargetBudget(game).SequenceEqual(Supply(game)), "Practice merge changed target/ammo budget");
        Set(game, "practice", false); Call(game, "OpenLevel", 271);
        var parts = (Array)Get(game, "parts"); var preview = Array.IndexOf(parts.Cast<object>().ToArray(), lesson);
        Require(preview > 0, "Intro has no merge preview");
        Set(game, "part", preview); Call(game, "Restart");
        Require(Groups(game).Count == 1, "Preview has no real merge group");
    }

    private static void AllCampaignConfigurations(PantryGameplay game)
    {
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Target HP mismatch at " + level);
            Require(Groups(game).Count == ((bool)Call(game, "HasRule", "MatchThree") ? 1 : 0), "Merge schedule mismatch at " + level);
            Require(Get(game, "lesson").ToString() == "None", "Main campaign entered a demo at " + level);
            foreach (var members in Groups(game).Values)
                Require(members.Count == 3 && members.Select(member => member.Lane).Distinct().Count() == 3,
                    "Campaign has incomplete merge group at " + level);
            var lanes = (Array)Get(game, "pending");
            for (var lane = 0; lane < lanes.Length; lane++)
                for (var row = 0; row < Lane(game, lane).Count; row++)
                    if ((int)Call(game, "BlockMechanicCount", Lane(game, lane)[row]) != 0)
                        Require(!(bool)Call(game, "IsCursedByAdjacentSource", lane, row),
                            "Adjacent curse stacks on another mechanic in level " + level);
            if (level % 500 == 0) Debug.Log("MERGE_CHECK configurations: " + level + "/2000");
        }
    }

    private sealed class Member
    { public int Lane; public int Index; public object Block; }
    private static Dictionary<int, List<Member>> Groups(PantryGameplay game)
    {
        var result = new Dictionary<int, List<Member>>();
        var lanes = (Array)Get(game, "pending");
        for (var lane = 0; lane < lanes.Length; lane++)
            for (var index = 0; index < Lane(game, lane).Count; index++)
            {
                var block = Lane(game, lane)[index]; var group = (int)Get(block, "MergeGroup");
                if (group == 0) continue;
                if (!result.ContainsKey(group)) result[group] = new List<Member>();
                result[group].Add(new Member { Lane = lane, Index = index, Block = block });
            }
        return result;
    }

    private static int[] TargetBudget(PantryGameplay game)
    {
        var budget = new int[((int[])Get(game, "counts")).Length]; var board = Board(game); var hp = Hp(game);
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] >= 0 && (int)Call(game, "PixelOwner", cell) == cell) budget[board[cell]] += hp[cell];
        foreach (var cave in (IEnumerable)Get(game, "pixelCaves"))
            if (!(bool)Get(cave, "Open"))
                foreach (var pixel in (IEnumerable)Get(cave, "Pixels")) budget[(int)Get(pixel, "Color")] += (int)Get(pixel, "Hp");
        return budget;
    }
    private static int[] Supply(PantryGameplay game, bool includeTray = false)
    {
        var supply = new int[((int[])Get(game, "counts")).Length];
        foreach (IEnumerable lane in (IEnumerable)Get(game, "pending"))
            foreach (var block in lane) Add(block);
        if (includeTray) foreach (var block in (Array)Get(game, "queue")) Add(block);
        return supply;
        void Add(object block) { var color = (int)Get(block, "Color"); if (color >= 0) supply[color] += (int)Get(block, "Remaining"); }
    }
    private static IList Lane(PantryGameplay game, int lane) => (IList)((Array)Get(game, "pending")).GetValue(lane);
    private static int[] Board(PantryGameplay game) => (int[])Get(game, "board");
    private static int[] Hp(PantryGameplay game) => (int[])Get(game, "pixelHp");
    private static Type Nested(string name) => typeof(PantryGameplay).GetNestedType(name, All);
    private static object EnumValue(string type, string name) => Enum.Parse(Nested(type), name);
    private static object Block(int color, int ammo, int group = 0, string rule = null)
    {
        var block = Activator.CreateInstance(Nested("AntBlock"), All, null,
            new[] { (object)color, ammo, EnumValue("BlockRule", rule ?? (group > 0 ? "Merge" : "Normal")) }, null);
        Set(block, "MergeGroup", group); return block;
    }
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
