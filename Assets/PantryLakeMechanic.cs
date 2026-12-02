using System;
using System.Collections.Generic;

public sealed partial class PantryGameplay
{
    private IEnumerable<int> LakeNeighbors(int cell)
    {
        if (cell % Size > 0) yield return cell - 1;
        if (cell % Size + 1 < Size) yield return cell + 1;
        if (cell >= Size) yield return cell - Size;
        if (cell + Size < board.Length) yield return cell + Size;
    }

    private bool IsLakeLandPixel(int cell) => board[cell] != Empty && PixelOwner(cell) == cell &&
        pixelRules[cell] == PixelRule.Normal && pixelHp[cell] > 0 &&
        !IsWoodCovered(cell) && !IsCaveCovered(cell) && !IsIceCovered(cell);

    private void AddLakeCells(int[] cells)
    {
        if (cells == null || cells.Length == 0) throw new ArgumentException("Lake must contain water cells.");
        var unique = new HashSet<int>();
        foreach (var cell in cells)
            if (cell < 0 || cell >= board.Length || board[cell] != Empty || pixelHp[cell] != 0 ||
                pixelRules[cell] != PixelRule.Normal || IsWoodCovered(cell) || IsCaveCovered(cell) || !unique.Add(cell))
                throw new ArgumentException("Lake must use unoccupied, unprotected cells.");
        foreach (var cell in cells) pixelRules[cell] = PixelRule.Lake;
        RefreshOutside();
    }

    private void ApplyReferenceLakes()
    {
        if (!HasRule("Lake")) return;
        if (level == 381)
        {
            // A U-shaped pool blocks the top pixel. Clearing its matching dry
            // neighbor below opens the only route into the inlet.
            AddLakeCells(new[] { 2 * Size + 3, 2 * Size + 4, 2 * Size + 5,
                3 * Size + 3, 3 * Size + 5 });
        }
        else PlaceGeneratedLake();
    }

    private void PlaceGeneratedLake()
    {
        RefreshOutside();
        var exposed = new bool[board.Length];
        for (var cell = 0; cell < board.Length; cell++)
            exposed[cell] = board[cell] != Empty && IsExposed(cell);
        // Close an existing target's water-side approaches, while retaining every
        // other exposed target and a reachable same-color neighbor on dry land.
        // Thus the lake creates an ordering step without demanding a later color.
        for (var target = 0; target < board.Length; target++)
        {
            if (!exposed[target] || !IsLakeLandPixel(target) || IsIceBorderPixel(target) || target % Size == 0 ||
                target % Size == Size - 1 || target < Size || target >= board.Length - Size) continue;
            var cells = new List<int>();
            foreach (var neighbor in LakeNeighbors(target))
                if (board[neighbor] == Empty && pixelRules[neighbor] == PixelRule.Normal &&
                    !IsWoodCovered(neighbor) && !IsCaveCovered(neighbor) && IsExposed(neighbor))
                    cells.Add(neighbor);
            if (cells.Count == 0 || cells.Count > 3) continue;
            AddLakeCells(cells.ToArray());
            var valid = !IsExposed(target);
            for (var cell = 0; cell < board.Length && valid; cell++)
                if (cell != target && exposed[cell] && !IsExposed(cell)) valid = false;
            var dryApproach = false;
            foreach (var neighbor in LakeNeighbors(target))
                if (IsLakeLandPixel(neighbor) && board[neighbor] == board[target] && IsExposed(neighbor))
                    dryApproach = true;
            if (valid && dryApproach) return;
            foreach (var cell in cells) pixelRules[cell] = PixelRule.Normal;
            RefreshOutside();
        }
        throw new InvalidOperationException("No safe lake approach in level " + level);
    }
}
