using System;

public sealed partial class PantryGameplay
{
    // All six space pictures keep the APK's complete aircraft metadata.
    private void ApplyFullFrameTargets() => ApplyNativeFullFrameAircraft();

    private void ApplyNativeFullFrameAircraft()
    {
        var native = PantryFullFrameLevels.Metadata(level);
        for (int lane = 0; lane < pending.Length; lane++)
            for (int row = 0; row < pending[lane].Count; row++)
            {
                var info = native.lanes[lane].planes[row];
                var block = pending[lane][row];
                if (info.hidden) block.Rule = BlockRule.Hidden;
                block.FrozenRemaining = info.frozen;
                block.LinkGroup = info.link;
                block.InPipe = info.pipe > 0;
                block.PipeGroup = info.pipe;
                block.PipeOrder = info.order;
                pending[lane][row] = block;
            }
        if (native.hiddenPixels != null)
        {
            // Keep the native count per source channel on the new illustration.
            var shape = Array.ConvertAll(board, color => color != Empty);
            var order = PantryLevelCatalog.GetPeelOrder(shape, Size);
            foreach (var hidden in native.hiddenPixels)
            {
                int left = hidden.count;
                for (int i = order.Count - 1; i >= 0 && left > 0; i--)
                {
                    int cell = order[i];
                    if (board[cell] != hidden.color || pixelRules[cell] != PixelRule.Normal) continue;
                    pixelRules[cell] = PixelRule.Hidden;
                    // The smaller art has fewer logical cells, each carrying
                    // several native shots. Conceal equivalent HP where possible.
                    left -= pixelHp[cell];
                }
                // A rare source channel may have fewer visible cells than the
                // native hidden quantity; its existing HP remains unchanged.
            }
        }

    }
}
