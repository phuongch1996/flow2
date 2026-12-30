using System;
using System.Globalization;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const int SpeedUnlockLevel = 2;
    private const int SpeedPrice = 500;
    private const int SpeedDuration = 15 * 60;
    private const string SpeedSelectedKey = "Pantry.Speed.Selected";
    private const string Speed15UntilKey = "Pantry.Speed.1_5.Until";
    private const string Speed2UntilKey = "Pantry.Speed.2.Until";
    private const string SpeedTutorialKey = "Pantry.Speed.TutorialSeen";
    private const string SpeedTutorialPurchaseKey = "Pantry.Speed.TutorialPurchasePending";
    private bool SpeedTutorialPurchaseRequired => !practice && PlayerPrefs.GetInt(SpeedTutorialPurchaseKey, 0) != 0;
    private int speedTier;
    private long speed15Until;
    private long speed2Until;
    private bool speedPopupOpen;
    private bool pendingSpeedTutorial;
    private bool speedTutorialFocus;
    private float speedPopupOpenedAt;
    private float speedTutorialOpenedAt;
    private string speedStatus;
    private bool SpeedUnlocked => practice || Mathf.Max(level, PlayerPrefs.GetInt(CampaignProgressKey, 1)) >= SpeedUnlockLevel;
    private bool SpeedOverlayOpen => speedPopupOpen || speedTutorialFocus;
    private float SpeedOverlayOpenedAt => speedPopupOpen ? speedPopupOpenedAt : speedTutorialOpenedAt;
    private static long SpeedClock => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private float GameplaySpeed => !SpeedUnlocked ? 1f : Mathf.Max(speedTier == 2 ? 2f : speedTier == 1 ? 1.5f : 1f,
        autoSpeedActive ? 1.5f : 1f);

    private void LoadSpeedState()
    {
        long.TryParse(PlayerPrefs.GetString(Speed15UntilKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out speed15Until);
        long.TryParse(PlayerPrefs.GetString(Speed2UntilKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out speed2Until);
        speedTier = Mathf.Clamp(PlayerPrefs.GetInt(SpeedSelectedKey, 0), 0, 2);
        RefreshSpeedEntitlements(SpeedClock, Time.unscaledTime);
    }

    private void SaveSpeedState()
    {
        PlayerPrefs.SetInt(SpeedSelectedKey, speedTier);
        PlayerPrefs.SetString(Speed15UntilKey, speed15Until.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.SetString(Speed2UntilKey, speed2Until.ToString(CultureInfo.InvariantCulture));
        SaveEconomy();
    }

    private float SpeedChangeAnchor(float now) => MechanicCinematicActive ? mechanicPauseStartedAt : speedPopupOpen ? speedPopupOpenedAt :
        speedTutorialFocus ? speedTutorialOpenedAt : AttemptExitOpen ? attemptExitOpenedAt : settingsOpen ? settingsOpenedAt :
        tutorialOpen ? tutorialOpenedAt : BoosterIntroductionOpen ? boosterIntroductionOpenedAt :
        purchaseBooster != Booster.None ? boosterPurchaseOpenedAt : now;

    private void RescaleForSpeed(float previous, float now)
    {
        var next = GameplaySpeed;
        if (!Mathf.Approximately(previous, next))
            ShiftWorkerTimers(SpeedChangeAnchor(now), previous / next, 0);
    }

    private void RefreshSpeedEntitlements(long clock, float now)
    {
        var previous = GameplaySpeed;
        var oldTier = speedTier;
        if (speedTier == 2 && speed2Until <= clock)
            speedTier = speed15Until > clock ? 1 : 0;
        if (speedTier == 1 && speed15Until <= clock)
            speedTier = 0;
        if (oldTier == speedTier)
            return;
        RescaleForSpeed(previous, now);
        SaveSpeedState();
    }

    private bool SelectSpeedTier(int tier, long clock, float now)
    {
        RefreshSpeedEntitlements(clock, now);
        if (!SpeedUnlocked || SpeedTutorialPurchaseRequired || speedTutorialFocus || tier < 0 || tier > 2 ||
            (tier == 1 && speed15Until <= clock) || (tier == 2 && speed2Until <= clock))
            return false;
        var previous = GameplaySpeed;
        speedTier = tier;
        autoSpeedActive = false;
        RescaleForSpeed(previous, now);
        SaveSpeedState();
        return true;
    }

    private bool TryBuySpeed15(long clock, float now)
    {
        if (!SpeedUnlocked || speedTutorialFocus)
            return false;
        if (speed15Until > clock && !SpeedTutorialPurchaseRequired)
            return SelectSpeedTier(1, clock, now);
        if (Gold < SpeedPrice)
        {
            speedStatus = "Not enough gold";
            return false;
        }
        PlayerPrefs.SetInt(GoldKey, Gold - SpeedPrice);
        speed15Until = Math.Max(clock, speed15Until) + SpeedDuration;
        if (SpeedTutorialPurchaseRequired)
        {
            PlayerPrefs.SetInt(SpeedTutorialKey, 1);
            PlayerPrefs.SetInt(SpeedTutorialPurchaseKey, 0);
        }
        SelectSpeedTier(1, clock, now);
        speedStatus = string.Empty;
        CloseSpeedPopup();
        return true;
    }

    private bool GrantDoubleSpeed(long clock, float now)
    {
        if (!SpeedUnlocked || ClearingLocalData || SpeedTutorialPurchaseRequired || speedTutorialFocus)
            return false;
        speed2Until = clock + SpeedDuration;
        SelectSpeedTier(2, clock, now);
        speedStatus = string.Empty;
        CloseSpeedPopup();
        return true;
    }

    private void RequestDoubleSpeedAd()
    {
        if (!SpeedUnlocked || SpeedTutorialPurchaseRequired || speedTutorialFocus)
            return;
        if (speed2Until > SpeedClock)
        {
            SelectSpeedTier(2, SpeedClock, Time.unscaledTime);
            CloseSpeedPopup();
            return;
        }
        var delivered = false;
        speedStatus = string.Empty;
        var accepted = ads != null && ads.TryShowReward(() =>
        {
            if (delivered || this == null || ClearingLocalData)
                return;
            delivered = true;
            GrantDoubleSpeed(SpeedClock, Time.unscaledTime);
        });
        if (!accepted)
            speedStatus = "Video unavailable";
    }

    private void PrepareSpeedTutorial()
    {
        speedPopupOpen = false;
        speedTutorialFocus = false;
        pendingSpeedTutorial = !practice && !IsMechanicPreview &&
            ((level == SpeedUnlockLevel && PlayerPrefs.GetInt(SpeedTutorialKey, 0) == 0) || SpeedTutorialPurchaseRequired);
    }

    private void TryOpenSpeedTutorial()
    {
        if (!pendingSpeedTutorial || atHome || DailyUnlockOpen || AircraftUnlockOpen || AttemptExitOpen || tutorialOpen || BoosterIntroductionOpen || settingsOpen ||
            heartShopOpen || purchaseBooster != Booster.None || levelCleared || lost || SpeedOverlayOpen)
            return;
        pendingSpeedTutorial = false;
        // Older onboarding saves may predate the starter gold grant.
        if (Gold < SpeedPrice)
        {
            PlayerPrefs.SetInt(GoldKey, SpeedPrice);
            SaveEconomy();
        }
        if (SpeedTutorialPurchaseRequired)
        {
            OpenSpeedPopup();
            return;
        }
        speedTutorialFocus = true;
        speedTutorialOpenedAt = Time.unscaledTime;
    }

    private void OpenSpeedPopup()
    {
        if (!SpeedUnlocked || atHome || speedPopupOpen)
            return;
        var now = Time.unscaledTime;
        if (speedTutorialFocus)
        {
            speedTutorialFocus = false;
            PlayerPrefs.SetInt(SpeedTutorialPurchaseKey, 1);
            SaveEconomy();
            ShiftWorkerTimers(speedTutorialOpenedAt, 1f, now - speedTutorialOpenedAt);
        }
        speedPopupOpen = true;
        speedPopupOpenedAt = now;
        speedStatus = string.Empty;
    }

    private void CloseSpeedPopup()
    {
        if (!speedPopupOpen || SpeedTutorialPurchaseRequired)
            return;
        speedPopupOpen = false;
        ShiftWorkerTimers(speedPopupOpenedAt, 1f, Time.unscaledTime - speedPopupOpenedAt);
    }

    private static Rect SpeedButtonBounds(float headerTop) => new Rect(307, headerTop, 84, 44);

    private static string SpeedTimeLeft(long until, long clock)
    {
        var remaining = Math.Max(0, until - clock);
        return $"{remaining / 60:00}:{remaining % 60:00}";
    }

    private void DrawSpeedButton(float headerTop)
    {
        if (!SpeedUnlocked)
            return;
        const string tooltip = "Open speed controls";
        var bounds = SpeedButtonBounds(headerTop);
        var face = new Rect(bounds.x, bounds.y + 4, bounds.width, 36);
        var outline = new Color32(32, 66, 12, 255);
        PaintArt(PressedButtonArt(bounds, tooltip, face), "green",
            GUI.enabled ? Color.white : new Color(.62f, .62f, .62f), shadow: true);
        DrawSpeedChevrons(PressedButtonArt(bounds, tooltip, new Rect(313, face.y, 24, face.height)), 15, outline);
        var label = GameplaySpeed >= 2f ? "2×" : GameplaySpeed >= 1.5f ? "1.5×" : "1×";
        ArtText(PressedButtonArt(bounds, tooltip, new Rect(337, face.y, 49, face.height)), label, 18, Color.white, outline);
        var until = speedTier == 2 ? speed2Until : speedTier == 1 ? speed15Until : 0;
        if (until > SpeedClock)
            ArtText(new Rect(bounds.x, face.yMax - 1, bounds.width, 18), SpeedTimeLeft(until, SpeedClock), 14, Color.white, Cocoa);
        if (AudioButton(bounds, tooltip))
            OpenSpeedPopup();
    }

    private void DrawSpeedChevrons(Rect bounds, int size, Color outline)
    {
        var arrowWidth = bounds.width * (13f / 24f);
        ArtText(new Rect(bounds.x, bounds.y, arrowWidth, bounds.height), "\u25B6", size, Color.white, outline);
        ArtText(new Rect(bounds.xMax - arrowWidth, bounds.y, arrowWidth, bounds.height), "\u25B6", size, Color.white, outline);
    }

    private void DrawSpeedPopup(float headerTop)
    {
        DimScreen();
        DrawGold(GoldCounterBounds(headerTop));
        var panel = new Rect(39, 171, 322, 417);
        DrawRaisedPopup(panel, "Speed Up", 32);
        if (!SpeedTutorialPurchaseRequired && PopupCloseButton(panel, "Close speed controls"))
        {
            CloseSpeedPopup();
            return;
        }
        ArtText(new Rect(59, 225, 282, 28), SpeedTutorialPurchaseRequired ? "Buy 1.5× to continue" : "Choose your game speed", 19, Cocoa);
        var clock = SpeedClock;
        for (var tier = 0; tier <= 2; tier++)
        {
            var y = 263 + tier * 92;
            var row = new Rect(58, y, 284, 82);
            PaintPopupLayer(row, new Color32(255, 249, 232, 255), 10f);
            ArtText(new Rect(65, y + 6, 116, 35), tier == 0 ? "1×" : tier == 1 ? "1.5×" : "2×", 28, Cocoa);
            var until = tier == 1 ? speed15Until : speed2Until;
            var active = !SpeedTutorialPurchaseRequired && (tier == 0 || until > clock);
            var caption = tier == 0 ? "Always free" : active ? SpeedTimeLeft(until, clock) : "15 minutes";
            ArtText(new Rect(64, y + 45, 118, 25), caption, 17, Cocoa);
            var button = new Rect(190, y + 17, 140, 48);
            if (active)
            {
                var selected = Mathf.Approximately(GameplaySpeed, tier == 0 ? 1f : tier == 1 ? 1.5f : 2f);
                if (!selected && ArtButton(button, "green", "Use speed " + tier, "Use", 18))
                {
                    SelectSpeedTier(tier, clock, Time.unscaledTime);
                    CloseSpeedPopup();
                    return;
                }
            }
            else if (tier == 1)
            {
                if (DrawIconOfferButton(button, "Buy 1.5× for 500 gold for 15 minutes", "coinClean", "500", 43f))
                {
                    TryBuySpeed15(clock, Time.unscaledTime);
                    return;
                }
            }
            else if (tier == 2 && !SpeedTutorialPurchaseRequired &&
                DrawIconOfferButton(button, "Watch an ad for 2× for 15 minutes", "video", "Watch Ad", 90f))
            {
                RequestDoubleSpeedAd();
                return;
            }
            else if (SpeedTutorialPurchaseRequired && tier != 1)
                ArtText(button, "Locked", 18, Cocoa);
        }
        ArtText(new Rect(59, 546, 282, 24), speedStatus ?? string.Empty, 16, Cocoa);
        if (SpeedTutorialPurchaseRequired)
            DrawSpeedPurchaseTutorial();
    }

    private void DrawSpeedPurchaseTutorial()
    {
        var focus = new Rect(54, 351, 292, 90);
        var shade = new Color(0, 0, 0, .68f);
        Fill(Rect.MinMaxRect(screenBounds.xMin, screenBounds.yMin, screenBounds.xMax, focus.yMin), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, focus.yMax, screenBounds.xMax, screenBounds.yMax), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, focus.yMin, focus.xMin, focus.yMax), shade);
        Fill(Rect.MinMaxRect(focus.xMax, focus.yMin, screenBounds.xMax, focus.yMax), shade);
        var bubble = new Rect(64, 264, 272, 76);
        PaintPopupLayer(bubble, Color.white, 10f);
        ArtText(new Rect(bubble.x + 8, bubble.y + 5, bubble.width - 16, bubble.height - 10),
            "Increase plane speed\nto 1.5×", 22, Cocoa);
        if (Event.current.type == EventType.Repaint)
            for (var row = 0; row < 9; row++)
                PaintPopupLayer(new Rect(bubble.center.x - 9 + row, bubble.yMax + row, 18 - row * 2, 2), Color.white, 1f);
    }

    private void DrawSpeedTutorial(float headerTop)
    {
        var focus = SpeedButtonBounds(headerTop);
        var hole = new Rect(focus.x - 4, focus.y - 4, focus.width + 8, focus.height + 8);
        var shade = new Color(0, 0, 0, .7f);
        Fill(Rect.MinMaxRect(screenBounds.xMin, screenBounds.yMin, screenBounds.xMax, hole.yMin), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, hole.yMax, screenBounds.xMax, screenBounds.yMax), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, hole.yMin, hole.xMin, hole.yMax), shade);
        Fill(Rect.MinMaxRect(hole.xMax, hole.yMin, screenBounds.xMax, hole.yMax), shade);
        var bubble = new Rect(78, focus.yMax + 44, 292, 80);
        PaintPopupLayer(bubble, Color.white, 12f);
        ArtText(new Rect(bubble.x + 10, bubble.y + 8, bubble.width - 20, 64),
            "Tap this button to speed up\nyour planes", 22, Cocoa);
        if (Event.current.type == EventType.Repaint)
        {
            var arrowY = focus.yMax + 15 + Mathf.Sin(Time.unscaledTime * 5f) * 3f;
            PaintPopupLayer(new Rect(focus.center.x - 4, arrowY + 7, 8, 19), Color.white, 2f);
            for (var row = 0; row < 8; row++)
                PaintPopupLayer(new Rect(focus.center.x - row, arrowY + row, row * 2 + 2, 2), Color.white, 1f);
        }
        DrawSpeedButton(headerTop);
    }

    private void UpdateEndgameSpeed(float now)
    {
        if (!SpeedUnlocked || endgameSpeedHandled || levelCleared || lost) return;
        var aircraft = 0;
        foreach (var block in queue)
            if (IsRemainingAircraft(block) && ++aircraft > AutoEndgameAircraftLimit) return;
        foreach (var column in pending)
            foreach (var block in column)
                if (IsRemainingAircraft(block) && ++aircraft > AutoEndgameAircraftLimit) return;
        if (aircraft == 0) return;
        endgameSpeedHandled = true;
        var previous = GameplaySpeed;
        autoSpeedActive = true;
        RescaleForSpeed(previous, now);
    }

    private static bool IsRemainingAircraft(AntBlock block) =>
        block.Remaining > 0 && block.Rule != BlockRule.Clamp && block.Rule != BlockRule.Hammer;
}
