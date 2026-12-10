using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

// Fit the mission's source swatches to the available ammo channels, then paint
// only exposed targets. A quota is consumed once per logical cell, not per HP.
internal sealed class PantryPigments
{
    private const int Side = 64;
    private static string[] records;
    private readonly Color32[] swatches;
    private readonly byte[] image = new byte[Side * Side];
    private readonly int[] frequency;
    private readonly int ink;
    private readonly int sourceArea;
    // Source outline swatches in make-space-art.py and space_encounters.py.
    internal static bool IsOutlineInk(Color32 c) =>
        (c.r == 38 && c.g == 51 && c.b == 93) || (c.r == 37 && c.g == 49 && c.b == 77);

    internal PantryPigments(int number, bool practice = false)
    {
        if (records == null)
        {
            var asset = Resources.Load<TextAsset>("PantrySpacePigments");
            if (asset == null) throw new InvalidDataException("Missing mission pigments.");
            records = asset.text.TrimEnd().Split('\n');
            if (records.Length != PantryLevelCatalog.CampaignCount + PantryLevelCatalog.PracticeCount)
                throw new InvalidDataException("Incomplete mission pigment catalog.");
        }
        sourceArea = PantrySpaceArt.ForLevel(number, practice).SourceArea;
        var row = records[(practice ? PantryLevelCatalog.CampaignCount : 0) + number - 1].Split('|');
        swatches = Array.ConvertAll(row[0].Split(','), hex =>
        {
            if (!ColorUtility.TryParseHtmlString("#" + hex, out var c)) throw new InvalidDataException(hex);
            return (Color32)c;
        });
        ink = Array.FindIndex(swatches, IsOutlineInk);
        frequency = new int[swatches.Length];
        using var stream = new MemoryStream(Convert.FromBase64String(row[1]));
        using var zip = new DeflateStream(stream, CompressionMode.Decompress);
        for (int offset = 0; offset < image.Length;)
        {
            var n = zip.Read(image, offset, image.Length - offset);
            if (n == 0) throw new InvalidDataException("Truncated mission pigments.");
            offset += n;
        }
        foreach (byte material in image)
            if (material != 255) frequency[material]++;
    }

    private static int Difference(Color32 a, Color32 b)
    {
        int r = a.r-b.r, g = a.g-b.g, blue = a.b-b.b;
        return 2*r*r + 3*g*g + blue*blue;
    }

    internal Color32[] FitPalette(int[] budgets)
    {
        var weights = (int[])frequency.Clone();
        int active = Array.FindAll(budgets, n => n > 0).Length;
        var keep = new List<int>();
        for (int i = 0; i < weights.Length; i++) keep.Add(i);
        while (keep.Count > Math.Max(1, active))
        {
            long best = long.MaxValue;
            int remove = 0, merge = 0;
            foreach (var a in keep)
            foreach (var b in keep)
            {
                if (a == b || weights[a] > weights[b] || (active > 1 && a == ink)) continue;
                long penalty = (long)weights[a] * Difference(swatches[a], swatches[b]);
                if (penalty < best) { best = penalty; remove = a; merge = b; }
            }
            weights[merge] += weights[remove];
            keep.Remove(remove);
        }
        var colors = new List<Color32>();
        // Split a common material into related tones when the APK has more
        // channels than the illustration. Keep each channel visually distinct.
        while (keep.Count + colors.Count < budgets.Length)
        {
            int bestDistance = -1;
            Color32 best = default;
            foreach (int k in keep)
            for (int step = 1; step <= 7; step++)
            foreach (var end in ToneEndpoints)
            {
                Color32 c = Color.Lerp(swatches[k], end, step / 10f);
                int distance = int.MaxValue;
                foreach (int v in keep) distance = Math.Min(distance, Difference(c, swatches[v]));
                foreach (var v in colors) distance = Math.Min(distance, Difference(c, v));
                if (distance > bestDistance) { bestDistance = distance; best = c; }
            }
            colors.Add(best);
        }
        keep.Sort((a,b) => weights[b] != weights[a] ? weights[b].CompareTo(weights[a]) : a.CompareTo(b));
        colors.InsertRange(0, keep.ConvertAll(k => swatches[k]));
        var ids = new List<int>();
        for (int i = 0; i < budgets.Length; i++) ids.Add(i);
        ids.Sort((a,b) => budgets[b] != budgets[a] ? budgets[b].CompareTo(budgets[a]) : a.CompareTo(b));
        var palette = new Color32[budgets.Length];
        for (int i=0; i<ids.Count; i++) palette[ids[i]]=colors[i];
        return palette;
    }

