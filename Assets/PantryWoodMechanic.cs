using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private sealed class WoodBarrier
    {
        public int Anchor;
        public int Width;
        public int Height;
        public int Hp;
    }

    private static string[] woodHammerSchedule;
    private readonly List<WoodBarrier> woodBarriers = new List<WoodBarrier>();
    private int[] woodCellGroups;
    private bool[] woodProtectedOwners;

    private void ResetWood()
    {
        woodBarriers.Clear();
        woodCellGroups = null;
        woodProtectedOwners = null;
    }

    private void InitializeWood()
    {
        if (woodCellGroups != null) return;
        woodCellGroups = new int[board.Length];
        Array.Fill(woodCellGroups, Empty);
        woodProtectedOwners = new bool[board.Length];
    }

    private bool IsWoodCovered(int cell) => woodCellGroups != null &&
        (woodCellGroups[cell] != Empty || woodProtectedOwners[PixelOwner(cell)]);

    private void RefreshWoodProtection()
    {
        if (woodCellGroups == null) return;
        Array.Clear(woodProtectedOwners, 0, woodProtectedOwners.Length);
        for (var cell = 0; cell < board.Length; cell++)
            if (woodCellGroups[cell] != Empty && board[cell] != Empty)
                woodProtectedOwners[PixelOwner(cell)] = true;
    }

    private void AddWoodBarrier(int hp, int width, int height, int forcedAnchor = Empty)
    {
        InitializeWood();
        if (hp < 1 || width < 1 || height < 1 || width > Size || height > Size)
            throw new InvalidDataException("Invalid wood dimensions in level " + level);
        var best = forcedAnchor;
        if (best == Empty)
        {
            var bestScore = int.MinValue;
            for (var y = 0; y + height <= Size; y++)
                for (var x = 0; x + width <= Size; x++)
                {
                    var score = 0; var valid = true;
                    for (var dy = 0; dy < height && valid; dy++)
                        for (var dx = 0; dx < width; dx++)
                        {
                            var cell = (y + dy) * Size + x + dx;
                            if (woodCellGroups[cell] != Empty) { valid = false; break; }
                            if (board[cell] != Empty) score++;
                        }
                    if (valid && score > bestScore) { best = y * Size + x; bestScore = score; }
                }
        }
        if (best == Empty) throw new InvalidDataException("Cannot place wood in level " + level);
        var group = woodBarriers.Count;
        woodBarriers.Add(new WoodBarrier { Anchor = best, Width = width, Height = height, Hp = hp });
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                woodCellGroups[best + y * Size + x] = group;
    }

    private void AddPracticeWood()
    {
        AddWoodBarrier(3, 2, 2, PantryLevelCatalog.LessonCenter(0));
        for (var lane = 0; lane < 3; lane++)
            pending[lane].Insert(0, new AntBlock(Empty, 0, BlockRule.Hammer));
        RefreshWoodProtection();
    }

    private void ApplyReferenceWoodHammer()
    {
        if (level == 241 || level == 271 || level == 341 || level == 381 || level == 421 || level == 461 || level == 501) return;
        if (woodHammerSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryWoodHammer");
            if (asset == null) throw new InvalidOperationException("Wood and hammer data is missing.");
            woodHammerSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = woodHammerSchedule[level - 1].Split('|');
        if (row.Length != 3 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid wood data for level " + level);
        var groups = row[1].Split(new[] {';'}, StringSplitOptions.RemoveEmptyEntries);
        foreach (var group in groups)
        {
            var fields = group.Split(':');
            if (fields.Length != 4) throw new InvalidDataException("Invalid wood group in level " + level);
            AddWoodBarrier(int.Parse(fields[1]), int.Parse(fields[2]), int.Parse(fields[3]));
        }
        if (level == 181) AddWoodBarrier(3, Math.Min(8, Size), Math.Min(4, Size));
        var tools = new List<(int Lane, int Index)>();
        foreach (var hammer in row[2].Split(new[] {';'}, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = hammer.Split(':');
            if (fields.Length != 2) throw new InvalidDataException("Invalid hammer in level " + level);
            tools.Add((int.Parse(fields[0]), int.Parse(fields[1])));
        }
        if (level == 181)
            for (var lane = 0; lane < Math.Min(3, pending.Length); lane++) tools.Add((lane, 0));
        tools.Sort((a, b) => a.Lane != b.Lane ? a.Lane.CompareTo(b.Lane) : a.Index.CompareTo(b.Index));
        foreach (var hammer in tools)
        {
            if (hammer.Lane < 0 || hammer.Lane >= pending.Length || hammer.Index < 0)
                throw new InvalidDataException("Invalid hammer position in level " + level);
            var lane = pending[hammer.Lane];
            var index = Math.Min(hammer.Index, lane.Count);
            // Linked aircraft must remain aligned with their partners.
            for (var i = index; i < lane.Count; i++)
                if (lane[i].LinkGroup != 0) index = i + 1;
            // Do not split a pipe or a swap pair by inserting a hammer.
            while (index > 0 && index < lane.Count &&
                ((lane[index].PipeGroup != 0 && lane[index].PipeGroup == lane[index - 1].PipeGroup) ||
                 (lane[index].SwapGroup != 0 && lane[index].SwapGroup == lane[index - 1].SwapGroup))) index++;
            lane.Insert(index, new AntBlock(Empty, 0, BlockRule.Hammer));
        }
        RefreshWoodProtection();
    }

    private void HitWood()
    {
        foreach (var wood in woodBarriers)
        {
            if (wood.Hp <= 0) continue;
            if (--wood.Hp == 0)
            {
                for (var y = 0; y < wood.Height; y++)
                    for (var x = 0; x < wood.Width; x++)
                        woodCellGroups[wood.Anchor + y * Size + x] = Empty;
                RefreshWoodProtection();
            }
            boardTextureDirty = true;
            return;
        }
    }
}
