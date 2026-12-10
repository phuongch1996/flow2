using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run Tools/test-auto.py against actual gameplay, with only the ads adapter stubbed.
public static class PantryAutoChecks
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
        var host = new GameObject("AUTO runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CampaignConfigurations(game);
            AnyColumnAndChaining(game);
            CapacityAndBlockers(game);
            SelectionEffects(game);
            FrameAndPause(game);
            BoosterInteractions(game);
            IntroductionAndReset(game);
            Debug.Log("AUTO_CHECK PASS: " + assertions + " assertions; 2000 configurations, all AUTO levels, selection effects, capacity, pause, boosters, intro and reset.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("AUTO_CHECK FAIL: " + error);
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

    private static void CampaignConfigurations(PantryGameplay game)
    {
        var schedule = Resources.Load<TextAsset>("FoodHuntMechanics064").text.Split('\n');
        var tagged = schedule.Where(line => line.Contains("|"))
            .Where(line => line.Split('|')[1].Trim().Split(',').Contains("AutoBox"))
            .Select(line => int.Parse(line.Split('|')[0])).ToHashSet();
        Require(tagged.Count == 246, "Original AUTO schedule changed");
        tagged.Add(341);
        tagged.Remove(501); // Replaced by the game's dedicated hidden-key introduction.
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true);
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            var planes = Lanes(game).Cast<IEnumerable>().SelectMany(lane => lane.Cast<object>()).ToArray();
            var autos = planes.Where(block => Get(block, "Rule").ToString() == "Auto").ToArray();
            Require(autos.Length == (tagged.Contains(level) ? 1 : 0), "AUTO schedule mismatch at " + level);
            Require(Get(game, "lesson").ToString() == "None", "Campaign entered demo at " + level);
            Require(Trips(game).Count == 0, "AUTO launched during level setup at " + level);
            foreach (var plane in autos)
                Require((int)Get(plane, "Remaining") > 0 && (int)Call(game, "BlockMechanicCount", plane) == 1 &&
                    !(bool)Get(plane, "InPipe") && (int)Get(plane, "SwapGroup") == 0 &&
                    (int)Get(plane, "MergeGroup") == 0, "AUTO overwrote another mechanic at " + level);
            var baseline = boardType.GetMethod("Create", All).Invoke(null,
                new[] { (object)level, Get(game, "referenceProfile") });
            var baselineAmmo = new int[((int[])Get(baseline, "Counts")).Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var block in lane) baselineAmmo[(int)Get(block, "Item1")] += (int)Get(block, "Item2");
            Require(Supply(game).SequenceEqual(baselineAmmo), "AUTO construction changed per-color ammo at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(baseline, "Counts")), "Target HP changed at " + level);
            if (tagged.Contains(level))
            {
                // Reapply to an otherwise identical post-mechanic setup. Only the
                // rule on one ordinary aircraft may change, never position/metadata.
                for (var lane = 0; lane < Lanes(game).Length; lane++)
                    for (var row = 0; row < Lane(game, lane).Count; row++)
                        if (Get(Lane(game, lane)[row], "Rule").ToString() == "Auto")
                        { var b = Lane(game, lane)[row]; Set(b, "Rule", EnumValue("BlockRule", "Normal")); Lane(game, lane)[row] = b; }
                var before = Lanes(game).Cast<IEnumerable>().Select(lane => lane.Cast<object>().ToArray()).ToArray();
                Call(game, "ApplyReferenceAutoPlanes");
                for (var lane = 0; lane < before.Length; lane++)
                    for (var row = 0; row < before[lane].Length; row++)
                    {
                        var b = Lane(game, lane)[row]; var a = before[lane][row];
                        foreach (var field in Nested("AntBlock").GetFields(All).Where(field => !field.IsStatic && field.Name != "Rule"))
                            Require(Equals(field.GetValue(a), field.GetValue(b)), "AUTO moved/changed " + field.Name + " at " + level);
                        Require(Equals(Get(a, "Rule"), Get(b, "Rule")) ||
                            (Get(a, "Rule").ToString() == "Normal" && Get(b, "Rule").ToString() == "Auto"),
                            "AUTO replaced existing rule at " + level);
                    }
            }
            if (level % 500 == 0) Debug.Log("AUTO_CHECK configurations: " + level + "/2000");
        }
        Debug.Log("AUTO_CHECK campaign: 245 retained tagged levels + intro341 (501 is hidden-key intro); aircraft order, mechanics, color ammo and target budgets retained.");
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 341);
        for (var lane = 0; lane < Lanes(game).Length; lane++) Lane(game, lane).Clear();
        Set(game, "atHome", false); Set(game, "settingsOpen", false); Set(game, "tutorialOpen", false);
        Set(game, "levelCleared", false); Set(game, "lost", false);
        Set(game, "booster", EnumValue("Booster", "None"));
        var inventory = (int[])Get(game, "boosterInventory");
        for (var i = 1; i < inventory.Length; i++) inventory[i] = 10;
    }

    private static void AnyColumnAndChaining(PantryGameplay game)
    {
        Fixture(game);
        Lane(game, 2).Add(Block(0, 3, "Auto"));
        Lane(game, 2).Add(Block(0, 4, "Auto"));
        Lane(game, 2).Add(Block(1, 2));
        Lane(game, 1).Add(Block(1, 5)); Lane(game, 1).Add(Block(1, 6, "Auto"));
        Require(!(bool)Call(game, "CanSendBlock", 2, 0), "AUTO allows manual dispatch");
        Set(game, "booster", EnumValue("Booster", "CherryPick"));
        Require(!(bool)Call(game, "CanSendBlock", 1, 1), "Cherry Pick launches buried AUTO");
        var before = Supply(game);
        Call(game, "TryDispatchAuto");
        Require(Trips(game).Count == 2 && Lane(game, 2).Count == 1 && Lane(game, 1).Count == 2,
            "AUTO does not chain at column2 or skips ordinary heads");
        Require(Supply(game).SequenceEqual(before), "AUTO launch added/lost ammo");
        Require(Get(game, "booster").ToString() == "CherryPick" && ((int[])Get(game, "boosterInventory"))[2] == 10,
            "Automatic launch consumed selected Cherry Pick");

        Fixture(game);
        Lane(game, 0).Add(Block(0, 3, "Auto")); Lane(game, 1).Add(Block(1, 4, "Auto"));
        FillTray(game, 4);
        Call(game, "TryDispatchAuto");
        int firstColumn = (int)Call(game, "AircraftColumn", 0) < (int)Call(game, "AircraftColumn", 1) ? 0 : 1;
        Require(Lane(game, firstColumn).Count == 0 && Lane(game, 1 - firstColumn).Count == 1 && Trips(game).Count == 5,
            "Simultaneous heads do not respect left-to-right priority/one free bay");
    }

    private static void CapacityAndBlockers(PantryGameplay game)
    {
        Fixture(game); Lane(game, 2).Add(Block(0, 9, "Auto")); FillTray(game, 5);
        Call(game, "TryDispatchAuto");
        Require(Lane(game, 2).Count == 1 && Trips(game).Count == 5, "AUTO enters full tray");
        Set(game, "lost", true); Call(game, "Revive");
        Require(Lane(game, 2).Count == 0 && Trips(game).Count == 6, "AUTO does not enter revived slot");

        Fixture(game); Lane(game, 2).Add(Block(0, 9, "Auto")); FillTray(game, 5);
        Call(game, "SelectBooster", EnumValue("Booster", "AddSlot"));
        Require(Lane(game, 2).Count == 0 && Trips(game).Count == 6, "AUTO does not enter AddSlot bay");

        Fixture(game); Lane(game, 2).Add(Block(0, 9, "Auto")); FillTray(game, 4);
        Set(game, "lockedClampBays", 1); Lane(game, 0).Add(Block(-1, 0, "Clamp"));
        Call(game, "TryDispatchAuto"); Require(Lane(game, 2).Count == 1, "AUTO occupies clamp-locked bay");
        Call(game, "SendBlock", 0, 0);
        Require(Lane(game, 2).Count == 0 && Trips(game).Count == 5, "Opening clamp did not launch waiting AUTO");

        foreach (var field in new[] { "FrozenRemaining", "LockCount" })
        {
            Fixture(game); var b = Block(0, 9, "Auto"); Set(b, field, 1); Lane(game, 2).Add(b);
            Call(game, "TryDispatchAuto"); Require(Trips(game).Count == 0, "AUTO bypasses " + field);
        }
        Fixture(game); var switched = Block(0, 9, "Auto"); Set(switched, "HasSwitch", true);
        Lane(game, 2).Add(switched); Call(game, "TryDispatchAuto");
        Require(Trips(game).Count == 0, "AUTO bypasses closed switch");
        Fixture(game); Lane(game, 2).Add(Block(0, 9, "Auto")); Lane(game, 1).Add(Block(1, 4, "Curse"));
        Lane(game, 0).Add(Block(0, 4));
        Call(game, "TryDispatchAuto");
        Require(Lane(game, 2).Count == 0 && Trips(game).Count == 1, "Adjacent curse stacks on an AUTO plane");
        Require(!(bool)Call(game, "CanTransferBlock", 0, 0), "Adjacent curse no longer locks a plain plane");
        Call(game, "SendBlock", 1, 0);
        Require((bool)Call(game, "CanTransferBlock", 0, 0), "Removing curse did not release the plain plane");
    }

    private static void SelectionEffects(PantryGameplay game)
    {
        Fixture(game);
        var frozen = Block(1, 4); Set(frozen, "FrozenRemaining", 3); Lane(game, 0).Add(frozen);
        var switched = Block(1, 4); Set(switched, "HasSwitch", true); Set(switched, "SwitchOpen", false);
        Lane(game, 0).Add(switched);
        var first = Block(0, 3, "Swap"); Set(first, "SwapGroup", 42); Lane(game, 1).Add(first);
        var second = Block(1, 4, "Swap"); Set(second, "SwapGroup", 42); Lane(game, 1).Add(second);
        Lane(game, 2).Add(Block(0, 9, "Auto"));
        Call(game, "TryDispatchAuto");
        Require((int)Get(Lane(game, 0)[0], "FrozenRemaining") == 2, "AUTO did not reduce freeze once");
        Require((bool)Get(Lane(game, 0)[1], "SwitchOpen"), "AUTO did not toggle switch once");
        Require((int)Get(Lane(game, 1)[0], "Color") == 1, "AUTO did not swap a pair once");

        Fixture(game); Lane(game, 0).Add(Block(0, 2));
        Lane(game, 2).Add(Block(0, 3, "Auto")); Lane(game, 2).Add(Block(0, 4, "Auto"));
        frozen = Block(1, 4); Set(frozen, "FrozenRemaining", 4); Lane(game, 1).Add(frozen);
        Call(game, "SendBlock", 0, 0);
        Require((int)Get(Lane(game, 1)[0], "FrozenRemaining") == 1 && Trips(game).Count == 3,
            "Manual + two AUTO launches did not count as exactly three selections");
    }

    private static void FrameAndPause(PantryGameplay game)
    {
        foreach (var pause in new[] { "atHome", "settingsOpen", "tutorialOpen" })
        {
            Fixture(game); Lane(game, 2).Add(Block(0, 9, "Auto")); Set(game, pause, true);
            Call(game, "Update"); Require(Trips(game).Count == 0, "AUTO runs during " + pause);
            Set(game, pause, false); Call(game, "Update");
            Require(Lane(game, 2).Count == 0 && Trips(game).Count == 1 && (bool)Get(game, "hasTargets"),
                "First AUTO head is stranded when no worker exists after " + pause);
        }
        Fixture(game); Lane(game, 2).Add(Block(0, 9, "Auto")); Set(game, "levelCleared", true);
        Call(game, "TryDispatchAuto"); Require(Trips(game).Count == 0, "AUTO launches after victory");

        Fixture(game); FillTray(game, 5); Lane(game, 2).Add(Block(0, 9, "Auto"));
        // Fire the final shot from one plane; an exiting plane/projectile must
        // remain alive while the just-freed bay can be reused by AUTO next frame.
        var queue = (Array)Get(game, "queue"); var b = queue.GetValue(0); Set(b, "Remaining", 1); queue.SetValue(b, 0);
        foreach (var trip in Trips(game)) { Set(trip, "Ready", float.PositiveInfinity); }
        var firing = Trips(game)[0]; Set(firing, "Ready", -1f); Set(firing, "NextShot", -1f);
        Call(game, "FindNextBites");
        Require((bool)Get(firing, "Exiting") && (int)Get(firing, "Target") >= 0, "Final shot fixture did not leave live projectile");
        Call(game, "Update");
        Require(Lane(game, 2).Count == 0 && Trips(game).Count == 6 && Trips(game).Contains(firing),
            "AUTO did not reuse freed bay or replaced exiting worker/projectile");
        Require(!(bool)Get(game, "lost"), "Waiting AUTO incorrectly produced loss");
    }

    private static void BoosterInteractions(PantryGameplay game)
    {
        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game);
            var board = (int[])Get(game, "board");
            var selected = Enumerable.Range(0, board.Length).First(cell =>
                board[cell] == 0 && !(bool)Call(game, "IsWoodCovered", cell));
            // The booster consumes the normal head first and exposes AUTO. It
            // may spend part of AUTO's ammo before launching the remainder.
            var targets = (int[])Get(game, "counts");
            Lane(game, 2).Add(Block(0, 1));
            Lane(game, 2).Add(Block(0, targets[0] - 1, "Auto"));
            for (int color = 1; color < targets.Length; color++)
                if (targets[color] > 0) Lane(game, 1).Add(Block(color, targets[color]));
            var before = Supply(game);
            Set(game, "booster", EnumValue("Booster", booster));
            Call(game, "UseOnBoard", selected);
            Require(Lane(game, 2).Count == 0, booster + " did not drain/expose AUTO head");
            var left = ((int[])Get(game, "counts"))[0];
            Require(Supply(game)[0] == left && left < before[0], booster + " broke remaining AUTO/color budget");
            Require(Trips(game).Count == (left > 0 ? 1 : 0), booster + " dispatched depleted AUTO or stranded live AUTO");
            Require(((int[])Get(game, "boosterInventory"))[booster == "Gun" ? 3 : 4] == 9,
                booster + " was consumed more than once by AUTO launch");
        }
        Fixture(game); Lane(game, 0).Add(Block(0, 1, "Auto")); Lane(game, 0).Add(Block(0, 4, "Auto"));
        Call(game, "SpendMatchingCapacity", 0); Call(game, "TryDispatchAuto");
        Require(Trips(game).Count == 1 && (int)Get(((Array)Get(game, "queue")).GetValue(0), "Remaining") == 4,
            "Depleted AUTO was dispatched or next AUTO was stranded");
    }

    private static void IntroductionAndReset(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 341);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        Require((int)Get(game, "total") == 19 && ((int[])Get(game, "counts")).SequenceEqual(new[] { 15, 4 }),
            "Intro341 did not use custom two-color layout");
        var sawAuto = false; var sawFinalProjectile = false;
        for (var turn = 0; turn < 1000 && !(bool)Get(game, "levelCleared"); turn++)
        {
            for (var lane = 0; lane < Lanes(game).Length; lane++)
                if ((bool)Call(game, "CanSendBlock", lane, 0)) Call(game, "SendBlock", lane, 0);
            foreach (var trip in Trips(game))
            {
                sawAuto |= Get(trip, "Rule").ToString() == "Auto";
                Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f);
            }
            Call(game, "Update");
            if ((int)Get(game, "remaining") == 1 && Trips(game).Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            { sawFinalProjectile = true; Require(!(bool)Get(game, "levelCleared"), "Intro wins before last projectile"); }
        }
        Require(sawAuto && sawFinalProjectile && (bool)Get(game, "levelCleared"), "AUTO intro did not finish through real dispatcher/Update");
        Require(Supply(game).All(count => count == 0) && ((int[])Get(game, "counts")).All(count => count == 0),
            "AUTO intro ended with leftover ammo/targets");
        Call(game, "Restart");
        Require(Trips(game).Count == 0 && Lane(game, 0).Count == 2 && Get(Lane(game, 0)[1], "Rule").ToString() == "Auto",
            "Restart did not restore AUTO introduction");
        var lesson = EnumValue("Lesson", "AutoBox");
        Set(game, "practice", true); Call(game, "OpenLevel", Convert.ToInt32(lesson) + 1);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        Call(game, "SendBlock", 0, 0);
        Require(Trips(game).Cast<object>().Any(trip => Get(trip, "Rule").ToString() == "Auto"), "Practice still uses broken AUTO demo");
        Set(game, "practice", false); Call(game, "OpenLevel", 341);
        var parts = (Array)Get(game, "parts"); var preview = Array.IndexOf(parts.Cast<object>().ToArray(), lesson);
        Require(preview > 0, "AUTO intro has no Try rules preview");
        Set(game, "part", preview); Call(game, "Restart"); Call(game, "SendBlock", 0, 0);
        Require(Trips(game).Cast<object>().Any(trip => Get(trip, "Rule").ToString() == "Auto"), "Preview does not use shared AUTO dispatcher");
        Call(game, "OpenLevel", 1);
        Require(Trips(game).Count == 0 && !Lanes(game).Cast<IEnumerable>().SelectMany(lane => lane.Cast<object>())
            .Any(block => Get(block, "Rule").ToString() == "Auto"), "AUTO leaked into ordinary level");
        Debug.Log("AUTO_CHECK intro: real launches/Update finish341, final projectile delays victory; restart/practice/preview checked.");
    }

    private static void FillTray(PantryGameplay game, int count)
    {
        for (var bay = 0; bay < count; bay++) Call(game, "PlaceWorkerBlock", Block(0, 2));
    }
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
