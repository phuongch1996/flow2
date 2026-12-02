using System.Collections.Generic;

public sealed partial class PantryGameplay
{
    private int FindIndependentPlainPixel(int blockedColor, bool unexposedOnly)
    {
        var width = Size + 2;
        var visited = new bool[width * width];
        var nodes = new Queue<int>();
        nodes.Enqueue(0); visited[0] = true;
        while (nodes.Count > 0)
        {
            var node = nodes.Dequeue();
            for (var direction = 0; direction < 4; direction++)
            {
                if ((direction == 0 && node % width == 0) || (direction == 1 && node % width == width - 1) ||
                    (direction == 2 && node < width) || (direction == 3 && node >= visited.Length - width)) continue;
                var next = node + (direction == 0 ? -1 : direction == 1 ? 1 : direction == 2 ? -width : width);
                if (visited[next]) continue;
                var x = next % width; var y = next / width;
                if (x > 0 && x <= Size && y > 0 && y <= Size)
                {
                    var cell = (y - 1) * Size + x - 1;
                    if (board[cell] == blockedColor || pixelRules[cell] == PixelRule.Lake ||
                        IsWoodCovered(cell) || IsCaveCovered(cell) || IsIceCovered(cell)) continue;
                }
                visited[next] = true;
                nodes.Enqueue(next);
            }
        }
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] != Empty && board[cell] != blockedColor && PixelOwner(cell) == cell &&
                pixelRules[cell] == PixelRule.Normal && (!unexposedOnly || !IsExposed(cell)) && pixelHp[cell] > 0 && !IsWoodCovered(cell) && !IsCaveCovered(cell) && !IsIceCovered(cell) &&
                visited[(cell / Size + 1) * width + cell % Size + 1]) return cell;
        return Empty;
    }
}
