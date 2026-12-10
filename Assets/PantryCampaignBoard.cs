using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Random = System.Random;

internal static class PantryCampaignBoard
{
    private static int[] columnCounts;
    private static string[] skyArt;
    private static string[] skyQueues;
    private static Color[][] skyColors;
    private static string[] bigPixels;

    internal static bool IsFullFrame(int number) => number is 55 or 80 or 115 or 140 or 160 or 180;

    internal static int SupplementalAmmo(int number, PantryReferenceStats.ColorStats stats) =>
        number == 1248 ? Math.Max(0, stats.Points - stats.Supply) : 0;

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
        if (IsFullFrame(number)) return PantryFullFrameLevels.Create(number, ColumnCount(number));
        if (number <= 10)
            return CreateSkyLevel(number, profile);
        var size = (int)Math.Ceiling(Math.Sqrt(profile.Cells / 0.64)) + 2;
        var random = new Random(number * 3571 + 9173);
        // Keep queue and mechanic RNG independent of the choice of silhouette.
        var lobes = random.Next(3, 9);
        var phase = random.NextDouble() * Math.PI * 2;
        var stretch = 0.95 + random.NextDouble() * 0.13;
        // These authored openings depend on the original pixel positions.
        var fixedOpening = !PantryLargeSpaceLevels.Contains(number) &&
            (number is 32 or 83 or 88 or 92 or 151 or 242 or 407 or 650 or 746 or 788 or 818 or 901 or 905 or 1248);
        var shape = fixedOpening
            ? CreateOpeningShape(size, profile.Cells, lobes, phase, stretch)
            : PantrySpaceArt.ForLevel(number).CreateSilhouette(profile.Cells, out size);
        var level = new PantryLevelCatalog.Level(size, profile.Colors.Length, true, ColumnCount(number));
        var order = PantryLevelCatalog.GetPeelOrder(shape, size, out var outerLayerSize);
        var colors = new int[profile.Colors.Length];
        for (var index = 0; index < colors.Length; index++)
            colors[index] = index;
        Shuffle(colors, random);
        var outlineColor = ChooseArtworkOutline(number, profile, colors, outerLayerSize);

