using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Random = System.Random;

internal static class PantryCampaignBoard
{
    private static int[] columnCounts;

    private static int ColumnCount(int level)
    {
        if (columnCounts == null)
        {
            var asset = Resources.Load<TextAsset>("PantryColumnCounts");
            if (asset == null)
                throw new InvalidOperationException("Campaign column data is missing.");
            var rows = asset.text.Replace("\r", "").Split('\n');
            columnCounts = new int[PantryLevelCatalog.CampaignCount];
            for (var i = 0; i < columnCounts.Length; i++)
            {
                var fields = rows[i].Split('|');
                if (fields.Length != 2 || !int.TryParse(fields[0], out var id) || id != i + 1 ||
                    !int.TryParse(fields[1], out var count) || count < 2 || count > 5)
                    throw new InvalidDataException("Invalid column data for level " + (i + 1));
                columnCounts[i] = count;
            }
        }
        return columnCounts[level - 1];
    }

    public static PantryLevelCatalog.Level Create(int number, PantryReferenceStats.Profile profile)
    {
        if (number == 1)
            return CreateLevelOne();
        var size = (int)Math.Ceiling(Math.Sqrt(profile.Cells / 0.64)) + 2;
        var level = new PantryLevelCatalog.Level(size, profile.Colors.Length, true, ColumnCount(number));
        var random = new Random(number * 3571 + 9173);
        var shape = CreateShape(size, profile.Cells, random);
        var order = PantryLevelCatalog.GetPeelOrder(shape, size);
        var colors = new int[profile.Colors.Length];
        for (var index = 0; index < colors.Length; index++)
            colors[index] = index;
        Shuffle(colors, random);

        for (var cell = 0; cell < level.Pixels.Length; cell++)
            level.Pixels[cell] = -1;
        var cursor = 0;
        var firstLane = random.Next(level.Lanes.Length);
        var opening = true;
        foreach (var color in colors)
        {
            var stats = profile.Colors[color];
            level.Counts[color] = stats.Points;
            if (stats.Cells > 0)
            {
                var pointsPerCell = stats.Points / stats.Cells;
                var extra = stats.Points % stats.Cells;
                var offset = random.Next(stats.Cells);
                for (var index = 0; index < stats.Cells; index++)
                {
                    var cell = order[cursor++];
                    level.Pixels[cell] = color;
                    level.PixelPoints[cell] = pointsPerCell + ((index + offset) % stats.Cells < extra ? 1 : 0);
                }
            }
            var blocks = (int[])stats.Blocks.Clone();
            Shuffle(blocks, random);
            // Reserve one opening column for the next color. All other queues
            // keep the map's outside-in order so the exposed color can clear.
            var columns = opening ? level.Lanes.Length - 1 : level.Lanes.Length;
            for (var index = 0; index < blocks.Length; index++)
                level.Lanes[(firstLane + index % columns) % level.Lanes.Length].Add((color, blocks[index]));
            if (blocks.Length > 0)
                opening = false;
            firstLane = (firstLane + 1) % level.Lanes.Length;
        }
        return level;
    }

    private static PantryLevelCatalog.Level CreateLevelOne()
    {
        var art = Resources.Load<TextAsset>("PantryLevelOneArt");
        var shots = Resources.Load<TextAsset>("PantryLevelOneShots");
        if (art == null || shots == null)
            throw new InvalidOperationException("Level one aircraft art data is missing.");
        var rows = art.text.Replace("\r", "").TrimEnd('\n').Split('\n');
        var size = rows.Length;
        const string symbols = "YOKWPRBTG";
        var result = new PantryLevelCatalog.Level(size, symbols.Length, true, ColumnCount(1));
        for (var y = 0; y < size; y++)
        {
            if (rows[y].Length != size)
                throw new InvalidDataException("Invalid level one artwork dimensions.");
            for (var x = 0; x < size; x++)
            {
                var symbol = rows[y][x];
                var color = symbol == '.' ? -1 : symbols.IndexOf(symbol);
                if (color < 0 && symbol != '.')
                    throw new InvalidDataException("Invalid level one artwork color.");
                var cell = y * size + x;
                result.Pixels[cell] = color;
                if (color >= 0)
                {
                    result.PixelPoints[cell] = 1;
                    result.Counts[color]++;
                }
            }
        }
        var ammunition = new int[symbols.Length];
        var entries = shots.text.Trim().Split(';');
        for (var index = 0; index < entries.Length; index++)
        {
            var fields = entries[index].Split(':');
            var color = fields.Length == 2 && fields[0].Length == 1 ? symbols.IndexOf(fields[0][0]) : -1;
            if (color < 0 || !int.TryParse(fields[1], out var capacity) || capacity <= 0)
                throw new InvalidDataException("Invalid level one aircraft ammunition.");
            result.Lanes[index % result.Lanes.Length].Add((color, capacity));
            ammunition[color] += capacity;
        }
        for (var color = 0; color < ammunition.Length; color++)
            if (ammunition[color] != result.Counts[color])
                throw new InvalidDataException("Level one ammunition does not match the artwork.");
        return result;
    }

    private static bool[] CreateShape(int size, int cells, Random random)
    {
        var indexes = new List<int>();
        var scores = new double[size * size];
        var lobes = random.Next(3, 9);
        var phase = random.NextDouble() * Math.PI * 2;
        var stretch = 0.95 + random.NextDouble() * 0.13;
        var center = (size - 1) * 0.5;
        for (var y = 1; y < size - 1; y++)
        {
            for (var x = 1; x < size - 1; x++)
            {
                var cell = y * size + x;
                var dx = (x - center) * stretch;
                var dy = y - center;
                var angle = Math.Atan2(dy, dx);
                var edge = 1 + 0.1 * Math.Cos(angle * lobes + phase);
                scores[cell] = (dx * dx + dy * dy) / (edge * edge);
                indexes.Add(cell);
            }
        }
        indexes.Sort((a, b) =>
        {
            var byDistance = scores[a].CompareTo(scores[b]);
            return byDistance == 0 ? a.CompareTo(b) : byDistance;
        });
        var shape = new bool[size * size];
        for (var index = 0; index < cells; index++)
            shape[indexes[index]] = true;
        return shape;
    }

    private static void Shuffle(int[] items, Random random)
    {
        for (var index = items.Length - 1; index > 0; index--)
        {
            var other = random.Next(index + 1);
            var value = items[index];
            items[index] = items[other];
            items[other] = value;
        }
    }
}
