using System;

public sealed partial class PantryGameplay
{
    private bool[] hiddenKeyRevealed;

    private void ResetHiddenKeys()
    {
        hiddenKeyRevealed = null;
        campaignKeyColors = null;
    }

    private bool IsHiddenKeyConcealed(int cell) => pixelRules[cell] == PixelRule.HiddenKey &&
        (hiddenKeyRevealed == null || !hiddenKeyRevealed[cell]);

    private PixelRule DisplayPixelRule(int cell) => pixelRules[cell] == PixelRule.HiddenKey ?
        (IsHiddenKeyConcealed(cell) ? PixelRule.Hidden : PixelRule.Key) : pixelRules[cell];

    private void RevealHiddenKeys()
    {
        if (hiddenKeyRevealed == null) return;
        for (var cell = 0; cell < board.Length; cell++)
            if (IsHiddenKeyConcealed(cell) && board[cell] != Empty && IsExposed(cell) &&
                !IsWoodCovered(cell) && !IsCaveCovered(cell) && !IsIceCovered(cell))
            {
                AddMechanicEffect(MechanicEffectKind.Reveal, cell, BlockColor(board[cell]));
                hiddenKeyRevealed[cell] = true;
                boardTextureDirty = true;
            }
    }

    private void ApplyReferenceHiddenKeys()
    {
        if (HasRule("HiddenKey")) PlaceHiddenKeyAndLock();
    }

    private void PlaceHiddenKeyAndLock()
    {
        RefreshOutside();
        var knife = Array.FindIndex(pixelRules, rule => rule == PixelRule.Knife);
        var forbiddenColor = knife >= 0 && IsExposed(knife) ? board[knife] : Empty;
        var requiredColor = Empty;
        if (knife >= 0 && !IsExposed(knife))
            foreach (var column in pending)
                foreach (var plane in column)
                    if (plane.Rule == BlockRule.Wrapped) requiredColor = plane.Color;
        // Only a column tail is locked, so all other planes/tools stay ahead of
        // the new lock. Its key must be buried, but reachable without clearing
        // this aircraft's color, water, wood or closed caves.
        for (var lane = 0; lane < pending.Length; lane++)
        {
            var row = pending[lane].Count - 1;
            if (row < 0 || !IsPlainWrapAircraft(pending[lane][row])) continue;
            var color = pending[lane][row].Color;
            if (color == forbiddenColor || (requiredColor != Empty && color != requiredColor)) continue;
            var key = FindIndependentPlainPixel(pending[lane][row].Color, true);
            if (key == Empty) continue;
            AssignHiddenKeyAndLock(key, lane, row);
            return;
        }
        // Keep an exposed knife's cutter color usable. For a deferred knife,
        // lock only its wrapped color (which that knife never needs). If no
        // suitable tail exists, move one ammo point into a new locked tail;
        // other queue positions and their mechanics remain intact.
        for (var lane = 0; lane < pending.Length; lane++)
            for (var row = 0; row < pending[lane].Count; row++)
            {
                var source = pending[lane][row];
                if (source.Remaining < 2 || source.Color == forbiddenColor ||
                    (requiredColor != Empty && source.Color != requiredColor) ||
                    (!IsPlainWrapAircraft(source) && !(requiredColor != Empty && source.Rule == BlockRule.Wrapped))) continue;
                var key = FindIndependentPlainPixel(source.Color, true);
                if (key == Empty) continue;
                source.Remaining--;
                pending[lane][row] = source;
                pending[lane].Add(new AntBlock(source.Color, 1));
                AssignHiddenKeyAndLock(key, lane, pending[lane].Count - 1);
                return;
            }
        throw new InvalidOperationException("No independent hidden key / lock placement in level " + level);
    }

    private void AssignHiddenKeyAndLock(int key, int lane, int row)
    {
        if (campaignKeyColors == null)
        {
            campaignKeyColors = new int[board.Length];
            Array.Fill(campaignKeyColors, -1);
        }
        hiddenKeyRevealed = new bool[board.Length];
        // A separate code cannot consume one of the extracted key/lock pairs.
        var code = 10000 + level;
        var block = pending[lane][row];
        block.LockColor = code;
        block.LockCount = 1;
        pending[lane][row] = block;
        campaignKeyColors[key] = code;
        pixelRules[key] = PixelRule.HiddenKey;
        boardTextureDirty = true;
    }
}