        var pigments = new PantryPigments(number);
        var quotas = Array.ConvertAll(profile.Colors, stat => stat.Cells);
        var palette = pigments.FitPalette(quotas);
        int ink = Array.FindIndex(palette, PantryPigments.IsOutlineInk);
        if (ink >= 0 && profile.Colors[ink].SourceColor >= PantryReferenceStats.Archer)
        {
            int ordinary = -1;
            for (int i = 0; i < quotas.Length; i++)
                if (quotas[i] > 0 && profile.Colors[i].SourceColor < PantryReferenceStats.Archer &&
                    (ordinary < 0 || Math.Abs(quotas[i] - quotas[ink]) < Math.Abs(quotas[ordinary] - quotas[ink])))
                    ordinary = i;
            if (ordinary >= 0) (palette[ordinary], palette[ink]) = (palette[ink], palette[ordinary]);
        }
        for (var i = 0; i < palette.Length; i++)
            if (profile.Colors[i].SourceColor == PantryReferenceStats.Fire)
                palette[i] = new Color32(247, 114, 49, 255);
        if (!fixedOpening)
            order = pigments.PaintOrder(shape, size, colors, quotas, palette);
        Array.Fill(level.Pixels, -1);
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
            // Keep the extracted capacities intact for LINK matching. Queue the
            // missing shot with its color so it is available before later colors.
            var extraAmmo = SupplementalAmmo(number, stats);
            if (extraAmmo > 0)
                level.Lanes[(firstLane + blocks.Length % columns) % level.Lanes.Length].Add((color, extraAmmo));
            if (blocks.Length > 0)
                opening = false;
            firstLane = (firstLane + 1) % level.Lanes.Length;
        }
        var campaign = AddBigPixels(number, profile, level);
        campaign.ArtworkPalette = palette;
        PantrySuperCaveLayout.Apply(number, profile, campaign, colors);
        PantryPixelCrateLayout.Apply(number, profile, campaign, colors);
        PantryBoxCollectorLayout.Apply(number, profile, campaign, colors);
        campaign.ArtworkOutlineColor = outlineColor;
        campaign.ArtworkPalette = palette;
        return campaign;
    }

    private static int ChooseArtworkOutline(int number, PantryReferenceStats.Profile profile, int[] colors, int outerLayerSize)
    {
        if (PantryLargeSpaceLevels.Contains(number))
        {
            var original = PantrySpaceLayoutPlan.Get(number).OutlineColor;
            if (original >= profile.Colors.Length)
                throw new InvalidDataException("Invalid space-art outline color for level " + number);
            // These original openings chose an outline without moving their queues.
            if (original >= 0 && number is not (151 or 242 or 1248))
            {
                var originalIndex = Array.IndexOf(colors, original);
                Array.Copy(colors, 0, colors, 1, originalIndex);
                colors[0] = original;
            }
            return original;
        }
        // These setups rely on the original peel order for their aircraft groups or guards.
        if (number is 83 or 88 or 151 or 242 or 650 or 788 or 818 or 901 or 1248)
        {
            var dominantColor = -1;
            var dominantCoverage = 0;
            var remaining = outerLayerSize;
            foreach (var color in colors)
            {
                var stats = profile.Colors[color];
                var coverage = Math.Min(remaining, stats.Cells);
                if (stats.SourceColor < PantryReferenceStats.Archer && coverage > dominantCoverage)
                {
                    dominantColor = color;
                    dominantCoverage = coverage;
                }
                remaining -= coverage;
                if (remaining == 0) break;
            }
            return dominantColor;
        }

        var selected = -1;
        var bestCoverage = 0;
        var fewestInterior = int.MaxValue;
        for (var index = 0; index < colors.Length; index++)
        {
            var stats = profile.Colors[colors[index]];
            if (stats.SourceColor >= PantryReferenceStats.Archer || stats.Blocks.Length == 0 || stats.Cells == 0)
                continue;
            var coverage = Math.Min(outerLayerSize, stats.Cells);
            var interior = stats.Cells - coverage;
            if (coverage < bestCoverage || (coverage == bestCoverage && interior >= fewestInterior))
                continue;
            selected = index;
            bestCoverage = coverage;
            fewestInterior = interior;
        }

        if (selected < 0) return -1;
        // Place the whole color group first in both the board peel and its launch queue.
        // This keeps per-color target and ammunition budgets intact.
        var outlineColor = colors[selected];
        Array.Copy(colors, 0, colors, 1, selected);
        colors[0] = outlineColor;
        return outlineColor;
    }

    internal static PantryLevelCatalog.Level CreateFortressPractice()
    {
        const int size = 9;
        var guards = new[] { 29, 32, 48 };
        var level = new PantryLevelCatalog.Level(size, 3, true, 3) { Fortress = (30, guards) };
        Array.Fill(level.Pixels, -1);
        var groups = new[] { new[] { 30, 31, 39, 40 }, guards, new[] { 61, 62 } };
        for (var color = 0; color < groups.Length; color++)
        {
            foreach (var cell in groups[color])
            {
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = 1;
            }
            level.Counts[color] = groups[color].Length;
            level.Lanes[color].Add((color, level.Counts[color]));
        }
        return level;
    }

    internal static PantryLevelCatalog.Level CreatePiercingPractice()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 2, false, 2);
        Array.Fill(level.Pixels, -1);
        level.Pixels[40] = 0;
        foreach (var cell in new[] { 31, 39, 41, 49 }) level.Pixels[cell] = 1;
        level.Counts[0] = 1;
        level.Counts[1] = 4;
        level.Lanes[0].Add((0, 1));
        level.Lanes[1].Add((1, 4));
        return level;
    }

    internal static PantryLevelCatalog.Level CreateSymmetricPixelIntroduction()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 3, true, 3)
        {
            SymmetricPairs = new[] { (31, 49), (39, 41) }
        };
        Array.Fill(level.Pixels, -1);
        var groups = new[] { new[] { 20, 21, 31, 56 }, new[] { 39, 49, 59, 68 }, new[] { 24, 25, 41, 51 } };
        for (var color = 0; color < groups.Length; color++)
        {
            foreach (var cell in groups[color])
            {
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = 1;
            }
            level.Counts[color] = groups[color].Length;
            level.Lanes[color].Add((color, level.Counts[color]));
        }
        return level;
    }

    internal static PantryLevelCatalog.Level CreatePixelBombIntroduction()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 3, true, 3)
        {
            BombPixels = new[] { 40, 41 }
        };
        Array.Fill(level.Pixels, -1);
        var groups = new[] { new[] { 40, 55, 64 }, new[] { 41, 32, 51 }, new[] { 30, 31, 48, 49, 57 } };
        for (var color = 0; color < groups.Length; color++)
        {
            foreach (var cell in groups[color])
            {
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = 1;
            }
            level.Counts[color] = groups[color].Length;
            level.Lanes[color].Add((color, level.Counts[color]));
        }
        return level;
    }

    internal static PantryLevelCatalog.Level CreateColorGateIntroduction()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 4, true, 4)
        {
            ColorGates = new[]
            {
                (0, new[] { 47, 48 }, new[] { 29, 30, 38, 39 }),
                (1, new[] { 50, 51 }, new[] { 32, 33, 41, 42 })
            }
        };
        Array.Fill(level.Pixels, -1);
        var groups = new[]
        {
            level.ColorGates[0].Switches,
            level.ColorGates[1].Switches,
            level.ColorGates[0].Covered,
            level.ColorGates[1].Covered
        };
        for (var color = 0; color < groups.Length; color++)
        {
            foreach (var cell in groups[color])
            {
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = 1;
            }
            level.Counts[color] = groups[color].Length;
            level.Lanes[color].Add((color, level.Counts[color]));
        }
        return level;
    }

    internal static PantryLevelCatalog.Level CreateConveyorIntroduction()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 4, true, 4)
        {
            ConveyorLanes = new[] { 0, 1, 2 }
        };
        Array.Fill(level.Pixels, -1);
        var groups = new[]
        {
            new[] { 29, 30, 38, 39, 47, 48 },
            new[] { 33, 34, 42, 43 },
            new[] { 57, 58, 59 },
            new[] { 21, 22 }
        };
        for (var color = 0; color < groups.Length; color++)
        {
            foreach (var cell in groups[color])
            {
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = 1;
            }
            level.Counts[color] = groups[color].Length;
        }
        level.Lanes[0].Add((0, 3));
        level.Lanes[0].Add((0, 3));
        level.Lanes[1].Add((1, 4));
        level.Lanes[3].Add((2, 3));
        level.Lanes[3].Add((3, 2));
        return level;
    }

    internal static PantryLevelCatalog.Level CreateArmorIntroduction()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 2, true, 2)
        {
            ArmoredPixels = new[] { 48, 50 }
        };
        Array.Fill(level.Pixels, -1);
        var groups = new[] { new[] { 30, 39, 40, 48 }, new[] { 32, 41, 42, 50 } };
        for (var color = 0; color < groups.Length; color++)
        {
            foreach (var cell in groups[color])
            {
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = 1;
            }
            level.PixelPoints[level.ArmoredPixels[color]]++;
            level.Counts[color] = groups[color].Length + 1;
            level.Lanes[color].Add((color, level.Counts[color]));
        }
        return level;
    }

    internal static PantryLevelCatalog.Level CreateSuperCavePractice()
    {
        const int size = 9;
        var level = new PantryLevelCatalog.Level(size, 3, true, 3);
        Array.Fill(level.Pixels, -1);
        var groups = new[]
        {
            new[] { 48, 49, 50, 58 },
            new[] { 39, 40, 41, 31 },
            new[] { 29, 30, 32 }
        };
        for (var color = 0; color < groups.Length; color++)
        {
            foreach (var cell in groups[color])
            {
                level.Pixels[cell] = color;
                level.PixelPoints[cell] = 1;
            }
            level.Counts[color] = groups[color].Length;
            level.Lanes[color].Add((color, groups[color].Length));
        }
        level.SuperCaves = new[] { new PantrySuperCaveLayout.Cave
        {
            Lock = 3, Batches = new[] { groups[1], groups[2] }
        }};
        return level;
    }

    internal static PantryLevelCatalog.Level CreateWormPractice()
    {
        const int size = 9;
        const int head = 4 * size + 4;
        var level = new PantryLevelCatalog.Level(size, 2, true, 2);
        Array.Fill(level.Pixels, -1);
        level.Pixels[head] = 0;
        level.PixelPoints[head] = 6;
        for (var y = 5; y <= 6; y++)
            for (var x = 4; x <= 5; x++)
            {
                var cell = y * size + x;
                level.Pixels[cell] = 1;
                level.PixelPoints[cell] = 1;
            }
        level.Counts[0] = 6;
        level.Counts[1] = 4;
        level.Lanes[0].Add((0, 6));
        level.Lanes[1].Add((1, 4));
        return level;
    }

    private static PantryLevelCatalog.Level CreateWrappedIntroduction()
    {
        var result = CreateCaveIntroduction();
        foreach (var column in result.Lanes) column.Clear();
        result.Lanes[0].Add((1, 4));
        result.Lanes[1].Add((0, 9));
        return result;
    }

    internal static PantryLevelCatalog.Level CreateFireIntroduction()
    {
        var result = new PantryLevelCatalog.Level(9, 2, true, 3);
        Array.Fill(result.Pixels, -1);
        for (var y = 2; y <= 4; y++)
            for (var x = 3; x <= 5; x++)
            {
                var cell = y * 9 + x;
                var wall = x != 4 || y != 3;
                var color = wall ? 1 : 0;
                var hp = wall ? (x == 4 && y == 4 ? 3 : 2) : 1;
                result.Pixels[cell] = color;
                result.PixelPoints[cell] = hp;
                result.Counts[color] += hp;
            }
        for (var y = 6; y <= 7; y++)
            for (var x = 1; x <= 2; x++)
            {
                result.Pixels[y * 9 + x] = 0;
                result.PixelPoints[y * 9 + x] = 1;
                result.Counts[0]++;
            }
        result.Lanes[0].Add((0, 5));
        result.Lanes[1].Add((1, 17));
        return result;
    }

    private static PantryLevelCatalog.Level CreateLakeIntroduction()
    {
        var result = new PantryLevelCatalog.Level(9, 2, true, 3);
        Array.Fill(result.Pixels, -1);
        foreach (var cell in new[] { 3 * 9 + 4, 4 * 9 + 4 })
        {
            result.Pixels[cell] = 0;
            result.PixelPoints[cell] = 1;
            result.Counts[0]++;
        }
        for (var y = 6; y <= 7; y++)
            for (var x = 5; x <= 6; x++)
            {
                result.Pixels[y * 9 + x] = 1;
                result.PixelPoints[y * 9 + x] = 1;
                result.Counts[1]++;
            }
        result.Lanes[0].Add((0, 2));
        result.Lanes[1].Add((1, 4));
        return result;
    }

    private static PantryLevelCatalog.Level CreateAutoIntroduction()
    {
        var result = CreateMergeIntroduction();
        foreach (var lane in result.Lanes) lane.Clear();
        result.Lanes[0].Add((0, 6));
        result.Lanes[0].Add((0, 9));
        result.Lanes[1].Add((1, 4));
        return result;
    }

    private static PantryLevelCatalog.Level CreateMergeIntroduction()
    {
        var result = new PantryLevelCatalog.Level(9, 2, true, 3);
        Array.Fill(result.Pixels, -1);
        for (var y = 2; y <= 4; y++)
            for (var x = 2; x <= 6; x++)
            {
                result.Pixels[y * 9 + x] = 0;
                result.PixelPoints[y * 9 + x] = 1;
                result.Counts[0]++;
            }
        for (var y = 6; y <= 7; y++)
            for (var x = 3; x <= 4; x++)
            {
                result.Pixels[y * 9 + x] = 1;
                result.PixelPoints[y * 9 + x] = 1;
                result.Counts[1]++;
            }
        result.Lanes[0].Add((0, 4));
        result.Lanes[1].Add((0, 5));
        result.Lanes[2].Add((0, 6));
        result.Lanes[1].Add((1, 4));
        return result;
    }

    private static PantryLevelCatalog.Level CreateCaveIntroduction()
    {
        var result = new PantryLevelCatalog.Level(9, 2, true, 3);
        Array.Fill(result.Pixels, -1);
        for (var y = 2; y <= 4; y++)
            for (var x = 2; x <= 4; x++)
            {
                result.Pixels[y * 9 + x] = 0;
                result.PixelPoints[y * 9 + x] = 1;
                result.Counts[0]++;
            }
        for (var y = 6; y <= 7; y++)
            for (var x = 5; x <= 6; x++)
            {
                result.Pixels[y * 9 + x] = 1;
                result.PixelPoints[y * 9 + x] = 1;
                result.Counts[1]++;
            }
        result.Lanes[0].Add((0, 9));
        result.Lanes[1].Add((1, 4));
        return result;
    }

    private static PantryLevelCatalog.Level AddBigPixels(int number, PantryReferenceStats.Profile profile,
        PantryLevelCatalog.Level source)
    {
        if (bigPixels == null)
        {
            var asset = Resources.Load<TextAsset>("PantryBigPixels");
            if (asset == null) throw new InvalidOperationException("Big pixel data is missing.");
            bigPixels = asset.text.Replace("\r", "").Split('\n');
        }
        var row = bigPixels[number - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != number)
            throw new InvalidDataException("Invalid big pixel data for level " + number);
        var entries = row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (entries.Length == 0) return source;
        var specs = new List<(int Color, int Hp, int Width, int Height)>();
        var additional = 0;
        var maxDimension = 0;
        foreach (var entry in entries)
        {
            var values = entry.Split(':');
            if (values.Length != 4) throw new InvalidDataException("Invalid big pixel in level " + number);
            var sourceColor = int.Parse(values[0]);
            var color = Array.FindIndex(profile.Colors, item => item.SourceColor == sourceColor);
            var hp = int.Parse(values[1]);
            var width = int.Parse(values[2]);
            var height = int.Parse(values[3]);
            if (color < 0 || hp < 1 || width < 1 || height < 1)
                throw new InvalidDataException("Invalid big pixel properties in level " + number);
            specs.Add((color, hp, width, height));
            additional += width * height - 1;
            maxDimension = Math.Max(maxDimension, Math.Max(width, height));
        }
        var size = Math.Max(source.Size, Math.Max(maxDimension + 4,
            (int)Math.Ceiling(Math.Sqrt((profile.Cells + additional) / 0.60)) + 4));
        var result = new PantryLevelCatalog.Level(size, source.Counts.Length, true, source.Lanes.Length)
        {
            PixelOwners = new int[size * size], BigWidths = new int[size * size], BigHeights = new int[size * size]
        };
        Array.Fill(result.Pixels, -1);
        Array.Fill(result.PixelOwners, -1);
        Array.Copy(source.Counts, result.Counts, source.Counts.Length);
        for (var lane = 0; lane < source.Lanes.Length; lane++) result.Lanes[lane].AddRange(source.Lanes[lane]);
        var offset = (size - source.Size) / 2;
        for (var y = 0; y < source.Size; y++)
            for (var x = 0; x < source.Size; x++)
            {
                var old = y * source.Size + x;
                var cell = (y + offset) * size + x + offset;
                result.Pixels[cell] = source.Pixels[old];
                result.PixelPoints[cell] = source.PixelPoints[old];
            }
        // Place larger rectangles first to avoid trapping a later group in fragmented space.
        specs.Sort((a, b) => (b.Width * b.Height).CompareTo(a.Width * a.Height));
        foreach (var spec in specs)
        {
            var best = -1;
            var bestScore = int.MinValue;
            for (var y = 1; y + spec.Height < size; y++)
                for (var x = 1; x + spec.Width < size; x++)
                {
                    var score = 0;
                    var valid = true;
                    for (var dy = 0; dy < spec.Height && valid; dy++)
                        for (var dx = 0; dx < spec.Width; dx++)
                        {
                            var c = (y + dy) * size + x + dx;
                            if (result.PixelOwners[c] >= 0) { valid = false; break; }
                            score += result.Pixels[c] == spec.Color ? 5 : result.Pixels[c] >= 0 ? 1 : 0;
                        }
                    if (valid && score > bestScore) { bestScore = score; best = y * size + x; }
                }
            if (best < 0) throw new InvalidDataException("Cannot fit big pixel in level " + number);
            var chosen = -1;
            var distance = int.MaxValue;
            for (var cell = 0; cell < result.Pixels.Length; cell++)
            {
                if (result.Pixels[cell] != spec.Color || result.PixelOwners[cell] >= 0) continue;
                var d = Math.Abs(cell % size - best % size) + Math.Abs(cell / size - best / size);
                if (d < distance) { distance = d; chosen = cell; }
            }
            if (chosen < 0) throw new InvalidDataException("Missing big pixel color in level " + number);
            result.Pixels[chosen] = -1;
            result.PixelPoints[chosen] = 0;
            var displaced = new List<(int Color, int Cell)>();
            for (var dy = 0; dy < spec.Height; dy++)
                for (var dx = 0; dx < spec.Width; dx++)
                {
                    var cell = best + dy * size + dx;
                    if (result.Pixels[cell] >= 0) displaced.Add((result.Pixels[cell], cell));
                    result.Pixels[cell] = spec.Color;
                    result.PixelPoints[cell] = 0;
                    result.PixelOwners[cell] = best;
                }
            result.PixelPoints[best] = spec.Hp;
            result.BigWidths[best] = spec.Width;
            result.BigHeights[best] = spec.Height;
            foreach (var item in displaced)
            {
                var dest = -1;
                var nearest = int.MaxValue;
                for (var cell = 0; cell < result.Pixels.Length; cell++)
                {
                    if (result.Pixels[cell] >= 0 || result.PixelOwners[cell] >= 0) continue;
                    var d = Math.Abs(cell % size - item.Cell % size) + Math.Abs(cell / size - item.Cell / size);
                    if (d < nearest) { nearest = d; dest = cell; }
                }
                if (dest < 0) throw new InvalidDataException("No space for displaced pixel in level " + number);
                result.Pixels[dest] = item.Color;
                result.PixelPoints[dest] = 1;
            }
        }
        // The extracted profile already includes the full HP of each big pixel.
        // Restore the remaining HP to the other logical cells without changing ammunition totals.
        for (var color = 0; color < profile.Colors.Length; color++)
        {
            var hp = profile.Colors[color].Points;
            var normals = new List<int>();
            for (var cell = 0; cell < result.Pixels.Length; cell++)
                if (result.Pixels[cell] == color && result.PixelOwners[cell] == cell)
                    hp -= result.PixelPoints[cell];
                else if (result.Pixels[cell] == color && result.PixelOwners[cell] < 0)
                    normals.Add(cell);
            if (hp < normals.Count || (normals.Count == 0 && hp != 0))
                throw new InvalidDataException("Big pixel HP mismatch in level " + number);
            for (var i = 0; i < normals.Count; i++)
                result.PixelPoints[normals[i]] = hp / normals.Count + (i < hp % normals.Count ? 1 : 0);
        }
        return result;
    }

    private static void LoadSkyData()
    {
        if (skyArt != null)
            return;
        var art = Resources.Load<TextAsset>("PantrySkyArt");
        var queues = Resources.Load<TextAsset>("PantrySkyQueues");
        var colors = Resources.Load<TextAsset>("PantrySkyColors");
        if (art == null || queues == null || colors == null)
            throw new InvalidOperationException("Sky campaign artwork is missing.");
        var artRows = art.text.Replace("\r", "").TrimEnd('\n').Split('\n');
        var queueRows = queues.text.Replace("\r", "").TrimEnd('\n').Split('\n');
        var colorRows = colors.text.Replace("\r", "").TrimEnd('\n').Split('\n');
        if (artRows.Length != 10 || queueRows.Length != 10 || colorRows.Length != 10)
            throw new InvalidDataException("Expected ten sky artwork levels.");
        var palettes = new Color[10][];
        for (var i = 0; i < 10; i++)
        {
            var entries = colorRows[i].Split('|');
            if (entries.Length != 2 || !int.TryParse(entries[0], out var id) || id != i + 1)
                throw new InvalidDataException("Invalid sky palette for level " + (i + 1));
            var values = entries[1].Split(',');
            palettes[i] = new Color[values.Length];
            for (var color = 0; color < values.Length; color++)
                if (!ColorUtility.TryParseHtmlString("#" + values[color], out palettes[i][color]))
                    throw new InvalidDataException("Invalid sky palette color for level " + (i + 1));
        }
        skyColors = palettes;
        skyQueues = queueRows;
        skyArt = artRows;
    }

    internal static Color SkyColor(int level, int color)
    {
        LoadSkyData();
        return skyColors[level - 1][color];
    }

    private static PantryLevelCatalog.Level CreateSkyLevel(int number, PantryReferenceStats.Profile profile)
    {
        LoadSkyData();
        var art = skyArt[number - 1].Split('|');
        var queue = skyQueues[number - 1].Split('|');
        if (art.Length != 3 || queue.Length != 2 || !int.TryParse(art[0], out var id) || id != number ||
            !int.TryParse(queue[0], out var queueId) || queueId != number ||
            !int.TryParse(art[1], out var size) || size < 1 || art[2].Length != size * size)
            throw new InvalidDataException("Invalid sky level " + number);
        var palette = skyColors[number - 1];
        var result = new PantryLevelCatalog.Level(size, palette.Length, true, ColumnCount(number));
        for (var cell = 0; cell < result.Pixels.Length; cell++)
        {
            var symbol = art[2][cell];
            var color = symbol == '.' ? -1 : "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ".IndexOf(symbol);
            if (color < -1 || color >= palette.Length || (symbol != '.' && color < 0))
                throw new InvalidDataException("Invalid sky pixel in level " + number);
            result.Pixels[cell] = color;
            if (color >= 0)
            {
                result.PixelPoints[cell] = 1;
                result.Counts[color]++;
            }
        }
        var totals = new int[palette.Length];
        var entries = queue[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        var colorCount = 0;
        var cellCount = 0;
        foreach (var count in result.Counts)
        {
            if (count > 0)
                colorCount++;
            cellCount += count;
        }
        if (colorCount != profile.MapColors || cellCount != profile.Cells || entries.Length != profile.BlockCount)
            throw new InvalidDataException("Sky level size and queue budget mismatch in level " + number);
        for (var i = 0; i < entries.Length; i++)
        {
            var values = entries[i].Split(':');
            if (values.Length != 2 || !int.TryParse(values[0], out var color) || color < 0 || color >= totals.Length ||
                !int.TryParse(values[1], out var amount) || amount <= 0)
                throw new InvalidDataException("Invalid aircraft in sky level " + number);
            result.Lanes[i % result.Lanes.Length].Add((color, amount));
            totals[color] += amount;
        }
        for (var color = 0; color < totals.Length; color++)
        {
            if (totals[color] != result.Counts[color] ||
                (profile.Colors[color].Cells != result.Counts[color] ||
                    profile.Colors[color].Supply != totals[color]))
                throw new InvalidDataException("Sky artwork and ammunition mismatch in level " + number);
        }
        return result;
    }

    private static bool[] CreateOpeningShape(int size, int cells, int lobes, double phase, double stretch)
    {
        var indexes = new List<int>();
        var scores = new double[size * size];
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
