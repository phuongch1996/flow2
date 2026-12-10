using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

internal static class PantrySuperCaveLayout
{
    internal sealed class Cave
    {
        public int Lock;
        public int[][] Batches;
    }

    private sealed class Profile
    {
        public int Lock;
        public (int SourceColor, int Count)[] Batches;
    }

    private static Dictionary<int, Profile[]> profiles;

    private static Dictionary<int, Profile[]> Load()
    {
        var asset = Resources.Load<TextAsset>("PantrySuperCaves");
        if (asset == null) throw new InvalidDataException("Campaign Super Cave data is missing.");
        var result = new Dictionary<int, Profile[]>();
        foreach (var row in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = row.Split('|');
            var entries = fields[1].Split(';');
            var caves = new Profile[entries.Length];
            for (var index = 0; index < caves.Length; index++)
            {
                var values = entries[index].Split(':');
                var batches = values[4].Split(',');
                var groups = new (int, int)[batches.Length];
                for (var group = 0; group < groups.Length; group++)
                {
                    var batch = batches[group].Split('/');
                    groups[group] = (int.Parse(batch[0]), int.Parse(batch[1]));
                }
                caves[index] = new Profile { Lock = int.Parse(values[3]), Batches = groups };
            }
            result.Add(int.Parse(fields[0]), caves);
        }
        return result;
    }

    internal static void Apply(int number, PantryReferenceStats.Profile profile,
        PantryLevelCatalog.Level level, int[] colorOrder)
    {
        if (profiles == null) profiles = Load();
        if (!profiles.TryGetValue(number, out var specs)) return;

        var ordinaryCells = new List<int>();
        var visibleHp = new int[profile.Colors.Length];
        var ordinaryCounts = new int[profile.Colors.Length];
        var ordinaryHp = new int[profile.Colors.Length];
        var shape = new bool[level.Pixels.Length];
        for (var cell = 0; cell < shape.Length; cell++) shape[cell] = level.Pixels[cell] >= 0;
        foreach (var cell in PantryLevelCatalog.GetPeelOrder(shape, level.Size))
        {
            var color = level.Pixels[cell];
            var owner = level.PixelOwners == null ? -1 : level.PixelOwners[cell];
            if (owner < 0 && profile.Colors[color].SourceColor < PantryReferenceStats.Archer)
            {
                ordinaryCells.Add(cell);
                ordinaryCounts[color]++;
                ordinaryHp[color] += level.PixelPoints[cell];
            }
            visibleHp[color] += level.PixelPoints[cell];
        }

        var storedCount = 0;
        foreach (var cave in specs)
            foreach (var batch in cave.Batches)
                storedCount += batch.Count;
        if (storedCount >= ordinaryCells.Count)
            throw new InvalidDataException("Not enough Super Cave pixel slots in level " + number);
        var firstStored = ordinaryCells.Count - storedCount;
        var storedCursor = firstStored;
        level.SuperCaves = new Cave[specs.Length];
        for (var index = 0; index < specs.Length; index++)
        {
            var spec = specs[index];
            var cave = new Cave { Lock = spec.Lock, Batches = new int[spec.Batches.Length][] };
            for (var group = 0; group < spec.Batches.Length; group++)
            {
                var batch = spec.Batches[group];
                var color = Array.FindIndex(profile.Colors, entry => entry.SourceColor == batch.SourceColor);
                if (color < 0 || ordinaryCounts[color] < batch.Count)
                    throw new InvalidDataException("Invalid Super Cave color budget in level " + number);
                ordinaryCounts[color] -= batch.Count;
                ordinaryHp[color] -= batch.Count;
                visibleHp[color] -= batch.Count;
                var cells = new int[batch.Count];
                for (var slot = 0; slot < cells.Length; slot++)
                {
                    var cell = ordinaryCells[storedCursor++];
                    level.Pixels[cell] = color;
                    level.PixelPoints[cell] = 1;
                    cells[slot] = cell;
                }
                cave.Batches[group] = cells;
            }
            level.SuperCaves[index] = cave;
        }

        var visibleCells = PantryArtworkPhase.Order(number, profile, level,
            ordinaryCells.GetRange(0, firstStored), colorOrder, ordinaryCounts);
        var cursor = 0;
        foreach (var color in colorOrder)
        {
            var cells = ordinaryCounts[color];
            var hp = ordinaryHp[color];
            if (hp < cells || (cells == 0 && hp != 0))
                throw new InvalidDataException("Invalid visible HP after reserving cave pixels in level " + number);
            for (var index = 0; index < cells; index++)
            {
                var cell = visibleCells[cursor++];
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = hp / cells + (index < hp % cells ? 1 : 0);
            }
        }
        PartitionAmmo(level, colorOrder, visibleHp);
    }

    internal static void PartitionAmmo(PantryLevelCatalog.Level level, int[] colorOrder, params int[][] phases)
    {
        var byColor = new List<int>[colorOrder.Length];
        var ordered = new List<(int Color, int Capacity)>();
        var carried = new int[colorOrder.Length];
        foreach (var color in colorOrder)
            byColor[color] = new List<int>();
        foreach (var lane in level.Lanes)
            foreach (var block in lane)
                byColor[block.Color].Add(block.Capacity);
        foreach (var phase in phases)
            foreach (var color in colorOrder)
            {
                var capacities = byColor[color];
                var budget = Math.Max(0, phase[color] - carried[color]);
                var selected = SelectVisibleAmmo(capacities, budget);
                carried[color] -= phase[color];
                var next = new List<int>();
                for (var index = 0; index < capacities.Count; index++)
                {
                    var capacity = capacities[index];
                    if (selected[index])
                    {
                        ordered.Add((color, capacity));
                        carried[color] += capacity;
                    }
                    else next.Add(capacity);
                }
                byColor[color] = next;
            }
        foreach (var color in colorOrder)
            foreach (var capacity in byColor[color])
                ordered.Add((color, capacity));
        foreach (var lane in level.Lanes) lane.Clear();
        var laneCursor = 0;
        foreach (var block in ordered) level.Lanes[laneCursor++ % level.Lanes.Length].Add(block);
    }

    private static bool[] SelectVisibleAmmo(List<int> capacities, int target)
    {
        var selected = new bool[capacities.Count];
        if (target == 0) return selected;
        var supply = 0;
        foreach (var capacity in capacities) supply += capacity;
        if (target >= supply)
        {
            Array.Fill(selected, true);
            return selected;
        }

        // Retain whole planes so other Campaign mechanics can still find their
        // source color/capacity pairs. Minimize ammo carried past the lock.
        var previousBlock = new int[supply + 1];
        Array.Fill(previousBlock, -1);
        for (var block = 0; block < capacities.Count; block++)
        {
            var capacity = capacities[block];
            for (var points = supply - capacity; points >= 0; points--)
                if ((points == 0 || previousBlock[points] >= 0) && previousBlock[points + capacity] < 0)
                    previousBlock[points + capacity] = block;
        }
        while (previousBlock[target] < 0) target++;
        while (target > 0)
        {
            var block = previousBlock[target];
            selected[block] = true;
            target -= capacities[block];
        }
        return selected;
    }
}
