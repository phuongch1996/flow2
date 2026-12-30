using System;
using System.Globalization;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Color BoardRim = new Color32(104, 66, 68, 255);
    private const string DailyClaimKey = "Pantry.DailyClaim";
    private const string DailyBoxKey = "Pantry.DailyBox";
    private const string DailyAmountKey = "Pantry.DailyAmount";
    private const string DailyReclaimDayKey = "Pantry.DailyReclaimDay";
    private const string DailyReclaimBoxKey = "Pantry.DailyReclaimBox";
    private const string DailyReclaimAmountKey = "Pantry.DailyReclaimAmount";
    private const string DailyShownKey = "Pantry.DailyShown";
    private const string DailyUnlockSeenKey = "Pantry.DailyUnlockSeen";
    private const string DailyUnlockClaimPendingKey = "Pantry.DailyUnlockClaimPending";
    private const int HomeUnlockLevel = 11;
    private static bool HomeUnlocked => PlayerPrefs.GetInt(CampaignProgressKey, 1) >= HomeUnlockLevel;
    private static bool DailyRewardUnlocked => HomeUnlocked;
    private static bool DailyUnlockDue => DailyRewardUnlocked && PlayerPrefs.GetInt(DailyUnlockSeenKey, 0) == 0;
    private static bool DailyClaimRequired => DailyRewardUnlocked && PlayerPrefs.GetInt(DailyUnlockClaimPendingKey, 0) != 0;
    private bool dailyUnlockOpen;
    private bool DailyUnlockOpen => dailyUnlockOpen;
    private enum HomeIconPopup { None, Leaderboard, Profile }
    private HomeIconPopup queuedHomePopup;
    private float homePopupReadyAt;

    private bool atHome;
    private bool waitingForEntryHeart;
    private bool restartAfterEntryHeart;
#if UNITY_EDITOR
    [SerializeField, Tooltip("Show Test tools in the Unity Editor only. Never included in player builds.")]
    private bool showHomeTestTools = true;
    private bool homeTestToolsOpen;
#endif
    private bool homePractice;
    private bool dailyOpen;
    private const float DailyGiftOpenDuration = .56f;
    private const float DailyGiftRevealDuration = .30f;
    private const float DailyCoinDelay = DailyGiftOpenDuration + DailyGiftRevealDuration + .18f;
    private int dailyCoinAmount;
    private int dailyCoinBox;
    private bool dailyReclaimAdUnavailable;
    private bool DailyGoldFlightActive => dailyCoinAmount > 0 &&
        DailyGiftOpenTime < DailyCoinDelay + VictoryCoinDuration + (VictoryCoinCount - 1) * VictoryCoinStagger;
    private double dailyGiftOpenedAt = double.NegativeInfinity;
    private float DailyGiftOpenTime => (float)(Time.unscaledTimeAsDouble - dailyGiftOpenedAt);
#if UNITY_EDITOR
    private bool levelPickerOpen;
    private bool LevelPickerOpen => levelPickerOpen;
    private bool levelEntryInvalid;
    private GUIStyle homeInputStyle;
    private GUIStyle HomeInputStyle => homeInputStyle ??= new GUIStyle(GUI.skin.textField)
    {
        font = PantryFont ?? GUI.skin.font,
        fontSize = 16,
        fontStyle = FontStyle.Normal
    };
#else
    private bool LevelPickerOpen => false;
