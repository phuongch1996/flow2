using UnityEngine;

public sealed partial class PantryGameplay
{
    private (int First, int Second)[] symmetricPairs;

    private void SetSymmetricPairs((int First, int Second)[] pairs)
    {
        symmetricPairs = pairs;
        if (pairs == null) return;
        foreach (var pair in pairs)
        {
            pixelRules[pair.First] = PixelRule.Symmetric;
            pixelRules[pair.Second] = PixelRule.Symmetric;
        }
    }

    private void ApplyReferenceSymmetricPixels()
    {
        if (!HasRule("SymmetricPixel")) return;
        RefreshOutside();
        var first = Empty;
        var second = Empty;
        var distance = -1;
        for (var cell = 0; cell < board.Length; cell++)
        {
            if (!CanPairSymmetricPixel(cell)) continue;
            if (first == Empty)
            {
                first = cell;
                continue;
            }
            if (board[cell] == board[first]) continue;
            var separation = Mathf.Abs(cell % Size - first % Size) + Mathf.Abs(cell / Size - first / Size);
            if (separation <= distance) continue;
            second = cell;
            distance = separation;
        }
        if (second == Empty) throw new System.InvalidOperationException("No exposed color pair in level " + level);
        SetSymmetricPairs(new[] { (first, second) });
    }

    private bool CanPairSymmetricPixel(int cell) => board[cell] != Empty && PixelOwner(cell) == cell &&
        pixelRules[cell] == PixelRule.Normal && pixelHp[cell] == 1 && IsExposed(cell) &&
        !IsWoodCovered(cell) && !IsCaveCovered(cell) && !IsIceCovered(cell) && !IsVineCovered(cell) &&
        !IsCaveBorderPixel(cell) && !IsIceBorderPixel(cell);

    private void BreakSymmetricPartner(int cell)
    {
        foreach (var pair in symmetricPairs)
        {
            var partner = pair.First == cell ? pair.Second : pair.Second == cell ? pair.First : Empty;
            if (partner == Empty) continue;
            // DamagePixel has already cleared the triggering cell. A partner
            // breaking in turn therefore cannot trigger the same pair again.
            if (board[partner] != Empty)
            {
                AddMechanicEffect(MechanicEffectKind.Symmetric, cell, BlockColor(board[partner]), target: MechanicCellCenter(partner));
                DestroyPixelWithAmmo(partner);
            }
            return;
        }
    }

    private void DrawSymmetricPixels(Rect area)
    {
        if (symmetricPairs == null) return;
        for (var index = 0; index < symmetricPairs.Length; index++)
        {
            var pair = symmetricPairs[index];
            if (board[pair.First] == Empty || board[pair.Second] == Empty) continue;
            var code = (index + 1).ToString();
            DrawSymmetricMark(pair.First, area, code);
            DrawSymmetricMark(pair.Second, area, code);
        }
    }

    private void DrawSymmetricMark(int cell, Rect area, string code)
    {
        var point = CellPosition(cell);
        var pitch = CellPitch;
        var bounds = new Rect(point.x, point.y, pitch, pitch);
        if (!area.Overlaps(bounds)) return;
        var size = pitch * 0.62f;
        var badge = new Rect(bounds.center.x - size * 0.5f, bounds.center.y - size * 0.5f, size, size);
        PaintMechanic(badge, "31", fit: true);
        GUI.Label(badge, code, buttonStyle);
    }
}