    private static readonly Color[] ToneEndpoints = { Color.white, Color.black, new Color(.4f,.65f,.8f),
        new Color(.95f,.63f,.35f), new Color(.72f,.45f,.78f) };

    private int[] OutlineCoverage(bool[] shape, int size, double scale, bool hasInkChannel)
    {
        var outline = new int[shape.Length];
        if (ink < 0 || !hasInkChannel) return outline;
        for (int i = 0; i < shape.Length; i++)
        {
            if (!shape[i]) continue;
            int x = i % size, y = i / size;
            bool edge = x == 0 || y == 0 || x + 1 == size || y + 1 == size ||
                !shape[i-1] || !shape[i+1] || !shape[i-size] || !shape[i+size];
            if (!edge) continue;
            // A thin ink line can fall between grid centers. Sample the whole cell's footprint.
            double left = (x - size * .5) / scale + Side * .5, right = left + 1 / scale;
            double top = (y - size * .5) / scale + Side * .5, bottom = top + 1 / scale;
            double coverage = 0;
            for (int sy = Math.Max(0, (int)Math.Floor(top)); sy < Math.Min(Side, (int)Math.Ceiling(bottom)); sy++)
            for (int sx = Math.Max(0, (int)Math.Floor(left)); sx < Math.Min(Side, (int)Math.Ceiling(right)); sx++)
            {
                if (image[sy * Side + sx] != ink) continue;
                coverage += (Math.Min(sx + 1, right) - Math.Max(sx, left)) *
                            (Math.Min(sy + 1, bottom) - Math.Max(sy, top));
            }
            // A tiny corner overlap is weaker evidence than a full-width stroke.
            outline[i] = (int)Math.Round(coverage * scale * scale * 128);
        }
        // Bridge one boundary pixel when ink runs into it from opposite directions.
        // Only measured coverage can support a bridge; a repair never grows into another one.
        for (int y = 1; y < size - 1; y++)
        for (int x = 1; x < size - 1; x++)
        {
            int i = y * size + x;
            if (!shape[i] || outline[i] != 0 || (shape[i-1] && shape[i+1] && shape[i-size] && shape[i+size])) continue;
            bool bridge = Math.Min(outline[i-1], outline[i+1]) >= 16 ||
                Math.Min(outline[i-size], outline[i+size]) >= 16 ||
                Math.Min(outline[i-size-1], outline[i+size+1]) >= 16 ||
                Math.Min(outline[i-size+1], outline[i+size-1]) >= 16;
            if (bridge) outline[i] = 1;
        }
        return outline;
    }

