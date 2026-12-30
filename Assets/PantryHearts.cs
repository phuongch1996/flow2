using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const int MaxHearts = 5;
    private const int HeartPrice = 100;
    private const int HeartInterval = 30 * 60;
    private const string HeartsKey = "Pantry.Hearts";
    private const string HeartsInitializedKey = "Pantry.Hearts.Initialized";
    private static bool HeartsUnlocked => HomeUnlocked;
    private const string HeartDueKey = "Pantry.HeartDue";
    private const string UnlimitedHeartsKey = "Pantry.UnlimitedHeartsUntil";
    private static Texture2D heartRewardIcon;

    private int hearts;
    private long nextHeartAt;
    private long unlimitedHeartsUntil;
    private bool attemptActive;
    private bool attemptCharged;
    private bool heartShopOpen;
    private bool reviveOfferOpen;
    private string heartShopStatus;

    private static long HeartClock => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private void LoadHearts()
    {
        hearts = Mathf.Clamp(PlayerPrefs.GetInt(HeartsKey, MaxHearts), 0, MaxHearts);
        long.TryParse(PlayerPrefs.GetString(HeartDueKey), NumberStyles.None, CultureInfo.InvariantCulture, out nextHeartAt);
        long.TryParse(PlayerPrefs.GetString(UnlimitedHeartsKey), NumberStyles.None, CultureInfo.InvariantCulture,
            out unlimitedHeartsUntil);
        RefreshHearts(HeartClock);
    }

    private void SaveHearts()
    {
        PlayerPrefs.SetInt(HeartsKey, hearts);
        PlayerPrefs.SetString(HeartDueKey, nextHeartAt.ToString(CultureInfo.InvariantCulture));
        SaveEconomy();
    }

    private void ExtendUnlimitedHearts(int minutes)
    {
        unlimitedHeartsUntil = Math.Max(HeartClock, unlimitedHeartsUntil) + minutes * 60L;
        PlayerPrefs.SetString(UnlimitedHeartsKey, unlimitedHeartsUntil.ToString(CultureInfo.InvariantCulture));
    }

    private void RefreshHearts(long now)
    {
        if (!HeartsUnlocked)
        {
            nextHeartAt = 0;
            return;
        }
        if (PlayerPrefs.GetInt(HeartsInitializedKey, 0) == 0)
        {
            hearts = MaxHearts;
            nextHeartAt = 0;
            PlayerPrefs.SetInt(HeartsInitializedKey, 1);
            SaveHearts();
        }
        if (hearts == MaxHearts)
            return;
        if (nextHeartAt == 0 || nextHeartAt > now + HeartInterval)
        {
            nextHeartAt = now + HeartInterval;
            SaveHearts();
            return;
        }
        if (now < nextHeartAt)
            return;

        var restored = (int)Math.Min(MaxHearts - hearts, 1 + (now - nextHeartAt) / HeartInterval);
        hearts += restored;
        nextHeartAt = hearts == MaxHearts ? 0 : nextHeartAt + restored * HeartInterval;
        SaveHearts();
    }

    private bool WouldSpendHeart => HeartsUnlocked && attemptActive && !attemptCharged &&
        !levelCleared && unlimitedHeartsUntil <= HeartClock && hearts > 0;

    private void ChargeAttempt()
    {
        if (!HeartsUnlocked || !attemptActive || attemptCharged || levelCleared)
            return;
        attemptCharged = true;
        SpendAttemptHeart();
    }

    private void SpendAttemptHeart()
    {
        var now = HeartClock;
        RefreshHearts(now);
        if (unlimitedHeartsUntil > now)
            return;
        if (hearts == 0)
            return;
        if (hearts == MaxHearts)
            nextHeartAt = now + HeartInterval;
        hearts--;
        SaveHearts();
    }

    private bool RequireHeart()
    {
        if (!HeartsUnlocked)
            return true;
        var now = HeartClock;
        RefreshHearts(now);
        if (unlimitedHeartsUntil > now || hearts > 0)
            return true;
        OpenHeartShop();
        return false;
    }

    private void AddHeart(int price = 0)
    {
        if (!HeartsUnlocked)
            return;
        RefreshHearts(HeartClock);
        if (hearts == MaxHearts)
            return;
        if (Gold < price)
        {
            heartShopStatus = "Not enough gold";
            return;
        }
        if (price > 0)
            PlayerPrefs.SetInt(GoldKey, Gold - price);
        hearts++;
        if (hearts == MaxHearts)
            nextHeartAt = 0;
        heartShopStatus = "+1 heart";
        SaveHearts();
    }

    private void OpenHeartShop()
    {
        if (!HeartsUnlocked)
            return;
        heartShopStatus = "";
        heartShopOpen = true;
    }

    private void DrawHeartCounter(Rect bounds, bool interactive) =>
        DrawHeartCounterUntil(bounds, interactive, unlimitedHeartsUntil);

    private void DrawHeartCounterUntil(Rect bounds, bool interactive, long displayUntil)
    {
        if (!HeartsUnlocked)
            return;
        const string tooltip = "Get hearts";
        var art = interactive ? PressedButtonArt(bounds, tooltip, bounds) : bounds;
        var heartWidth = art.height * .98f;
        var plate = DrawCounterPlate(art, heartWidth);
        var heart = new Rect(art.x, art.y, heartWidth, art.height * .88f);
        PaintArt(heart, "heart", scaleMode: ScaleMode.ScaleToFit, shadow: true);
        var unlimitedSeconds = displayUntil - HeartClock;
        ArtText(new Rect(heart.x, heart.y, heart.width, heart.height * .92f),
            unlimitedSeconds > 0 ? "∞" : hearts.ToString(), 24,
            new Color32(255, 246, 188, 255), new Color32(116, 19, 14, 255));

        var textLeft = heart.xMax + 3f;
        ArtText(Rect.MinMaxRect(textLeft, plate.y, plate.xMax - 4f, plate.yMax - 1f),
            unlimitedSeconds > 0 ? $"{unlimitedSeconds / 60:00}:{unlimitedSeconds % 60:00}" :
            hearts == MaxHearts ? "FULL" : HeartRefillTime(), 18, CoolInk);
        if (!interactive)
            return;

        DrawCounterPlus(art, heart.xMax);
        if (AudioButton(bounds, tooltip))
            OpenHeartShop();
    }

    private static Rect DrawCounterPlate(Rect art, float iconWidth)
    {
        var plate = new Rect(art.x + iconWidth * .61f, art.y + art.height * .16f,
            art.width - iconWidth * .61f, art.height * .64f);
        if (Event.current.type == EventType.Repaint)
        {
            DrawArtShadow(plate, Texture2D.whiteTexture, ScaleMode.StretchToFill, 8f);
            PaintPopupLayer(plate, new Color32(133, 93, 72, 255), 8f);
            var inset = Rect.MinMaxRect(plate.x + 2, plate.y + 2, plate.xMax - 2, plate.yMax - 3);
            PaintPopupLayer(inset, new Color32(249, 230, 181, 255), 6f);
        }
        return plate;
    }

    private void DrawCounterPlus(Rect art, float iconRight)
    {
        var badgeSize = art.height * .45f;
        var badge = new Rect(iconRight - badgeSize * .64f, art.yMax - badgeSize, badgeSize, badgeSize);
        if (Event.current.type == EventType.Repaint)
        {
            DrawArtShadow(badge, Texture2D.whiteTexture, ScaleMode.StretchToFill, badgeSize * .5f);
            PaintPopupLayer(badge, new Color32(24, 91, 17, 255), badgeSize * .5f);
            var face = Rect.MinMaxRect(badge.x + 1, badge.y + 1, badge.xMax - 1, badge.yMax - 2);
            PaintPopupLayer(face, new Color32(70, 190, 30, 255), face.height * .5f);
        }
        ArtText(badge, "+", 19, new Color32(255, 250, 206, 255), new Color32(42, 104, 19, 255));
    }

    private string HeartRefillTime()
    {
        if (!HeartsUnlocked)
            return string.Empty;
        var remaining = Math.Max(0, nextHeartAt - HeartClock);
        return $"{remaining / 60:00}:{remaining % 60:00}";
    }

    private void DrawHeartShop()
    {
        if (!HeartsUnlocked)
        {
            heartShopOpen = false;
            return;
        }
        DimScreen();
        var panel = new Rect(55, 148, 290, 354);
        DrawRaisedPopup(panel, "Get Hearts");
        if (PopupCloseButton(panel, "Close hearts"))
        {
            heartShopOpen = false;
            return;
        }

        var timer = hearts == MaxHearts ? "Hearts full" : "Next heart in " + HeartRefillTime();
        DrawHeartRewardIcon(new Rect(149, 205, 58, 53));
        ArtText(new Rect(208, 205, 52, 53), "+1", 34, Color.white, Cocoa);
        ArtText(new Rect(115, 264, 170, 25), hearts + " / " + MaxHearts, 20, Cocoa);
        ArtText(new Rect(87, 289, 226, 24), timer, 17, Cocoa);

        var enabled = GUI.enabled;
        GUI.enabled = enabled && hearts < MaxHearts;
        if (DrawIconOfferButton(new Rect(110, 318, 180, 58), "Buy one heart for " + HeartPrice + " gold",
            "coinClean", HeartPrice.ToString(), 43f))
            AddHeart(HeartPrice);
        if (DrawIconOfferButton(new Rect(110, 382, 180, 58), "Watch an ad for one heart", "video", "Watch Ads", 114f))
        {
            heartShopStatus = "";
            if (ads == null || !ads.TryShowReward(() => AddHeart()))
                heartShopStatus = "Reward ad unavailable";
        }
        GUI.enabled = enabled;
        ArtText(new Rect(80, 449, 240, 24), heartShopStatus, 15, Cocoa);
    }

    private static void DrawHeartRewardIcon(Rect bounds)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (heartRewardIcon == null)
        {
            var source = Resources.Load<Texture2D>("PantryUI/heart");
            if (source == null)
                return;
            heartRewardIcon = source.isReadable ? CleanHeartRewardEdge(source) : source;
        }

        DrawArtShadow(bounds, heartRewardIcon, ScaleMode.ScaleToFit);
        GUI.DrawTexture(bounds, heartRewardIcon, ScaleMode.ScaleToFit, true);
    }

    private static Texture2D CleanHeartRewardEdge(Texture2D source)
    {
        var width = source.width;
        var height = source.height;
        var pixels = source.GetPixels32();
        var visited = new bool[pixels.Length];
        var outside = new Queue<int>();

        void Visit(int x, int y)
        {
            if (x < 0 || x >= width || y < 0 || y >= height)
                return;
            var index = y * width + x;
            if (visited[index])
                return;
            visited[index] = true;
            var pixel = pixels[index];
            var coverage = HeartEdgeCoverage(pixel);
            if (coverage >= 1f)
                return;
            pixel.a = (byte)Mathf.RoundToInt(pixel.a * coverage);
            pixels[index] = pixel;
            outside.Enqueue(index);
        }

        // Fade stray brown pixels connected to the outside. Keep the original RGB art.
        for (var x = 0; x < width; x++)
        {
            Visit(x, 0);
            Visit(x, height - 1);
        }
        for (var y = 0; y < height; y++)
        {
            Visit(0, y);
            Visit(width - 1, y);
        }
        while (outside.Count > 0)
        {
            var index = outside.Dequeue();
            var x = index % width;
            var y = index / width;
            Visit(x - 1, y);
            Visit(x + 1, y);
            Visit(x, y - 1);
            Visit(x, y + 1);
        }
        return MakeUiTexture("Heart Reward Edge Cleanup", width, height, pixels);
    }

    private static float HeartEdgeCoverage(Color32 pixel)
    {
        if (pixel.a == 0) return 0f;
        if (pixel.r > 192) return 1f;
        var redTint = (pixel.r - pixel.g) / Mathf.Max(1f, pixel.r);
        return Mathf.SmoothStep(0f, 1f, (redTint - .42f) / .37f);
    }

    private bool DrawIconOfferButton(Rect bounds, string tooltip, string icon, string label, float labelWidth)
    {
        var clicked = ArtButton(bounds, "play", tooltip);
        var scale = Mathf.Min(1f, bounds.height / 48f);
        var iconSize = 28f * scale;
        var gap = 6f * scale;
        labelWidth *= scale;
        var x = bounds.center.x - (iconSize + gap + labelWidth) * .5f;
        var image = new Rect(x, bounds.center.y - iconSize * .5f, iconSize, iconSize);
        var text = new Rect(image.xMax + gap, bounds.y, labelWidth, bounds.height);
        PaintArt(PressedButtonArt(bounds, tooltip, image), icon, GUI.enabled ? Color.white : new Color(.65f, .65f, .65f),
            scaleMode: ScaleMode.ScaleToFit, shadow: true);
        ArtText(PressedButtonArt(bounds, tooltip, text), label, Mathf.RoundToInt(22 * scale),
            GUI.enabled ? Color.white : new Color32(208, 213, 204, 255), new Color32(32, 66, 12, 255));
        return clicked;
    }
}
