using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.SceneManagement;
#endif

public sealed partial class PantryGameplay
{
    private const string VibrationKey = "Pantry.Vibration";
#if !UNITY_IOS
    private const string RateUsPromptSeenKey = "Pantry.RateUsPromptSeen";
    private const string RateUsClickedKey = "Pantry.RateUsClicked";
    private const string RateUsDismissedKey = "Pantry.RateUsDismissed";
    private const string RateUsUrl = "https://play.google.com/store/apps/details?id=com.vik.orbithunt";
    private const int RateUsCampaignLevel = 4;
    private const int RatingMilestoneGold = 100;
    private bool ratingPromptOpen;
    private static bool ShowRateUs => PlayerPrefs.GetInt(RateUsDismissedKey, 0) != 0 &&
        PlayerPrefs.GetInt(RateUsClickedKey, 0) == 0;
    private static Texture2D ratingStar;
#else
    private static bool ShowRateUs => false;
#endif
    private bool settingsOpen;
#if UNITY_EDITOR
    private bool clearDataConfirmationOpen;
    private bool clearingLocalData;
    private bool ClearDataConfirmationOpen => clearDataConfirmationOpen;
    private bool ClearingLocalData => clearingLocalData;
#else
    private bool ClearDataConfirmationOpen => false;
    private bool ClearingLocalData => false;
#endif
    private float settingsOpenedAt;
    private bool settingsPurchaseStatus;
#if UNITY_EDITOR
    private bool SettingsHasNavigationRow => true;
#else
    private bool SettingsHasNavigationRow => !atHome;
#endif

    private void OpenSettings()
    {
        if (!atHome)
        {
            homePractice = practice;
#if UNITY_EDITOR
            levelEntry = level.ToString();
            levelEntryInvalid = false;
#endif
        }
        settingsOpen = true;
        settingsOpenedAt = Time.unscaledTime;
        settingsPurchaseStatus = false;
    }

    private void CloseSettings()
    {
        if (!settingsOpen)
            return;
        settingsOpen = false;
        if (!atHome)
            ShiftWorkerTimers(settingsOpenedAt, 1f, Time.unscaledTime - settingsOpenedAt);
    }

    private void DrawSettings()
    {
        DimScreen();
        var showResults = !atHome && lost && reviewingLoss;
        var showPrivacy = ads != null && ads.NeedsPrivacyOptions;
        var showRateUs = ShowRateUs;
        var testHeight = 0;
#if UNITY_EDITOR
        if (!atHome && showHomeTestTools)
            testHeight = 57 + (homeTestToolsOpen ? 143 + (levelCleared ? 0 : 48) : 0);
#endif
        var extraRows = (atHome ? 1 : 0) + (showResults ? 1 : 0) + (showPrivacy ? 1 : 0);
        var panel = new Rect(57, 106, 286, 188 + (SettingsHasNavigationRow ? 57 : 0) + (showRateUs ? 57 : 0) + extraRows * 40 + testHeight +
            (atHome && settingsPurchaseStatus ? 42 : 0));
        var previousMatrix = GUI.matrix;
        GUI.matrix = previousMatrix * Matrix4x4.Translate(new Vector3(0, Mathf.Min(0, 688 - panel.yMax), 0));
        try
        {
            DrawSettingsContent(panel, showResults, showPrivacy, showRateUs);
        }
        finally
        {
            GUI.matrix = previousMatrix;
        }
    }

