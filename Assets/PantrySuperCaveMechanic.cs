using System;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const float SuperCaveBatchDelay = 0.34f;

    private void AddSuperCaves(PantrySuperCaveLayout.Cave[] caves)
    {
        if (caves == null) return;
        if (caveCoveredCells == null) caveCoveredCells = new bool[board.Length];
        foreach (var cave in caves)
        {
            var sizes = new int[cave.Batches.Length];
            var stored = 0;
            for (var batch = 0; batch < sizes.Length; batch++)
            {
                sizes[batch] = cave.Batches[batch].Length;
                stored += sizes[batch];
            }
            var pixels = new StoredCavePixel[stored];
            var index = 0;
            foreach (var batch in cave.Batches)
                foreach (var cell in batch)
                {
                    pixels[index++] = new StoredCavePixel
                    {
                        Cell = cell, Color = board[cell], Hp = pixelHp[cell], Rule = pixelRules[cell]
                    };
                    caveCoveredCells[cell] = true;
                    board[cell] = Empty;
                    pixelHp[cell] = 0;
                }
            pixelCaves.Add(new PixelCave
            {
                Anchor = pixels[0].Cell, Pixels = pixels, Blockers = Array.Empty<int>(),
                BatchSizes = sizes, ProgressLock = cave.Lock
            });
        }
        boardTextureDirty = true;
    }

    private int SuperCaveLockRemaining(PixelCave cave) =>
        Mathf.Max(0, cave.ProgressLock - Mathf.Max(0, total - remaining));

    private bool HasPendingSuperCaveRelease()
    {
        foreach (var cave in pixelCaves)
            if (cave.IsSuper && !cave.Open && SuperCaveLockRemaining(cave) == 0)
                return true;
        return false;
    }

    private bool OpenReadySuperCaves()
    {
        var opened = false;
        foreach (var cave in pixelCaves)
        {
            if (!cave.IsSuper || cave.Open || SuperCaveLockRemaining(cave) > 0 ||
                aircraftAnimationTime < cave.NextReleaseAt)
                continue;
            AddMechanicEffect(MechanicEffectKind.SuperCave, cave.Anchor, new Color32(198, 168, 239, 255));
            var count = cave.BatchSizes[cave.NextBatch++];
            for (var index = 0; index < count; index++) RestoreCavePixel(cave.Pixels[index]);
            var rest = new StoredCavePixel[cave.Pixels.Length - count];
            Array.Copy(cave.Pixels, count, rest, 0, rest.Length);
            cave.Pixels = rest;
            cave.Open = rest.Length == 0;
            if (!cave.Open) cave.Anchor = rest[0].Cell;
            cave.NextReleaseAt = aircraftAnimationTime + SuperCaveBatchDelay;
            opened = true;
        }
        return opened;
    }

    private void DrawSuperCave(PixelCave cave, Rect area)
    {
        var wall = new Color32(69, 48, 85, 255);
        foreach (var pixel in cave.Pixels)
        {
            var point = CellPosition(pixel.Cell);
            var width = CellPitch;
            Fill(new Rect(point.x, point.y, width, CellPitch), wall);
        }

        var anchor = CellPosition(cave.Anchor);
        var badge = new Rect(Mathf.Clamp(anchor.x - 33, area.x, area.xMax - 66),
            Mathf.Clamp(anchor.y - 24, area.y, area.yMax - 24), 66, 24);
        var markerSize = Mathf.Clamp(CellPitch * 2f, 22f, 44f);
        var marker = new Rect(badge.center.x - markerSize * .5f,
            Mathf.Max(area.y, badge.y - markerSize + 2f), markerSize, markerSize);
        PaintMechanic(marker, "24", fit: true);
        Fill(badge, wall);
        var progress = SuperCaveLockRemaining(cave);
        GUI.Label(new Rect(badge.x, badge.y, badge.width, 17),
            progress > 0 ? "LOCK " + progress : "OPEN", buttonStyle);
        if (progress > 0) PaintMechanic(new Rect(badge.x + 2, badge.y + 2, 11, 12), "21.1", fit: true);
        var offset = 0;
        var count = Mathf.Min(8, cave.BatchSizes.Length - cave.NextBatch);
        for (var group = 0; group < count; group++)
        {
            var next = cave.Pixels[offset];
            Fill(new Rect(badge.center.x - count * 4 + group * 8, badge.yMax - 7, 6, 5),
                GetPixelColor(next.Cell, next.Color));
            offset += cave.BatchSizes[cave.NextBatch + group];
        }
    }
}
