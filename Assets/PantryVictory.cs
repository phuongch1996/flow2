using UnityEngine;

public sealed partial class PantryGameplay
{
    private const int VictoryCoinCount = 10;
    private const float VictoryCoinHold = .65f;
    private const float VictoryCoinDuration = .65f;
    private const float VictoryCoinStagger = .035f;
    private const float VictoryButtonDuration = .22f;
    private const float VictoryButtonStagger = .24f;
    private bool victoryPresentationStarted;
    private float victoryCoinStartedAt;
    private int victoryCoinAmount;
    private (int Tier, int Cores) victoryPass;
    private float victoryPassStartedAt;

    private void ResetVictoryPresentation()
    {
        victoryPresentationStarted = false;
        victoryCoinAmount = 0;
        victoryPass = default;
        victoryStreak = 0;
        victoryPrize = -1;
    }

    private void BeginVictoryPresentation(float now)
    {
        if (victoryPresentationStarted)
            return;
        victoryPresentationStarted = true;
        victoryPassStartedAt = now;
        StartVictoryCoinFlight(winRewardGranted ? (boostedWin ? WinAdMultiplier * WinGold : WinGold) : 0, now);
    }

    private void StartVictoryCoinFlight(int amount, float now)
    {
        victoryCoinAmount = amount;
        victoryCoinStartedAt = now;
    }

    private float VictoryCoinEnd => victoryCoinStartedAt + VictoryCoinHold + VictoryCoinDuration +
        (VictoryCoinCount - 1) * VictoryCoinStagger;

    private bool VictoryPresentationBusy => levelCleared && victoryPresentationStarted && !VictoryNextButtonReady(Time.unscaledTime);

    private bool VictoryButtonsReady(float now) => victoryCoinAmount == 0 || now >= VictoryCoinEnd;

    private float VictoryButtonProgress(int order, float now)
    {
        var start = victoryCoinAmount == 0 ? victoryCoinStartedAt : VictoryCoinEnd;
        return Mathf.Clamp01((now - start - order * VictoryButtonStagger) / VictoryButtonDuration);
    }

    private bool VictoryNextButtonReady(float now) => VictoryButtonProgress(winRewardGranted && !boostedWin ? 1 : 0, now) >= 1f;

    private bool DrawVictoryButton(Rect bounds, string art, string tooltip, string label, int order, float now,
        int fontSize = 20)
    {
        var progress = VictoryButtonProgress(order, now);
        if (progress <= 0f)
            return false;
        var scale = progress < .65f
            ? Mathf.Lerp(.82f, 1.06f, Mathf.SmoothStep(0f, 1f, progress / .65f))
            : Mathf.Lerp(1.06f, 1f, Mathf.SmoothStep(0f, 1f, (progress - .65f) / .35f));
        var animated = new Rect(bounds.center.x - bounds.width * scale * .5f,
            bounds.center.y - bounds.height * scale * .5f + (1f - progress) * 9f,
            bounds.width * scale, bounds.height * scale);
        var previousColor = GUI.color;
        var previousEnabled = GUI.enabled;
        GUI.color = new Color(previousColor.r, previousColor.g, previousColor.b, previousColor.a * progress);
        GUI.enabled = previousEnabled && progress >= 1f;
        // fitLabel=false preserves the requested orange artwork for Next Level.
        var clicked = ArtButton(animated, art, tooltip, label, fontSize, fitLabel: false);
        GUI.color = previousColor;
        GUI.enabled = previousEnabled;
        return clicked;
    }

    private int VictoryCoinsArrived(float now)
    {
        var arrived = 0;
        for (var index = 0; index < VictoryCoinCount; index++)
            if (now >= victoryCoinStartedAt + VictoryCoinHold + index * VictoryCoinStagger + VictoryCoinDuration)
                arrived++;
        return arrived;
    }

    private int VictoryDisplayedGold(float now) => Mathf.Max(0, Gold - victoryCoinAmount +
        victoryCoinAmount * VictoryCoinsArrived(now) / VictoryCoinCount);

    private float VictoryPassInset => victoryPass.Tier > 0 ? 28f : 0f;
    private float VictoryPanelBottom(float now) => 560f + VictoryPassInset;

    private bool TryShowDailyUnlockAfterVictory()
    {
        if (!levelCleared || !DailyUnlockDue ||
            !victoryPresentationStarted || !VictoryButtonsReady(Time.unscaledTime))
            return false;
        OpenDailyUnlock();
        return DailyUnlockOpen;
    }

