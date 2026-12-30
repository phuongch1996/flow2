using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class PantryDispatchChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;

    public static void Run()
    {
        var host = new GameObject("Pantry dispatch checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var code = 0;
        try
        {
            CheckLinkRefund(game);
            CheckPracticeSwap(game);
            CheckCollectorRefund(game, false);
            CheckCollectorRefund(game, true);
            CheckCherryPick(game);
            CheckClampPreview(game);
            CheckCampaignAmmo(game);
            CheckLinkedCampaign(game);
            CheckCampaignKeyPriority(game);
            CheckCampaignFreeze(game);
            Debug.Log("DISPATCH_CHECK PASS: linked refund, Practice/Try Rules swap cleanup, collector relaunch/depletion, visible Cherry Pick rows, 1248 ammo, 32 key priority and freeze queue reachability.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("DISPATCH_CHECK FAIL: " + error);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void CheckPracticeSwap(PantryGameplay game)
    {
        OpenPractice(game, "SwapBoxes");
        var firstColor = (int)Get(Lane(game, 0)[0], "Color");
        var secondColor = (int)Get(Lane(game, 1)[0], "Color");
        Call(game, "SendBlock", 2, 0);
        Require((int)Get(Lane(game, 0)[0], "Color") == secondColor &&
            (int)Get(Lane(game, 1)[0], "Color") == firstColor,
            "An ordinary Practice launch did not swap the pair.");
        Call(game, "SendBlock", 0, 0);
        Require(Get(Lane(game, 1)[0], "Rule").ToString() == "Normal" &&
            (int)Get(Lane(game, 1)[0], "SwapGroup") == 0,
            "The remaining Practice plane kept its swap mechanic after its partner launched.");

        Set(game, "practice", false);
        Call(game, "OpenLevel", 91);
        var parts = (Array)Get(game, "parts");
        var preview = Array.FindIndex(parts.Cast<object>().ToArray(), item => item.ToString() == "SwapBoxes");
        Require(preview > 0, "Campaign 91 has no Swap Try Rules.");
        Set(game, "part", preview);
        Call(game, "Restart");
        SetAmmo(Lane(game, 0), 0, 1);
        Call(game, "SpendMatchingCapacity", (int)Get(Lane(game, 0)[0], "Color"));
        Require(Get(Lane(game, 1)[0], "Rule").ToString() == "Normal" &&
            (int)Get(Lane(game, 1)[0], "SwapGroup") == 0,
            "The remaining Try Rules plane kept its swap mechanic after a booster depleted its partner.");
    }

    private static void CheckLinkRefund(PantryGameplay game)
    {
        OpenPractice(game, "LinkedBoxes");
        SetAmmo(Lane(game, 0), 0, 1);
        SetAmmo(Lane(game, 1), 0, 1);
        Call(game, "SendBlock", 0, 0);
        FireLastShots(game, 2);

        Call(game, "CancelWaitingWorkers");
        var refunds = Lane(game, 0).Cast<object>().Take(2).ToArray();
        Require(refunds.Length == 2 && refunds.All(plane => Get(plane, "Rule").ToString() == "Normal" &&
            (int)Get(plane, "Remaining") == 1), "Returned LINK shots kept a launch-only rule or lost ammo.");
        Require((bool)Call(game, "CanSendBlock", 0, 0), "A returned LINK shot blocked its column.");
        Call(game, "SendBlock", 0, 0);
        Require(Trips(game).Count == 1, "A returned shot could not relaunch on its own.");
    }

    private static void CheckCollectorRefund(PantryGameplay game, bool depleteWithBooster)
    {
        OpenPractice(game, "BoxCollector");
        var collector = ((IList)Get(game, "pixelCaves")).Cast<object>().Single();
        var colors = (int[])Get(collector, "CollectorColors");
        colors[1] = colors[0];
        SetAmmo(Lane(game, 0), 0, 1);
        ((int[])Get(game, "board"))[0] = colors[0];
        ((int[])Get(game, "pixelHp"))[0] = 1;
        Call(game, "RefreshOutside");
        Call(game, "SendBlock", 0, 0);
        var remaining = (int)Get(collector, "CollectorRemaining");
        Require(remaining == colors.Length - 1, "A new launch did not fill one collector slot.");
        FireLastShots(game, 1);

        Call(game, "CancelWaitingWorkers");
        if (depleteWithBooster)
            Call(game, "SpendMatchingCapacity", colors[0]);
        else
            Call(game, "SendBlock", 0, 0);
        Require((int)Get(collector, "CollectorRemaining") == remaining,
            "A returned shot filled another collector slot.");
    }

    private static void CheckCherryPick(PantryGameplay game)
    {
        OpenPractice(game, "None");
        foreach (IList column in (Array)Get(game, "pending")) column.Clear();
        var lane = Lane(game, 0);
        for (var row = 0; row < 3; row++)
        {
            var plane = NewPlane();
            Set(plane, "FrozenRemaining", 1);
            lane.Add(plane);
        }
        lane.Add(NewPlane());
        Require(!(bool)Call(game, "HasPlayableBlock", true) && !(bool)Call(game, "CanTransferBlock", 0, 3),
            "Cherry Pick offered a target on the invisible fourth row.");
        lane.RemoveAt(0);
        Require((bool)Call(game, "HasPlayableBlock", true) && (bool)Call(game, "CanTransferBlock", 0, 2),
            "Cherry Pick did not offer the same aircraft once it appeared.");
    }

    private static void CheckClampPreview(PantryGameplay game)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", 205);
        var preview = Call(game, "MapReferenceRule", "Clamp");
        Require(preview.ToString() == "Clamp" && (int)Get(game, "lockedClampBays") == 1,
            "Campaign 205 did not load its playable clamp.");
        var parts = ((Array)Get(game, "parts")).Cast<object>().ToArray();
        var index = Array.IndexOf(parts, preview);
        Require(index > 0, "Campaign 205 is missing the clamp preview.");
        Set(game, "part", index);
        Call(game, "Restart");

        var slots = typeof(PantryGameplay).GetProperty("OpenBayCount", Members);
        var before = (int)slots.GetValue(game);
        var row = Lane(game, 0);
        var aircraftCount = row.Count;
        var targets = (int)Get(game, "remaining");
        Require(before == 4 && Get(row[0], "Rule").ToString() == "Clamp" &&
            (bool)Call(game, "CanSendBlock", 0, 0), "Clamp preview did not start with a removable clamp and one locked slot.");

        Call(game, "SendBlock", 0, 0);
        Require((int)slots.GetValue(game) == before + 1 && row.Count == aircraftCount - 1 &&
            (int)Get(game, "remaining") == targets && Trips(game).Count == 0 &&
            (bool)Call(game, "CanSendBlock", 0, 0), "Removing the clamp did not free exactly one tray slot.");
        Call(game, "Restart");
        Require((int)slots.GetValue(game) == before && Get(Lane(game, 0)[0], "Rule").ToString() == "Clamp",
            "Restart did not restore the preview clamp.");
    }

    private static void OpenPractice(PantryGameplay game, string lesson)
    {
        var number = Convert.ToInt32(Enum.Parse(typeof(PantryGameplay).GetNestedType("Lesson", Members), lesson)) + 1;
        Set(game, "practice", true);
        Call(game, "OpenLevel", number);
    }

    private static void CheckCampaignAmmo(PantryGameplay game)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", 1248);
        var sourceColors = (Array)Get(Get(game, "referenceProfile"), "Colors");
        var color = Array.FindIndex(sourceColors.Cast<object>().ToArray(), stat => (int)Get(stat, "SourceColor") == 2);
        var planes = ((Array)Get(game, "pending")).Cast<IList>().SelectMany(lane => lane.Cast<object>())
            .Where(plane => (int)Get(plane, "Color") == color).ToArray();
        var hp = ((int[])Get(game, "counts"))[color];
        Require(hp == 401 && planes.Sum(plane => (int)Get(plane, "Remaining")) == hp &&
            planes.Any(plane => (int)Get(plane, "Remaining") == 1 && Get(plane, "Rule").ToString() == "Normal"),
            "Campaign 1248 is short on source color 2 or lost the normal supplemental aircraft.");
    }

    private static void CheckLinkedCampaign(PantryGameplay game)
    {
        var keys = new[] { "Pantry.Gold", "Pantry.Campaign.CurrentLevel" };
        var preferences = keys.ToDictionary(key => key,
            key => PlayerPrefs.HasKey(key) ? (int?)PlayerPrefs.GetInt(key) : null);
        try
        {
            PlayLinkedLevel(game, 83, new[]
            {
                0, 1, 2, 0, 1, 2, 0, 1, 0, 1, 2, 0, 2, 0, 1, 2, 0,
                1, 2, 0, 0, 0, 0, 0, 1, 2, 0, 1, 2, 0, 0, 0, 1
            });
            PlayLinkedLevel(game, 88, new[]
            {
                0, 1, 2, 0, 1, 2, 0, 1, 0, 0, 0, 0, 0,
                1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1
            });
            Debug.Log("DISPATCH_CHECK LINK replay: 83 and 88 completed without boosters.");
        }
        finally
        {
            foreach (var entry in preferences)
                if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value);
                else PlayerPrefs.DeleteKey(entry.Key);
            PlayerPrefs.Save();
        }
    }

    private static void PlayLinkedLevel(PantryGameplay game, int number, int[] sequence)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", number);
        PlayOpenedLevel(game, number, sequence);
    }

    internal static void PlayOpenedLevel(PantryGameplay game, int number, int[] sequence)
    {
        Set(game, "atHome", false);
        Set(game, "tutorialOpen", false);
        Set(game, "pendingSpeedTutorial", false);
        Set(game, "pendingBoosterIntroduction", Enum.Parse(Get(game, "pendingBoosterIntroduction").GetType(), "None"));
        Set(game, "attemptActive", false);
        for (var turn = 0; turn < sequence.Length; turn++)
        {
            var lane = sequence[turn];
            Require((bool)Call(game, "CanSendBlock", lane, 0),
                $"LINK replay cannot choose column {lane + 1} at turn {turn + 1} in level {number}.");
            Call(game, "SendBlock", lane, 0);
            for (var tick = 0; tick < 1000; tick++)
            {
                foreach (var trip in Trips(game))
                {
                    Set(trip, "Ready", -1f);
                    Set(trip, "Hit", -1f);
                    Set(trip, "NextShot", -1f);
                    Set(trip, "ExitEnd", -1f);
                }
                Call(game, "Update");
                if (!Trips(game).Cast<object>().Any(trip => (int)Get(trip, "Target") >= 0 || (bool)Get(trip, "Exiting")))
                    break;
            }
        }
        Require((bool)Get(game, "levelCleared"), $"LINK replay did not clear level {number}.");
    }

    private static void CheckCampaignFreeze(PantryGameplay game)
    {
        Set(game, "practice", false);
        foreach (var number in new[] { 214, 221, 242, 278, 301, 364 })
        {
            Call(game, "OpenLevel", number);
            var lanes = ((Array)Get(game, "pending")).Cast<IList>().ToArray();
            var rows = new int[lanes.Length];
            var turns = 0;
            Require(lanes.SelectMany(lane => lane.Cast<object>()).Any(plane => (int)Get(plane, "FrozenRemaining") > 0),
                "Campaign " + number + " lost its freeze mechanic.");
            bool moved;
            do
            {
                moved = false;
                for (var lane = 0; lane < lanes.Length; lane++)
                    while (rows[lane] < lanes[lane].Count)
                    {
                        var plane = lanes[lane][rows[lane]];
                        if ((int)Get(plane, "FrozenRemaining") > turns) break;
                        rows[lane]++;
                        if ((int)Get(plane, "Remaining") > 0) turns++;
                        moved = true;
                    }
            } while (moved);
            Require(rows.SequenceEqual(lanes.Select(lane => lane.Count)),
                "Campaign " + number + " requires more launches than its freeze queue allows.");
        }
    }

    private static void CheckCampaignKeyPriority(PantryGameplay game)
    {
        Set(game, "practice", false);
        Call(game, "OpenLevel", 32);
        Set(game, "atHome", false);
        Set(game, "tutorialOpen", false);

        var board = (int[])Get(game, "board");
        var rules = ((Array)Get(game, "pixelRules")).Cast<object>().ToArray();
        var key = Enumerable.Range(0, board.Length).Single(cell => rules[cell].ToString() == "Key");
        var color = board[key];
        var approach = (int[])Get(game, "routeApproach");
        var distance = (int[])Get(game, "routeDistance");
        Require(distance[approach[key]] >= 0 && Enumerable.Range(0, board.Length).Any(cell =>
            board[cell] == color && rules[cell].ToString() == "Normal" && distance[approach[cell]] >= 0 &&
            distance[approach[cell]] < distance[approach[key]]), "Campaign 32 no longer tests a key behind competing targets.");

        var lane = Enumerable.Range(0, ((Array)Get(game, "pending")).Length).First(column =>
            Lane(game, column).Count > 0 && (int)Get(Lane(game, column)[0], "Color") == color &&
            (bool)Call(game, "CanSendBlock", column, 0));
        Call(game, "SendBlock", lane, 0);
        var trip = Trips(game).Cast<object>().Single();
        Set(trip, "Ready", -1f);
        Set(trip, "NextShot", -1f);
        Call(game, "FindNextBites");
        Require((int)Get(trip, "Target") == key, "A nearer pixel took the shot from the exposed key.");

        Set(trip, "Hit", -1f);
        Call(game, "Update");
        Require(board[key] == -1 && ((Array)Get(game, "pending")).Cast<IList>().SelectMany(column => column.Cast<object>())
            .All(plane => (int)Get(plane, "LockCount") == 0), "The prioritized key did not unlock the aircraft.");
    }

    private static void FireLastShots(PantryGameplay game, int expected)
    {
        foreach (var trip in Trips(game))
        {
            Set(trip, "Ready", -1f);
            Set(trip, "NextShot", -1f);
        }
        Call(game, "FindNextBites");
        Require(Trips(game).Cast<object>().Count(trip => (int)Get(trip, "Target") >= 0 && (bool)Get(trip, "Exiting")) == expected,
            "The fixture did not produce the expected final projectiles.");
    }

    private static IList Lane(PantryGameplay game, int lane) => (IList)((Array)Get(game, "pending")).GetValue(lane);
    private static IList Trips(PantryGameplay game) => (IList)Get(game, "workerTrips");
    private static object NewPlane() => Activator.CreateInstance(typeof(PantryGameplay).GetNestedType("AntBlock", Members),
        Members, null, new[] { (object)0, 1, Enum.Parse(typeof(PantryGameplay).GetNestedType("BlockRule", Members), "Normal") }, null);

    private static void SetAmmo(IList lane, int index, int ammo)
    {
        var plane = lane[index];
        Set(plane, "Remaining", ammo);
        lane[index] = plane;
    }

    private static object Get(object target, string name) => target.GetType().GetField(name, Members).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
    private static object Call(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Members).Invoke(target, args);

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
