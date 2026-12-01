using UnityEngine;

public sealed partial class PantryGameplay
{
    private bool tutorialOpen;
    private float tutorialOpenedAt;
    private string tutorialTitle;
    private string tutorialMessage;
    private Lesson tutorialPreview;
    private string TutorialKey => "Pantry.Tutorial." + level;

    private void PrepareTutorial()
    {
        tutorialOpen = false;
        tutorialPreview = Lesson.None;
        if (practice || part != 0 || PlayerPrefs.GetInt(TutorialKey, 0) != 0)
            return;

        switch (level)
        {
            case 1:
                tutorialTitle = "Start the hunt";
                tutorialMessage = "Tap a plane at the front. It fires its numbered shots at matching reachable pixels.";
                break;
            case 8:
                tutorialTitle = "Hidden block";
                tutorialMessage = "A plane marked ? hides its color and ammo until it reaches the front of its column.";
                break;
            case 21:
                tutorialTitle = "Hidden pixel";
                tutorialMessage = "A ? on the picture hides its color. Clear a path to reveal it, then use the matching plane.";
                break;
            case 14:
                tutorialTitle = "Linked blocks";
                tutorialMessage = "Linked blocks move into the tray together. Leave two tray slots free before selecting either one.";
                break;
            case 32:
                tutorialTitle = "Key and lock";
                tutorialMessage = "Shoot a key to reduce the matching lock counter. Match the colored marker on the key and lock.";
                tutorialPreview = Lesson.KeyLock;
                break;
            case 56:
            case 181:
                tutorialTitle = "Wood and hammer";
                tutorialMessage = "Tap hammers at the front of the columns. Each hit reduces the wood counter; break it to reach the pixels underneath.";
                tutorialPreview = Lesson.Wood;
                break;
            case 71:
                tutorialTitle = "Big pixel";
                tutorialMessage = "A big pixel has multiple hit points. Keep firing matching shots until it breaks.";
                tutorialPreview = Lesson.BigPixel;
                break;
            case 86:
                tutorialTitle = "Pipe";
                tutorialMessage = "Planes inside a pipe emerge one at a time. Take the front plane to reveal the next one.";
                tutorialPreview = Lesson.Pipe;
                break;
            case 127:
                tutorialTitle = "Frozen block";
                tutorialMessage = "Select other planes to reduce the ice counter. A linked pair counts as one selection.";
                tutorialPreview = Lesson.FrozenBox;
                break;
            case 152:
                tutorialTitle = "Switch block";
                tutorialMessage = "Selecting other blocks toggles the switch. Pick the marked block when it is open.";
                tutorialPreview = Lesson.SwitchBox;
                break;
            case 91:
            case 175:
                tutorialTitle = "Swap blocks";
                tutorialMessage = "The two marked planes swap places after you select another plane. Selecting one ends its pair.";
                tutorialPreview = Lesson.SwapBoxes;
                break;
            case 205:
                tutorialTitle = "Clamp";
                tutorialMessage = "When the clamp reaches the front, tap it to open the locked tray slot.";
                break;
            case 103:
            case 211:
                tutorialTitle = "Pixel cave";
                tutorialMessage = "Clear the white-bordered pixels beside the cave. Its counter shows border targets left / pixels stored. At zero, the cave opens; matching planes keep firing at the released pixels.";
                tutorialPreview = Lesson.Cave;
                break;
            case 151:
            case 241:
                tutorialTitle = "Curse";
                tutorialMessage = "A curse plane blocks neighboring planes in the same row. Select it to release them.";
                tutorialPreview = Lesson.CurseBox;
                break;
            case 271:
            case 295:
                tutorialTitle = "Merge three planes";
                tutorialMessage = "Bring three same-color planes with the same M number to column heads. Tap any one to merge their ammo into one plane. Only one free tray slot is needed; Cherry Pick cannot skip this requirement.";
                tutorialPreview = Lesson.MatchThree;
                break;
            case 451:
                tutorialTitle = "Auto block";
                tutorialMessage = "An auto block enters the tray as soon as it reaches the front and a slot is free.";
                tutorialPreview = Lesson.AutoBox;
                break;
            case 551:
                tutorialTitle = "Water";
                tutorialMessage = "Water changes which parts of the picture can be reached. Open another path to continue.";
                tutorialPreview = Lesson.Lake;
                break;
            case 751:
                tutorialTitle = "Wrapped block";
                tutorialMessage = "Collect the knife to remove the wrap and free the block.";
                tutorialPreview = Lesson.WrappedBox;
                break;
            case 902:
                tutorialTitle = "Vines";
                tutorialMessage = "Free the vine to expose the covered pixel.";
                tutorialPreview = Lesson.Vines;
                break;
            case 22:
            case 25:
            case 26:
            case 31:
                tutorialTitle = "Hidden colors";
                tutorialMessage = "The picture and the block queue both contain hidden colors. Clear a path to reveal pixels. Blocks reveal their color when they reach the front.";
                break;
            case 360:
                tutorialTitle = "Spider";
                tutorialMessage = "Use the bow plane to target the spider. Its number shows how much damage it needs.";
                break;
            case 651:
                tutorialTitle = "Ice";
                tutorialMessage = "Use the fire plane to clear ice. Keep a tray slot open for the plane you need.";
                break;
            default:
                return;
        }

        tutorialOpen = true;
        tutorialOpenedAt = Time.unscaledTime;
    }

    private void DrawTutorial()
    {
        Fill(ingameSafeBounds, new Color(0, 0, 0, 0.72f));
        Fill(new Rect(38, 250, 324, 226), Paper);
        GUI.Label(new Rect(56, 264, 288, 44), tutorialTitle, titleStyle);
        GUI.Label(new Rect(58, 320, 280, 87), tutorialMessage, statusStyle);
        var hasPreview = tutorialPreview != Lesson.None && System.Array.IndexOf(parts, tutorialPreview) > 0;
        if (hasPreview && ResultButton(new Rect(58, 416, 135, 40), "Try mechanic"))
        {
            CloseTutorial();
            part = System.Array.IndexOf(parts, tutorialPreview);
            Restart();
            return;
        }
        if (!ResultButton(new Rect(hasPreview ? 207 : 58, 416, hasPreview ? 135 : 280, 40), "Continue"))
            return;
        CloseTutorial();
    }

    private void CloseTutorial()
    {
        tutorialOpen = false;
        ShiftWorkerTimers(tutorialOpenedAt, 1f, Time.unscaledTime - tutorialOpenedAt);
        PlayerPrefs.SetInt(TutorialKey, 1);
        PlayerPrefs.Save();
    }
}