    private void DrawSettingsContent(Rect panel, bool showResults, bool showPrivacy, bool showRateUs)
    {
        DrawRaisedPopup(panel, "Setting");
        if (PopupCloseButton(panel, "Close settings"))
        {
            CloseSettings();
            return;
        }

        var vibration = PlayerPrefs.GetInt(VibrationKey, 0) != 0;
        var soundLabel = soundEnabled ? "Turn sound off" : "Turn sound on";
        var soundBounds = DrawSettingsOption(125, "sound", soundLabel, soundEnabled);
        if (GUI.Button(soundBounds, new GUIContent(string.Empty, soundLabel), GUIStyle.none))
            ToggleSound();
        var musicLabel = musicEnabled ? "Turn music off" : "Turn music on";
        if (AudioButton(DrawSettingsOption(200, "music", musicLabel, musicEnabled), musicLabel))
            ToggleMusic();
        var vibrationLabel = vibration ? "Turn vibration off" : "Turn vibration on";
        if (AudioButton(DrawSettingsOption(275, "vibration", vibrationLabel, vibration), vibrationLabel))
        {
            PlayerPrefs.SetInt(VibrationKey, vibration ? 0 : 1);
            PlayerPrefs.Save();
            VibrateIfEnabled();
        }

        var y = 260;
        if (!atHome)
        {
            if (ArtButton(new Rect(HomeUnlocked ? 86 : 147, y, 106, 48), "orange", "Replay", "Replay", 19))
            {
                CloseSettings();
                RequestReplay();
                return;
            }
            if (HomeUnlocked && ArtButton(new Rect(208, y, 106, 48), "green", "Home", "Home", 19))
            {
                CloseSettings();
                RequestReturnHome();
            }
        }
#if UNITY_EDITOR
        else if (ArtButton(new Rect(132, y, 136, 48), "green", "Choose level", "Levels", 19))
        {
            CloseSettings();
            levelPickerOpen = true;
            return;
        }
#endif
        if (SettingsHasNavigationRow)
            y += 57;
        if (atHome)
            y = DrawSettingsRestore(y);
        if (showResults)
        {
            if (ArtButton(new Rect(148, y, 104, 30), "green", "Results", "Results", 14))
            {
                reviewingLoss = false;
                CloseSettings();
            }
            y += 40;
        }
        if (showPrivacy)
        {
            if (ArtButton(new Rect(148, y, 104, 30), "orange", "Ad privacy", "Ad privacy", 14))
                ads.ShowPrivacyOptions();
            y += 40;
        }
#if !UNITY_IOS
        if (showRateUs)
        {
            if (ArtButton(new Rect(139, y + 8, 122, 42), "green", "Rate Pixel Pantry", "Rate Us", 18, fitLabel: false))
                OpenRatingPage();
            y += 57;
        }
#endif
#if UNITY_EDITOR
        if (!atHome && showHomeTestTools)
        {
            if (ArtButton(new Rect(143, y + 8, 114, 41), "orange", "Toggle test tools",
                    homeTestToolsOpen ? "Close Test" : "Test", 17))
            {
                GUI.FocusControl(null);
                homeTestToolsOpen = !homeTestToolsOpen;
            }
            if (homeTestToolsOpen)
                DrawTestToolsPanel(new Rect(101, y + 57, 198, 143 + (levelCleared ? 0 : 48)));
        }
#endif
    }

    private int DrawSettingsRestore(int y)
    {
        var store = PantryIap.Instance;
        var retryStore = store != null && !store.Ready && store.CanRetry;
        var wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && store != null && !store.Busy && (store.Ready || retryStore);
        if (ArtButton(new Rect(101, y, 198, 30), "green",
            retryStore ? "Reconnect to store" : "Restore previous purchases",
            retryStore ? "Reconnect Store" : "Restore Purchases", 15))
        {
            settingsPurchaseStatus = true;
            if (retryStore)
                store.RetryConnection();
            else
                store.RestorePurchases();
        }
        GUI.enabled = wasEnabled;
        y += 40;
        if (settingsPurchaseStatus)
        {
            ArtText(new Rect(73, y, 254, 38), store?.Message ?? "Store unavailable.", 13, Cocoa);
            y += 42;
        }
        return y;
    }

#if !UNITY_IOS
    private static bool MarkRateUsClicked()
    {
        if (PlayerPrefs.GetInt(RateUsClickedKey, 0) != 0)
            return false;
        PlayerPrefs.SetInt(RateUsClickedKey, 1);
        PlayerPrefs.DeleteKey(RateUsDismissedKey);
        PlayerPrefs.Save();
        return true;
    }

    private static void OpenRatingPage()
    {
        if (MarkRateUsClicked())
            Application.OpenURL(RateUsUrl);
    }

    private bool TryOpenRatingPrompt()
    {
        if (practice || IsMechanicPreview || level != RateUsCampaignLevel ||
            PlayerPrefs.GetInt(RateUsPromptSeenKey, 0) != 0 || PlayerPrefs.GetInt(RateUsClickedKey, 0) != 0)
            return false;

        PlayerPrefs.SetInt(RateUsPromptSeenKey, 1);
        AddGold(RatingMilestoneGold);
        ratingPromptOpen = true;
        return ratingPromptOpen;
    }

    private void CloseRatingPrompt(bool openStore)
    {
        if (!ratingPromptOpen)
            return;
        ratingPromptOpen = false;
        victoryPopupAt = Time.unscaledTime;
        if (openStore)
            OpenRatingPage();
        else if (PlayerPrefs.GetInt(RateUsClickedKey, 0) == 0)
        {
            PlayerPrefs.SetInt(RateUsDismissedKey, 1);
            PlayerPrefs.Save();
        }
    }

    private void DrawRatingPrompt()
    {
        DimScreen();
        var panel = new Rect(35, 185, 330, 332);
        DrawRaisedPopup(panel, "Rate Us", 34);
        if (PopupCloseButton(panel, "Dismiss rating prompt"))
        {
            CloseRatingPrompt(false);
            return;
        }

        ArtText(new Rect(55, 230, 290, 49), "Enjoying Pixel Pantry?\nPlease rate us on Google Play.", 20, Cocoa);
        PaintCoin(new Rect(128, 284, 64, 54), pile: true);
        ArtText(new Rect(192, 289, 82, 48), $"+{RatingMilestoneGold}", 32, Color.white, Cocoa);
        DrawRatingStars(new Rect(89, 354, 222, 42));

        if (ArtButton(new Rect(128, 431, 144, 51), "orange", "Open Google Play to rate Pixel Pantry",
                "Rate", 22, fitLabel: false))
            CloseRatingPrompt(true);
    }

