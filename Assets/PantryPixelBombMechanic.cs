using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private readonly List<int> pendingBombBlasts = new List<int>();

    private bool ResolvePixelBombs()
    {
        if (pendingBombBlasts.Count == 0) return false;
        // Blasts can trigger neighboring bombs. Each shell was removed when
        // its blast was queued, so overlapping blasts can never charge it twice.
        for (var blast = 0; blast < pendingBombBlasts.Count; blast++)
        {
            var origin = pendingBombBlasts[blast];
            AddMechanicEffect(MechanicEffectKind.Bomb, origin, new Color32(255, 186, 55, 255));
            AddPixelImpact(WorkerDestination(origin), new Color32(255, 186, 55, 255), true, 2.4f);
            var x = origin % Size;
            var y = origin / Size;
            for (var row = Mathf.Max(0, y - 1); row <= Mathf.Min(Size - 1, y + 1); row++)
                for (var column = Mathf.Max(0, x - 1); column <= Mathf.Min(Size - 1, x + 1); column++)
                {
                    var cell = row * Size + column;
                    if (CanBombDestroy(cell)) DestroyPixelWithAmmo(cell);
                }
        }
        pendingBombBlasts.Clear();
        return true;
    }

    private bool CanBombDestroy(int cell) => board[cell] != Empty && PixelOwner(cell) == cell &&
        (pixelRules[cell] == PixelRule.Normal || pixelRules[cell] == PixelRule.Bomb ||
            pixelRules[cell] == PixelRule.Symmetric) &&
        !IsWoodCovered(cell) && !IsCaveCovered(cell) && !IsIceCovered(cell) && !IsVineCovered(cell);

    private void DrawPixelBomb(int cell, Rect bounds)
    {
        PaintMechanic(bounds, "30", BlockColor(board[cell]));
    }
}
