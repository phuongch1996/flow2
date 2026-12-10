using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private int fortressCore = Empty;
    private int[] fortressGuards;
    private bool fortressOpen;

    private void AddFortress(int anchor, int[] guards)
    {
        fortressCore = anchor;
        fortressGuards = guards;
        if (pixelOwners == null)
        {
            pixelOwners = new int[board.Length];
            Array.Fill(pixelOwners, Empty);
        }
        if (bigWidths == null)
        {
            bigWidths = new int[board.Length];
            bigHeights = new int[board.Length];
        }

        // Merge the four existing targets into one logical core. Keep their
        // exact HP and color so the original aircraft supply still matches.
        var hp = 0;
        for (var y = 0; y < 2; y++)
            for (var x = 0; x < 2; x++)
            {
                var cell = anchor + y * Size + x;
                hp += pixelHp[cell];
                pixelHp[cell] = 0;
                pixelOwners[cell] = anchor;
            }
        bigWidths[anchor] = 2;
        bigHeights[anchor] = 2;
        pixelHp[anchor] = hp;
        pixelRules[anchor] = PixelRule.FortressCore;
        total -= 3;
        remaining = total;
    }

    private void ApplyReferenceFortress()
    {
        if (!HasRule("FortressCore")) return;
        RefreshOutside();
        var exposed = new List<int>();
        for (var cell = 0; cell < board.Length; cell++)
            if (CanFormFortress(cell) && IsExposed(cell)) exposed.Add(cell);
        var readyColors = new bool[counts.Length];
        for (var lane = 0; lane < pending.Length; lane++)
            if (CanTransferBlock(lane, 0) && pending[lane][0].Color >= 0)
                readyColors[pending[lane][0].Color] = true;

        var best = Empty;
        var bestScore = int.MinValue;
        var guards = new List<int>(3);
        var bestGuards = Array.Empty<int>();
        for (var anchor = 0; anchor < board.Length - Size - 1; anchor++)
        {
            if (anchor % Size == Size - 1 || !CanFormFortress(anchor)) continue;
            var color = board[anchor];
            if (!CanFormFortress(anchor + 1) || board[anchor + 1] != color ||
                !CanFormFortress(anchor + Size) || board[anchor + Size] != color ||
                !CanFormFortress(anchor + Size + 1) || board[anchor + Size + 1] != color)
                continue;

            guards.Clear();
            foreach (var cell in exposed)
                if (cell != anchor && cell != anchor + 1 &&
                    cell != anchor + Size && cell != anchor + Size + 1)
                    guards.Add(cell);
            if (guards.Count < 2) continue;
            guards.Sort((left, right) =>
            {
                var comparison = GuardCost(left, anchor, readyColors).CompareTo(GuardCost(right, anchor, readyColors));
                return comparison != 0 ? comparison : left.CompareTo(right);
            });
            if (guards.Count > 3) guards.RemoveRange(3, guards.Count - 3);
            var reachesCore = IsExposed(anchor) || IsExposed(anchor + 1) ||
                IsExposed(anchor + Size) || IsExposed(anchor + Size + 1);
            var score = (reachesCore ? 8 * Size : 0) + guards.Count * Size;
            foreach (var guard in guards) score -= GuardCost(guard, anchor, readyColors);
            if (score <= bestScore) continue;
            bestScore = score;
            best = anchor;
            bestGuards = guards.ToArray();
        }
        if (bestGuards.Length < 2)
            throw new InvalidOperationException("No reachable fortress guards in level " + level);
        AddFortress(best, bestGuards);
    }

    private int GuardCost(int cell, int anchor, bool[] readyColors) =>
        Mathf.Abs(cell % Size - anchor % Size) + Mathf.Abs(cell / Size - anchor / Size) +
        (readyColors[board[cell]] ? 0 : 4 * Size) + (board[cell] == board[anchor] ? 0 : Size);

    private bool CanFormFortress(int cell) => IsPlainCavePixel(cell) && !IsVineCovered(cell) &&
        !IsCaveBorderPixel(cell) && !IsIceBorderPixel(cell);

    private bool IsFortressLocked(int owner) => fortressGuards != null && owner == fortressCore && !fortressOpen;

    private int FortressGuardsRemaining()
    {
        var remainingGuards = 0;
        foreach (var guard in fortressGuards)
            if (board[guard] != Empty) remainingGuards++;
        return remainingGuards;
    }

    private void RefreshFortressLock()
    {
        // Resolve after the full hit/booster batch. The effect that clears the
        // last guard cannot also spend ammo on the newly opened core.
        if (fortressGuards != null && !fortressOpen && FortressGuardsRemaining() == 0)
        {
            fortressOpen = true;
            AddMechanicEffect(MechanicEffectKind.Fortress, fortressCore, FortressRim);
        }
    }

    private static readonly Color FortressRim = new Color32(230, 194, 104, 255);

    private void DrawFortressCore(int cell, Rect bounds)
    {
        PaintMechanic(bounds, fortressOpen ? "33.1" : "33", fortressOpen ? BlockColor(board[cell]) : null);
        var label = fortressOpen ? pixelHp[cell].ToString() : "LOCK " + FortressGuardsRemaining();
        ArtText(bounds, label, Mathf.Clamp(Mathf.RoundToInt(bounds.height * 0.3f), 10, 24), Paper, Ink);
    }

    private void DrawFortressGuards(Rect area)
    {
        if (fortressGuards == null || fortressOpen) return;
        var edge = Mathf.Max(1.5f, CellPitch * 0.16f);
        foreach (var cell in fortressGuards)
        {
            if (board[cell] == Empty) continue;
            var point = CellPosition(cell);
            var bounds = new Rect(point.x, point.y, CellPitch, CellPitch);
            if (!area.Overlaps(bounds)) continue;
            Fill(new Rect(bounds.x, bounds.y, bounds.width, edge), FortressRim);
            Fill(new Rect(bounds.x, bounds.yMax - edge, bounds.width, edge), FortressRim);
            Fill(new Rect(bounds.x, bounds.y, edge, bounds.height), FortressRim);
            Fill(new Rect(bounds.xMax - edge, bounds.y, edge, bounds.height), FortressRim);
        }
    }
}
