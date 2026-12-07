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
