using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class PantryCompositionChecks
{
    private const BindingFlags F = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    [Serializable] public class Picture { public int level, size; public Color32[] pixels; }
    [Serializable] public class Gallery { public List<Picture> pictures = new List<Picture>(); }
    private static void Check(bool value, string message)
    {
        assertions++;
        if (!value) throw new Exception(message);
    }
    private static object Get(object o, string n) => o.GetType().GetField(n, F)?.GetValue(o) ?? o.GetType().GetProperty(n, F)?.GetValue(o);
    private static object Call(object o, string n, params object[] args) => o.GetType().GetMethod(n, F).Invoke(o, args);
    private static void Set(object o, string n, object value) => o.GetType().GetField(n, F).SetValue(o, value);
    public static void Run()
    {
        var full = new[] { 55, 80, 115, 140, 160, 180 };
        //35/165 now use the expanded APK full-frame art selection.
        var details = new[] { 18, 70, 100, 125 };
        var nativeSizes = new Dictionary<int, int> { {55,40}, {80,45}, {115,35}, {140,43}, {160,42}, {180,40} };
        var gallery = new Gallery();
        var host = new GameObject("Composition checks");
        host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        const string progressKey = "Pantry.Campaign.CurrentLevel";
        int? savedProgress = PlayerPrefs.HasKey(progressKey) ? PlayerPrefs.GetInt(progressKey) : (int?)null;
        int code = 0;
        try
        {
            foreach (int n in full.Concat(details).Concat(full.Concat(details).SelectMany(n => new[] { n - 1, n + 1 })).Distinct())
            {
                var assembly = typeof(PantryGameplay).Assembly;
                var profile = assembly.GetType("PantryReferenceStats").GetMethod("Get", F).Invoke(null, new object[] { n });
                var data = assembly.GetType("PantryCampaignBoard").GetMethod("Create", F).Invoke(null, new[] { (object)n, profile });
                var map = (int[])Get(data, "Pixels");
                var hp = (int[])Get(data, "PixelPoints");
                var channels = (Array)Get(profile, "Colors");
                int cells = (int)Get(profile, "Cells"), size = (int)Get(data, "Size");
                var lanes = (List<(int Color, int Capacity)>[])Get(data, "Lanes");
                if (full.Contains(n) || details.Contains(n))
                {
                    Check(map.Count(c => c >= 0) == cells, n + " cell budget changed");
                    for (int c = 0; c < channels.Length; c++)
                    {
                        int id = c;
                        Check(hp.Where((value, i) => map[i] == id).Sum() == (int)Get(channels.GetValue(c), "Points"), n + " HP channel " + c);
                        Check(map.Count(v => v == id) == (int)Get(channels.GetValue(c), "Cells"), n + " pixel channel " + c);
                        var ammo = lanes.SelectMany(l => l).Where(p => p.Color == id).Select(p => p.Capacity).OrderBy(v => v);
                        Check(ammo.SequenceEqual(((int[])Get(channels.GetValue(c), "Blocks")).OrderBy(v => v)), n + " ammo channel " + c);
                    }
                    if (full.Contains(n))
                    {
                        Check(size == 32 && cells > 0 && cells < size * size * .75f, n + " needs a large foreground without filled background");
                        Check(new[] {0,size-1,(size-1)*size,size*size-1}.All(i => map[i] < 0), n + " foreground background corners filled");
                        var originalRow = Resources.Load<TextAsset>("FoodHuntLevelStats064").text.Replace("\r", "").Split('\n')[n - 1].Split('|')[1];
                        int oldCells = originalRow.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Sum(entry => int.Parse(entry.Split(':')[1]));
                        Check(cells < oldCells && hp.Sum() == oldCells, n + " weighted targetHP differs from APK source");
                        Check(Enumerable.Range(0, map.Length).All(i => map[i] < 0 ? hp[i] == 0 : hp[i] >= 1), n + " weighted targetHP invalid");
                        Check(lanes.SelectMany(l => l).Sum(p => p.Capacity) == hp.Sum(), n + " ammo not matched to HP budget");
                        var source = Resources.Load<TextAsset>("PantryFullFrameLevels").text.Split('\n').Single(line => line.StartsWith(n + "|")).Split('|');
                        Check(map.SequenceEqual(Convert.FromBase64String(source[4]).Select(value => value == 255 ? -1 : (int)value)), n + " source artwork distorted by quotas");
                        var palette = (Color32[])Get(data, "ArtworkPalette");
                        Check(source[3].Split(',').Select(hex => { ColorUtility.TryParseHtmlString("#" + hex, out var color); return (Color32)color; }).SequenceEqual(palette), n + " source palette changed");
                    }

                }
                game.GetType().GetMethod("OpenLevel", F).Invoke(game, new object[] { n });
                var pixels = (Color32[])Get(game, "previewPixels");
                if (full.Contains(n))
                {
                    Check(pixels.Count(p => p.a > 0) == cells && pixels.Any(p => p.a == 0), n + " foreground preview lost transparent background");
                    var view = (Rect)Get(game, "boardView");
                    var occupied = Enumerable.Range(0, map.Length).Where(i => map[i] >= 0).ToArray();
                    int width = occupied.Max(i => i%size)-occupied.Min(i => i%size)+1;
                    Check(width / view.width >= .85f, n + " main foreground is too small in frame");
                    Check((int)Get(game, "total") == cells && (int)Get(game, "remaining") == cells, n + " runtime budget uses old profile");
                    var palette = (Color32[])Get(data, "ArtworkPalette");
                    var rules = (Array)Get(game, "pixelRules");
                    bool previewMatches = true;
                    for (int i = 0; i < map.Length; i++)
                    {
                        var expected = map[i] < 0 ? (Color32)Color.clear : palette[map[i]];
                        var actual = pixels[(size - 1 - i / size) * size + i % size];
                        previewMatches &= map[i] < 0 ? actual.a == 0 : expected.Equals(actual);
                    }
                    Check(previewMatches, n + " runtime preview colors differ from authored artwork");
                }
                if (full.Contains(n) || details.Contains(n))
                    gallery.pictures.Add(new Picture { level = n, size = (int)Get(game, "Size"), pixels = (Color32[])pixels.Clone() });
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "../compositions.json"), JsonUtility.ToJson(gallery));
            // Freeze timers only in the fixture, preserving the real targeting,
            // damage, Link dispatch, wood/ice, freeze and pipe code paths.
            PlayerPrefs.SetInt(progressKey, 2000);
            foreach (int n in full) SimulateClear(game, n);
            Debug.Log("COMPOSITION_CHECK PASS " + assertions + " assertions: large space foregrounds, transparent backgrounds, detached details, APK HP/ammo budgets, runtime previews and real gameplay clears; adjacent levels opened.");
        }
        catch (Exception e) { code = 1; Debug.LogError("COMPOSITION_CHECK FAIL " + e); }
        finally
        {
            if (savedProgress.HasValue) PlayerPrefs.SetInt(progressKey, savedProgress.Value); else PlayerPrefs.DeleteKey(progressKey);
            PlayerPrefs.Save();
            UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }
    private static void SimulateClear(PantryGameplay game, int n) => PantryFullCampaignChecks.ClearForCheck(game, n);

}
