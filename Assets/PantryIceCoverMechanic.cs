using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private sealed class IceCover
    {
        public int Anchor;
        public int Width;
        public int Height;
        public int[] Borders;
        public bool Open;
    }

    private readonly List<IceCover> iceCovers = new List<IceCover>();
    private bool[] iceCoveredCells;

    private void ResetIceCovers()
    {
        iceCovers.Clear();
        iceCoveredCells = null;
    }

    private bool IsIceCovered(int cell) => iceCoveredCells != null && iceCoveredCells[cell];

    private bool IsIceBorderPixel(int cell)
    {
        foreach (var ice in iceCovers)
            if (!ice.Open && Array.IndexOf(ice.Borders, cell) >= 0) return true;
        return false;
    }

    private bool IsPlainIceCoverPixel(int cell) => board[cell] != Empty && PixelOwner(cell) == cell &&
        pixelRules[cell] == PixelRule.Normal && pixelHp[cell] > 0 && !IsWoodCovered(cell) &&
        !IsCaveCovered(cell) && !IsIceCovered(cell);

    private bool IsCaveBorderPixel(int cell)
    {
        foreach (var cave in pixelCaves)
            if (!cave.Open && Array.IndexOf(cave.Blockers, cell) >= 0) return true;
        return false;
    }

    private void ApplyReferenceIceCovers()
    {
        if (HasRule("IceCover") || (HasRule("Ice") && !HasRule("FireAnts")))
            PlaceGeneratedIceCover(level == 241 ? 2 : 3);
    }

    private void PlaceGeneratedIceCover(int maxLayers)
    {
        if (maxLayers < 1) throw new ArgumentOutOfRangeException(nameof(maxLayers));
        RefreshOutside();
        var widths = new[] { 2, 2, 1, 1 };
        var heights = new[] { 2, 1, 2, 1 };
        for (var shape = 0; shape < widths.Length; shape++)
        {
            var width = widths[shape]; var height = heights[shape];
            for (var y = 0; y + height <= Size; y++)
                for (var x = 0; x + width <= Size; x++)
                {
                    var anchor = y * Size + x; var color = board[anchor]; var valid = true;
                    for (var dy = 0; dy < height && valid; dy++)
                        for (var dx = 0; dx < width; dx++)
                        {
                            var cell = anchor + dy * Size + dx;
                            if (!IsPlainIceCoverPixel(cell) || IsCaveBorderPixel(cell) || board[cell] != color)
                            { valid = false; break; }
                        }
                    if (!valid) continue;
                    var borders = new List<int>();
                    for (var dy = -1; dy <= height; dy++)
                        for (var dx = -1; dx <= width; dx++)
                        {
                            if ((dx < 0 || dx == width) == (dy < 0 || dy == height)) continue;
                            var bx = x + dx; var by = y + dy;
                            if (bx < 0 || bx >= Size || by < 0 || by >= Size) continue;
                            var cell = by * Size + bx;
                            if (IsPlainIceCoverPixel(cell) && board[cell] == color && IsExposed(cell)) borders.Add(cell);
                        }
                    if (borders.Count == 0) continue;
                    if (borders.Count > maxLayers) borders.RemoveRange(maxLayers, borders.Count - maxLayers);
                    AddIceCover(anchor, width, height, borders.ToArray());
                    return;
                }
        }
        throw new InvalidOperationException("No safe ice cover placement in level " + level);
    }

    private void AddIceCover(int anchor, int width, int height, int[] borders)
    {
        if (anchor < 0 || anchor >= board.Length || width < 1 || height < 1 ||
            anchor % Size + width > Size || anchor / Size + height > Size || borders == null || borders.Length == 0)
            throw new ArgumentException("Invalid ice cover geometry.");
        var cells = new HashSet<int>();
        var color = board[anchor];
        for (var dy = 0; dy < height; dy++)
            for (var dx = 0; dx < width; dx++)
            {
                var cell = anchor + dy * Size + dx;
                if (!IsPlainIceCoverPixel(cell) || IsCaveBorderPixel(cell) || board[cell] != color)
                    throw new ArgumentException("Ice cover contains protected or mixed-color pixels.");
                cells.Add(cell);
            }
        var unique = new HashSet<int>();
        foreach (var border in borders)
        {
            if (border < 0 || border >= board.Length || cells.Contains(border) || !unique.Add(border) ||
                !IsPlainIceCoverPixel(border) || board[border] != color || !IsExposed(border))
                throw new ArgumentException("Invalid ice cover border target.");
            var touches = false;
            foreach (var cell in cells)
                if (Math.Abs(cell % Size - border % Size) + Math.Abs(cell / Size - border / Size) == 1)
                { touches = true; break; }
            if (!touches) throw new ArgumentException("Ice border must touch its cover.");
        }
        if (iceCoveredCells == null) iceCoveredCells = new bool[board.Length];
        foreach (var cell in cells) iceCoveredCells[cell] = true;
        iceCovers.Add(new IceCover { Anchor = anchor, Width = width, Height = height, Borders = (int[])borders.Clone() });
        boardTextureDirty = true;
        Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
    }

    private int IceLayersRemaining(IceCover ice)
    {
        var layers = 0;
        foreach (var cell in ice.Borders) if (board[cell] != Empty) layers++;
        return layers;
    }

    private void OpenReadyIceCovers()
    {
        // Resolve after the complete hit/booster batch. Pixels revealed by a
        // booster are not retroactively included in that same booster action.
        foreach (var ice in iceCovers)
        {
            if (ice.Open || IceLayersRemaining(ice) > 0) continue;
            for (var dy = 0; dy < ice.Height; dy++)
                for (var dx = 0; dx < ice.Width; dx++) iceCoveredCells[ice.Anchor + dy * Size + dx] = false;
            ice.Open = true;
            boardTextureDirty = true;
        }
    }

    private void DrawIceCovers(Rect area)
    {
        var cyan = new Color32(76, 201, 233, 255);
        foreach (var ice in iceCovers)
        {
            if (ice.Open) continue;
            var position = CellPosition(ice.Anchor);
            var width = ice.Width * CellPitch * BoardDepthScale((position.y - area.y) / area.height);
            var height = ice.Height * CellPitch;
            var bounds = new Rect(position.x, position.y, width, height);
            Fill(bounds, cyan);
            var edge = Mathf.Max(1f, Mathf.Min(width, height) * 0.10f);
            Fill(new Rect(bounds.x + edge, bounds.y + edge, Mathf.Max(0, width - 2 * edge), Mathf.Max(0, height - 2 * edge)),
                new Color32(181, 231, 244, 255));
            Fill(new Rect(bounds.x + edge, bounds.y + edge, Mathf.Max(0, width - 2 * edge), edge), Paper);
            if (IceLayersRemaining(ice) == 1)
            {
                Fill(new Rect(bounds.center.x, bounds.y + edge, edge, height * 0.45f), cyan);
                Fill(new Rect(bounds.center.x - width * 0.18f, bounds.center.y, width * 0.18f, edge), cyan);
            }
            foreach (var cell in ice.Borders)
            {
                if (board[cell] == Empty) continue;
                var point = CellPosition(cell);
                var markWidth = CellPitch * BoardDepthScale((point.y - area.y) / area.height);
                var line = Mathf.Max(1f, CellPitch * 0.12f);
                Fill(new Rect(point.x, point.y, markWidth, line), cyan);
                Fill(new Rect(point.x, point.y + CellPitch - line, markWidth, line), cyan);
                Fill(new Rect(point.x, point.y, line, CellPitch), cyan);
                Fill(new Rect(point.x + markWidth - line, point.y, line, CellPitch), cyan);
            }
            var badge = new Rect(Mathf.Clamp(bounds.center.x - 23, area.x, area.xMax - 46),
                Mathf.Clamp(bounds.yMax - 16, area.y, area.yMax - 16), 46, 16);
            Fill(badge, Paper);
            GUI.Label(badge, "ICE " + IceLayersRemaining(ice), counterStyle);
        }
    }
}