#endif
    private GUIStyle homeNameStyle;
    private bool aircraftGalleryOpen;
    private int aircraftInfoIndex = -1;
    private bool aircraftAdUnavailable;

    private static string Today => DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private void StartSession()
    {
        if (DailyUnlockDue)
            OpenDailyUnlock();
        else if (AircraftUnlockDue && !DailyClaimRequired)
            OpenAircraftUnlock();
        else if (HomeUnlocked)
            ReturnHome();
        else
        {
            atHome = false;
            attemptActive = RequireHeart();
            waitingForEntryHeart = !attemptActive;
            SavePendingAttempt();
        }
    }

    private bool ResumeAfterEntryHeart()
    {
        if (!waitingForEntryHeart)
            return true;
        if (heartShopOpen || !RequireHeart())
            return false;
        waitingForEntryHeart = false;
        attemptActive = true;
        if (restartAfterEntryHeart)
        {
            restartAfterEntryHeart = false;
            Restart();
        }
        return true;
    }

    private void OpenDailyUnlock()
    {
        if (!DailyUnlockDue)
            return;
        atHome = false;
        dailyUnlockOpen = true;
    }

    private void ReturnHome()
    {
        if (DailyUnlockDue)
        {
            OpenDailyUnlock();
            return;
        }
        if (AircraftUnlockDue && !DailyClaimRequired)
        {
            OpenAircraftUnlock();
            return;
        }
        if (!HomeUnlocked || atHome)
            return;
        AbandonAttempt(replay: false);
        attemptActive = false;
        reviveOfferOpen = false;
        homeAnimationStartedAt = Time.unscaledTimeAsDouble;
        atHome = true;
        homePractice = practice;
#if UNITY_EDITOR
        levelEntry = level.ToString();
        levelEntryInvalid = false;
#endif
    }

    private void ResumeFromHome()
    {
        if (DailyUnlockOpen || AircraftUnlockOpen || battlePassUnlockOpen || battlePassOpen || streakOpen || DailyClaimRequired || !RequireHeart())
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

    private void ShowDailyRewardIfDue()
    {
        var day = Today;
        if (DailyClaimRequired && PlayerPrefs.GetString(DailyClaimKey) == day)
        {
            PlayerPrefs.SetInt(DailyUnlockClaimPendingKey, 0);
            PlayerPrefs.Save();
        }
        if (DailyClaimRequired && !DailyUnlockOpen)
        {
            dailyOpen = true;
            return;
        }
        if (!DailyRewardUnlocked || DailyUnlockOpen ||
            PlayerPrefs.GetString(DailyClaimKey) == day || PlayerPrefs.GetString(DailyShownKey) == day ||
            goldShopOpen || settingsOpen || LevelPickerOpen || leaderboardOpen || heartShopOpen || profileOpen || aircraftGalleryOpen ||
            dailyOpen || videoBarOpen || battlePassUnlockOpen || ClearDataConfirmationOpen || queuedHomePopup != HomeIconPopup.None)
            return;

        dailyOpen = true;
        PlayerPrefs.SetString(DailyShownKey, day);
        PlayerPrefs.Save();
    }

    private static void DrawHomeRewardDot(Rect bounds)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        PaintPopupLayer(bounds, new Color32(255, 248, 225, 255), bounds.width * .5f);
        var face = new Rect(bounds.x + 2, bounds.y + 2, bounds.width - 4, bounds.height - 4);
        PaintPopupLayer(face, new Color32(237, 43, 32, 255), face.width * .5f);
    }

    private void DrawHome(float headerTop, float footerBottom)
    {
        ShowDailyRewardIfDue();
        if (queuedHomePopup != HomeIconPopup.None && Time.unscaledTime >= homePopupReadyAt)
        {
            if (queuedHomePopup == HomeIconPopup.Profile)
                OpenPlayerInfo();
            else
                OpenLeaderboard();
            queuedHomePopup = HomeIconPopup.None;
        }
        if (queuedHomePopup != HomeIconPopup.None && Event.current.type == EventType.MouseDown)
            Event.current.Use();

        var interactive = GUI.enabled;
        var homeAvailable = !goldShopOpen && !DailyUnlockOpen && !settingsOpen && !LevelPickerOpen && !leaderboardOpen && !heartShopOpen && !profileOpen &&
            !aircraftGalleryOpen && !dailyOpen && !videoBarOpen && !ClearDataConfirmationOpen;
        if (homeAvailable && !battlePassUnlockOpen && queuedHomePopup == HomeIconPopup.None)
            TryOpenBattlePassUnlock();
        var showStreakUnlock = homeAvailable && !battlePassUnlockOpen && queuedHomePopup == HomeIconPopup.None && StreakUnlockDue;
        GUI.enabled = interactive && homeAvailable && !battlePassUnlockOpen && !showStreakUnlock;
        if (ArtButton(new Rect(9, headerTop, 44, 44), "gear", "Settings"))
            OpenSettings();
        DrawHeartCounter(HeartCounterBounds(headerTop), true);
        DrawHomeGoldCounter(GoldCounterBounds(headerTop), DisplayedGoldWithFlights - DailyPendingGold(DailyGiftOpenTime), true);
        DrawAnimatedHomeItem("daily", new Rect(12, 113, 69, 69), 0f);
        PaintArt(new Rect(11, 166, 71, 25), "pill");
        ArtText(new Rect(11, 165, 71, 23), "Daily", 16, CoolInk);
        if (DailyRewardUnlocked && AudioButton(new Rect(11, 112, 71, 79), "Daily Reward"))
        {
            GUI.FocusControl(null);
            dailyOpen = true;
        }
        if (DailyRewardUnlocked && PlayerPrefs.GetString(DailyClaimKey) != Today)
            DrawHomeRewardDot(new Rect(67, 110, 18, 18));
        var trophy = new Rect(317, 112, 72, 79);
        const string rankingTooltip = "Open leaderboard";
        DrawHomeIconPress(trophy, rankingTooltip, trophy: true);
        PaintArt(PressedButtonArt(trophy, rankingTooltip, new Rect(317, 166, 72, 25)), "pill");
        ArtText(PressedButtonArt(trophy, rankingTooltip, new Rect(317, 165, 72, 23)), "Ranking", 14, Cocoa);
        if (AudioButton(trophy, rankingTooltip))
            QueueHomeIconPopup(HomeIconPopup.Leaderboard);

        DrawHomeAircraftEntry();
        DrawHomeBattlePass();
        DrawHomeStreak();

        var avatar = new Rect(8, footerBottom - 91, 88, 85);
        DrawHomeIconPress(avatar, "Open player info", trophy: false, avatarBounds: avatar);
        var name = new Rect(avatar.xMax, avatar.yMax - avatar.height * .05f - 35, 177 * .6f, 35);
        if (Event.current.type == EventType.Repaint)
        {
            PaintPopupLayer(name, Color.white, 5f);
            homeNameStyle ??= MakeStyle(20, Cocoa, TextAnchor.MiddleLeft);
            homeNameStyle.clipping = TextClipping.Clip;
            var label = new GUIContent(SavedProfileName);
            var labelBounds = new Rect(name.x + 6, name.y, name.width - 12, name.height);
            homeNameStyle.fontSize = 24;
            float labelWidth = homeNameStyle.CalcSize(label).x;
            if (labelWidth > labelBounds.width)
                homeNameStyle.fontSize = Mathf.Max(9, Mathf.FloorToInt(24 * labelBounds.width / labelWidth));
            GUI.Label(labelBounds, label, homeNameStyle);
        }
        if (AudioButton(avatar, "Open player info"))
            QueueHomeIconPopup(HomeIconPopup.Profile);

        DrawHomeVideoBar();

        var selectedLevel = homePractice == practice ? level : SavedLevel(homePractice);
        if (homePractice == practice && levelCleared && !IsMechanicPreview && level < LevelLimit)
            selectedLevel++;
        if (ArtButton(new Rect(111, 423, 178, 73), "play", "Play level " + selectedLevel, "Level " + selectedLevel, 32,
                fitLabel: false))
            ResumeFromHome();

#if UNITY_EDITOR
        if (showHomeTestTools)
            DrawHomeTestTools();
#endif

        GUI.enabled = interactive;
        if (DailyClaimRequired)
            DrawDailyReward();
#if UNITY_EDITOR
        else if (clearDataConfirmationOpen)
        {
            DimScreen();
            DrawClearDataConfirmation();
        }
#endif
        else if (goldShopOpen)
            DrawGoldShop();
        else if (heartShopOpen)
            DrawHeartShop();
        else if (settingsOpen)
            DrawSettings();
#if UNITY_EDITOR
        else if (levelPickerOpen)
            DrawLevelPicker();
#endif
        else if (leaderboardOpen)
            DrawLeaderboard();
        else if (profileOpen)
            DrawPlayerInfo();
        else if (aircraftGalleryOpen)
            DrawAircraftGallery();
        else if (dailyOpen)
            DrawDailyReward();
        else if (videoBarOpen)
            DrawVideoBar();
        else if (battlePassUnlockOpen)
            DrawBattlePassUnlock();
        else if (showStreakUnlock)
            DrawStreakUnlock();
        if (dailyOpen || DailyGoldFlightActive)
            DrawDailyGoldFlight(headerTop);
    }

    private void CompleteDailyUnlock()
    {
        if (!DailyUnlockOpen)
            return;
        PlayerPrefs.SetInt(DailyUnlockSeenKey, 1);
        PlayerPrefs.SetInt(DailyUnlockClaimPendingKey, PlayerPrefs.GetString(DailyClaimKey) == Today ? 0 : 1);
        PlayerPrefs.SetString(DailyShownKey, Today);
        dailyUnlockOpen = false;
        ReturnHome();
        dailyOpen = true;
        PlayerPrefs.Save();
    }

    private void DrawDailyUnlock()
    {
        DimScreen();
        var panel = new Rect(39, 204, 322, 350);
        DrawRaisedPopup(panel, "Daily Reward", 31);
        ArtText(new Rect(69, 256, 262, 36), "Unlocked!", 28, Cocoa);
        DrawDailyGift(new Rect(151, 301, 98, 96), 0, Color.white, 0f);
        ArtText(new Rect(64, 410, 272, 54), "Come back every day\nto collect a gift!", 21, Cocoa);
        if (ArtButton(new Rect(109, 478, 182, 53), "orange", "Go to Daily Reward", "Go To", 24))
            CompleteDailyUnlock();
    }

