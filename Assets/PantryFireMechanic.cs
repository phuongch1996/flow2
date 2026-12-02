using UnityEngine;

public sealed partial class PantryGameplay
{
    private bool IsFireIntroduction => IsReferenceBoard ? level == 421 : lesson == Lesson.FireAnts;

    private bool IsFireChannel(int color) => IsFireIntroduction ? color == 1 :
        IsReferenceBoard && color >= 0 && color < referenceProfile.Colors.Length &&
        referenceProfile.Colors[color].SourceColor == PantryReferenceStats.Fire;

    private void ApplyFireRules(int color)
    {
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] == color) pixelRules[cell] = PixelRule.Ice;
        for (var lane = 0; lane < pending.Length; lane++)
            for (var row = 0; row < pending[lane].Count; row++)
                if (pending[lane][row].Color == color) MarkBlock(lane, row, BlockRule.Fire);
    }

    private void DrawFireMark(Rect bounds)
    {
        var unit = bounds.width / 7f;
        Fill(new Rect(bounds.x + 3 * unit, bounds.y, 2 * unit, 3 * unit), new Color32(247, 91, 41, 255));
        Fill(new Rect(bounds.x + unit, bounds.y + 2 * unit, 5 * unit, 4 * unit), new Color32(247, 91, 41, 255));
        Fill(new Rect(bounds.x + 2 * unit, bounds.y + 4 * unit, 3 * unit, 3 * unit), new Color32(255, 205, 81, 255));
        Fill(new Rect(bounds.x + 3 * unit, bounds.y + 5 * unit, unit, 2 * unit), Paper);
    }
}
