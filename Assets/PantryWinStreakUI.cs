using UnityEngine;

public sealed partial class PantryGameplay
{
    private const float StreakPitch = 78;
    private static readonly Color StreakInk = new Color32(28, 19, 103, 255);
    private static readonly Color StreakGold = new Color32(255, 223, 75, 255);
    private static readonly Color StreakCyan = new Color32(91, 240, 255, 255);
    private bool streakOpen, streakPointerDown, streakDragging;
    private float streakOffset, streakDragY;

    private static string StreakLossMessage()
    {
        foreach (var prize in StreakPrizes)
            if (prize.Wins > BestWinStreak)
                return $"Next chest resets to 0/{prize.Wins} wins.";
        return "You keep all earned rewards.";
    }

    private void DrawStreakUnlock()
    {
        DimScreen();
        var panel = new Rect(35, 173, 330, 358);
        DrawRaisedPopup(panel, "Win Streak", 31);
        if (PopupCloseButton(panel, "Close Win Streak introduction"))
        {
            CompleteStreakUnlock(false);
            return;
        }
        PaintArt(new Rect(139, 222, 122, 111), "streakChest", scaleMode: ScaleMode.ScaleToFit, shadow: true);
        ArtText(new Rect(60, 338, 280, 32), "Unlocked!", 25, Cocoa);
        ArtText(new Rect(52, 372, 296, 48), "Win levels in a row to unlock chests.\nClaim each chest once.", 17, Cocoa);
        if (ArtButton(new Rect(118, 439, 164, 49), "green", "View Win Streak", "Go To", 21, fitLabel: false))
            CompleteStreakUnlock(true);
    }

    private void CompleteStreakUnlock(bool viewPrizes)
    {
        if (!StreakUnlockDue) return;
        PlayerPrefs.SetInt(StreakUnlockSeenKey, 1);
        SaveEconomy();
        if (viewPrizes) OpenWinStreak();
    }

    private void OpenWinStreak()
    {
        if (!WinStreakUnlocked) return;
        streakOpen = true;
        streakPointerDown = streakDragging = false;
        int pending = FirstPendingStreakPrize();
        int focus = pending >= 0 ? StreakPrizes[pending].Wins : WinStreak;
        streakOffset = Mathf.Max(0, focus - 3) * StreakPitch;
    }

    private void DrawHomeStreak()
    {
        if (!WinStreakUnlocked) return;
        const string tooltip = "Win Streak";
        var button = new Rect(11, 335, 72, 78);
        DrawHomeRoundBadge(PressedButtonArt(button, tooltip, new Rect(12, 335, 69, 69)));
        var chest = AnimatedHomeItem(new Rect(20, 340, 53, 51), 2.2f);
        PaintArt(PressedButtonArt(button, tooltip, chest), "streakChest", scaleMode: ScaleMode.ScaleToFit, shadow: true);
        var label = PressedButtonArt(button, tooltip, new Rect(10, 390, 74, 23));
        PaintArt(label, "pill");
        ArtText(label, tooltip, 13, Cocoa);
        if (WinStreak > 0 && Event.current.type == EventType.Repaint)
        {
            var badge = new Rect(7, 331, 29, 24);
            PaintPopupLayer(badge, Color.white, 12);
            DrawPassGradient(new Rect(badge.x + 2, badge.y + 2, 25, 20), StreakGold, new Color32(234, 92, 7, 255), 10);
            ArtText(badge, WinStreak.ToString(), WinStreak < 100 ? 14 : 10, Color.white, Cocoa);
        }
        if (PendingStreakPrizes != 0) DrawHomeRewardDot(new Rect(button.xMax - 18, button.y - 2, 18, 18));
        if (AudioButton(button, tooltip)) OpenWinStreak();
    }

    private void DrawVictoryStreak(Rect picture, bool ready)
    {
        var button = new Rect(picture.xMax + 7, picture.center.y - 41, 62, 82);
        var center = button.center;
        if (Event.current.type == EventType.Repaint)
        {
            var bob = Mathf.Sin(Time.unscaledTime * 3.5f) * 2;
            PaintArt(new Rect(center.x - 28, center.y - 34 + bob, 56, 51), "streakChest",
                scaleMode: ScaleMode.ScaleToFit, shadow: true);
            if (PendingStreakPrizes != 0)
                DrawHomeRewardDot(new Rect(button.xMax - 16, button.y + 3, 16, 16));
            var badge = new Rect(center.x - 16, center.y + 3, 32, 24);
            PaintPopupLayer(badge, StreakInk, 12);
            ArtText(badge, victoryStreak.ToString(), victoryStreak < 100 ? 17 : 12, StreakGold);
            ArtText(new Rect(center.x - 33, center.y + 25, 66, 20), "Streak", 14, Cocoa);
            if (victoryPrize >= 0)
            {
                var items = StreakPrizes[victoryPrize].Items;
                var y = center.y - items.Length * 24;
                var waiting = (PendingStreakPrizes & (1 << victoryPrize)) != 0;
                ArtText(new Rect(43, y - 22, 66, 21), waiting ? "Ready!" : "Claimed", 14, Cocoa);
                foreach (var item in items)
                {
                    DrawBattlePassRewardIcon(new Rect(60, y, 33, 33), item.Kind);
                    ArtText(new Rect(43, y + 29, 66, 19), BattlePassRewardAmount(item.Kind, item.Amount), 16, Color.white, StreakInk);
                    y += 48;
                }
            }
        }
        if (ready && AudioButton(button, "View Win Streak")) OpenWinStreak();
    }

