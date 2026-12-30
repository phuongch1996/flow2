using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private Texture2D boardTexture;
    private readonly List<int> boardOverlays = new List<int>();
    private const int TileTexels = 16;
    private const int BrickFrontTexels = TileTexels / 3;
    private const float BrickDepth = (float)BrickFrontTexels / TileTexels;
    private const float ExposedBrickFrontHeight = 0.525f;
    private const float BrickCornerBevel = 0.125f;
    private static Texture2D brickEffectTexture;
    private static readonly Color BrickShadow = new Color32(13, 17, 23, 255);
    private Color32[] boardColors;
    private Color32[] cellColors;
    private Color32[] lastCellColors;
    private byte[] brickBevelMask;
    private float brickBevelTexels;
    private float brickPartialBevelTint;
    private bool boardTextureStyleDirty;
    private PantrySpaceArt missionArt;
    private Color32[] artworkPalette;
    private Texture2D previewTexture;
    private Color32[] previewPixels;
    private Rect previewUV;
    private bool LargeSpaceArtwork => IsReferenceBoard &&
        (PantryLargeSpaceLevels.Contains(level) || PantryFullFrameLevels.HasTransparency(level));

    private void CaptureBoardPreview()
    {
        if (previewPixels == null || previewPixels.Length != board.Length)
            previewPixels = new Color32[board.Length];
        for (int i = 0; i < board.Length; i++)
        {
            int owner = PixelOwner(i), color = board[owner];
            previewPixels[(Size - 1 - i / Size) * Size + i % Size] =
                color == Empty && pixelRules[owner] != PixelRule.Lake ? Color.clear :
                LargeSpaceArtwork && pixelRules[owner] == PixelRule.Hidden ? BlockColor(color) : GetPixelColor(owner, color);
        }
        // Include the stored subjects of caves, gates, crates and collectors in
        // the complete picture even when every target starts behind a gate.
        foreach (var cave in pixelCaves)
            foreach (var pixel in cave.Pixels)
                previewPixels[(Size - 1 - pixel.Cell / Size) * Size + pixel.Cell % Size] = BlockColor(pixel.Color);
        previewUV = new Rect(boardView.xMin / Size, 1f - boardView.yMax / Size,
            boardView.width / Size, boardView.height / Size);
        previewDirty = true;
    }

    private bool previewDirty;

    private static Rect BoardFrameBounds(Rect bounds) =>
        new Rect(bounds.x - 6, bounds.y - 6, bounds.width + 12, bounds.height + 12);

    private void DrawBoardFrame(Rect bounds, bool shadow = false)
    {
        if (Event.current.type != EventType.Repaint) return;
        var frame = BoardFrameBounds(bounds);
        if (shadow)
            DrawArtShadow(frame, Texture2D.whiteTexture, ScaleMode.StretchToFill, 7f, 1.5f);
        PaintPopupLayer(frame, new Color32(88, 105, 156, 255), 7f);
        DrawGameplaySky(bounds, true);
    }

    private void DrawBoardPreview(Rect bounds)
    {
        if (Event.current.type != EventType.Repaint || previewPixels == null) return;
        if (previewTexture == null || previewTexture.width != Size)
        {
            if (previewTexture != null) Destroy(previewTexture);
            previewTexture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        }
        if (previewDirty)
        {
            previewTexture.SetPixels32(previewPixels);
            previewTexture.Apply(false);
            previewDirty = false;
        }
        DrawGridTexture(bounds, previewTexture, previewUV);
    }

    // Leave the frame margin empty if the fitted view extends beyond the texture.
    private static void DrawGridTexture(Rect bounds, Texture2D texture, Rect uv)
    {
        var clipped = Rect.MinMaxRect(Mathf.Clamp01(uv.xMin), Mathf.Clamp01(uv.yMin),
            Mathf.Clamp01(uv.xMax), Mathf.Clamp01(uv.yMax));
        if (clipped != uv)
        {
            bounds = new Rect(bounds.x + (clipped.xMin - uv.xMin) * bounds.width / uv.width,
                bounds.y + (uv.yMax - clipped.yMax) * bounds.height / uv.height,
                bounds.width * clipped.width / uv.width, bounds.height * clipped.height / uv.height);
        }
        GUI.DrawTextureWithTexCoords(bounds, texture, clipped, true);
    }
    private bool boardTextureDirty = true;

    private void UpdateBrickTileStyle(float physicalCellPitch)
    {
        // A fixed one-texel bevel falls between screen samples on dense maps.
        // Aim for 0.65 display pixels per edge while keeping a visible flat top.
        float width = Mathf.Clamp(TileTexels * .65f / Mathf.Max(physicalCellPitch, .5f),
            1f, TileTexels * .25f);
        if (brickBevelMask != null && Mathf.Approximately(width, brickBevelTexels)) return;
        brickBevelTexels = width;
        brickPartialBevelTint = 1f - .10f * (width - Mathf.Floor(width));
        if (brickBevelMask == null) brickBevelMask = new byte[TileTexels * TileTexels];
        for (int y = 0; y < TileTexels; y++)
        for (int x = 0; x < TileTexels; x++)
        {
            int inset = Mathf.Min(Mathf.Min(x, TileTexels - 1 - x), Mathf.Min(y, TileTexels - 1 - y));
            float coverage = Mathf.Clamp01(width - inset);
            brickBevelMask[y * TileTexels + x] = coverage >= 1f ? (byte)1 : coverage > 0f ? (byte)2 : (byte)0;
        }
        boardTextureStyleDirty = true;
        boardTextureDirty = true;
    }

    private void UpdateBoardTexture()
    {
        if (brickBevelMask == null) UpdateBrickTileStyle(TileTexels);
        var resolution = Size * TileTexels;
        if (boardTexture == null || boardTexture.width != resolution)
        {
            if (boardTexture != null)
                Destroy(boardTexture);
            boardTexture = new Texture2D(resolution, resolution + BrickFrontTexels, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            boardColors = new Color32[boardTexture.width * boardTexture.height];
            cellColors = new Color32[board.Length];
            lastCellColors = new Color32[board.Length];
            boardTextureDirty = true;
            boardTextureStyleDirty = true;
        }
        if (boardTextureDirty)
        {
            // Also update textures retained by an editor hot reload.
            boardTexture.filterMode = FilterMode.Bilinear;
            boardOverlays.Clear();
            var changed = false;
            for (var cell = 0; cell < board.Length; cell++)
            {
                var owner = PixelOwner(cell);
                var color = board[owner];
                var rule = pixelRules[owner];
                cellColors[cell] =
                    color == Empty && rule != PixelRule.Lake ? Color.clear : GetPixelColor(owner, color);
                if (owner == cell && (rule != PixelRule.Normal || (IsReferenceBoard && !LargeSpaceArtwork && pixelHp[cell] > 1)))
                    boardOverlays.Add(cell);
            }
            for (int cell = 0; cell < board.Length; cell++)
            {
                int above = cell - Size;
                var upperFace = above >= 0 ? cellColors[above] : default;
                bool frontChanged = cellColors[cell].a == 0 && above >= 0 && !upperFace.Equals(lastCellColors[above]);
                if (!boardTextureStyleDirty && cellColors[cell].Equals(lastCellColors[cell]) && !frontChanged) continue;
                StampBrickTile(cell, cellColors[cell], upperFace, resolution);
                changed = true;
            }
            (lastCellColors, cellColors) = (cellColors, lastCellColors);
            if (changed)
            {
                boardTexture.SetPixels32(boardColors);
                boardTexture.Apply(false);
            }
            boardTextureStyleDirty = false;
            boardTextureDirty = false;
        }
    }

    private void DrawBoardTexture(Rect area)
    {
        var guiMatrix = GUI.matrix;
        float pixelScale = Mathf.Min(guiMatrix.MultiplyVector(Vector3.right).magnitude,
            guiMatrix.MultiplyVector(Vector3.up).magnitude);
        UpdateBrickTileStyle(CellPitch * pixelScale);
        UpdateBoardTexture();
        // Draw the grid in one pass so fractional screen scaling cannot open seams between strips.
        float textureRows = boardTexture.height / (float)TileTexels;
        var uv = new Rect(boardView.xMin / Size, 1f - boardView.yMax / textureRows,
            boardView.width / Size, boardView.height / textureRows);
        // Sample the raised tiles behind themselves so the shadow only shows on open ground.
        float drop = Mathf.Clamp(CellPitch * .16f, .7f, 2.5f);
        var shadowOffset = new Vector2(-.6f * drop * uv.width / area.width, drop * uv.height / area.height);
        var previous = GUI.color;
        void DrawShadow(float distance, float opacity)
        {
            var shadowUV = uv;
            shadowUV.position += shadowOffset * distance;
            GUI.color = previous * new Color(.16f, .22f, .32f, opacity);
            DrawGridTexture(area, boardTexture, shadowUV);
        }
        DrawShadow(1.9f, .10f);
        DrawShadow(1f, .19f);
        GUI.color = previous;
        DrawGridTexture(area, boardTexture, uv);
        foreach (var cell in boardOverlays)
        {
            var position = CellPosition(cell);
            var multiCell = pixelRules[cell] == PixelRule.Big || pixelRules[cell] == PixelRule.FortressCore;
            var width = multiCell ? (bigWidths != null ? bigWidths[cell] : 2) : 1;
            var height = multiCell ? (bigHeights != null ? bigHeights[cell] : 2) : 1;
            var bounds = new Rect(position.x, position.y, width * CellPitch, height * CellPitch);
            DrawMapArt(cell, bounds);
            if (pixelRules[cell] != PixelRule.Worm && pixelRules[cell] != PixelRule.Crate && pixelRules[cell] != PixelRule.Armor &&
                !IsHiddenKeyConcealed(cell) && (pixelRules[cell] == PixelRule.Ice ||
                (IsReferenceBoard && !LargeSpaceArtwork && !multiCell && pixelHp[cell] > 1)))
                GUI.Label(bounds, pixelHp[cell].ToString(), centerStyle);
        }
        foreach (var wood in woodBarriers)
        {
            if (wood.Hp <= 0) continue;
            var position = CellPosition(wood.Anchor);
            var width = wood.Width * CellPitch;
            var height = wood.Height * CellPitch;
            var bounds = new Rect(position.x, position.y, width, height);
            PaintMechanic(bounds, "12.1");
            GUI.Label(bounds, wood.Hp.ToString(), centerStyle);
        }
        DrawPixelCaves(area);
        DrawIceCovers(area);
        DrawVines(area);
        DrawWorms(area);
        DrawSymmetricPixels(area);
        DrawFortressGuards(area);
    }

    private static Vector2[] CreateImpactLighting(float reflectionStrength)
    {
        var lighting = new Vector2[TileTexels * TileTexels];
        const float antialias = TileTexels;
        const float frontHeight = ExposedBrickFrontHeight;
        for (var y = 0; y < TileTexels; y++)
        {
            for (var x = 0; x < TileTexels; x++)
            {
                var u = (x + 0.5f) / TileTexels;
                var v = (y + 0.5f) / TileTexels;
                // The brick bodies reach the cell boundaries so neighboring colors meet.
                var body = ChamferedBrickDistance(u - 0.5f, v - 0.5f, 0.5f, 0.5f, BrickCornerBevel);
                const float topEdge = 0.978f;
                var topHalfHeight = (topEdge - frontHeight) * 0.5f;
                var topX = u - 0.5f;
                var topY = v - (frontHeight + topHalfHeight);
                var top = ChamferedBrickDistance(topX, topY, 0.463f, topHalfHeight, BrickCornerBevel);
                var bodyCoverage = Mathf.Clamp01(0.5f - body * antialias);
                var topCoverage = Mathf.Clamp01(0.5f - top * antialias);

                var frontDepth = Mathf.Clamp01(v / ExposedBrickFrontHeight);
                var frontLight = Mathf.Lerp(-0.35f, -0.19f, frontDepth);
                var lightDirection = Mathf.Clamp01(0.55f + topY * 2.1f);
                var sideLight = Mathf.Lerp(-0.20f, -0.09f, lightDirection);
                var verticalFace = Mathf.Lerp(frontLight, sideLight,
                    Mathf.Clamp01((v - frontHeight) * antialias));
                // Broad reflected light follows the convex surface toward the rounded rim.
                var surfaceX = topX / 0.463f;
                var surfaceY = topY / topHalfHeight;
                var curvature = Mathf.Clamp01(1f - surfaceX * surfaceX - surfaceY * surfaceY);
                var reflectedY = surfaceY - 0.48f + 0.22f * surfaceX * surfaceX;
                var reflection = Mathf.Exp(-3.8f * surfaceX * surfaceX - 13f * reflectedY * reflectedY);
                var surfaceLight = 0.015f + lightDirection * 0.1f + curvature * 0.1f + reflection * reflectionStrength;
                var rim = Mathf.Clamp01(1f + top * 9f) * topCoverage;
                var rimLight = Mathf.Lerp(-0.09f, 0.23f, lightDirection);
                var frontLip = Mathf.Clamp01(1f - Mathf.Abs(v - frontHeight) * antialias * 0.65f);
                var shade = Mathf.Lerp(verticalFace, surfaceLight, topCoverage) + rim * rimLight +
                    frontLip * topCoverage * 0.06f;
                var lowerShadow = 1f - Mathf.SmoothStep(0f, 1f, v / 0.28f);
                var leftShadow = 1f - Mathf.SmoothStep(0f, 1f, u / 0.20f);
                var rightShadow = 1f - Mathf.SmoothStep(0f, 1f, (1f - u) / 0.20f);
                shade -= Mathf.Max(0.07f * lowerShadow, 0.04f * Mathf.Max(leftShadow, rightShadow));
                lighting[y * TileTexels + x] = new Vector2(shade, bodyCoverage);
            }
        }
        return lighting;
    }

    private static float ChamferedBrickDistance(float x, float y, float halfWidth, float halfHeight, float bevel)
    {
        var dx = Mathf.Abs(x) - halfWidth;
        var dy = Mathf.Abs(y) - halfHeight;
        return Mathf.Max(Mathf.Max(dx, dy), (dx + dy + bevel) * 0.7071068f);
    }

    private static float RoundedBrickDistance(float x, float y, float halfWidth, float halfHeight, float radius)
    {
        var dx = Mathf.Abs(x) - halfWidth + radius;
        var dy = Mathf.Abs(y) - halfHeight + radius;
        var outsideX = Mathf.Max(0f, dx);
        var outsideY = Mathf.Max(0f, dy);
        return Mathf.Sqrt(outsideX * outsideX + outsideY * outsideY) +
            Mathf.Min(0f, Mathf.Max(dx, dy)) - radius;
    }

    private static Color32 ShadeBrick(Color face, Vector2 lighting)
    {
        var shaded = lighting.x >= 0f
            ? Color.Lerp(face, Color.white, lighting.x)
            : Color.Lerp(face, BrickShadow, -lighting.x);
        shaded.a = face.a * lighting.y;
        return shaded;
    }

    private void StampBrickTile(int cell, Color32 face, Color32 upperFace, int resolution)
    {
        int row = cell / Size;
        int offset = ((Size - 1 - row) * TileTexels + BrickFrontTexels) * resolution + cell % Size * TileTexels;
        static Color32 Tint(Color32 c, float intensity) => new Color32((byte)Mathf.RoundToInt(c.r * intensity),
            (byte)Mathf.RoundToInt(c.g * intensity), (byte)Mathf.RoundToInt(c.b * intensity), c.a);

        // Every top occupies its exact grid square. Depth projects only into the space below it.
        void StampFront(int bottom, Color32 pigment)
        {
            var front = Tint(pigment, .79f);
            var baseEdge = Tint(pigment, .73f);
            for (int y = 0; y < BrickFrontTexels; y++)
                System.Array.Fill(boardColors, y == 0 ? baseEdge : front, bottom + y * resolution, TileTexels);
        }

        if (face.a == 0)
        {
            for (int y = 0; y < TileTexels; y++)
                System.Array.Clear(boardColors, offset + y * resolution, TileTexels);
            if (upperFace.a != 0)
                StampFront(offset + (TileTexels - BrickFrontTexels) * resolution, upperFace);
        }
        else
        {
            var bevel = Tint(face, .90f);
            var partialBevel = Tint(face, brickPartialBevelTint);
            for (int y = 0; y < TileTexels; y++)
            for (int x = 0; x < TileTexels; x++)
            {
                byte edge = brickBevelMask[y * TileTexels + x];
                boardColors[offset + y * resolution + x] = edge == 1 ? bevel : edge == 2 ? partialBevel : face;
            }
        }
        if (row == Size - 1) StampFront(offset - BrickFrontTexels * resolution, face);
    }

    private static void DrawBrickEffect(Rect bounds, Color color)
    {
        if (brickEffectTexture == null)
        {
            brickEffectTexture = new Texture2D(TileTexels, TileTexels, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var lighting = CreateImpactLighting(reflectionStrength: 0.30f);
            var colors = new Color32[lighting.Length];
            for (var i = 0; i < colors.Length; i++)
                colors[i] = ShadeBrick(new Color(0.83f, 0.83f, 0.83f), lighting[i]);
            brickEffectTexture.SetPixels32(colors);
            brickEffectTexture.Apply(false, true);
        }
        var previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(bounds, brickEffectTexture);
        GUI.color = previous;
    }

    private void DrawMapArt(int cell, Rect bounds)
    {
        if (Event.current.type != EventType.Repaint || !MapArtVisible(cell))
            return;
        var rule = DisplayPixelRule(cell);

        if (rule == PixelRule.FortressCore)
        {
            DrawFortressCore(cell, bounds);
            return;
        }
        if (rule == PixelRule.Bomb)
        {
            DrawPixelBomb(cell, bounds);
            return;
        }
        if (rule == PixelRule.Armor)
        {
            DrawPixelArmor(cell, bounds);
            return;
        }
        if (rule == PixelRule.Big)
        {
            PaintMechanic(bounds, "7", BlockColor(board[cell]));
            ArtText(bounds, pixelHp[cell].ToString(), Mathf.Clamp(Mathf.RoundToInt(bounds.height * .4f), 10, 20),
                Color.white, Ink);
            return;
        }

        var name = rule switch
        {
            PixelRule.Hidden => "3",
            PixelRule.Key => pixelRules[cell] == PixelRule.HiddenKey ? "21" : "4",
            PixelRule.Knife => "20.1",
            PixelRule.Spider => "16.1",
            PixelRule.Ice => "19.1",
            PixelRule.Cave => "13",
            PixelRule.Wood => "12.1",
            PixelRule.Hammer => "12",
            PixelRule.Lake => "18",
            _ => null
        };
        PaintMechanic(bounds, name, rule == PixelRule.Key && name == "4" ? GetPixelColor(cell, board[cell]) : null);
        if (rule == PixelRule.Key && campaignKeyColors != null &&
            cell < campaignKeyColors.Length && campaignKeyColors[cell] >= 0)
        {
            var mark = Mathf.Max(2f, bounds.width * 0.35f);
            Fill(new Rect(bounds.xMax - mark, bounds.y, mark, mark), KeyMarkerColor(campaignKeyColors[cell]));
        }
    }

    private bool MapArtVisible(int cell)
    {
        var rule = pixelRules[cell];
        return rule != PixelRule.Normal && rule != PixelRule.Worm && rule != PixelRule.Crate && rule != PixelRule.Symmetric &&
            (rule != PixelRule.Hidden || !IsExposed(cell)) &&
            (!lessonUnlocked || rule != PixelRule.Wood);
    }

    private static Color KeyMarkerColor(int code)
    {
        return Color.HSVToRGB(Mathf.Repeat(code * 0.61803399f, 1f), 0.8f, 0.95f);
    }

    private void OnDestroy()
    {
        if (activeInstance == this)
            activeInstance = null;
        if (homeCometTexture != null) Destroy(homeCometTexture);
        if (driftingStars != null) Destroy(driftingStars);
        if (boardTexture != null)
            Destroy(boardTexture);
        if (previewTexture != null) Destroy(previewTexture);
        foreach (var texture in aircraftTextures)
            if (texture != null)
                Destroy(texture);
        if (aircraftCanopyTexture != null)
            Destroy(aircraftCanopyTexture);
        ReleaseMechanicColors();
    }
}
