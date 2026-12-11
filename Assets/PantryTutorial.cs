using UnityEngine;

public sealed partial class PantryGameplay
{
    private GUIStyle tutorialBodyStyle;
    private bool tutorialOpen;
    private bool FirstFlightTutorialActive => tutorialOpen && !practice && part == 0 && level == 1;
    private float tutorialOpenedAt;
    private string tutorialTitle;
    private string tutorialMessage;
    private Lesson tutorialPreview;
    private string TutorialKey => "Pantry.Tutorial." + level +
        (level == 241 ? ".IceCover" : level == 902 ? ".Vines" : "");

    private void PrepareTutorial()
    {
        tutorialOpen = false;
        tutorialPreview = Lesson.None;
        if (practice || part != 0 || PlayerPrefs.GetInt(TutorialKey, 0) != 0)
            return;

        switch (level)
        {
            case 1:
                tutorialTitle = "First orbit";
                tutorialMessage = "Only planes in the front row can be tapped. Tap one to launch it and shoot matching pixels.";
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
                tutorialPreview = Lesson.Clamp;
                break;
            case 103:
            case 211:
                tutorialTitle = "Pixel cave";
                tutorialMessage = "Clear the white-bordered pixels beside the cave. Its counter shows border targets left / pixels stored. At zero, the cave opens; matching planes keep firing at the released pixels.";
                tutorialPreview = Lesson.Cave;
                break;
            case 44:
            case 241:
                tutorialTitle = "Ice cover";
                tutorialMessage = "The ice number shows layers left. Fully clear cyan-bordered pixels to remove layers. At zero, shoot the pixels underneath. Fire planes and boosters cannot hit covered pixels. No extra ammo is needed.";
                tutorialPreview = Lesson.IceCover;
                break;
            case 151:
                tutorialTitle = "Curse";
                tutorialMessage = "A curse plane blocks neighboring planes in the same row. Select it to release them.";
                tutorialPreview = Lesson.CurseBox;
                break;
            case 271:
            case 295:
                tutorialTitle = "Merge three planes";
                tutorialMessage = $"Bring three same-color planes with the same M number to column heads. Tap any one to merge their ammo into one plane. Only one free tray slot is needed; {BoosterName(Booster.CherryPick)} cannot skip this requirement.";
                tutorialPreview = Lesson.MatchThree;
                break;
            case 341:
            case 451:
                tutorialTitle = "AUTO plane";
                tutorialMessage = "An AUTO plane launches from any column head when a tray slot is free. It waits if the tray is full. Each launch counts as one selection for ice, switches and swap pairs.";
                tutorialPreview = Lesson.AutoBox;
                break;
            case 381:
            case 551:
                tutorialTitle = "Lake";
                tutorialMessage = $"Water blocks access but takes no shots. Clear a neighboring pixel on dry land to reach the pixel behind the lake. {BoosterName(Booster.Gun)} and {BoosterName(Booster.Ufo)} can clear pixels, but water stays.";
                tutorialPreview = Lesson.Lake;
                break;
            case 501:
                tutorialTitle = "Hidden key";
                tutorialMessage = $"The ? hides a key and its color. Clear a path to reveal it, then shoot the key pixel to reduce the lock with the matching marker. Revealing it alone does not unlock the plane. {BoosterName(Booster.Gun)} and {BoosterName(Booster.Ufo)} can collect it too.";
                tutorialPreview = Lesson.HiddenKey;
                break;
            case 461:
            case 751:
                tutorialTitle = "Wrapped plane";
                tutorialMessage = $"Wrapped planes cannot launch, even with {BoosterName(Booster.CherryPick)}. Shoot the colored knife pixel to cut every wrap. The planes then follow normal column and tray rules. Keys and hammers do not cut wraps.";
                if (level == 751)
                    tutorialMessage = $"Shoot the knife to cut wraps. A ? may hide a key: clear its path, then shoot it to open the matching lock. Keys do not cut wraps, and {BoosterName(Booster.CherryPick)} cannot bypass either block.";
                tutorialPreview = Lesson.WrappedBox;
                break;
            case 902:
                tutorialTitle = "Vines";
                tutorialMessage = "Shoot the pixels at the vine root first. Then hit each exposed section until its counter reaches zero to uncover the next section.";
                tutorialPreview = Lesson.Vines;
                break;
            case 1051:
                tutorialTitle = "Pixel worm";
                tutorialMessage = "Use a matching plane to hit any exposed part of the worm. All segments share the number shown at its head. Clear that HP to remove the entire worm.";
                tutorialPreview = Lesson.Worm;
                break;
            case 1202:
                tutorialTitle = "Super Cave";
                tutorialMessage = "Clear pixels to lower the lock. When it reaches zero, the cave releases the colors shown below the lock in order.";
                tutorialPreview = Lesson.SuperCave;
                break;
            case 1402:
                tutorialTitle = "Pixel crate";
                tutorialMessage = "Use planes that match the crate color. When its counter reaches zero, the crate breaks and reveals the pixels underneath.";
                tutorialPreview = Lesson.PixelCrate;
                break;
            case 1702:
                tutorialTitle = "Aircraft collector";
                tutorialMessage = "Launch one plane for each color shown on the collector. The planes keep their ammo. When all slots are filled, the covered pixels appear.";
                tutorialPreview = Lesson.BoxCollector;
                break;
            case 741:
                tutorialTitle = "Pixel armor";
                tutorialMessage = "Each color has one extra shot that can break either steel shield. Once a shield breaks, only a matching plane can clear the pixel underneath.";
                tutorialPreview = Lesson.PixelArmor;
                break;
            case 781:
                tutorialTitle = "Column conveyor";
                tutorialMessage = "Launch a plane to move the belt. A plane on the belt slides one slot in the arrow direction when the next slot is clear.";
                tutorialPreview = Lesson.Conveyor;
                break;
            case 821:
                tutorialTitle = "Color gate";
                tutorialMessage = "Shoot every switch with the gate's number. When its counter reaches zero, the gate opens and the pixels behind it can be shot.";
                tutorialPreview = Lesson.ColorGate;
                break;
            case 861:
                tutorialTitle = "Pixel bomb";
                tutorialMessage = "Shoot a bomb with a matching plane. It clears nearby pixels and sets off any neighboring bombs. Each cleared pixel uses ammo of its own color.";
                tutorialPreview = Lesson.PixelBomb;
                break;
            case 901:
                tutorialTitle = "Paired pixels";
                tutorialMessage = "Shoot either pixel in a numbered pair. Both break at once, using one shot of each pixel's color.";
                tutorialPreview = Lesson.SymmetricPixel;
                break;
            case 941:
                tutorialTitle = "Piercing plane";
                tutorialMessage = "The marked plane can shoot a matching pixel through one ordinary pixel in a straight line. The front pixel stays intact.";
                tutorialPreview = Lesson.Piercing;
                break;
            case 981:
                tutorialTitle = "Fortress core";
                tutorialMessage = "Destroy all gold-bordered guards to unlock the fortress. Then hit its exposed core with planes of the matching color and clear the remaining pixels.";
                tutorialPreview = Lesson.FortressCore;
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
            case 421:
            case 651:
                tutorialTitle = "Fire plane and ice wall";
                tutorialMessage = $"Only fire planes shoot the blue ice walls. Each shot removes one HP. Break a wall segment to open a route to the colored pixels behind it. {BoosterName(Booster.Gun)} and {BoosterName(Booster.Ufo)} can also clear ice using fire ammo.";
                tutorialPreview = Lesson.FireAnts;
                break;
            default:
                return;
        }

        tutorialOpen = true;
        tutorialOpenedAt = Time.unscaledTime;
    }

