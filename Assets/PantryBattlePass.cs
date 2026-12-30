using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Local season state. Premium is activated with a fulfilled Orbit Pass purchase.
public sealed partial class PantryGameplay
{
    private static bool BattlePassEnabled => true;
    private const string BattlePassKey = PantryIapLedger.OrbitPassStateKey;
    private const string BattlePassUnlockSeenKey = "Pantry.BattlePass.UnlockSeen";
    internal const int BattlePassUnlockLevel = 25;
    private const int LegacyBattlePassBankLimit = 5000;
    private const int BattlePassRewardVersion = 1;
    private const string BattlePassTitle = "Orbit Pass";
    private const string BattlePassHeroArt = "BattlePass/seasonHero";
    private const string BattlePassBackdropArt = "BattlePass/seasonBackdrop";
    private const string BattlePassTokenArt = "BattlePass/orbitCore";
    private const string BattlePassPremiumCardArt = "BattlePass/premiumCard";
    private const float BattlePassCardSize = 108f;
    private const float BattlePassRowPitch = 136f;
    private const float BattlePassFreeCenter = 100f;
    private const float BattlePassPremiumCenter = 300f;
    private static readonly Color PassNavy = new Color32(14, 22, 46, 255);
    private static readonly Color PassBorder = new Color32(83, 105, 156, 255);
    private static readonly Color PassMuted = new Color32(177, 190, 221, 255);
    private static readonly Color PassMint = new Color32(111, 238, 210, 255);
    private static readonly Color PassGold = new Color32(255, 211, 127, 255);
    private static readonly Color PassRim = new Color32(255, 202, 56, 255);
    private static readonly Color PassInk = new Color32(28, 51, 119, 255);
    private static Texture2D passFreeCard;
    private static Texture2D passPremiumCard;
    private static Texture2D passOrbit;
    private static Texture2D passIconShadow;
    private static Texture2D passMintMarker;
    private static Texture2D passBlueMarker;
    private static Texture2D passFade;

    [Serializable] internal sealed class BattlePassState
    {
        public string season;
        public int rewardVersion;
        // Keep the serialized field name so existing passes retain their Orbit Core balance.
        public int apples;
        public int lastCompletedLevel;
        public int freeClaims;
        public int premiumClaims;
        public bool starterClaimed;
        public bool premium;
        // Settle unclaimed Premium balances from older saves when their season ends.
        public int bank;
        public bool bankClaimed;
    }
    private BattlePassState battlePass;
    private bool battlePassOpen;
    private bool battlePassUnlockOpen;
    private bool battlePassPremiumDetails;
    private float battlePassScroll;
    private float battlePassDragY;
    private bool battlePassPointerDown;
    private bool battlePassDragging;
    private string battlePassViewedSeason;
    private const float PassFlightTime = .72f;
    private const float PassCoinFlightTime = VictoryCoinHold + VictoryCoinDuration +
        (VictoryCoinCount - 1) * VictoryCoinStagger;
    private readonly List<(PassReward Kind, int Amount, Rect Origin, float Start)> passFlights = new();
    private static bool BattlePassUnlocked => PlayerPrefs.GetInt(CampaignProgressKey, 1) >= BattlePassUnlockLevel;
    private static bool BattlePassAvailable => BattlePassEnabled && BattlePassUnlocked;
    private void SaveBattlePass()
    {
        PlayerPrefs.SetString(BattlePassKey, JsonUtility.ToJson(battlePass));
        PlayerPrefs.Save();
    }
    private void EnsureBattlePass(DateTime utc)
    {
        var season = PantryIapLedger.OrbitPassSeason(utc);
        var migrated = false;
        if (battlePass == null)
        {
            try { battlePass = JsonUtility.FromJson<BattlePassState>(PlayerPrefs.GetString(BattlePassKey, "")); }
            catch (ArgumentException) { battlePass = null; }
            battlePass ??= new BattlePassState { season = season, rewardVersion = BattlePassRewardVersion };
            if (battlePass.rewardVersion == 0)
            {
                // Earlier saves unlocked one tier for every ten apples. Preserve earned tiers and claims.
                var oldTier = Mathf.Clamp(battlePass.apples / 10, 0, BattlePassTierCount);
                battlePass.apples = BattlePassCoreThreshold[oldTier];
                battlePass.rewardVersion = BattlePassRewardVersion;
                migrated = true;
            }
            battlePass.apples = Mathf.Clamp(battlePass.apples, 0, BattlePassMaxCores);
            battlePass.bank = Mathf.Clamp(battlePass.bank, 0, LegacyBattlePassBankLimit);
        }
        // Do not rewind a persisted season if the local clock moves backwards.
        int seasonOrder = string.CompareOrdinal(season, battlePass.season);
        if (seasonOrder <= 0)
        {
            bool activated = seasonOrder == 0 && ApplyOrbitPassPurchase();
            if (migrated || activated) SaveBattlePass();
            return;
        }
        for (var tier = 0; tier <= ReachedBattlePassTier(battlePass.apples); tier++)
        {
            if (!BattlePassClaimed(tier, false)) GrantBattlePassRewards(BattlePassTiers[tier].Free);
            if (tier > 0 && battlePass.premium && !BattlePassClaimed(tier, true))
                GrantBattlePassRewards(BattlePassTiers[tier].Premium);
        }
        if (battlePass.premium && !battlePass.bankClaimed && battlePass.bank > 0)
            AddGold(battlePass.bank);
        battlePass = new BattlePassState
        {
            season = season,
            rewardVersion = BattlePassRewardVersion,
            lastCompletedLevel = battlePass.lastCompletedLevel
        };
        ApplyOrbitPassPurchase();
        SaveBattlePass();
    }

    private bool BattlePassClaimed(int tier, bool premium)
    {
        if (tier == 0) return premium ? battlePass.premium : battlePass.starterClaimed;
        var claims = premium ? battlePass.premiumClaims : battlePass.freeClaims;
        return (claims & (1 << (tier - 1))) != 0;
    }

