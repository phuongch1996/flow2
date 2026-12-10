public sealed partial class PantryGameplay
{
    private void FitCampaignFreezeToQueue()
    {
        // Native aircraft inventories keep the published countdown values.
        if (IsReferenceBoard && PantryFullFrameLevels.HasNativeMechanics(level)) return;
        if (!HasRule("FrozenBox") || HasRule("SwapBoxes") || conveyorLanes != null)
            return;

        // Prove a FIFO freeze cycle before changing a timer. This forecast
        // ignores other blockers and tray limits, but LINK and Merge still
        // count as one launch, just as they do in OnBlockDispatched.
        var rows = new int[pending.Length];
        var turns = 0;
        while (true)
        {
            var progressed = false;
            for (var lane = 0; lane < pending.Length; lane++)
            {
                if (rows[lane] >= pending[lane].Count) continue;
                var block = pending[lane][rows[lane]];
                if (block.FrozenRemaining > turns || !AdvanceForecastGroup(rows, lane, block)) continue;
                rows[lane]++;
                if (block.Remaining > 0) turns++;
                progressed = true;
            }
            if (progressed) continue;

            var blockedLane = -1;
            var shortestTimer = int.MaxValue;
            for (var lane = 0; lane < pending.Length; lane++)
            {
                if (rows[lane] >= pending[lane].Count) continue;
                var timer = pending[lane][rows[lane]].FrozenRemaining;
                if (timer <= turns || timer >= shortestTimer) continue;
                shortestTimer = timer;
                blockedLane = lane;
            }
            if (blockedLane < 0) return;

            // Unlock the nearest-to-thaw head at the point where the last
            // available launch would otherwise leave every lane blocked.
            var row = rows[blockedLane];
            var thawing = pending[blockedLane][row];
            thawing.FrozenRemaining = turns;
            pending[blockedLane][row] = thawing;
        }
    }

    private bool AdvanceForecastGroup(int[] rows, int lane, AntBlock block)
    {
        if (block.LinkGroup > 0)
        {
            int partnerLane = FindLinkedPartnerLane(lane, block, rows);
            if (partnerLane == Empty) return false;
            rows[partnerLane]++;
        }
        else if (block.MergeGroup > 0)
        {
            var matchingHeads = 0;
            for (var column = 0; column < pending.Length; column++)
                if (rows[column] < pending[column].Count && pending[column][rows[column]].MergeGroup == block.MergeGroup)
                    matchingHeads++;
            if (matchingHeads != 3) return false;
            for (var column = 0; column < pending.Length; column++)
                if (column != lane && rows[column] < pending[column].Count &&
                    pending[column][rows[column]].MergeGroup == block.MergeGroup)
                    rows[column]++;
        }
        return true;
    }
}
