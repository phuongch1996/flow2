using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

internal static class PantryPixelCrateLayout
{
    internal sealed class Crate
    {
        public int Shell;
        public (int Cell, int Color)[] Payload;
    }

    private sealed class Profile
    {
        public int Color;
        public int Hp;
        public (int Color, int Count)[] Payload;
    }

    private static Dictionary<int, Profile[]> profiles;

    private static Dictionary<int, Profile[]> Load()
    {
        var asset = Resources.Load<TextAsset>("PantryPixelCrates");
        if (asset == null) throw new InvalidDataException("Campaign Pixel Crate data is missing.");
        var result = new Dictionary<int, Profile[]>();
        foreach (var row in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = row.Split('|');
            var entries = fields[1].Split(';');
            var crates = new Profile[entries.Length];
            for (var index = 0; index < entries.Length; index++)
            {
                var values = entries[index].Split(':');
                var items = values[5].Split(',');
                var payload = new (int, int)[items.Length];
                for (var item = 0; item < items.Length; item++)
                {
                    var pair = items[item].Split('/');
                    payload[item] = (int.Parse(pair[0]), int.Parse(pair[1]));
                }
                crates[index] = new Profile { Color = int.Parse(values[3]), Hp = int.Parse(values[4]), Payload = payload };
            }
            result.Add(int.Parse(fields[0]), crates);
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
                    foreach (var cell in batch)
                        caveSlots.Add(cell);

        var available = new List<int>();
        var ordinaryHp = new int[colorOrder.Length];
        var ordinaryCounts = new int[colorOrder.Length];
        var visibleHp = new int[colorOrder.Length];
        var shape = new bool[level.Pixels.Length];
        for (var cell = 0; cell < shape.Length; cell++) shape[cell] = level.Pixels[cell] >= 0;
        foreach (var cell in PantryLevelCatalog.GetPeelOrder(shape, level.Size))
        {
            if (caveSlots.Contains(cell)) continue;
            var color = level.Pixels[cell];
            var owner = level.PixelOwners == null ? -1 : level.PixelOwners[cell];
            visibleHp[color] += level.PixelPoints[cell];
            if (owner >= 0 || profile.Colors[color].SourceColor >= PantryReferenceStats.Archer) continue;
            available.Add(cell);
            ordinaryHp[color] += level.PixelPoints[cell];
            ordinaryCounts[color]++;
        }

        var shellColors = new int[specs.Length];
        var payloadByColor = new int[specs.Length][];
        var footprint = 0;
        for (var index = 0; index < specs.Length; index++)
        {
            var spec = specs[index];
            var shellColor = FindColor(profile, number, spec.Color);
            shellColors[index] = shellColor;
            ordinaryHp[shellColor] -= spec.Hp;
            ordinaryCounts[shellColor]--;
            footprint++;

            var payload = new int[colorOrder.Length];
            foreach (var item in spec.Payload)
            {
                var color = FindColor(profile, number, item.Color);
                payload[color] += item.Count;
                ordinaryCounts[color] -= item.Count;
                ordinaryHp[color] -= item.Count;
                visibleHp[color] -= item.Count;
                footprint += item.Count;
            }
            payloadByColor[index] = payload;
            if (index > 0)
            {
                visibleHp[shellColor] -= spec.Hp;
                payloadByColor[index - 1][shellColor] += spec.Hp;
            }
        }
        if (footprint > available.Count)
            throw new InvalidDataException("Not enough Pixel Crate slots in level " + number);
        if (level.PixelOwners == null)
        {
            level.PixelOwners = new int[level.Pixels.Length];
            Array.Fill(level.PixelOwners, -1);
        }

        var ordinaryCount = 0;
        foreach (var count in ordinaryCounts) ordinaryCount += count;
        var visibleCells = PantryArtworkPhase.Order(number, profile, level,
            available.GetRange(0, ordinaryCount), colorOrder, ordinaryCounts);
        var cursor = 0;
        foreach (var color in colorOrder)
        {
            var count = ordinaryCounts[color];
            var hp = ordinaryHp[color];
            if (count < 0 || hp < count || (count == 0 && hp != 0))
                throw new InvalidDataException("Pixel Crate HP budget mismatch in level " + number);
            for (var index = 0; index < count; index++)
            {
                var cell = visibleCells[cursor++];
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = hp / count + (index < hp % count ? 1 : 0);
            }
        }

        level.PixelCrates = new Crate[specs.Length];
        for (var index = 0; index < specs.Length; index++)
        {
            var shell = available[cursor++];
            var color = shellColors[index];
            level.Pixels[shell] = color;
            level.PixelPoints[shell] = specs[index].Hp;
            level.PixelOwners[shell] = shell;
            var stored = new List<(int Cell, int Color)>();
            var payloadCounts = new int[colorOrder.Length];
            int payloadCount = 0;
            foreach (var item in specs[index].Payload)
            {
                var payloadColor = FindColor(profile, number, item.Color);
                payloadCounts[payloadColor] += item.Count;
                payloadCount += item.Count;
            }
            var payloadCells = PantryArtworkPhase.Order(number, profile, level,
                available.GetRange(cursor, payloadCount), colorOrder, payloadCounts);
            int payloadCursor = 0;
            cursor += payloadCount;
            foreach (var payloadColor in colorOrder)
                foreach (var item in specs[index].Payload)
                {
                    if (profile.Colors[payloadColor].SourceColor != item.Color) continue;
                    for (var itemIndex = 0; itemIndex < item.Count; itemIndex++)
                    {
                        var cell = payloadCells[payloadCursor++];
                        level.Pixels[cell] = color;
                        level.PixelPoints[cell] = 0;
                        level.PixelOwners[cell] = shell;
                        stored.Add((cell, payloadColor));
                    }
                }
            level.PixelCrates[index] = new Crate { Shell = shell, Payload = stored.ToArray() };
        }

        var phases = new int[1 + specs.Length][];
        phases[0] = visibleHp;
        Array.Copy(payloadByColor, 0, phases, 1, payloadByColor.Length);
        PantrySuperCaveLayout.PartitionAmmo(level, colorOrder, phases);
    }

    private static int FindColor(PantryReferenceStats.Profile profile, int number, int sourceColor)
    {
        var color = Array.FindIndex(profile.Colors, item => item.SourceColor == sourceColor);
        if (color < 0) throw new InvalidDataException("Unknown Pixel Crate color in level " + number);
        return color;
    }

    internal static PantryLevelCatalog.Level CreatePractice()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 3, true, 3)
        {
            PixelOwners = new int[size * size]
        };
        Array.Fill(level.Pixels, -1);
        Array.Fill(level.PixelOwners, -1);
        var shell = 49;
        level.Pixels[shell] = 0;
        level.PixelPoints[shell] = 5;
        level.PixelOwners[shell] = shell;
        var payload = new[] { (39, 1), (40, 1), (41, 2), (50, 2) };
        foreach (var item in payload)
        {
            level.Pixels[item.Item1] = 0;
            level.PixelOwners[item.Item1] = shell;
        }
        level.PixelCrates = new[] { new Crate { Shell = shell, Payload = payload } };
        level.Counts[0] = 5;
        level.Counts[1] = 2;
        level.Counts[2] = 2;
        for (var color = 0; color < level.Lanes.Length; color++)
            level.Lanes[color].Add((color, level.Counts[color]));
        return level;
    }
}