    private int FirstUnclaimedBattlePassTier()
    {
        var reached = ReachedBattlePassTier(battlePass.apples);
        for (var tier = 0; tier <= reached; tier++)
        {
            if (!BattlePassClaimed(tier, false) || (battlePass.premium && !BattlePassClaimed(tier, true)))
                return tier;
        }
        return -1;
    }
    private void RecordBattlePassWin()
    {
        if (!BattlePassEnabled) return;
        if (practice || IsMechanicPreview || level < BattlePassUnlockLevel) return;
        EnsureBattlePass(DateTime.UtcNow);
        // Only a newly completed campaign level earns points; replay and duplicate callbacks do not.
        if (level <= battlePass.lastCompletedLevel || level < PlayerPrefs.GetInt(CampaignProgressKey, 1)) return;
        battlePass.lastCompletedLevel = level;
        if (battlePass.apples < BattlePassMaxCores)
        {
            // The win shows the tier we just filled, even when the pass has moved on.
            var reached = ReachedBattlePassTier(battlePass.apples);
            battlePass.apples++;
            victoryPass = (reached + 1, battlePass.apples - BattlePassCoreThreshold[reached]);
        }
        SaveBattlePass();
    }
    private bool ClaimBattlePassReward(int tier, bool premium, string expectedSeason)
    {
        if (!BattlePassAvailable || tier < 0 || tier > BattlePassTierCount || (tier == 0 && premium)) return false;
        EnsureBattlePass(DateTime.UtcNow);
        if (expectedSeason != battlePass.season || battlePass.apples < BattlePassCoreThreshold[tier] ||
            (premium && !battlePass.premium) || BattlePassClaimed(tier, premium)) return false;
        if (tier == 0) battlePass.starterClaimed = true;
        else if (premium) battlePass.premiumClaims |= 1 << (tier - 1);
        else battlePass.freeClaims |= 1 << (tier - 1);
        // The Orbit Pass card adds its own flight entries immediately after this
        // call, so the coin reward must not also start the generic flight.
        GrantBattlePassRewards(premium ? BattlePassTiers[tier].Premium : BattlePassTiers[tier].Free,
            animateGold: false);
        SaveBattlePass();
        return true;
    }
    private bool ApplyOrbitPassPurchase()
    {
        if (!BattlePassAvailable || battlePass.premium ||
            !(PantryIapLedger.OwnsOrbitPass(battlePass.season) || PantryIapLedger.ActivateOrbitPass(battlePass.season)))
            return false;
        battlePass.premium = true;
        return true;
    }
    private bool TryOpenBattlePassUnlock()
    {
        if (!BattlePassAvailable || PlayerPrefs.GetInt(BattlePassUnlockSeenKey) != 0 ||
            DailyUnlockDue || DailyClaimRequired || AircraftUnlockDue)
            return false;
        battlePassUnlockOpen = true;
        return true;
    }

    private bool TryShowBattlePassUnlockAfterVictory()
    {
        return levelCleared && !practice && !IsMechanicPreview && victoryPresentationStarted &&
            VictoryButtonsReady(Time.unscaledTime) && TryOpenBattlePassUnlock();
    }

    private void CompleteBattlePassUnlock()
    {
        if (!battlePassUnlockOpen)
            return;
        PlayerPrefs.SetInt(BattlePassUnlockSeenKey, 1);
        PlayerPrefs.Save();
        battlePassUnlockOpen = false;
        ReturnHome();
        OpenBattlePass();
    }

    private void DrawBattlePassUnlock()
    {
        DimScreen();
        DrawBattlePassPanel(new Rect(35, 176, 330, 352));
        PaintArt(new Rect(47, 188, 306, 146), BattlePassHeroArt, cornerRadius: 17f, scaleMode: ScaleMode.ScaleAndCrop);
        ArtText(new Rect(53, 207, 164, 44), BattlePassTitle, 28, Color.white, PassNavy);
        ArtText(new Rect(53, 252, 159, 30), "Unlocked!", 21, PassMint, PassNavy);
        ArtText(new Rect(51, 364, 298, 70), "Win new levels for Orbit Cores.\nUnlock coins, boosters and perks.", 19, Color.white);
        if (BattlePassButton(new Rect(119, 465, 162, 46), "Go to " + BattlePassTitle, "Go To", 22, PassMint))
            CompleteBattlePassUnlock();
    }

    private void OpenBattlePass()
    {
        if (!atHome || !BattlePassAvailable)
            return;
        EnsureBattlePass(DateTime.UtcNow);
        battlePassOpen = true;
        passFlights.Clear();
        battlePassPremiumDetails = false;
        battlePassViewedSeason = battlePass.season;
        var pending = FirstUnclaimedBattlePassTier();
        var focus = pending >= 0 ? pending : ReachedBattlePassTier(battlePass.apples);
        battlePassScroll = Mathf.Max(0, focus - 1) * BattlePassRowPitch;
    }

    private void CloseBattlePass()
    {
        passFlights.Clear();
        if (battlePassPremiumDetails)
        {
            battlePassPremiumDetails = false;
            return;
        }
        battlePassOpen = false;
        battlePassPointerDown = battlePassDragging = false;
    }

