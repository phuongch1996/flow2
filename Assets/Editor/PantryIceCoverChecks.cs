using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run Tools/test-ice-covers.py against actual gameplay, with only the ads adapter stubbed.
public static class PantryIceCoverChecks
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;

    public static void Run()
    {
        var preferences = new Dictionary<string, int?>();
        foreach (var key in new[] { "Pantry.Gold", "Pantry.Campaign.CurrentLevel", "Pantry.Mechanics.CurrentLevel",
            "Pantry.Booster.1", "Pantry.Booster.2", "Pantry.Booster.3", "Pantry.Booster.4",
            "Pantry.Tutorial.241", "Pantry.Tutorial.241.IceCover" })
            preferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        var host = new GameObject("ICE_COVER runtime checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CampaignData(game);
            TargetingAndLayers(game);
            BoosterInteractions(game);
            MultiCoverAndValidation(game);
            IntroductionAndPreviews(game);
            AllCampaignConfigurations(game);
            Debug.Log("ICE_COVER_CHECK PASS: " + assertions + " assertions; campaign budgets, protection, layers, hit batches, boosters, validation, intro, practice/previews and 2000 configurations.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("ICE_COVER_CHECK FAIL: " + error);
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
            .Where(row => row.Contains("|") && row.Split('|')[1].Trim().Split(',').Contains("Ice") &&
                !row.Split('|')[1].Trim().Split(',').Contains("FireAnts"))
            .Select(row => int.Parse(row.Split('|')[0])).ToList();
        Require(levels.Count == 314, "Stored non-fire Ice schedule changed");
        levels.Remove(211); levels.Remove(501); // Dedicated cave / hidden-key introductions.
        levels.Add(241); Require(levels.Count == 313, "Runtime ice-cover schedule differs"); return levels;
    }

    private static void CampaignData(PantryGameplay game)
    {
        var boardType = typeof(PantryGameplay).Assembly.GetType("PantryCampaignBoard", true);
        Set(game, "practice", false);
        foreach (var level in Levels())
        {
            Call(game, "OpenLevel", level); Require(Covers(game).Count == 1, "Missing ice cover at " + level);
            var ice = Covers(game)[0]; var covered = Cells(game, ice);
            var borders = (int[])Get(ice, "Borders"); var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
            var colors = covered.Select(cell => board[cell]).Distinct().ToArray();
            Require(colors.Length == 1 && colors[0] >= 0 && borders.Length >= 1 && borders.Length <= 3,
                "Invalid cover color/layer budget at " + level);
            Require(!(bool)Get(ice, "Open") && (int)Call(game, "IceLayersRemaining", ice) == borders.Length,
                "Cover starts open or has wrong layers at " + level);
            foreach (var cell in covered)
                Require((bool)Call(game, "IsIceCovered", cell) && hp[cell] > 0 && (int)Call(game, "PixelOwner", cell) == cell &&
                    ((Array)Get(game, "pixelRules")).GetValue(cell).ToString() == "Normal" &&
                    !(bool)Call(game, "IsWoodCovered", cell) && !(bool)Call(game, "IsCaveCovered", cell) &&
                    !(bool)Call(game, "IsCaveBorderPixel", cell), "Cover overlaps protected pixels at " + level);
            foreach (var border in borders)
                Require(board[border] == colors[0] && hp[border] > 0 && (bool)Call(game, "IsExposed", border) &&
                    !(bool)Call(game, "IsIceCovered", border) && !(bool)Call(game, "IsCaveBorderPixel", border),
                    "Layer requires an inaccessible, later-color or shared cave border at " + level);
            var baseline = boardType.GetMethod("Create", All).Invoke(null, new[] { (object)level, Get(game, "referenceProfile") });
            var expected = new int[((int[])Get(baseline, "Counts")).Length];
            foreach (IEnumerable lane in (IEnumerable)Get(baseline, "Lanes"))
                foreach (var b in lane) expected[(int)Get(b, "Item1")] += (int)Get(b, "Item2");
            Require(TargetBudget(game).SequenceEqual((int[])Get(baseline, "Counts")) && Supply(game).SequenceEqual(expected),
                "Ice cover changed target HP or plane ammo at " + level);
            var savedColors = covered.Select(cell => board[cell]).ToArray(); var savedHp = covered.Select(cell => hp[cell]).ToArray();
            for (var i = 0; i < borders.Length; i++)
            {
                var border = borders[i];
                while (hp[border] > 0) { Call(game, "SpendMatchingCapacity", board[border]); Call(game, "DamagePixel", border); }
                Call(game, "RefreshOutside");
                Require((int)Call(game, "IceLayersRemaining", ice) == borders.Length - i - 1 &&
                    (bool)Get(ice, "Open") == (i + 1 == borders.Length), "Layer batch or opening is wrong at " + level);
                Require(covered.Select(cell => board[cell]).SequenceEqual(savedColors) && covered.Select(cell => hp[cell]).SequenceEqual(savedHp),
                    "Melting ice damaged/recreated underlying pixels at " + level);
            }
            Require(covered.All(cell => !(bool)Call(game, "IsIceCovered", cell)), "Zero-layer cover still blocks pixels at " + level);
            Call(game, "RefreshOutside"); Require((bool)Get(ice, "Open"), "Repeated refresh restores an opened cover at " + level);
        }
        Debug.Log("ICE_COVER_CHECK campaign: 313 levels preserve per-color HP/ammo; reachable same-color borders remove layers once and retain underlying pixels.");
    }

    private static void Fixture(PantryGameplay game)
    {
        Set(game, "practice", false); Call(game, "OpenLevel", 241);
        Call(game, "ResetIceCovers"); Call(game, "ResetCaves"); Call(game, "ResetWood"); Call(game, "ResetHiddenKeys");
        typeof(PantryGameplay).GetProperty("Size", All).SetValue(game, 7);
        var board = Enumerable.Repeat(-1, 49).ToArray(); var hp = new int[49];
        foreach (var cell in new[] { 9, 10, 16, 17, 23, 24 }) { board[cell] = 0; hp[cell] = 1; }
        hp[9] = 2; board[40] = 1; hp[40] = 1;
        Set(game, "board", board); Set(game, "pixelHp", hp); Set(game, "pixelRules", Array.CreateInstance(Nested("PixelRule"), 49));
        Set(game, "pixelOwners", null); Set(game, "bigWidths", null); Set(game, "bigHeights", null); Set(game, "bigPixel", -1);
        Set(game, "reservedHits", new int[49]); Set(game, "counts", new[] { 7, 1 }); Set(game, "remaining", 7); Set(game, "total", 7);
        Set(game, "levelCleared", false); Set(game, "lost", false); Set(game, "atHome", false);
        Set(game, "settingsOpen", false); Set(game, "tutorialOpen", false); Set(game, "hasTargets", false);
        Set(game, "booster", EnumValue("Booster", "None"));
        Trips(game).Clear(); var queue = (Array)Get(game, "queue"); Array.Clear(queue, 0, queue.Length);
        for (var lane = 0; lane < Lanes(game).Length; lane++) Lane(game, lane).Clear();
        Lane(game, 0).Add(Block(0, 7)); Lane(game, 1).Add(Block(1, 1));
        var inventory = (int[])Get(game, "boosterInventory"); for (var i = 1; i < inventory.Length; i++) inventory[i] = 10;
        Call(game, "UpdateBoardView"); Call(game, "RefreshOutside");
        Call(game, "AddIceCover", 16, 2, 2, new[] { 9, 10 });
    }

    private static void TargetingAndLayers(PantryGameplay game)
    {
        Fixture(game); var ice = Covers(game)[0];
        foreach (var rule in Enum.GetValues(Nested("BlockRule")))
            Require(!(bool)Call(game, "CanEat", 16, rule), "Aircraft type bypasses ice cover: " + rule);
        Set(game, "remaining", 0); Call(game, "CheckLevelClear");
        Require(!(bool)Get(game, "levelCleared") && (int)Get(game, "remaining") == 7, "Win ignores covered live pixels");
        Call(game, "SendBlock", 0, 0); var trip = Trips(game)[0];
        Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
        Require(new[] { 9, 10 }.Contains((int)Get(trip, "Target")), "Plane targets covered pixels instead of border");

        Fixture(game); ice = Covers(game)[0];
        Call(game, "SpendMatchingCapacity", 0); Call(game, "DamagePixel", 9); Call(game, "RefreshOutside");
        Require((int)Call(game, "IceLayersRemaining", ice) == 2 && (bool)Call(game, "IsIceCovered", 16), "Partial border HP removes a layer");
        Call(game, "SpendMatchingCapacity", 0); Call(game, "DamagePixel", 9); Call(game, "RefreshOutside");
        Require((int)Call(game, "IceLayersRemaining", ice) == 1 && (bool)Call(game, "IsIceCovered", 16), "First cleared border opens two-layer ice");
        Call(game, "RefreshOutside"); Require((int)Call(game, "IceLayersRemaining", ice) == 1, "Repeated refresh spends a border twice");
        Call(game, "SpendMatchingCapacity", 0); Call(game, "DamagePixel", 10); Call(game, "RefreshOutside");
        Require((bool)Get(ice, "Open") && !(bool)Call(game, "IsIceCovered", 16) &&
            ((int[])Get(game, "counts")).SequenceEqual(new[] { 4, 1 }) && Supply(game).SequenceEqual(new[] { 4, 1 }),
            "Final layer changes HP/ammo budget or fails to reveal");

        Fixture(game); ((int[])Get(game, "pixelHp"))[9] = 1; ((int[])Get(game, "counts"))[0] = 6;
        Lane(game, 0).Clear(); Lane(game, 0).Add(Block(0, 1)); Lane(game, 0).Add(Block(0, 5));
        Call(game, "SendBlock", 0, 0); Call(game, "SendBlock", 0, 0);
        foreach (var flight in Trips(game)) { Set(flight, "Ready", -1f); Set(flight, "NextShot", -1f); }
        Call(game, "FindNextBites");
        Require(Trips(game).Cast<object>().Select(flight => (int)Get(flight, "Target")).Distinct().Count() == 2,
            "Projectile reservations overbook a one-HP ice border");
        foreach (var flight in Trips(game)) { Set(flight, "Hit", -1f); Set(flight, "NextShot", float.PositiveInfinity); }
        Call(game, "Update");
        Require((bool)Get(Covers(game)[0], "Open") && ((int[])Get(game, "reservedHits")).All(value => value == 0) &&
            ((int[])Get(game, "pixelHp"))[16] == 1 && (int)Get(game, "remaining") == 5, "Concurrent final borders corrupt opening, reservation or pixel HP");
        Debug.Log("ICE_COVER_CHECK runtime: all aircraft blocked by cover, full border HP required, layers consumed once, concurrent borders open atomically, covered pixels count toward victory.");
    }

    private static void BoosterInteractions(PantryGameplay game)
    {
        foreach (var booster in new[] { "Gun", "Ufo" })
        {
            Fixture(game); var before = ((int[])Get(game, "counts")).ToArray(); Call(game, "SendBlock", 0, 0);
            var trip = Trips(game)[0]; Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
            var target = (int)Get(trip, "Target"); var reserved = ((int[])Get(game, "reservedHits")).ToArray();
            Set(game, "booster", EnumValue("Booster", booster)); Call(game, "UseOnBoard", 16);
            Require(((int[])Get(game, "counts")).SequenceEqual(before) && (int)Get(trip, "Target") == target &&
                ((int[])Get(game, "reservedHits")).SequenceEqual(reserved) && Get(game, "booster").ToString() == booster,
                booster + " on covered pixel consumes booster/ammo or cancels live shot");
            Call(game, "UseOnBoard", 9);
            Require((bool)Get(Covers(game)[0], "Open") && ((int[])Get(game, "counts")).SequenceEqual(new[] { 4, 1 }) &&
                Supply(game).SequenceEqual(new[] { 4, 1 }), booster + " retroactively destroys newly uncovered pixels or charges extra ammo");
            Require(new[] { 16, 17, 23, 24 }.All(cell => ((int[])Get(game, "pixelHp"))[cell] == 1) &&
                ((int[])Get(game, "reservedHits")).All(value => value == 0), booster + " left damaged covered pixels/canceled reservations");
            Set(trip, "NextShot", -1f); Call(game, "FindNextBites");
            Require(new[] { 16, 17, 23, 24 }.Contains((int)Get(trip, "Target")), "Target cache stays blocked after ice melts");
            Set(game, "booster", EnumValue("Booster", "Ufo")); Call(game, "UseOnBoard", 16);
            Require(((int[])Get(game, "counts")).SequenceEqual(new[] { 0, 1 }) && Supply(game).SequenceEqual(new[] { 0, 1 }),
                "A later booster cannot clear revealed pixels with correct canceled-shot accounting");
        }
        Debug.Log("ICE_COVER_CHECK boosters: direct cover clicks preserve inventory/flight; Gun/UFO remove borders but leave newly revealed pixels intact for subsequent shots/actions.");
    }

    private static void MultiCoverAndValidation(PantryGameplay game)
    {
        Fixture(game); var board = (int[])Get(game, "board"); var hp = (int[])Get(game, "pixelHp");
        board[39] = 1; hp[39] = 1; ((int[])Get(game, "counts"))[1]++; Lane(game, 1)[0] = Block(1, 2);
        Set(game, "remaining", 8); Set(game, "total", 8); Call(game, "RefreshOutside");
        Call(game, "AddIceCover", 40, 1, 1, new[] { 39 });
        while (hp[9] > 0) Call(game, "DamagePixel", 9); Call(game, "DamagePixel", 10); Call(game, "RefreshOutside");
        Require((bool)Get(Covers(game)[0], "Open") && !(bool)Get(Covers(game)[1], "Open") && (bool)Call(game, "IsIceCovered", 40),
            "Opening one cover damages/opens another");
        Call(game, "DamagePixel", 39); Call(game, "RefreshOutside");
        Require((bool)Get(Covers(game)[1], "Open") && !(bool)Call(game, "IsIceCovered", 40), "Second cover does not open independently");

        Fixture(game); board = (int[])Get(game, "board"); hp = (int[])Get(game, "pixelHp");
        board[7] = board[8] = 0; hp[7] = hp[8] = 1; ((int[])Get(game, "counts"))[0] += 2;
        Lane(game, 0)[0] = Block(0, 9); Set(game, "remaining", 9); Set(game, "total", 9);
        var rejectedCave = false;
        try { Call(game, "AddPixelCave", 8, 1, 1, new[] { 9 }); } catch (Exception) { rejectedCave = true; }
        Require(rejectedCave && board[8] == 0 && hp[8] == 1 && !(bool)Call(game, "IsCaveCovered", 8),
            "Cave accepted an ice border as its opening guard");
        Call(game, "AddPixelCave", 8, 1, 1, new[] { 7 });
        Call(game, "SpendMatchingCapacity", 0); Call(game, "DamagePixel", 7);
        Call(game, "RefreshOutside");
        Require(!(bool)Call(game, "IsCaveCovered", 8) && board[8] == 0 && hp[8] == 1 &&
            (bool)Call(game, "IsIceCovered", 16) && (int)Call(game, "IceLayersRemaining", Covers(game)[0]) == 2,
            "Clearing a cave guard removes an ice layer or loses stored HP");
        Call(game, "SpendMatchingCapacity", 0); Call(game, "DamagePixel", 8);
        for (var hit = 0; hit < 2; hit++) { Call(game, "SpendMatchingCapacity", 0); Call(game, "DamagePixel", 9); }
        Call(game, "SpendMatchingCapacity", 0); Call(game, "DamagePixel", 10); Call(game, "RefreshOutside");
        Require((bool)Get(Covers(game)[0], "Open") && board[8] == -1 && hp[8] == 0 &&
            TargetBudget(game).SequenceEqual(new[] { 4, 1 }) && Supply(game).SequenceEqual(new[] { 4, 1 }),
            "Later ice opening restores a cleared cave pixel or changes ammo accounting");

        foreach (var spec in new[] {
            new object[] { -1, 2, 2, new[] { 9 } }, new object[] { 48, 2, 2, new[] { 9 } },
            new object[] { 16, 0, 2, new[] { 9 } }, new object[] { 16, 2, 2, new int[0] },
            new object[] { 16, 2, 2, new[] { 16 } }, new object[] { 16, 2, 2, new[] { 9, 9 } },
            new object[] { 16, 2, 2, new[] { 40 } }, new object[] { 16, 3, 2, new[] { 9 } } })
        {
            Fixture(game); Call(game, "ResetIceCovers"); var saved = ((int[])Get(game, "board")).ToArray();
            var rejected = false; try { Call(game, "AddIceCover", spec); } catch (Exception) { rejected = true; }
            Require(rejected && Covers(game).Count == 0 && ((int[])Get(game, "board")).SequenceEqual(saved), "Invalid cover partially mutates state");
        }
        Fixture(game); Call(game, "ResetIceCovers");
        ((Array)Get(game, "pixelRules")).SetValue(EnumValue("PixelRule", "Key"), 16);
        RejectCover(game, 16, 2, 2, new[] { 9 }, "Cover overwrites key");
        Fixture(game); Call(game, "ResetIceCovers"); Call(game, "AddWoodBarrier", 1, 1, 1, 16);
        RejectCover(game, 16, 2, 2, new[] { 9 }, "Cover overlaps wood");
        Fixture(game); Call(game, "ResetIceCovers"); Call(game, "AddPixelCave", 16, 1, 1, new[] { 17 });
        RejectCover(game, 17, 1, 1, new[] { 10 }, "Cover hides a cave opening guard");
        Fixture(game); Call(game, "ResetIceCovers");
        ((int[])Get(game, "board"))[8] = 0; ((int[])Get(game, "pixelHp"))[8] = 1;
        Call(game, "AddPixelCave", 8, 1, 1, new[] { 9 });
        RejectCover(game, 16, 2, 2, new[] { 9 }, "Ice accepted a cave guard as its opening border");
    }

    private static void RejectCover(PantryGameplay game, int anchor, int width, int height, int[] borders, string reason)
    {
        var rejected = false; try { Call(game, "AddIceCover", anchor, width, height, borders); } catch (Exception) { rejected = true; }
        Require(rejected && Covers(game).Count == 0, reason);
    }

    private static void IntroductionAndPreviews(PantryGameplay game)
    {
        PlayerPrefs.SetInt("Pantry.Tutorial.241", 1);
        PlayerPrefs.DeleteKey("Pantry.Tutorial.241.IceCover");
        Set(game, "practice", false); Call(game, "OpenLevel", 241);
        Require((bool)Get(game, "tutorialOpen") && Get(game, "tutorialPreview").ToString() == "IceCover",
            "The old curse tutorial preference suppresses the new ice-cover introduction");
        Call(game, "CloseTutorial"); Call(game, "PrepareTutorial");
        Require(!(bool)Get(game, "tutorialOpen"), "New ice tutorial repeats after being acknowledged");
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "settingsOpen", false);
        Require((int)Get(game, "total") == 13 && Cells(game, Covers(game)[0]).Length == 4 &&
            (int)Call(game, "IceLayersRemaining", Covers(game)[0]) == 2, "Intro241 should have four pixels under two layers");
        var sawOpen = false; var sawFinal = false;
        for (var turn = 0; turn < 1000 && !(bool)Get(game, "levelCleared"); turn++)
        {
            for (var lane = 0; lane < Lanes(game).Length; lane++) if ((bool)Call(game, "CanSendBlock", lane, 0)) Call(game, "SendBlock", lane, 0);
            foreach (var trip in Trips(game))
            { Set(trip, "Ready", -1f); Set(trip, "NextShot", -1f); Set(trip, "Hit", -1f); Set(trip, "ExitEnd", -1f); }
            Call(game, "Update"); sawOpen |= (bool)Get(Covers(game)[0], "Open");
            if ((int)Get(game, "remaining") == 1 && Trips(game).Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0))
            { sawFinal = true; Require(!(bool)Get(game, "levelCleared"), "Ice intro wins before final projectile"); }
        }
        Require(sawOpen && sawFinal && (bool)Get(game, "levelCleared") && Supply(game).All(ammo => ammo == 0) &&
            ((int[])Get(game, "counts")).All(value => value == 0), "Intro241 fails real dispatch/melt/Update or leaves target/ammo budget");
        Call(game, "Restart"); Require(!(bool)Get(Covers(game)[0], "Open") && (int)Call(game, "IceLayersRemaining", Covers(game)[0]) == 2,
            "Restart does not restore ice layers");
        var lesson = EnumValue("Lesson", "IceCover");
        Require(Convert.ToInt32(lesson) == 21 && Convert.ToInt32(EnumValue("Lesson", "HiddenKey")) == 20, "Ice lesson changes older practice ordinals");
        Set(game, "practice", true); Call(game, "OpenLevel", 22);
        Require(Covers(game).Count == 1 && TargetBudget(game).SequenceEqual(Supply(game)), "Practice22 ice cover changes budgets");
        Set(game, "practice", false);
        foreach (var level in Levels())
        {
            Call(game, "OpenLevel", level); var parts = (Array)Get(game, "parts");
            var preview = Array.IndexOf(parts.Cast<object>().ToArray(), lesson); Require(preview > 0, "Ice cover preview missing at " + level);
            Set(game, "part", preview); Call(game, "Restart");
            Require(Covers(game).Count == 1 && TargetBudget(game).SequenceEqual(Supply(game)), "Ice preview changes HP/ammo at " + level);
        }
        Call(game, "OpenLevel", 1); Require(Covers(game).Count == 0 && Get(game, "iceCoveredCells") == null, "Ice protection leaks to ordinary level");
        Debug.Log("ICE_COVER_CHECK intro: real shots melt two layers and finish241 with exact ammo; final projectile, restart, Practice22/all313 previews checked.");
    }

    private static void AllCampaignConfigurations(PantryGameplay game)
    {
        Set(game, "practice", false);
        for (var level = 1; level <= 2000; level++)
        {
            Call(game, "OpenLevel", level);
            var expected = (bool)Call(game, "HasRule", "IceCover") || ((bool)Call(game, "HasRule", "Ice") && !(bool)Call(game, "HasRule", "FireAnts"));
            Require(Covers(game).Count == (expected ? 1 : 0), "Ice-cover schedule mismatch at " + level);
            Require(TargetBudget(game).SequenceEqual((int[])Get(game, "counts")), "Ice cover changes target budget at " + level);
            Require(Get(game, "lesson").ToString() == "None", "Campaign enters ice demo at " + level);
            if (level % 500 == 0) Debug.Log("ICE_COVER_CHECK configurations: " + level + "/2000");
        }
    }

    private static IList Covers(PantryGameplay game) => (IList)Get(game, "iceCovers");
    private static int[] Cells(PantryGameplay game, object ice)
    {
        var cells = new List<int>(); var size = (int)Get(game, "Size"); var anchor = (int)Get(ice, "Anchor");
        for (var y = 0; y < (int)Get(ice, "Height"); y++)
            for (var x = 0; x < (int)Get(ice, "Width"); x++) cells.Add(anchor + y * size + x);
        return cells.ToArray();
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
