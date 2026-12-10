using System.Collections.Generic;
using System.IO;

public sealed partial class PantryGameplay
{
    // Column orders index the reconstructed aircraft in original column order.
    // Both layouts expose enough outer-color ammo before the next LINK pair.
    private static readonly int[][] LinkOpening83 =
    {
        new[] { 6, 22, 7, 2, 0, 13, 10, 35, 3, 26, 1, 11, 24, 31, 4, 14 },
        new[] { 8, 23, 27, 19, 33, 17, 30, 36, 20, 18, 12, 15, 21, 16 },
        new[] { 5, 9, 25, 28, 32, 34, 29, 37 }
    };

    private static readonly int[][] LinkOpening88 =
    {
        new[] { 4, 24, 25, 0, 1, 22, 2, 23, 20, 8, 9, 18 },
        new[] { 3, 6, 5, 10, 11, 12, 17, 28, 19, 27, 13 },
        new[] { 14, 16, 26, 21, 7, 15 }
    };

    // Each exchange preserves the FIFO solution of its authored opening.
    // Exchange the aircraft before attaching the links at their queue positions.
    private static readonly (int Row, int A, int B)[] LinkSwaps83 = { (3, 0, 2), (4, 0, 1), (9, 0, 1), (12, 0, 1) };
    private static readonly (int Row, int A, int B)[] LinkSwaps88 = { (3, 0, 2), (3, 1, 2), (4, 0, 2), (5, 1, 2), (6, 0, 1) };
    private static (int Row, int A, int B)[] AuthoredLinkSwaps(int number) =>
        number == 83 ? LinkSwaps83 : number == 88 ? LinkSwaps88 : null;

    // Authored full-frame missions have smaller inventories. Keep their proven
    // order and attach the pair to neighboring queue heads instead of looking
    // for capacities extracted from the previous, much denser picture.
    private void ApplyCompositionLinkedPair()
    {
        if (!HasRule("LinkedBoxes")) return;
        var rows = 0;
        foreach (var lane in pending) rows = System.Math.Max(rows, lane.Count);
        for (var row = 0; row < rows; row++)
        {
            for (var lane = 0; lane + 1 < pending.Length; lane++)
            {
                if (row >= pending[lane].Count || row >= pending[lane + 1].Count) continue;
                var first = pending[lane][row];
                var second = pending[lane + 1][row];
                if (first.Remaining <= 0 || second.Remaining <= 0 || first.InPipe || second.InPipe ||
                    BlockMechanicCount(first) != 0 || BlockMechanicCount(second) != 0) continue;
                first.LinkGroup = second.LinkGroup = 1;
                pending[lane][row] = first;
                pending[lane + 1][row] = second;
                return;
            }
        }
        throw new InvalidDataException("No aligned aircraft for LINK in full-frame level " + level);
    }

    private void ApplyLinkOpening()
    {
        var order = level == 83 ? LinkOpening83 : level == 88 ? LinkOpening88 : null;
        if (order == null) return;
        var planes = new List<AntBlock>();
        foreach (var lane in pending) planes.AddRange(lane);
        var expectedPlanes = 0;
        foreach (var column in order) expectedPlanes += column.Length;
        if (pending.Length != order.Length || planes.Count != expectedPlanes)
            throw new InvalidDataException("LINK opening no longer matches the queue in level " + level);

        for (var column = 0; column < order.Length; column++)
        {
            pending[column].Clear();
            foreach (var index in order[column])
                pending[column].Add(planes[index]);
        }
    }
}
