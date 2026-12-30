using System.Collections.Generic;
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

    // Gold grants outside the level-win, daily-gift and Orbit Pass presentations
    // use the same ten-coin flight as the level-win popup.
    private const float GoldFlightHold = .65f;
    private const float GoldFlightDuration = .65f;
    private const float GoldFlightStagger = .035f;
    private const float GoldFlightFade = .2f;
    private readonly List<(int Amount, Vector2 Origin, float StartedAt)> goldFlights =
        new List<(int, Vector2, float)>();
    private static PantryGameplay activeInstance;

    private int Gold => PlayerPrefs.GetInt(GoldKey, 0);

    private float GoldFlightEnd(float startedAt) => startedAt + GoldFlightHold + GoldFlightDuration +
        (VictoryCoinCount - 1) * GoldFlightStagger;

    private int GoldFlightPending(float now)
    {
        var pending = 0;
        foreach (var flight in goldFlights)
        {
            if (now >= GoldFlightEnd(flight.StartedAt))
                continue;
            var arrived = 0;
            for (var index = 0; index < VictoryCoinCount; index++)
                if (now >= flight.StartedAt + GoldFlightHold + index * GoldFlightStagger + GoldFlightDuration)
                    arrived++;
            pending += flight.Amount - flight.Amount * arrived / VictoryCoinCount;
        }
        return pending;
    }

    private int DisplayedGoldWithFlights => Mathf.Max(0, Gold - GoldFlightPending(Time.unscaledTime));

    private void StartGoldFlight(int amount, Vector2? origin = null)
    {
        if (amount <= 0)
            return;
        goldFlights.Add((amount, origin ?? new Vector2(200f, 420f), Time.unscaledTime));
    }

    internal static void NotifyGoldGranted(int amount)
    {
        activeInstance?.StartGoldFlight(amount);
    }

    private void DrawGoldFlights(float headerTop)
    {
        if (Event.current.type != EventType.Repaint)
            return;

        var now = Time.unscaledTime;
        var targetBounds = GoldCounterBounds(headerTop);
        var target = new Vector2(targetBounds.x + targetBounds.height * .49f,
            targetBounds.y + targetBounds.height * .44f);
        for (var index = goldFlights.Count - 1; index >= 0; index--)
        {
            var flight = goldFlights[index];
            var elapsed = now - flight.StartedAt;
            if (elapsed >= GoldFlightEnd(flight.StartedAt) - flight.StartedAt + GoldFlightFade)
            {
                goldFlights.RemoveAt(index);
                continue;
            }
            if (elapsed < GoldFlightHold)
                continue;
            var coinElapsed = elapsed - GoldFlightHold;
            if (coinElapsed < GoldFlightDuration + (VictoryCoinCount - 1) * GoldFlightStagger)
                DrawCoinFlight(coinElapsed, flight.Origin, target);
            else
            {
                var fade = Mathf.Clamp01(1f - (coinElapsed - GoldFlightDuration) / GoldFlightFade);
                DrawRankingSparkle(target + new Vector2(13f, -11f), 10f * fade,
                    new Color(1f, 1f, .8f, fade));
            }
        }
    }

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
        RecordStreakWin();
        AddGold(WinGold, animate: false);
    }

    private void AwardWinAdBonus(int version)
    {
        if (version != resultVersion || !winRewardGranted || boostedWin)
            return;
        boostedWin = true;
        var bonus = (WinAdMultiplier - 1) * WinGold;
        AddGold(bonus, animate: false);
        if (victoryPresentationStarted)
            StartVictoryCoinFlight(bonus, Time.unscaledTime);
    }

    private void AddGold(int amount, bool animate = true, Vector2? origin = null)
    {
        if (amount <= 0)
            return;
        PlayerPrefs.SetInt(GoldKey, checked(Gold + amount));
        SaveEconomy();
        if (animate)
            StartGoldFlight(amount, origin);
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
        AddBoosterInventory(option, count);
        SaveEconomy();
    }

    private void AddBoosterInventory(Booster option, int count)
    {
        var index = (int)option;
        boosterInventory[index] += count;
        PlayerPrefs.SetInt(BoosterKey + index, boosterInventory[index]);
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

    private static Rect HeartCounterBounds(float headerTop) => new Rect(163, headerTop + 2, 105, 40);
    private static Rect GoldCounterBounds(float headerTop) => new Rect(275, headerTop + 2, 110, 40);

    private void DrawGold(Rect bounds, int? displayedGold = null)
    {
        var coinSize = bounds.height;
        PaintArt(new Rect(bounds.x + coinSize * .35f, bounds.y + coinSize * .14f,
            bounds.width - coinSize * .35f, bounds.height * .74f), "goldPill", shadow: true);
        PaintCoin(new Rect(bounds.x, bounds.y, coinSize, coinSize));
        ArtText(new Rect(bounds.x + coinSize, bounds.y, bounds.width - coinSize, bounds.height),
            (displayedGold ?? DisplayedGoldWithFlights).ToString(), 20, Cocoa);
    }

    private void DrawHomeGoldCounter(Rect bounds, int amount, bool interactive)
    {
        const string tooltip = "Open gold shop";
        var art = interactive ? PressedButtonArt(bounds, tooltip, bounds) : bounds;
        var coin = new Rect(art.x, art.y, art.height * .98f, art.height * .88f);
        var plate = DrawCounterPlate(art, coin.width);
        PaintCoin(coin);
        ArtText(Rect.MinMaxRect(coin.xMax + 3f, plate.y, plate.xMax - 4f, plate.yMax - 1f),
            amount.ToString(), 18, CoolInk);
        DrawCounterPlus(art, coin.xMax);
        if (interactive && AudioButton(bounds, tooltip))
            OpenGoldShop();
    }

    private void DrawBoosterPurchase(float headerTop)
    {
        var option = purchaseBooster;
        var index = (int)option;
        var name = BoosterName(option);
        var description = BoosterDescription(option);
        DimScreen();
        DrawHeartCounter(HeartCounterBounds(headerTop), false);
        DrawGold(GoldCounterBounds(headerTop));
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
