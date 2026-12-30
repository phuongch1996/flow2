using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Dictionary<string, Texture2D> mechanicArt = new();
    private readonly Dictionary<(string, Color32), Texture2D> coloredMechanicArt = new();

    private void ReleaseMechanicColors()
    {
        foreach (var texture in coloredMechanicArt.Values)
            Destroy(texture);
        coloredMechanicArt.Clear();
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
        if (name == "2")
        {
            // Replace both baked-in hues while retaining the link's shading and silhouette.
            for (int i = 0; i < pixels.Length; i++)
            {
                var pixel = pixels[i];
                Color.RGBToHSV(pixel, out _, out var saturation, out var brightness);
                Color32 colored = Color.Lerp(tint, Color.white, (1f - saturation) * .55f) * brightness;
                colored.a = pixel.a;
                pixels[i] = colored;
            }
        }
        else RecolorArtworkPixels(pixels, tint, sourceHue);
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
            : null;
        if (!PaintMechanic(bounds, name, color, fit: true, shadow: true))
            DrawRuleAircraft(bounds, color, aircraftByColor[block.Color], block.Rule, true);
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

    private void DrawRuleAircraft(Rect bounds, Color color, int design, BlockRule rule, bool shadow)
    {
        var sprite = AircraftMechanicSprite(rule);
        if (design == 0 && PaintMechanic(bounds, sprite, color, fit: true, shadow: shadow))
            return;
        DrawAircraft(bounds, color, design, shadow);
        if (sprite != null)
        {
            var size = Mathf.Min(bounds.width, bounds.height) * .42f;
            PaintMechanic(new Rect(bounds.xMax - size, bounds.y, size, size), sprite, color, fit: true);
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

    private bool LinkMechanicActive => IsReferenceBoard ? HasRule("LinkedBoxes") : lesson == Lesson.LinkedBoxes;

    private bool ShouldDrawLinkConnection(int lane, int row, int other, int index)
    {
        if (!LinkMechanicActive || pending == null || lane < 0 || other < 0 ||
            lane >= pending.Length || other >= pending.Length || !AreLinkColumnsAdjacent(lane, other) || row < 0 || index < 0 ||
            row >= MaxVisibleLaneRows || index >= MaxVisibleLaneRows ||
            row >= pending[lane].Count || index >= pending[other].Count) return false;
        var first = pending[lane][row];
        var second = pending[other][index];
        if (first.Remaining <= 0 || second.Remaining <= 0 || !first.IsLinkedTo(second)) return false;
        // A connector belongs to exactly two live aircraft, never a stale group
        // marker or a malformed duplicate left in a preview/depleted queue.
        int members = 0;
        foreach (var column in pending)
            foreach (var plane in column)
                if (plane.LinkGroup == first.LinkGroup && plane.Remaining > 0) members++;
        return members == 2;
    }

    private void DrawLaneConnections(Rect laneArea, float rowHeight)
    {
        if (Event.current.type != EventType.Repaint) return;
        for (var lane = 0; lane < pending.Length; lane++)
        for (var row = 0; row < Mathf.Min(pending[lane].Count, MaxVisibleLaneRows); row++)
        {
            var block = pending[lane][row];
            if ((!LinkMechanicActive || block.LinkGroup == 0) && block.SwapGroup == 0) continue;
            var from = laneArea.position + PendingAircraftBounds(lane, row, rowHeight).center;
            if (!laneArea.Contains(from)) continue;
            for (var other = lane; other < pending.Length; other++)
            for (var index = other == lane ? row + 1 : 0; index < Mathf.Min(pending[other].Count, MaxVisibleLaneRows); index++)
            {
                var partner = pending[other][index];
                var linked = ShouldDrawLinkConnection(lane, row, other, index);
                var swaps = block.SwapGroup != 0 && block.SwapGroup == partner.SwapGroup;
                if (!linked && !swaps) continue;
                var to = laneArea.position + PendingAircraftBounds(other, index, rowHeight).center;
                if (!laneArea.Contains(to)) continue;
                var middle = (from + to) * .5f;
                if (linked)
                {
                    var fromTexture = MechanicTexture("2", BlockColor(block.Color));
                    var toTexture = MechanicTexture("2", BlockColor(partner.Color));
                    if (fromTexture == null || toTexture == null) continue;
                    var previous = GUI.matrix;
                    var delta = to - from;
                    GUI.matrix = HomeItemRotation(previous, middle, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                    float half = delta.magnitude * .5f;
                    float thickness = rowHeight * .15f;
                    var segment = new Rect(middle.x - half, middle.y - thickness * .5f, half, thickness);
                    GUI.DrawTextureWithTexCoords(segment, fromTexture, new Rect(0, 0, .5f, 1));
                    segment.x = middle.x;
                    GUI.DrawTextureWithTexCoords(segment, toTexture, new Rect(.5f, 0, .5f, 1));
                    GUI.matrix = previous;
                }
                else
                    PaintMechanic(new Rect(middle.x - 8, middle.y - 8, 16, 16), "8");
            }
        }
    }
}
