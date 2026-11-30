using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Dictionary<PixelRule, string[]> MapArt = new Dictionary<PixelRule, string[]>
    {
        [PixelRule.Key] = new[]
        {
            ".........", "..III....", ".IGGGI...", ".IG.IGI..", ".IGGGGI..",
            "..IIIGGI.", ".....IGI.", "......II.", "........."
        },
        [PixelRule.Knife] = new[]
        {
            "......II.", ".....IWI.", "....IWWI.", "...IWWI..", "..IWWI...",
            ".IIWI....", "IGII.....", "IGI......", ".I......."
        },
        [PixelRule.Spider] = new[]
        {
            "I.......I", ".I.....I.", "..IIIII..", "IIPIPIPII", "..IIIII..",
            ".IIPIPII.", "I.IIBII.I", ".I.III.I.", "I.......I"
        },
        [PixelRule.Ice] = new[]
        {
            "...ILI...", "..ILWLI..", ".ILWLLLI.", "ILWLBBLLI", "ILWLLBLCI",
            ".ILBLLCI.", "..ILLCI..", "...ICI...", "....I...."
        },
        [PixelRule.Cave] = new[]
        {
            "....I....", "..IIAII..", ".IAAAABI.", ".IABBBBI.", "IAABIBBBI",
            "IABIIIBBI", "IABIOIBBI", "IABIIIBBI", ".IIIIIII."
        },
        [PixelRule.Hidden] = new[]
        {
            ".IIIIIII.", "IAAAAAAAI", "IABBBBBAI", "IABAAAIBI", "IABAIAIBI",
            "IABIAABAI", "IABBBBBAI", "IAAAAAAAI", ".IIIIIII."
        },
        [PixelRule.Big] = new[]
        {
            "IWWWWWWWI", "WIIIIIIIW", "WIAAAAAIW", "WIAAAAAIW", "WIAAAAAIW",
            "WIAAAAAIW", "WIAAAAAIW", "WIIIIIIIW", "IWWWWWWWI"
        },
        [PixelRule.Wood] = new[]
        {
            "IIIIIIIII", "IOAGAGOAI", "IAGGOGAII", "IOGAAGGAI", "IGOAIAGGI",
            "IAGAGGOGI", "IOAGAGGAI", "IAGGOAGAI", "IIIIIIIII"
        },
        [PixelRule.Hammer] = new[]
        {
            "...IIIII.", "..IWWLAI.", ".IWWLLAI.", ".ILLLAI..", "..IIII...",
            "..IAGI...", ".IAGI....", ".IGI.....", "..I......"
        },
        [PixelRule.Vine] = new[]
        {
            "I.EE....I", ".IEE...MI", "..IE..MMI", "...I.MMI.", ".EMMIMM..",
            "IEMMIIM..", "IEMI..IE.", "III...IEE", ".......II"
        },
        [PixelRule.Lake] = new[]
        {
            ".........", ".LL...LL.", "LCCL.LCCL", "...LLL...", ".........",
            "....LL...", "...LCCL..", ".LL....LL", "........."
        }
    };

    private readonly Dictionary<PixelRule, Texture2D> mapTextures = new Dictionary<PixelRule, Texture2D>();
    private readonly List<int> boardOverlays = new List<int>();
    private Texture2D boardTexture;
    private const int TileTexels = 6;
    private Color32[] boardColors;
    private Color32[] lastCellColors;
    private Texture2D pantryWood;
    private bool boardTextureDirty = true;

    private void DrawBoardTexture(Rect area)
    {
        var resolution = Size * TileTexels;
        if (boardTexture == null || boardTexture.width != resolution)
        {
            if (boardTexture != null)
                Destroy(boardTexture);
            boardTexture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            boardColors = new Color32[resolution * resolution];
            lastCellColors = new Color32[board.Length];
            boardTextureDirty = true;
        }
        if (boardTextureDirty)
        {
            boardOverlays.Clear();
            var changed = false;
            for (var cell = 0; cell < board.Length; cell++)
            {
                var owner = PixelOwner(cell);
                var color = board[owner];
                var rule = pixelRules[owner];
                Color32 face =
                    color == Empty && rule != PixelRule.Lake ? Color.clear : GetPixelColor(owner, color);
                if (!lastCellColors[cell].Equals(face))
                {
                    StampBeveledTile(cell, face, resolution);
                    lastCellColors[cell] = face;
                    changed = true;
                }
                if (owner == cell && (rule != PixelRule.Normal || (IsReferenceBoard && pixelHp[cell] > 1)))
                    boardOverlays.Add(cell);
            }
            if (changed)
            {
                boardTexture.SetPixels32(boardColors);
                boardTexture.Apply(false);
            }
            boardTextureDirty = false;
        }
        const int strips = 48;
        for (var strip = 0; strip < strips; strip++)
        {
            var top = strip / (float)strips;
            var bottom = (strip + 1f) / strips;
            var scale = BoardDepthScale((top + bottom) * 0.5f);
            var stripWidth = area.width * scale;
            var bounds = new Rect(area.center.x - stripWidth * 0.5f, area.y + area.height * top,
                stripWidth, area.height / strips + 0.5f);
            GUI.DrawTextureWithTexCoords(bounds, boardTexture,
                new Rect(0, 1f - bottom, 1, 1f / strips), true);
        }
        foreach (var cell in boardOverlays)
        {
            var position = CellPosition(cell);
            var span = pixelRules[cell] == PixelRule.Big ? 2f * CellPitch : CellPitch;
            var bounds = new Rect(position.x, position.y, span * BoardDepthScale((position.y - area.y) / area.height), span);
            DrawMapArt(cell, bounds);
            if (IsReferenceBoard && pixelHp[cell] > 1)
                GUI.Label(bounds, pixelHp[cell].ToString(), centerStyle);
        }
    }

    private void StampBeveledTile(int cell, Color32 face, int resolution)
    {
        var index = ((Size - 1 - cell / Size) * resolution + cell % Size) * TileTexels;
        var light = Color.Lerp(face, Color.white, 0.25f);
        var mid = Color.Lerp(face, Color.white, 0.06f);
        var shade = Color.Lerp(face, Ink, 0.25f);
        var seam = Color.Lerp(face, Ink, 0.53f);
        for (var y = 0; y < TileTexels; y++)
        {
            for (var x = 0; x < TileTexels; x++)
            {
                Color tint = y == 0 || x == TileTexels - 1 ? seam :
                    y == 1 ? shade : y == TileTexels - 1 || x == 0 ? light : mid;
                boardColors[index + y * resolution + x] = face.a == 0 ? face : (Color32)tint;
            }
        }
    }

    private void DrawPantryWood(Rect area)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (pantryWood == null)
        {
            const int width = 240;
            const int height = 384;
            var colors = new Color32[width * height];
            var amber = new Color32(183, 125, 92, 255);
            var maple = new Color32(250, 216, 176, 255);
            for (var y = 0; y < height; y++)
            {
                var lighting = 0.64f + 0.22f * Mathf.Sin(Mathf.PI * y / height);
                for (var x = 0; x < width; x++)
                {
                    var seam = x % 34;
                    var grain = Mathf.Sin(x * 1.93f + 0.8f * Mathf.Sin(y * 0.032f + x * 0.16f));
                    var tone = lighting + 0.075f * Mathf.Sin(x / 34 * 1.8f) + 0.04f * grain;
                    tone += seam == 0 ? -0.25f : seam == 1 ? 0.12f : 0f;
                    colors[y * width + x] = Color.Lerp(amber, maple, tone);
                }
            }
            pantryWood = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            pantryWood.SetPixels32(colors);
            pantryWood.Apply(false, true);
        }
        GUI.DrawTexture(area, pantryWood);
    }

    private void DrawMapArt(int cell, Rect bounds)
    {
        if (Event.current.type != EventType.Repaint || !MapArtVisible(cell))
            return;
        var rule = pixelRules[cell];

        if (!mapTextures.TryGetValue(rule, out var texture))
        {
            var rows = MapArt[rule];
            texture = new Texture2D(rows[0].Length, rows.Length, TextureFormat.RGBA32, false)
            {
                name = rule.ToString(),
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            for (var y = 0; y < rows.Length; y++)
                for (var x = 0; x < rows[y].Length; x++)
                    texture.SetPixel(x, rows.Length - 1 - y, MapDot(rows[y][x]));
            texture.Apply(false, true);
            mapTextures.Add(rule, texture);
        }

        var inset = rule == PixelRule.Big || rule == PixelRule.Lake ? 0f : bounds.width * 0.1f;
        var art = new Rect(bounds.x + inset, bounds.y + inset, bounds.width - 2 * inset, bounds.height - 2 * inset);
        GUI.DrawTexture(art, texture);
        if (rule == PixelRule.Big)
        {
            var readout = new Rect(bounds.x + 4, bounds.y + 5, bounds.width - 8, bounds.height - 10);
            Fill(readout, Paper);
            GUI.Label(readout, pixelHp[cell].ToString(), centerStyle);
        }
        else if (rule == PixelRule.Hidden)
        {
            GUI.Label(bounds, "?", buttonStyle);
        }
    }

    private bool MapArtVisible(int cell)
    {
        var rule = pixelRules[cell];
        return rule != PixelRule.Normal && (rule != PixelRule.Hidden || !IsExposed(cell)) &&
            (!lessonUnlocked || (rule != PixelRule.Wood && rule != PixelRule.Vine));
    }

    private static Color MapDot(char symbol)
    {
        switch (symbol)
        {
            case 'I': return new Color32(35, 28, 43, 255);
            case 'W': return new Color32(255, 251, 226, 255);
            case 'G': return new Color32(255, 209, 93, 255);
            case 'O': return new Color32(236, 145, 64, 255);
            case 'A': return new Color32(181, 128, 97, 255);
            case 'B': return new Color32(115, 79, 90, 255);
            case 'P': return new Color32(235, 110, 141, 255);
            case 'L': return new Color32(200, 243, 248, 255);
            case 'C': return new Color32(91, 185, 212, 255);
            case 'M': return new Color32(145, 211, 107, 255);
            case 'E': return new Color32(51, 134, 72, 255);
            default: return Color.clear;
        }
    }

    private void OnDestroy()
    {
        if (boardTexture != null)
            Destroy(boardTexture);
        if (pantryWood != null)
            Destroy(pantryWood);
        if (aircraftTexture != null)
            Destroy(aircraftTexture);
        foreach (var texture in mapTextures.Values)
            Destroy(texture);
    }
}