    private void DrawWinStreak(float top, float bottom)
    {
        var e = Event.current;
        var back = e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape;
        if (back) e.Use();
        PaintArt(screenBounds, "streakSky", scaleMode: ScaleMode.ScaleAndCrop);
        if (back || PopupCloseButton(new Rect(0, top + 25, 383, 40), "Close Win Streak"))
        {
            streakOpen = streakPointerDown = streakDragging = false;
            return;
        }
        var count = WinStreak;
        var best = BestWinStreak;
        var viewport = Rect.MinMaxRect(0, top + 142, 400, screenBounds.yMax);
        float baseInset = screenBounds.yMax - bottom + 85;
        var maxScroll = Mathf.Max(0, (StreakPrizes[StreakPrizes.Length - 1].Wins - 1) * StreakPitch + baseInset + 75 - viewport.height);
        HandleStreakScroll(viewport, maxScroll);

        GUI.BeginGroup(viewport);
        int pending = PendingStreakPrizes;
        float baseY = viewport.height - baseInset + streakOffset;
        int last = StreakPrizes[StreakPrizes.Length - 1].Wins;
        int firstVisible = Mathf.Max(1, Mathf.FloorToInt(streakOffset / StreakPitch));
        int lastVisible = Mathf.Min(last, Mathf.CeilToInt(baseY / StreakPitch) + 2);
        if (e.type == EventType.Repaint)
            for (int i = firstVisible; i <= lastVisible; i++)
                DrawStreakLink(baseY - (i - 1) * StreakPitch, i <= count);
        for (int i = firstVisible; i <= lastVisible; i++)
        {
            float y = baseY - (i - 1) * StreakPitch;
            int prize = StreakPrizeIndex(i);
            bool claimable = prize >= 0 && (pending & (1 << prize)) != 0;
            if (e.type == EventType.Repaint)
            {
                if (prize >= 0) DrawStreakChest(y, prize, best >= i && !claimable, count >= i || claimable);
                DrawStreakNode(y, i, count);
            }
            if (claimable)
            {
                var button = new Rect(142, y + 19, 94, 32);
                if (ArtButton(button, "green", $"Claim chest at {i} wins", "Claim", 18, fitLabel: false))
                    ClaimStreakPrize(prize);
                DrawHomeRewardDot(new Rect(button.xMax - 10, button.y - 4, 14, 14));
            }
        }
        GUI.EndGroup();
        if (e.type != EventType.Repaint) return;

        var title = new Rect(15, top + 3, 337, 58);
        var purple = new Color32(116, 26, 166, 255);
        var shadow = title;
        shadow.y += 5;
        ArtText(shadow, "WIN STREAK", 43, purple, StreakInk);
        ArtText(title, "WIN STREAK", 43, StreakGold, purple);
        var plaque = new Rect(36, top + 66, 328, 76);
        PaintPopupLayer(plaque, StreakInk, 20);
        DrawPassGradient(new Rect(37, top + 65, 326, 73), StreakCyan, new Color32(75, 98, 243, 255), 19);
        DrawPassGradient(new Rect(40, top + 68, 320, 67), new Color32(82, 68, 201, 255), StreakInk, 16);
        ArtText(new Rect(41, top + 70, 318, 24), $"Streak  {count}     •     Best  {best}", 20, StreakGold, StreakInk);
        ArtText(new Rect(41, top + 94, 318, 19), "Win levels in a row. Claim each chest once.", 14, Color.white);
        ArtText(new Rect(41, top + 111, 318, 20), "Losing or leaving resets your streak.", 14, new Color32(179, 227, 255, 255));
    }

