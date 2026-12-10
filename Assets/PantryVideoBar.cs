using System;
using System.Globalization;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly (int Coins, int HeartMinutes)[] VideoRewards =
    {
        (100, 0), (100, 15), (150, 0), (150, 30), (200, 30)
    };

    private bool videoBarOpen;
    private bool videoAdUnavailable;
    private bool videoRewardsViewed;

    private static string VideoProgressKey => "Pantry.VideoBar." + Today;

    private static int VideoProgress(string key) =>
        Mathf.Clamp(PlayerPrefs.GetInt(key, 0), 0, VideoRewards.Length);

    private void DrawHomeVideoBar()
    {
        const string tooltip = "Open Video Bar";
        var target = new Rect(12, 225, 69, 78);
        DrawAnimatedHomeItem("video", new Rect(12, 225, 69, 69), 3.4f);
        var caption = PressedButtonArt(target, tooltip, new Rect(12, 280, 69, 23));
        PaintArt(caption, "pill");
        ArtText(caption, $"{VideoProgress(VideoProgressKey)}/{VideoRewards.Length}", 16, Cocoa);
        if (!videoRewardsViewed)
            DrawHomeRewardDot(new Rect(66, 223, 18, 18));
        if (AudioButton(target, tooltip))
            OpenVideoRewards();
    }

    private void OpenVideoRewards()
    {
        videoAdUnavailable = false;
        videoBarOpen = true;
        videoRewardsViewed = true;
    }

    private void DrawVideoBar()
    {
        DimScreen();
        var panel = new Rect(35, 112, 330, 488);
        DrawRaisedPopup(panel, "Video Rewards", 34);
        if (PopupCloseButton(panel, "Close video rewards"))
        {
            videoBarOpen = false;
            return;
        }

        var key = VideoProgressKey;
        var progress = VideoProgress(key);
        for (var step = 0; step < VideoRewards.Length; step++)
            DrawVideoReward(panel.center.x, 161 + (VideoRewards.Length - 1 - step) * 65, step, progress);

        if (progress < VideoRewards.Length &&
            DrawIconOfferButton(new Rect(100, 494, 200, 56), "Watch a video for the next reward",
                "video", "Watch Video", 125f))
            videoAdUnavailable = ads == null || !ads.TryShowReward(() => ClaimVideoReward(key, progress));

        if (progress == VideoRewards.Length)
            ArtText(new Rect(64, 500, 272, 36), "All rewards claimed", 18, Cocoa);
        else if (videoAdUnavailable)
            ArtText(new Rect(64, 552, 272, 23), "Video unavailable", 16, Cocoa);
    }

    private void DrawVideoReward(float center, float y, int step, int progress)
    {
        if (Event.current.type != EventType.Repaint) return;

        var width = step == 0 ? 176f : 234f;
        var row = new Rect(center - width * .5f, y, width, 60);
        var claimed = step < progress;
        DrawArtShadow(row, Texture2D.whiteTexture, ScaleMode.StretchToFill, 18f);
        PaintPopupLayer(row, claimed ? new Color32(119, 112, 105, 255) : new Color32(177, 113, 29, 255), 18f);
        PaintPopupLayer(new Rect(row.x + 2, y + 2, row.width - 4, 55),
            claimed ? new Color32(164, 157, 151, 255) : new Color32(255, 212, 105, 255), 16f);
        PaintPopupLayer(new Rect(row.x + 5, y + 5, row.width - 10, 49),
            claimed ? new Color32(202, 197, 191, 255) : new Color32(255, 249, 231, 255), 14f);

        const float rewardSpacing = 36f;
        var (coins, minutes) = VideoRewards[step];
        var goldX = minutes > 0 ? row.center.x - rewardSpacing : row.center.x;
        var shade = claimed ? new Color(.73f, .73f, .73f) : Color.white;
        PaintArt(new Rect(goldX - 16, row.y + 4, 32, 32), "coinClean", shade, scaleMode: ScaleMode.ScaleToFit);
        ArtText(new Rect(goldX - 27, row.y + 33, 54, 21), coins.ToString(), 18, Color.white, Cocoa);

        if (minutes > 0)
        {
            var heartX = row.center.x + rewardSpacing;
            var heart = new Rect(heartX - 16, row.y + 4, 32, 32);
            PaintArt(heart, "heart", shade, scaleMode: ScaleMode.ScaleToFit);
            ArtText(heart, "\u221E", 20, new Color32(255, 231, 107, 255), Cocoa);
            ArtText(new Rect(heartX - 27, row.y + 33, 54, 21), $"{minutes}M", 18, Color.white, Cocoa);
        }

        if (claimed)
        {
            var badge = new Rect(row.xMax - 35, row.y + 17, 24, 24);
            PaintPopupLayer(badge, new Color32(47, 151, 50, 255), 12f);
            DrawVideoCheck(badge);
        }
        else if (step == progress)
        {
            DrawVideoArrow(row.x - 21, row.center.y, 1);
            DrawVideoArrow(row.xMax + 21, row.center.y, -1);
        }
    }

    private static void DrawVideoArrow(float edge, float center, int direction)
    {
        for (var offset = 0; offset < 16; offset++)
        {
            var height = 20f - offset * 1.25f;
            var x = edge + direction * offset - (direction < 0 ? 1f : 0f);
            Fill(new Rect(x, center - height * .5f, 1.1f, height), new Color32(65, 126, 30, 255));
            if (offset > 0 && height > 3f)
                Fill(new Rect(x, center - height * .5f + 1.5f, 1.1f, height - 3f), new Color32(157, 226, 54, 255));
        }
    }

    private static void DrawVideoCheck(Rect badge)
    {
        var x = badge.x + 5;
        var y = badge.y + 11;
        for (var dot = 0; dot < 6; dot++)
            PaintPopupLayer(new Rect(x + dot, y + dot, 3, 3), Color.white, 1.5f);
        for (var dot = 0; dot < 9; dot++)
            PaintPopupLayer(new Rect(x + 5 + dot, y + 5 - dot, 3, 3), Color.white, 1.5f);
    }

    private void ClaimVideoReward(string key, int step)
    {
        if (this == null || step < 0 || step >= VideoRewards.Length || VideoProgress(key) != step)
            return;

        var (coins, minutes) = VideoRewards[step];
        PlayerPrefs.SetInt(key, step + 1);
        PlayerPrefs.SetInt(GoldKey, Gold + coins);
        if (minutes > 0)
        {
            unlimitedHeartsUntil = Math.Max(HeartClock, unlimitedHeartsUntil) + minutes * 60L;
            PlayerPrefs.SetString(UnlimitedHeartsKey, unlimitedHeartsUntil.ToString(CultureInfo.InvariantCulture));
        }
        SaveEconomy();
    }
}