    private void DrawTutorial()
    {
        if (FirstFlightTutorialActive)
        {
            DrawFirstFlightTutorial();
            return;
        }
        DimScreen();
        var panel = new Rect(38, 244, 324, 238);
        DrawPopupSurface(panel);
        DrawPopupTitle(panel, tutorialTitle, 23);
        if (PopupCloseButton(panel, "Close tutorial"))
        {
            CloseTutorial();
            return;
        }
        if (tutorialBodyStyle == null)
        {
            tutorialBodyStyle = MakeStyle(16, Cocoa, TextAnchor.MiddleLeft);
            tutorialBodyStyle.wordWrap = true;
        }
        GUI.Label(new Rect(58, 308, 284, 98), tutorialMessage, tutorialBodyStyle);
        var hasPreview = tutorialPreview != Lesson.None && System.Array.IndexOf(parts, tutorialPreview) > 0;
        if (hasPreview && ArtButton(new Rect(58, 416, 135, 44), "orange", "Try mechanic", "Try mechanic"))
        {
            CloseTutorial();
            part = System.Array.IndexOf(parts, tutorialPreview);
            Restart();
            return;
        }
        if (!ArtButton(new Rect(hasPreview ? 207 : 58, 416, hasPreview ? 135 : 280, 44), "green", "Continue", "Continue"))
            return;
        CloseTutorial();
    }

