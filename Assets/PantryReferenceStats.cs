using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

internal static class PantryReferenceStats
{
    public const int Archer = 64;
    public const int Fire = 65;
    public const int Rescue = 66;

    internal sealed class ColorStats
    {
        public readonly int SourceColor;
        public readonly int Cells;
        public readonly int Points;
        public readonly int[] Blocks;
        public readonly int Supply;

        public ColorStats(int sourceColor, int cells, int points, int[] blocks)
        {
            SourceColor = sourceColor;
            Cells = cells;
            Points = points;
            Blocks = blocks;
            foreach (var block in blocks)
                Supply += block;
        }
    }

    internal sealed class Profile
    {
        public readonly ColorStats[] Colors;
        public readonly int MapColors;
        public readonly int Cells;
        public readonly int Points;
        public readonly int BlockCount;
        public readonly bool HasShortfall;

        public Profile(ColorStats[] colors)
        {
            Colors = colors;
            foreach (var color in colors)
            {
                if (color.Cells > 0 && color.SourceColor < Archer)
                    MapColors++;
                Cells += color.Cells;
                Points += color.Points;
                BlockCount += color.Blocks.Length;
                if (color.Points < color.Cells || (color.Cells == 0 && color.Points != 0))
                    throw new InvalidDataException("Invalid target HP for color " + color.SourceColor);
                HasShortfall |= color.Supply < color.Points;
            }
            if (Cells == 0)
                throw new InvalidDataException("A campaign level must have targets.");
        }
    }

    private static Profile[] catalog;

    public static Profile Get(int number)
    {
        if (catalog == null)
            catalog = Load();
        return PantryCampaignBoard.IsFullFrame(number) ? PantryFullFrameLevels.Profile(number) : catalog[number - 1];
    }

    private static Profile[] Load()
    {
        var asset = Resources.Load<TextAsset>("FoodHuntLevelStats064");
        if (asset == null)
            throw new InvalidOperationException("Campaign level statistics are missing.");
        var rows = new List<Profile>();
        using (var reader = new StringReader(asset.text))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var fields = line.Split('|');
                if (fields.Length < 2 || ParseNumber(fields[0]) != rows.Count + 1)
                    throw new InvalidDataException("Invalid campaign statistics at row " + (rows.Count + 1));
                var colors = new List<ColorStats>();
                var seen = new HashSet<int>();
                foreach (var entry in fields[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var values = entry.Split(':');
                    if (values.Length != 4)
                        throw new InvalidDataException("Invalid color statistics at row " + (rows.Count + 1));
                    var color = ParseNumber(values[0]);
                    if (!seen.Add(color))
                        throw new InvalidDataException("Duplicate color at row " + (rows.Count + 1));
                    var blocks = values[3].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    colors.Add(new ColorStats(color, ParseNumber(values[1]), ParseNumber(values[2]),
                        Array.ConvertAll(blocks, ParseNumber)));
                }
                rows.Add(new Profile(colors.ToArray()));
            }
        }
        if (rows.Count != PantryLevelCatalog.CampaignCount)
            throw new InvalidDataException("Expected " + PantryLevelCatalog.CampaignCount + " campaign profiles.");
        return rows.ToArray();
    }

    private static int ParseNumber(string value)
    {
        return int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
    }
}