    private void DrawVictoryPopup(string nextLabel, float headerTop)
    {
        var now = Time.unscaledTime;
        BeginVictoryPresentation(now);
        var ready = VictoryButtonsReady(now);
        if (ready && TryShowDailyUnlockAfterVictory())
        {
            DrawDailyUnlock();
            return;
        }
        if (ready && TryShowAircraftUnlockAfterVictory())
        {
            DrawAircraftUnlock();
            return;
        }
        if (ready && TryShowBattlePassUnlockAfterVictory())
        {
            DrawBattlePassUnlock();
            return;
        }
        if (ready && StreakUnlockDue && !practice && !IsMechanicPreview && level == StreakUnlockLevel - 1)
        {
            DrawStreakUnlock();
            return;
        }
        var inset = VictoryPassInset;
        var panel = Rect.MinMaxRect(33, 146 - inset, 367, VictoryPanelBottom(now));
        DrawVictoryFireworks(now - victoryPopupAt);
        DrawRaisedPopup(panel, "Level Complete!", 31);
        if (VictoryNextButtonReady(now) && HomeUnlocked && PopupCloseButton(panel, "Back to Home"))
        {
            ReturnHome();
            return;
        }
        ArtText(new Rect(84, 195 - inset, 232, 31), "Level " + level, 23, Cocoa);
        var picture = new Rect(115, 234 - inset, 170, 170);
        DrawBoardFrame(picture, shadow: true);
        DrawBoardPreview(picture);
        if (victoryStreak > 0)
            DrawVictoryStreak(picture, VictoryNextButtonReady(now));
        if (victoryPass.Tier > 0)
            DrawVictoryBattlePassProgress(now);
        var goldBounds = GoldCounterBounds(headerTop);
        DrawGold(goldBounds, VictoryDisplayedGold(now));

        if (!ready)
        {
            if (now < victoryCoinStartedAt + VictoryCoinHold)
            {
                PaintCoin(new Rect(151, 433 + inset, 48, 44), pile: true);
                ArtText(new Rect(204, 433 + inset, 56, 44), victoryCoinAmount.ToString(), 28, Color.white, Cocoa);
            }
            DrawVictoryFlyingCoins(now, new Vector2(175, 455 + inset), new Vector2(goldBounds.x + 20, goldBounds.y + 20));
            return;
        }

        var showRewardAd = winRewardGranted && !boostedWin;
        if (showRewardAd && DrawVictoryButton(new Rect(117, 426 + inset, 166, 50.6f), "play", "Watch an ad to triple coins",
                $"▶ ×{WinAdMultiplier} Coins", 0, now, fontSize: 22))
        {
            var version = resultVersion;
            rewardUnavailable = ads == null || !ads.TryShowReward(() => AwardWinAdBonus(version));
            // A synchronous reward adapter can start another flight in this event.
            if (!VictoryButtonsReady(Time.unscaledTime))
                return;
        }
        if (showRewardAd && rewardUnavailable)
            ArtText(new Rect(85, 477 + inset, 230, 16), "Reward ad unavailable", 14, Color.white, Cocoa);
        var actionLabel = nextLabel == "Next level" ? "Next Level" : nextLabel;
        var actionY = (showRewardAd ? 493f : 437f) + inset;
        if (DrawVictoryButton(new Rect(126, actionY, 148, 46), "orange", actionLabel, actionLabel,
                showRewardAd ? 1 : 0, now))
            ContinueAfterVictory();
    }

    private void DrawVictoryFlyingCoins(float now, Vector2 origin, Vector2 target) =>
        DrawCoinFlight(now - victoryCoinStartedAt - VictoryCoinHold, origin, target);

    // The ad bonus restarts only the coins. The Core is awarded once per new level.
    private float VictoryDisplayedCores(float now) =>
        Mathf.SmoothStep(victoryPass.Cores - 1, victoryPass.Cores, (now - victoryPassStartedAt) / VictoryCoinHold);

    private void DrawVictoryBattlePassProgress(float now)
    {
        var meter = new Rect(112, 401, 174, 32);
        DrawBattlePassMeter(meter, victoryPass.Tier, VictoryDisplayedCores(now));
        ArtText(new Rect(meter.x + 5, meter.y + 16, 35, 24), "+1", 19, Color.white, PassInk);
    }

    private void DrawCoinFlight(float elapsedSinceLaunch, Vector2 origin, Vector2 target)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        for (var index = 0; index < VictoryCoinCount; index++)
        {
            var elapsed = elapsedSinceLaunch - index * VictoryCoinStagger;
            if (elapsed < 0f || elapsed >= VictoryCoinDuration)
                continue;
            var progress = elapsed / VictoryCoinDuration;
            var eased = Mathf.SmoothStep(0f, 1f, progress);
            var start = origin + new Vector2((index % 5 - 2) * 9, (index / 5 - .5f) * 12);
            var point = Vector2.Lerp(start, target, eased);
            point += new Vector2((index % 2 == 0 ? -1 : 1) * 30, -65) * Mathf.Sin(progress * Mathf.PI);
            var size = Mathf.Lerp(22, 18, eased);
            PaintCoin(new Rect(point.x - size * .5f, point.y - size * .5f, size, size));
        }
    }
}
