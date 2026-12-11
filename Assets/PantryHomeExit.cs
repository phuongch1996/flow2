using UnityEngine;

public sealed partial class PantryGameplay
{
    private enum AttemptExitAction { None, Home, Replay }
    private AttemptExitAction pendingAttemptExit;
    private float attemptExitOpenedAt;
    private bool AttemptExitOpen => pendingAttemptExit != AttemptExitAction.None;

    private void RequestReturnHome()
    {
        if (HomeUnlocked)
            RequestAttemptExit(AttemptExitAction.Home);
    }

    private void RequestReplay() => RequestAttemptExit(AttemptExitAction.Replay);

    private void RequestAttemptExit(AttemptExitAction action)
    {
        if (atHome || AttemptExitOpen)
            return;
        if (HeartsUnlocked && attemptActive && !attemptCharged && !levelCleared && !lost &&
            unlimitedHeartsUntil <= HeartClock && hearts > 0)
        {
            pendingAttemptExit = action;
            attemptExitOpenedAt = Time.unscaledTime;
            return;
        }
        PerformAttemptExit(action);
    }

    private void CancelAttemptExit()
    {
        if (!AttemptExitOpen) return;
        pendingAttemptExit = AttemptExitAction.None;
        ShiftWorkerTimers(attemptExitOpenedAt, 1f, Time.unscaledTime - attemptExitOpenedAt);
    }

    private void ConfirmAttemptExit()
    {
        if (!AttemptExitOpen) return;
        var action = pendingAttemptExit;
        CancelAttemptExit();
        PerformAttemptExit(action);
    }

    private void PerformAttemptExit(AttemptExitAction action)
    {
        if (action == AttemptExitAction.Home)
        {
            ReturnHome();
            return;
        }

        ChargeAttempt();
        if (RequireHeart())
            Restart();
        else if (HomeUnlocked)
            ReturnHome();
        else
        {
            waitingForEntryHeart = true;
            restartAfterEntryHeart = true;
        }
    }

    private void DrawAttemptExit()
    {
        DimScreen();
        var replay = pendingAttemptExit == AttemptExitAction.Replay;
        var panel = new Rect(39, 174, 322, 362);
        DrawRaisedPopup(panel, replay ? "Replay Level?" : "Leave Level?", 28);
        if (PopupCloseButton(panel, "Keep playing"))
        {
            CancelAttemptExit();
            return;
        }
        PaintArt(new Rect(151, 230, 98, 96), "HomeExit/brokenHeart", scaleMode: ScaleMode.ScaleToFit);
        ArtText(new Rect(66, 332, 268, 42), "You will lose 1 heart!", 23, Cocoa);
        var message = replay && hearts == 1 ? "You'll need a refill to play again." :
            replay ? "Are you sure you want to replay?" : "Are you sure you want to leave?";
        ArtText(new Rect(66, 375, 268, 30), message, 16, Cocoa);
        if (ArtButton(new Rect(65, 435, 132, 54), "green", "Keep playing", "Continue", 21))
        {
            CancelAttemptExit();
            return;
        }
        if (ArtButton(new Rect(207, 435, 128, 54), "orange",
                replay ? "Replay level and lose one heart" : "Leave level and lose one heart", replay ? "Replay" : "Home", 21))
            ConfirmAttemptExit();
    }
}
