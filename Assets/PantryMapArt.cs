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
    private const int TileTexels = 8;
    private Color32[] boardColors;
    private Color32[] lastCellColors;
    private Texture2D skyBackground;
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
            var viewX = boardView.x / Size;
            var viewY = boardView.y / Size;
            var viewSize = boardView.width / Size;
            GUI.DrawTextureWithTexCoords(bounds, boardTexture,
                new Rect(viewX, 1f - viewY - bottom * viewSize, viewSize, viewSize / strips), true);
        }
        foreach (var cell in boardOverlays)
        {
            var position = CellPosition(cell);
            var width = pixelRules[cell] == PixelRule.Big ? (bigWidths != null ? bigWidths[cell] : 2) : 1;
            var height = pixelRules[cell] == PixelRule.Big ? (bigHeights != null ? bigHeights[cell] : 2) : 1;
            var bounds = new Rect(position.x, position.y, width * CellPitch * BoardDepthScale((position.y - area.y) / area.height), height * CellPitch);
            DrawMapArt(cell, bounds);
            if (!IsHiddenKeyConcealed(cell) && (pixelRules[cell] == PixelRule.Ice ||
                (IsReferenceBoard && pixelRules[cell] != PixelRule.Big && pixelHp[cell] > 1)))
                GUI.Label(bounds, pixelHp[cell].ToString(), centerStyle);
        }
        foreach (var wood in woodBarriers)
        {
            if (wood.Hp <= 0) continue;
            var position = CellPosition(wood.Anchor);
            var width = wood.Width * CellPitch * BoardDepthScale((position.y - area.y) / area.height);
            var height = wood.Height * CellPitch;
            var bounds = new Rect(position.x, position.y, width, height);
            Fill(bounds, new Color32(92, 48, 28, 255));
            var edge = Mathf.Max(1f, Mathf.Min(width, height) * 0.06f);
            Fill(new Rect(bounds.x + edge, bounds.y + edge, Mathf.Max(0, width - 2 * edge), Mathf.Max(0, height - 2 * edge)),
                new Color32(169, 101, 51, 255));
            for (var stripe = 1; stripe < 4; stripe++)
                Fill(new Rect(bounds.x + edge, bounds.y + height * stripe / 4f, Mathf.Max(0, width - 2 * edge), Mathf.Max(1f, edge * 0.5f)),
                    new Color32(126, 70, 35, 255));
            GUI.Label(bounds, wood.Hp.ToString(), centerStyle);
        }
        DrawPixelCaves(area);
        DrawIceCovers(area);
    }

    private void StampBeveledTile(int cell, Color32 face, int resolution)
    {
        var index = ((Size - 1 - cell / Size) * resolution + cell % Size) * TileTexels;
        var light = Color.Lerp(face, Color.white, 0.42f);
        var mid = Color.Lerp(face, Color.white, 0.08f);
        var shade = Color.Lerp(face, Ink, 0.32f);
        var seam = Color.Lerp(face, Ink, 0.56f);
        for (var y = 0; y < TileTexels; y++)
        {
            for (var x = 0; x < TileTexels; x++)
            {
                Color tint = y == 0 || x == TileTexels - 1 ? seam :
                    y <= 2 || x == TileTexels - 2 ? shade :
                    y == TileTexels - 1 || x == 0 ? light : mid;
                boardColors[index + y * resolution + x] = face.a == 0 ? face : (Color32)tint;
            }
        }
    }

    private void DrawSkyBackground(Rect area)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (skyBackground == null)
            skyBackground = Resources.Load<Texture2D>("PantrySkyBackground");
        if (skyBackground != null)
            GUI.DrawTexture(area, skyBackground, ScaleMode.ScaleAndCrop, true);
        else
            Fill(area, new Color32(156, 218, 239, 255));
    }

    private void DrawMapArt(int cell, Rect bounds)
    {
        if (Event.current.type != EventType.Repaint || !MapArtVisible(cell))
            return;
        var rule = DisplayPixelRule(cell);

        if (rule == PixelRule.Big)
        {
            var color = GetPixelColor(cell, board[cell]);
            Fill(bounds, Color.Lerp(color, Ink, 0.55f));
            var edge = Mathf.Max(1f, Mathf.Min(bounds.width, bounds.height) * 0.09f);
            Fill(new Rect(bounds.x + edge, bounds.y + edge, Mathf.Max(0f, bounds.width - 2 * edge),
                Mathf.Max(0f, bounds.height - 2 * edge)), Color.Lerp(color, Color.white, 0.08f));
            Fill(new Rect(bounds.x + edge, bounds.y + edge, Mathf.Max(0f, bounds.width - 2 * edge), edge),
                Color.Lerp(color, Color.white, 0.5f));
            GUI.Label(bounds, pixelHp[cell].ToString(), centerStyle);
            return;
        }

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
        if (rule == PixelRule.Key && campaignKeyColors != null &&
            cell < campaignKeyColors.Length && campaignKeyColors[cell] >= 0)
        {
            var mark = Mathf.Max(2f, bounds.width * 0.35f);
            Fill(new Rect(bounds.xMax - mark, bounds.y, mark, mark), KeyMarkerColor(campaignKeyColors[cell]));
        }
        if (rule == PixelRule.Hidden)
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

    private static Color KeyMarkerColor(int code)
    {
        return Color.HSVToRGB(Mathf.Repeat(code * 0.61803399f, 1f), 0.8f, 0.95f);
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
        if (aircraftTexture != null)
            Destroy(aircraftTexture);
        foreach (var texture in mapTextures.Values)
            Destroy(texture);
    }
}
