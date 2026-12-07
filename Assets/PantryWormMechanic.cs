using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private sealed class PixelWorm
    {
        public int Head;
        public int Length;
        public readonly List<int> Cells = new List<int>();
    }

    private static Dictionary<int, string> wormProfiles;
    private readonly Dictionary<int, PixelWorm> pixelWorms = new Dictionary<int, PixelWorm>();

    private void ApplyReferenceWorms()
    {
        if (!HasRule("Worm")) return;
        if (wormProfiles == null)
        {
            var asset = Resources.Load<TextAsset>("PantryWorms");
            if (asset == null) throw new InvalidDataException("Campaign worm data is missing.");
            wormProfiles = new Dictionary<int, string>();
            foreach (var row in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = row.Split('|');
                wormProfiles.Add(int.Parse(fields[0]), fields[1]);
            }
        }

        RefreshOutside();
        var headsWithAssignedHp = new List<(int Cell, int Hp)>();
        foreach (var entry in wormProfiles[level].Split(';'))
        {
            var fields = entry.Split(':');
            var originalColor = int.Parse(fields[1]);
            var color = Array.FindIndex(referenceProfile.Colors, item => item.SourceColor == originalColor);
            var head = Empty;
            var best = int.MinValue;
            for (var cell = 0; cell < board.Length; cell++)
            {
                if (board[cell] != color || PixelOwner(cell) != cell || pixelRules[cell] != PixelRule.Normal)
                    continue;
                var score = 0;
                foreach (var neighbor in WormNeighbors(cell))
                    if (board[neighbor] == Empty && !IsWoodCovered(neighbor))
                        score++;
                if (IsExposed(cell) && !IsWoodCovered(cell)) score += 8;
                if (score <= best) continue;
                best = score;
                head = cell;
            }
            if (head == Empty)
                throw new InvalidDataException("Cannot fit a worm head in level " + level);
            AddWorm(head, int.Parse(fields[3]));
            headsWithAssignedHp.Add((head, int.Parse(fields[2])));
        }

        // The Campaign profile already includes every worm's HP. Reserve that
        // exact amount on its head and redistribute only the ordinary HP pool.
        var balances = new int[counts.Length];
        var normals = new int[counts.Length];
        var affected = new bool[counts.Length];
        foreach (var head in headsWithAssignedHp)
        {
            var color = board[head.Cell];
            affected[color] = true;
            balances[color] += pixelHp[head.Cell] - head.Hp;
            pixelHp[head.Cell] = head.Hp;
        }
        for (var cell = 0; cell < board.Length; cell++)
        {
            var color = board[cell];
            if (color == Empty || !affected[color] || !CanRedistributeWormHp(cell)) continue;
            balances[color] += pixelHp[cell];
            normals[color]++;
        }
        for (var color = 0; color < balances.Length; color++)
            if (balances[color] < normals[color] || (normals[color] == 0 && balances[color] != 0))
                throw new InvalidDataException("Worm HP budget mismatch in level " + level);
        for (var cell = 0; cell < board.Length; cell++)
        {
            var color = board[cell];
            if (color == Empty || !affected[color] || !CanRedistributeWormHp(cell)) continue;
            var hp = (balances[color] + normals[color] - 1) / normals[color];
            pixelHp[cell] = hp;
            balances[color] -= hp;
            normals[color]--;
        }
    }

    private bool CanRedistributeWormHp(int cell) => PixelOwner(cell) == cell &&
        (pixelRules[cell] == PixelRule.Normal || pixelRules[cell] == PixelRule.Hidden || pixelRules[cell] == PixelRule.Key);

    private void AddWorm(int head, int length)
    {
        pixelRules[head] = PixelRule.Worm;
        var worm = new PixelWorm { Head = head, Length = Mathf.Clamp(length, 2, 8) };
        pixelWorms.Add(head, worm);
    }

    private IEnumerable<int> WormNeighbors(int cell)
    {
        if (cell % Size > 0) yield return cell - 1;
        if (cell % Size + 1 < Size) yield return cell + 1;
        if (cell >= Size) yield return cell - Size;
        if (cell + Size < board.Length) yield return cell + Size;
    }

    private void ExtendWormBodies()
    {
        if (pixelWorms.Count == 0) return;
        if (pixelOwners == null)
        {
            pixelOwners = new int[board.Length];
            Array.Fill(pixelOwners, Empty);
        }
        foreach (var worm in new List<PixelWorm>(pixelWorms.Values))
        {
            var path = BuildWormPath(worm.Head, worm.Length);
            if (path.Count < worm.Length && !IsWoodCovered(worm.Head))
            {
                var distance = int.MaxValue;
                for (var cell = 0; cell < board.Length; cell++)
                {
                    if (!IsWormBodySpace(cell)) continue;
                    var offset = Math.Abs(cell % Size - worm.Head % Size) +
                        Math.Abs(cell / Size - worm.Head / Size);
                    if (offset >= distance) continue;
                    var candidate = BuildWormPath(cell, worm.Length);
                    if (candidate.Count != worm.Length) continue;
                    path = candidate;
                    distance = offset;
                }
            }

            var color = board[worm.Head];
            var head = path[0];
            if (head != worm.Head)
            {
                pixelRules[head] = PixelRule.Worm;
                pixelHp[head] = pixelHp[worm.Head];
                pixelRules[worm.Head] = PixelRule.Normal;
                pixelHp[worm.Head] = 0;
                board[worm.Head] = Empty;
                pixelWorms.Remove(worm.Head);
                worm.Head = head;
                pixelWorms.Add(head, worm);
            }
            foreach (var cell in path)
            {
                board[cell] = color;
                pixelOwners[cell] = head;
                worm.Cells.Add(cell);
            }
        }
    }

    private List<int> BuildWormPath(int head, int length)
    {
        var path = new List<int>(length) { head };
        while (path.Count < length)
        {
            var next = Empty;
            var best = int.MinValue;
            foreach (var cell in WormNeighbors(path[path.Count - 1]))
            {
                if (!IsWormBodySpace(cell) || path.Contains(cell)) continue;
                var score = 0;
                foreach (var neighbor in WormNeighbors(cell))
                    if (IsWormBodySpace(neighbor) && !path.Contains(neighbor)) score++;
                if (score <= best) continue;
                next = cell;
                best = score;
            }
            if (next == Empty) break;
            path.Add(next);
        }
        return path;
    }

    private bool IsWormBodySpace(int cell) => board[cell] == Empty && pixelRules[cell] == PixelRule.Normal &&
        !IsWoodCovered(cell) && !IsCaveCovered(cell);

    private void RemoveWorm(int head)
    {
        var worm = pixelWorms[head];
        foreach (var cell in worm.Cells)
        {
            board[cell] = Empty;
            pixelOwners[cell] = Empty;
        }
        pixelWorms.Remove(head);
    }

    private void DrawWorms(Rect area)
    {
        foreach (var worm in pixelWorms.Values)
        {
            var color = GetPixelColor(worm.Head, board[worm.Head]);
            foreach (var cell in worm.Cells)
            {
                var point = CellPosition(cell);
                var width = CellPitch;
                var bounds = new Rect(point.x, point.y, width, CellPitch);
                if (!area.Overlaps(bounds)) continue;
                var head = cell == worm.Head;
                PaintMechanic(bounds, head ? "23" : cell == worm.Cells[worm.Cells.Count - 1] ? "23.2" : "23.1", color);
                if (!head) continue;
                GUI.Label(bounds, pixelHp[cell].ToString(), centerStyle);
            }
        }
    }
}
