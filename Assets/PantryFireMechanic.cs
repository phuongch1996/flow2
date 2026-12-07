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
}
