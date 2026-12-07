using UnityEngine;

public sealed partial class PantryGameplay
{
    private void AddColorGates((int Code, int[] Switches, int[] Covered)[] gates)
    {
        if (gates == null) return;
        if (caveCoveredCells == null) caveCoveredCells = new bool[board.Length];
        foreach (var gate in gates)
        {
            var pixels = new StoredCavePixel[gate.Covered.Length];
            for (var index = 0; index < pixels.Length; index++)
            {
                var cell = gate.Covered[index];
                pixels[index] = new StoredCavePixel
                {
                    Cell = cell, Color = board[cell], Hp = pixelHp[cell], Rule = pixelRules[cell]
                };
                caveCoveredCells[cell] = true;
                board[cell] = Empty;
                pixelHp[cell] = 0;
            }
            pixelCaves.Add(new PixelCave
            {
                Anchor = gate.Covered[0], Pixels = pixels, Blockers = gate.Switches, GateCode = gate.Code
            });
        }
    }

    private void DrawColorGate(PixelCave gate, Rect area)
    {
        var color = BlockColor(gate.GateCode.Value);
        var steel = Color.Lerp(Ink, color, 0.35f);
        var pitch = CellPitch;
        foreach (var pixel in gate.Pixels)
        {
            var point = CellPosition(pixel.Cell);
            PaintMechanic(new Rect(point.x, point.y, pitch, pitch), "29", color);
        }

        var code = (gate.GateCode.Value + 1).ToString();
        foreach (var cell in gate.Blockers)
        {
            if (board[cell] == Empty) continue;
            var point = CellPosition(cell);
            var edge = Mathf.Max(1f, pitch * 0.12f);
            var tile = new Rect(point.x + edge, point.y + edge, pitch - 2 * edge, pitch - 2 * edge);
            PaintMechanic(tile, "29", color);
            GUI.Label(tile, code, counterStyle);
        }

        var anchor = CellPosition(gate.Anchor);
        var badgeWidth = 54f;
        var badge = new Rect(Mathf.Clamp(anchor.x + pitch - badgeWidth * 0.5f, area.x, area.xMax - badgeWidth),
            Mathf.Clamp(anchor.y + pitch - 8f, area.y, area.yMax - 16f), badgeWidth, 16f);
        Fill(badge, steel);
        GUI.Label(badge, code + "  |  " + CaveBlockersRemaining(gate), buttonStyle);
    }
}
