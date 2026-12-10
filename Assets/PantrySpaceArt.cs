using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

internal sealed class PantrySpaceArt
{
    private const int Side = 64;
    private const int AtlasColumns = 16;
    private const int TilesPerPage = AtlasColumns * AtlasColumns;
    private static PantrySpaceArt[] catalog;
    internal readonly string Name;
    private static string activeAtlasName;
    private static Texture2D activeAtlas;
    private readonly Rect atlasUV;
    private readonly string atlasName;
    private readonly int area;
    private readonly string packedDistance;
    private readonly string originalDistance;
    internal int SourceArea => area;
    internal bool HasOriginalSilhouette => originalDistance != null;

    private PantrySpaceArt(string row, int index)
    {
        var fields = row.Split('|');
        if ((fields.Length != 3 && fields.Length != 4) || !int.TryParse(fields[1], out area) || area <= 0)
            throw new InvalidDataException("Invalid space artwork at index " + index);
        Name = fields[0];
        packedDistance = fields[2];
        originalDistance = fields.Length == 4 ? fields[3] : null;
        var page = index / TilesPerPage;
        atlasName = page == 0 ? "spaceAtlas" : "spaceAtlas" + page;
        const float tile = 1f / AtlasColumns;
        var slot = index % TilesPerPage;
        atlasUV = new Rect(slot % AtlasColumns * tile, 1f - (slot / AtlasColumns + 1) * tile, tile, tile);
    }

    internal static PantrySpaceArt ForLevel(int level, bool practice = false)
    {
        var limit = practice ? PantryLevelCatalog.PracticeCount : PantryLevelCatalog.CampaignCount;
        if (level < 1 || level > limit) throw new ArgumentOutOfRangeException(nameof(level));
        if (catalog == null)
        {
            var asset = Resources.Load<TextAsset>("PantrySpaceMasks");
            if (asset == null) throw new InvalidDataException("Space artwork is missing.");
            var rows = asset.text.TrimEnd().Split('\n');
            if (rows.Length != PantryLevelCatalog.CampaignCount + PantryLevelCatalog.PracticeCount)
                throw new InvalidDataException("Space art catalog does not match the playable levels.");
            var loaded = new PantrySpaceArt[rows.Length];
            for (int i = 0; i < loaded.Length; i++) loaded[i] = new PantrySpaceArt(rows[i], i);
            catalog = loaded;
        }
        return catalog[(practice ? PantryLevelCatalog.CampaignCount : 0) + level - 1];
    }

    internal void Draw(Rect bounds, Color tint)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (activeAtlasName != atlasName)
        {
            if (activeAtlas != null) Resources.UnloadAsset(activeAtlas);
            activeAtlas = Resources.Load<Texture2D>("PantryUI/" + atlasName);
            activeAtlasName = atlasName;
        }
        if (activeAtlas == null) return;
        var previous = GUI.color;
        GUI.color = tint;
        GUI.DrawTextureWithTexCoords(bounds, activeAtlas, atlasUV);
        GUI.color = previous;
    }

    internal bool[] CreateSilhouette(int budget, out int size)
    {
        var original = originalDistance == null ? null : CreateShape(budget, out _, originalDistance, null);
        return CreateShape(budget, out size, packedDistance, original);
    }

    internal bool[] CreateOriginalSilhouette(int budget, out int size) =>
        CreateShape(budget, out size, originalDistance ?? packedDistance, null);

    private bool[] CreateShape(int budget, out int size, string packed, bool[] original)
    {
        var distance = new byte[Side * Side];
        using (var source = new MemoryStream(Convert.FromBase64String(packed)))
        using (var inflater = new DeflateStream(source, CompressionMode.Decompress))
        {
            var offset = 0;
            while (offset < distance.Length)
            {
                var read = inflater.Read(distance, offset, distance.Length - offset);
                if (read == 0) throw new InvalidDataException("Incomplete silhouette for " + Name);
                offset += read;
            }
        }
        var scale = Math.Sqrt((double)budget / area);
        size = (int)Math.Ceiling(Side * scale) + 4;
        var ranked = new int[(size - 2) * (size - 2)];
        var scores = new float[size * size];
        int minX = 1, minY = 1, maxX = size - 2, maxY = size - 2;
        var pins = new bool[size * size];
        if (original != null)
        {
            minX = minY = size; maxX = maxY = -1;
            for (int i = 0; i < original.Length; i++)
                if (original[i])
                {
                    minX = Math.Min(minX, i % size); maxX = Math.Max(maxX, i % size);
                    minY = Math.Min(minY, i / size); maxY = Math.Max(maxY, i / size);
                }
            // Preserve one occupied cell on each original extent. Decorative
            // pixels trade with the interior, keeping the same crop and tile size.
            foreach (int edge in new[] { minX, maxX })
                for (int y = minY; y <= maxY; y++)
                    if (original[y * size + edge]) { pins[y * size + edge] = true; break; }
            foreach (int edge in new[] { minY, maxY })
                for (int x = minX; x <= maxX; x++)
                    if (original[edge * size + x]) { pins[edge * size + x] = true; break; }
        }
        var next = 0;
        for (var y = 1; y < size - 1; y++)
        for (var x = 1; x < size - 1; x++)
        {
            var cell = y * size + x;
            float sourceX = (float)((x + .5 - size * .5) / scale + (Side - 1) * .5);
            float sourceY = (float)((y + .5 - size * .5) / scale + (Side - 1) * .5);
            var u = Mathf.Clamp(sourceX, 0, Side - 1);
            var v = Mathf.Clamp(sourceY, 0, Side - 1);
            int left = (int)u, top = (int)v, right = Math.Min(left + 1, Side - 1), bottom = Math.Min(top + 1, Side - 1);
            var contour = Mathf.Lerp(Mathf.Lerp(distance[top * Side + left], distance[top * Side + right], u-left),
                Mathf.Lerp(distance[bottom * Side + left], distance[bottom * Side + right], u-left), v-top);
            // The field crosses 128 halfway between solid and empty pixel centers.
            // Intersect it with the canvas so marks touching its edge do not extend into padding.
            float canvasDistance = Mathf.Max(Mathf.Abs(sourceX - (Side - 1) * .5f),
                Mathf.Abs(sourceY - (Side - 1) * .5f)) - Side * .5f;
            scores[cell] = pins[cell] ? float.MinValue :
                x < minX || x > maxX || y < minY || y > maxY ? float.MaxValue :
                Mathf.Max(contour, 128f + 2f * canvasDistance);
            ranked[next++] = cell;
        }
        Array.Sort(ranked, (a,b) => scores[a] == scores[b] ? a.CompareTo(b) : scores[a].CompareTo(scores[b]));
        var shape = new bool[size * size];
        for (var i = 0; i < budget; i++) shape[ranked[i]] = true;
        return shape;
    }
}
