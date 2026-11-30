using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Color Toast = new Color32(242, 216, 170, 255);
    private static readonly Color BoardRim = new Color32(104, 66, 68, 255);
    private static readonly Color Plum = new Color32(94, 54, 96, 255);

    private static readonly string[] TartArt =
    {
        "..............",
        "......gg......",
        ".....ggrr.....",
        "...srrrrrrs...",
        "..srrrrprrrs..",
        ".syrprrrprrys.",
        ".srpprrrryrrs.",
        "syrpryprrrryys",
        "srrrrrrprrrrrs",
        "ossyryrrrryso.",
        ".ossssssssso..",
        "..ooooooooo...",
        "...ooooooo...."
    };

    private bool atHome;
    private float homeOpenedAt;
    private bool homePractice;

    private void ReturnHome()
    {
        if (atHome)
            return;
        atHome = true;
        homeOpenedAt = Time.unscaledTime;
        homePractice = practice;
        levelEntry = level.ToString();
    }

    private void ResumeFromHome()
    {
        if (homePractice != practice)
        {
            practice = homePractice;
            OpenSavedLevel();
        }
        else if (levelCleared)
            AdvanceLevel();
        else
            ShiftWorkerTimers(homeOpenedAt, 1f, Time.unscaledTime - homeOpenedAt);
        atHome = false;
    }

    private void DrawHome()
    {
        Fill(new Rect(0, 0, 400, 744), Paper);
        Fill(new Rect(0, 0, 400, 430), Toast);
        Fill(new Rect(0, 0, 400, 8), Ink);
        GUI.Label(new Rect(28, 32, 344, 52), "Pixel Pantry", titleStyle);
        DrawGold(new Rect(276, 92, 100, 28));
        GUI.Label(new Rect(30, 87, 335, 24), "Send ants. Clear the pixel feast.", leftStyle);

        Fill(new Rect(64, 133, 280, 262), BoardRim);
        Fill(new Rect(56, 124, 280, 262), Ink);
        Fill(new Rect(64, 132, 264, 246), Soil);
        DrawHomeTart();
        DrawAnt(137, 333, Palette[0], 1.8f);
        DrawAnt(224, 340, Palette[7], 1.8f);
        DrawAnt(270, 314, Palette[2], 1.8f);

        var selectedLevel = homePractice == practice ? level : SavedLevel(homePractice);
        if (homePractice == practice && levelCleared && !IsMechanicPreview && level < LevelLimit)
            selectedLevel++;
        GUI.Label(new Rect(24, 443, 352, 30), homePractice ? "Practice" : "Campaign", leftStyle);
        if (HomeButton(new Rect(24, 479, 352, 58), "Play  /  Level " + selectedLevel, Plum))
            ResumeFromHome();

        if (HomeButton(new Rect(24, 552, 172, 38), "Campaign", homePractice ? BoardRim : Plum))
            SelectHomeMode(false);
        if (HomeButton(new Rect(204, 552, 172, 38), "Practice", homePractice ? Plum : BoardRim))
            SelectHomeMode(true);

        GUI.Label(new Rect(26, 608, 108, 38), "Choose level", leftStyle);
        levelEntry = GUI.TextField(new Rect(137, 610, 93, 33), levelEntry, 4);
        if (HomeButton(new Rect(242, 610, 134, 33), "Go", Ink) &&
            int.TryParse(levelEntry, out var requested) && requested >= 1 &&
            requested <= (homePractice ? PantryLevelCatalog.PracticeCount : PantryLevelCatalog.CampaignCount))
        {
            practice = homePractice;
            OpenLevel(requested);
            atHome = false;
        }
        if (ads != null && ads.NeedsPrivacyOptions &&
            HomeButton(new Rect(24, 680, 133, 33), "Ad privacy", Ink))
            ads.ShowPrivacyOptions();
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
        levelEntry = (practice == usePractice ? level : SavedLevel(usePractice)).ToString();
        GUI.FocusControl(null);
    }

    private bool HomeButton(Rect bounds, string label, Color background)
    {
        Fill(bounds, background);
        return GUI.Button(bounds, label, buttonStyle);
    }

    private static void DrawHomeTart()
    {
        const int tile = 14;
        for (var y = 0; y < TartArt.Length; y++)
        {
            for (var x = 0; x < TartArt[y].Length; x++)
            {
                var pixel = TartArt[y][x];
                if (pixel == '.')
                    continue;
                var color = pixel == 'r' ? Palette[3] : pixel == 'p' ? Palette[2] :
                    pixel == 'y' ? Palette[1] : pixel == 'g' ? Palette[5] :
                    pixel == 's' ? Palette[4] : Palette[7];
                var rect = new Rect(98 + x * tile, 146 + y * tile, tile, tile);
                Fill(rect, color);
            }
        }
    }
}