#if UNITY_EDITOR
    private void DrawHomeTestTools()
    {
        if (ArtButton(new Rect(143, 500, 114, 41), "orange", "Toggle test tools",
                homeTestToolsOpen ? "Close Test" : "Test", 17))
        {
            GUI.FocusControl(null);
            homeTestToolsOpen = !homeTestToolsOpen;
        }
        if (!homeTestToolsOpen)
            return;

        DrawTestToolsPanel(new Rect(101, 544, 198, 143));
    }

    private void DrawTestToolsPanel(Rect panel)
    {
        if (!showHomeTestTools)
            return;
        DrawPopupSurface(panel);
        ArtText(new Rect(panel.x + 8, panel.y + 6, panel.width - 16, 21),
            homePractice ? "Choose practice level" : "Choose level", 15, Cocoa);
        DrawLevelEntry(new Rect(panel.x + 21, panel.y + 34, 84, 30),
            new Rect(panel.x + 110, panel.y + 29, 66, 40));
        DrawLevelRange(new Rect(panel.x + 9, panel.y + 70, panel.width - 18, 20));
        if (ArtButton(new Rect(panel.center.x - 64, panel.y + 92, 128, 42), "orange", "Clear saved game data", "Clear Data", 18))
        {
            GUI.FocusControl(null);
            clearDataConfirmationOpen = true;
        }
        if (!atHome && !levelCleared && ArtButton(new Rect(panel.center.x - 64, panel.y + 140, 128, 42),
                "green", "Finish the current test level", "Auto Win", 18))
            AutoWinTestLevel();
    }

    private void AutoWinTestLevel()
    {
        if (atHome || levelCleared)
            return;

        CloseSettings();
        homeTestToolsOpen = false;
        ResetWorkerTrips();
        ResetBoardMechanics();
        // The victory popup waits for a repaint. No key, worm or other overlay
        // may sample a cleared cell's Empty value as a palette index.
        Array.Fill(board, Empty);
        Array.Fill(pixelRules, PixelRule.Normal);
        Array.Clear(pixelHp, 0, pixelHp.Length);
        remaining = 0;
        boardTextureDirty = true;
        lost = reviewingLoss = false;
        levelCleared = true;
        AwardWin();
        RecordCompletion(updateRanking: false);
    }

