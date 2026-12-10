using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly int[] BoosterUnlockLevels = { 0, 6, 8, 10, 12 };

    private Booster pendingBoosterIntroduction;
    private Booster boosterIntroduction;
    private Booster boosterIntroductionFocus;
    private Booster freeTutorialBooster;
    private float boosterIntroductionOpenedAt;
    private float boosterRewardToastUntil;
    private string boosterRewardToast;
    private GUIStyle boosterIntroductionBodyStyle;
    private bool BoosterIntroductionOpen => boosterIntroduction != Booster.None || boosterIntroductionFocus != Booster.None;
    private static string BoosterIntroductionKey(Booster option) => "Pantry.Booster.Introduction." + (int)option;

    private bool IsBoosterUnlocked(Booster option) => option != Booster.None &&
        (practice || Mathf.Max(level, PlayerPrefs.GetInt(CampaignProgressKey, 1)) >= BoosterUnlockLevels[(int)option]);

    private static string BoosterName(Booster option) => option switch
    {
        Booster.AddSlot => "Add Slot",
        Booster.CherryPick => "Cherry Pick",
        Booster.Gun => "Gun Blaster",
        Booster.Ufo => "UFO",
        _ => string.Empty
    };

    private static string BoosterDescription(Booster option) => option switch
    {
        Booster.AddSlot => "Unlock 1 extra slot to gain more space",
        Booster.CherryPick => "Pick any plane, even before the front row",
        Booster.Gun => "Blast a portion of the pixels",
        Booster.Ufo => "Pick a color to clear all matching pixels",
        _ => string.Empty
    };

    private void PrepareBoosterIntroduction()
    {
        // Like the APK, introduce each booster only at its unlock level, once.
        pendingBoosterIntroduction = boosterIntroduction = boosterIntroductionFocus = freeTutorialBooster = Booster.None;
        boosterRewardToastUntil = 0f;
        if (practice || IsMechanicPreview)
            return;
        for (var index = 1; index < BoosterUnlockLevels.Length; index++)
            if (level == BoosterUnlockLevels[index] && PlayerPrefs.GetInt(BoosterIntroductionKey((Booster)index), 0) == 0)
            {
                pendingBoosterIntroduction = (Booster)index;
                break;
            }
    }

    private void TryOpenBoosterIntroduction()
    {
        if (pendingBoosterIntroduction == Booster.None || atHome || DailyUnlockOpen || AircraftUnlockOpen || homeExitOpen || tutorialOpen || settingsOpen ||
            heartShopOpen || purchaseBooster != Booster.None || levelCleared || lost || BoosterIntroductionOpen || SpeedOverlayOpen)
            return;
        boosterIntroduction = pendingBoosterIntroduction;
        pendingBoosterIntroduction = Booster.None;
        boosterIntroductionOpenedAt = Time.unscaledTime;
        PlaySound(SoundCue.Booster);
    }

    private void ContinueBoosterIntroduction()
    {
        if (boosterIntroduction == Booster.None)
            return;
        boosterIntroductionFocus = boosterIntroduction;
        PlayerPrefs.SetInt(BoosterIntroductionKey(boosterIntroduction), 1);
        PlayerPrefs.Save();
        boosterIntroduction = Booster.None;
    }

    private void ActivateIntroducedBooster()
    {
        var option = boosterIntroductionFocus;
        if (option == Booster.None)
            return;
        boosterIntroductionFocus = Booster.None;
        ShiftWorkerTimers(boosterIntroductionOpenedAt, 1f, Time.unscaledTime - boosterIntroductionOpenedAt);
        // The focused tap completes the tutorial; target selection stays in normal gameplay.
        freeTutorialBooster = option;
        GrantBooster(option, 1);
        boosterRewardToast = BoosterName(option) + " +1";
        boosterRewardToastUntil = Time.unscaledTime + 1f;
        SelectBooster(option);
    }

    private void DrawBoosterIntroduction()
    {
        if (boosterIntroduction != Booster.None)
        {
            DimScreen();
            var panel = new Rect(39, 175, 322, 386);
            DrawRaisedPopup(panel, "Booster", 30);
            var option = boosterIntroduction;
            ArtText(new Rect(60, 252, 280, 40), BoosterName(option), 27, Cocoa);
            PaintArt(new Rect(149, 303, 102, 106), "booster" + ((int)option - 1), shadow: true);
            boosterIntroductionBodyStyle ??= MakeStyle(19, Cocoa, TextAnchor.MiddleCenter);
            boosterIntroductionBodyStyle.wordWrap = true;
            GUI.Label(new Rect(61, 417, 278, 62), BoosterDescription(option), boosterIntroductionBodyStyle);
            if (ArtButton(new Rect(109, 491, 182, 53), "green", "Continue booster tutorial", "Continue", 24))
                ContinueBoosterIntroduction();
            return;
        }
        if (boosterIntroductionFocus == Booster.None)
            return;

        var focusOption = boosterIntroductionFocus;
        var bounds = BoosterBounds(focusOption, laneBoosterTop);
        var hole = new Rect(bounds.x - 5, bounds.y - 5, bounds.width + 10, bounds.height + 10);
        var shade = new Color(0, 0, 0, .7f);
        Fill(Rect.MinMaxRect(screenBounds.xMin, screenBounds.yMin, screenBounds.xMax, hole.yMin), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, hole.yMax, screenBounds.xMax, screenBounds.yMax), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, hole.yMin, hole.xMin, hole.yMax), shade);
        Fill(Rect.MinMaxRect(hole.xMax, hole.yMin, screenBounds.xMax, hole.yMax), shade);
        PaintArt(bounds, "booster" + ((int)focusOption - 1), shadow: true);
        var message = new Rect(45, bounds.y - 111, 310, 63);
        PaintPopupLayer(message, Color.white, 10f);
        ArtText(new Rect(message.x + 8, message.y + 6, message.width - 16, 25), "Tap " + BoosterName(focusOption), 21, Cocoa);
        ArtText(new Rect(message.x + 8, message.y + 32, message.width - 16, 23), "Try it for free!", 17, Cocoa);
        if (Event.current.type == EventType.Repaint)
        {
            var tipY = bounds.y - 13 + Mathf.Sin(Time.unscaledTime * 5f) * 3f;
            PaintPopupLayer(new Rect(bounds.center.x - 4, tipY - 22, 8, 19), Color.white, 2f);
            for (var row = 0; row < 8; row++)
                PaintPopupLayer(new Rect(bounds.center.x - 9 + row, tipY - 8 + row, 18 - row * 2, 2), Color.white, 1f);
        }
        if (AudioButton(bounds, "Try " + BoosterName(focusOption)))
            ActivateIntroducedBooster();
    }

    private void DrawBoosterTutorialFeedback()
    {
        if (Time.unscaledTime < boosterRewardToastUntil)
        {
            var toast = new Rect(94, laneBoosterTop - 45, 212, 32);
            PaintPopupLayer(toast, Color.white, 8f);
            ArtText(toast, boosterRewardToast, 19, Cocoa);
        }
        if (freeTutorialBooster != Booster.None && booster == freeTutorialBooster)
        {
            var text = booster == Booster.CherryPick ? "Tap any available plane" : "Tap a pixel on the board";
            var hint = new Rect(65, MapArea.yMax + 8, 270, 29);
            PaintPopupLayer(hint, Color.white, 7f);
            ArtText(hint, text, 17, Cocoa);
        }
    }

}
