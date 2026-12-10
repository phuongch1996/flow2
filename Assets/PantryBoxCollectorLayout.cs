using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

internal static class PantryBoxCollectorLayout
{
    internal sealed class Collector
    {
        public int[] Colors;
        public int[] Payload;
    }

    private sealed class Profile
    {
        public int[] Colors;
        public (int Color, int Count)[] Payload;
    }

    private static Dictionary<int, Profile[]> profiles;

    private static Dictionary<int, Profile[]> Load()
    {
        var asset = Resources.Load<TextAsset>("PantryBoxCollectors");
        if (asset == null) throw new InvalidDataException("Campaign collector data is missing.");
        var result = new Dictionary<int, Profile[]>();
        foreach (var row in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = row.Split('|');
            var entries = fields[1].Split(';');
            var collectors = new Profile[entries.Length];
            for (var index = 0; index < entries.Length; index++)
            {
                var values = entries[index].Split(':');
                var colors = Array.ConvertAll(values[3].Split(','), slot =>
                {
                    var data = slot.Split('/');
                    if (data[1] != "0") throw new InvalidDataException("Unsupported collector plane type.");
                    return int.Parse(data[0]);
                });
                var payload = Array.ConvertAll(values[4].Split(','), item =>
                {
                    var data = item.Split('/');
                    return (int.Parse(data[0]), int.Parse(data[1]));
                });
                collectors[index] = new Profile { Colors = colors, Payload = payload };
            }
            result.Add(int.Parse(fields[0]), collectors);
        }
        return result;
    }

    internal static void Apply(int number, PantryReferenceStats.Profile profile,
        PantryLevelCatalog.Level level, int[] colorOrder)
    {
        if (profiles == null) profiles = Load();
        if (!profiles.TryGetValue(number, out var specs)) return;

        var caveSlots = new HashSet<int>();
        if (level.SuperCaves != null)
            foreach (var cave in level.SuperCaves)
                foreach (var batch in cave.Batches)
                    caveSlots.UnionWith(batch);

        var available = new List<int>();
        var hp = new int[colorOrder.Length];
        var counts = new int[colorOrder.Length];
        var visibleHp = new int[colorOrder.Length];
        var shape = new bool[level.Pixels.Length];
        for (var cell = 0; cell < shape.Length; cell++) shape[cell] = level.Pixels[cell] >= 0;
        foreach (var cell in PantryLevelCatalog.GetPeelOrder(shape, level.Size))
        {
            if (caveSlots.Contains(cell)) continue;
            var color = level.Pixels[cell];
            visibleHp[color] += level.PixelPoints[cell];
            var owner = level.PixelOwners == null ? -1 : level.PixelOwners[cell];
            if (owner >= 0 || profile.Colors[color].SourceColor >= PantryReferenceStats.Archer) continue;
            available.Add(cell);
            counts[color]++;
            hp[color] += level.PixelPoints[cell];
        }

        var storedCount = 0;
        foreach (var spec in specs)
            foreach (var item in spec.Payload)
                storedCount += item.Count;
        if (storedCount > available.Count)
            throw new InvalidDataException("Not enough collector pixel slots in level " + number);

        var firstStored = available.Count - storedCount;
        var storedCursor = firstStored;
        level.BoxCollectors = new Collector[specs.Length];
        for (var index = 0; index < specs.Length; index++)
        {
            var spec = specs[index];
            var slotColors = Array.ConvertAll(spec.Colors, color => FindColor(profile, number, color));
            var payload = new List<int>();
            var payloadCounts = new int[colorOrder.Length];
            int payloadCount = 0;
            foreach (var item in spec.Payload)
            {
                var color = FindColor(profile, number, item.Color);
                payloadCounts[color] += item.Count;
                payloadCount += item.Count;
            }
            var payloadCells = PantryArtworkPhase.Order(number, profile, level,
                available.GetRange(storedCursor, payloadCount), colorOrder, payloadCounts);
            int payloadCursor = 0;
            storedCursor += payloadCount;
            foreach (var color in colorOrder)
                foreach (var item in spec.Payload)
                {
                    if (profile.Colors[color].SourceColor != item.Color) continue;
                    counts[color] -= item.Count;
                    hp[color] -= item.Count;
                    visibleHp[color] -= item.Count;
                    for (var slot = 0; slot < item.Count; slot++)
                    {
                        var cell = payloadCells[payloadCursor++];
                        level.Pixels[cell] = color;
                        level.PixelPoints[cell] = 1;
                        payload.Add(cell);
                    }
                }
            if (payload.Count == 0) throw new InvalidDataException("Empty collector in level " + number);
            level.BoxCollectors[index] = new Collector { Colors = slotColors, Payload = payload.ToArray() };
        }

        // Give the first collector's required aircraft nearby targets, while
        // retaining the normal peel order for the remaining visible colors.
        var launchOrder = new List<int>(colorOrder.Length);
        foreach (var color in level.BoxCollectors[0].Colors)
            if (!launchOrder.Contains(color)) launchOrder.Add(color);
        foreach (var color in colorOrder)
            if (!launchOrder.Contains(color)) launchOrder.Add(color);
        var visibleCells = PantryArtworkPhase.Order(number, profile, level,
            available.GetRange(0, firstStored), launchOrder.ToArray(), counts);
        var cursor = 0;
        foreach (var color in launchOrder)
        {
            if (counts[color] < 0 || hp[color] < counts[color] || (counts[color] == 0 && hp[color] != 0))
                throw new InvalidDataException("Collector HP budget mismatch in level " + number);
            for (var index = 0; index < counts[color]; index++)
            {
                var cell = visibleCells[cursor++];
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = hp[color] / counts[color] + (index < hp[color] % counts[color] ? 1 : 0);
            }
        }

        PantrySuperCaveLayout.PartitionAmmo(level, launchOrder.ToArray(), visibleHp);
        PromoteOpeningSlots(level, level.BoxCollectors[0].Colors);
    }

