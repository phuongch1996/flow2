using System;
using System.Collections.Generic;

public sealed partial class PantryGameplay
{
    private bool IsPlainMergeAircraft(AntBlock block) => block.Remaining > 0 &&
        BlockMechanicCount(block) == 0 && !block.InPipe && block.SwapGroup == 0 && block.MergeGroup == 0;

    private void MarkMergeGroup(int group, int[] lanes)
    {
        if (group <= 0 || lanes == null || lanes.Length != 3 || new HashSet<int>(lanes).Count != 3)
            throw new ArgumentException("A merge group needs three distinct columns.");
        foreach (var column in pending)
            foreach (var block in column)
                if (block.MergeGroup == group) throw new ArgumentException("Duplicate merge group.");
        var color = -1;
        foreach (var lane in lanes)
        {
            if (lane < 0 || lane >= pending.Length || pending[lane].Count == 0 ||
                !IsPlainMergeAircraft(pending[lane][0]))
                throw new ArgumentException("Merge members must be ordinary aircraft at column heads.");
            if (color != -1 && pending[lane][0].Color != color)
                throw new ArgumentException("Merge members must have the same color.");
            color = pending[lane][0].Color;
        }
        foreach (var lane in lanes)
        {
            var block = pending[lane][0];
            block.Rule = BlockRule.Merge;
            block.MergeGroup = group;
            pending[lane][0] = block;
        }
    }

    private void AddPracticeMergeGroup() => SplitMergeAircraft(0, 0);

