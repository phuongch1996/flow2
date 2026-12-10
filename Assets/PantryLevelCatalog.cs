using System;
using System.Collections.Generic;

internal static class PantryLevelCatalog
{
    // The densest board from the previous catalog remains the basic-rules level.
    private const int BaseLevelSeed = 1524;
    public const int PracticeCount = 33;
    public const int CampaignCount = 2000;
    internal const int CandidateCount = 2050;
    public const int ColorCount = 10;
    public const int BlockRows = 3;
    public const int BlockColumns = 4;
    public const int MaxBlockCapacity = 40;

    internal sealed class Level
    {
        public readonly int Size;
        public readonly int[] Pixels;
        public readonly int[] Counts;
        public readonly int[] PixelPoints;
        public UnityEngine.Color32[] ArtworkPalette;
        public int ArtworkOutlineColor = -1;
        public int[] PixelOwners;
        public int[] BigWidths;
        public int[] BigHeights;
        public PantrySuperCaveLayout.Cave[] SuperCaves;
        public PantryPixelCrateLayout.Crate[] PixelCrates;
        public PantryBoxCollectorLayout.Collector[] BoxCollectors;
        public int[] ArmoredPixels;
        public int[] ConveyorLanes;
        public (int Code, int[] Switches, int[] Covered)[] ColorGates;
        public int[] BombPixels;
        public (int First, int Second)[] SymmetricPairs;
        public (int Anchor, int[] Guards)? Fortress;
        public readonly List<(int Color, int Capacity)>[] Lanes;

        public Level(int size, int colors = ColorCount, bool weightedPixels = false, int columns = BlockColumns)
        {
            Size = size;
            Pixels = new int[size * size];
            Counts = new int[colors];
            if (weightedPixels)
                PixelPoints = new int[Pixels.Length];
            Lanes = new List<(int, int)>[columns];
            for (var lane = 0; lane < Lanes.Length; lane++)
                Lanes[lane] = new List<(int, int)>();
        }
    }

    public static Level Create(int number) => number == 1 ? CreateCandidate(BaseLevelSeed, PantrySpaceArt.ForLevel(number, practice: true)) : CreateLesson(number);

    public static Level CreateCampaign(int number, int part)
    {
        return CreateLesson(number * 23 + part, true);
    }

    public static int LessonCenter(int column) => (4 + column / 2 * 8) * 17 + 4 + column % 2 * 8;

    private static Level CreateLesson(int number, bool varied = false)
    {
        var level = new Level(17);
        var random = new Random(number * 7907 + 9173);
        for (var cell = 0; cell < level.Pixels.Length; cell++)
            level.Pixels[cell] = -1;
        for (var column = 0; column < BlockColumns; column++)
        {
            var color = (number + 3 * column) % ColorCount;
            var center = LessonCenter(column);
            var radius = 2 + (varied ? random.Next(2) : (number + column) % 2);
            var style = varied ? random.Next(4) : (number + column) % 3;
            var tilt = varied ? random.NextDouble() * 0.5 - 0.25 : 0;
            var width = radius + (varied ? random.NextDouble() * 0.85 : 0.35);
            var height = radius + (varied ? random.NextDouble() * 0.85 : 0.35);
            for (var y = -radius; y <= radius; y++)
            {
                for (var x = -radius; x <= radius; x++)
                {
                    if ((x < 0 || x > 1 || y < 0 || y > 1) &&
                        !Contains(style, (x + y * tilt) / width, y / height))
                        continue;
                    level.Pixels[center + y * level.Size + x] = color;
                    level.Counts[color]++;
                }
            }
            var first = (level.Counts[color] + 1) / 2;
            level.Lanes[column].Add((color, first));
            level.Lanes[column].Add((color, level.Counts[color] - first));
        }
        return level;
    }

