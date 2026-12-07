using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static string[][] referenceSchedule;
    private static string[] hiddenBoxSchedule;
    private static string[] hiddenPixelSchedule;
    private static string[] linkedPairSchedule;
    private static string[] pipeGroupSchedule;
    private static string[] frozenBoxSchedule;
    private static string[] keyLockSchedule;
    private static string[] switchBoxSchedule;
    private static string[] swapPairSchedule;
    private static string[] curseBoxSchedule;
    private static string[] clampSchedule;
    private int[] campaignKeyColors;
    private bool practice;
    private bool showReference;
    private int part;
    private Lesson[] parts;
    private string[] referenceTags;
    private PantryReferenceStats.Profile referenceProfile;
    private bool showNumbers;
    private Vector2 referenceScroll;
    private int LevelLimit => practice ? PantryLevelCatalog.PracticeCount : PantryLevelCatalog.CampaignCount;
    private string ProgressKey => practice ? PracticeProgressKey : CampaignProgressKey;
    private bool IsMechanicPreview => !practice && part > 0;
    private bool HasNextPart => IsMechanicPreview && part + 1 < parts.Length;
    private bool IsReferenceBoard => !practice && part == 0;

    private void OpenSavedLevel()
    {
        OpenLevel(Mathf.Clamp(PlayerPrefs.GetInt(ProgressKey, 1), 1, LevelLimit));
    }

    private void ConfigureLevelParts()
    {
        showNumbers = false;
        referenceScroll = Vector2.zero;
        if (practice)
        {
            referenceProfile = null;
            parts = new[] { (Lesson)(level - 1) };
            referenceTags = Array.Empty<string>();
            return;
        }

        referenceProfile = PantryReferenceStats.Get(level);
        referenceTags = ReferenceSchedule()[level - 1];
        // A small introduction for this game's cave design, separate from APK layouts.
        if (level == 211) referenceTags = new[] { "Cave" };
        if (level == 241) referenceTags = new[] { "IceCover" };
        if (level == 271) referenceTags = new[] { "MatchThree" };
        if (level == 341) referenceTags = new[] { "AutoBox" };
        if (level == 381) referenceTags = new[] { "Lake" };
        if (level == 421) referenceTags = new[] { "FireAnts", "Ice" };
        if (level == 461) referenceTags = new[] { "WrappedBox" };
        if (level == 501) referenceTags = new[] { "HiddenKey" };
        if (level == 741) referenceTags = new[] { "PixelArmor" };
        if (level == 781) referenceTags = new[] { "Conveyor" };
        if (level == 821) referenceTags = new[] { "ColorGate" };
        if (level == 861) referenceTags = new[] { "PixelBomb" };
        // These introductions are part of this game's progression, not the APK schedule.
        var introduction = level == 91 ? "SwapBoxes" : level == 151 ? "CurseBox" :
            level == 901 ? "SymmetricPixel" : level == 941 ? "Piercing" :
            level == 981 ? "FortressCore" : null;
        if (introduction != null && Array.IndexOf(referenceTags, introduction) < 0)
        {
            var expanded = new string[referenceTags.Length + 1];
            Array.Copy(referenceTags, expanded, referenceTags.Length);
            expanded[expanded.Length - 1] = introduction;
            referenceTags = expanded;
        }
        if (level == 181)
        {
            var expanded = new string[referenceTags.Length + 2];
            Array.Copy(referenceTags, expanded, referenceTags.Length);
            expanded[expanded.Length - 2] = "Wood";
            expanded[expanded.Length - 1] = "Hammer";
            referenceTags = expanded;
        }
        var playable = new SortedSet<Lesson>();
        foreach (var tag in referenceTags)
        {
            var mapped = MapReferenceRule(tag);
            if (mapped != Lesson.None)
                playable.Add(mapped);
        }
        playable.Add(Lesson.None);
        parts = new Lesson[playable.Count];
        playable.CopyTo(parts);
    }

    private void AdvanceLevel()
    {
        if (HasNextPart)
        {
            part++;
            showReference = false;
            Restart();
        }
        else if (IsMechanicPreview)
            OpenLevel(level);
        else if (level < LevelLimit)
            OpenLevel(level + 1);
        else
            Restart();
    }

    private static string[][] ReferenceSchedule()
    {
        if (referenceSchedule != null)
            return referenceSchedule;
        var asset = Resources.Load<TextAsset>("FoodHuntMechanics064");
        if (asset == null)
            throw new InvalidOperationException("Campaign mechanic schedule is missing.");
        var schedule = new string[PantryLevelCatalog.CampaignCount][];
        using (var reader = new StringReader(asset.text))
        {
            for (var index = 0; index < schedule.Length; index++)
            {
                var line = reader.ReadLine();
                var divider = line?.IndexOf('|') ?? -1;
                if (divider < 0 || !int.TryParse(line.Substring(0, divider), out var number) ||
                    number != index + 1)
                    throw new InvalidOperationException("Invalid campaign mechanic row " + (index + 1));
                schedule[index] = line.Substring(divider + 1)
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            }
        }
        referenceSchedule = schedule;
        return referenceSchedule;
    }

    private Lesson MapReferenceRule(string tag)
    {
        switch (tag)
        {
            case "HiddenBox": return Lesson.HiddenBox;
            case "FrozenBox": return Lesson.FrozenBox;
            case "KeyBox":
            case "KeyPixel":
            case "QueueLock": return HasRule("QueueLock") ? Lesson.KeyLock : Lesson.None;
            case "HiddenKey": return Lesson.HiddenKey;
            case "WrappedBox": return Lesson.WrappedBox;
            case "LinkedBoxes": return Lesson.LinkedBoxes;
            case "SwapBoxes": return Lesson.SwapBoxes;
            case "SwitchBox": return Lesson.SwitchBox;
            case "CurseBox": return Lesson.CurseBox;
            case "MatchThree": return Lesson.MatchThree;
            case "AutoBox": return Lesson.AutoBox;
            case "ArcherAnts":
            case "Spider": return HasRule("ArcherAnts") && HasRule("Spider") ? Lesson.ArcherAnts : Lesson.None;
            case "FireAnts": return HasRule("Ice") ? Lesson.FireAnts : Lesson.None;
            case "Ice": return HasRule("FireAnts") ? Lesson.FireAnts : Lesson.IceCover;
            case "IceCover": return Lesson.IceCover;
            case "Cave": return Lesson.Cave;
            case "SuperCave": return Lesson.SuperCave;
            case "PixelCrate": return Lesson.PixelCrate;
            case "BoxCollector": return Lesson.BoxCollector;
            case "PixelArmor": return Lesson.PixelArmor;
            case "Conveyor": return Lesson.Conveyor;
            case "ColorGate": return Lesson.ColorGate;
            case "PixelBomb": return Lesson.PixelBomb;
            case "SymmetricPixel": return Lesson.SymmetricPixel;
            case "Piercing": return Lesson.Piercing;
            case "FortressCore": return Lesson.FortressCore;
            case "HiddenPixel": return Lesson.HiddenPixel;
            case "BigPixel": return Lesson.BigPixel;
            case "Wood":
            case "Hammer": return HasRule("Wood") && HasRule("Hammer") ? Lesson.Wood : Lesson.None;
            case "Vines": return Lesson.Vines;
            case "Worm": return Lesson.Worm;
            case "Lake": return Lesson.Lake;
            case "Pipe": return Lesson.Pipe;
            case "Clamp": return Lesson.Clamp;
            default: return Lesson.None;
        }
    }

    private bool HasRule(string tag) => Array.IndexOf(referenceTags, tag) >= 0;

    private void ApplyReferenceTargets()
    {
        if (level == 421) { ApplyFireRules(1); return; }
        if (level == 211 || level == 241 || level == 271 || level == 341 || level == 381 || level == 461 || level == 501) return;
        for (var color = 0; color < referenceProfile.Colors.Length; color++)
        {
            PixelRule target;
            BlockRule block;
            switch (referenceProfile.Colors[color].SourceColor)
            {
                case PantryReferenceStats.Archer: target = PixelRule.Spider; block = BlockRule.Archer; break;
                case PantryReferenceStats.Fire: target = PixelRule.Ice; block = BlockRule.Fire; break;
                case PantryReferenceStats.Rescue: target = PixelRule.Cave; block = BlockRule.Rescue; break;
                default: continue;
            }
            for (var cell = 0; cell < board.Length; cell++)
                if (board[cell] == color)
                    pixelRules[cell] = target;
            for (var lane = 0; lane < pending.Length; lane++)
                for (var index = 0; index < pending[lane].Count; index++)
                    if (pending[lane][index].Color == color)
                        MarkBlock(lane, index, block);
        }
        ApplyReferenceHiddenBoxes();
        ApplyReferenceHiddenPixels();
        ApplyReferenceLinkedPairs();
        ApplyReferencePipeBoxes();
        ApplyReferenceFrozenBoxes();
        ApplyReferenceLocks();
        ApplyReferenceSwitchBoxes();
        ApplyReferenceClamps();
        SeparateReferenceBlockMechanics();
        ArrangeReferencePipes();
        ApplyReferenceSwapPairs();
        ApplyReferenceCurseBoxes();
        if (level == 242) PrepareFrozenOpening();
        PlaceReferenceKeys();
    }

    private void PrepareFrozenOpening()
    {
        // The reconstructed 242 queue begins with every lane frozen. Promote
        // a plane that can already fire and let that launch thaw the four heads.
        if (HasPlayableBlock(false)) return;
        RefreshOutside();
        var exposedColors = new bool[counts.Length];
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] != Empty && IsExposed(cell) && CanEat(PixelOwner(cell), BlockRule.Normal))
                exposedColors[board[cell]] = true;

        var bestLane = -1;
        var bestRow = int.MaxValue;
        for (var lane = 0; lane < pending.Length; lane++)
            for (var row = 1; row < pending[lane].Count && row < bestRow; row++)
            {
                var block = pending[lane][row];
                if (block.Remaining <= 0 || block.InPipe || !exposedColors[block.Color] ||
                    (block.Rule != BlockRule.Curse && BlockMechanicCount(block) != 0)) continue;
                bestLane = lane;
                bestRow = row;
                break;
            }
        if (bestLane < 0)
            throw new InvalidDataException("No exposed opening plane in level " + level);

        foreach (var column in pending)
        {
            if (column.Count == 0 || column[0].FrozenRemaining == 0) continue;
            var head = column[0];
            head.FrozenRemaining = 1;
            column[0] = head;
        }
        var opening = pending[bestLane][bestRow];
        pending[bestLane].RemoveAt(bestRow);
        pending[bestLane].Insert(0, opening);
    }

    private void ApplyReferenceCurseBoxes()
    {
        if (curseBoxSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryCurseBoxes");
            if (asset == null) throw new InvalidOperationException("Curse plane data is missing.");
            curseBoxSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = curseBoxSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid curse plane data for level " + level);
        var entries = row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        var count = entries.Length + (level == 151 ? 1 : 0);
        for (var i = 0; i < count; i++)
        {
            var values = i < entries.Length ? entries[i].Split(':') : null;
            if (values != null && values.Length != 4)
                throw new InvalidDataException("Invalid curse plane in level " + level);
            var desiredLane = values == null ? 1 : int.Parse(values[0]);
            var desiredIndex = values == null ? 0 : int.Parse(values[1]);
            var color = values == null ? -1 : Array.FindIndex(referenceProfile.Colors,
                item => item.SourceColor == int.Parse(values[2]));
            var points = values == null ? -1 : int.Parse(values[3]);
            if (values != null && color < 0) throw new InvalidDataException("Invalid curse color in level " + level);
            FindFreeSwapAircraft(color, points, out var sourceLane, out var sourceIndex);
            var source = pending[sourceLane][sourceIndex];
            source.Rule = BlockRule.Curse;
            pending[sourceLane][sourceIndex] = source;
            var bestLane = sourceLane; var bestIndex = sourceIndex; var bestScore = int.MaxValue;
            for (var lane = 0; lane < pending.Length; lane++)
                for (var index = 0; index < pending[lane].Count; index++)
                {
                    var candidate = pending[lane][index];
                    if (!(lane == sourceLane && index == sourceIndex) &&
                        (candidate.InPipe || BlockMechanicCount(candidate) != 0)) continue;
                    var score = Math.Abs(index - desiredIndex) + (lane == desiredLane ? 0 : 1000);
                    if (level == 151)
                    {
                        var neighbors = 0;
                        for (var side = -1; side <= 1; side += 2)
                        {
                            var neighbor = lane + side;
                            if (neighbor >= 0 && neighbor < pending.Length && index < pending[neighbor].Count &&
                                CanReceiveAdjacentCurse(pending[neighbor][index]))
                                neighbors++;
                        }
                        score = index * 100 - neighbors * 10 + Math.Abs(lane - 1);
                    }
                    if (score >= bestScore) continue;
                    bestLane = lane; bestIndex = index; bestScore = score;
                }
            pending[sourceLane][sourceIndex] = pending[bestLane][bestIndex];
            pending[bestLane][bestIndex] = source;
        }
    }

    private void ApplyReferenceSwapPairs()
    {
        if (swapPairSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantrySwapPairs");
            if (asset == null) throw new InvalidOperationException("Swap pair data is missing.");
            swapPairSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = swapPairSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid swap pair data for level " + level);
        var pairs = row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        var groupCount = pairs.Length + (level == 91 ? 1 : 0);
        var desiredLanes = new int[groupCount];
        var desiredIndices = new int[groupCount];
        for (var pair = 0; pair < groupCount; pair++)
        {
            var values = pair < pairs.Length ? pairs[pair].Split(':') : null;
            if (values != null && values.Length != 8)
                throw new InvalidDataException("Invalid swap pair in level " + level);
            var desiredLane = values == null ? 0 : int.Parse(values[0]);
            var desiredIndex = values == null ? 0 : int.Parse(values[1]);
            desiredLanes[pair] = desiredLane;
            desiredIndices[pair] = desiredIndex;
            var firstColor = -1;
            for (var member = 0; member < 2; member++)
            {
                var color = values == null ? (member == 0 ? -1 : -2 - firstColor) : Array.FindIndex(referenceProfile.Colors,
                    item => item.SourceColor == int.Parse(values[4 + member * 2]));
                var points = values == null ? -1 : int.Parse(values[5 + member * 2]);
                if (values != null && color < 0) throw new InvalidDataException("Invalid swap color in level " + level);
                FindFreeSwapAircraft(color, points, out var lane, out var index);
                var block = pending[lane][index];
                if (member == 0) firstColor = block.Color;
                block.Rule = BlockRule.Swap;
                block.SwapGroup = pair + 1;
                block.SwapOrder = member;
                pending[lane][index] = block;
            }
        }
        ArrangeSwapPairs(desiredLanes, desiredIndices);
    }

    private void FindFreeSwapAircraft(int color, int points, out int bestLane, out int bestIndex)
    {
        bestLane = -1; bestIndex = -1;
        var bestScore = int.MinValue;
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index < pending[lane].Count; index++)
            {
                var block = pending[lane][index];
                if (block.Remaining <= 0 || block.InPipe || BlockMechanicCount(block) != 0) continue;
                var score = (color < -1 && block.Color != -color - 2 ? 4 : 0) + (block.Color == color ? 4 : 0) +
                    (block.Color == color && block.Remaining == points ? 4 : 0);
                if (score <= bestScore) continue;
                bestLane = lane; bestIndex = index; bestScore = score;
            }
        if (bestLane >= 0 && (color < 0 || bestScore == 8)) return;
        // When the APK puts two mechanics on the same plane, move the older
        // plane mechanic to a free aircraft and retain this exact swap color/ammo.
        if (bestLane >= 0 && color >= 0)
        {
            for (var lane = 0; lane < pending.Length; lane++)
                for (var index = 0; index < pending[lane].Count; index++)
                {
                    var source = pending[lane][index];
                    if (source.Color != color || source.Remaining != points || source.InPipe ||
                        BlockMechanicCount(source) != 1 || source.Rule == BlockRule.Swap ||
                        source.Rule == BlockRule.Archer || source.Rule == BlockRule.Fire ||
                        source.Rule == BlockRule.Rescue || source.Rule == BlockRule.Clamp) continue;
                    var target = pending[bestLane][bestIndex];
                    target.Rule = source.Rule;
                    target.LinkGroup = source.LinkGroup;
                    target.FrozenRemaining = source.FrozenRemaining;
                    target.LockColor = source.LockColor;
                    target.LockCount = source.LockCount;
                    target.HasSwitch = source.HasSwitch;
                    target.SwitchOpen = source.SwitchOpen;
                    source.Rule = BlockRule.Normal;
                    source.LinkGroup = 0;
                    source.FrozenRemaining = 0;
                    source.LockColor = -1;
                    source.LockCount = 0;
                    source.HasSwitch = false;
                    source.SwitchOpen = false;
                    if (target.LinkGroup != 0)
                    {
                        // Keep a linked aircraft in its original queue position.
                        pending[lane][index] = target;
                        pending[bestLane][bestIndex] = source;
                    }
                    else
                    {
                        pending[lane][index] = source;
                        pending[bestLane][bestIndex] = target;
                        bestLane = lane; bestIndex = index;
                    }
                    return;
                }
        }
        if (bestLane >= 0) return;
        // Split only as a last resort when every suitable plane already has a mechanic.
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = pending[lane].Count - 1; index >= 0; index--)
            {
                var block = pending[lane][index];
                if (block.Remaining < 2 || block.InPipe || block.LinkGroup != 0 ||
                    block.Rule == BlockRule.Swap || block.Rule == BlockRule.Archer ||
                    block.Rule == BlockRule.Fire || block.Rule == BlockRule.Rescue || block.Rule == BlockRule.Clamp) continue;
                var split = block.Remaining / 2;
                block.Remaining -= split;
                pending[lane][index] = block;
                pending[lane].Add(new AntBlock(block.Color, split));
                bestLane = lane; bestIndex = pending[lane].Count - 1;
                return;
            }
        throw new InvalidDataException("Cannot assign swap aircraft in level " + level);
    }

    private void ArrangeSwapPairs(int[] desiredLanes, int[] desiredIndices)
    {
        // Form a maximum set of disjoint adjacent slots before assigning groups,
        // so earlier placements cannot fragment the available space.
        var slots = new List<(int Lane, int Index)>();
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index + 1 < pending[lane].Count;)
            {
                var a = pending[lane][index]; var b = pending[lane][index + 1];
                if (SwapSlotAvailable(a) && SwapSlotAvailable(b))
                {
                    slots.Add((lane, index));
                    index += 2;
                }
                else index++;
            }
        for (var group = 1; group <= desiredLanes.Length && slots.Count > 0; group++)
        {
            var selected = 0; var bestScore = int.MaxValue;
            for (var i = 0; i < slots.Count; i++)
            {
                var score = Math.Abs(slots[i].Index - desiredIndices[group - 1]) +
                    (level == 91 || slots[i].Lane == desiredLanes[group - 1] ? 0 : 1000);
                if (score >= bestScore) continue;
                selected = i; bestScore = score;
            }
            var destination = slots[selected];
            slots.RemoveAt(selected);
            MoveSwapMember(group, 0, destination.Lane, destination.Index);
            MoveSwapMember(group, 1, destination.Lane, destination.Index + 1);
        }
    }

    private static bool SwapSlotAvailable(AntBlock block) =>
        !block.InPipe && block.LinkGroup == 0 && block.Rule != BlockRule.Clamp;

    private void MoveSwapMember(int group, int member, int destinationLane, int destinationIndex)
    {
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index < pending[lane].Count; index++)
            {
                var block = pending[lane][index];
                if (block.SwapGroup != group || block.SwapOrder != member) continue;
                pending[lane][index] = pending[destinationLane][destinationIndex];
                pending[destinationLane][destinationIndex] = block;
                return;
            }
        throw new InvalidDataException("Swap member missing in level " + level);
    }

    private void ApplyReferenceClamps()
    {
        if (clampSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryClamps");
            if (asset == null)
                throw new InvalidOperationException("Clamp data is missing.");
            clampSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = clampSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid clamp data for level " + level);
        foreach (var entry in row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = entry.Split(':');
            var lane = int.Parse(values[0]);
            var position = int.Parse(values[1]);
            if (lane < 0 || lane >= pending.Length || position < 0)
                throw new InvalidDataException("Invalid clamp position in level " + level);
            // The generated columns do not yet preserve the source queue arrangement.
            AddClamp(lane, position);
        }
        if (lockedClampBays >= BayCount)
            throw new InvalidDataException("Too many clamped tray slots in level " + level);
    }

    private void AddClamp(int lane, int position)
    {
        var column = pending[lane];
        column.Insert(Mathf.Min(position, column.Count), new AntBlock(Empty, 0, BlockRule.Clamp));
        lockedClampBays++;
    }

    private void ApplyReferenceSwitchBoxes()
    {
        if (switchBoxSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantrySwitchBoxes");
            if (asset == null)
                throw new InvalidOperationException("Switch-box data is missing.");
            switchBoxSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = switchBoxSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid switch-box data for level " + level);
        foreach (var entry in row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = entry.Split(':');
            var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == int.Parse(values[0]));
            var points = int.Parse(values[1]);
            var found = false;
            for (var pass = 0; pass < 2 && !found; pass++)
                for (var lane = 0; lane < pending.Length && !found; lane++)
                    for (var index = 0; index < pending[lane].Count; index++)
                    {
                        var block = pending[lane][index];
                        if (block.Color != color || block.Remaining != points || block.HasSwitch ||
                            (pass == 0 && BlockMechanicCount(block) != 0))
                            continue;
                        block.HasSwitch = true;
                        block.SwitchOpen = values[2] == "1";
                        pending[lane][index] = block;
                        found = true;
                        break;
                    }
            if (!found)
                throw new InvalidDataException("Switch block has no matching color and capacity in level " + level);
        }
    }

    private void ApplyReferenceLocks()
    {
        if (keyLockSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryKeyLocks");
            if (asset == null)
                throw new InvalidOperationException("Key and lock data is missing.");
            keyLockSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = keyLockSchedule[level - 1].Split('|');
        if (row.Length != 3 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid key and lock data for level " + level);
        campaignKeyColors = new int[board.Length];
        Array.Fill(campaignKeyColors, -1);
        foreach (var item in row[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = item.Split(':');
            var color = int.Parse(values[0]);
            var amount = int.Parse(values[1]);
            var lane = Mathf.Clamp(int.Parse(values[2]), 0, pending.Length - 1);
            var start = Mathf.Clamp(int.Parse(values[3]), 0, Mathf.Max(0, pending[lane].Count - 1));
            var found = false;
            for (var pass = 0; pass < 2 && !found; pass++)
                for (var index = start; index < pending[lane].Count; index++)
                {
                    var block = pending[lane][index];
                    if (block.LockCount > 0 || (pass == 0 && BlockMechanicCount(block) != 0))
                        continue;
                    block.LockColor = color;
                    block.LockCount = amount;
                    pending[lane][index] = block;
                    found = true;
                    break;
                }
        }
    }

    private void PlaceReferenceKeys()
    {
        var row = keyLockSchedule[level - 1].Split('|');
        var keys = row[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (keys.Length == 0)
            return;
        RefreshOutside();
        var availableColors = new HashSet<int>();
        for (var lane = 0; lane < pending.Length; lane++)
            if (pending[lane].Count > 0 && CanTransferBlock(lane, 0))
                availableColors.Add(pending[lane][0].Color);
        foreach (var item in keys)
        {
            var keyColor = int.Parse(item);
            var preferred = Array.FindIndex(referenceProfile.Colors, value => value.SourceColor == keyColor);
            var best = -1;
            var bestScore = -1;
            for (var cell = 0; cell < board.Length; cell++)
            {
                var color = board[cell];
                if (color == Empty || PixelOwner(cell) != cell || pixelRules[cell] != PixelRule.Normal || campaignKeyColors[cell] != -1)
                    continue;
                var score = (IsExposed(cell) ? 4 : 0) + (availableColors.Contains(color) ? 2 : 0) +
                    (color == preferred ? 1 : 0);
                if (score <= bestScore)
                    continue;
                best = cell;
                bestScore = score;
            }
            if (best < 0)
            {
                Debug.LogWarning("Could not place key in level " + level);
                continue;
            }
            campaignKeyColors[best] = keyColor;
            pixelRules[best] = PixelRule.Key;
        }
    }

    private enum ExtraMechanicKind { Rule, Frozen, Lock, Switch }

    private struct ExtraMechanic
    {
        public ExtraMechanicKind Kind;
        public BlockRule Rule;
        public int Color;
        public int Points;
        public int Value;
        public int KeyColor;
    }

    private static int BlockMechanicCount(AntBlock block)
    {
        return (block.Rule != BlockRule.Normal ? 1 : 0) + (block.LinkGroup != 0 ? 1 : 0) +
            (block.MergeGroup != 0 && block.Rule != BlockRule.Merge ? 1 : 0) +
            (block.SwapGroup != 0 && block.Rule != BlockRule.Swap ? 1 : 0) +
            (block.FrozenRemaining > 0 ? 1 : 0) +
            (block.LockCount > 0 ? 1 : 0) + (block.HasSwitch ? 1 : 0);
    }

    private void SeparateReferenceBlockMechanics()
    {
        var extras = new List<ExtraMechanic>();
        // Linked special aircraft keep their special targeting. Move the link to
        // an ordinary aircraft and swap their positions so the pair still lines up.
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index < pending[lane].Count; index++)
            {
                var block = pending[lane][index];
                if (block.LinkGroup == 0 || (block.Rule != BlockRule.Archer &&
                    block.Rule != BlockRule.Fire && block.Rule != BlockRule.Rescue))
                    continue;
                if (!FindFreeAircraft(block.Color, block.Remaining, out var targetLane, out var targetIndex))
                    throw new InvalidDataException("Cannot separate linked aircraft in level " + level);
                var target = pending[targetLane][targetIndex];
                target.LinkGroup = block.LinkGroup;
                block.LinkGroup = 0;
                pending[lane][index] = target;
                pending[targetLane][targetIndex] = block;
            }
        foreach (var lane in pending)
            for (var index = 0; index < lane.Count; index++)
            {
                var block = lane[index];
                if (BlockMechanicCount(block) <= 1)
                    continue;
                // A pipe is a container, not an additional aircraft mechanic.
                // Keep linked pairs together and move conflicting plane mechanics.
                var hasMechanic = block.LinkGroup != 0;
                if (block.Rule != BlockRule.Normal)
                {
                    if (hasMechanic && block.Rule == BlockRule.Hidden)
                    {
                        extras.Add(new ExtraMechanic { Kind = ExtraMechanicKind.Rule, Rule = block.Rule,
                            Color = block.Color, Points = block.Remaining });
                        block.Rule = BlockRule.Normal;
                    }
                    else
                        hasMechanic = true;
                }
                if (block.LockCount > 0)
                {
                    if (hasMechanic)
                    {
                        extras.Add(new ExtraMechanic { Kind = ExtraMechanicKind.Lock, Color = block.Color,
                            Points = block.Remaining, Value = block.LockCount, KeyColor = block.LockColor });
                        block.LockCount = 0;
                        block.LockColor = -1;
                    }
                    else hasMechanic = true;
                }
                if (block.FrozenRemaining > 0)
                {
                    if (hasMechanic)
                    {
                        extras.Add(new ExtraMechanic { Kind = ExtraMechanicKind.Frozen, Color = block.Color,
                            Points = block.Remaining, Value = block.FrozenRemaining });
                        block.FrozenRemaining = 0;
                    }
                    else hasMechanic = true;
                }
                if (block.HasSwitch)
                {
                    if (hasMechanic)
                    {
                        extras.Add(new ExtraMechanic { Kind = ExtraMechanicKind.Switch, Color = block.Color,
                            Points = block.Remaining, Value = block.SwitchOpen ? 1 : 0 });
                        block.HasSwitch = false;
                        block.SwitchOpen = false;
                    }
                    else hasMechanic = true;
                }
                lane[index] = block;
            }

        foreach (var extra in extras)
        {
            if (!FindFreeAircraft(extra.Color, extra.Points, out var bestLane, out var bestIndex))
                throw new InvalidDataException("Cannot separate " + extra.Kind + " in level " + level);
            var target = pending[bestLane][bestIndex];
            switch (extra.Kind)
            {
                case ExtraMechanicKind.Rule: target.Rule = extra.Rule; break;
                case ExtraMechanicKind.Frozen: target.FrozenRemaining = extra.Value; break;
                case ExtraMechanicKind.Lock: target.LockColor = extra.KeyColor; target.LockCount = extra.Value; break;
                case ExtraMechanicKind.Switch: target.HasSwitch = true; target.SwitchOpen = extra.Value != 0; break;
            }
            pending[bestLane][bestIndex] = target;
        }
    }

    private bool FindFreeAircraft(int color, int points, out int bestLane, out int bestIndex)
    {
        bestLane = -1;
        bestIndex = -1;
        var bestScore = -1;
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = 0; index < pending[lane].Count; index++)
            {
                var candidate = pending[lane][index];
                if (candidate.Remaining <= 0 || BlockMechanicCount(candidate) != 0)
                    continue;
                var score = (candidate.Color == color ? 2 : 0) +
                    (candidate.Color == color && candidate.Remaining == points ? 1 : 0);
                if (score <= bestScore)
                    continue;
                bestLane = lane;
                bestIndex = index;
                bestScore = score;
            }
        if (bestLane >= 0)
            return true;

        // If every aircraft already has a mechanic, split ordinary-color ammo
        // between two aircraft so no mechanic is silently discarded.
        for (var lane = 0; lane < pending.Length; lane++)
            for (var index = pending[lane].Count - 1; index >= 0; index--)
            {
                var original = pending[lane][index];
                if (original.Remaining < 2 || original.LinkGroup != 0 || original.Rule == BlockRule.Clamp ||
                    original.Rule == BlockRule.Archer || original.Rule == BlockRule.Fire || original.Rule == BlockRule.Rescue)
                    continue;
                var split = original.Remaining / 2;
                original.Remaining -= split;
                pending[lane][index] = original;
                pending[lane].Add(new AntBlock(original.Color, split));
                bestLane = lane;
                bestIndex = pending[lane].Count - 1;
                return true;
            }
        return false;
    }

    private bool IsRequiredCampaignKey(int cell)
    {
        if (pixelRules[cell] != PixelRule.Key || !IsReferenceBoard || campaignKeyColors == null) return false;
        var code = campaignKeyColors[cell];
        if (code < 0) return false;
        foreach (var lane in pending)
            foreach (var block in lane)
                if (block.LockCount > 0 && block.LockColor == code) return true;
        return false;
    }

    private void CollectCampaignKey(int cell)
    {
        if (campaignKeyColors == null || cell < 0 || cell >= campaignKeyColors.Length) return;
        var color = campaignKeyColors[cell];
        if (color < 0)
            return;
        campaignKeyColors[cell] = -1;
        foreach (var lane in pending)
            for (var index = 0; index < lane.Count; index++)
            {
                var block = lane[index];
                if (block.LockColor != color || block.LockCount <= 0)
                    continue;
                block.LockCount--;
                lane[index] = block;
                return;
            }
    }

    private void ApplyReferenceFrozenBoxes()
    {
        if (frozenBoxSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryFrozenBoxes");
            if (asset == null)
                throw new InvalidOperationException("Frozen-box data is missing.");
            frozenBoxSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = frozenBoxSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid frozen-box data for level " + level);
        var matched = new HashSet<long>();
        foreach (var entry in row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = entry.Split(':');
            var sourceColor = int.Parse(values[0]);
            var points = int.Parse(values[1]);
            var frozen = int.Parse(values[2]);
            var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == sourceColor);
            var found = false;
            for (var pass = 0; pass < 2 && !found; pass++)
                for (var lane = 0; lane < pending.Length && !found; lane++)
                    for (var index = 0; index < pending[lane].Count; index++)
                    {
                        var key = ((long)lane << 32) | (uint)index;
                        var block = pending[lane][index];
                        if (block.Color != color || block.Remaining != points || matched.Contains(key) ||
                            (pass == 0 && BlockMechanicCount(block) != 0))
                            continue;
                        block.FrozenRemaining = frozen;
                        pending[lane][index] = block;
                        matched.Add(key);
                        found = true;
                        break;
                    }
            if (!found)
                throw new InvalidDataException("Frozen block has no matching color and capacity in level " + level);
        }
    }

    private void ApplyReferencePipeBoxes()
    {
        if (pipeGroupSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryPipeGroups");
            if (asset == null)
                throw new InvalidOperationException("Pipe-group data is missing.");
            pipeGroupSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = pipeGroupSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid pipe-box data for level " + level);
        var groups = row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        for (var group = 0; group < groups.Length; group++)
        {
            var first = groups[group].IndexOf(':');
            var second = groups[group].IndexOf(':', first + 1);
            if (first < 0 || second < 0)
                throw new InvalidDataException("Invalid pipe group in level " + level);
            var entries = groups[group].Substring(second + 1).Split(',');
            for (var order = 0; order < entries.Length; order++)
            {
                var values = entries[order].Split(':');
                var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == int.Parse(values[0]));
                var points = int.Parse(values[1]);
                var found = false;
                for (var pass = 0; pass < 2 && !found; pass++)
                    for (var lane = 0; lane < pending.Length && !found; lane++)
                        for (var index = pending[lane].Count - 1; index >= 0; index--)
                        {
                            var block = pending[lane][index];
                            if (block.Color != color || block.Remaining != points || block.InPipe || block.LinkGroup != 0 ||
                                (pass == 0 && BlockMechanicCount(block) != 0))
                                continue;
                            block.InPipe = true;
                            block.PipeGroup = group + 1;
                            block.PipeOrder = order;
                            pending[lane][index] = block;
                            found = true;
                            break;
                        }
                if (!found)
                    throw new InvalidDataException("Pipe block has no matching color and capacity in level " + level);
            }
        }
    }

    private void ArrangeReferencePipes()
    {
        var groups = pipeGroupSchedule[level - 1].Split('|')[1]
            .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        var contents = new List<AntBlock>[groups.Length];
        for (var group = 0; group < groups.Length; group++)
            contents[group] = new List<AntBlock>();
        foreach (var lane in pending)
            for (var index = lane.Count - 1; index >= 0; index--)
            {
                var block = lane[index];
                if (block.PipeGroup == 0)
                    continue;
                contents[block.PipeGroup - 1].Add(block);
                lane.RemoveAt(index);
            }
        for (var group = 0; group < groups.Length; group++)
        {
            var first = groups[group].IndexOf(':');
            var second = groups[group].IndexOf(':', first + 1);
            var lane = int.Parse(groups[group].Substring(0, first));
            var index = int.Parse(groups[group].Substring(first + 1, second - first - 1));
            if (lane < 0 || lane >= pending.Length)
                throw new InvalidDataException("Invalid pipe column in level " + level);
            contents[group].Sort((a, b) => a.PipeOrder.CompareTo(b.PipeOrder));
            pending[lane].InsertRange(Mathf.Min(index, pending[lane].Count), contents[group]);
        }
    }

    private void ApplyReferenceLinkedPairs()
    {
        if (linkedPairSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryLinkedPairs");
            if (asset == null)
                throw new InvalidOperationException("Linked-pair data is missing.");
            linkedPairSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = linkedPairSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid linked-pair data for level " + level);
        var pairs = row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        for (var group = 0; group < pairs.Length; group++)
        {
            var pair = pairs[group].Split(',');
            foreach (var entry in pair)
            {
                var value = entry.Split(':');
                var sourceColor = int.Parse(value[0]);
                var capacity = int.Parse(value[1]);
                var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == sourceColor);
                var found = false;
                for (var pass = 0; pass < 2 && !found; pass++)
                    for (var lane = 0; lane < pending.Length && !found; lane++)
                        for (var index = 0; index < pending[lane].Count; index++)
                        {
                            var block = pending[lane][index];
                            if (block.Color != color || block.Remaining != capacity || block.LinkGroup != 0 ||
                                (pass == 0 && BlockMechanicCount(block) != 0))
                                continue;
                            block.LinkGroup = group + 1;
                            pending[lane][index] = block;
                            found = true;
                            break;
                        }
                if (!found)
                    throw new InvalidDataException("Linked block has no matching color and capacity in level " + level);
            }
        }
        // Keep paired blocks at matching positions in two different columns.
        for (var group = pairs.Length; group >= 1; group--)
        {
            var partners = new List<AntBlock>(2);
            for (var partner = 0; partner < 2; partner++)
            {
                var found = false;
                for (var lane = 0; lane < pending.Length && !found; lane++)
                    for (var index = 0; index < pending[lane].Count; index++)
                    {
                        var block = pending[lane][index];
                        if (block.LinkGroup != group)
                            continue;
                        pending[lane].RemoveAt(index);
                        partners.Add(block);
                        found = true;
                        break;
                    }
            }
            pending[0].Insert(0, partners[0]);
            pending[1].Insert(0, partners[1]);
        }
    }

    private void ApplyReferenceHiddenPixels()
    {
        if (hiddenPixelSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryHiddenPixels");
            if (asset == null)
                throw new InvalidOperationException("Hidden-pixel data is missing.");
            hiddenPixelSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = hiddenPixelSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid hidden-pixel data for level " + level);
        foreach (var entry in row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = entry.Split(':');
            var sourceColor = int.Parse(values[0]);
            var left = int.Parse(values[1]);
            var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == sourceColor);
            // Place hidden pixels deepest in the generated artwork, keeping the existing budgets.
            var shape = new bool[board.Length];
            for (var cell = 0; cell < board.Length; cell++)
                shape[cell] = board[cell] != Empty;
            var order = PantryLevelCatalog.GetPeelOrder(shape, Size);
            for (var index = order.Count - 1; index >= 0 && left > 0; index--)
            {
                var cell = order[index];
                if (board[cell] != color || PixelOwner(cell) != cell || pixelRules[cell] != PixelRule.Normal)
                    continue;
                pixelRules[cell] = PixelRule.Hidden;
                left--;
            }
            if (left != 0)
                throw new InvalidDataException("Hidden-pixel count exceeds matching targets in level " + level);
        }
    }

    private void ApplyReferenceHiddenBoxes()
    {
        if (hiddenBoxSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryHiddenBoxes");
            if (asset == null)
                throw new InvalidOperationException("Hidden-box data is missing.");
            hiddenBoxSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = hiddenBoxSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid hidden-box data for level " + level);
        var matched = new HashSet<long>();
        foreach (var entry in row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = entry.Split(':');
            var sourceColor = int.Parse(values[0]);
            var capacity = int.Parse(values[1]);
            var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == sourceColor);
            var found = false;
            // A hidden plane must not overwrite an Archer/Fire/Rescue plane.
            // Prefer its original color and capacity, then an ordinary plane.
            for (var pass = 0; pass < 4 && !found; pass++)
                for (var lane = 0; lane < pending.Length && !found; lane++)
                    for (var index = 0; index < pending[lane].Count; index++)
                    {
                        var key = ((long)lane << 32) | (uint)index;
                        var block = pending[lane][index];
                        if (block.Rule != BlockRule.Normal || matched.Contains(key) ||
                            (pass == 0 && (block.Color != color || block.Remaining != capacity)) ||
                            (pass == 1 && block.Color != color) ||
                            (pass == 2 && block.Remaining != capacity))
                            continue;
                        MarkBlock(lane, index, BlockRule.Hidden);
                        matched.Add(key);
                        found = true;
                        break;
                    }
            if (!found)
                throw new InvalidDataException("Hidden block has no matching color and capacity in level " + level);
        }
    }

    private void DrawReferenceRules()
    {
        Fill(new Rect(29, 120, 342, 277), Paper);
        GUI.Label(new Rect(42, 128, 315, 25),
            (level == 211 ? "PIXEL CAVE" : level == 271 ? "MERGE THREE" : "APK 0.64") + "  /  LEVEL " + level, leftStyle);
        if (GUI.Button(new Rect(266, 128, 87, 24), showNumbers ? "Mechanics" : "Numbers"))
        {
            showNumbers = !showNumbers;
            referenceScroll = Vector2.zero;
        }
        if (showNumbers)
        {
            DrawReferenceNumbers();
            return;
        }
        if (referenceTags.Length == 0)
        {
            GUI.Label(new Rect(42, 159, 310, 22), "Standard pixels and boxes", leftStyle);
            return;
        }
        for (var i = 0; i < referenceTags.Length; i++)
        {
            var tag = referenceTags[i];
            var playable = MapReferenceRule(tag) != Lesson.None;
            var x = 42 + i % 2 * 160;
            var y = 158 + i / 2 * 22;
            GUI.Label(new Rect(x, y, 154, 21), (playable ? "+ " : "- ") + FormatRule(tag), leftStyle);
        }
        GUI.Label(new Rect(42, 366, 218, 18), "+ Playable rule   - Reference only", statusStyle);
        if (parts.Length > 1 && GUI.Button(new Rect(266, 363, 88, 24),
                IsMechanicPreview ? "Main board" : "Try rules"))
        {
            part = IsMechanicPreview ? 0 : 1;
            showReference = false;
            Restart();
        }
    }

    private void DrawReferenceNumbers()
    {
        if ((level == 1 || level == 211 || level == 241 || level == 271 || level == 341 || level == 381 ||
            level == 421 || level == 461 || level == 501 || level == 741 || level == 781 ||
            level == 821 || level == 861) && IsReferenceBoard)
        {
            GUI.Label(new Rect(42, 157, 310, 20), level == 211 ? "Pixel cave introduction" :
                level == 241 ? "Ice cover introduction" :
                level == 271 ? "Merge three introduction" :
                level == 341 ? "AUTO plane introduction" :
                level == 381 ? "Lake introduction" :
                level == 421 ? "Fire plane / ice wall introduction" :
                level == 461 ? "Wrapped plane introduction" :
                level == 501 ? "Hidden key introduction" :
                level == 741 ? "Pixel armor introduction" :
                level == 781 ? "Column conveyor introduction" :
                level == 821 ? "Color gate introduction" :
                level == 861 ? "Pixel bomb introduction" : "Custom UFO artwork", leftStyle);
            GUI.Label(new Rect(42, 180, 310, 20), levelColorCount + " colors  /  " + total + " targets", leftStyle);
            GUI.Label(new Rect(42, 203, 310, 20), "Aircraft ammunition matches the artwork.", leftStyle);
            return;
        }
        const int BlocksPerLine = 10;
        var data = referenceProfile;
        var addedBlocks = 0;
        var contentHeight = 4;
        foreach (var color in data.Colors)
        {
            var blockCount = color.Blocks.Length;
            if (PantryCampaignBoard.SupplementalAmmo(level, color) > 0)
            {
                blockCount++;
                addedBlocks++;
            }
            contentHeight += 22 + 18 * Math.Max(1, (blockCount + BlocksPerLine - 1) / BlocksPerLine);
        }
        var summary = data.MapColors + " colors  /  " + data.Cells + " targets  /  " + (data.BlockCount + addedBlocks) + " blocks";
        GUI.Label(new Rect(42, 157, 310, 20), summary, leftStyle);
        GUI.Label(new Rect(42, 178, 310, 20), data.Points + " map points", leftStyle);
        referenceScroll = GUI.BeginScrollView(new Rect(42, 201, 310, 162), referenceScroll,
            new Rect(0, 0, 285, contentHeight));
        var y = 0f;
        for (var index = 0; index < data.Colors.Length; index++)
        {
            var color = data.Colors[index];
            var blocks = color.Blocks;
            var extraAmmo = PantryCampaignBoard.SupplementalAmmo(level, color);
            if (extraAmmo > 0)
            {
                blocks = new int[color.Blocks.Length + 1];
                Array.Copy(color.Blocks, blocks, color.Blocks.Length);
                blocks[blocks.Length - 1] = extraAmmo;
            }
            Fill(new Rect(0, y + 3, 13, 14), BlockColor(index));
            var channel = color.SourceColor == PantryReferenceStats.Archer ? "Archer" :
                color.SourceColor == PantryReferenceStats.Fire ? "Fire" :
                color.SourceColor == PantryReferenceStats.Rescue ? "Rescue" : "Color " + color.SourceColor;
            GUI.Label(new Rect(20, y, 266, 20), channel + "  /  " +
                color.Cells + " targets  /  " + color.Points + " pts  /  " + blocks.Length + " blocks", leftStyle);
            y += 22;
            for (var offset = 0; offset < blocks.Length; offset += BlocksPerLine)
            {
                var count = Math.Min(BlocksPerLine, blocks.Length - offset);
                GUI.Label(new Rect(0, y, 285, 18), string.Join("  ", new ArraySegment<int>(blocks, offset, count)), statusStyle);
                y += 18;
            }
            if (blocks.Length == 0)
                y += 18;
        }
        GUI.EndScrollView();
        var note = addedBlocks > 0 ? "Campaign adds the missing ammunition." :
            data.HasShortfall ? "Stored shortfall: use Gun or UFO." : "Numbers applied in the opening board.";
        GUI.Label(new Rect(42, 369, 310, 20), note, statusStyle);
    }

    private static string FormatRule(string tag)
    {
        for (var index = tag.Length - 1; index > 0; index--)
            if (char.IsUpper(tag[index]) && char.IsLower(tag[index - 1]))
                tag = tag.Insert(index, " ");
        return tag;
    }
}
