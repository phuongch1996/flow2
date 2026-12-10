using System;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Color ArmorImpactColor = new Color32(211, 224, 232, 255);
    private int[] armorAmmoRemaining;

    private bool IsArmorIntroduction => lesson == Lesson.PixelArmor;

    private void InitializePixelArmor(PantryLevelCatalog.Level data)
    {
        pixelHp = data.PixelPoints;
        armorAmmoRemaining = new int[counts.Length];
        // Reserve one shot per shield in the color's ammo budget. Those shots
        // can target either shield while core HP stays assigned to its own color.
        foreach (var cell in data.ArmoredPixels)
        {
            pixelRules[cell] = PixelRule.Armor;
            armorAmmoRemaining[board[cell]]++;
        }
        total = 0;
        foreach (var color in board)
            if (color != Empty) total++;
        remaining = total;
    }

    private bool HasArmorAmmo(int color) => armorAmmoRemaining != null && color >= 0 && armorAmmoRemaining[color] > 0;

    private void DamagePixelArmor(int cell, int paymentColor)
    {
        AddMechanicEffect(MechanicEffectKind.Armor, cell, ArmorImpactColor);
        counts[paymentColor]--;
        pixelHp[cell]--;
        pixelRules[cell] = PixelRule.Normal;
        boardTextureDirty = true;
    }

    private bool BreakArmorWithBooster(int cell)
    {
        var color = board[cell];
        if (!HasArmorAmmo(color))
            color = Array.FindIndex(armorAmmoRemaining, ammo => ammo > 0);
        if (color == Empty) return false;
        armorAmmoRemaining[color]--;
        SpendMatchingCapacity(color);
        DamagePixelArmor(cell, color);
        return true;
    }

    private void DrawPixelArmor(int cell, Rect bounds)
    {
        PaintMechanic(bounds, "27", BlockColor(board[cell]));
        GUI.Label(bounds, pixelHp[cell].ToString(), buttonStyle);
    }
}