    private static void PromoteOpeningSlots(PantryLevelCatalog.Level level, int[] colors)
    {
        var opening = new List<(int Color, int Capacity)>();
        foreach (var color in colors)
        {
            var bestRow = int.MaxValue;
            var bestLane = -1;
            for (var lane = 0; lane < level.Lanes.Length; lane++)
            {
                var queue = level.Lanes[lane];
                var row = queue.FindIndex(plane => plane.Color == color);
                if (row < 0 || row >= bestRow) continue;
                bestRow = row;
                bestLane = lane;
            }
            if (bestLane == -1) continue;
            opening.Add(level.Lanes[bestLane][bestRow]);
            level.Lanes[bestLane].RemoveAt(bestRow);
        }
        for (var slot = opening.Count - 1; slot >= 0; slot--)
            level.Lanes[slot % level.Lanes.Length].Insert(0, opening[slot]);
    }

    private static int FindColor(PantryReferenceStats.Profile profile, int number, int sourceColor)
    {
        var color = Array.FindIndex(profile.Colors, item => item.SourceColor == sourceColor);
        if (color < 0) throw new InvalidDataException("Unknown collector color in level " + number);
        return color;
    }

    internal static PantryLevelCatalog.Level CreatePractice()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 4, true, 4);
        Array.Fill(level.Pixels, -1);
        var payload = new[] { 30, 31, 32, 39, 40, 41, 49, 50 };
        for (var index = 0; index < payload.Length; index++)
        {
            var color = index % 4;
            level.Pixels[payload[index]] = color;
            level.PixelPoints[payload[index]] = 1;
            level.Counts[color]++;
        }
        for (var color = 0; color < level.Lanes.Length; color++)
            level.Lanes[color].Add((color, level.Counts[color]));
        level.BoxCollectors = new[] { new Collector { Colors = new[] { 0, 1, 2, 3 }, Payload = payload } };
        return level;
    }
}