    private static void DrawRatingStars(Rect row)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (ratingStar == null) ratingStar = CreateRatingStar();

        var stride = row.width / 5f;
        for (var index = 0; index < 5; index++)
        {
            var star = new Rect(row.x + stride * index + (stride - row.height) * .5f, row.y, row.height, row.height);
            GUI.DrawTexture(star, ratingStar, ScaleMode.ScaleToFit, true);
        }
    }

    private static Texture2D CreateRatingStar()
    {
        const int size = 64;
        const float outerRadius = 30f;
        const float innerRadius = 16f;
        const float halfWedge = Mathf.PI / 5f;
        var pixels = new Color32[size * size];
        var edgeColor = new Color32(212, 116, 5, 255);
        var topColor = new Color32(255, 240, 38, 255);
        var bottomColor = new Color32(255, 181, 5, 255);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var point = new Vector2(x + .5f - size * .5f, y + .5f - size * .47f);
                var angle = Mathf.Atan2(point.x, point.y);
                var wedgeAngle = Mathf.Abs(Mathf.Repeat(angle + halfWedge, 2f * halfWedge) - halfWedge);
                var radius = outerRadius * innerRadius * Mathf.Sin(halfWedge) /
                    (innerRadius * Mathf.Sin(halfWedge - wedgeAngle) + outerRadius * Mathf.Sin(wedgeAngle));
                var depth = radius - point.magnitude;
                var face = Color.Lerp(bottomColor, topColor, Mathf.SmoothStep(0f, 1f, (y - 8f) / 44f));
                var highlight = new Vector2((x - 25f) / 17f, (y - 43f) / 9f);
                face = Color.Lerp(face, new Color32(255, 255, 192, 255),
                    .64f * Mathf.Exp(-highlight.sqrMagnitude));
                var color = Color.Lerp(edgeColor, face, Mathf.SmoothStep(0f, 1f, depth / 3.5f));
                color.a = Mathf.Clamp01(depth + .3f);
                pixels[y * size + x] = color;
            }
        }
        return MakeUiTexture("Rating star", size, size, pixels);
    }

#endif

#if UNITY_EDITOR
    private void DrawClearDataConfirmation()
    {
        var panel = new Rect(45, 202, 310, 213);
        DrawRaisedPopup(panel, "Clear Data?", 34);
        if (PopupCloseButton(panel, "Cancel clear data"))
        {
            clearDataConfirmationOpen = false;
            return;
        }

        ArtText(new Rect(65, 257, 270, 62), PantryIap.StoreBusy ? "Please finish your purchase\nbefore resetting the game." :
            "Gold and progress will reset.\nNo Ads stays unlocked.", 18, Cocoa);
        if (ArtButton(new Rect(72, 329, 119, 44), "green", "Cancel clear data", "Cancel", 19))
            clearDataConfirmationOpen = false;
        var wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && !PantryIap.StoreBusy;
        if (ArtButton(new Rect(209, 329, 119, 44), "orange", "Confirm clear data", "Clear Data", 19))
            ClearLocalData();
        GUI.enabled = wasEnabled;
    }

    private void ClearLocalData()
    {
        if (!clearDataConfirmationOpen || clearingLocalData || PantryIap.StoreBusy)
            return;

        clearingLocalData = true;
        if (ads != null)
            ads.enabled = false;
        PantryIap.PreservePurchasesAndClearProgress();
        SceneManager.LoadScene(gameObject.scene.buildIndex);
    }
#endif

    private Rect DrawSettingsOption(float center, string sprite, string label, bool active)
    {
        var bounds = new Rect(center - 30, 167, 60, 60);
        var art = PressedButtonArt(bounds, label, bounds);
        PaintArt(art, sprite, active ? Color.white : new Color(.48f, .48f, .48f),
            cornerRadius: art.width * .5f, shadow: true);
        return bounds;
    }

    private static void VibrateIfEnabled()
    {
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
        if (PlayerPrefs.GetInt(VibrationKey, 0) == 0)
            return;

#if UNITY_ANDROID
        using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
        using var vibrator = activity?.Call<AndroidJavaObject>("getSystemService", "vibrator");
        if (vibrator == null || !vibrator.Call<bool>("hasVibrator"))
            return;

        using var version = new AndroidJavaClass("android.os.Build$VERSION");
        if (version.GetStatic<int>("SDK_INT") >= 26 && vibrator.Call<bool>("hasAmplitudeControl"))
        {
            using var effects = new AndroidJavaClass("android.os.VibrationEffect");
            using var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", 40L, 128);
            vibrator.Call("vibrate", effect);
        }
        else
            vibrator.Call("vibrate", 20L);
#else
        OrbitHuntLightImpact();
#endif
#endif
    }

#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void OrbitHuntLightImpact();
#endif
}
