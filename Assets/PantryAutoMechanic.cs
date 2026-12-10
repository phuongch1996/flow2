using System;

public sealed partial class PantryGameplay
{
    private void ApplyReferenceAutoPlanes()
    {
        if (!HasRule("AutoBox")) return;
        // Mark an existing ordinary plane without changing ammo, order or another
        // mechanic. Prefer the second row so its first launch follows a selection.
        var maxRows = 0;
        foreach (var column in pending) maxRows = Math.Max(maxRows, column.Count);
        for (var pass = 0; pass < Math.Max(2, maxRows); pass++)
        {
            var row = pass == 0 ? 1 : pass == 1 ? 0 : pass;
            for (var lane = 0; lane < pending.Length; lane++)
            {
                if (row >= pending[lane].Count) continue;
                var block = pending[lane][row];
                if (block.Remaining <= 0 || BlockMechanicCount(block) != 0 || block.InPipe ||
                    block.MergeGroup != 0 || block.SwapGroup != 0) continue;
                MarkBlock(lane, row, BlockRule.Auto);
                return;
            }
        }
        throw new InvalidOperationException("No ordinary aircraft for AUTO in level " + level);
    }

    private bool CanAutoLaunch(int lane) => pending[lane].Count > 0 &&
        pending[lane][0].Rule == BlockRule.Auto && CanTransferBlockCore(lane, 0, true);

    private void TryDispatchAuto()
    {
        if (levelCleared) return;
        // One launch is one selection. Re-scan after every launch: it can thaw a
        // plane, toggle a switch, move a swap pair or reveal another AUTO head.
        // Left-to-right priority makes simultaneous ready heads deterministic.
        while (FindOpenBay() != Empty)
        {
            var lane = -1;
            for (var column = 0; column < pending.Length; column++)
                if (CanAutoLaunch(column) && (lane < 0 || AircraftColumn(column) < AircraftColumn(lane)))
                    lane = column;
            if (lane == -1) break;
            DispatchBlock(lane, 0);
            OnBlockDispatched(lane, BlockRule.Auto);
            Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
            hasTargets = true;
            lost = false;
        }
    }
}
