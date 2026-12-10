using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private struct StoredCavePixel
    {
        public int Cell;
        public int Color;
        public int Hp;
        public PixelRule Rule;
    }

    private sealed class PixelCave
    {
        public int Anchor;
        public int Width;
        public int Height;
        public StoredCavePixel[] Pixels;
        public int[] Blockers;
        public bool Open;
        public int[] BatchSizes;
        public int ProgressLock;
        public int NextBatch;
        public float NextReleaseAt;
        public bool IsSuper => BatchSizes != null;
        public bool IsCrate;
        public int[] CollectorColors;
        public bool[] CollectedSlots;
        public int CollectorRemaining;
        public int? GateCode;
        public bool IsCollector => CollectorColors != null;
        public bool IsGate => GateCode.HasValue;
        public bool IsRegular => !IsSuper && !IsCrate && !IsCollector && !IsGate;
    }

    private readonly List<PixelCave> pixelCaves = new List<PixelCave>();
    private bool[] caveCoveredCells;

    private int CaveStoredPixelCount
    {
        get
        {
            var count = 0;
            foreach (var cave in pixelCaves)
                if (!cave.Open) count += cave.Pixels.Length;
            return count;
        }
    }

    private void ResetCaves()
    {
        pixelCaves.Clear();
        caveCoveredCells = null;
    }

    private bool IsCaveCovered(int cell) => caveCoveredCells != null && caveCoveredCells[cell];

    private bool IsPlainCavePixel(int cell) => board[cell] != Empty && PixelOwner(cell) == cell &&
        pixelRules[cell] == PixelRule.Normal && pixelHp[cell] > 0 && !IsWoodCovered(cell) &&
        !IsCaveCovered(cell) && !IsIceCovered(cell) && !IsIceBorderPixel(cell);

    private void ApplyReferenceCaves()
    {
        if (HasRule("Cave")) PlaceGeneratedCave(level == 211 ? 1 : 3);
    }

    private void AddPracticeCave() => PlaceGeneratedCave(1);

    private void PlaceGeneratedCave(int maxBlockers)
    {
        RefreshOutside();
        // Occupied footprints preserve the original route topology. Mark only reachable
        // same-color border targets, so opening cannot demand a later color's planes.
        var widths = new[] { 2, 2, 1, 1 };
        var heights = new[] { 2, 1, 2, 1 };
        for (var shape = 0; shape < widths.Length; shape++)
        {
            var width = widths[shape];
            var height = heights[shape];
            for (var y = 0; y + height <= Size; y++)
                for (var x = 0; x + width <= Size; x++)
                {
                    var anchor = y * Size + x;
                    var color = board[anchor];
                    var valid = true;
                    for (var dy = 0; dy < height && valid; dy++)
                        for (var dx = 0; dx < width; dx++)
                        {
                            var cell = anchor + dy * Size + dx;
                            if (!IsPlainCavePixel(cell) || board[cell] != color)
                            { valid = false; break; }
                        }
                    if (!valid) continue;
                    var border = new List<int>();
                    for (var dy = -1; dy <= height; dy++)
                        for (var dx = -1; dx <= width; dx++)
                        {
                            // Orthogonal perimeter only; corners do not touch the cave.
                            if ((dx < 0 || dx == width) == (dy < 0 || dy == height)) continue;
                            var bx = x + dx;
                            var by = y + dy;
                            if (bx < 0 || bx >= Size || by < 0 || by >= Size) continue;
                            var cell = by * Size + bx;
                            if (IsPlainCavePixel(cell) && board[cell] == color && IsExposed(cell))
                                border.Add(cell);
                        }
                    if (border.Count == 0) continue;
                    if (border.Count > maxBlockers) border.RemoveRange(maxBlockers, border.Count - maxBlockers);
                    AddPixelCave(anchor, width, height, border.ToArray());
                    return;
                }
        }
        throw new InvalidOperationException("No safe pixel cave placement in level " + level);
    }

    private void AddPixelCave(int anchor, int width, int height, int[] blockers)
    {
        if (anchor < 0 || anchor >= board.Length || width < 1 || height < 1 ||
            anchor % Size + width > Size || anchor / Size + height > Size ||
            blockers == null || blockers.Length == 0)
            throw new ArgumentException("Invalid pixel cave geometry.");
        var pixels = new StoredCavePixel[width * height];
        var cells = new HashSet<int>();
        for (var dy = 0; dy < height; dy++)
            for (var dx = 0; dx < width; dx++)
            {
                var cell = anchor + dy * Size + dx;
                if (!IsPlainCavePixel(cell)) throw new ArgumentException("Cave contains a protected pixel.");
                cells.Add(cell);
                pixels[dy * width + dx] = new StoredCavePixel
                { Cell = cell, Color = board[cell], Hp = pixelHp[cell], Rule = pixelRules[cell] };
            }
        var uniqueBlockers = new HashSet<int>();
        foreach (var blocker in blockers)
        {
            if (blocker < 0 || blocker >= board.Length || cells.Contains(blocker) ||
                !IsPlainCavePixel(blocker) || !uniqueBlockers.Add(blocker))
                throw new ArgumentException("Invalid cave border target.");
            var touches = false;
            foreach (var cell in cells)
                if (Math.Abs(cell % Size - blocker % Size) + Math.Abs(cell / Size - blocker / Size) == 1)
                { touches = true; break; }
            if (!touches) throw new ArgumentException("Cave border target must touch its cave.");
        }
        if (caveCoveredCells == null) caveCoveredCells = new bool[board.Length];
        foreach (var pixel in pixels)
        {
            caveCoveredCells[pixel.Cell] = true;
            board[pixel.Cell] = Empty;
            pixelHp[pixel.Cell] = 0;
        }
        pixelCaves.Add(new PixelCave
        { Anchor = anchor, Width = width, Height = height, Pixels = pixels, Blockers = (int[])blockers.Clone() });
        boardTextureDirty = true;
    }

    private int CaveBlockersRemaining(PixelCave cave)
    {
        var count = 0;
        foreach (var cell in cave.Blockers)
            if (board[cell] != Empty) count++;
        return count;
    }

    private bool OpenReadyCaves()
    {
        var opened = false;
        foreach (var cave in pixelCaves)
        {
            if (cave.IsSuper || cave.Open) continue;
            if (cave.IsCrate && board[cave.Anchor] != Empty) continue;
            if (cave.IsCollector && cave.CollectorRemaining != 0) continue;
            if ((cave.IsRegular || cave.IsGate) && CaveBlockersRemaining(cave) != 0) continue;
            AddMechanicEffect(cave.IsGate ? MechanicEffectKind.Gate : cave.IsCollector ? MechanicEffectKind.Collector :
                cave.IsCrate ? MechanicEffectKind.Crate : MechanicEffectKind.Cave,
                cave.Anchor, new UnityEngine.Color32(235, 204, 132, 255));
            foreach (var pixel in cave.Pixels) RestoreCavePixel(pixel);
            cave.Open = true;
            opened = true;
        }
        if (opened)
        {
            boardTextureDirty = true;
            Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
        }
        return opened;
    }

    private void RestoreCavePixel(StoredCavePixel pixel)
    {
        board[pixel.Cell] = pixel.Color;
        pixelHp[pixel.Cell] = pixel.Hp;
        pixelRules[pixel.Cell] = pixel.Rule;
        caveCoveredCells[pixel.Cell] = false;
    }

    private void DrawPixelCaves(Rect area)
    {
        foreach (var cave in pixelCaves)
        {
            if (cave.Open)
            {
                if (cave.IsGate && System.Array.Exists(cave.Pixels, pixel => board[pixel.Cell] != Empty))
                {
                    var point = CellPosition(cave.Anchor);
                    PaintMechanic(new Rect(point.x, point.y, CellPitch, CellPitch), "29.1", BlockColor(cave.GateCode.Value));
                }
                continue;
            }
            if (cave.IsGate)
            {
                DrawColorGate(cave, area);
                continue;
            }
            if (cave.IsCollector)
            {
                DrawBoxCollector(cave, area);
                continue;
            }
            if (cave.IsCrate)
            {
                DrawPixelCrate(cave, area);
                continue;
            }
            if (cave.IsSuper)
            {
                DrawSuperCave(cave, area);
                continue;
            }
            var position = CellPosition(cave.Anchor);
            var width = cave.Width * CellPitch;
            var height = cave.Height * CellPitch;
            var bounds = new Rect(position.x, position.y, width, height);
            PaintMechanic(bounds, "13", cave.Pixels.Length > 0 ? BlockColor(cave.Pixels[0].Color) : null);
            foreach (var cell in cave.Blockers)
            {
                if (board[cell] == Empty) continue;
                var point = CellPosition(cell);
                var markWidth = CellPitch;
                var line = Mathf.Max(1f, CellPitch * 0.15f);
                Fill(new Rect(point.x, point.y, markWidth, line), Paper);
                Fill(new Rect(point.x, point.y + CellPitch - line, markWidth, line), Paper);
                Fill(new Rect(point.x, point.y, line, CellPitch), Paper);
                Fill(new Rect(point.x + markWidth - line, point.y, line, CellPitch), Paper);
            }
            var badge = new Rect(Mathf.Clamp(bounds.center.x - 20, area.x, area.xMax - 40),
                Mathf.Clamp(bounds.yMax - 16, area.y, area.yMax - 16), 40, 16);
            Fill(badge, Paper);
            GUI.Label(badge, CaveBlockersRemaining(cave) + " / " + cave.Pixels.Length, counterStyle);
        }
    }
}