    private void HandleStreakScroll(Rect viewport, float max)
    {
        var e = Event.current;
        switch (e.type)
        {
            case EventType.MouseDown when e.button == 0:
                streakPointerDown = viewport.Contains(e.mousePosition);
                streakDragging = false;
                streakDragY = e.mousePosition.y;
                break;
            case EventType.MouseDrag when streakPointerDown:
                var delta = e.mousePosition.y - streakDragY;
                if (!streakDragging && Mathf.Abs(delta) < 6f) break;
                if (!streakDragging) GUIUtility.hotControl = 0;
                streakDragging = true;
                streakOffset += delta;
                streakDragY = e.mousePosition.y;
                e.Use();
                break;
            case EventType.MouseUp:
                if (streakDragging) e.Use();
                streakPointerDown = streakDragging = false;
                break;
            case EventType.ScrollWheel when viewport.Contains(e.mousePosition):
                streakOffset -= e.delta.y * 24;
                e.Use();
                break;
        }
        streakOffset = Mathf.Clamp(streakOffset, 0, max);
    }

    private static void DrawStreakLink(float y, bool reached)
    {
        var color = reached ? StreakGold : StreakCyan;
        PaintPopupLayer(new Rect(77, y, 30, StreakPitch + 2), new Color32(44, 129, 255, 85), 10);
        PaintPopupLayer(new Rect(82, y, 20, StreakPitch + 2), StreakInk, 6);
        PaintPopupLayer(new Rect(85, y, 14, StreakPitch + 2), reached ? new Color32(239, 132, 25, 255) : new Color32(35, 122, 239, 255), 6);
        PaintPopupLayer(new Rect(87, y, 8, StreakPitch + 2), color, 4);
        PaintPopupLayer(new Rect(88, y, 3, StreakPitch + 2), Color.white, 2);
        DrawRankingSparkle(new Vector2(92, y + StreakPitch * .5f), 6, Color.white);
    }

    private void DrawStreakNode(float y, int wins, int count)
    {
        bool done = wins <= count;
        var rim = done ? StreakGold : StreakCyan;
        PaintPopupLayer(new Rect(65, y - 24, 54, 54), StreakInk, 27);
        DrawPassGradient(new Rect(66, y - 26, 52, 52), Color.white, rim, 26);
        PaintPopupLayer(new Rect(69, y - 23, 46, 46), StreakInk, 23);
        DrawPassGradient(new Rect(71, y - 21, 42, 42),
            done ? new Color32(179, 244, 30, 255) : new Color32(48, 188, 255, 255),
            done ? new Color32(14, 154, 62, 255) : new Color32(72, 54, 207, 255), 21);
        ArtText(new Rect(68, y - 21, 48, 42), wins.ToString(), 23, Color.white, StreakInk);
        if (wins != Mathf.Min(count, StreakPrizes[StreakPrizes.Length - 1].Wins)) return;
        var shipY = y + Mathf.Sin(Time.unscaledTime * 3f) * 3;
        DrawRankingSparkle(new Vector2(36, shipY + 25), 8, StreakGold);
        DrawAircraft(new Rect(13, shipY - 25, 46, 50), AircraftEntryColor, 0, shadow: true);
    }

    private void DrawStreakChest(float y, int index, bool claimed, bool reached)
    {
        var items = StreakPrizes[index].Items;
        var light = reached ? StreakGold : StreakCyan;
        var dock = new Rect(163, y - 23, 200, 65);
        PaintPopupLayer(new Rect(106, y + 7, 93, 12), StreakInk, 6);
        PaintPopupLayer(new Rect(106, y + 8, 93, 6), light, 3);
        DrawPremiumOrbit(new Vector2(246, y), index);
        PaintPopupLayer(dock, StreakInk, 28);
        DrawPassGradient(new Rect(164, y - 25, 198, 62), light, new Color32(79, 82, 202, 255), 28);
        DrawPassGradient(new Rect(167, y - 22, 192, 56), new Color32(47, 72, 171, 255), StreakInk, 25);
        float hover = Mathf.Sin(Time.unscaledTime * 2.6f + index) * 3;
        PaintArt(new Rect(144, y - 45 + hover, 85, 77), "streakChest", scaleMode: ScaleMode.ScaleToFit, shadow: true);
        if (claimed)
        {
            var badge = new Rect(198, y + 10, 26, 26);
            PaintPopupLayer(badge, Color.white, 13);
            DrawPassGradient(new Rect(199, y + 11, 24, 24), new Color32(149, 233, 32, 255), new Color32(12, 154, 48, 255), 12);
            DrawVideoCheck(badge);
        }
        for (int j = 0; j < items.Length; j++)
        {
            float x = 289 + (j - (items.Length - 1) * .5f) * 40;
            var item = items[j];
            DrawBattlePassRewardIcon(new Rect(x - 16, y - 21, 32, 32), item.Kind);
            ArtText(new Rect(x - 23, y + 10, 46, 21), BattlePassRewardAmount(item.Kind, item.Amount), 16, Color.white, StreakInk);
        }
    }
}
