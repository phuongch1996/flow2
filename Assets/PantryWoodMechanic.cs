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
        if (PantryCampaignBoard.IsFullFrame(level) && !PantryFullFrameLevels.HasNativeMechanics(level))
        {
            if (!HasRule("Wood")) return;
            // Scale the barrier to the new 32x32 artwork. Matching hammer heads
            // preserve alignment of any LINK pair one row behind them.
            AddWoodBarrier(pending.Length, 3, 3);
            foreach (var lane in pending) lane.Insert(0, new AntBlock(Empty, 0, BlockRule.Hammer));
            RefreshWoodProtection();
            return;
        }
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
            int width = int.Parse(fields[2]), height = int.Parse(fields[3]);
            if (PantryFullFrameLevels.HasTransparency(level))
            {
                // Fit the same native barrier HP to the larger illustration tiles.
                width = Math.Max(1, (int)Math.Round(width * Size / 45f));
                height = Math.Max(1, (int)Math.Round(height * Size / 45f));
            }
            AddWoodBarrier(int.Parse(fields[1]), width, height);
        }
        if (level == 181) AddWoodBarrier(3, Math.Min(8, Size), Math.Min(4, Size));
        var tools = new List<(int Lane, int Index)>();
        var native = PantryFullFrameLevels.HasNativeMechanics(level) ? PantryFullFrameLevels.Metadata(level) : null;
        if (native != null)
        {
            if (native.hammers != null)
                foreach (var hammer in native.hammers) tools.Add((hammer.lane, hammer.row));
        }
        else
        {
            foreach (var hammer in row[2].Split(new[] {';'}, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = hammer.Split(':');
                if (fields.Length != 2) throw new InvalidDataException("Invalid hammer in level " + level);
                tools.Add((int.Parse(fields[0]), int.Parse(fields[1])));
            }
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
            if (native == null)
            {
                // Reconstructed openings preserve alignment; native metadata
                // already carries each exact partner through tool insertions.
                for (var i = index; i < lane.Count; i++)
                    if (lane[i].LinkGroup != 0) index = i + 1;
                while (index > 0 && index < lane.Count &&
                    ((lane[index].PipeGroup != 0 && lane[index].PipeGroup == lane[index - 1].PipeGroup) ||
                     (lane[index].SwapGroup != 0 && lane[index].SwapGroup == lane[index - 1].SwapGroup))) index++;
            }
            lane.Insert(index, new AntBlock(Empty, 0, BlockRule.Hammer));
        }
        RefreshWoodProtection();
        if (woodBarriers.Count > 0 && PantryLargeSpaceLevels.Contains(level))
            ProtectArtworkKeysFromWood();
    }

    private void ProtectArtworkKeysFromWood()
    {
        // A new silhouette must not move required keys behind wood when the
        // hammers may themselves sit behind their locks. Keep the original
        // intentionally covered key-code counts from the campaign plan.
        var allowed = new Dictionary<int, int>();
        foreach (var code in PantrySpaceLayoutPlan.Get(level).WoodKeyCodes)
            allowed[code] = allowed.TryGetValue(code, out var allowanceCount) ? allowanceCount + 1 : 1;
        RefreshOutside();
        for (var key = 0; key < board.Length; key++)
        {
            if (!IsRequiredCampaignKey(key) || !IsWoodCovered(key)) continue;
            var keyCode = campaignKeyColors[key];
            if (allowed.TryGetValue(keyCode, out var remainingAllowance) && remainingAllowance > 0)
            {
                allowed[keyCode] = remainingAllowance - 1;
                continue;
            }
            var replacement = Empty;
            var nearest = int.MaxValue;
            for (var cell = 0; cell < board.Length; cell++)
            {
                if (board[cell] != board[key] || pixelHp[cell] != pixelHp[key] || PixelOwner(cell) != cell ||
                    pixelRules[cell] != PixelRule.Normal || IsWoodCovered(cell) || !IsExposed(cell)) continue;
                var distance = Math.Abs(cell % Size - key % Size) + Math.Abs(cell / Size - key / Size);
                if (distance >= nearest) continue;
                replacement = cell;
                nearest = distance;
            }
            if (replacement == Empty)
            {
                MoveWoodAwayFromRequiredKeys(woodCellGroups[key]);
                continue;
            }
            campaignKeyColors[replacement] = campaignKeyColors[key];
            campaignKeyColors[key] = Empty;
            pixelRules[replacement] = PixelRule.Key;
            pixelRules[key] = PixelRule.Normal;
        }
        // Level523's original wood leaves its early-color ammunition usable
        // until the three later hammers arrive. Fit the new rectangle to those
        // captured per-color HP limits without repainting any part of the art.
        if (PantrySpaceLayoutPlan.Get(level).WoodHpLimits != null)
            for (var group = 0; group < woodBarriers.Count; group++) MoveWoodAwayFromRequiredKeys(group);
    }

    private void MoveWoodAwayFromRequiredKeys(int group)
    {
        if (group < 0 || group >= woodBarriers.Count) return;
        var allowed = new Dictionary<int, int>();
        foreach (var code in PantrySpaceLayoutPlan.Get(level).WoodKeyCodes)
            allowed[code] = allowed.TryGetValue(code, out var count) ? count + 1 : 1;
        var hpLimits = PantrySpaceLayoutPlan.Get(level).WoodHpLimits;
        var otherOwners = new bool[board.Length];
        var otherHp = new int[counts.Length];
        if (hpLimits != null)
            for (var cell = 0; cell < board.Length; cell++)
                if (board[cell] != Empty && woodCellGroups[cell] != Empty && woodCellGroups[cell] != group)
                {
                    var owner = PixelOwner(cell);
                    if (otherOwners[owner]) continue;
                    otherOwners[owner] = true;
                    otherHp[board[owner]] += pixelHp[owner];
                }
        // Other barriers retain their anchors and consume any original covered
        // key allowances before this rectangle chooses a new position.
        for (var cell = 0; cell < board.Length; cell++)
            if (IsRequiredCampaignKey(cell) && woodCellGroups[cell] != Empty && woodCellGroups[cell] != group)
            {
                var code = campaignKeyColors[cell];
                allowed[code] = allowed.TryGetValue(code, out var count) ? count - 1 : -1;
            }
        var wood = woodBarriers[group];
        var best = Empty;
        var bestScore = -1;
        for (var y = 0; y + wood.Height <= Size; y++)
            for (var x = 0; x + wood.Width <= Size; x++)
            {
                var score = 0;
                var valid = true;
                var keys = new Dictionary<int, int>();
                var hp = hpLimits == null ? null : (int[])otherHp.Clone();
                var owners = hpLimits == null ? null : new HashSet<int>();
                for (var dy = 0; dy < wood.Height && valid; dy++)
                    for (var dx = 0; dx < wood.Width; dx++)
                    {
                        var cell = (y + dy) * Size + x + dx;
                        if (woodCellGroups[cell] != Empty && woodCellGroups[cell] != group)
                        { valid = false; break; }
                        if (board[cell] != Empty)
                        {
                            score++;
                            if (hpLimits != null)
                            {
                                var owner = PixelOwner(cell);
                                if (!otherOwners[owner] && owners.Add(owner))
                                {
                                    var color = board[owner];
                                    hp[color] += pixelHp[owner];
                                    if (hp[color] > hpLimits[referenceProfile.Colors[color].SourceColor])
                                    { valid = false; break; }
                                }
                            }
                        }
                        if (!IsRequiredCampaignKey(cell)) continue;
                        var code = campaignKeyColors[cell];
                        keys[code] = keys.TryGetValue(code, out var count) ? count + 1 : 1;
                        if (!allowed.TryGetValue(code, out var limit) || keys[code] > limit)
                        { valid = false; break; }
                    }
                if (!valid || score <= bestScore) continue;
                best = y * Size + x;
                bestScore = score;
            }
        if (best == Empty) return;
        for (var cell = 0; cell < woodCellGroups.Length; cell++)
            if (woodCellGroups[cell] == group) woodCellGroups[cell] = Empty;
        wood.Anchor = best;
        for (var y = 0; y < wood.Height; y++)
            for (var x = 0; x < wood.Width; x++)
                woodCellGroups[best + y * Size + x] = group;
        RefreshWoodProtection();
        RefreshOutside();
    }

    private void HitWood()
    {
        foreach (var wood in woodBarriers)
        {
            if (wood.Hp <= 0) continue;
            var area = MechanicCellArea(wood.Anchor, wood.Width, wood.Height);
            AddMechanicEffect(MechanicEffectKind.Hammer, wood.Anchor, new UnityEngine.Color32(195, 126, 58, 255),
                target: area.center, area: area, cinematic: true);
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