    internal List<int> PaintOrder(bool[] shape, int size, int[] sequence, int[] quotas, Color32[] palette,
        int samplingBudget = 0)
    {
        int occupied = 0;
        foreach (var f in frequency) occupied += f;
        int budget = 0;
        foreach (var n in quotas) budget += n;
        // Detail art uses its original sampling area even after adding a few
        // detached marks, so pigment sampling stays aligned with the old grid.
        // Mechanic phases occupy part of an already sized picture. Sample its
        // full coordinates rather than shrinking the illustration into each phase.
        double scale = Math.Sqrt((double)(samplingBudget > 0 ? samplingBudget : budget) / sourceArea);
        var material = new byte[shape.Length];
        for (int i = 0; i < shape.Length; i++)
        {
            int x = (int)Math.Floor((i % size + .5 - size*.5)/scale + Side*.5);
            int y = (int)Math.Floor((i / size + .5 - size*.5)/scale + Side*.5);
            material[i] = x >= 0 && x < Side && y >= 0 && y < Side ? image[y*Side+x] : (byte)255;
        }
        int inkChannel = Array.FindIndex(palette, IsOutlineInk);
        var outline = OutlineCoverage(shape, size, scale, inkChannel >= 0 && quotas[inkChannel] > 0);
        var visited = new bool[shape.Length];
        var exposed = new HashSet<int>();
        var air = new Queue<int>();
        var result = new List<int>(budget);
        var scores = new int[shape.Length];
        SortedSet<int> candidates = null;
        void Visit(int i)
        {
            if (visited[i]) return;
            visited[i] = true;
            if (!shape[i]) air.Enqueue(i);
            else { exposed.Add(i); candidates?.Add(i); }
        }
        void Neighbors(int i)
        {
            if (i%size > 0) Visit(i-1);
            if (i%size+1 < size) Visit(i+1);
            if (i >= size) Visit(i-size);
            if (i+size < shape.Length) Visit(i+size);
        }
        for (int i=0; i<size; i++)
        { Visit(i); Visit(shape.Length-1-i); Visit(i*size); Visit(i*size+size-1); }
        while (air.Count > 0) Neighbors(air.Dequeue());
        var comparer = Comparer<int>.Create((a,b) => scores[a] != scores[b] ? scores[a].CompareTo(scores[b]) : a.CompareTo(b));
        var costs = new int[swatches.Length];
        var alternative = new int[swatches.Length];
        for (int step = 0; step < sequence.Length; step++)
        {
            int color = sequence[step];
            if (quotas[color]==0) continue;
            for (int k=0; k<costs.Length; k++)
                costs[k] = (int)Math.Sqrt(Difference(swatches[k],palette[color]));
            // Distance to a matching region guides cuts even when it is buried.
            for (int i=0; i<scores.Length; i++)
            {
                int value = material[i] == 255 ? 1000 : costs[material[i]];
                if (i%size > 0) value = Math.Min(value,scores[i-1]+12);
                if (i >= size) value = Math.Min(value,scores[i-size]+12);
                scores[i] = value;
            }
            for (int i=scores.Length-1; i>=0; i--)
            {
                if (i%size+1 < size) scores[i]=Math.Min(scores[i],scores[i+1]+12);
                if (i+size < scores.Length) scores[i]=Math.Min(scores[i],scores[i+size]+12);
            }
            // Apply after the distance transform. Non-ink colors can still open a path
            // through the contour when every other candidate is enclosed.
            for (int i = 0; i < scores.Length; i++)
                if (outline[i] > 0)
                {
                    int priority = 1200 + outline[i];
                    scores[i] += color == inkChannel ? -priority : priority;
                }
                else if (material[i] == ink && inkChannel >= 0)
                    scores[i] += color == inkChannel ? -160 : 160;
            // Preserve interior pigments that a later ammo channel matches more closely.
            for (int k = 0; k < swatches.Length; k++)
            {
                alternative[k] = int.MaxValue;
                for (int next = step + 1; next < sequence.Length; next++)
                {
                    int other = sequence[next];
                    if (quotas[other] > 0) alternative[k] = Math.Min(alternative[k],
                        (int)Math.Sqrt(Difference(swatches[k], palette[other])));
                }
                if (alternative[k] == int.MaxValue) alternative[k] = costs[k];
            }
            for (int i = 0; i < scores.Length; i++)
                if (color != inkChannel && material[i] != 255 && outline[i] == 0 && material[i] != ink)
                    scores[i] += costs[material[i]] - alternative[material[i]];
            candidates = new SortedSet<int>(exposed,comparer);
            for (int n=0; n<quotas[color]; n++)
            {
                if (candidates.Count==0) throw new InvalidDataException("Insufficient exposed targets.");
                int cell=candidates.Min;
                candidates.Remove(cell); exposed.Remove(cell); result.Add(cell);
                Neighbors(cell);
                while (air.Count>0) Neighbors(air.Dequeue());
                if (color != inkChannel) continue;
                // Continue a stroke along the reference, including diagonals in a curved edge.
                int x = cell % size, y = cell / size;
                for (int ny = Math.Max(0, y - 1); ny <= Math.Min(size - 1, y + 1); ny++)
                for (int nx = Math.Max(0, x - 1); nx <= Math.Min(size - 1, x + 1); nx++)
                {
                    int neighbor = ny * size + nx;
                    if (!shape[neighbor] || (outline[neighbor] == 0 && material[neighbor] != ink)) continue;
                    bool available = candidates.Remove(neighbor);
                    scores[neighbor] -= 96;
                    if (available) candidates.Add(neighbor);
                }
            }
        }
        return result;
    }
}
