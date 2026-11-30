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
    private static string[] pipeBoxSchedule;
    private static string[] frozenBoxSchedule;
    private static string[] keyLockSchedule;
    private static string[] switchBoxSchedule;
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
            case "HiddenKey":
            case "QueueLock": return HasRule("QueueLock") ? Lesson.KeyLock : Lesson.None;
            case "WrappedBox": return Lesson.WrappedBox;
            case "LinkedBoxes": return Lesson.LinkedBoxes;
            case "SwapBoxes": return Lesson.SwapBoxes;
            case "SwitchBox": return Lesson.SwitchBox;
            case "CurseBox": return Lesson.CurseBox;
            case "MatchThree": return Lesson.MatchThree;
            case "AutoBox": return Lesson.AutoBox;
            case "ArcherAnts":
            case "Spider": return HasRule("ArcherAnts") && HasRule("Spider") ? Lesson.ArcherAnts : Lesson.None;
            case "FireAnts":
            case "Ice": return HasRule("FireAnts") && HasRule("Ice") ? Lesson.FireAnts : Lesson.None;
            case "RescueAnts":
            case "Cave": return HasRule("RescueAnts") && HasRule("Cave") ? Lesson.RescueAnts : Lesson.None;
            case "HiddenPixel": return Lesson.HiddenPixel;
            case "BigPixel": return Lesson.BigPixel;
            case "Wood":
            case "Hammer": return HasRule("Wood") && HasRule("Hammer") ? Lesson.Wood : Lesson.None;
            case "Vines": return Lesson.Vines;
            case "Lake": return Lesson.Lake;
            case "Pipe": return Lesson.Pipe;
            default: return Lesson.None;
        }
    }

    private bool HasRule(string tag) => Array.IndexOf(referenceTags, tag) >= 0;

    private void ApplyReferenceTargets()
    {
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
            pending[lane].Insert(Mathf.Min(position, pending[lane].Count), new AntBlock(Empty, 0, BlockRule.Clamp));
            lockedClampBays++;
        }
        if (lockedClampBays >= BayCount)
            throw new InvalidDataException("Too many clamped tray slots in level " + level);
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
            for (var lane = 0; lane < pending.Length && !found; lane++)
                for (var index = 0; index < pending[lane].Count; index++)
                {
                    var block = pending[lane][index];
                    if (block.Color != color || block.Remaining != points || block.HasSwitch)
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
        foreach (var item in row[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var sourceColor = int.Parse(item);
            var color = Array.FindIndex(referenceProfile.Colors, value => value.SourceColor == sourceColor);
            for (var cell = board.Length - 1; cell >= 0; cell--)
            {
                if (board[cell] != color || pixelRules[cell] != PixelRule.Normal || campaignKeyColors[cell] != -1)
                    continue;
                campaignKeyColors[cell] = sourceColor;
                pixelRules[cell] = PixelRule.Key;
                break;
            }
        }
        foreach (var item in row[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = item.Split(':');
            var color = int.Parse(values[0]);
            var amount = int.Parse(values[1]);
            var lane = Mathf.Clamp(int.Parse(values[2]), 0, pending.Length - 1);
            var start = Mathf.Clamp(int.Parse(values[3]), 0, Mathf.Max(0, pending[lane].Count - 1));
            for (var index = start; index < pending[lane].Count; index++)
            {
                var block = pending[lane][index];
                if (block.LockCount > 0)
                    continue;
                block.LockColor = color;
                block.LockCount = amount;
                pending[lane][index] = block;
                break;
            }
        }
    }

    private void CollectCampaignKey(int cell)
    {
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
            for (var lane = 0; lane < pending.Length && !found; lane++)
                for (var index = 0; index < pending[lane].Count; index++)
                {
                    var key = ((long)lane << 32) | (uint)index;
                    var block = pending[lane][index];
                    if (block.Color != color || block.Remaining != points || matched.Contains(key))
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
        if (pipeBoxSchedule == null)
        {
            var asset = Resources.Load<TextAsset>("PantryPipeBoxes");
            if (asset == null)
                throw new InvalidOperationException("Pipe-box data is missing.");
            pipeBoxSchedule = asset.text.Replace("\r", "").Split('\n');
        }
        var row = pipeBoxSchedule[level - 1].Split('|');
        if (row.Length != 2 || !int.TryParse(row[0], out var id) || id != level)
            throw new InvalidDataException("Invalid pipe-box data for level " + level);
        foreach (var entry in row[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var values = entry.Split(':');
            var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == int.Parse(values[0]));
            var points = int.Parse(values[1]);
            var found = false;
            for (var lane = 0; lane < pending.Length && !found; lane++)
                for (var index = pending[lane].Count - 1; index >= 0; index--)
                {
                    var block = pending[lane][index];
                    if (block.Color != color || block.Remaining != points || block.InPipe || block.LinkGroup != 0)
                        continue;
                    block.InPipe = true;
                    pending[lane][index] = block;
                    found = true;
                    break;
                }
            if (!found)
                throw new InvalidDataException("Pipe block has no matching color and capacity in level " + level);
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
                for (var lane = 0; lane < pending.Length && !found; lane++)
                    for (var index = 0; index < pending[lane].Count; index++)
                    {
                        var block = pending[lane][index];
                        if (block.Color != color || block.Remaining != capacity || block.LinkGroup != 0)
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
                if (board[cell] != color || pixelRules[cell] != PixelRule.Normal)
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
            for (var lane = 0; lane < pending.Length && !found; lane++)
                for (var index = 0; index < pending[lane].Count; index++)
                {
                    var key = ((long)lane << 32) | (uint)index;
                    var block = pending[lane][index];
                    if (block.Color != color || block.Remaining != capacity || matched.Contains(key))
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
        GUI.Label(new Rect(42, 128, 315, 25), "APK 0.64  /  LEVEL " + level, leftStyle);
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
        if (level == 1 && IsReferenceBoard)
        {
            GUI.Label(new Rect(42, 157, 310, 20), "Custom duck boat artwork", leftStyle);
            GUI.Label(new Rect(42, 180, 310, 20), levelColorCount + " colors  /  " + total + " targets", leftStyle);
            GUI.Label(new Rect(42, 203, 310, 20), "Aircraft ammunition matches the artwork.", leftStyle);
            return;
        }
        const int BlocksPerLine = 10;
        var data = referenceProfile;
        var summary = data.MapColors + " colors  /  " + data.Cells + " targets  /  " + data.BlockCount + " blocks";
        GUI.Label(new Rect(42, 157, 310, 20), summary, leftStyle);
        GUI.Label(new Rect(42, 178, 310, 20), data.Points + " map points", leftStyle);
        var contentHeight = 4;
        foreach (var color in data.Colors)
            contentHeight += 22 + 18 * Math.Max(1, (color.Blocks.Length + BlocksPerLine - 1) / BlocksPerLine);
        referenceScroll = GUI.BeginScrollView(new Rect(42, 201, 310, 162), referenceScroll,
            new Rect(0, 0, 285, contentHeight));
        var y = 0f;
        for (var index = 0; index < data.Colors.Length; index++)
        {
            var color = data.Colors[index];
            Fill(new Rect(0, y + 3, 13, 14), BlockColor(index));
            var channel = color.SourceColor == PantryReferenceStats.Archer ? "Archer" :
                color.SourceColor == PantryReferenceStats.Fire ? "Fire" :
                color.SourceColor == PantryReferenceStats.Rescue ? "Rescue" : "Color " + color.SourceColor;
            GUI.Label(new Rect(20, y, 266, 20), channel + "  /  " +
                color.Cells + " targets  /  " + color.Points + " pts  /  " + color.Blocks.Length + " blocks", leftStyle);
            y += 22;
            for (var offset = 0; offset < color.Blocks.Length; offset += BlocksPerLine)
            {
                var count = Math.Min(BlocksPerLine, color.Blocks.Length - offset);
                GUI.Label(new Rect(0, y, 285, 18), string.Join("  ", new ArraySegment<int>(color.Blocks, offset, count)), statusStyle);
                y += 18;
            }
            if (color.Blocks.Length == 0)
                y += 18;
        }
        GUI.EndScrollView();
        var note = data.HasShortfall ? "Stored shortfall: use Gun or UFO." : "Numbers applied in the opening board.";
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