    private void DrawHomeBattlePass()
    {
        if (!BattlePassAvailable) { battlePassOpen = battlePassPremiumDetails = false; return; }
        EnsureBattlePass(DateTime.UtcNow);
        var target = new Rect(317, 335, 72, 78);
        const string tooltip = "Open " + BattlePassTitle;
        DrawBattlePassEmblem(PressedButtonArt(target, tooltip, new Rect(318.5f, 335, 69, 69)));
        var caption = PressedButtonArt(target, tooltip, new Rect(317, 390, 72, 23));
        PaintArt(caption, "pill");
        ArtText(caption, BattlePassTitle, 14, Cocoa);
        if (FirstUnclaimedBattlePassTier() >= 0) DrawHomeRewardDot(new Rect(target.xMax - 18, target.y - 2, 18, 18));
        if (AudioButton(target, tooltip))
        {
            GUI.FocusControl(null);
            OpenBattlePass();
        }
    }
    private void DrawBattlePassScreen(float headerTop, float footerBottom)
    {
        if (!BattlePassAvailable)
        {
            battlePassPremiumDetails = false;
            CloseBattlePass();
            return;
        }
        var now = DateTime.UtcNow;
        EnsureBattlePass(now);
        Fill(screenBounds, PassNavy);
        PaintArt(screenBounds, BattlePassBackdropArt, scaleMode: ScaleMode.ScaleAndCrop);
        if (battlePassPremiumDetails)
        {
            if (DrawBattlePassBack(headerTop))
            {
                CloseBattlePass();
                return;
            }
            DrawPassCounters(HeartCounterBounds(headerTop), GoldCounterBounds(headerTop));
            DrawBattlePassPremiumDetails(now, (headerTop + footerBottom - 376f) * .5f);
            return;
        }
        if (battlePassViewedSeason != battlePass.season)
        {
            passFlights.Clear();
            battlePassViewedSeason = battlePass.season;
            battlePassScroll = 0f;
        }
        var reached = ReachedBattlePassTier(battlePass.apples);
        var progressTop = headerTop + Mathf.Clamp((footerBottom - headerTop) * .275f, 174f, 224f);
        var hero = Rect.MinMaxRect(screenBounds.xMin, screenBounds.yMin, screenBounds.xMax, progressTop);
        var cropWidth = Mathf.Clamp(hero.width / (hero.height * 2.25f), .55f, 1f);
        PaintArt(hero, BattlePassHeroArt, uv: new Rect(1f - cropWidth, 0f, cropWidth, 1f));
        var heart = HeartCounterBounds(headerTop);
        var gold = GoldCounterBounds(headerTop);
        DrawPassCounters(heart, gold);
        if (DrawBattlePassBack(headerTop))
        {
            CloseBattlePass();
            return;
        }

        var progressPanel = new Rect(screenBounds.xMin, progressTop, screenBounds.width, 92);
        DrawBattlePassHeader(now, reached, progressPanel);
        var list = Rect.MinMaxRect(screenBounds.xMin, progressPanel.yMax, screenBounds.xMax, footerBottom);
        DrawBattlePassTiers(list, reached);
        DrawPassFlights(heart, gold);
    }

    private void DrawPassCounters(Rect heart, Rect gold)
    {
        // Rewards are saved on tap. Coin and Heart balances wait for their icons.
        int coins = DisplayedGoldWithFlights;
        long heartEnd = unlimitedHeartsUntil;
        for (int i = passFlights.Count - 1; i >= 0; i--)
        {
            var flight = passFlights[i];
            float elapsed = Time.unscaledTime - flight.Start;
            var duration = flight.Kind == PassReward.Coins ? PassCoinFlightTime : PassFlightTime;
            if (elapsed >= duration + .2f) passFlights.RemoveAt(i);
            if (elapsed >= duration) continue;
            if (flight.Kind == PassReward.Coins) coins -= flight.Amount;
            if (flight.Kind == PassReward.UnlimitedHearts) heartEnd -= flight.Amount * 60L;
        }
        DrawHeartCounterUntil(heart, false, heartEnd);
        DrawHomeGoldCounter(gold, coins, false);
    }

    private void DrawPassFlights(Rect heart, Rect gold)
    {
        if (Event.current.type != EventType.Repaint) return;
        foreach (var flight in passFlights)
        {
            float elapsed = Time.unscaledTime - flight.Start;
            if (elapsed < 0f) continue;
            var duration = flight.Kind == PassReward.Coins ? PassCoinFlightTime : PassFlightTime;
            var target = flight.Kind == PassReward.UnlimitedHearts ? heart : gold;
            var end = target.position + new Vector2(.49f, .44f) * target.height;
            if (elapsed >= duration)
            {
                float fade = Mathf.Clamp01(1f - (elapsed - duration) / .2f);
                DrawRankingSparkle(end + new Vector2(13, -11), 10f * fade, new Color(1, 1, .8f, fade));
                continue;
            }
            if (flight.Kind == PassReward.Coins)
            {
                // Keep the same short coin hold used by the level-win popup.
                if (elapsed < VictoryCoinHold) continue;
                DrawCoinFlight(elapsed - VictoryCoinHold, flight.Origin.center, end);
                continue;
            }
            float t = Mathf.SmoothStep(0f, 1f, elapsed / PassFlightTime);
            float lift = Mathf.Sin(t * Mathf.PI);
            var start = flight.Origin.center;
            var point = Vector2.Lerp(start, end, t);
            point.x += (start.x < end.x ? -44f : 44f) * lift;
            float size = Mathf.Lerp(flight.Origin.width, 23f, t) + 17f * lift;
            DrawBattlePassRewardIcon(new Rect(point.x - size / 2, point.y - size / 2, size, size), flight.Kind);
            DrawRankingSparkle(point + new Vector2(.34f, -.34f) * size, 6f * lift, Color.white);
        }
    }

    private bool DrawBattlePassBack(float top)
    {
        var bounds = new Rect(9, top, 44, 44);
        const string tooltip = "Back to Home";
        var arrow = PressedButtonArt(bounds, tooltip, new Rect(11, top + 1, 39, 39));
        PaintArt(arrow, "back", cornerRadius: arrow.width * .5f, shadow: true);
        return AudioButton(bounds, tooltip);
    }

    private static void DrawBattlePassPanel(Rect panel)
    {
        var shadow = panel;
        shadow.y += 6;
        PaintPopupLayer(shadow, new Color32(4, 8, 24, 210), 23f);
        PaintPopupLayer(panel, PassBorder, 23f);
        PaintPopupLayer(new Rect(panel.x + 2, panel.y + 2, panel.width - 4, panel.height - 4), PassNavy, 21f);
    }

