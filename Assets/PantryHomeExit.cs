using UnityEngine;

public sealed partial class PantryGameplay
{
    private bool homeExitOpen;
    private float homeExitOpenedAt;

    private void RequestReturnHome()
    {
        if (atHome || !HomeUnlocked || homeExitOpen) return;
        if (HeartsUnlocked && attemptActive && !attemptCharged && !levelCleared && !lost &&
            unlimitedHeartsUntil <= HeartClock && hearts > 0)
        {
            homeExitOpen = true;
            homeExitOpenedAt = Time.unscaledTime;
            return;
        }
        ReturnHome();
    }

    private void CancelHomeExit()
    {
        if (!homeExitOpen) return;
        homeExitOpen = false;
        ShiftWorkerTimers(homeExitOpenedAt, 1f, Time.unscaledTime - homeExitOpenedAt);
    }

    private void ConfirmHomeExit()
    {
        if (!homeExitOpen) return;
        CancelHomeExit();
        ReturnHome(); // ChargeAttempt already prevents charging the same attempt twice.
    }

    private void DrawHomeExit()
    {
        DimScreen();
        var panel = new Rect(39, 174, 322, 362);
        DrawRaisedPopup(panel, "Leave Level?", 28);
        if (PopupCloseButton(panel, "Keep playing"))
        {
            CancelHomeExit();
            return;
        }
        PaintArt(new Rect(151, 230, 98, 96), "HomeExit/brokenHeart", scaleMode: ScaleMode.ScaleToFit);
        ArtText(new Rect(66, 332, 268, 42), "You will lose 1 heart!", 23, Cocoa);
        ArtText(new Rect(66, 375, 268, 30), "Are you sure you want to leave?", 16, Cocoa);
        if (ArtButton(new Rect(65, 435, 132, 54), "green", "Keep playing", "Continue", 21))
        {
            CancelHomeExit();
            return;
        }
        if (ArtButton(new Rect(207, 435, 128, 54), "orange", "Leave level and lose one heart", "Home", 21))
            ConfirmHomeExit();
    }
}
