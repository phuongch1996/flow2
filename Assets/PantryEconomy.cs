using UnityEngine;

public sealed partial class PantryGameplay
{
    private const string GoldKey = "Pantry.Gold";
    private const string BoosterKey = "Pantry.Booster.";
    private readonly int[] boosterInventory = new int[5];
    private static readonly int[] BoosterPrices = { 0, 1500, 1500, 1700, 1900 };
    private Booster purchaseBooster;
    private bool insufficientGold;
    private bool winRewardGranted;
    private const int WinGold = 40;

    private int Gold => PlayerPrefs.GetInt(GoldKey, 0);

    private void LoadBoosterInventory()
    {
        for (var index = 1; index < boosterInventory.Length; index++)
            boosterInventory[index] = Mathf.Max(0, PlayerPrefs.GetInt(BoosterKey + index, 1));
    }

    private void SaveEconomy()
    {
        PlayerPrefs.Save();
    }

    private bool SpendGold(int amount)
    {
        if (Gold < amount)
        {
            insufficientGold = true;
            return false;
        }
        PlayerPrefs.SetInt(GoldKey, Gold - amount);
        SaveEconomy();
        insufficientGold = false;
        return true;
    }

    private void AwardWin()
    {
        if (winRewardGranted || practice || IsMechanicPreview)
            return;
        winRewardGranted = true;
        PlayerPrefs.SetInt(GoldKey, Gold + WinGold);
        SaveEconomy();
    }

    private void BuyBooster()
    {
        var index = (int)purchaseBooster;
        if (index == 0 || !SpendGold(BoosterPrices[index]))
            return;
        boosterInventory[index] += 3;
        PlayerPrefs.SetInt(BoosterKey + index, boosterInventory[index]);
        SaveEconomy();
        purchaseBooster = Booster.None;
    }

    private void DrawGold(Rect bounds)
    {
        Fill(bounds, Ink);
        Fill(new Rect(bounds.x + 5, bounds.y + 5, 16, 16), Palette[1]);
        GUI.Label(new Rect(bounds.x + 22, bounds.y, bounds.width - 24, bounds.height), Gold.ToString(), buttonStyle);
    }

    private void DrawBoosterPurchase()
    {
        Fill(new Rect(0, 0, 400, 744), new Color(0, 0, 0, 0.65f));
        Fill(new Rect(40, 260, 320, 200), Paper);
        GUI.Label(new Rect(58, 274, 280, 38), "Booster", titleStyle);
        GUI.Label(new Rect(58, 321, 280, 26),
            "3 uses for " + BoosterPrices[(int)purchaseBooster] + " gold", leftStyle);
        if (insufficientGold)
            GUI.Label(new Rect(58, 348, 280, 23), "Not enough gold", leftStyle);
        if (ResultButton(new Rect(58, 385, 135, 37), "Buy"))
            BuyBooster();
        if (ResultButton(new Rect(207, 385, 135, 37), "Cancel"))
        {
            purchaseBooster = Booster.None;
            insufficientGold = false;
        }
    }
}
