using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Dictionary<string, Texture2D> mechanicArt = new();
    private readonly Dictionary<(string, Color32), Texture2D> coloredMechanicArt = new();
    private readonly Dictionary<Color32, Color32[]> pixelSpriteColors = new();

    private void ReleaseMechanicColors()
    {
        foreach (var texture in coloredMechanicArt.Values)
            Destroy(texture);
        coloredMechanicArt.Clear();
        pixelSpriteColors.Clear();
    }

    private static Texture2D MechanicTexture(string name)
    {
        if (!mechanicArt.TryGetValue(name, out var texture))
        {
            texture = Resources.Load<Texture2D>("PantryMechanicArt/" + name);
            mechanicArt.Add(name, texture);
        }
        return texture;
    }

    private Texture2D MechanicTexture(string name, Color tint)
    {
        var source = MechanicTexture(name);
        if (source == null || !source.isReadable) return source;
        var key = (name, (Color32)tint);
        if (coloredMechanicArt.TryGetValue(key, out var texture)) return texture;

        var sourceHue = name switch
        {
            "4" or "17" => .60f,
            "19" or "30" => 0f,
            "23" or "23.1" or "23.2" => .24f,
            "29" or "29.1" => .78f,
            "33.1" => .075f,
            _ => .14f
        };
        var pixels = source.GetPixels32();
        RecolorArtworkPixels(pixels, tint, sourceHue);
        texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        coloredMechanicArt.Add(key, texture);
        return texture;
    }

    private static void RecolorArtworkPixels(Color32[] pixels, Color tint, float sourceHue, float hueRange = .077f)
    {
        // Preserve contrasting details such as the switch, lock, rockets and shield.
        Color.RGBToHSV(tint, out var hue, out var saturation, out var brightness);
        for (var i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].a == 0) continue;
            Color.RGBToHSV(pixels[i], out var h, out var s, out var v);
            var delta = Mathf.Repeat(h - sourceHue + .5f, 1f) - .5f;
            if (Mathf.Abs(delta) > hueRange || s < .12f) continue;
            var color = Color.HSVToRGB(Mathf.Repeat(hue + delta * .25f, 1f), s * saturation,
                v * Mathf.Lerp(brightness, 1f, (1f - s) * .38f));
            color.a = pixels[i].a / 255f;
            pixels[i] = color;
        }
    }

    private Color32[] GetPixelSprite(Color32 color)
    {
        if (pixelSpriteColors.TryGetValue(color, out var pixels)) return pixels;
        var sprite = MechanicTexture("pixel");
        if (sprite != null && sprite.isReadable && sprite.width == TileTexels && sprite.height == TileTexels)
        {
            pixels = sprite.GetPixels32();
            RecolorArtworkPixels(pixels, color, .14f);
        }
        pixelSpriteColors.Add(color, pixels);
        return pixels;
    }

    private static Color32 StampPixelColor(Color32[] source, int x, int y, Vector2 lighting,
        Color32 face, BrickNeighbors neighbors)
    {
        if (source == null) return ShadeBrick(face, lighting);
        var join = Mathf.Max(
            (neighbors & BrickNeighbors.Left) != 0 ? JoinedBrickEdge(x) : 0f,
            (neighbors & BrickNeighbors.Right) != 0 ? JoinedBrickEdge(TileTexels - 1 - x) : 0f);
        join = Mathf.Max(join,
            (neighbors & BrickNeighbors.Below) != 0 ? JoinedBrickEdge(y) : 0f,
            (neighbors & BrickNeighbors.Above) != 0 ? JoinedBrickEdge(TileTexels - 1 - y) : 0f);
        const float spriteFrontHeight = 5f / TileTexels;
        var v = (y + .5f) / TileTexels;
        var sampleV = (neighbors & BrickNeighbors.Below) != 0
            ? Mathf.Lerp(spriteFrontHeight, 1f, v)
            : v <= ExposedBrickFrontHeight
                ? Mathf.Lerp(0f, spriteFrontHeight, v / ExposedBrickFrontHeight)
                : Mathf.Lerp(spriteFrontHeight, 1f, Mathf.InverseLerp(ExposedBrickFrontHeight, 1f, v));
        var sampleY = Mathf.Clamp(sampleV * TileTexels - .5f, 0f, TileTexels - 1);
        var lower = Mathf.FloorToInt(sampleY);
        var upper = Mathf.Min(lower + 1, TileTexels - 1);
        var pixel = Color32.Lerp(source[lower * TileTexels + x], source[upper * TileTexels + x], sampleY - lower);
        return Color32.Lerp(pixel, ShadeBrick(face, lighting), join);
    }

    private bool PaintMechanic(Rect bounds, string name, Color? tint = null, bool fit = false, bool shadow = false)
    {
        if (Event.current.type != EventType.Repaint || name == null) return false;
        var texture = tint.HasValue ? MechanicTexture(name, tint.Value) : MechanicTexture(name);
        if (texture == null) return false;
        var scale = fit ? ScaleMode.ScaleToFit : ScaleMode.StretchToFill;
        if (shadow) DrawArtShadow(bounds, texture, scale);
        GUI.DrawTexture(bounds, texture, scale, true);
        return true;
    }

    private void DrawPendingAircraft(Rect bounds, AntBlock block, int lane, int row)
    {
        var color = BlockColor(block.Color);
        var hasSwitch = block.HasSwitch || block.Rule == BlockRule.Switch;
        var switchOpen = block.HasSwitch ? block.SwitchOpen : lessonUnlocked;
        var name = block.LockCount > 0 || (block.Rule == BlockRule.Locked && !lessonUnlocked) ? "4.1"
            : block.FrozenRemaining > 0 || (block.Rule == BlockRule.Frozen && frozenPicks > 0) ? "5"
            : block.Rule == BlockRule.Hidden && row > 0 ? "1"
            : block.InPipe || block.Rule == BlockRule.Pipe ? (row == 0 ? "6.1" : "6")
            : hasSwitch ? (switchOpen ? "9" : "9.1")
            : AircraftMechanicSprite(block.Rule);
        if (!PaintMechanic(bounds, name, color, fit: true, shadow: true))
            DrawAircraft(bounds, color, shadow: true);
        if (block.Rule == BlockRule.Curse || (block.Rule == BlockRule.Cursed && !lessonUnlocked) ||
            IsCursedByAdjacentSource(lane, row))
            PaintMechanic(bounds, "11", fit: true);
        if (block.Rule == BlockRule.Merge)
        {
            var ready = row == 0 && CanMergeGroup(lane, row);
            var width = Mathf.Min(bounds.height, bounds.width);
            var left = new Rect(bounds.center.x - width * .39f, bounds.y + bounds.height * .75f, width * .24f, width * .11f);
            var right = new Rect(bounds.center.x + width * .15f, left.y, left.width, left.height);
            PaintMechanic(left, ready ? "15.3" : "15.1");
            PaintMechanic(right, ready ? "15.4" : "15.2");
        }
    }

    private static string AircraftMechanicSprite(BlockRule rule) => rule switch
    {
        BlockRule.Archer => "16",
        BlockRule.Auto => "17",
        BlockRule.Fire => "19",
        BlockRule.Wrapped => "20",
        BlockRule.Piercing => "32",
        BlockRule.Merge => "15",
        _ => null
    };

    private void DrawLaneConnections(float rowHeight)
    {
        if (Event.current.type != EventType.Repaint) return;
        for (var lane = 0; lane < pending.Length; lane++)
        for (var row = 0; row < Mathf.Min(pending[lane].Count, MaxVisibleLaneRows); row++)
        {
            var block = pending[lane][row];
            if (block.LinkGroup == 0 && block.SwapGroup == 0 && block.Rule != BlockRule.Linked) continue;
            var from = PendingAircraftBounds(lane, row, rowHeight).center;
            for (var other = lane + 1; other < pending.Length; other++)
            for (var index = 0; index < Mathf.Min(pending[other].Count, MaxVisibleLaneRows); index++)
            {
                var partner = pending[other][index];
                var linked = block.LinkGroup != 0 && block.LinkGroup == partner.LinkGroup ||
                    block.Rule == BlockRule.Linked && partner.Rule == BlockRule.Linked && block.LinkGroup == 0;
                var swaps = block.SwapGroup != 0 && block.SwapGroup == partner.SwapGroup;
                if (!linked && !swaps) continue;
                var to = PendingAircraftBounds(other, index, rowHeight).center;
                var middle = (from + to) * .5f;
                if (linked)
                {
                    var previous = GUI.matrix;
                    var delta = to - from;
                    GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, middle);
                    PaintMechanic(new Rect(middle.x - delta.magnitude / 2, middle.y + rowHeight * .12f,
                        delta.magnitude, rowHeight * .15f), "2");
                    GUI.matrix = previous;
                }
                else
                    PaintMechanic(new Rect(middle.x - 8, middle.y - 8, 16, 16), "8");
            }
        }
    }
}