    private void ApplyReferenceMergeGroups()
    {
        if (!HasRule("MatchThree")) return;
        // The extracted first MatchThree level has only two generated columns.
        // Keep those queues intact and append the third column required by this rule.
        if (pending.Length < 3)
        {
            Array.Resize(ref pending, 3);
            pending[2] = new List<AntBlock>();
            laneSlides = new UnityEngine.Vector2[pending.Length, MaxVisibleLaneRows];
        }
        if (PantryLargeSpaceLevels.Contains(level))
        {
            ApplyPlannedSpaceMerge();
            return;
        }
        RefreshOutside();
        var reachable = new bool[counts.Length];
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] != Empty && IsExposed(cell) && CanEat(PixelOwner(cell), BlockRule.Normal))
                reachable[board[cell]] = true;

        // Preserve existing aircraft/counts when three ready heads already match.
        for (var a = 0; a < pending.Length; a++)
            for (var b = a + 1; b < pending.Length; b++)
                for (var c = b + 1; c < pending.Length; c++)
                {
                    if (pending[a].Count == 0 || pending[b].Count == 0 || pending[c].Count == 0) continue;
                    var first = pending[a][0];
                    if (IsPlainMergeAircraft(first) && reachable[first.Color] &&
                        IsPlainMergeAircraft(pending[b][0]) && IsPlainMergeAircraft(pending[c][0]) &&
                        pending[b][0].Color == first.Color && pending[c][0].Color == first.Color)
                    {
                        MarkMergeGroup(1, new[] { a, b, c });
                        return;
                    }
                }
        var sourceLane = -1;
        var sourceIndex = -1;
        var score = int.MinValue;
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index < pending[lane].Count; index++)
            {
                var block = pending[lane][index];
                if (!IsPlainMergeAircraft(block) || block.Remaining < 3 || !reachable[block.Color]) continue;
                var candidate = (index == 0 ? 10000 : 0) - index * 10 - lane;
                if (candidate <= score) continue;
                sourceLane = lane;
                sourceIndex = index;
                score = candidate;
            }
        if (sourceLane == -1)
            for (var lane = 0; lane < pending.Length; lane++)
            {
                if (pending[lane].Count == 0 || !IsPlainMergeAircraft(pending[lane][0]) ||
                    pending[lane][0].Remaining < 3 || !CanTransferBlock(lane, 0)) continue;
                // Frozen/switch openings can require sending a future color first.
                // Merging this already playable head performs the same one selection
                // and uses the same one bay as dispatching its original aircraft.
                sourceLane = lane;
                sourceIndex = 0;
                break;
            }
        if (sourceLane == -1)
            throw new InvalidOperationException("No eligible ordinary aircraft for merge group in level " + level);
        SplitMergeAircraft(sourceLane, sourceIndex);
    }

    private void ApplyPlannedSpaceMerge()
    {
        var plan = PantrySpaceLayoutPlan.Get(level);
        if (plan.MergeCapacity > 0)
        {
            for (var lane = 0; lane < pending.Length; lane++)
                for (var row = 0; row < pending[lane].Count; row++)
                {
                    var block = pending[lane][row];
                    if (IsPlainMergeAircraft(block) && block.Remaining == plan.MergeCapacity &&
                        referenceProfile.Colors[block.Color].SourceColor == plan.MergeSourceColor)
                    {
                        SplitMergeAircraft(lane, row);
                        return;
                    }
                }
        }
        else
            for (var a = 0; a < pending.Length; a++)
                for (var b = a + 1; b < pending.Length; b++)
                    for (var c = b + 1; c < pending.Length; c++)
                    {
                        if (pending[a].Count == 0 || pending[b].Count == 0 || pending[c].Count == 0) continue;
                        var first = pending[a][0];
                        if (!IsPlainMergeAircraft(first) || !IsPlainMergeAircraft(pending[b][0]) ||
                            !IsPlainMergeAircraft(pending[c][0]) || pending[b][0].Color != first.Color ||
                            pending[c][0].Color != first.Color) continue;
                        MarkMergeGroup(1, new[] { a, b, c });
                        return;
                    }
        throw new InvalidOperationException("Cannot preserve planned space-art merge aircraft in level " + level);
    }

    private void SplitMergeAircraft(int lane, int index)
    {
        var source = pending[lane][index];
        if (!IsPlainMergeAircraft(source) || source.Remaining < 3 || pending.Length < 3)
            throw new InvalidOperationException("Cannot split this aircraft into three merge members.");
        var third = source.Remaining / 3;
        pending[lane].RemoveAt(index);
        // A common front stage avoids members blocking the planes needed to reach
        // their partners. Prefix both LINK columns together; never split pipe/swap segments.
        pending[0].Insert(0, new AntBlock(source.Color, source.Remaining - 2 * third));
        pending[1].Insert(0, new AntBlock(source.Color, third));
        pending[2].Insert(0, new AntBlock(source.Color, third));
        MarkMergeGroup(1, new[] { 0, 1, 2 });
    }

    private bool CanMergeGroup(int lane, int index)
    {
        if (index != 0 || lane < 0 || lane >= pending.Length || pending[lane].Count == 0) return false;
        var selected = pending[lane][0];
        if (selected.Rule != BlockRule.Merge || selected.MergeGroup <= 0) return false;
        var members = 0;
        for (var column = 0; column < pending.Length; column++)
            for (var row = 0; row < pending[column].Count; row++)
            {
                var block = pending[column][row];
                if (block.MergeGroup != selected.MergeGroup) continue;
                if (row != 0 || block.Rule != BlockRule.Merge || block.Color != selected.Color ||
                    block.Remaining <= 0 || BlockMechanicCount(block) != 1 || block.InPipe ||
                    block.SwapGroup != 0 || IsCursedByAdjacentSource(column, row))
                    return false;
                members++;
            }
        return members == 3;
    }

    private void DispatchMergedGroup(int lane)
    {
        if (!CanMergeGroup(lane, 0) || FindOpenBay() == Empty)
            throw new InvalidOperationException("Merge group is not ready.");
        var group = pending[lane][0].MergeGroup;
        var color = pending[lane][0].Color;
        var queueOrigin = PendingAircraftPosition(lane, 0);
        var ammo = 0;
        var collectorOpened = false;
        for (var columnIndex = 0; columnIndex < pending.Length; columnIndex++)
        {
            var column = pending[columnIndex];
            if (column.Count == 0 || column[0].MergeGroup != group) continue;
            ammo += column[0].Remaining;
            collectorOpened |= RecordCollectorPlane(column[0]);
            RemovePendingAircraft(columnIndex, 0);
        }
        LaunchPendingAircraft(new AntBlock(color, ammo), queueOrigin);
        if (collectorOpened) RefreshOutside();
    }

    private void ClearMergeGroup(int group)
    {
        if (group <= 0) return;
        foreach (var column in pending)
            for (var row = 0; row < column.Count; row++)
            {
                var block = column[row];
                if (block.MergeGroup != group) continue;
                block.MergeGroup = 0;
                if (block.Rule == BlockRule.Merge) block.Rule = BlockRule.Normal;
                column[row] = block;
            }
    }
}
