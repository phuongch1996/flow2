using System;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private void AddPixelCrates(PantryPixelCrateLayout.Crate[] crates)
    {
        if (crates == null) return;
        if (caveCoveredCells == null) caveCoveredCells = new bool[board.Length];
        foreach (var crate in crates)
        {
            pixelRules[crate.Shell] = PixelRule.Crate;
            var pixels = new StoredCavePixel[crate.Payload.Length];
            for (var index = 0; index < pixels.Length; index++)
            {
                var item = crate.Payload[index];
                pixels[index] = new StoredCavePixel { Cell = item.Cell, Color = item.Color, Hp = 1 };
            }
            pixelCaves.Add(new PixelCave
            {
                Anchor = crate.Shell, Pixels = pixels, Blockers = Array.Empty<int>(), IsCrate = true
            });
        }
    }

    private void BreakPixelCrate(int shell)
    {
        pixelOwners[shell] = Empty;
        foreach (var crate in pixelCaves)
        {
            if (!crate.IsCrate || crate.Anchor != shell) continue;
            foreach (var pixel in crate.Pixels)
            {
                board[pixel.Cell] = Empty;
                pixelOwners[pixel.Cell] = Empty;
            }
            break;
        }
    }

    private void DrawPixelCrate(PixelCave crate, Rect area)
    {
        if (IsWoodCovered(crate.Anchor)) return;
        var face = Color.Lerp(GetPixelColor(crate.Anchor, board[crate.Anchor]), Soil, 0.34f);
        var edge = Color.Lerp(face, Ink, 0.45f);
        DrawCrateTile(crate.Anchor, face);
        foreach (var pixel in crate.Pixels) DrawCrateTile(pixel.Cell, face);

        var point = CellPosition(crate.Anchor);
        var badge = new Rect(Mathf.Clamp(point.x - 34, area.x, area.xMax - 68),
            Mathf.Clamp(point.y - 16, area.y, area.yMax - 18), 68, 18);
        Fill(badge, edge);
        GUI.Label(badge, "CRATE " + pixelHp[crate.Anchor], buttonStyle);
    }

    private void DrawCrateTile(int cell, Color face)
    {
        var point = CellPosition(cell);
        var width = CellPitch;
        PaintMechanic(new Rect(point.x, point.y, width, CellPitch), "25", face);
    }
}