    internal static Level CreateCandidate(int number, PantrySpaceArt art = null)
    {
        var random = new Random(number * 7907 + 9173);
        var size = 49 + 2 * random.Next(0, 9);
        var shape = new bool[size * size];
        var style = random.Next(7);
        var angle = random.NextDouble() * 6.283185307;
        var cosine = Math.Cos(angle);
        var sine = Math.Sin(angle);
        var tall = 0.82 + random.NextDouble() * 0.26;
        var wide = 0.78 + random.NextDouble() * 0.18;
        var cellCount = 0;
        for (var cell = 0; cell < shape.Length; cell++)
        {
            var x = (cell % size - size / 2) / (size * 0.46);
            var y = (cell / size - size / 2) / (size * 0.46);
            var u = (x * cosine - y * sine) / wide;
            var v = (x * sine + y * cosine) / tall;
            shape[cell] = Contains(style, u, v);
            if (shape[cell]) cellCount++;
        }
        if (art != null)
            shape = art.CreateSilhouette(cellCount, out size);
        var level = new Level(size);
        Array.Fill(level.Pixels, -1);

        // Peel the silhouette from its outside. This order gives every pixel an open path
        // by the time earlier groups are cleared, including shapes with enclosed holes.
        var order = GetPeelOrder(shape, size);
        var colors = new List<int>(ColorCount);
        for (var color = 0; color < ColorCount; color++)
            colors.Add(color);

        var groupCount = random.Next(7, ColorCount + 1);
        var groupColors = new int[groupCount];
        var laneOrder = new[] { 0, 1, 2, 3 };
        var laneRandom = new Random(number * 3571 + 43);
        for (var index = laneOrder.Length - 1; index > 0; index--)
        {
            var other = laneRandom.Next(index + 1);
            var lane = laneOrder[index];
            laneOrder[index] = laneOrder[other];
            laneOrder[other] = lane;
        }
        var next = 0;
        for (var group = 0; group < groupCount; group++)
        {
            var choice = random.Next(colors.Count);
            var color = colors[choice];
            colors.RemoveAt(choice);
            groupColors[group] = color;
            var groupsLeft = groupCount - group;
            var average = (order.Count - next) / groupsLeft;
            var count = groupsLeft == 1 ? order.Count - next :
                average + random.Next(-average / 4, average / 4 + 1);
            level.Counts[color] = count;
            for (var index = 0; index < count; index++)
                level.Pixels[order[next++]] = color;

            var blocks = (count + MaxBlockCapacity - 1) / MaxBlockCapacity;
            var columns = group == 0 ? BlockColumns - 1 : BlockColumns;
            for (var left = blocks; left > 0; left--)
            {
                var capacity = (count + left - 1) / left;
                var lane = laneOrder[(group + (blocks - left) % columns) % BlockColumns];
                level.Lanes[lane].Add((color, capacity));
                count -= capacity;
            }
        }

        // A column may preview one block from the next color before the current color
        // finishes. The four columns can therefore use at most four waiting bays.
        foreach (var lane in level.Lanes)
        {
            for (var group = 1; group < groupColors.Length; group++)
            {
                var after = lane.FindIndex(block => block.Color == groupColors[group]);
                if (after < 2 || lane[after - 1].Color != groupColors[group - 1] ||
                    lane[after - 2].Color != groupColors[group - 1])
                    continue;
                var upcoming = lane[after];
                lane.RemoveAt(after);
                lane.Insert(Math.Max(1, after - 2), upcoming);
            }
        }
        return level;
    }

    private static bool Contains(int style, double x, double y)
    {
        var circle = x * x + y * y;
        switch (style)
        {
            case 0: return circle <= 1;
            case 1: return Math.Pow(Math.Abs(x), 3) + Math.Pow(Math.Abs(y), 3) <= 1;
            case 2: return Math.Abs(x) + Math.Abs(y) <= 1.28;
            case 3: return circle <= 1 && (x - 0.43) * (x - 0.43) + y * y > 0.20;
            case 4: return circle <= 1 && circle >= 0.16;
            case 5:
                return (x - 0.27) * (x - 0.27) + y * y <= 0.57 ||
                    (x + 0.27) * (x + 0.27) + (y - 0.2) * (y - 0.2) <= 0.57;
            default:
                var radius = 0.9 + 0.12 * Math.Cos(5 * Math.Atan2(y, x));
                return circle <= radius * radius;
        }
    }

    internal static List<int> GetPeelOrder(bool[] shape, int size) => GetPeelOrder(shape, size, out _);

    internal static List<int> GetPeelOrder(bool[] shape, int size, out int outerLayerSize)
    {
        var seen = new bool[shape.Length];
        var outside = new Queue<int>();
        var frontier = new Queue<int>();
        var order = new List<int>();
        void Visit(int cell)
        {
            if (seen[cell])
                return;
            seen[cell] = true;
            if (shape[cell])
                frontier.Enqueue(cell);
            else
                outside.Enqueue(cell);
        }

        void Neighbors(int cell)
        {
            if (cell % size > 0) Visit(cell - 1);
            if (cell % size < size - 1) Visit(cell + 1);
            if (cell >= size) Visit(cell - size);
            if (cell < shape.Length - size) Visit(cell + size);
        }

        for (var index = 0; index < size; index++)
        {
            Visit(index);
            Visit(shape.Length - 1 - index);
            Visit(index * size);
            Visit(index * size + size - 1);
        }

        outerLayerSize = 0;
        while (outside.Count > 0 || frontier.Count > 0)
        {
            while (outside.Count > 0)
                Neighbors(outside.Dequeue());
            if (order.Count == 0)
                outerLayerSize = frontier.Count;
            if (frontier.Count == 0)
                continue;
            var pixel = frontier.Dequeue();
            order.Add(pixel);
            Neighbors(pixel);
        }
        return order;
    }
}
