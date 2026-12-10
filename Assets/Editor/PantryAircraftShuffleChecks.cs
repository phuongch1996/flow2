using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class PantryAircraftShuffleChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static object Field(object target, string name) => target.GetType().GetField(name, Members).GetValue(target);
    private static object Call(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Members).Invoke(target, args);
    private static IList[] Lanes(object game) => ((Array)Field(game, "pending")).Cast<IList>().ToArray();
    private static string Payload(object block) => Field(block, "Color") + ":" + Field(block, "Remaining");

    public static void Run()
    {
        var host = new GameObject("Aircraft replay checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        var prefs = new[] { "Pantry.Gold", "Pantry.Campaign.CurrentLevel" }.ToDictionary(key => key,
            key => PlayerPrefs.HasKey(key) ? (int?)PlayerPrefs.GetInt(key) : null);
        int code = 0;
        try
        {
            CheckLinkedPair(game, 14);
            CheckLinkedPair(game, 15);
            SetPracticeMode(game, true);
            int linkedLesson = 1 + (int)Enum.Parse(typeof(PantryGameplay).GetNestedType("Lesson", Members), "LinkedBoxes");
            CheckLinkedPair(game, linkedLesson);
            SetPracticeMode(game, false);
            CheckCampaignPipe(game);
            CheckCampaignSwap(game);
            var openings = Resources.Load<TextAsset>("PantrySkyQueues").text.Trim().Split('\n');
            foreach (int level in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 32, 83, 86, 88, 91, 127, 151, 175, 271, 357, 451, 461, 651, 751, 1248, 1702, 2000 })
            {
                Call(game, "OpenLevel", level);
                var board = (Color32[])((Color32[])Field(game, "previewPixels")).Clone();
                var slots = Lanes(game).SelectMany(l => l.Cast<object>()).ToArray();
                var metadata = slots[0].GetType().GetFields();
                string AircraftSignature(object plane) => string.Join("/", metadata.Where(f => f.Name != "LinkGroup")
                    .Select(f => f.Name == "Rule" && f.GetValue(plane).ToString() == "Linked" ? "Normal" : f.GetValue(plane).ToString()));
                var inventory = slots.Select(AircraftSignature).OrderBy(value => value).ToArray();
                var links = slots.Select(p => Field(p, "LinkGroup")).ToArray();
                string LinkedColors(object[] planes) => string.Join(";", planes.Where(p => (int)Field(p, "LinkGroup") > 0)
                    .GroupBy(p => (int)Field(p, "LinkGroup")).OrderBy(g => g.Key)
                    .Select(g => string.Join(",", g.Select(p => (int)Field(p, "Color")).OrderBy(c => c))));
                var deals = new HashSet<string> { LinkedColors(slots) };
                string[] HiddenHeads(IList[] lanes) => lanes.Where(l => l.Count > 0 && Field(l[0], "Rule").ToString() == "Hidden")
                    .Select(l => AircraftSignature(l[0])).OrderBy(value => value).ToArray();
                var revealed = HiddenHeads(Lanes(game));
                var previous = slots.Select(p => Field(p, "Color")).ToArray();

                for (int attempt = 0; attempt < 3; attempt++)
                {
                    Call(game, "Restart");
                    var lanes = Lanes(game);
                    var current = lanes.SelectMany(l => l.Cast<object>()).ToArray();
                    deals.Add(LinkedColors(current));
                    var colors = current.Select(p => Field(p, "Color")).ToArray();
                    if (!board.SequenceEqual((Color32[])Field(game, "previewPixels")) ||
                        !inventory.SequenceEqual(current.Select(AircraftSignature).OrderBy(value => value)) ||
                        !links.SequenceEqual(current.Select(p => Field(p, "LinkGroup"))) ||
                        !revealed.SequenceEqual(HiddenHeads(lanes)))
                        throw new Exception("Board, ammunition or mechanics changed on replay of level " + level);
                    if (level == 1 && lanes.Select(l => Field(l[0], "Color")).Distinct().Count() < 2)
                        throw new Exception("Level 1 needs at least two different colors at the column heads");
                    if (level <= 10 && previous.SequenceEqual(colors))
                        throw new Exception("Repeated opening colors on level " + level);
                    previous = colors;
                    if (level > 10) continue;
                    var aircraft = openings[level - 1].Split('|')[1].Trim().Split(';');
                    var columns = lanes.Select(l => l.Cast<object>().Select(Payload).ToArray()).ToArray();
                    var moves = new int[aircraft.Length];
                    if (!FindSequence(aircraft, columns, new int[lanes.Length], moves, 0, new HashSet<string>()))
                        throw new Exception("Missing FIFO solution on level " + level);
                    PantryDispatchChecks.PlayOpenedLevel(game, level, moves);
                }
                if ((level == 83 || level == 88 || level == 357) && deals.Count < 2)
                    throw new Exception("LINK color combinations stayed fixed on level " + level);
            }
            Debug.Log("AIRCRAFT SHUFFLE PASS");
        }
        catch (Exception error) { Debug.LogError(error.GetBaseException()); code = 1; }
        finally
        {
            foreach (var pair in prefs)
                if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                else PlayerPrefs.DeleteKey(pair.Key);
            PlayerPrefs.Save();
            UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void CheckCampaignPipe(PantryGameplay game)
    {
        Call(game, "OpenLevel", 86);
        for (int replay = 0; replay < 3; replay++)
        {
            Call(game, "Restart");
            var lanes = Lanes(game);
            int lane = Array.FindIndex(lanes, l => l.Cast<object>().Any(p => (int)Field(p, "PipeGroup") == 1));
            var column = lanes[lane];
            var pipe = column.Cast<object>().Where(p => (int)Field(p, "PipeGroup") == 1).ToArray();
            if (pipe.Length < 2 || !pipe.Select(p => (int)Field(p, "PipeOrder")).SequenceEqual(Enumerable.Range(0, pipe.Length)))
                throw new Exception("Aircraft lost their order inside the pipe");
            int first = column.IndexOf(pipe[0]);
            if ((bool)Call(game, "CanTransferBlock", lane, first + 1))
                throw new Exception("Buried pipe aircraft is selectable");
            for (int i = 0; i < first; i++) Call(game, "SendBlock", lane, 0);
            if (!column[0].Equals(pipe[0]) || !(bool)Call(game, "CanSendBlock", lane, 0))
                throw new Exception("First pipe aircraft did not emerge");
            Call(game, "SendBlock", lane, 0);
            if (!column[0].Equals(pipe[1])) throw new Exception("Second pipe aircraft did not follow its partner");
        }
    }

    private static void CheckCampaignSwap(PantryGameplay game)
    {
        Call(game, "OpenLevel", 175);
        for (int replay = 0; replay < 3; replay++)
        {
            Call(game, "Restart");
            var lanes = Lanes(game);
            var column = lanes.First(l => l.Cast<object>().Any(p => (int)Field(p, "SwapGroup") == 1));
            var pair = column.Cast<object>().Where(p => (int)Field(p, "SwapGroup") == 1).ToArray();
            if (pair.Length != 2 || column.IndexOf(pair[1]) != column.IndexOf(pair[0]) + 1)
                throw new Exception("SWAP pair lost its two neighboring positions");
            var other = Enumerable.Range(0, lanes.Length).First(i => lanes[i] != column &&
                (bool)Call(game, "CanSendBlock", i, 0));
            int row = column.IndexOf(pair[0]);
            Call(game, "SendBlock", other, 0);
            if (!column[row].Equals(pair[1]) || !column[row + 1].Equals(pair[0]))
                throw new Exception("Another launch did not exchange the two original SWAP aircraft");
        }
    }

    private static void SetPracticeMode(PantryGameplay game, bool practice) =>
        typeof(PantryGameplay).GetField("practice", Members).SetValue(game, practice);

    private static void CheckLinkedPair(PantryGameplay game, int level)
    {
        Call(game, "OpenLevel", level);
        int group = (int)Field(Lanes(game)[0][0], "LinkGroup");
        if (group <= 0) throw new Exception("Expected a linked opening on level " + level);
        var combinations = new HashSet<string>();
        var initial = Lanes(game).SelectMany(l => l.Cast<object>()).Select(Payload).OrderBy(p => p).ToArray();
        int lastLeft = -1;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            if (attempt > 0) Call(game, "Restart");
            var lanes = Lanes(game);
            var pair = Enumerable.Range(0, lanes.Length).Where(i => lanes[i].Count > 0 &&
                (int)Field(lanes[i][0], "LinkGroup") == group).ToArray();
            var columns = pair.Select(i => (int)Call(game, "AircraftColumn", i)).OrderBy(c => c).ToArray();
            if (pair.Length != 2 || columns[1] != columns[0] + 1 || columns[0] == lastLeft ||
                !initial.SequenceEqual(lanes.SelectMany(l => l.Cast<object>()).Select(Payload).OrderBy(p => p)))
                throw new Exception("Opening LINK lost its adjacent slots or changed aircraft inventory on level " + level);
            var expected = pair.Select(i => Payload(lanes[i][0])).OrderBy(p => p).ToArray();
            combinations.Add(string.Join("/", pair.Select(i => (int)Field(lanes[i][0], "Color")).OrderBy(c => c)));
            lastLeft = columns[0];

            // Move one partner to another queue and put a different LINK at its old head.
            // Neither a wrong group nor a buried partner can satisfy the launch condition.
            int from = pair[0], other = pair[1], destination = Enumerable.Range(0, lanes.Length).First(i => !pair.Contains(i));
            var moved = lanes[from][0];
            lanes[from].RemoveAt(0);
            lanes[destination].Insert(1, moved);
            if ((bool)Call(game, "CanSendBlock", other, 0)) throw new Exception("LINK launched without its partner");
            lanes[destination].RemoveAt(1);
            lanes[destination].Insert(0, moved);
            int selected = attempt % 2 == 0 ? other : destination;
            if (!(bool)Call(game, "CanSendBlock", selected, 0)) throw new Exception("Relocated LINK pair could not launch");
            Call(game, "SendBlock", selected, 0);
            var launched = ((Array)Field(game, "queue")).Cast<object>().Where(p => (int)Field(p, "Remaining") > 0);
            if (!expected.SequenceEqual(launched.Select(Payload).OrderBy(p => p)) ||
                Lanes(game).Any(l => l.Cast<object>().Any(p => (int)Field(p, "LinkGroup") == group)))
                throw new Exception("Selecting a relocated LINK did not launch exactly its two original planes");
        }
        if (combinations.Count < 2 && !(bool)Field(game, "practice"))
            throw new Exception("Replay kept linking the same two colors on level " + level);
    }

    private static bool FindSequence(string[] aircraft, string[][] columns, int[] heads, int[] moves, int turn,
        HashSet<string> visited)
    {
        if (turn == moves.Length) return true;
        if (!visited.Add(string.Join(",", heads))) return false;
        for (int lane = 0; lane < columns.Length; lane++)
        {
            if (heads[lane] == columns[lane].Length || columns[lane][heads[lane]] != aircraft[turn]) continue;
            heads[lane]++;
            moves[turn] = lane;
            if (FindSequence(aircraft, columns, heads, moves, turn + 1, visited)) return true;
            heads[lane]--;
        }
        return false;
    }
}
