using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Vector2 NestPosition = new Vector2(200, 435);
    private GUIStyle levelBadgeStyle;
    private bool settingsOpen;
    private float settingsOpenedAt;

    private static void DrawNest()
    {
        if (Event.current.type != EventType.Repaint)
            return;
        for (var row = -12; row <= 12; row++)
        {
            var halfWidth = Mathf.Floor(22f * Mathf.Sqrt(1f - row * row / 169f));
            Fill(new Rect(NestPosition.x - halfWidth, NestPosition.y + row, 2 * halfWidth, 1),
                row > 6 ? Toast : BoardRim);
        }
        for (var row = -9; row <= 8; row++)
        {
            var halfWidth = Mathf.Floor(18f * Mathf.Sqrt(1f - row * row / 100f));
            var soil = Color.Lerp(Ink, BoardRim, (row + 9) / 34f);
            Fill(new Rect(NestPosition.x - halfWidth, NestPosition.y + row, 2 * halfWidth, 1), soil);
        }
    }

    private void OpenSettings()
    {
        settingsOpen = true;
        settingsOpenedAt = Time.unscaledTime;
    }

    private void CloseSettings()
    {
        if (!settingsOpen)
            return;
        settingsOpen = false;
        ShiftWorkerTimers(settingsOpenedAt, 1f, Time.unscaledTime - settingsOpenedAt);
    }

    private void DrawSettings()
    {
        Fill(new Rect(0, 0, 400, 744), new Color(0, 0, 0, 0.65f));
        Fill(new Rect(40, 248, 320, 248), Paper);
        GUI.Label(new Rect(60, 261, 238, 45), "Settings", titleStyle);
        if (ResultButton(new Rect(60, 317, 280, 37), "Resume"))
            CloseSettings();
        if (ResultButton(new Rect(60, 365, 134, 37), "Home"))
        {
            CloseSettings();
            ReturnHome();
        }
        if (ResultButton(new Rect(206, 365, 134, 37), "Replay"))
        {
            CloseSettings();
            Restart();
        }
        if (lost && reviewingLoss && ResultButton(new Rect(60, 461, 280, 27), "Results"))
        {
            reviewingLoss = false;
            CloseSettings();
        }
        if (ads != null && ads.NeedsPrivacyOptions &&
            ResultButton(new Rect(60, 415, 280, 37), "Ad privacy"))
            ads.ShowPrivacyOptions();
    }
}
