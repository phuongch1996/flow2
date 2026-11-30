using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static string[][] referenceSchedule;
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