    private void DrawBattlePassEmblem(Rect bounds)
    {
        if (Event.current.type != EventType.Repaint) return;
        DrawHomeRoundBadge(bounds);

        var phase = HomeAnimationTime * (2f * Mathf.PI / 3.2f);
        var size = bounds.width * .82f;
        var center = bounds.center + new Vector2(0, -4f + 2.6f * Mathf.Sin(phase));
        var planet = new Rect(center.x - size * .5f, center.y - size * .5f, size, size);
        var matrix = GUI.matrix;
        try
        {
            GUI.matrix = HomeItemRotation(matrix, center, 12f * Mathf.Cos(phase));
            PaintArt(planet, BattlePassTokenArt, scaleMode: ScaleMode.ScaleToFit, shadow: true);
        }
        finally { GUI.matrix = matrix; }
    }

    private bool BattlePassButton(Rect bounds, string tooltip, string label, int fontSize, Color accent)
    {
        var face = PressedButtonArt(bounds, tooltip, bounds);
        PaintPopupLayer(face, new Color32(8, 14, 31, 255), 10f);
        PaintPopupLayer(new Rect(face.x, face.y, face.width, face.height - 3), accent, 9f);
        ArtText(new Rect(face.x, face.y - 1, face.width, face.height), label, fontSize, PassNavy);
        return AudioButton(bounds, tooltip);
    }

    private string BattlePassRemainingTime(DateTime now)
    {
        var start = DateTime.TryParseExact(battlePass.season, "yyyy-MM", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var seasonStart)
            ? seasonStart : new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var remaining = start.AddMonths(1) - now;
        return remaining.Days > 0 ? $"{remaining.Days}d {remaining.Hours}h" :
            $"{Mathf.Max(0, remaining.Hours)}h {Mathf.Max(0, remaining.Minutes)}m";
    }

