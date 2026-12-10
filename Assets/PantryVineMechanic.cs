using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private sealed class VineSection
    {
        public int[] Cells;
        public int HitsLeft;
    }

    private sealed class Vine
    {
        public readonly List<VineSection> Sections = new List<VineSection>();
        public int ActiveSection;
    }

    private static Dictionary<int, string> vineProfiles;
    private readonly List<Vine> vines = new List<Vine>();
    private Vine[] vineByCell;
    private int[] vineSectionByCell;

    private void ResetVines()
    {
        vines.Clear();
        vineByCell = null;
        vineSectionByCell = null;
    }

    private bool IsVineCovered(int cell) => vineByCell != null && vineByCell[cell] != null &&
        vineSectionByCell[cell] > vineByCell[cell].ActiveSection;

    private static string VineProfile(int number)
    {
        if (vineProfiles == null)
        {
            var asset = Resources.Load<TextAsset>("PantryVines");
            if (asset == null) throw new InvalidOperationException("Campaign vine data is missing.");
            vineProfiles = new Dictionary<int, string>();
            foreach (var line in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = line.Split('|');
                vineProfiles.Add(int.Parse(fields[0]), fields[1]);
            }
        }
        return vineProfiles.TryGetValue(number, out var profile) ? profile : null;
    }

    private void PlaceVines(string profile)
    {
        if (profile == null) return;
        var shape = new bool[board.Length];
        for (var cell = 0; cell < board.Length; cell++)
            shape[cell] = board[cell] != Empty || IsWoodCovered(cell) || IsCaveCovered(cell) ||
                pixelRules[cell] == PixelRule.Lake;
        var candidates = new List<int>();
        foreach (var cell in PantryLevelCatalog.GetPeelOrder(shape, Size))
        {
            if (board[cell] != Empty && PixelOwner(cell) == cell && pixelRules[cell] == PixelRule.Normal &&
                !IsWoodCovered(cell) && !IsCaveCovered(cell) && !IsIceCovered(cell) &&
                !IsCaveBorderPixel(cell) && !IsIceBorderPixel(cell))
                candidates.Add(cell);
        }

        var groups = profile.Split(';');
        vineByCell = new Vine[board.Length];
        vineSectionByCell = new int[board.Length];
        var cursor = 0;
        for (var group = 0; group < groups.Length; group++)
        {
            var fields = groups[group].Split(':');
            var stages = fields[2].Split(',');
            var available = candidates.Count - cursor;
            if (available < 2) break;
            // Reserve space for the remaining groups on the regenerated board.
            var limit = cursor + Mathf.Max(2, available / (groups.Length - group));
            var stageCount = Mathf.Min(stages.Length, limit - cursor - 1);
            var vine = new Vine();
            vines.Add(vine);
            var roots = Mathf.Clamp(int.Parse(fields[1]), 1, limit - cursor - stageCount);
            AddVineSection(vine, candidates, ref cursor, roots, roots, true);
            for (var stage = 0; stage < stageCount; stage++)
            {
                var values = stages[stage].Split('/');
                var count = Mathf.Clamp(int.Parse(values[1]), 1, limit - cursor - (stageCount - stage - 1));
                AddVineSection(vine, candidates, ref cursor, count, int.Parse(values[2]), false);
            }
        }
    }

    private void AddVineSection(Vine vine, List<int> candidates, ref int cursor, int count, int hitGoal, bool root)
    {
        var cells = candidates.GetRange(cursor, count).ToArray();
        cursor += count;
        var hp = 0;
        foreach (var cell in cells)
        {
            vineByCell[cell] = vine;
            vineSectionByCell[cell] = vine.Sections.Count;
            hp += pixelHp[cell];
        }
        vine.Sections.Add(new VineSection { Cells = cells, HitsLeft = root ? hp : Mathf.Clamp(hitGoal, 1, hp) });
    }

    private void RegisterVineHit(int cell)
    {
        if (vineByCell == null) return;
        var vine = vineByCell[cell];
        if (vine != null && vineSectionByCell[cell] == vine.ActiveSection)
        {
            vine.Sections[vine.ActiveSection].HitsLeft--;
            if (vine.Sections[vine.ActiveSection].HitsLeft == 0)
                AddMechanicEffect(MechanicEffectKind.Vine, cell, new Color32(88, 196, 67, 255));
        }
    }

    private bool OpenReadyVineSections()
    {
        var opened = false;
        foreach (var vine in vines)
        {
            if (vine.ActiveSection >= vine.Sections.Count ||
                vine.Sections[vine.ActiveSection].HitsLeft > 0)
                continue;
            vine.ActiveSection++;
            opened = true;
        }
        return opened;
    }

    private void DrawVines(Rect area)
    {
        var dark = new Color32(38, 91, 48, 255);
        foreach (var vine in vines)
        {
            for (var section = vine.ActiveSection; section < vine.Sections.Count; section++)
            {
                var part = vine.Sections[section];
                var active = section == vine.ActiveSection;
                var labelDrawn = false;
                foreach (var cell in part.Cells)
                {
                    if (board[cell] == Empty) continue;
                    var point = CellPosition(cell);
                    var width = CellPitch;
                    var bounds = new Rect(point.x, point.y, width, CellPitch);
                    if (!active)
                        Fill(bounds, new Color(0.13f, 0.34f, 0.18f, 0.92f));
                    if (section == 0)
                        PaintMechanic(bounds, "22");
                    else
                        DrawVineSegment(part, cell, bounds);
                    if (!active || labelDrawn || !area.Contains(bounds.center)) continue;
                    var badge = new Rect(Mathf.Clamp(bounds.center.x - 24, area.x, area.xMax - 48),
                        Mathf.Clamp(bounds.center.y - 8, area.y, area.yMax - 16), 48, 16);
                    Fill(badge, new Color32(155, 213, 92, 255));
                    GUI.Label(badge, (section == 0 ? "ROOT " : "VINE ") + part.HitsLeft, counterStyle);
                    labelDrawn = true;
                }
            }
        }
    }

    private void DrawVineSegment(VineSection section, int cell, Rect bounds)
    {
        var x = cell % Size;
        var left = x > 0 && Array.IndexOf(section.Cells, cell - 1) >= 0;
        var right = x < Size - 1 && Array.IndexOf(section.Cells, cell + 1) >= 0;
        var up = Array.IndexOf(section.Cells, cell - Size) >= 0;
        var down = Array.IndexOf(section.Cells, cell + Size) >= 0;
        var corner = left != right && up != down;
        var end = !corner && (left ? 1 : 0) + (right ? 1 : 0) + (up ? 1 : 0) + (down ? 1 : 0) <= 1;
        var angle = corner ? (left ? (up ? 0 : -90) : (up ? 90 : 180))
            : end ? (left ? 0 : right ? 180 : up ? 90 : down ? -90 : 0)
            : up || down ? 90 : 0;
        var previous = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, bounds.center);
        var art = corner || end ? bounds
            : new Rect(bounds.x, bounds.y + bounds.height * .25f, bounds.width, bounds.height * .5f);
        PaintMechanic(art, corner ? "22.2" : end ? "22.1" : "22.3");
        GUI.matrix = previous;
    }
}
