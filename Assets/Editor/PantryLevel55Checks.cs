using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Expected queues and source-color budgets were independently decoded from the
// supplied APK0.66 TextAsset55 (resources.assets path1605), not generated from
// the production PantryFullFrameLevels resource. The illustration keeps the space theme.
public static class PantryLevel55Checks
{
    private const BindingFlags F = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string BridgePixelHash = "2ed96149b4fcc9b039066013d8ac53ff80f22422d6a362c384d707db9aed6ff2";
    private static readonly string[] SourceLanes =
    {
        "6:10,5:42,5:38,12:32,13:20,6:11,5:31,11:32,3:35,11:10,12:27,2:35,12:24",
        "5:55,6:26,5:40,8:19,2:10,5:47,13:21,5:29,12:40,11:32,3:35,12:39,2:50,14:22",
        "13:10,8:21,5:45,14:8,5:48,11:10,5:9,2:39,12:57,3:39,12:48,2:39,14:20",
        "11:20,5:67,8:15,12:20,5:52,13:10,5:35,14:17,3:20,2:25,12:40,2:36,14:20,11:18"
    };
    private static readonly Dictionary<int, int> SourceCounts = new Dictionary<int, int>
    {
        {2,234}, {3,129}, {5,538}, {6,47}, {8,55}, {11,122}, {12,327}, {13,61}, {14,87}
    };
    private static int assertions;
    private static object Get(object o, string n) => o.GetType().GetField(n, F)?.GetValue(o) ?? o.GetType().GetProperty(n, F)?.GetValue(o);
    private static void Set(object o, string n, object v) => o.GetType().GetField(n, F).SetValue(o, v);
    private static object Call(object o, string n, params object[] args) => o.GetType().GetMethod(n, F).Invoke(o, args);
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static string Hash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
    }
    public static void Run()
    {
        const string progressKey = "Pantry.Campaign.CurrentLevel";
        int? saved = PlayerPrefs.HasKey(progressKey) ? PlayerPrefs.GetInt(progressKey) : (int?)null;
        var host = new GameObject("Level55 APK checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            var assembly = typeof(PantryGameplay).Assembly;
            var profile = assembly.GetType("PantryReferenceStats").GetMethod("Get", F).Invoke(null, new object[] {55});
            var data = assembly.GetType("PantryCampaignBoard").GetMethod("Create", F).Invoke(null, new[] {(object)55, profile});
            var channels = (Array)Get(profile, "Colors");
            var sourceIds = channels.Cast<object>().Select(c => (int)Get(c, "SourceColor")).ToArray();
            var board = (int[])Get(data, "Pixels"); var hp = (int[])Get(data, "PixelPoints");
            var lanes = (List<(int Color, int Capacity)>[])Get(data, "Lanes");
            int size = (int)Get(data, "Size"), visible = board.Count(c => c >= 0);
            Check(size == 32 && visible > 0 && visible < board.Length * .75f, "Level55 needs a large foreground instead of a filled background");
            Check(hp.Sum() == 1600 && hp.Any(v => v > 1), "Source55 shot budget must stay1600 while visible cells are larger/fewer");
            Check(Enumerable.Range(0, board.Length).All(i => board[i] < 0 ? hp[i] == 0 : hp[i] >= 1), "Space55 empty/occupied target HP invalid");
            var occupied = Enumerable.Range(0, board.Length).Where(i => board[i] >= 0).ToArray();
            int foregroundWidth = occupied.Max(i => i%size)-occupied.Min(i => i%size)+1;
            Check(foregroundWidth >= size * .85f, "Space55 picture is too small");
            Check(channels.Length == 9 && sourceIds.OrderBy(i => i).SequenceEqual(SourceCounts.Keys.OrderBy(i => i)), "Source55 nine colors changed");
            var palette = (Color32[])Get(data, "ArtworkPalette");
            Check(palette.Length == 9 && palette.Distinct().Count() == 9, "Space55 needs nine distinct aircraft/target colors");
            Check(palette.All(color => color.a == 255), "Space55 palette must stay opaque");
            foreach (var pair in SourceCounts)
            {
                int index = Array.IndexOf(sourceIds, pair.Key);
                var channel = channels.GetValue(index);
                Check(hp.Where((v,i) => board[i] == index).Sum() == pair.Value, "Source55 HP budget changed for color" + pair.Key);
                Check((int)Get(channel, "Cells") == board.Count(c => c == index) && (int)Get(channel, "Points") == pair.Value, "Source55 logical-cell/shot profile budget changed for color" + pair.Key);
                var expected = SourceLanes.SelectMany(l => l.Split(',')).Select(t => t.Split(':'))
                    .Where(v => int.Parse(v[0]) == pair.Key).Select(v => int.Parse(v[1])).OrderBy(v => v);
                Check(((int[])Get(channel, "Blocks")).OrderBy(v => v).SequenceEqual(expected), "Source55 capacity multiset changed for color" + pair.Key);
            }
            var encoded = board.Select(c => c < 0 ? (byte)255 : (byte)sourceIds[c]).ToArray();
            var flipped = Enumerable.Range(0, size).SelectMany(y => encoded.Skip((size-1-y)*size).Take(size)).ToArray();
            Check(Hash(encoded) != BridgePixelHash && Hash(flipped) != BridgePixelHash, "Space55 still uses the unrelated bridge illustration");
            Check(lanes.Length == 4 && lanes.Sum(l => l.Count) == 54, "Source55 requires54 planes in4 columns");
            Check(lanes.SelectMany(l => l).Sum(p => p.Capacity) == 1600 && lanes.SelectMany(l => l).Max(p => p.Capacity) == 67, "Source55 ammo sum/max changed");
            for (int lane = 0; lane < 4; lane++)
                Check(string.Join(",", lanes[lane].Select(p => sourceIds[p.Color] + ":" + p.Capacity)) == SourceLanes[lane], "Source55 exact queue order changed at lane" + lane);
            Call(game, "OpenLevel", 55);
            Check((int)Get(game, "Size") == size && (int)Get(game, "remaining") == visible && (int)Get(game, "total") == visible, "Runtime55 logical target budget invalid");
            Check(((int[])Get(game, "counts")).Sum() == 1600, "Runtime55 source shot budget changed");
            Check(foregroundWidth / ((Rect)Get(game, "boardView")).width >= .85f, "Runtime55 main picture does not fill its frame");
            var preview = (Color32[])Get(game, "previewPixels");
            Check(preview.Count(p => p.a > 0) == visible && new[] {0,size-1,(size-1)*size,size*size-1}.All(i => preview[i].a == 0), "Runtime55 preview needs transparent background corners");
            Check(Enumerable.Range(0, board.Length).All(i => board[i] < 0 ? preview[(size-1-i/size)*size+i%size].a == 0 : preview[(size-1-i/size)*size+i%size].Equals(palette[board[i]])),
                "Space55 runtime preview no longer matches its authored colors");
            Check((string)Get(Get(game, "missionArt"), "Name") == "Ringed Planet", "Level55 map title no longer describes the space illustration");
            var pending = ((Array)Get(game, "pending")).Cast<IList>().ToArray();
            Check(pending.Sum(l => l.Count) == 54, "Runtime55 added/removed a plane");
            for (int lane = 0; lane < 4; lane++)
                Check(string.Join(",", pending[lane].Cast<object>().Select(p => sourceIds[(int)Get(p, "Color")] + ":" + Get(p, "Remaining"))) == SourceLanes[lane], "Runtime55 shuffled source queue" + lane);
            Check(pending.SelectMany(l => l.Cast<object>()).All(p => (int)Get(p, "LinkGroup") == 0), "Runtime55 must not have Link");
            PlayerPrefs.SetInt(progressKey, 2000);
            SimulateClear(game);
            Debug.Log("LEVEL55_CHECK PASS " + assertions + " assertions: large space foreground, transparent background, APK9 HP budgets,54 exact planes/queues,1600 shots,max67, no Link and real gameplay clear.");
        }
        catch (Exception e) { code = 1; Debug.LogError("LEVEL55_CHECK FAIL " + e); }
        finally
        {
            if (saved.HasValue) PlayerPrefs.SetInt(progressKey, saved.Value); else PlayerPrefs.DeleteKey(progressKey);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }
    private static void SimulateClear(PantryGameplay game) => PantryFullCampaignChecks.ClearForCheck(game, 55);

}