    private static void DrawPassGradient(Rect bounds, Color top, Color bottom, float radius = 0f)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (passFade == null)
        {
            var pixels = new Color32[64];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color(1f, 1f, 1f, i / 63f);
            passFade = MakeUiTexture("Pass highlight", 1, pixels.Length, pixels);
        }
        PaintPopupLayer(bounds, bottom, radius);
        GUI.DrawTexture(bounds, passFade, ScaleMode.StretchToFill, true, 0f, top, 0f, radius);
    }

    private void DrawBattlePassHeader(DateTime now, int reached, Rect panel)
    {
        var top = panel.y;
        var title = new Rect(89, top - 52, 222, 76);
        PaintPopupLayer(title, new Color32(159, 94, 38, 255), 25f);
        DrawPassGradient(new Rect(91, top - 51, 218, 72), new Color32(255, 244, 131, 255), PassRim, 23f);
        DrawPassGradient(new Rect(96, top - 46, 208, 66), new Color32(109, 154, 255, 255),
            new Color32(55, 71, 211, 255), 19f);
        ArtText(new Rect(title.x, top - 46, title.width, 39), BattlePassTitle, 30, Color.white, PassInk);

        DrawPassGradient(panel, new Color32(93, 143, 255, 255), new Color32(67, 78, 223, 255));
        DrawPassGradient(new Rect(panel.x, top - 3, panel.width, 8), new Color32(255, 240, 124, 255),
            new Color32(245, 163, 30, 255));
        Fill(new Rect(panel.x, panel.yMax - 3, panel.width, 3), new Color32(42, 57, 171, 255));
        var timer = new Rect(150, top - 9, 100, 25);
        PaintPopupLayer(timer, new Color32(47, 68, 189, 255), 13f);
        DrawPassGradient(new Rect(timer.x, timer.y, timer.width, 23), new Color32(127, 165, 255, 255),
            new Color32(67, 99, 225, 255), 12f);
        DrawPassClock(new Vector2(161, timer.center.y), 13f);
        ArtText(new Rect(173, timer.y - 1, 72, 25), BattlePassRemainingTime(now), 14, Color.white, PassInk);

        var complete = reached == BattlePassTierCount;
        var next = Mathf.Min(reached + 1, BattlePassTierCount);
        var required = BattlePassTiers[next].CoreCost;
        var current = complete ? required : battlePass.apples - BattlePassCoreThreshold[reached];
        DrawBattlePassMeter(new Rect(23, top + 32, 154, 32), next, current);

        var ticket = new Rect(219, top + 19, 165, 63);
        PaintPopupLayer(ticket, new Color32(174, 95, 29, 255), 10f);
        DrawPassGradient(new Rect(ticket.x + 2, ticket.y + 1, 161, 59), new Color32(255, 241, 135, 255), PassRim, 9f);
        for (int i = 0; i < 4; i++)
        {
            var y = ticket.y + 9 + 13 * i;
            var notch = new Color32(79, 105, 236, 255);
            PaintPopupLayer(new Rect(ticket.x - 4, y, 8, 8), notch, 4f);
            PaintPopupLayer(new Rect(ticket.xMax - 4, y, 8, 8), notch, 4f);
        }
        ArtText(new Rect(ticket.x, ticket.y + 1, ticket.width, 23), "Premium Pass", 17, Cocoa);
        DrawBattlePassPremiumAccess(new Rect(ticket.center.x - 51, ticket.y + 25, 102, 31), "View Premium Pass");
    }

    private void DrawBattlePassMeter(Rect meter, int tier, float current)
    {
        if (Event.current.type != EventType.Repaint) return;
        var required = BattlePassTiers[tier].CoreCost;
        var earned = current >= required;
        PaintPopupLayer(meter, new Color32(151, 79, 40, 255), 13f);
        PaintPopupLayer(new Rect(meter.x, meter.y, meter.width, 30), PassRim, 12f);
        var fill = new Rect(meter.x + 3, meter.y + 3, meter.width - 6, 24);
        PaintPopupLayer(fill, new Color32(38, 51, 145, 255), 9f);
        fill.width *= current / required;
        if (fill.width > 0)
            DrawPassGradient(fill, new Color32(165, 238, 52, 255), new Color32(62, 173, 49, 255),
                Mathf.Min(8f, fill.width * .5f));
        PaintArt(new Rect(meter.x - 18, meter.y - 7, 47, 46), BattlePassTokenArt, scaleMode: ScaleMode.ScaleToFit, shadow: true);
        var label = earned && tier == BattlePassTierCount ? "MAX" : $"{Mathf.FloorToInt(current)}/{required}";
        ArtText(new Rect(meter.x + 25, meter.y, meter.width - 52, 30), label, 21, Color.white, PassInk);
        DrawBattlePassTierBadge(new Vector2(meter.xMax - 2, meter.center.y), tier, earned);
    }

    private static void DrawPassClock(Vector2 center, float radius)
    {
        var dial = new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2);
        PaintPopupLayer(dial, new Color32(189, 117, 28, 255), radius);
        PaintPopupLayer(new Rect(dial.x + 1, dial.y, dial.width - 2, dial.height - 2), PassRim, radius);
        PaintPopupLayer(new Rect(dial.x + 3, dial.y + 2, dial.width - 6, dial.height - 6), Color.white, radius);
        PaintPopupLayer(new Rect(center.x - 1, center.y - radius * .6f, 2, radius * .6f + 1), PassInk, 1);
        PaintPopupLayer(new Rect(center.x - 1, center.y - 1, radius * .5f, 2), PassInk, 1);
    }

    private void DrawBattlePassPremiumDetails(DateTime now, float top)
    {
        DrawBattlePassPanel(new Rect(26, top, 348, 376));
        PaintArt(new Rect(38, top + 13, 324, 164), BattlePassHeroArt, cornerRadius: 15f, scaleMode: ScaleMode.ScaleAndCrop);
        ArtText(new Rect(43, top + 41, 156, 52), BattlePassTitle + "\nPremium", 25, PassGold, PassNavy);
        ArtText(new Rect(44, top + 105, 156, 27), $"Ends in {BattlePassRemainingTime(now)}", 15, Color.white, PassNavy);
        ArtText(new Rect(47, top + 177, 306, 54), "Unlock Premium rewards\nfor one season.", 18, Color.white);
        if (battlePass.premium)
            ArtText(new Rect(51, top + 252, 298, 35), "Premium active", 20, PassGold);
        else
            DrawBattlePassPurchase(top);
        if (BattlePassButton(new Rect(99, top + 324, 202, 36), "Back to " + BattlePassTitle + " rewards", "Back to rewards", 17, PassMint))
            CloseBattlePass();
    }

    private void DrawBattlePassPurchase(float top)
    {
        var store = PantryIap.Instance;
        const string id = PantryIap.OrbitPassId;
        var price = store?.PriceLabel(id) ?? "Loading...";
        var retry = price == "Unavailable" && store != null && store.CanRetryProduct(id);
        var enabled = GUI.enabled;
        GUI.enabled = enabled && (retry || (store != null && store.CanBuy(id)));
        if (ArtButton(new Rect(111, top + 240, 178, 43), "orange", retry ? "Reconnect to store" : "Buy Orbit Pass Premium",
            retry ? "Try Again" : price, 19, fitLabel: false))
        {
            if (retry) store.RetryConnection();
            else store.Buy(id);
        }
        GUI.enabled = enabled;
        ArtText(new Rect(39, top + 285, 322, 34), store?.Message ?? "Connecting to store...", 13, PassMuted);
    }

    private void DrawBattlePassPremiumAccess(Rect bounds, string tooltip)
    {
        if (ArtButton(bounds, "green", tooltip, battlePass.premium ? "Active" : "Unlock", 17, fitLabel: false))
            battlePassPremiumDetails = true;
    }

    private void HandleBattlePassScroll(Rect viewport, float maxScroll)
    {
        var input = Event.current;
        switch (input.type)
        {
            case EventType.MouseDown when input.button == 0:
                battlePassPointerDown = GUI.enabled && viewport.Contains(input.mousePosition);
                battlePassDragging = false;
                battlePassDragY = input.mousePosition.y;
                break;
            case EventType.MouseDrag when battlePassPointerDown:
                var distance = battlePassDragY - input.mousePosition.y;
                if (!battlePassDragging && Mathf.Abs(distance) < 6f)
                    break;
                // A swipe starting over a Claim button cancels that button's click.
                if (!battlePassDragging)
                    GUIUtility.hotControl = 0;
                battlePassDragging = true;
                battlePassScroll += distance;
                battlePassDragY = input.mousePosition.y;
                input.Use();
                break;
            case EventType.MouseUp:
                if (battlePassDragging)
                    input.Use();
                battlePassPointerDown = battlePassDragging = false;
                break;
            case EventType.ScrollWheel when GUI.enabled && viewport.Contains(input.mousePosition):
                battlePassScroll += input.delta.y * 22f;
                input.Use();
                break;
        }
        battlePassScroll = Mathf.Clamp(battlePassScroll, 0f, maxScroll);
    }

    private void DrawBattlePassTiers(Rect viewport, int reached)
    {
        var maxScroll = Mathf.Max(0f, (BattlePassTierCount + 1) * BattlePassRowPitch - viewport.height);
        HandleBattlePassScroll(viewport, maxScroll);
        var backdrop = Rect.MinMaxRect(viewport.x, viewport.y, viewport.xMax, screenBounds.yMax);
        DrawPassGradient(backdrop, new Color32(44, 108, 212, 255), new Color32(61, 58, 201, 255));
        var premiumSky = Rect.MinMaxRect(200f, backdrop.y, backdrop.xMax, backdrop.yMax);
        DrawPassGradient(premiumSky, new Color32(101, 82, 222, 255), new Color32(65, 43, 173, 255));
        PaintArt(premiumSky, BattlePassPremiumCardArt, tint: new Color(1f, 1f, 1f, .42f));
        if (Event.current.type == EventType.Repaint)
        {
            if (driftingStars == null) driftingStars = CreateDriftingStars();
            GUI.DrawTextureWithTexCoords(premiumSky, driftingStars,
                new Rect(0, 0, premiumSky.width / 192f, premiumSky.height / 192f));
        }
        var centerX = 200f - viewport.x;
        var freeX = BattlePassFreeCenter - viewport.x - BattlePassCardSize * .5f;
        var premiumX = BattlePassPremiumCenter - viewport.x - BattlePassCardSize * .5f;
        GUI.BeginGroup(viewport);
        Fill(new Rect(centerX - 3, 0, 6, viewport.height), new Color32(22, 57, 150, 255));
        Fill(new Rect(centerX - 1.5f, 0, 3, viewport.height), new Color32(105, 179, 255, 255));
        for (var tier = 0; tier <= BattlePassTierCount; tier++)
        {
            var y = tier * BattlePassRowPitch - battlePassScroll;
            if (y + BattlePassRowPitch <= 0f) continue;
            if (y >= viewport.height) break;
            var earned = tier <= reached;
            var middle = y + BattlePassRowPitch * .5f;
            Fill(new Rect(0, y, viewport.width, 2), new Color32(24, 49, 151, 164));
            DrawBattlePassTierBadge(new Vector2(centerX, middle), tier, earned);
            var cardTop = middle - BattlePassCardSize * .5f;
            DrawBattlePassReward(new Rect(freeX, cardTop, BattlePassCardSize, BattlePassCardSize), tier, false, earned, viewport.position);
            DrawPremiumOrbit(new Vector2(premiumX + BattlePassCardSize * .5f, middle), tier);
            DrawBattlePassReward(new Rect(premiumX, cardTop, BattlePassCardSize, BattlePassCardSize), tier, true, earned, viewport.position);
        }

        // Anchor the lock between the last earned tier and the next one, even when scrolled partway.
        var boundary = (reached + 1) * BattlePassRowPitch - battlePassScroll;
        if (reached < BattlePassTierCount && boundary > -16 && boundary < viewport.height + 16)
        {
            DrawPassGradient(new Rect(0, boundary - 3, viewport.width, 7),
                new Color32(255, 242, 135, 255), new Color32(242, 159, 24, 255));
            PaintPopupLayer(new Rect(centerX - 16, boundary - 16, 32, 32), PassRim, 16);
            DrawBattlePassLock(new Vector2(centerX, boundary));
        }
        GUI.EndGroup();
    }

    private void DrawBattlePassTierBadge(Vector2 center, int tier, bool earned)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (passMintMarker == null) passMintMarker = CreatePassTile(true, true);
        if (passBlueMarker == null) passBlueMarker = CreatePassTile(true, false);
        var badge = new Rect(center.x - 23, center.y - 23, 46, 46);
        GUI.DrawTexture(badge, earned ? passMintMarker : passBlueMarker);
        if (tier == 0)
            PaintArt(new Rect(center.x - 13, center.y - 13, 26, 26), BattlePassTokenArt, scaleMode: ScaleMode.ScaleToFit, shadow: true);
        else
            ArtText(badge, tier.ToString(), 20, Color.white, earned ? new Color32(38, 113, 35, 255) : PassInk);
    }

    private void DrawBattlePassReward(Rect row, int tier, bool premium, bool earned, Vector2 viewportOrigin)
    {
        var claimed = BattlePassClaimed(tier, premium);
        var claimable = earned && !claimed && (!premium || battlePass.premium);
        DrawBattlePassCardSurface(row, premium);
        var button = new Rect(row.center.x - 43, row.yMax - 13, 86, 26);
        if (tier == 0 && premium)
        {
            var gift = new Rect(row.center.x - 32, row.center.y - 41, 64, 64);
            DrawPassIconShadow(gift);
            PaintArt(gift, "gift", scaleMode: ScaleMode.ScaleToFit, shadow: true);
            DrawBattlePassPremiumAccess(button, "View Premium track rewards");
            return;
        }

        var rewards = premium ? BattlePassTiers[tier].Premium : BattlePassTiers[tier].Free;
        if (Event.current.type == EventType.Repaint)
        {
            for (int i = 0; i < rewards.Length; i++)
            {
                var icon = PassRewardLayout(row, rewards.Length, i, out var label, out var fontSize);
                DrawBattlePassRewardIcon(icon, rewards[i].Kind);
                DrawBattlePassRewardAmount(label, rewards[i].Kind, rewards[i].Amount, fontSize);
            }
        }
        if (claimable)
        {
            var track = premium ? "Premium" : "Free";
            var tooltip = tier == 0 ? "Claim welcome reward" : $"Claim {track} tier {tier}";
            if (ArtButton(button, "green", tooltip, "Claim", 17, fitLabel: false))
                ClaimPassCard(row, tier, premium, viewportOrigin);
            DrawHomeRewardDot(new Rect(button.xMax - 9, button.y - 4, 13, 13));
            return;
        }
        var corner = new Vector2(row.xMax + 1, row.yMax - 6);
        if (claimed)
        {
            var check = new Rect(corner.x - 13, corner.y - 13, 26, 26);
            PaintPopupLayer(check, new Color32(29, 128, 45, 255), 13f);
            DrawVideoCheck(check);
        }
        else if (premium && !battlePass.premium)
            DrawBattlePassLock(corner);
    }

    private static void DrawBattlePassLock(Vector2 center)
    {
        var x = center.x;
        var y = center.y;
        var edge = new Color32(181, 103, 26, 255);
        PaintPopupLayer(new Rect(x - 8, y - 14, 16, 20), edge, 8f);
        PaintPopupLayer(new Rect(x - 7, y - 13, 14, 18), new Color32(255, 225, 99, 255), 7f);
        PaintPopupLayer(new Rect(x - 4, y - 10, 8, 12), edge, 4f);
        PaintPopupLayer(new Rect(x - 12, y - 4, 24, 18), edge, 6f);
        DrawPassGradient(new Rect(x - 11, y - 3, 22, 15), new Color32(255, 245, 131, 255), PassRim, 5f);
        PaintPopupLayer(new Rect(x - 3, y, 6, 6), Cocoa, 3f);
        PaintPopupLayer(new Rect(x - 1.5f, y + 3, 3, 6), Cocoa, 1f);
    }

    private static void DrawPremiumOrbit(Vector2 center, int tier)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (passOrbit == null)
        {
            // One transparent halo per visible row. Fade to clear at the row boundaries.
            const int width = 384, height = (int)BattlePassRowPitch * 2;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float dx = (x + .5f) / width * 2f - 1f;
                float dy = (y + .5f) / height * 2f - 1f;
                float halo = Mathf.Clamp01(1f - dx * dx - dy * dy);
                float v = (dy - .48f * dx) * 2.65f;
                float orbit = Mathf.Clamp01(1f - Mathf.Abs(1.3f * dx * dx + v * v - 1f) * 14f);
                var color = Color.Lerp(new Color32(195, 111, 255, 255), new Color32(255, 226, 149, 255), orbit);
                color.a = Mathf.Max(.75f * halo, .7f * orbit);
                pixels[y * width + x] = color;
            }
            passOrbit = MakeUiTexture("Premium orbit", width, height, pixels);
        }
        var area = new Rect(center.x - 96, center.y - BattlePassRowPitch * .5f, 192, BattlePassRowPitch);
        bool flip = tier % 2 != 0;
        GUI.DrawTextureWithTexCoords(area, passOrbit, flip ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1));
        float side = flip ? -1 : 1;
        DrawRankingSparkle(center + new Vector2(side * 75, -37), 5, new Color32(255, 244, 185, 255));
        DrawRankingSparkle(center + new Vector2(-side * 70, 38), 3, new Color32(228, 209, 255, 255));
    }

    private static void DrawBattlePassCardSurface(Rect row, bool premium)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (passFreeCard == null) passFreeCard = CreatePassTile(false, false);
        if (passPremiumCard == null) passPremiumCard = CreatePassTile(false, true);
        // Keep the reward centered in the square body, excluding the inward pointer.
        var surface = new Rect(row.x - 16, row.y, row.width + 32, row.height + 3);
        var texture = premium ? passPremiumCard : passFreeCard;
        GUI.DrawTexture(new Rect(surface.x, surface.y + 3, surface.width, surface.height), texture,
            ScaleMode.StretchToFill, true, 0, new Color32(24, 40, 130, 145), 0, 0);
        GUI.DrawTexture(surface, texture);
    }

    private static Texture2D CreatePassTile(bool marker, bool highlighted)
    {
        // Bake the rounded outline, bevel and highlight once in local coordinates.
        var size = marker ? 46f : BattlePassCardSize;
        var width = (int)(size + (marker ? 0 : 32)) * 2;
        var height = (int)(size + (marker ? 0 : 3)) * 2;
        var pixels = new Color32[width * height];
        Color rim = highlighted ? new Color32(226, 147, 42, 255) : new Color32(56, 126, 215, 255);
        Color top = highlighted ? new Color32(255, 248, 188, 255) : new Color32(177, 231, 255, 255);
        Color bottom = highlighted ? new Color32(255, 211, 109, 255) : new Color32(114, 176, 255, 255);
        if (marker)
        {
            rim = highlighted ? new Color32(40, 111, 40, 255) : new Color32(30, 75, 167, 255);
            top = highlighted ? new Color32(166, 231, 66, 255) : new Color32(138, 217, 255, 255);
            bottom = highlighted ? new Color32(69, 174, 36, 255) : new Color32(43, 135, 235, 255);
        }

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            float dx = (x + .5f - width * .5f) * .5f;
            float dy = (y + .5f) * .5f - size * .5f;
            float edge;
            if (marker)
            {
                var u = Mathf.Max(0, Mathf.Abs(dx + dy) * .7071f - 9f);
                var v = Mathf.Max(0, Mathf.Abs(dx - dy) * .7071f - 9f);
                edge = Mathf.Sqrt(u * u + v * v) - 8f;
            }
            else
            {
                var u = Mathf.Max(0, Mathf.Abs(dx) - (size * .5f - 15f));
                var v = Mathf.Max(0, Mathf.Abs(dy) - (size * .5f - 15f));
                edge = Mathf.Sqrt(u * u + v * v) - 15f;
                var tip = (highlighted ? -dx : dx) - size * .5f;
                if (tip > -8f)
                    edge = Mathf.Min(edge, (tip + Mathf.Abs(dy) - 14f) * .7071f);
            }
            var t = dy / size + .5f;
            var face = Color.Lerp(top, bottom, t);
            var bevel = Color.Lerp(top, rim, t);
            var border = Color.Lerp(rim, bevel, Mathf.Clamp01(-edge - .8f));
            if (highlighted && !marker && edge < 0f)
            {
                // Golden rays and a fine inset highlight follow the card's rounded outline.
                var radius = Mathf.Sqrt(dx * dx + dy * dy);
                var rays = Mathf.SmoothStep(0f, 1f, .5f + 2f * Mathf.Cos(16f * Mathf.Atan2(dy, dx)));
                face = Color.Lerp(new Color32(255, 247, 182, 255), new Color32(255, 180, 48, 255),
                    Mathf.Clamp01(radius / 64f) * (.64f + .36f * t));
                face = Color.Lerp(face, new Color32(255, 255, 225, 255), .44f * rays);
                face = Color.Lerp(face, Color.white, .82f * Mathf.Clamp01(1.5f - Mathf.Abs(edge + 6f)));
                border = Color.Lerp(border, new Color32(255, 215, 58, 255), .65f * Mathf.Clamp01(-edge - 1));
            }
            var color = Color.Lerp(border, face, Mathf.Clamp01(-edge - (marker ? 2f : 3.5f)));
            color.a = Mathf.Clamp01(.5f - edge);
            pixels[(height - 1 - y) * width + x] = color;
        }
        return MakeUiTexture(marker ? "Pass tier" : "Pass reward", width, height, pixels);
    }

    private void ClaimPassCard(Rect row, int tier, bool premium, Vector2 viewportOrigin)
    {
        if (!ClaimBattlePassReward(tier, premium, battlePassViewedSeason)) return;
        var rewards = premium ? BattlePassTiers[tier].Premium : BattlePassTiers[tier].Free;
        for (int i = 0; i < rewards.Length; i++)
        {
            // Gold uses the same coin stream as the level-win popup. Heart and
            // booster rewards keep an icon flight to their matching counter.
            if (rewards[i].Kind != PassReward.Coins &&
                rewards[i].Kind != PassReward.UnlimitedHearts &&
                BattlePassBooster(rewards[i].Kind) == Booster.None)
                continue;
            var icon = PassRewardLayout(row, rewards.Length, i, out _, out _);
            icon.position += viewportOrigin;
            passFlights.Add((rewards[i].Kind, rewards[i].Amount, icon, Time.unscaledTime + i * .095f));
        }
    }

    // The card and its flying copies use the same positions regardless of claim state.
    private static Rect PassRewardLayout(Rect row, int count, int index, out Rect label, out int fontSize)
    {
        var items = new Rect(row.x + 4, row.y + 6, row.width - 8, row.height - 20);
        int columns = count == 4 ? 2 : Mathf.Min(3, count);
        int rows = (count + columns - 1) / columns;
        float cellWidth = items.width / columns;
        float labelHeight = count == 1 ? 22 : 16;
        float maxIconSize = rows == 2 ? 28f : 57f;
        float iconSize = Mathf.Min(Mathf.Min(maxIconSize, cellWidth - 5f), items.height / rows - labelHeight - 1);
        float lineHeight = iconSize + labelHeight + 1;
        float top = items.center.y - rows * lineHeight * .5f;
        fontSize = count == 1 ? 20 : columns == 2 ? 15 : 13;
        int line = index / columns;
        int onLine = Mathf.Min(columns, count - line * columns);
        float center = items.center.x + (index % columns - (onLine - 1) * .5f) * cellWidth;
        float y = top + line * lineHeight;
        label = new Rect(center - cellWidth * .5f, y + iconSize + 1, cellWidth, labelHeight);
        return new Rect(center - iconSize * .5f, y, iconSize, iconSize);
    }

    private void DrawBattlePassRewardAmount(Rect label, PassReward kind, int amount, int fontSize)
    {
        if (label.width > 70 && kind is (PassReward.UnlimitedHearts or PassReward.DoubleSpeed))
        {
            DrawPassClock(new Vector2(label.center.x - 23, label.center.y + 1), 9);
            label.x += 10;
        }
        ArtText(label, BattlePassRewardAmount(kind, amount), fontSize, Color.white, PassInk);
    }

    private static string BattlePassRewardAmount(PassReward kind, int amount) => kind switch
    {
        PassReward.Coins => amount.ToString(CultureInfo.InvariantCulture),
        PassReward.UnlimitedHearts or PassReward.DoubleSpeed => $"{amount}m",
        _ => $"×{amount}"
    };

    private static void DrawPassIconShadow(Rect bounds)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (passIconShadow == null)
        {
            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + .5f) * 2f / size - 1f;
                float dy = (y + .5f) * 2f / size - 1f;
                float alpha = Mathf.SmoothStep(0f, 1f, (1f - dx * dx - dy * dy) * 1.35f);
                pixels[y * size + x] = new Color32(41, 20, 53, (byte)(122 * alpha));
            }
            passIconShadow = MakeUiTexture("Pass reward shadow", size, size, pixels);
        }
        GUI.DrawTexture(new Rect(bounds.x - .13f * bounds.width, bounds.y + .22f * bounds.height,
            bounds.width * 1.26f, bounds.height * .91f), passIconShadow);
    }

    private void DrawBattlePassRewardIcon(Rect bounds, PassReward kind)
    {
        if (kind != PassReward.DoubleSpeed) DrawPassIconShadow(bounds);
        switch (kind)
        {
            case PassReward.Coins:
                PaintCoin(bounds);
                break;
            case PassReward.UnlimitedHearts:
                DrawHeartRewardIcon(bounds);
                ArtText(bounds, "∞", Mathf.RoundToInt(bounds.width * .54f), Color.white, Cocoa);
                break;
            case PassReward.DoubleSpeed:
                var width = bounds.width + Mathf.Min(10f, bounds.width * .17f);
                var height = bounds.height * .72f;
                var badge = new Rect(bounds.center.x - width * .5f, bounds.center.y - height * .5f, width, height);
                var outline = new Color32(32, 66, 12, 255);
                DrawPassIconShadow(badge);
                PaintArt(badge, "green", shadow: true);
                DrawSpeedChevrons(new Rect(badge.x + 3, badge.y, width * .41f, height), Mathf.RoundToInt(width * .18f), outline);
                ArtText(new Rect(badge.x + width * .47f, badge.y, width * .49f, height), "2×",
                    Mathf.RoundToInt(width * .29f), Color.white, outline);
                break;
            default:
                PaintArt(bounds, "booster" + ((int)BattlePassBooster(kind) - 1), scaleMode: ScaleMode.ScaleToFit, shadow: true);
                break;
        }
    }
}
