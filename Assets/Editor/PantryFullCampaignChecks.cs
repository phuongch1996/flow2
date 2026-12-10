using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// The numerical expectations below come from a separate direct decode of the
// six APK0.66 TextAssets. They do not read the generated production fixtures.
public static class PantryFullCampaignChecks
{
    private const BindingFlags F = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private sealed class Spec
    {
        internal readonly int Level, Size;
        internal readonly Dictionary<int, int> Counts;
        internal readonly string NativeHash;
        internal readonly List<(int Color, int Capacity)>[] Lanes;
        internal Spec(int level, int size, string counts, string hash, string[] lanes)
        {
            Level = level; Size = size; NativeHash = hash;
            Counts = counts.Split(',').Select(t => t.Split(':')).ToDictionary(v => int.Parse(v[0]), v => int.Parse(v[1]));
            Lanes = lanes.Select(l => l.Split(',').Select(t => t.Split(':')).Select(v => (int.Parse(v[0]), int.Parse(v[1]))).ToList()).ToArray();
        }
    }
    private static readonly Spec[] Sources =
    {
        new Spec(55, 40, "2:234,3:129,5:538,6:47,8:55,11:122,12:327,13:61,14:87", "2ed96149b4fcc9b039066013d8ac53ff80f22422d6a362c384d707db9aed6ff2", new[] { "6:10,5:42,5:38,12:32,13:20,6:11,5:31,11:32,3:35,11:10,12:27,2:35,12:24", "5:55,6:26,5:40,8:19,2:10,5:47,13:21,5:29,12:40,11:32,3:35,12:39,2:50,14:22", "13:10,8:21,5:45,14:8,5:48,11:10,5:9,2:39,12:57,3:39,12:48,2:39,14:20", "11:20,5:67,8:15,12:20,5:52,13:10,5:35,14:17,3:20,2:25,12:40,2:36,14:20,11:18" }),
        new Spec(80, 45, "1:71,2:224,3:262,5:733,6:263,8:57,10:40,12:36,13:180,14:107,15:52", "9287ae14ebfd895b01e645f5649e4d7705cc811784d1af7c51bc9d5c433cdedb", new[] { "3:33,6:30,5:64,2:8,5:64,3:33,5:64,14:20,6:30,2:30,10:10,5:64,8:20,3:37,1:36", "13:25,14:4,5:64,6:45,13:25,3:33,12:6,5:64,5:64,12:8,1:35,13:40,3:30,5:29,2:47", "6:30,3:33,10:10,12:8,5:64,12:14,13:31,6:30,3:37,8:17,6:34,15:25,5:64,13:29,14:23,2:48", "5:64,14:30,8:20,2:20,6:30,2:41,10:20,13:30,14:30,2:30,6:34,5:64,3:26,15:27" }),
        new Spec(115, 35, "2:199,4:169,6:324,8:74,13:315,14:57,15:87", "a0d0d9b14b9f42ba4c0e8515eed25e8beb79b25aabc24a6779e4ba3af76896ef", new[] { "15:33,4:40,8:25,2:30,6:60,4:30,13:45,14:15,6:50,13:40", "2:30,8:10,4:15,13:35,2:30,15:24,4:34,6:44,14:26,13:60", "15:30,14:6,4:20,6:40,2:35,13:52,6:45,8:15,2:24", "13:33,6:35,2:25,4:30,14:10,13:50,8:24,6:50,2:25" }),
        new Spec(140, 43, "2:149,3:367,4:86,5:394,8:324,13:92,14:95,15:342", "1343f22889d7190cb12fb433b45e9967410f782fc131bf231e4b6f66778cefeb", new[] { "3:20,5:30,8:20,15:20,13:12,3:40,14:10,4:22,2:20,5:19,14:20,15:25,13:10,5:38,4:16,15:40,2:24,8:36,5:42", "8:18,2:10,13:14,3:37,14:22,15:10,5:38,3:40,2:15,15:30,5:20,8:24,15:60,2:20,15:42,5:20,3:30,8:33,3:35", "14:18,3:25,4:5,15:30,13:10,14:15,5:45,8:20,15:15,3:30,2:15,13:16,4:15,8:60,3:25,13:10,5:45,4:14", "13:20,2:8,8:24,3:35,5:35,15:40,8:15,14:10,2:12,5:22,3:20,8:52,4:14,2:25,15:30,5:40,3:30,8:22" }),
        new Spec(160, 42, "2:50,3:96,5:467,6:115,8:248,9:128,10:15,11:58,12:157,14:244,15:186", "741e5039b83829b3f53338a67e6d69bf6dcf4ff79d8dc16be85fe6be36780bbb", new[] { "5:67,10:14,9:48,12:41,3:22,2:50,14:60,14:58,10:1", "14:4,5:31,3:26,5:39,15:39,14:19,5:47,12:35,9:25,11:10,5:27,8:30,15:29,5:29,15:20,6:37,14:36", "8:48,6:15,5:34,11:28,5:27,9:28,12:39,5:23,11:20,14:20,5:38,8:51,15:22,5:25,6:10,14:15", "15:36,5:45,3:25,6:10,6:29,15:40,8:48,12:42,5:35,3:23,9:27,8:46,6:14,8:25,14:32" }),
        new Spec(180, 40, "2:185,3:123,4:18,5:399,8:72,9:10,10:87,11:31,12:37,14:607,15:31", "748f72ee521177fad8b21d66d87c8f284e0434ade6ebac4cc01d58d0dad9f951", new[] { "5:30,3:40,2:20,11:11,10:17,14:50,5:51,14:50,2:30,10:40,5:45,15:16", "3:23,5:63,12:12,15:5,9:5,5:63,4:15,8:20,2:20,10:30,2:20,12:15,14:60", "2:20,5:20,14:50,11:10,5:51,2:20,3:30,9:5,14:74,4:3,5:46,2:25,14:74", "14:51,12:10,14:50,15:10,8:20,5:30,14:74,3:30,2:30,14:74,8:32,11:10" }),    };
    [Serializable] public class Picture { public int level, size; public Color32[] pixels; }
    [Serializable] public class Gallery { public List<Picture> pictures = new List<Picture>(); }
    private static int assertions;
    private static object Get(object o, string n) => o.GetType().GetField(n, F)?.GetValue(o) ?? o.GetType().GetProperty(n, F)?.GetValue(o);
    private static void Set(object o, string n, object v) => o.GetType().GetField(n, F).SetValue(o, v);
    private static object Call(object o, string n, params object[] args) => o.GetType().GetMethod(n, F).Invoke(o, args);
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static string Hash(byte[] data)
    {
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(data).Select(v => v.ToString("x2")));
    }
    public static void Run()
    {
        const string progressKey = "Pantry.Campaign.CurrentLevel";
        int? saved = PlayerPrefs.HasKey(progressKey) ? PlayerPrefs.GetInt(progressKey) : (int?)null;
        var host = new GameObject("Full campaign checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); var gallery = new Gallery(); int code = 0;
        try
        {
            foreach (var source in Sources) VerifySource(game, source, gallery);
            File.WriteAllText(Path.Combine(Application.dataPath, "../full-campaign-previews.json"), JsonUtility.ToJson(gallery));
            PlayerPrefs.SetInt(progressKey, 2000);
            var failures = new List<Exception>();
            foreach (var source in Sources)
                try { ClearWithStrategies(game, source.Level); }
                catch (Exception e) { failures.Add(e); Debug.LogError("FULL_CAMPAIGN_CHECK blocked" + source.Level + ": " + e.Message); }
            if (failures.Count > 0) throw new AggregateException(failures);
            Debug.Log("FULL_CAMPAIGN_CHECK PASS " + assertions + " assertions: six large space foregrounds, transparent backgrounds, exact APK HP budgets/aircraft capacities, runtime inventories and real gameplay clears.");
        }
        catch (Exception e) { code = 1; Debug.LogError("FULL_CAMPAIGN_CHECK FAIL " + e); }
        finally
        {
            if (saved.HasValue) PlayerPrefs.SetInt(progressKey, saved.Value); else PlayerPrefs.DeleteKey(progressKey);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }
    private static void VerifySource(PantryGameplay game, Spec source, Gallery gallery)
    {
        var assembly = typeof(PantryGameplay).Assembly;
        var profile = assembly.GetType("PantryReferenceStats").GetMethod("Get", F).Invoke(null, new object[] {source.Level});
        var data = assembly.GetType("PantryCampaignBoard").GetMethod("Create", F).Invoke(null, new[] {(object)source.Level, profile});
        var channels = (Array)Get(profile, "Colors");
        var ids = channels.Cast<object>().Select(c => (int)Get(c, "SourceColor")).ToArray();
        var board = (int[])Get(data, "Pixels"); var hp = (int[])Get(data, "PixelPoints");
        var lanes = (List<(int Color, int Capacity)>[])Get(data, "Lanes");
        var expectedPlanes = source.Lanes.SelectMany(l => l).ToArray();
        int size = (int)Get(data, "Size"), visible = board.Count(c => c >= 0);
        Check(size == 32 && board.Length == size * size && visible > 0 && visible < board.Length * .75f, source.Level + " needs one large foreground without a filled background");
        Check(Enumerable.Range(0, board.Length).All(i => board[i] < 0 ? hp[i] == 0 : hp[i] >= 1), source.Level + " empty cells must have zeroHP and targets positiveHP");
        Check(hp.Sum() == source.Size * source.Size && hp.Any(v => v > 1), source.Level + " weighted foreground lost native shot budget");
        var occupied = Enumerable.Range(0, board.Length).Where(i => board[i] >= 0).ToArray();
        int foregroundWidth = occupied.Max(i => i % size)-occupied.Min(i => i % size)+1;
        Check(foregroundWidth >= size * .85f, source.Level + " main picture is too small");
        Check(new[] {0, size-1, (size-1)*size, size*size-1}.All(i => board[i] < 0), source.Level + " background corners must stay empty");
        Check(channels.Length == source.Counts.Count && ids.OrderBy(i => i).SequenceEqual(source.Counts.Keys.OrderBy(i => i)), source.Level + " color inventory changed");
        var palette = (Color32[])Get(data, "ArtworkPalette");
        Check(palette.Length == ids.Length && palette.All(c => c.a == 255) && palette.Distinct().Count() == ids.Length, source.Level + " space palette is not distinct and opaque");
        foreach (var pair in source.Counts)
        {
            int index = Array.IndexOf(ids, pair.Key); var channel = channels.GetValue(index);
            Check(hp.Where((v, i) => board[i] == index).Sum() == pair.Value, source.Level + " native HP budget changed for source color" + pair.Key);
            Check((int)Get(channel, "Cells") == board.Count(c => c == index) && (int)Get(channel, "Points") == pair.Value, source.Level + " logical cell/native shot profile budget changed for source color" + pair.Key);
            var expected = expectedPlanes.Where(p => p.Color == pair.Key).Select(p => p.Capacity).OrderBy(v => v).ToArray();
            Check(((int[])Get(channel, "Blocks")).OrderBy(v => v).SequenceEqual(expected), source.Level + " APK profile aircraft capacities changed for source color" + pair.Key);
            var actual = lanes.SelectMany(l => l).Where(p => p.Color == index).Select(p => p.Capacity).OrderBy(v => v);
            Check(actual.SequenceEqual(expected), source.Level + " board aircraft capacities changed for source color" + pair.Key);
        }
        var encoded = board.Select(c => c < 0 ? (byte)255 : (byte)ids[c]).ToArray();
        var flipped = Enumerable.Range(0, size).SelectMany(y => encoded.Skip((size-1-y)*size).Take(size)).ToArray();
        Check(Hash(encoded) != source.NativeHash && Hash(flipped) != source.NativeHash, source.Level + " copied the native non-space picture");
        Check(lanes.Length == 4 && lanes.Sum(l => l.Count) == expectedPlanes.Length, source.Level + " APK aircraft count changed");
        Check(lanes.SelectMany(l => l).Sum(p => p.Capacity) == source.Size * source.Size, source.Level + " ammunition budget changed");
        for (int lane = 0; lane < lanes.Length; lane++)
            Check(lanes[lane].Select(p => (ids[p.Color], p.Capacity)).SequenceEqual(source.Lanes[lane]), source.Level + " baseline source queue order changed at lane" + lane);
        Call(game, "OpenLevel", source.Level);
        Check((int)Get(game, "Size") == size && (int)Get(game, "remaining") == visible && (int)Get(game, "total") == visible, source.Level + " runtime logical-target budget changed");
        Check(((int[])Get(game, "counts")).Sum() == source.Size * source.Size, source.Level + " runtime ammoHP budget changed");
        var view = (Rect)Get(game, "boardView");
        Check(foregroundWidth / view.width >= .85f, source.Level + " picture is too small in its frame");
        Check((bool)Get(game, "LargeSpaceArtwork"), source.Level + " large foreground presentation flag missing");
        Call(game, "UpdateBoardTexture");
        var overlays = ((IEnumerable)Get(game, "boardOverlays")).Cast<int>().ToHashSet();
        var liveRules = (Array)Get(game, "pixelRules");
        Check(Enumerable.Range(0, board.Length).Where(i => board[i] >= 0 && hp[i] > 1 && liveRules.GetValue(i).ToString() == "Normal").All(i => !overlays.Contains(i)), source.Level + " ordinary weightedHP numbers clutter the picture");
        var preview = (Color32[])Get(game, "previewPixels");
        Check(preview.Count(c => c.a > 0) == visible && preview.Any(c => c.a == 0), source.Level + " runtime picture lost its transparent background");
        Check(Enumerable.Range(0, board.Length).All(i => board[i] < 0 ? preview[(size-1-i/size)*size+i%size].a == 0 : preview[(size-1-i/size)*size+i%size].Equals(palette[board[i]])), source.Level + " reference preview differs from the complete foreground artwork");
        var name = (string)Get(Get(game, "missionArt"), "Name");
        string[] spaceWords = {"planet", "alien", "moon", "orbit", "ufo", "star", "nebula", "rocket", "satellite", "saucer", "space", "probe", "dock", "solar", "asteroid", "warp", "relay", "cosmic", "nova", "galaxy", "lander", "jelly", "rover", "geyser", "crystal", "observatory", "cargo", "ray"};
        Check(spaceWords.Any(word => name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0), source.Level + " map name does not describe a space scene: " + name);
        var pending = ((Array)Get(game, "pending")).Cast<IList>().SelectMany(l => l.Cast<object>()).Where(p => (int)Get(p, "Remaining") > 0).ToArray();
        Check(pending.Length == expectedPlanes.Length, source.Level + " runtime added/removed an aircraft");
        foreach (int color in source.Counts.Keys)
        {
            var expected = expectedPlanes.Where(p => p.Color == color).Select(p => p.Capacity).OrderBy(v => v);
            var actual = pending.Where(p => ids[(int)Get(p, "Color")] == color).Select(p => (int)Get(p, "Remaining")).OrderBy(v => v);
            Check(actual.SequenceEqual(expected), source.Level + " runtime altered imported aircraft capacities for source color" + color);
        }
        bool hasLink = source.Level == 80 || source.Level == 115 || source.Level == 140 || source.Level == 180;
        Check(pending.Any(p => (int)Get(p, "LinkGroup") > 0) == hasLink, source.Level + " Link schedule changed");
        gallery.pictures.Add(new Picture {level = source.Level, size = size, pixels = (Color32[])preview.Clone()});
    }
    public static void ClearForCheck(PantryGameplay game, int n) => ClearWithStrategies(game, n);

    private static void ClearWithStrategies(PantryGameplay game, int n)
    {
        Exception last = null;
        for (int strategy = 0; strategy < 12; strategy++)
        {
            try { SimulateClear(game, n, strategy); return; }
            catch (Exception e) { last = e; Debug.Log("FULL_CAMPAIGN_CHECK strategy" + strategy + " blocked" + n + ":" + e.Message); }
        }
        throw last;
    }
    private static int CompletionScore(PantryGameplay game, IList[] lanes, object head, int strategy, int turn)
    {
        int group = (int)Get(head, "LinkGroup");
        var members = group == 0 ? new[] {head} : lanes.SelectMany(l => l.Cast<object>()).Where(p => (int)Get(p, "LinkGroup") == group).ToArray();
        var active = ((Array)Get(game, "queue")).Cast<object>().Where(p => (int)Get(p, "Remaining") > 0).ToArray();
        var board = (int[])Get(game, "board"); int size = (int)Get(game, "Size");
        var ammo = new int[((int[])Get(game, "counts")).Length];
        foreach (var p in active.Concat(members)) ammo[(int)Get(p, "Color")] += (int)Get(p, "Remaining");
        var initial = (int[])ammo.Clone();
        var visit = new bool[board.Length]; var air = new Queue<int>();
        void Visit(int i)
        {
            if (visit[i]) return;
            visit[i] = true;
            int color = board[i];
            if (color < 0) air.Enqueue(i);
            else if (ammo[color] > 0 && (bool)Call(game, "CanEat", i, Get(head, "Rule")))
            {
                int demand = ((int[])Get(game, "pixelHp"))[i];
                int used = Math.Min(demand, ammo[color]);
                ammo[color] -= used;
                if (used == demand) air.Enqueue(i);
            }
        }
        for (int i = 0; i < size; i++) {Visit(i); Visit((size-1)*size+i); Visit(i*size); Visit(i*size+size-1);}
        while (air.Count > 0)
        {
            int i = air.Dequeue();
            if (i % size > 0) Visit(i-1); if (i % size+1<size) Visit(i+1);
            if (i>=size) Visit(i-size); if (i+size<board.Length) Visit(i+size);
        }
        int freed = active.Count(p => ammo[(int)Get(p, "Color")] == 0);
        int complete = members.Count(p => ammo[(int)Get(p, "Color")] == 0);
        int consumed = initial.Sum()-ammo.Sum();
        int capacity = members.Sum(p => (int)Get(p, "Remaining"));
        int value = freed * 200000 + complete * 100000 + consumed * 100 - capacity;
        if (strategy >= 2)
        {
            var random = new System.Random(strategy*17471+turn*3181+(int)Get(head, "Color")*97+capacity);
            value += random.Next(strategy < 5 ? 10000 : 150000);
        }
        return value;
    }
    private static void SimulateClear(PantryGameplay game, int n, int strategy = 0)
    {
        Call(game, "OpenLevel", n);
        Set(game, "atHome", false); Set(game, "tutorialOpen", false); Set(game, "heartShopOpen", false);
        Set(game, "attemptCharged", true); Set(game, "attemptActive", false); Set(game, "winRewardGranted", true);
        Set(game, "dailyUnlockOpen", false); Set(game, "aircraftUnlockOpen", false);
        var lanes = ((Array)Get(game, "pending")).Cast<IList>().ToArray(); int ticks = 0, launches = 0;
        while (!(bool)Get(game, "levelCleared") && ticks++ < 25000)
        {
            Call(game, "ResetMechanicEffects");
            foreach (object trip in (IList)Get(game, "workerTrips"))
                foreach (string field in new[] {"Ready", "NextShot", "Hit", "ExitEnd"}) Set(trip, field, -100f);
            Call(game, "Update");
            var trips = ((IList)Get(game, "workerTrips")).Cast<object>();
            if (trips.Any(t => (int)Get(t, "Target") >= 0 || (bool)Get(t, "Exiting"))) continue;
            if ((bool)Get(game, "levelCleared")) break;
            Set(game, "lost", false); var board = (int[])Get(game, "board"); int best = -1, score = int.MinValue;
            for (int lane = 0; lane < lanes.Length; lane++)
            {
                if (lanes[lane].Count == 0 || !(bool)Call(game, "CanSendBlock", lane, 0)) continue;
                var head = lanes[lane][0]; int candidate = Get(head, "Rule").ToString() == "Hammer" ? 100000 : 0;
                for (int cell = 0; cell < board.Length; cell++)
                    if (board[cell] == (int)Get(head, "Color") && (bool)Call(game, "IsExposed", cell) &&
                        (bool)Call(game, "CanEat", cell, Get(head, "Rule"))) candidate++;
                if (strategy > 0 && Get(head, "Rule").ToString() != "Hammer") candidate = CompletionScore(game, lanes, head, strategy, launches);
                if (candidate > score) {score = candidate; best = lane;}
            }
            if (best < 0)
            {
                var sourceIds = ((Array)Get(Get(game, "referenceProfile"), "Colors")).Cast<object>().Select(c => (int)Get(c, "SourceColor")).ToArray();
                string Describe(object p) => "c" + ((int)Get(p, "Color") < 0 ? -1 : sourceIds[(int)Get(p, "Color")]) +
                    ":" + Get(p, "Remaining") + ":" + Get(p, "Rule") + ":link" + Get(p, "LinkGroup") + ":frozen" + Get(p, "FrozenRemaining") + ":pipe" + Get(p, "InPipe");
                Debug.Log("FULL_CAMPAIGN_CHECK stalled" + n + " active:" + string.Join(";", ((Array)Get(game, "queue")).Cast<object>().Where(p => (int)Get(p, "Remaining") > 0).Select(Describe)));
                for (int lane = 0; lane < lanes.Length; lane++)
                    Debug.Log("FULL_CAMPAIGN_CHECK lane" + lane + ":" + string.Join(";", lanes[lane].Cast<object>().Take(8).Select(Describe)));
                throw new Exception("Space" + n + " real gameplay stalled at" + Get(game, "remaining") + " targets after" + launches + " launches");
            }
            Call(game, "SendBlock", best, 0); launches++;
        }
        Check((bool)Get(game, "levelCleared") && (int)Get(game, "remaining") == 0, "Space" + n + " cannot clear through real targeting/damage");
        Debug.Log("FULL_CAMPAIGN_CHECK clear" + n + " strategy" + strategy + ":" + launches + " selections," + ticks + " ticks");
    }
}
