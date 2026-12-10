using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private enum Lesson
    {
        None, HiddenBox, FrozenBox, KeyLock, WrappedBox, LinkedBoxes, SwapBoxes,
        SwitchBox, CurseBox, MatchThree, AutoBox, ArcherAnts, FireAnts, Cave,
        HiddenPixel, BigPixel, Wood, Vines, Lake, Pipe, HiddenKey, IceCover, Worm, SuperCave, PixelCrate, BoxCollector,
        PixelArmor, Conveyor, ColorGate, PixelBomb, SymmetricPixel, Piercing, FortressCore, Clamp
    }

    private enum BlockRule
    {
        Normal, Hidden, Frozen, Locked, Wrapped, Linked, Swap, Switch, Curse,
        Cursed, Merge, Auto, Archer, Fire, Rescue, Pipe, Clamp, Hammer, Piercing
    }

    private enum PixelRule
    {
        Normal, Key, Knife, Spider, Ice, Cave, Hidden, Big, Wood, Hammer, Lake, HiddenKey, Worm, Crate, Armor, Bomb,
        Symmetric, FortressCore
    }

    private static readonly string[] LessonTitles =
    {
        "", "HIDDEN BOX", "FROZEN BOX", "KEY AND LOCK", "WRAPPED PLANE", "LINKED BOXES",
        "SWAP BOXES", "SWITCH BOX", "CURSED BOXES", "MERGE THREE PLANES", "AUTO PLANE",
        "ARCHER ANTS", "FIRE PLANE AND ICE WALL", "PIXEL CAVE", "HIDDEN PIXEL", "BIG PIXEL",
        "WOOD AND HAMMER", "VINES", "LAKE", "PIPE", "HIDDEN KEY", "ICE COVER", "PIXEL WORM", "SUPER CAVE", "PIXEL CRATE",
        "AIRCRAFT COLLECTOR", "PIXEL ARMOR", "COLUMN CONVEYOR", "COLOR GATE", "PIXEL BOMB", "PAIRED PIXELS", "PIERCING PLANE",
        "FORTRESS CORE", "TRAY CLAMP"
    };

    private static readonly string[] LessonHints =
    {
        "", "The ? box reveals its color at the front.",
        "Send two other boxes to thaw the ice.",
        "Collect the gold key to unlock its box.",
        "Shoot the colored knife pixel to remove every aircraft wrap. Keys and hammers do not cut wraps.",
        "Linked boxes need two free bays.",
        "Send another box to swap the two arrows.",
        "Send another box to toggle OPEN / SHUT.",
        "Send the skull box to lift both curses.",
        "Bring all three matching M-marked planes to column heads. Tap one to combine their ammo into one tray slot.",
        "An AUTO plane launches from any column head when a tray slot is free. Each launch counts as one selection.",
        "Bow boxes can defeat the spider.",
        "Only fire planes shoot ice walls. Each shot removes one HP; break a wall segment to reach pixels behind it.",
        "Clear the white-bordered pixels to open the cave and release its pixels.",
        "Clear a path to reveal the ? pixel.",
        "The large pixel takes ten bites.",
        "Collect the hammer to break the wood.",
        "Shoot the vine root, then clear each section to expose the covered pixels.",
        "Water blocks access and cannot be shot. Clear neighboring pixels to open a dry route behind it.",
        "Send the front box to release the pipe box.",
        "Clear a path to reveal the ? key pixel. Shoot it to open the lock with the matching marker.",
        "Clear cyan-bordered pixels beside the ice. Each cleared border removes one layer; at zero, shoot the pixels underneath.",
        "Use a matching plane to shoot any exposed segment. The worm shares one HP counter and disappears when it reaches zero.",
        "Clear pixels to lower the lock. Once it reaches zero, the Super Cave releases its color groups one at a time.",
        "Shoot the crate with a plane of its color. Break it to reveal the pixels underneath.",
        "Launch one plane for each color slot. Fill every slot to uncover the pixels beneath the collector.",
        "Each color has one shot for either steel shield. Once the shield breaks, shoot the exposed pixel with its own color.",
        "Launch a plane to move the belt. Planes on the belt advance one slot in the arrow direction if that slot is clear.",
        "Shoot the numbered switches to open their matching gate. Then clear the pixels behind it.",
        "Shoot a matching bomb to clear nearby pixels. The blast uses the same ammo as shooting those pixels.",
        "Break either numbered pixel to clear both with the same number. Each pixel uses ammo of its own color.",
        "Launch the piercing plane to hit a matching pixel behind one ordinary pixel. The front pixel stays in place.",
        "Destroy the gold-bordered guards to expose the core. Then use its matching color and clear the rest of the board.",
        "Tap the clamp at the front of its column to open one tray slot."
    };

    private Lesson lesson;
    private PixelRule[] pixelRules;
    private int[] pixelHp;
    private int bigPixel = Empty;
    private int[] pixelOwners;
    private int[] bigWidths;
    private int[] bigHeights;
    private bool lessonUnlocked;
    private int frozenPicks;
    private string LessonTitle => LessonTitles[(int)lesson];
    private string LessonHint => LessonHints[(int)lesson];

    private void InitializeLesson()
    {
        lessonUnlocked = false;
        frozenPicks = 0;
        bigPixel = Empty;
        pixelOwners = null;
        bigWidths = null;
        bigHeights = null;
        pixelRules = new PixelRule[board.Length];
        pixelHp = new int[board.Length];
        for (var cell = 0; cell < board.Length; cell++)
            pixelHp[cell] = board[cell] == Empty ? 0 : 1;

        if (lesson == Lesson.None)
            return;
        var cellZero = PantryLevelCatalog.LessonCenter(0);
        var cellOne = PantryLevelCatalog.LessonCenter(1);
        switch (lesson)
        {
            case Lesson.HiddenBox:
                MarkBlock(0, 1, BlockRule.Hidden);
                break;
            case Lesson.FrozenBox:
                MarkBlock(0, 0, BlockRule.Frozen);
                frozenPicks = 2;
                break;
            case Lesson.KeyLock:
                MarkBlock(0, 0, BlockRule.Locked);
                pixelRules[cellOne] = PixelRule.Key;
                break;
            case Lesson.WrappedBox:
                PlaceWrappedPlaneAndKnife();
                break;
            case Lesson.LinkedBoxes:
                for (int lane = 0; lane < 2; lane++)
                {
                    var plane = pending[lane][0];
                    plane.Rule = BlockRule.Linked;
                    plane.LinkGroup = 1;
                    pending[lane][0] = plane;
                }
                break;
            case Lesson.SwapBoxes:
                for (var lane = 0; lane < 2; lane++)
                {
                    var plane = pending[lane][0];
                    plane.Rule = BlockRule.Swap;
                    plane.SwapGroup = 1;
                    plane.SwapOrder = lane;
                    pending[lane][0] = plane;
                }
                break;
            case Lesson.SwitchBox:
                MarkBlock(0, 0, BlockRule.Switch);
                break;
            case Lesson.CurseBox:
                MarkBlock(0, 0, BlockRule.Cursed);
                MarkBlock(1, 0, BlockRule.Curse);
                MarkBlock(2, 0, BlockRule.Cursed);
                break;
            case Lesson.MatchThree:
                AddPracticeMergeGroup();
                break;
            case Lesson.AutoBox:
                MarkBlock(0, 1, BlockRule.Auto);
                break;
            case Lesson.ArcherAnts:
                SetAntTarget(cellZero, PixelRule.Spider, BlockRule.Archer);
                break;
            case Lesson.FireAnts:
                ApplyFireRules(1);
                break;
            case Lesson.Cave:
                AddPracticeCave();
                break;
            case Lesson.HiddenPixel:
                pixelRules[cellZero] = PixelRule.Hidden;
                break;
            case Lesson.BigPixel:
                pixelRules[cellZero] = PixelRule.Big;
                pixelHp[cellZero] = 10;
                bigPixel = cellZero;
                // The other three cells share the anchor's ten HP.
                pixelHp[cellZero + 1] = 0;
                pixelHp[cellZero + Size] = 0;
                pixelHp[cellZero + Size + 1] = 0;
                const int extraPoints = 10 - 4;
                counts[board[cellZero]] += extraPoints;
                var first = pending[0][0];
                first.Remaining += extraPoints;
                pending[0][0] = first;
                total -= 3;
                remaining -= 3;
                break;
            case Lesson.Wood:
                AddPracticeWood();
                break;
            case Lesson.Vines:
                PlaceVines("1:1:1/2/1,2/2/2");
                break;
            case Lesson.Lake:
                PlaceGeneratedLake();
                break;
            case Lesson.Pipe:
                MarkBlock(0, 1, BlockRule.Pipe);
                break;
            case Lesson.HiddenKey:
                PlaceHiddenKeyAndLock();
                break;
            case Lesson.IceCover:
                PlaceGeneratedIceCover(2);
                break;
            case Lesson.Clamp:
                AddClamp(0, 0);
                break;
        }
    }

    private void MarkBlock(int lane, int index, BlockRule rule)
    {
        var block = pending[lane][index];
        block.Rule = rule;
        pending[lane][index] = block;
    }

    private void SetAntTarget(int cell, PixelRule pixelRule, BlockRule blockRule)
    {
        pixelRules[cell] = pixelRule;
        for (var index = 0; index < pending[0].Count; index++)
            MarkBlock(0, index, blockRule);
    }

    private bool CanSendBlock(int lane, int index)
    {
        if ((lost || index > 0) && booster != Booster.CherryPick)
            return false;
        return CanTransferBlock(lane, index);
    }

    private bool CanTransferBlock(int lane, int index) => CanTransferBlockCore(lane, index, false);

    private bool CanTransferBlockCore(int lane, int index, bool automatic, bool pickWaitingRows = false)
    {
        if (levelCleared || lane < 0 || lane >= pending.Length || index < 0 || index >= pending[lane].Count ||
            index >= PantryLevelCatalog.BlockRows)
            return false;
        var selected = pending[lane][index];
        var cherryPick = pickWaitingRows || booster == Booster.CherryPick;
        if (selected.Rule == BlockRule.Clamp || selected.Rule == BlockRule.Hammer)
            return selected.Rule == BlockRule.Hammer ? index == 0 || cherryPick :
                index == 0 && lockedClampBays > 0;
        if (selected.Remaining <= 0)
            return false;
        if (FindOpenBay() == Empty)
            return false;
        if (selected.HasSwitch && !selected.SwitchOpen)
            return false;
        if (selected.FrozenRemaining > 0)
            return false;
        if (selected.LockCount > 0)
            return false;
        if (selected.InPipe && index > 0)
            return false;
        if (IsCursedByAdjacentSource(lane, index))
            return false;
        if (selected.Rule == BlockRule.Merge || selected.MergeGroup != 0)
            return CanMergeGroup(lane, index);
        if (selected.LinkGroup != 0)
        {
            if ((index != 0 && !cherryPick) || !HasTwoOpenBays()) return false;
            if (!FindSelectableLinkedPartner(lane, selected, out var linkedLane, out var linkedRow, cherryPick, index)) return false;
            return LinkedMemberReady(lane, index) && LinkedMemberReady(linkedLane, linkedRow);
        }
        switch (pending[lane][index].Rule)
        {
            case BlockRule.Pipe: return index == 0;
            case BlockRule.Auto: return automatic && index == 0;
            case BlockRule.Wrapped: return false;
            case BlockRule.Frozen: return frozenPicks == 0;
            case BlockRule.Locked:
            case BlockRule.Switch:
            case BlockRule.Cursed: return lessonUnlocked;
            default: return true;
        }
    }

    private bool IsCursedByAdjacentSource(int lane, int row)
    {
        if (!IsReferenceBoard || lane < 0 || lane >= pending.Length || row < 0 || row >= pending[lane].Count)
            return false;
        return CanReceiveAdjacentCurse(pending[lane][row]) && HasAdjacentCurseSource(lane, row);
    }

    private static bool CanReceiveAdjacentCurse(AntBlock block) =>
        block.Remaining > 0 && BlockMechanicCount(block) == 0;

    private bool HasAdjacentCurseSource(int lane, int row)
    {
        if (!IsReferenceBoard) return false;
        for (var offset = -1; offset <= 1; offset += 2)
        {
            var neighbor = lane + offset;
            if (neighbor >= 0 && neighbor < pending.Length && row < pending[neighbor].Count &&
                !pending[neighbor][row].InPipe && pending[neighbor][row].Rule == BlockRule.Curse)
                return true;
        }
        return false;
    }

    private bool HasPlayableBlock(bool includeWaitingRows)
    {
        var rows = includeWaitingRows ? PantryLevelCatalog.BlockRows : 1;
        for (var lane = 0; lane < pending.Length; lane++)
            for (var row = 0; row < rows && row < pending[lane].Count; row++)
                if (CanTransferBlockCore(lane, row, false, includeWaitingRows))
                    return true;
        return false;
    }

    private int FindLinkedPartnerLane(int lane, AntBlock plane, int[] rows = null)
    {
        for (int other = 0; other < pending.Length; other++)
        {
            if (other == lane) continue;
            int row = rows == null ? 0 : rows[other];
            if (row < pending[other].Count && plane.IsLinkedTo(pending[other][row]))
                return other;
        }
        return Empty;
    }

    private bool NativeFullFrameLinks => IsReferenceBoard && PantryFullFrameLevels.HasNativeMechanics(level);

    private bool FindSelectableLinkedPartner(int lane, AntBlock plane, out int partnerLane, out int partnerRow, bool pickWaitingRows = false, int selectedRow = 0)
    {
        var cherryPick = pickWaitingRows || booster == Booster.CherryPick;
        for (var other = 0; other < pending.Length; other++)
        {
            if (other == lane && !NativeFullFrameLinks) continue;
            var rows = cherryPick ? PantryLevelCatalog.BlockRows : other == lane ? 2 : 1;
            for (var row = 0; row < rows && row < pending[other].Count; row++)
            {
                if (other == lane && row == selectedRow) continue;
                if (plane.IsLinkedTo(pending[other][row]))
                {
                    partnerLane = other;
                    partnerRow = row;
                    return true;
                }
            }
        }
        partnerLane = partnerRow = Empty;
        return false;
    }

    private bool LinkedMemberReady(int lane, int row)
    {
        var block = pending[lane][row];
        if (block.Remaining <= 0 || block.FrozenRemaining > 0 || block.LockCount > 0 ||
            (block.HasSwitch && !block.SwitchOpen) || (block.InPipe && row > 0) ||
            IsCursedByAdjacentSource(lane, row)) return false;
        switch (block.Rule)
        {
            case BlockRule.Wrapped:
            case BlockRule.Auto:
            case BlockRule.Clamp:
            case BlockRule.Hammer: return false;
            case BlockRule.Frozen: return frozenPicks == 0;
            case BlockRule.Locked:
            case BlockRule.Switch:
            case BlockRule.Cursed: return lessonUnlocked;
            case BlockRule.Pipe: return row == 0;
            default: return true;
        }
    }

    private bool HasTwoOpenBays()
    {
        var open = 0;
        for (var bay = 0; bay < OpenBayCount; bay++)
            if (queue[bay].Remaining == 0 && ++open == 2)
                return true;
        return false;
    }

    private void DispatchBlock(int lane, int index)
    {
        var block = pending[lane][index];
        if (block.Rule == BlockRule.Merge)
        {
            DispatchMergedGroup(lane);
            return;
        }
        int partnerLane = Empty, partnerRow = Empty;
        if (block.LinkGroup != 0 && !FindSelectableLinkedPartner(lane, block, out partnerLane, out partnerRow, false, index)) return;
        var queueOrigin = PendingAircraftPosition(lane, index);
        var partner = partnerLane == Empty ? default : pending[partnerLane][partnerRow];
        var partnerOrigin = partnerLane == Empty ? default : PendingAircraftPosition(partnerLane, partnerRow);
        if (partnerLane == lane)
        {
            RemovePendingAircraft(lane, Math.Max(index, partnerRow));
            RemovePendingAircraft(lane, Math.Min(index, partnerRow));
        }
        else
        {
            RemovePendingAircraft(lane, index);
            if (partnerLane != Empty) RemovePendingAircraft(partnerLane, partnerRow);
        }
        ClearSwapPartner(block.SwapGroup);
        var collectorOpened = false;
        if (partnerLane != Empty)
        {
            LaunchPendingAircraft(partner, partnerOrigin);
            collectorOpened = RecordCollectorPlane(partner);
        }
        LaunchPendingAircraft(block, queueOrigin);
        if (RecordCollectorPlane(block) || collectorOpened) RefreshOutside();
    }

    private void OnBlockDispatched(int lane, BlockRule rule)
    {
        if (IsReferenceBoard)
        {
            foreach (var column in pending)
                for (var index = 0; index < column.Count; index++)
                {
                    var block = column[index];
                    if (block.FrozenRemaining > 0)
                        block.FrozenRemaining--;
                    if (block.HasSwitch)
                        block.SwitchOpen = !block.SwitchOpen;
                    column[index] = block;
                }
        }
        if (IsReferenceBoard || lesson == Lesson.SwapBoxes)
            SwapPendingPairs();
        switch (lesson)
        {
            case Lesson.FrozenBox:
                if (frozenPicks > 0)
                    frozenPicks--;
                break;
            case Lesson.SwitchBox:
                if (rule != BlockRule.Switch)
                    lessonUnlocked = !lessonUnlocked;
                break;
            case Lesson.CurseBox:
                if (rule == BlockRule.Curse)
                    lessonUnlocked = true;
                break;
        }
        AdvanceConveyor();
    }

    private void OnPendingBlockDepleted(BlockRule rule)
    {
        if (rule == BlockRule.Curse)
            lessonUnlocked = true;
    }

    private void ClearLinkedPartner(int group)
    {
        if (group == 0)
            return;
        foreach (var lane in pending)
            for (var index = 0; index < lane.Count; index++)
            {
                var block = lane[index];
                if (block.LinkGroup != group)
                    continue;
                block.LinkGroup = 0;
                if (block.Rule == BlockRule.Linked) block.Rule = BlockRule.Normal;
                lane[index] = block;
            }
    }

    private void ClearSwapPartner(int group)
    {
        if (group == 0) return;
        foreach (var lane in pending)
            for (var index = 0; index < lane.Count; index++)
            {
                var block = lane[index];
                if (block.SwapGroup != group) continue;
                block.SwapGroup = 0;
                block.SwapOrder = 0;
                if (block.Rule == BlockRule.Swap) block.Rule = BlockRule.Normal;
                lane[index] = block;
            }
    }

    private void SwapPendingPairs()
    {
        var first = new Dictionary<int, (int Lane, int Index)>();
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index < pending[lane].Count; index++)
            {
                var group = pending[lane][index].SwapGroup;
                if (group == 0) continue;
                if (!first.TryGetValue(group, out var partner))
                {
                    first[group] = (lane, index);
                    continue;
                }
                var block = pending[lane][index];
                pending[lane][index] = pending[partner.Lane][partner.Index];
                pending[partner.Lane][partner.Index] = block;
                first.Remove(group);
            }
    }

    private bool CanEat(int cell, BlockRule rule)
    {
        if (IsWoodCovered(cell) || IsIceCovered(cell) || IsVineCovered(cell) || IsFortressLocked(cell)) return false;
        switch (pixelRules[cell])
        {
            case PixelRule.Lake: return false;
            case PixelRule.Spider: return rule == BlockRule.Archer;
            case PixelRule.Ice: return rule == BlockRule.Fire;
            case PixelRule.Cave: return rule == BlockRule.Rescue;
            case PixelRule.Wood:
            default: return true;
        }
    }

    private bool DamagePixel(int cell)
    {
        cell = PixelOwner(cell);
        PresentPixelMechanicHit(cell);
        RegisterVineHit(cell);
        counts[board[cell]]--;
        if (--pixelHp[cell] > 0)
        {
            if (pixelRules[cell] == PixelRule.Big || pixelRules[cell] == PixelRule.Ice) boardTextureDirty = true;
            return false;
        }
        var rule = pixelRules[cell];
        if (rule == PixelRule.Bomb) pendingBombBlasts.Add(cell);
        if (rule == PixelRule.Worm) RemoveWorm(cell);
        if (rule == PixelRule.Crate) BreakPixelCrate(cell);
        if ((rule == PixelRule.Key && IsReferenceBoard) || rule == PixelRule.HiddenKey)
            CollectCampaignKey(cell);
        if (rule == PixelRule.Knife) ReleaseWrappedPlanes();
        if (rule == PixelRule.Key || rule == PixelRule.Hammer)
            lessonUnlocked = true;
        board[cell] = Empty;
        pixelRules[cell] = PixelRule.Normal;
        if (bigWidths != null && bigWidths[cell] > 0)
        {
            for (var y = 0; y < bigHeights[cell]; y++)
                for (var x = 0; x < bigWidths[cell]; x++)
                {
                    var member = cell + y * Size + x;
                    board[member] = Empty;
                    pixelOwners[member] = Empty;
                }
            bigWidths[cell] = 0;
            bigHeights[cell] = 0;
        }
        if (cell == bigPixel)
        {
            board[cell + 1] = Empty;
            board[cell + Size] = Empty;
            board[cell + Size + 1] = Empty;
            bigPixel = Empty;
        }
        remaining--;
        if (rule == PixelRule.Symmetric) BreakSymmetricPartner(cell);
        return true;
    }

    private void DestroyPixelWithAmmo(int cell)
    {
        var color = board[cell];
        AddPixelImpact(WorkerDestination(cell), GetPixelColor(cell, color), true);
        // Reuse ammo already spent by projectiles aimed at this pixel.
        var prepaid = reservedHits[cell];
        if (prepaid > 0)
        {
            foreach (var trip in workerTrips)
                if (trip.Target == cell) trip.Target = Empty;
            reservedHits[cell] = 0;
        }
        while (pixelHp[cell] > 0)
        {
            if (prepaid > 0) prepaid--;
            else SpendMatchingCapacity(color);
            DamagePixel(cell);
        }
    }

    private int PixelOwner(int cell)
    {
        if (pixelOwners != null && pixelOwners[cell] != Empty)
            return pixelOwners[cell];
        return bigPixel != Empty &&
            (cell == bigPixel + 1 || cell == bigPixel + Size || cell == bigPixel + Size + 1)
            ? bigPixel : cell;
    }

    private string DescribeBlock(AntBlock block, int row)
    {
        if (block.Rule == BlockRule.Clamp)
            return "CLAMP";
        var points = block.Remaining.ToString();
        if (block.LockCount > 0)
            return "LOCK " + block.LockCount;
        if (block.FrozenRemaining > 0)
            return "ICE " + block.FrozenRemaining;
        if (block.InPipe && row > 0)
            return "PIPE";
        if (block.HasSwitch && !(block.Rule == BlockRule.Hidden && row > 0))
            return (block.SwitchOpen ? "OPEN " : "SHUT ") + points;
        if (block.LinkGroup != 0)
            return block.Rule == BlockRule.Hidden && row > 0 ? "? LINK" : "LINK " + points;
        switch (block.Rule)
        {
            case BlockRule.Hidden: if (row > 0) return "?"; break;
            case BlockRule.Pipe: if (row > 0) return "PIPE " + points; break;
            case BlockRule.Frozen: if (frozenPicks > 0) return "ICE " + frozenPicks; break;
            case BlockRule.Locked: if (!lessonUnlocked) return "LOCK"; break;
            case BlockRule.Wrapped: return "WRAP " + points;
            case BlockRule.Swap:
                return IsReferenceBoard && block.SwapGroup > 0 ? "S" + block.SwapGroup + " " + points : "<> " + points;
            case BlockRule.Switch: return lessonUnlocked ? "OPEN " + points : "SHUT";
            case BlockRule.Curse: return "CURSE " + points;
            case BlockRule.Cursed: if (!lessonUnlocked) return "CURSED"; break;
            case BlockRule.Merge: return "M" + block.MergeGroup + " " + points;
            case BlockRule.Auto: return "AUTO " + points;
            case BlockRule.Archer: return "BOW " + points;
            case BlockRule.Fire: return "FIRE " + points;
            case BlockRule.Piercing: return "PIERCE " + points;
            case BlockRule.Rescue: return "SAVE " + points;
        }
        return points;
    }

    private Color GetPixelColor(int cell, int color)
    {
        if (IsHiddenKeyConcealed(cell)) return Sand;
        switch (pixelRules[cell])
        {
            case PixelRule.Lake: return new Color32(68, 133, 185, 255);
            case PixelRule.Ice: return new Color32(145, 217, 237, 255);
            case PixelRule.Hidden: return IsExposed(cell) ? BlockColor(color) : Sand;
        }
        return BlockColor(color);
    }
}

