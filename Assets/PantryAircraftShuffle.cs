using System;
using System.Collections.Generic;

public sealed partial class PantryGameplay
{
    private readonly Random dealRandom = new Random();
    private (bool Practice, int Level, int Part) lastDealKey;
    private AntBlock[] lastDeal;
    private bool mirrorAircraftLanes;
    private int aircraftColumnOffset;
    private int AircraftColumn(int lane)
    {
        int column = (lane + aircraftColumnOffset) % pending.Length;
        return mirrorAircraftLanes ? pending.Length - 1 - column : column;
    }

    private void ShuffleAircraftForAttempt()
    {
        // These smaller scenes ship a constructive launch sequence. Randomize
        // its screen direction without moving planes ahead of required colors.
        if (IsReferenceBoard && PantryCampaignBoard.IsFullFrame(level))
        {
            // Level55 keeps the APK's four columns in their published order.
            mirrorAircraftLanes = level == 55 || PantryFullFrameLevels.HasNativeMechanics(level) ? false : !mirrorAircraftLanes;
            aircraftColumnOffset = 0;
            return;
        }
        var slots = new List<(int Lane, int Row)>();
        var original = new List<AntBlock>();
        var firstLinkSlot = new Dictionary<int, int>();
        var pairs = new List<(int A, int B)>();
        var maxRows = 0;
        foreach (var lane in pending) maxRows = Math.Max(maxRows, lane.Count);
        for (var row = 0; row < maxRows; row++)
        for (var lane = 0; lane < pending.Length; lane++)
        {
            if (row >= pending[lane].Count) continue;
            var plane = pending[lane][row];
            if (plane.LinkGroup > 0)
            {
                if (firstLinkSlot.TryGetValue(plane.LinkGroup, out int first)) pairs.Add((first, slots.Count));
                else firstLinkSlot.Add(plane.LinkGroup, slots.Count);
                plane.LinkGroup = 0;
                if (plane.Rule == BlockRule.Linked) plane.Rule = BlockRule.Normal;
            }
            slots.Add((lane, row));
            original.Add(plane);
        }

        var key = (practice, level, part);
        var previous = key == lastDealKey && lastDeal?.Length == slots.Count ? lastDeal : null;
        IReadOnlyList<AntBlock> prior = previous == null ? original : previous;
        var pools = new List<List<int>>();
        var linkSwaps = IsReferenceBoard ? AuthoredLinkSwaps(level) : null;
        bool skyOpening = IsReferenceBoard && level <= 10 && pairs.Count == 0 &&
            original.TrueForAll(p => p.MergeGroup == 0 && p.SwapGroup == 0 && !p.InPipe &&
                (p.Rule == BlockRule.Hidden ? BlockMechanicCount(p) == 1 : BlockMechanicCount(p) == 0));
        bool hasHiddenOpening = skyOpening && original.Exists(p => p.Rule == BlockRule.Hidden);
        int firstRun = 0;
        if (skyOpening)
            while (firstRun < original.Count && original[firstRun].Color == original[0].Color) firstRun++;
        else if (linkSwaps == null) CollectDealPools(slots, original, pools);

        int[] best = null;
        int bestScore = -1;
        int offset = linkSwaps == null ? 0 : dealRandom.Next(linkSwaps.Length);
        for (int attempt = 0; attempt < (linkSwaps?.Length ?? 12); attempt++)
        {
            var order = new int[slots.Count];
            for (var i = 0; i < order.Length; i++) order[i] = i;
            if (skyOpening) DealOpening(slots, order, firstRun, hasHiddenOpening);
            else if (linkSwaps != null)
            {
                var swap = linkSwaps[(offset + attempt) % linkSwaps.Length];
                int a = slots.IndexOf((swap.A, swap.Row)), b = slots.IndexOf((swap.B, swap.Row));
                (order[a], order[b]) = (order[b], order[a]);
            }
            else foreach (var pool in pools)
                for (int i = pool.Count - 1; i > 0; i--)
                {
                    int a = pool[i], b = pool[dealRandom.Next(i + 1)];
                    (order[a], order[b]) = (order[b], order[a]);
                }

            int score = 0;
            // Compare unordered pairs so reversing the same colors earns no LINK bonus.
            foreach (var pair in pairs)
            {
                int a = original[order[pair.A]].Color, b = original[order[pair.B]].Color;
                int oldA = prior[pair.A].Color, oldB = prior[pair.B].Color;
                if (!(a == oldA && b == oldB || a == oldB && b == oldA))
                    score += slots[pair.A].Row == 0 && slots[pair.B].Row == 0 ? 24 : 6;
            }
            for (int i = 0; i < order.Length; i++)
            {
                var before = prior[i];
                var after = original[order[i]];
                if (before.Equals(after)) continue;
                int weight = slots[i].Row < MaxVisibleLaneRows ? 3 : 1;
                score += before.Color == after.Color ? weight : 2 * weight;
            }
            if (score <= bestScore) continue;
            bestScore = score;
            best = order;
        }
        int priorPairColumn = Math.Min(AircraftColumn(0), AircraftColumn(1));
        if (bestScore == 0) mirrorAircraftLanes = previous == null ? dealRandom.Next(2) == 0 : !mirrorAircraftLanes;
        else mirrorAircraftLanes = !skyOpening && dealRandom.Next(2) == 0;
        aircraftColumnOffset = 0;
        // Slide both LINK columns together. A belt or curse needs its original neighbors.
        if (pending.Length > 2 && conveyorLanes == null && !original.Exists(p => p.Rule == BlockRule.Curse) &&
            pairs.Count > 0 && !slots.Exists(slot => slot.Lane > 1 && pending[slot.Lane][slot.Row].LinkGroup > 0))
        {
            int positions = pending.Length - 1;
            int left = previous == null ? dealRandom.Next(positions) :
                (priorPairColumn + 1 + dealRandom.Next(positions - 1)) % positions;
            aircraftColumnOffset = mirrorAircraftLanes ? positions - 1 - left : left;
        }
        lastDealKey = key;
        lastDeal = new AntBlock[slots.Count];
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            var plane = original[best[i]];
            lastDeal[i] = plane;
            // The link belongs to these two queue positions in the finished deal.
            var template = pending[slot.Lane][slot.Row];
            plane.LinkGroup = template.LinkGroup;
            if (template.Rule == BlockRule.Linked) plane.Rule = BlockRule.Linked;
            pending[slot.Lane][slot.Row] = plane;
        }
    }

    // Assign the published shot sequence to random columns, in chronological
    // order within each column. Its original winning dispatch order still exists.
    private void DealOpening(List<(int Lane, int Row)> slots, int[] order, int firstRun, bool keepFrontRow)
    {
        var next = new int[pending.Length];
        var destinations = new List<int>[pending.Length];
        for (int lane = 0; lane < pending.Length; lane++) destinations[lane] = new List<int>();
        var lanes = new int[slots.Count];
        for (int i = 0; i < slots.Count; i++)
        {
            lanes[i] = slots[i].Lane;
            destinations[lanes[i]].Add(i);
        }
        for (int i = lanes.Length - 1; i > 0; i--)
        {
            // Keep the original heads above all buried question marks. A hidden
            // plane reveals itself as soon as it becomes the head of its column.
            int first = keepFrontRow && i >= pending.Length ? pending.Length : 0;
            int other = dealRandom.Next(first, i + 1);
            (lanes[i], lanes[other]) = (lanes[other], lanes[i]);
        }
        // Reserve a column head for the second color if the leading run fits
        // in the other columns (the first mission starts with ten blue planes).
        int reserve = dealRandom.Next(pending.Length);
        if (!keepFrontRow && firstRun < lanes.Length && lanes.Length - destinations[reserve].Count >= firstRun)
        {
            int nextOther = firstRun;
            for (int i = 0; i < firstRun; i++)
                if (lanes[i] == reserve)
                {
                    while (lanes[nextOther] == reserve) nextOther++;
                    (lanes[i], lanes[nextOther]) = (lanes[nextOther], lanes[i]);
                }
            int firstReserved = Array.IndexOf(lanes, reserve, firstRun);
            (lanes[firstRun], lanes[firstReserved]) = (lanes[firstReserved], lanes[firstRun]);
        }
        for (int source = 0; source < lanes.Length; source++)
        {
            int lane = lanes[source];
            order[destinations[lane][next[lane]++]] = source;
        }
    }

    private void CollectDealPools(List<(int Lane, int Row)> slots, List<AntBlock> planes, List<List<int>> pools)
    {
        // Keep aircraft needed to unlock the board in their authored queue positions.
        var protectedColors = new bool[counts.Length];
        void ProtectCell(int cell)
        {
            if (board[cell] >= 0) protectedColors[board[cell]] = true;
        }
        for (int cell = 0; cell < board.Length; cell++)
            if (pixelRules[cell] is PixelRule.Key or PixelRule.HiddenKey or PixelRule.Knife or PixelRule.Hammer)
                ProtectCell(cell);
        foreach (var cave in pixelCaves)
        {
            foreach (int cell in cave.Blockers) ProtectCell(cell);
            if (cave.CollectorColors != null)
                foreach (int color in cave.CollectorColors) protectedColors[color] = true;
        }
        foreach (var ice in iceCovers)
            foreach (int cell in ice.Borders) ProtectCell(cell);
        if (fortressGuards != null)
            foreach (int cell in fortressGuards) ProtectCell(cell);

        var exposed = new bool[counts.Length];
        for (int cell = 0; cell < board.Length; cell++)
            if (board[cell] >= 0 && IsExposed(cell) && !IsCaveCovered(cell) && CanEat(PixelOwner(cell), BlockRule.Normal))
                exposed[board[cell]] = true;

        // Any row in a neighboring column can come alongside a curse as planes launch.
        // Keep those columns intact so the curse still affects the same aircraft.
        var curseNeighbors = new bool[pending.Length];
        for (int lane = 0; lane < pending.Length; lane++)
            if (pending[lane].Exists(plane => plane.Rule == BlockRule.Curse))
            {
                if (lane > 0) curseNeighbors[lane - 1] = true;
                if (lane + 1 < pending.Length) curseNeighbors[lane + 1] = true;
            }
        var rows = new Dictionary<(int Row, bool Exposed, BlockRule Rule), List<int>>();
        var linkRows = new Dictionary<(int Section, bool Exposed), List<int>>();
        var linkedHeads = new List<int>();
        bool openingPair = false;
        for (int i = 0; i < planes.Count; i++)
        {
            var plane = planes[i];
            if (plane.Remaining <= 0 || plane.Color < 0 || plane.InPipe) continue;
            bool plain = BlockMechanicCount(plane) == 0;
            bool hidden = plane.Rule == BlockRule.Hidden && BlockMechanicCount(plane) == 1;
            if (!plain && !hidden) continue;
            var slot = slots[i];
            bool link = pending[slot.Lane][slot.Row].LinkGroup > 0;
            if (slot.Row == 0 && plain && (link || !curseNeighbors[slot.Lane]) && CanTransferBlock(slot.Lane, 0))
            {
                linkedHeads.Add(i);
                openingPair |= link;
            }
            if (protectedColors[plane.Color]) continue;
            // LINK occupies the same slots after the deal, so exchanging two LINK
            // occupants cannot change which ordinary planes receive an adjacent curse.
            if (plain && link)
                AddToPool(linkRows, (slot.Row / MaxVisibleLaneRows, exposed[plane.Color]), i);
            if (!curseNeighbors[slot.Lane])
                AddToPool(rows, (slot.Row, exposed[plane.Color], plane.Rule), i);
        }
        pools.AddRange(rows.Values);
        pools.AddRange(linkRows.Values);
        // A required key or collector color may exchange heads with an opening
        // pair: it is still launchable on the first turn. Never bury it in a queue.
        if (openingPair) pools.Add(linkedHeads);
    }

    private static void AddToPool<TKey>(Dictionary<TKey, List<int>> groups, TKey key, int slot)
    {
        if (!groups.TryGetValue(key, out var group)) groups.Add(key, group = new List<int>());
        group.Add(slot);
    }
}
