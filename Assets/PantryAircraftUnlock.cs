using UnityEngine;

public sealed partial class PantryGameplay
{
    private const int AircraftUnlockLevel = 16;
    private const string AircraftUnlockSeenKey = "Pantry.Aircraft.UnlockSeen";
    private static readonly Color AircraftEntryColor = new Color32(255, 182, 63, 255);
    private static bool AircraftUnlocked => PlayerPrefs.GetInt(CampaignProgressKey, 1) >= AircraftUnlockLevel;
    private static bool AircraftUnlockDue => AircraftUnlocked && PlayerPrefs.GetInt(AircraftUnlockSeenKey, 0) == 0;
    private bool aircraftUnlockOpen;
    private bool AircraftUnlockOpen => aircraftUnlockOpen;

    private void OpenAircraftUnlock()
    {
        if (!AircraftUnlockDue || DailyUnlockOpen || DailyClaimRequired)
            return;
        atHome = false;
        aircraftUnlockOpen = true;
    }

    private bool TryShowAircraftUnlockAfterVictory()
    {
        if (!levelCleared || !AircraftUnlockDue || !victoryPresentationStarted ||
            !VictoryButtonsReady(Time.unscaledTime))
            return false;
        OpenAircraftUnlock();
        return AircraftUnlockOpen;
    }

    private bool OpenAircraftGallery()
    {
        if (AircraftUnlockDue)
        {
            OpenAircraftUnlock();
            return false;
        }
        if (!AircraftUnlocked || AircraftUnlockOpen || DailyUnlockOpen || DailyClaimRequired)
            return false;
        aircraftGalleryOpen = true;
        return true;
    }

    private void CompleteAircraftUnlock()
    {
        if (!AircraftUnlockOpen)
            return;
        PlayerPrefs.SetInt(AircraftUnlockSeenKey, 1);
        PlayerPrefs.Save();
        aircraftUnlockOpen = false;
        ReturnHome();
        OpenAircraftGallery();
    }

    private void DrawAircraftUnlock()
    {
        DimScreen();
        var panel = new Rect(39, 204, 322, 350);
        DrawRaisedPopup(panel, "Aircraft", 32);
        ArtText(new Rect(69, 256, 262, 36), "Unlocked!", 28, Cocoa);
        DrawHomeAircraftBadge(new Rect(145, 297, 110, 110));
        DrawAircraft(new Rect(153, 302, 94, 102), AircraftEntryColor, shadow: true, design: 0);
        ArtText(new Rect(64, 413, 272, 52), "Discover new aircraft\nand unique abilities!", 20, Cocoa);
        if (ArtButton(new Rect(109, 478, 182, 53), "orange", "Go to Aircraft", "Go To", 24, fitLabel: false))
            CompleteAircraftUnlock();
    }

    private void DrawHomeAircraftEntry()
    {
        if (!AircraftUnlocked)
            return;
        var target = new Rect(317, 225, 72, 78);
        const string tooltip = "Aircraft";
        DrawHomeAircraftBadge(PressedButtonArt(target, tooltip, new Rect(318.5f, 225, 69, 69)));
        if (Event.current.type == EventType.Repaint)
        {
            var plane = AnimatedHomeItem(new Rect(329, 231, 48, 51), 5.1f);
            var matrix = GUI.matrix;
            try
            {
                GUI.matrix = HomeItemRotation(matrix, plane.center, HomeAircraftSpinAngle(HomeAnimationTime));
                DrawAircraft(plane, AircraftEntryColor, shadow: true, design: 0);
            }
            finally { GUI.matrix = matrix; }
        }
        var caption = PressedButtonArt(target, tooltip, new Rect(317, 280, 72, 23));
        PaintArt(caption, "pill");
        ArtText(caption, "Aircraft", 16, Cocoa);
        if (AudioButton(target, tooltip))
        {
            GUI.FocusControl(null);
            OpenAircraftGallery();
        }
    }
}
