using UnityEngine;

public sealed partial class PantryGameplay
{
    private int PiercingDistance(int cell)
    {
        // Only ordinary pixels can be crossed or selected by a piercing shot.
        // The two-cell line must reach outside air without turning a corner.
        if (!IsPlainPiercingPixel(cell)) return Empty;
        var x = cell % Size;
        var y = cell / Size;
        var nearest = int.MaxValue;
        FindPiercingApproach(x, y, -1, 0, ref nearest);
        FindPiercingApproach(x, y, 1, 0, ref nearest);
        FindPiercingApproach(x, y, 0, -1, ref nearest);
        FindPiercingApproach(x, y, 0, 1, ref nearest);
        return nearest == int.MaxValue ? Empty : nearest;
    }

    private void FindPiercingApproach(int x, int y, int dx, int dy, ref int nearest)
    {
        var wallX = x + dx;
        var wallY = y + dy;
        if (wallX < 0 || wallX >= Size || wallY < 0 || wallY >= Size ||
            !IsPlainPiercingPixel(wallY * Size + wallX))
            return;
        var outside = (wallY + dy + 1) * RouteWidth + wallX + dx + 1;
        var distance = routeDistance[outside];
        if (distance >= 0) nearest = Mathf.Min(nearest, distance + 2);
    }

    private bool IsPlainPiercingPixel(int cell) => board[cell] != Empty && PixelOwner(cell) == cell &&
        pixelRules[cell] == PixelRule.Normal && !IsWoodCovered(cell) && !IsCaveCovered(cell) &&
        !IsIceCovered(cell) && !IsVineCovered(cell);

    private void ApplyReferencePiercingPlane()
    {
        if (!HasRule("Piercing")) return;
        RefreshOutside();
        var colors = new bool[counts.Length];
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] != Empty && !IsExposed(cell) && PiercingDistance(cell) >= 0)
                colors[board[cell]] = true;

        for (var row = 0; ; row++)
        {
            var hasRows = false;
            for (var lane = 0; lane < pending.Length; lane++)
            {
                if (row >= pending[lane].Count) continue;
                hasRows = true;
                var plane = pending[lane][row];
                if (plane.Remaining <= 0 || plane.InPipe || BlockMechanicCount(plane) != 0 || !colors[plane.Color])
                    continue;
                MarkBlock(lane, row, BlockRule.Piercing);
                return;
            }
            if (!hasRows) break;
        }
        throw new System.InvalidOperationException("No eligible piercing aircraft in level " + level);
    }

    private static readonly Color PiercingMarkColor = new Color32(167, 255, 247, 255);
}
