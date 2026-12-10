using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Large space illustrations carry their own logical cells and HP. Their native
// aircraft inventories remain exact even when fewer, larger tiles form the art.
internal static class PantryFullFrameLevels
{
    [Serializable] internal sealed class AircraftMetadata
    {
        public bool hidden;
        public int frozen;
        public int link;
        public int pipe;
        public int order;
    }
    [Serializable] internal sealed class LaneMetadata { public AircraftMetadata[] planes; }
    [Serializable] internal sealed class HammerMetadata { public int lane; public int row; }
    [Serializable] internal sealed class HiddenPixelMetadata { public int color; public int count; }
    [Serializable] internal sealed class NativeMetadata
    {
        public LaneMetadata[] lanes;
        public HammerMetadata[] hammers;
        public HiddenPixelMetadata[] hiddenPixels;
    }
    private sealed class Scene
    {
        internal int Size;
        internal int[] Pixels;
        internal int[] Points;
        internal bool Transparent;
        internal Color32[] Palette;
        internal PantryReferenceStats.Profile Profile;
        internal (int Color, int Capacity)[][] Queues;
        internal NativeMetadata Native;
    }
    private static Dictionary<int, Scene> scenes;
    private static Scene Get(int number)
    {
        if (scenes == null)
        {
            var asset = Resources.Load<TextAsset>("PantryFullFrameLevels");
            if (asset == null) throw new InvalidDataException("Missing space illustration data.");
            var loaded = new Dictionary<int, Scene>();
            foreach (var line in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = line.Split('|');
                if (fields.Length != 8 || string.IsNullOrEmpty(fields[5]) || string.IsNullOrEmpty(fields[6]))
                    throw new InvalidDataException("Space missions require their native aircraft, mechanic metadata and target HP.");
                int level = int.Parse(fields[0]), size = int.Parse(fields[1]);
                var ids = Array.ConvertAll(fields[2].Split(','), int.Parse);
                var palette = Array.ConvertAll(fields[3].Split(','), hex =>
                {
                    if (!ColorUtility.TryParseHtmlString("#" + hex, out var color)) throw new InvalidDataException("Invalid illustration palette.");
                    return (Color32)color;
                });
                var pixels = Array.ConvertAll(Convert.FromBase64String(fields[4]), value => value == 255 ? -1 : (int)value);
                var encodedPoints = Convert.FromBase64String(fields[7]);
                if (pixels.Length != size * size || encodedPoints.Length != pixels.Length * 2 || palette.Length != ids.Length)
                    throw new InvalidDataException("Invalid illustration grid or HP data.");
                var pixelPoints = new int[pixels.Length];
                var counts = new int[ids.Length];
                var points = new int[ids.Length];
                bool transparent = false;
                for (int cell = 0; cell < pixels.Length; cell++)
                {
                    int color = pixels[cell], hp = encodedPoints[cell * 2] | encodedPoints[cell * 2 + 1] << 8;
                    pixelPoints[cell] = hp;
                    if (color < 0)
                    {
                        if (hp != 0) throw new InvalidDataException("Empty illustration cells cannot contain HP.");
                        transparent = true;
                        continue;
                    }
                    if (color >= ids.Length || hp < 1) throw new InvalidDataException("Invalid illustration target.");
                    counts[color]++;
                    points[color] += hp;
                }
                (int Color, int Capacity)[][] queues = Array.ConvertAll(fields[5].Split(';'), lane =>
                    Array.ConvertAll(lane.Split(','), entry =>
                    {
                        var pair = entry.Split(':');
                        int color = int.Parse(pair[0]), capacity = int.Parse(pair[1]);
                        if (color < 0 || color >= ids.Length || capacity < 1)
                            throw new InvalidDataException("Invalid native illustration aircraft.");
                        return (color, capacity);
                    }));
                var colors = new PantryReferenceStats.ColorStats[ids.Length];
                for (int c = 0; c < ids.Length; c++)
                {
                    var blocks = new List<int>();
                    foreach (var lane in queues)
                        foreach (var aircraft in lane)
                            if (aircraft.Color == c) blocks.Add(aircraft.Capacity);
                    colors[c] = new PantryReferenceStats.ColorStats(ids[c], counts[c], points[c], blocks.ToArray());
                    if (colors[c].Supply != points[c])
                        throw new InvalidDataException("Native aircraft do not match their illustration's color HP.");
                }
                var native = JsonUtility.FromJson<NativeMetadata>(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(fields[6])));
                if (native == null || native.lanes == null || native.lanes.Length != queues.Length)
                    throw new InvalidDataException("Native aircraft metadata does not match its columns.");
                var members = new Dictionary<int, int>();
                for (int lane = 0; lane < queues.Length; lane++)
                {
                    if (native.lanes[lane]?.planes == null || native.lanes[lane].planes.Length != queues[lane].Length)
                        throw new InvalidDataException("Native aircraft metadata does not match its row count.");
                    foreach (var plane in native.lanes[lane].planes)
                    {
                        if (plane == null || plane.frozen < 0 || plane.link < 0 || plane.pipe < 0 || plane.order < 0)
                            throw new InvalidDataException("Invalid native aircraft metadata.");
                        if (plane.link > 0) members[plane.link] = members.TryGetValue(plane.link, out int count) ? count + 1 : 1;
                    }
                }
                foreach (var member in members)
                    if (member.Value != 2) throw new InvalidDataException("Native LINK must contain exactly two aircraft.");
                loaded.Add(level, new Scene { Size = size, Pixels = pixels, Points = pixelPoints, Transparent = transparent,
                    Palette = palette, Profile = new PantryReferenceStats.Profile(colors), Queues = queues, Native = native });
            }
            scenes = loaded;
        }
        return scenes[number];
    }
    internal static PantryReferenceStats.Profile Profile(int number) => Get(number).Profile;
    internal static bool HasNativeMechanics(int number) => PantryCampaignBoard.IsFullFrame(number) && Get(number).Native != null;
    internal static bool HasTransparency(int number) => PantryCampaignBoard.IsFullFrame(number) && Get(number).Transparent;
    internal static NativeMetadata Metadata(int number) => Get(number).Native;
    internal static PantryLevelCatalog.Level Create(int number, int columns)
    {
        var scene = Get(number);
        var level = new PantryLevelCatalog.Level(scene.Size, scene.Palette.Length, true, columns)
        {
            ArtworkPalette = (Color32[])scene.Palette.Clone(),
            ArtworkOutlineColor = Array.FindIndex(scene.Palette, PantryPigments.IsOutlineInk)
        };
        Array.Copy(scene.Pixels, level.Pixels, scene.Pixels.Length);
        Array.Copy(scene.Points, level.PixelPoints, scene.Points.Length);
        for (int c = 0; c < scene.Profile.Colors.Length; c++) level.Counts[c] = scene.Profile.Colors[c].Points;
        if (scene.Queues.Length != columns) throw new InvalidDataException("Native aircraft column count changed.");
        for (int lane = 0; lane < columns; lane++) level.Lanes[lane].AddRange(scene.Queues[lane]);
        return level;
    }
}
