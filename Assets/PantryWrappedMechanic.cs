using System;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private bool IsPlainWrapAircraft(AntBlock block) => block.Remaining > 0 &&
        BlockMechanicCount(block) == 0 && !block.InPipe && block.MergeGroup == 0 && block.SwapGroup == 0;

    private void ApplyReferenceWrappedPlanes()
    {
        if (HasRule("WrappedBox")) PlaceWrappedPlaneAndKnife();
    }

    private void PlaceWrappedPlaneAndKnife()
    {
        RefreshOutside();
        for (var sourceLane = 0; sourceLane < pending.Length; sourceLane++)
        {
            if (pending[sourceLane].Count == 0 ||
                (!CanTransferBlock(sourceLane, 0) && !CanAutoLaunch(sourceLane))) continue;
            var source = pending[sourceLane][0];
            if (source.Color < 0 || source.Remaining <= 0) continue;
            var knife = Empty;
            var nearest = int.MaxValue;
            // Match the actual aircraft target ordering so this ready plane has
            // enough ammo to collect its knife before any wrapped plane is needed.
            for (var cell = 0; cell < board.Length; cell++)
            {
                if (board[cell] != source.Color || IsWoodCovered(cell) || IsCaveCovered(cell) || IsIceCovered(cell) ||
                    !CanEat(PixelOwner(cell), source.Rule)) continue;
                var distance = routeDistance[routeApproach[cell]];
                if (distance < 0 || distance >= nearest) continue;
                knife = cell;
                nearest = distance;
            }
            if (knife == Empty || PixelOwner(knife) != knife || pixelRules[knife] != PixelRule.Normal || pixelHp[knife] <= 0 ||
                pixelHp[knife] > source.Remaining) continue;
            var maxRows = 0;
            foreach (var column in pending) maxRows = Math.Max(maxRows, column.Count);
            for (var row = 0; row < maxRows; row++)
                for (var lane = 0; lane < pending.Length; lane++)
                {
                    if (row >= pending[lane].Count) continue;
                    var block = pending[lane][row];
                    if (block.Color == source.Color || !IsPlainWrapAircraft(block)) continue;
                    MarkBlock(lane, row, BlockRule.Wrapped);
                    pixelRules[knife] = PixelRule.Knife;
                    boardTextureDirty = true;
                    return;
                }
        }
        // Some mixed levels start with special targets and future-color heads.
        // Wrap only a column tail there: no other plane/tool goes behind it.
        // The knife must be reachable after other colors clear, even if every
        // pixel of the wrapped color, all water, wood and closed caves remain.
        for (var lane = 0; lane < pending.Length; lane++)
        {
            var row = pending[lane].Count - 1;
            if (row < 0 || !IsPlainWrapAircraft(pending[lane][row])) continue;
            var knife = FindIndependentPlainPixel(pending[lane][row].Color, false);
            if (knife == Empty) continue;
            MarkBlock(lane, row, BlockRule.Wrapped);
            pixelRules[knife] = PixelRule.Knife;
            boardTextureDirty = true;
            return;
        }
        throw new InvalidOperationException("No independent knife/wrapped aircraft placement in level " + level);
    }

    private void ReleaseWrappedPlanes()
    {
        foreach (var column in pending)
            for (var row = 0; row < column.Count; row++)
            {
                var block = column[row];
                if (block.Rule != BlockRule.Wrapped) continue;
                block.Rule = BlockRule.Normal;
                column[row] = block;
            }
        boardTextureDirty = true;
    }

    private void DrawAircraftWrap(Rect bounds)
    {
        Fill(new Rect(bounds.center.x - 20, bounds.y + 9, 40, 6), Paper);
        Fill(new Rect(bounds.center.x - 4, bounds.y + 3, 8, 23), Paper);
        Fill(new Rect(bounds.center.x - 2, bounds.y + 3, 2, 23), Sand);
        Fill(new Rect(bounds.center.x - 20, bounds.y + 11, 40, 2), Sand);
        Fill(new Rect(bounds.center.x - 6, bounds.y + 7, 12, 9), Soil);
        Fill(new Rect(bounds.center.x - 4, bounds.y + 9, 8, 5), Paper);
    }
}
