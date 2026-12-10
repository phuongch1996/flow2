using System;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private void AddBoxCollectors(PantryBoxCollectorLayout.Collector[] collectors)
    {
        if (collectors == null) return;
        if (caveCoveredCells == null) caveCoveredCells = new bool[board.Length];
        foreach (var collector in collectors)
        {
            var pixels = new StoredCavePixel[collector.Payload.Length];
            for (var index = 0; index < pixels.Length; index++)
            {
                var cell = collector.Payload[index];
                pixels[index] = new StoredCavePixel { Cell = cell, Color = board[cell], Hp = pixelHp[cell] };
                caveCoveredCells[cell] = true;
                board[cell] = Empty;
                pixelHp[cell] = 0;
            }
            pixelCaves.Add(new PixelCave
            {
                Anchor = pixels[0].Cell, Pixels = pixels, Blockers = Array.Empty<int>(),
                CollectorColors = collector.Colors, CollectedSlots = new bool[collector.Colors.Length],
                CollectorRemaining = collector.Colors.Length
            });
        }
    }

    private bool RecordCollectorPlane(AntBlock plane)
    {
        if (plane.CollectorChecked) return false;
        foreach (var collector in pixelCaves)
        {
            if (!collector.IsCollector || collector.Open || collector.CollectorRemaining == 0) continue;
            for (var slot = 0; slot < collector.CollectorColors.Length; slot++)
            {
                if (collector.CollectedSlots[slot] || collector.CollectorColors[slot] != plane.Color) continue;
                collector.CollectedSlots[slot] = true;
                collector.CollectorRemaining--;
                AddMechanicEffect(MechanicEffectKind.Collector, collector.Anchor, BlockColor(plane.Color),
                    origin: new Vector2(200, TrayTop));
                return collector.CollectorRemaining == 0;
            }
        }
        return false;
    }

    private void DrawBoxCollector(PixelCave collector, Rect area)
    {
        var face = new Color32(42, 76, 82, 255);
        foreach (var pixel in collector.Pixels)
        {
            var point = CellPosition(pixel.Cell);
            var width = CellPitch;
            Fill(new Rect(point.x, point.y, width, CellPitch), face);
        }

        var anchor = CellPosition(collector.Anchor);
        var widthBadge = Mathf.Max(62, 10 + collector.CollectorColors.Length * 15);
        var badge = new Rect(Mathf.Clamp(anchor.x - widthBadge * 0.5f, area.x, area.xMax - widthBadge),
            Mathf.Clamp(anchor.y - 26, area.y, area.yMax - 26), widthBadge, 26);
        var markerSize = Mathf.Clamp(CellPitch * 2f, 22f, 44f);
        var marker = new Rect(badge.center.x - markerSize * .5f,
            Mathf.Max(area.y, badge.y - markerSize + 2f), markerSize, markerSize);
        PaintMechanic(marker, "26", fit: true);
        Fill(badge, face);
        GUI.Label(new Rect(badge.x, badge.y, badge.width, 14), "COLLECT " +
            (collector.CollectorColors.Length - collector.CollectorRemaining) + "/" + collector.CollectorColors.Length,
            buttonStyle);
        for (var slot = 0; slot < collector.CollectorColors.Length; slot++)
        {
            var bounds = new Rect(badge.center.x - collector.CollectorColors.Length * 7.5f + slot * 15 + 2,
                badge.y + 15, 11, 9);
            var color = BlockColor(collector.CollectorColors[slot]);
            Fill(bounds, collector.CollectedSlots[slot] ? color : Color.Lerp(face, color, 0.58f));
            if (collector.CollectedSlots[slot])
                Fill(new Rect(bounds.x + 3, bounds.y + 3, 5, 3), Paper);
        }
    }
}
