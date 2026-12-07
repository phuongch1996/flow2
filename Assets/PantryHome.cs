using System;
using System.Globalization;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Color BoardRim = new Color32(104, 66, 68, 255);
    private const string DailyClaimKey = "Pantry.DailyClaim";
    private const string DailyBoxKey = "Pantry.DailyBox";
    private const string DailyAmountKey = "Pantry.DailyAmount";
    private static readonly Rect HomeAvatar = new Rect(8, 536, 88, 85);
    private enum HomeIconPopup { None, Levels, Profile }
    private HomeIconPopup queuedHomePopup;
    private float homePopupReadyAt;

    private bool atHome;
    private bool homePractice;
    private bool dailyOpen;
    private const float DailyGiftOpenDuration = .56f;
    private const float DailyGiftRevealDuration = .30f;
    private double dailyGiftOpenedAt = double.NegativeInfinity;
    private float DailyGiftOpenTime => (float)(Time.unscaledTimeAsDouble - dailyGiftOpenedAt);
    private bool levelPickerOpen;
    private bool levelEntryInvalid;
    private GUIStyle homeInputStyle;
    private GUIStyle HomeInputStyle => homeInputStyle ??= new GUIStyle(GUI.skin.textField)
    {
        font = PantryFont ?? GUI.skin.font,
        fontSize = 16,
        fontStyle = FontStyle.Normal
    };
    private bool aircraftGalleryOpen;
    private int aircraftInfoIndex = -1;

    private static string Today => DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private void ReturnHome()
    {
        if (atHome)
            return;
        ChargeAttempt();
        attemptActive = false;
        reviveOfferOpen = false;
        atHome = true;
        homePractice = practice;
        levelEntry = level.ToString();
        levelEntryInvalid = false;
    }

    private void ResumeFromHome()
    {
        if (!RequireHeart())
            return;
        attemptActive = true;
        if (homePractice != practice)
        {
            practice = homePractice;
            OpenSavedLevel();
        }
        else if (levelCleared)
            AdvanceLevel();
        else
            OpenLevel(level);
        atHome = false;
    }

    private void DrawHome(float headerTop)
    {
        if (queuedHomePopup != HomeIconPopup.None && Time.unscaledTime >= homePopupReadyAt)
        {
            if (queuedHomePopup == HomeIconPopup.Profile)
                OpenPlayerInfo();
            else
                levelPickerOpen = true;
            queuedHomePopup = HomeIconPopup.None;
        }
        if (queuedHomePopup != HomeIconPopup.None && Event.current.type == EventType.MouseDown)
            Event.current.Use();

        var interactive = GUI.enabled;
        GUI.enabled = interactive && !settingsOpen && !levelPickerOpen && !heartShopOpen && !profileOpen &&
            !aircraftGalleryOpen && !dailyOpen && !videoBarOpen;
        if (ArtButton(new Rect(9, headerTop, 44, 44), "gear", "Settings"))
            OpenSettings();
        DrawHeartCounter(new Rect(87, headerTop + 1, 132, 46), true);
        var pendingGold = dailyOpen && DailyGiftOpenTime < DailyGiftOpenDuration
            ? PlayerPrefs.GetInt(DailyAmountKey) : 0;
        DrawGold(new Rect(237, headerTop + 2, 109, 40), Gold - pendingGold);
        PaintArt(new Rect(11, 166, 71, 25), "pill");
        ArtText(new Rect(11, 165, 71, 23), "Daily", 16, CoolInk);
        if (AudioButton(new Rect(11, 112, 71, 79), "Daily Reward"))
        {
            GUI.FocusControl(null);
            dailyOpen = true;
        }
        var levels = new Rect(317, 112, 72, 79);
        DrawHomeIconPress(levels, "Choose level", trophy: true);
        PaintArt(PressedButtonArt(levels, "Choose level", new Rect(317, 166, 72, 25)), "pill");
        ArtText(PressedButtonArt(levels, "Choose level", new Rect(317, 165, 72, 23)), "Levels", 14, Cocoa);
        if (AudioButton(levels, "Choose level"))
            QueueHomeIconPopup(HomeIconPopup.Levels);

        var aircraft = new Rect(317, 225, 72, 78);
        DrawHomeAircraftBadge(PressedButtonArt(aircraft, "Aircraft", new Rect(318.5f, 225, 69, 69)));
        var icon = PressedButtonArt(aircraft, "Aircraft", new Rect(329, 231, 48, 51));
        DrawAircraft(icon, AircraftDesigns[selectedAircraft].Color, shadow: true);
        var aircraftCaption = PressedButtonArt(aircraft, "Aircraft", new Rect(317, 280, 72, 23));
        PaintArt(aircraftCaption, "pill");
        ArtText(aircraftCaption, "Aircraft", 16, Cocoa);
        if (AudioButton(aircraft, "Aircraft"))
        {
            GUI.FocusControl(null);
            aircraftGalleryOpen = true;
        }

        DrawHomeIconPress(HomeAvatar, "Open player info", trophy: false);
        if (AudioButton(HomeAvatar, "Open player info"))
            QueueHomeIconPopup(HomeIconPopup.Profile);

        DrawHomeVideoBar();

        var selectedLevel = homePractice == practice ? level : SavedLevel(homePractice);
        if (homePractice == practice && levelCleared && !IsMechanicPreview && level < LevelLimit)
            selectedLevel++;
        if (ArtButton(new Rect(111, 423, 178, 73), "play", "Play level " + selectedLevel, "Level " + selectedLevel, 32,
                fitLabel: false))
            ResumeFromHome();

        DrawPopupSurface(new Rect(110, 502, 180, 94));
        ArtText(new Rect(117, 508, 166, 20), homePractice ? "Choose practice level" : "Choose level", 14, Cocoa);
        DrawLevelEntry(new Rect(122, 531, 84, 29), new Rect(211, 526, 66, 38));
        DrawLevelRange(new Rect(119, 562, 162, 20));

        GUI.enabled = interactive;
        if (heartShopOpen)
            DrawHeartShop();
        else if (settingsOpen)
            DrawSettings();
        else if (levelPickerOpen)
            DrawLevelPicker();
        else if (profileOpen)
            DrawPlayerInfo();
        else if (aircraftGalleryOpen)
            DrawAircraftGallery();
        else if (dailyOpen)
            DrawDailyReward();
        else if (videoBarOpen)
            DrawVideoBar();
    }

    private void QueueHomeIconPopup(HomeIconPopup popup)
    {
        GUI.FocusControl(null);
        queuedHomePopup = popup;
        homePopupReadyAt = Time.unscaledTime + .10f;
    }

    private void DrawAircraftGallery()
    {
        if (aircraftInfoIndex >= 0)
        {
            DimScreen();
            DrawAircraftInfo();
            return;
        }
        DrawGalleryPanel(new Rect(28, 131, 343, 518), false);
        PaintArt(new Rect(27, 85, 332, 112), "aircraftRibbon", shadow: true);
        var title = new Rect(67, 83, 266, 62);
        ArtText(new Rect(title.x, title.y + 3, title.width, title.height), "Aircraft", 42, Cocoa, Cocoa);
        ArtText(title, "Aircraft", 42, Color.white, Cocoa);
        if (ArtButton(new Rect(325, 116, 48, 49), "close", "Close aircraft gallery"))
        {
            aircraftGalleryOpen = false;
            return;
        }

        for (var index = 0; index < AircraftDesigns.Length; index++)
        {
            var model = AircraftDesigns[index];
            var x = 78 + index % 2 * 137;
            var y = 193 + index / 2 * 97;
            var card = new Rect(x, y, 106, 87);
            var selected = index == selectedAircraft;
            var tooltip = "Select " + model.Name;
            var selectTarget = card;
            PaintArt(PressedButtonArt(card, tooltip, card), "aircraftCard", shadow: true);
            DrawAircraft(PressedButtonArt(card, tooltip, new Rect(x + 27, y + 10, 50, 54)),
                model.Color, shadow: true, design: index);
            if (selected) ArtText(new Rect(x, y + 61, card.width, 15), "Selected", 11, Cocoa);
            var infoTarget = new Rect(x + 72, y, 34, 34);
            var infoLabel = model.Name + " information";
            PaintArt(PressedButtonArt(infoTarget, infoLabel, new Rect(x + 77, y + 4, 25, 26)), "aircraftInfo", shadow: true);
            if (AudioButton(infoTarget, infoLabel))
                aircraftInfoIndex = index;
            if (AudioButton(selectTarget, tooltip) && !selected)
            {
                selectedAircraft = index;
                PlayerPrefs.SetInt(AircraftDesignKey, index);
                PlayerPrefs.Save();
            }
        }
    }

    private void DrawAircraftInfo()
    {
        var model = AircraftDesigns[aircraftInfoIndex];
        var panel = new Rect(32, 140, 336, 414);
        DrawRaisedPopup(panel, model.Name);
        if (PopupCloseButton(panel, "Back to aircraft"))
        {
            aircraftInfoIndex = -1;
            return;
        }

        DrawAircraft(new Rect(162, 193, 76, 78), model.Color, shadow: true, design: aircraftInfoIndex);
        ArtText(new Rect(67, 278, 266, 27), "Flight Speed   " + model.FlightSpeed + " units/s", 16, Cocoa);
        ArtText(new Rect(67, 310, 266, 27), "ATK Speed   " + (1f / model.ShotInterval).ToString("0.00", CultureInfo.InvariantCulture)
            + " shots/s", 16, Cocoa);
        ArtText(new Rect(67, 342, 266, 27), "Bullet Speed   " + (ProjectileDuration / model.ShotTravelTime)
            .ToString("0.00", CultureInfo.InvariantCulture) + "× Classic", 16, Cocoa);

        var (ability, description) = model.Ability switch
        {
            AircraftAbility.QuickStart => ("Quick Start", "Takes off without a departure delay."),
            AircraftAbility.FastExit => ("Fast Exit", "Leaves the board 30% sooner."),
            AircraftAbility.OpeningShot => ("Opening Shot", "The first shot takes 30% less time to hit."),
            AircraftAbility.QuickTransfer => ("Quick Transfer", "Moves from queue to tray in 30% less time."),
            AircraftAbility.LastShot => ("Last Shot", "The final shot takes 30% less time to hit."),
            AircraftAbility.FastTakeoff => ("Fast Takeoff", "Reaches its flight path 25% sooner after takeoff."),
            _ => ("Standard", "Standard flight and firing behavior.")
        };
        ArtText(new Rect(62, 391, 276, 32), ability, 21, Cocoa);
        ArtText(new Rect(59, 427, 282, 34), description, 13, Cocoa);
    }

    private void DrawLevelPicker()
    {
        DimScreen();
        var panel = new Rect(45, 183, 310, 260);
        DrawRaisedPopup(panel, "Choose level", 34);
        if (PopupCloseButton(panel, "Close level picker"))
        {
            levelPickerOpen = false;
            return;
        }
        if (ArtButton(new Rect(71, 249, 124, 48), homePractice ? "orange" : "green", "Campaign", "Campaign", 19))
            SelectHomeMode(false);
        if (ArtButton(new Rect(205, 249, 124, 48), homePractice ? "green" : "orange", "Practice", "Practice", 19))
            SelectHomeMode(true);

        ArtText(new Rect(71, 304, 258, 31), "Saved level " + SavedLevel(homePractice), 18, Cocoa);
        DrawLevelEntry(new Rect(77, 353, 142, 38), new Rect(231, 347, 92, 49));
        DrawLevelRange(new Rect(71, 397, 258, 19));
    }

    private int HomeLevelLimit => homePractice ? PantryLevelCatalog.PracticeCount : PantryLevelCatalog.CampaignCount;

    private void DrawLevelEntry(Rect input, Rect go)
    {
        var previous = levelEntry;
        levelEntry = GUI.TextField(input, levelEntry, 4, HomeInputStyle);
        if (levelEntry != previous)
            levelEntryInvalid = false;

        if (!ArtButton(go, "green", "Play selected level", "Go"))
            return;
        levelEntryInvalid = !int.TryParse(levelEntry, out var requested) || requested < 1 || requested > HomeLevelLimit;
        if (levelEntryInvalid || !RequireHeart())
            return;

        practice = homePractice;
        attemptActive = true;
        OpenLevel(requested);
        levelPickerOpen = false;
        atHome = false;
        GUI.FocusControl(null);
    }

    private void DrawLevelRange(Rect bounds)
    {
        ArtText(bounds, levelEntryInvalid ? "Enter 1 to " + HomeLevelLimit : "1 to " + HomeLevelLimit,
            12, levelEntryInvalid ? new Color32(164, 36, 24, 255) : Cocoa);
    }

    private static readonly Color32[] DailyGiftColors =
    {
        new Color32(224, 32, 35, 255),
        new Color32(27, 139, 249, 255),
        new Color32(38, 180, 87, 255),
        new Color32(157, 68, 235, 255),
        new Color32(255, 105, 172, 255)
    };

    // Keep neighboring gifts distinct. Each color appears at most twice.
    private static readonly int[] DailyGiftLayout = { 0, 1, 2, 3, 4, 0, 2, 3, 1 };
    private static readonly (Texture2D Body, Texture2D Lid)[] DailyGiftTextures =
        new (Texture2D Body, Texture2D Lid)[DailyGiftColors.Length];

    // The lid's lower edge traces the two visible faces of the source sprite (225 x 257).
    private static readonly Vector2[] DailyGiftLidEdge =
    {
        new Vector2(0, 111), new Vector2(8, 116), new Vector2(116, 164),
        new Vector2(121, 165), new Vector2(218, 113), new Vector2(225, 107)
    };

    private static (Texture2D Body, Texture2D Lid) CreateDailyGiftLayers(Texture2D source, int colorIndex)
    {
        var pixels = source.GetPixels32();
        if (colorIndex != 0) RecolorArtworkPixels(pixels, DailyGiftColors[colorIndex], 0f, .065f);

        var body = new Color32[pixels.Length];
        var lid = new Color32[pixels.Length];
        var edgeSegment = 0;
        for (var x = 0; x < source.width; x++)
        {
            var sourceX = (x + .5f) * 225f / source.width;
            while (sourceX > DailyGiftLidEdge[edgeSegment + 1].x)
                edgeSegment++;
            var left = DailyGiftLidEdge[edgeSegment];
            var right = DailyGiftLidEdge[edgeSegment + 1];
            var edge = Mathf.Lerp(left.y, right.y, Mathf.InverseLerp(left.x, right.x, sourceX)) *
                source.height / 257f;
            for (var y = 0; y < source.height; y++)
            {
                var offset = source.height - y - .5f - edge;
                var index = y * source.width + x;
                var pixel = pixels[index];
                if (offset <= 0)
                    lid[index] = pixel;
                if (offset >= -1)
                    body[index] = pixel;
            }
        }

        return (CreateDailyGiftLayer(source, body), CreateDailyGiftLayer(source, lid));
    }

    private static Texture2D CreateDailyGiftLayer(Texture2D source, Color32[] pixels)
    {
        var texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static float DailyGiftLidLift(int index, double seconds)
    {
        var period = 3.8 + index * 0.24;
        var cycle = seconds / period + index * 0.381966;
        var wave = Mathf.Cos((float)(cycle % 1.0) * 2f * Mathf.PI);
        return (1f - wave) * 0.45f;
    }

    private static void DrawDailyGift(Rect bounds, int index, Color tint, float lidLift,
        float bodyOpacity = 1f, float lidOpacity = 1f)
    {
        if (Event.current.type != EventType.Repaint) return;
        var colorIndex = DailyGiftLayout[index];
        var layers = DailyGiftTextures[colorIndex];
        if (layers.Body == null)
        {
            var source = Resources.Load<Texture2D>("PantryUI/gift");
            if (source == null) return;
            layers = CreateDailyGiftLayers(source, colorIndex);
            DailyGiftTextures[colorIndex] = layers;
        }

        var previousColor = GUI.color;
        if (bodyOpacity > 0f)
        {
            DrawArtShadow(bounds, layers.Body, ScaleMode.ScaleToFit, opacity: bodyOpacity * 1.35f);
            tint.a = bodyOpacity;
            GUI.color = tint;
            GUI.DrawTexture(bounds, layers.Body, ScaleMode.ScaleToFit);
        }
        if (lidOpacity > 0f)
        {
            var lidBounds = bounds;
            lidBounds.y -= lidLift;
            DrawArtShadow(lidBounds, layers.Lid, ScaleMode.ScaleToFit, opacity: .65f * lidOpacity);
            tint.a = lidOpacity;
            GUI.color = tint;
            GUI.DrawTexture(lidBounds, layers.Lid, ScaleMode.ScaleToFit);
        }
        GUI.color = previousColor;
    }

    private void DrawClaimedDailyGift(Rect bounds, Rect gift, int index, int amount, float elapsed)
    {
        PaintArt(gift, "giftSocket", scaleMode: ScaleMode.ScaleToFit);
        var opening = Mathf.Clamp01(elapsed / DailyGiftOpenDuration);
        var reveal = Mathf.SmoothStep(0f, 1f, (elapsed - DailyGiftOpenDuration) / DailyGiftRevealDuration);
        if (reveal < 1f)
        {
            var lift = Mathf.SmoothStep(0f, 24f, opening);
            var lidOpacity = Mathf.SmoothStep(1f, 0f, (opening - .45f) / .55f);
            DrawDailyGift(gift, index, Color.white, lift, 1f - reveal, lidOpacity);
        }
        if (reveal <= 0f) return;

        var coinSize = Mathf.Lerp(27f, 40f, reveal);
        var coinY = Mathf.Lerp(bounds.y + 26f, bounds.y + 33f, reveal);
        var ink = new Color(1f, 1f, 1f, reveal);
        var stroke = Cocoa;
        stroke.a *= reveal;
        PaintArt(new Rect(bounds.center.x - coinSize * .5f, coinY, coinSize, coinSize),
            "coinClean", ink, scaleMode: ScaleMode.ScaleToFit);
        var badge = new Rect(bounds.center.x - 12, bounds.y + 62, 46, 22);
        PaintArt(badge, "amountPill", ink);
        ArtText(badge, amount.ToString(), 17, ink, stroke);
    }

    private void DrawDailyReward()
    {
        DrawGalleryPanel(new Rect(10, 129, 380, 500), true);
        PaintArt(new Rect(33, 84, 331, 112), "dailyRibbon", shadow: true);
        if (ArtButton(new Rect(346, 127, 48, 49), "close", "Close daily reward"))
        {
            dailyOpen = false;
            return;
        }

        var day = Today;
        var claimed = PlayerPrefs.GetString(DailyClaimKey) == day;
        var selected = claimed ? PlayerPrefs.GetInt(DailyBoxKey, -1) : -1;
        var elapsed = DailyGiftOpenTime;
        var previous = GUI.enabled;
        for (var index = 0; index < DailyGiftLayout.Length; index++)
        {
            var bounds = new Rect(43 + index % 3 * 111, 200 + index / 3 * 117, 93, 110);
            var gift = bounds;
            if (index == selected)
            {
                GUI.enabled = previous;
                DrawClaimedDailyGift(bounds, gift, index, PlayerPrefs.GetInt(DailyAmountKey), elapsed);
                continue;
            }
            GUI.enabled = previous;
            var tooltip = "Open mystery box " + (index + 1);
            var lift = claimed ? 0f : DailyGiftLidLift(index, Time.unscaledTimeAsDouble);
            DrawDailyGift(claimed ? gift : PressedButtonArt(bounds, tooltip, gift), index, Color.white, lift);
            if (!claimed && AudioButton(bounds, tooltip))
            {
                var amount = 100 + UnityEngine.Random.Range(0, 5) * 25;
                PlayerPrefs.SetString(DailyClaimKey, day);
                PlayerPrefs.SetInt(DailyBoxKey, index);
                PlayerPrefs.SetInt(DailyAmountKey, amount);
                PlayerPrefs.SetInt(GoldKey, Gold + amount);
                SaveEconomy();
                dailyGiftOpenedAt = Time.unscaledTimeAsDouble;
                elapsed = 0f;
                claimed = true;
            }
        }
        GUI.enabled = previous;
        PaintArt(new Rect(42, 563, 316, 86), "rewardNote", shadow: true);
        if (claimed && elapsed < DailyGiftOpenDuration)
            ArtText(new Rect(49, 580, 302, 40), "Opening...", 24, Cocoa);
        else
        {
            ArtText(new Rect(49, 573, 302, 40), "Pick a <color=#FFAF00>Mystery Gift</color>", 24, Cocoa);
            ArtText(new Rect(49, 600, 302, 35), "to get your daily reward!", 22, Cocoa);
        }
    }

    private static Texture2D dailyPanelArt, aircraftPanelArt;

    private void DrawGalleryPanel(Rect panel, bool daily)
    {
        if (Event.current.type != EventType.Repaint) return;
        Fill(screenBounds, new Color(0, 0, 0, .66f));
        var frame = daily
            ? dailyPanelArt ??= BuildGalleryFrame(panel, true)
            : aircraftPanelArt ??= BuildGalleryFrame(panel, false);
        DrawArtShadow(panel, frame, ScaleMode.StretchToFill, opacity: 1.6f);
        GUI.DrawTexture(panel, frame);
    }

    private static Texture2D BuildGalleryFrame(Rect panel, bool daily)
    {
        int w = Mathf.RoundToInt(panel.width), h = Mathf.RoundToInt(panel.height);
        float radius = daily ? 41 : 20;
        float side = daily ? 12 : 16;
        const float top = 12, bottom = 28;
        Color rim = daily ? new Color32(255, 197, 0, 255) : new Color32(239, 125, 40, 255);
        Color light = daily ? new Color32(255, 231, 105, 255) : new Color32(255, 174, 87, 255);
        Color foot = daily ? new Color32(167, 122, 10, 255) : new Color32(164, 68, 24, 255);
        Color face = daily ? new Color32(255, 247, 225, 255) : new Color32(247, 207, 153, 255);
        Color seam = daily ? new Color32(188, 155, 85, 255) : new Color32(181, 108, 61, 255);
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float dx = x + .5f - w * .5f, dy = y + .5f - h * .5f;
            float edge = RoundedBrickDistance(dx, dy, w * .5f, h * .5f, radius);
            // Offset the lit surface upward to expose the darker lower lip.
            float cap = RoundedBrickDistance(dx, dy + 2.5f, w * .5f - .8f, h * .5f - 2.5f, radius);
            var color = Color.Lerp(foot, rim, Mathf.SmoothStep(0, 1, -cap / 3f));
            float highlight = Mathf.Clamp01(1 - Mathf.Abs(cap + 2) / 3f);
            color = Color.Lerp(color, light, highlight * Mathf.Clamp01(.55f - dy / h - dx / w));
            float inner = RoundedBrickDistance(dx, dy + (bottom - top) * .5f,
                w * .5f - side, (h - top - bottom) * .5f, radius - 4);
            color = Color.Lerp(color, seam, Mathf.Clamp01(.5f - inner));
            color = Color.Lerp(color, face, Mathf.SmoothStep(0, 1, -inner / 4f));
            color.a = Mathf.Clamp01(.5f - edge);
            pixels[(h - y - 1) * w + x] = color;
        }
        return MakeUiTexture(daily ? "Daily reward frame" : "Aircraft frame", w, h, pixels);
    }

    private static int SavedLevel(bool usePractice)
    {
        return Mathf.Clamp(PlayerPrefs.GetInt(usePractice ? PracticeProgressKey : CampaignProgressKey, 1),
            1, usePractice ? PantryLevelCatalog.PracticeCount : PantryLevelCatalog.CampaignCount);
    }

    private void SelectHomeMode(bool usePractice)
    {
        if (homePractice == usePractice)
            return;
        homePractice = usePractice;
        levelEntryInvalid = false;
        levelEntry = (practice == usePractice ? level : SavedLevel(usePractice)).ToString();
        GUI.FocusControl(null);
    }
}