    private void CompleteFirstFlightTutorial()
    {
        if (!FirstFlightTutorialActive)
            return;
        tutorialOpen = false;
        // Resume existing timers before creating the first aircraft trip.
        ShiftWorkerTimers(tutorialOpenedAt, 1f, Time.unscaledTime - tutorialOpenedAt);
        PlayerPrefs.SetInt(TutorialKey, 1);
        PlayerPrefs.Save();
    }

    private void DrawFirstFlightTutorial()
    {
        var area = PendingLaneArea(out var rowHeight);
        var minX = float.PositiveInfinity;
        var maxX = float.NegativeInfinity;
        for (var lane = 0; lane < pending.Length; lane++)
        {
            if (pending[lane].Count == 0) continue;
            var target = PendingAircraftBounds(lane, 0, rowHeight);
            minX = Mathf.Min(minX, area.x + target.xMin);
            maxX = Mathf.Max(maxX, area.x + target.xMax);
        }
        if (float.IsPositiveInfinity(minX))
            return;
        var focus = Rect.MinMaxRect(minX - 5, area.y - 5, maxX + 5, area.y + rowHeight + 5);
        var shade = new Color(0, 0, 0, .7f);
        Fill(Rect.MinMaxRect(screenBounds.xMin, screenBounds.yMin, screenBounds.xMax, focus.yMin), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, focus.yMax, screenBounds.xMax, screenBounds.yMax), shade);
        Fill(Rect.MinMaxRect(screenBounds.xMin, focus.yMin, focus.xMin, focus.yMax), shade);
        Fill(Rect.MinMaxRect(focus.xMax, focus.yMin, screenBounds.xMax, focus.yMax), shade);
        var bubble = new Rect(29, focus.y - 105, 342, 82);
        PaintPopupLayer(bubble, Color.white, 12f);
        ArtText(new Rect(bubble.x + 8, bubble.y + 8, bubble.width - 16, bubble.height - 16),
            "Only planes in the front row\ncan be tapped. Tap one now!", 21, Cocoa);
        if (Event.current.type == EventType.Repaint)
        {
            var tip = focus.y - 12 + Mathf.Sin(Time.unscaledTime * 5f) * 3f;
            PaintPopupLayer(new Rect(focus.center.x - 4, tip - 18, 8, 13), Color.white, 2f);
            for (var row = 0; row < 8; row++)
                PaintPopupLayer(new Rect(focus.center.x - 8 + row, tip - 8 + row, 16 - row * 2, 2), Color.white, 1f);
        }
        var previousEnabled = GUI.enabled;
        for (var lane = 0; lane < pending.Length; lane++)
        {
            if (pending[lane].Count == 0) continue;
            var target = PendingAircraftBounds(lane, 0, rowHeight);
            target.position += area.position;
            var tooltip = "Launch front-row plane " + lane;
            GUI.enabled = previousEnabled && CanSendBlock(lane, 0);
            var bounds = PressedButtonArt(target, tooltip, target);
            var width = Mathf.Min(60f, bounds.width + 4f);
            var block = pending[lane][0];
            DrawPendingAircraft(new Rect(bounds.center.x - width * .5f, bounds.y, width, bounds.height), block, lane, 0);
            var spriteHeight = Mathf.Min(width, bounds.height);
            ArtText(new Rect(bounds.center.x - 15, bounds.center.y + spriteHeight * .135f - 7, 30, 14),
                block.Remaining.ToString(), Mathf.Clamp(Mathf.RoundToInt(spriteHeight * .28f), 9, 14), Paper, Ink);
            if (AudioButton(target, tooltip))
            {
                SendBlock(lane, 0);
                break;
            }
        }
        GUI.enabled = previousEnabled;
    }

    private void CloseTutorial()
    {
        if (FirstFlightTutorialActive)
            return;
        tutorialOpen = false;
        ShiftWorkerTimers(tutorialOpenedAt, 1f, Time.unscaledTime - tutorialOpenedAt);
        PlayerPrefs.SetInt(TutorialKey, 1);
        PlayerPrefs.Save();
    }
}
