using UnityEngine;

public sealed partial class PantryGameplay
{
    private const string GoldKey = "Pantry.Gold";
    private const int StartingGold = 500;
    private const string BoosterKey = "Pantry.Booster.";
    private readonly int[] boosterInventory = new int[5];
    private static readonly int[] BoosterPrices = { 0, 1500, 1500, 1700, 1900 };
    private Booster purchaseBooster;
    private float boosterPurchaseOpenedAt;
    private int boosterPurchaseVersion;
    private bool boosterAdUnavailable;
    private bool insufficientGold;
    private bool winRewardGranted;
    private const int WinGold = 40;
    private const int WinAdMultiplier = 3;

    private int Gold => PlayerPrefs.GetInt(GoldKey, 0);

    private void InitializeGold()
    {
        if (PlayerPrefs.HasKey(GoldKey))
            return;
        PlayerPrefs.SetInt(GoldKey, StartingGold);
        SaveEconomy();
    }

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
        RecordBattlePassWin();
        PlayerPrefs.SetInt(GoldKey, Gold + WinGold);
        SaveEconomy();
    }

    private void AwardWinAdBonus(int version)
    {
        if (version != resultVersion || !winRewardGranted || boostedWin)
            return;
        boostedWin = true;
        var bonus = (WinAdMultiplier - 1) * WinGold;
        PlayerPrefs.SetInt(GoldKey, Gold + bonus);
        SaveEconomy();
        if (victoryPresentationStarted)
            StartVictoryCoinFlight(bonus, Time.unscaledTime);
    }

    private void OpenBoosterPurchase(Booster option)
    {
        if (!IsBoosterUnlocked(option))
            return;
        purchaseBooster = option;
        boosterPurchaseOpenedAt = Time.unscaledTime;
        boosterPurchaseVersion++;
        insufficientGold = false;
        boosterAdUnavailable = false;
    }

    private void CloseBoosterPurchase()
    {
        if (purchaseBooster == Booster.None)
            return;
        purchaseBooster = Booster.None;
        insufficientGold = false;
        boosterAdUnavailable = false;
        ShiftWorkerTimers(boosterPurchaseOpenedAt, 1f, Time.unscaledTime - boosterPurchaseOpenedAt);
    }

    private void GrantBooster(Booster option, int count)
    {
        var index = (int)option;
        boosterInventory[index] += count;
        PlayerPrefs.SetInt(BoosterKey + index, boosterInventory[index]);
        SaveEconomy();
    }

    private void BuyBooster()
    {
        var option = purchaseBooster;
        if (option == Booster.None)
            return;
        var price = BoosterPrices[(int)option];
        if (Gold < price)
        {
            insufficientGold = true;
            return;
        }
        PlayerPrefs.SetInt(GoldKey, Gold - price);
        GrantBooster(option, 3);
        CloseBoosterPurchase();
    }

    private void WatchBoosterAd(Booster option)
    {
        var version = boosterPurchaseVersion;
        insufficientGold = false;
        boosterAdUnavailable = ads == null || !ads.TryShowReward(() =>
        {
            GrantBooster(option, 1);
            if (version == boosterPurchaseVersion && purchaseBooster == option)
                CloseBoosterPurchase();
        });
    }

    private void DrawGold(Rect bounds, int? displayedGold = null, bool showShopButton = false)
    {
        var plus = new Rect(bounds.xMax - 34, bounds.y + 3, 34, 34);
        // Center the plus button on the right edge of the gold frame.
        if (showShopButton) bounds.width -= 17;
        var coinSize = bounds.height;
        PaintArt(new Rect(bounds.x + coinSize * .35f, bounds.y + coinSize * .14f,
            bounds.width - coinSize * .35f, bounds.height * .74f), "goldPill", shadow: true);
        PaintCoin(new Rect(bounds.x, bounds.y, coinSize, coinSize));
        ArtText(new Rect(bounds.x + coinSize, bounds.y, bounds.width - coinSize - (showShopButton ? 17 : 0), bounds.height),
            (displayedGold ?? Gold).ToString(), 20, Cocoa);
        if (showShopButton && ArtButton(plus, "green", "Open gold shop", "+", 27))
            OpenGoldShop();
    }

    private void DrawBoosterPurchase(float headerTop)
    {
        var option = purchaseBooster;
        var index = (int)option;
        var name = option switch
        {
            Booster.AddSlot => "Add Slot",
            Booster.CherryPick => "Cherry Pick",
            Booster.Gun => "Gun",
            _ => "UFO"
        };
        var description = option switch
        {
            Booster.AddSlot => "Add one slot to the waiting tray",
            Booster.CherryPick => "Pick any available plane in the queue",
            Booster.Gun => "Shoot a group of pixels on the board",
            _ => "Remove pixels of a chosen color"
        };
        DimScreen();
        DrawHeartCounter(new Rect(163, headerTop + 2, 105, 40), false);
        DrawGold(new Rect(275, headerTop + 2, 110, 40));
        var panel = new Rect(39, 175, 322, 428);
        DrawPopupSurface(panel);
        DrawPopupTitle(panel, "Booster", 28);
        if (PopupCloseButton(panel, "Close booster shop"))
            CloseBoosterPurchase();

        ArtText(new Rect(62, 249, 276, 36), name, 23, CoolInk);
        PaintArt(new Rect(149, 319, 102, 106), "booster" + (index - 1), shadow: true);
        ArtText(new Rect(57, 439, 286, 34), description, 15, CoolInk);

        if (ArtButton(new Rect(62, 499, 132, 59), "orange", "Watch an ad for one booster", "Watch Ad  +1", 16))
            WatchBoosterAd(option);
        var buyBounds = new Rect(205, 499, 132, 59);
        var buyLabel = "Buy three for " + BoosterPrices[index] + " gold";
        if (ArtButton(buyBounds, "green", buyLabel))
            BuyBooster();
        ArtText(PressedButtonArt(buyBounds, buyLabel, new Rect(205, 500, 132, 30)),
            "Get x3", 21, Color.white, new Color32(37, 80, 13, 255));
        PaintCoin(PressedButtonArt(buyBounds, buyLabel, new Rect(233, 531, 18, 18)));
        ArtText(PressedButtonArt(buyBounds, buyLabel, new Rect(253, 528, 55, 23)),
            BoosterPrices[index].ToString(), 15, Color.white, Cocoa);

        if (insufficientGold || boosterAdUnavailable)
            ArtText(new Rect(61, 558, 278, 22),
                insufficientGold ? "Not enough gold" : "Reward ad unavailable", 14, CoolInk);
    }
}
