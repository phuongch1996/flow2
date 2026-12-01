using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private enum Lesson
    {
        None, HiddenBox, FrozenBox, KeyLock, WrappedBox, LinkedBoxes, SwapBoxes,
        SwitchBox, CurseBox, MatchThree, AutoBox, ArcherAnts, FireAnts, RescueAnts,
        HiddenPixel, BigPixel, Wood, Vines, Lake, Pipe
    }

    private enum BlockRule
    {
        Normal, Hidden, Frozen, Locked, Wrapped, Linked, Swap, Switch, Curse,
        Cursed, Merge, Auto, Archer, Fire, Rescue, Pipe, Clamp, Hammer
    }

    private enum PixelRule
    {
        Normal, Key, Knife, Spider, Ice, Cave, Hidden, Big, Wood, Hammer, Vine, Lake
    }

    private static readonly string[] LessonTitles =
    {
        "", "HIDDEN BOX", "FROZEN BOX", "KEY AND LOCK", "WRAPPED BOX", "LINKED BOXES",
        "SWAP BOXES", "SWITCH BOX", "CURSED BOXES", "MATCH THREE BOXES", "AUTO BOX",
        "ARCHER ANTS", "FIRE ANTS", "RESCUE ANTS", "HIDDEN PIXEL", "BIG PIXEL",
        "WOOD AND HAMMER", "VINES", "LAKE", "PIPE"
    };

    private static readonly string[] LessonHints =
    {
        "", "The ? box reveals its color at the front.",
        "Send two other boxes to thaw the ice.",
        "Collect the gold key to unlock its box.",
        "Collect the knife to unwrap the box.",
        "Linked boxes need two free bays.",
        "Send another box to swap the two arrows.",
        "Send another box to toggle OPEN / SHUT.",
        "Send the skull box to lift both curses.",
        "Tap a 3 box to combine the three boxes.",
        "The AUTO box enters once it reaches the front.",
        "Bow boxes can defeat the spider.",
        "Fire boxes can break the ice crystal.",
        "Rescue boxes can clear the cave.",
        "Clear a path to reveal the ? pixel.",
        "The large pixel takes ten bites.",
        "Collect the hammer to break the wood.",
        "Send a box from column 3 to cut the vine.",
        "Ants take the dry route around water.",
        "Send the front box to release the pipe box."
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
                MarkBlock(0, 0, BlockRule.Wrapped);
                pixelRules[cellOne] = PixelRule.Knife;
                break;
            case Lesson.LinkedBoxes:
                MarkBlock(0, 0, BlockRule.Linked);
                MarkBlock(1, 0, BlockRule.Linked);
                break;
            case Lesson.SwapBoxes:
                MarkBlock(0, 0, BlockRule.Swap);
                MarkBlock(1, 0, BlockRule.Swap);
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
                var original = pending[0][0];
                pending[0].RemoveAt(0);
                var third = original.Remaining / 3;
                pending[0].Insert(0, new AntBlock(original.Color, original.Remaining - 2 * third, BlockRule.Merge));
                pending[1].Insert(0, new AntBlock(original.Color, third, BlockRule.Merge));
                pending[2].Insert(0, new AntBlock(original.Color, third, BlockRule.Merge));
                break;
            case Lesson.AutoBox:
                MarkBlock(0, 1, BlockRule.Auto);
                break;
            case Lesson.ArcherAnts:
                SetAntTarget(cellZero, PixelRule.Spider, BlockRule.Archer);
                break;
            case Lesson.FireAnts:
                SetAntTarget(cellZero, PixelRule.Ice, BlockRule.Fire);
                break;
            case Lesson.RescueAnts:
                SetAntTarget(cellZero, PixelRule.Cave, BlockRule.Rescue);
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
                pixelRules[cellZero] = PixelRule.Vine;
                break;
            case Lesson.Lake:
                for (var offset = -4; offset <= 4; offset++)
                {
                    if (offset != 0)
                        MarkWater(cellZero + offset - 4 * Size);
                    MarkWater(cellZero + offset + 4 * Size);
                    MarkWater(cellZero + offset * Size - 4);
                    MarkWater(cellZero + offset * Size + 4);
                }
                break;
            case Lesson.Pipe:
                MarkBlock(0, 1, BlockRule.Pipe);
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

    private void MarkWater(int cell)
    {
        if (board[cell] == Empty)
            pixelRules[cell] = PixelRule.Lake;
    }

    private bool CanSendBlock(int lane, int index)
    {
        if ((lost || index > 0) && booster != Booster.CherryPick)
            return false;
        return CanTransferBlock(lane, index);
    }

    private bool CanTransferBlock(int lane, int index)
    {
        if (levelCleared || index < 0 || index >= pending[lane].Count ||
            index >= PantryLevelCatalog.BlockRows)
            return false;
        var selected = pending[lane][index];
        if (selected.Rule == BlockRule.Clamp || selected.Rule == BlockRule.Hammer)
            return selected.Rule == BlockRule.Hammer ? index == 0 || booster == Booster.CherryPick :
                index == 0 && lockedClampBays > 0;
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
        if (selected.LinkGroup != 0)
        {
            var linkedLane = lane == 0 ? 1 : 0;
            return index == 0 && HasTwoOpenBays() && pending[linkedLane].Count > 0 &&
                pending[linkedLane][0].LinkGroup == selected.LinkGroup &&
                pending[linkedLane][0].FrozenRemaining == 0 &&
                pending[linkedLane][0].LockCount == 0 &&
                (!pending[linkedLane][0].HasSwitch || pending[linkedLane][0].SwitchOpen) &&
                !pending[linkedLane][0].InPipe && !IsCursedByAdjacentSource(linkedLane, 0);
        }
        switch (pending[lane][index].Rule)
        {
            case BlockRule.Pipe: return index == 0;
            case BlockRule.Auto: return false;
            case BlockRule.Frozen: return frozenPicks == 0;
            case BlockRule.Locked:
            case BlockRule.Wrapped:
            case BlockRule.Switch:
            case BlockRule.Cursed: return lessonUnlocked;
            case BlockRule.Linked:
                var partner = 1 - lane;
                return HasTwoOpenBays() && index == 0 && pending[partner].Count > 0 &&
                    pending[partner][0].Rule == BlockRule.Linked;
            case BlockRule.Merge:
                return index == 0 && HasMergeHeads();
            default: return true;
        }
    }

    private bool IsCursedByAdjacentSource(int lane, int row)
    {
        if (!IsReferenceBoard || lane < 0 || lane >= pending.Length || row < 0 || row >= pending[lane].Count ||
            pending[lane][row].Rule == BlockRule.Curse || pending[lane][row].Rule == BlockRule.Clamp)
            return false;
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
                if (CanTransferBlock(lane, row))
                    return true;
        return false;
    }

    private bool HasTwoOpenBays()
    {
        var open = 0;
        for (var bay = 0; bay < OpenBayCount; bay++)
            if (queue[bay].Remaining == 0 && ++open == 2)
                return true;
        return false;
    }

    private bool HasMergeHeads()
    {
        for (var lane = 0; lane < 3; lane++)
            if (pending[lane].Count == 0 || pending[lane][0].Rule != BlockRule.Merge)
                return false;
        return true;
    }

    private void DispatchBlock(int lane, int index)
    {
        var block = pending[lane][index];
        pending[lane].RemoveAt(index);
        ClearSwapPartner(block.SwapGroup);
        if (block.LinkGroup != 0)
        {
            var partnerLane = lane == 0 ? 1 : 0;
            PlaceWorkerBlock(pending[partnerLane][0]);
            pending[partnerLane].RemoveAt(0);
        }
        else if (block.Rule == BlockRule.Linked)
        {
            var partnerLane = 1 - lane;
            PlaceWorkerBlock(pending[partnerLane][0]);
            pending[partnerLane].RemoveAt(0);
        }
        else if (block.Rule == BlockRule.Merge)
        {
            for (var partnerLane = 0; partnerLane < 3; partnerLane++)
            {
                if (partnerLane == lane)
                    continue;
                block.Remaining += pending[partnerLane][0].Remaining;
                pending[partnerLane].RemoveAt(0);
            }
        }
        PlaceWorkerBlock(block);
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
            SwapCampaignPairs();
        }
        switch (lesson)
        {
            case Lesson.FrozenBox:
                if (frozenPicks > 0)
                    frozenPicks--;
                break;
            case Lesson.SwapBoxes:
                if (rule == BlockRule.Swap || pending[0].Count == 0 || pending[1].Count == 0 ||
                    pending[0][0].Rule != BlockRule.Swap || pending[1][0].Rule != BlockRule.Swap)
                    break;
                var first = pending[0][0];
                pending[0][0] = pending[1][0];
                pending[1][0] = first;
                break;
            case Lesson.SwitchBox:
                if (rule != BlockRule.Switch)
                    lessonUnlocked = !lessonUnlocked;
                break;
            case Lesson.CurseBox:
                if (rule == BlockRule.Curse)
                    lessonUnlocked = true;
                break;
            case Lesson.Vines:
                if (lane == 2)
                {
                    lessonUnlocked = true;
                    boardTextureDirty = true;
                }
                break;
        }
    }

    private void TryDispatchAuto()
    {
        if (lesson != Lesson.AutoBox || pending[0].Count == 0 ||
            pending[0][0].Rule != BlockRule.Auto || FindOpenBay() == Empty)
            return;
        DispatchBlock(0, 0);
    }

    private void OnPendingBlockDepleted(BlockRule rule)
    {
        if (rule == BlockRule.Curse)
            lessonUnlocked = true;
        if (rule != BlockRule.Linked && rule != BlockRule.Merge)
            return;
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index < pending[lane].Count; index++)
                if (pending[lane][index].Rule == rule)
                    MarkBlock(lane, index, BlockRule.Normal);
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

    private void SwapCampaignPairs()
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
        if (IsWoodCovered(cell)) return false;
        switch (pixelRules[cell])
        {
            case PixelRule.Spider: return rule == BlockRule.Archer;
            case PixelRule.Ice: return rule == BlockRule.Fire;
            case PixelRule.Cave: return rule == BlockRule.Rescue;
            case PixelRule.Wood:
            case PixelRule.Vine: return lessonUnlocked;
            default: return true;
        }
    }

    private bool DamagePixel(int cell)
    {
        cell = PixelOwner(cell);
        counts[board[cell]]--;
        if (--pixelHp[cell] > 0)
        {
            if (pixelRules[cell] == PixelRule.Big) boardTextureDirty = true;
            return false;
        }
        var rule = pixelRules[cell];
        if (rule == PixelRule.Key && IsReferenceBoard)
            CollectCampaignKey(cell);
        if (rule == PixelRule.Key || rule == PixelRule.Knife || rule == PixelRule.Hammer)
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
        return true;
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
            case BlockRule.Wrapped: if (!lessonUnlocked) return "WRAP"; break;
            case BlockRule.Linked: return "LINK " + points;
            case BlockRule.Swap: return block.SwapGroup > 0 ? "S" + block.SwapGroup + " " + points : "<> " + points;
            case BlockRule.Switch: return lessonUnlocked ? "OPEN " + points : "SHUT";
            case BlockRule.Curse: return "CURSE " + points;
            case BlockRule.Cursed: if (!lessonUnlocked) return "CURSED"; break;
            case BlockRule.Merge: return "3x " + points;
            case BlockRule.Auto: return "AUTO " + points;
            case BlockRule.Archer: return "BOW " + points;
            case BlockRule.Fire: return "FIRE " + points;
            case BlockRule.Rescue: return "SAVE " + points;
        }
        return points;
    }

    private Color GetPixelColor(int cell, int color)
    {
        switch (pixelRules[cell])
        {
            case PixelRule.Lake: return new Color32(68, 133, 185, 255);
            case PixelRule.Hidden: return IsExposed(cell) ? BlockColor(color) : Sand;
        }
        return BlockColor(color);
    }
}

