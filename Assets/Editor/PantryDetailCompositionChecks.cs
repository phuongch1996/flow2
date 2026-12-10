using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class PantryDetailCompositionChecks
{
    private const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    private static object Get(object obj, string name) => obj.GetType().GetField(name, F)?.GetValue(obj) ?? obj.GetType().GetProperty(name, F)?.GetValue(obj);
    private static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, F).Invoke(obj, args);
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    public static void Run()
    {
        var host = new GameObject("Detail composition checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>();
        int code = 0;
        try
        {
            //35/165 are covered by expanded-art checks after their later redesign.
            int[] levels = { 18, 70, 100, 125 }, sizes = { 66, 59, 97, 61 };
            var asm = typeof(PantryGameplay).Assembly;
            for (int k = 0; k < levels.Length; k++)
            {
                int level = levels[k];
                var profile = asm.GetType("PantryReferenceStats").GetMethod("Get", F).Invoke(null, new object[] { level });
                int budget = (int)Get(profile, "Cells");
                var art = asm.GetType("PantrySpaceArt").GetMethod("ForLevel", F).Invoke(null, new object[] { level, false });
                Check((bool)Get(art, "HasOriginalSilhouette"), level + " missing original layout");
                object[] originalArgs = { budget, 0 }, composedArgs = { budget, 0 };
                var original = (bool[])art.GetType().GetMethod("CreateOriginalSilhouette", F).Invoke(art, originalArgs);
                var composed = (bool[])art.GetType().GetMethod("CreateSilhouette", F).Invoke(art, composedArgs);
                Check((int)originalArgs[1] == sizes[k] && (int)composedArgs[1] == sizes[k], level + " grid grew");
                Check(composed.Count(p => p) == budget, level + " added target budget");
                Check(Bounds(original, sizes[k]) == Bounds(composed, sizes[k]), level + " crop bounds changed");
                Check(Components(composed, sizes[k]) >= Components(original, sizes[k]) + 2, level + " detached details missing");
                Call(game, "OpenLevel", level);
                Check((int)Get(game, "Size") == sizes[k], level + " runtime grid changed");
                var bounds = Bounds(original, sizes[k]);
                const float depth = 5f / 16;
                float side = Mathf.Min(sizes[k] + depth, Mathf.Max(bounds.width, bounds.height + depth) + 1f);
                var view = (Rect)Get(game, "boardView");
                Check(Mathf.Abs(view.width - side) < .001f && Mathf.Abs(view.height - side) < .001f, level + " tile pitch changed");
                Check((int)Get(game, "total") == budget, level + " runtime target count changed");
            }
            Debug.Log("DETAIL_COMPOSITION_CHECK PASS " + assertions + " assertions: original grids, bounds, tile pitch and target budgets; detached details survive sampling.");
        }
        catch (Exception e) { code = 1; Debug.LogError("DETAIL_COMPOSITION_CHECK FAIL " + e); }
        finally { UnityEngine.Object.DestroyImmediate(host); }
        EditorApplication.Exit(code);
    }
    private static Rect Bounds(bool[] shape, int size)
    {
        int left = size, top = size, right = -1, bottom = -1;
        for (int i = 0; i < shape.Length; i++) if (shape[i])
        { left = Math.Min(left, i % size); right = Math.Max(right, i % size); top = Math.Min(top, i / size); bottom = Math.Max(bottom, i / size); }
        return new Rect(left, top, right - left + 1, bottom - top + 1);
    }
    private static int Components(bool[] shape, int size)
    {
        var seen = new bool[shape.Length]; int count = 0;
        for (int i = 0; i < shape.Length; i++)
        {
            if (!shape[i] || seen[i]) continue;
            count++; var q = new Queue<int>(); q.Enqueue(i); seen[i] = true;
            while (q.Count > 0)
            {
                int a = q.Dequeue();
                foreach (int b in new[] { a % size > 0 ? a - 1 : -1, a % size + 1 < size ? a + 1 : -1, a - size, a + size })
                    if (b >= 0 && b < shape.Length && shape[b] && !seen[b]) { seen[b] = true; q.Enqueue(b); }
            }
        }
        return count;
    }
}