#endif

    private void QueueHomeIconPopup(HomeIconPopup popup)
    {
        GUI.FocusControl(null);
        queuedHomePopup = popup;
        homePopupReadyAt = Time.unscaledTime + .10f;
    }

    private void DrawAircraftGallery()
    {
        if (!AircraftUnlocked)
        {
            aircraftGalleryOpen = false;
            return;
        }
        if (aircraftInfoIndex >= 0)
        {
            DimScreen();
            DrawAircraftInfo();
            return;
        }
        DrawGalleryPanel(new Rect(28, 131, 343, 542), false);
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
            var x = 72 + index % 2 * 137;
            var y = 193 + index / 2 * 110;
            var card = new Rect(x, y, 118, 104);
            var owned = OwnsAircraft(index);
            var tooltip = "View " + model.Name;
            var target = owned ? card : new Rect(x, y, card.width, 55);
            PaintArt(card, "aircraftCard", shadow: true);
            var plane = owned ? new Rect(x + 29, y + 14, 60, 65) : new Rect(x + 37, y + 5, 44, 48);
            DrawAircraft(PressedButtonArt(target, tooltip, plane),
                owned ? model.Color : Color.gray, shadow: true, design: index);
            if (!owned)
                DrawAircraftUnlockButton(new Rect(x + 10, y + 55, card.width - 20, 30), index);
            var infoTarget = new Rect(card.xMax - 34, y, 34, 34);
            var infoLabel = model.Name + " information";
            PaintArt(PressedButtonArt(infoTarget, infoLabel, new Rect(card.xMax - 29, y + 4, 25, 26)), "aircraftInfo", shadow: true);
            var infoClicked = AudioButton(infoTarget, infoLabel);
            if (AudioButton(target, tooltip) || infoClicked)
            {
                aircraftInfoIndex = index;
                aircraftAdUnavailable = false;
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
        var design = aircraftInfoIndex;
        if (OwnsAircraft(design))
            return;
        DrawAircraftUnlockButton(new Rect(98, 467, 204, 48), design);
        if (AircraftCostsGold(design) && Gold < AircraftGoldPrice)
            ArtText(new Rect(60, 517, 280, 25), "Not enough gold", 15, Cocoa);
        else if (aircraftAdUnavailable)
            ArtText(new Rect(60, 517, 280, 25), "Video unavailable", 15, Cocoa);
    }

    private void DrawAircraftUnlockButton(Rect bounds, int design)
    {
        var buy = AircraftCostsGold(design);
        var label = buy ? AircraftGoldPrice.ToString() : "Watch Ads";
        var tooltip = "Unlock " + AircraftDesigns[design].Name + (buy ? " for " + label + " gold" : " with an ad");
        var wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && AircraftUnlocked && (!buy || Gold >= AircraftGoldPrice);
        if (DrawIconOfferButton(bounds, tooltip, buy ? "coinClean" : "video", label, buy ? 45f : 108f))
        {
            if (buy)
                BuyAircraft(design);
            else
            {
                aircraftAdUnavailable = ads == null || !ads.TryShowReward(() => UnlockAircraft(design));
                if (aircraftAdUnavailable)
                    aircraftInfoIndex = design;
            }
        }
        GUI.enabled = wasEnabled;
    }

    private void BuyAircraft(int design)
    {
        if (!AircraftUnlocked || !AircraftCostsGold(design) || OwnsAircraft(design) || Gold < AircraftGoldPrice)
            return;
        PlayerPrefs.SetInt(GoldKey, Gold - AircraftGoldPrice);
        UnlockAircraft(design);
    }

    private void UnlockAircraft(int design)
    {
        if (this == null || ClearingLocalData || !AircraftUnlocked || OwnsAircraft(design))
            return;
        PlayerPrefs.SetInt(AircraftOwnedKey + AircraftDesigns[design].Name, 1);
        SaveEconomy();
        if (aircraftInfoIndex == design)
            aircraftInfoIndex = -1;
    }

#if UNITY_EDITOR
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
        if (levelEntryInvalid || DailyUnlockOpen || DailyClaimRequired || !RequireHeart())
            return;

        CloseSettings();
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
#endif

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

    private static Rect DailyGiftBounds(int index) => new Rect(43 + index % 3 * 111, 200 + index / 3 * 117, 93, 110);

    private int DailyPendingGold(float elapsed)
    {
        var arrived = 0;
        for (var index = 0; index < VictoryCoinCount; index++)
            if (elapsed >= DailyCoinDelay + index * VictoryCoinStagger + VictoryCoinDuration)
                arrived++;
        return dailyCoinAmount - dailyCoinAmount * arrived / VictoryCoinCount;
    }

    private static Rect HomeCounterBounds(float x, float headerTop) => new Rect(x, headerTop + 1, 132, 46);

    private void DrawDailyGoldFlight(float headerTop)
    {
        var elapsed = DailyGiftOpenTime;
        var goldBounds = GoldCounterBounds(headerTop);
        DrawHomeGoldCounter(goldBounds, DisplayedGoldWithFlights - DailyPendingGold(elapsed), false);
        if (dailyCoinAmount <= 0)
            return;
        var gift = DailyGiftBounds(dailyCoinBox);
        DrawCoinFlight(elapsed - DailyCoinDelay, new Vector2(gift.center.x, gift.y + 53),
            new Vector2(goldBounds.x + goldBounds.height * .49f, goldBounds.y + goldBounds.height * .44f));
    }

    private bool ClaimDailyGift(int index)
    {
        if (!DailyRewardUnlocked || DailyUnlockOpen || index < 0 || index >= DailyGiftLayout.Length ||
            PlayerPrefs.GetString(DailyClaimKey) == Today)
            return false;
        var amount = RollDailyGiftAmount();
        PlayerPrefs.SetString(DailyClaimKey, Today);
        PlayerPrefs.SetInt(DailyBoxKey, index);
        PlayerPrefs.SetInt(DailyAmountKey, amount);
        PlayerPrefs.SetInt(DailyUnlockClaimPendingKey, 0);
        dailyReclaimAdUnavailable = false;
        AwardDailyGift(index, amount);
        return true;
    }

    private static int RollDailyGiftAmount() => 100 + UnityEngine.Random.Range(0, 5) * 25;

    private bool CanReclaimDailyGift(string day)
    {
        int firstBox = PlayerPrefs.GetInt(DailyBoxKey, -1);
        return DailyRewardUnlocked && day == Today && PlayerPrefs.GetString(DailyClaimKey) == day &&
            PlayerPrefs.GetString(DailyReclaimDayKey) != day && firstBox >= 0 && firstBox < DailyGiftLayout.Length;
    }

    private bool ReclaimDailyGift(string day)
    {
        if (!CanReclaimDailyGift(day))
            return false;

        int firstBox = PlayerPrefs.GetInt(DailyBoxKey);
        int index = UnityEngine.Random.Range(0, DailyGiftLayout.Length - 1);
        if (index >= firstBox)
            index++;
        int amount = RollDailyGiftAmount();
        PlayerPrefs.SetString(DailyReclaimDayKey, day);
        PlayerPrefs.SetInt(DailyReclaimBoxKey, index);
        PlayerPrefs.SetInt(DailyReclaimAmountKey, amount);
        AwardDailyGift(index, amount);
        return true;
    }

    private void AwardDailyGift(int index, int amount)
    {
        // Daily Gift has its own reveal and coin flight from the selected box.
        AddGold(amount, animate: false);
        dailyGiftOpenedAt = Time.unscaledTimeAsDouble;
        dailyCoinAmount = amount;
        dailyCoinBox = index;
    }

    private void DrawDailyReward()
    {
        DrawGalleryPanel(new Rect(10, 129, 380, 500), true);
        PaintArt(new Rect(33, 84, 331, 112), "dailyRibbon", shadow: true);
        if (!DailyClaimRequired && !DailyGoldFlightActive && ArtButton(new Rect(346, 127, 48, 49), "close", "Close daily reward"))
        {
            dailyOpen = false;
            return;
        }

        var day = Today;
        var claimed = PlayerPrefs.GetString(DailyClaimKey) == day;
        var selected = claimed ? PlayerPrefs.GetInt(DailyBoxKey, -1) : -1;
        var reclaimed = claimed && PlayerPrefs.GetString(DailyReclaimDayKey) == day;
        var reclaimedBox = reclaimed ? PlayerPrefs.GetInt(DailyReclaimBoxKey, -1) : -1;
        var elapsed = DailyGiftOpenTime;
        var previous = GUI.enabled;
        for (var index = 0; index < DailyGiftLayout.Length; index++)
        {
            var bounds = DailyGiftBounds(index);
            var gift = bounds;
            if (index == selected || index == reclaimedBox)
            {
                GUI.enabled = previous;
                int amount = PlayerPrefs.GetInt(index == reclaimedBox ? DailyReclaimAmountKey : DailyAmountKey);
                DrawClaimedDailyGift(bounds, gift, index, amount, index == dailyCoinBox ? elapsed : float.PositiveInfinity);
                continue;
            }
            GUI.enabled = previous;
            var tooltip = "Open mystery box " + (index + 1);
            var lift = claimed ? 0f : DailyGiftLidLift(index, Time.unscaledTimeAsDouble);
            DrawDailyGift(claimed ? gift : PressedButtonArt(bounds, tooltip, gift), index, Color.white, lift);
            if (!claimed && AudioButton(bounds, tooltip))
            {
                if (ClaimDailyGift(index))
                {
                    elapsed = 0f;
                    claimed = true;
                }
            }
        }
        GUI.enabled = previous;
        PaintArt(new Rect(42, 563, 316, 86), "rewardNote", shadow: true);
        if (claimed && elapsed < DailyGiftOpenDuration)
            ArtText(new Rect(49, 580, 302, 40), "Opening...", 24, Cocoa);
        else if (claimed)
        {
            if (CanReclaimDailyGift(day) && !DailyGoldFlightActive)
            {
                if (ArtButton(new Rect(117, 573, 166, 40), "play", "Watch an ad to open another gift", "▶ Reclaim", 21))
                    dailyReclaimAdUnavailable = ads == null || !ads.TryShowReward(() => ReclaimDailyGift(day));
                ArtText(new Rect(49, 615, 302, 24),
                    dailyReclaimAdUnavailable ? "Reward ad unavailable" : "Watch an ad for another gift", 16, Cocoa);
            }
            else
            {
                ArtText(new Rect(49, 573, 302, 40), "Reward received!", 24, Cocoa);
                if (!DailyGoldFlightActive)
                    ArtText(new Rect(49, 600, 302, 35), "Come back tomorrow!", 22, Cocoa);
            }
        }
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

#if UNITY_EDITOR
    private void SelectHomeMode(bool usePractice)
    {
        if (homePractice == usePractice)
            return;
        homePractice = usePractice;
        levelEntryInvalid = false;
        levelEntry = (practice == usePractice ? level : SavedLevel(usePractice)).ToString();
        GUI.FocusControl(null);
    }
#endif
}
