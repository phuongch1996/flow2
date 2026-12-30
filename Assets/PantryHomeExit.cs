using UnityEngine;

public sealed partial class PantryGameplay
{
    private enum AttemptExitAction { None, Home, Replay }
    private AttemptExitAction pendingAttemptExit;
    private float attemptExitOpenedAt;
    private bool playerDispatchedBlock;
    private bool AttemptExitOpen => pendingAttemptExit != AttemptExitAction.None;
    private bool ExitCostsHeart(AttemptExitAction action) =>
        WouldSpendHeart && (action == AttemptExitAction.Replay || playerDispatchedBlock || lost);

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
        if (StreakAtRisk || (ExitCostsHeart(action) && !lost))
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

        AbandonAttempt(replay: true);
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
        var heart = ExitCostsHeart(pendingAttemptExit);
        var streak = StreakAtRisk;
        if (heart)
            PaintArt(new Rect(streak ? 108 : 151, 230, 98, 96), "HomeExit/brokenHeart", scaleMode: ScaleMode.ScaleToFit);
        if (streak)
            PaintArt(new Rect(heart ? 200 : 151, 230, 98, 96), "streakChest", scaleMode: ScaleMode.ScaleToFit, shadow: true);
        if (streak)
        {
            ArtText(new Rect(52, 322, 296, 32), $"Lose your {WinStreak}-win streak?", 21, new Color32(176, 38, 30, 255));
            ArtText(new Rect(50, 354, 300, 26), StreakLossMessage(), 16, Cocoa);
            ArtText(new Rect(47, 384, 306, 26), heart ? "You'll also lose 1 heart." : "You keep your hearts.", 17, Cocoa);
        }
        else
        {
            ArtText(new Rect(66, 332, 268, 42), "You will lose 1 heart!", 23, Cocoa);
            var message = replay && hearts == 1 ? "You'll need a refill to play again." :
                replay ? "Are you sure you want to replay?" : "Are you sure you want to leave?";
            ArtText(new Rect(66, 375, 268, 30), message, 16, Cocoa);
        }
        if (ArtButton(new Rect(65, 435, 132, 54), "green", "Cancel exit", lost ? "Cancel" : "Continue", 21))
        {
            CancelAttemptExit();
            return;
        }
        if (ArtButton(new Rect(207, 435, 128, 54), "orange",
                replay ? "Replay level" : "Leave level", replay ? "Replay" : "Home", 21, fitLabel: false))
            ConfirmAttemptExit();
    }
}
