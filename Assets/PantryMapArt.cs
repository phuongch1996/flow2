using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private Texture2D boardTexture;
    private readonly List<int> boardOverlays = new List<int>();
    private const int TileTexels = 16;
    private const float ExposedBrickFrontHeight = 0.525f;
    private const float BrickCornerBevel = 0.125f;
    [System.Flags]
    private enum BrickNeighbors : byte
    {
        None = 0,
        Left = 1,
        Right = 2,
        Above = 4,
        Below = 8,
        BelowLeft = 16,
        BelowRight = 32
    }

    private static readonly Vector2[][] BrickLightingByNeighbors = CreateBrickLightingVariants();
    private static Texture2D brickEffectTexture;
    private static readonly Color BrickShadow = new Color32(13, 17, 23, 255);
    private Color32[] boardColors;
    private Color32[] lastCellColors;
    private BrickNeighbors[] lastCellNeighbors;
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
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            boardColors = new Color32[resolution * resolution];
            lastCellColors = new Color32[board.Length];
            lastCellNeighbors = new BrickNeighbors[board.Length];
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
                var neighbors = face.a > 0 ? GetBrickNeighbors(cell) : BrickNeighbors.None;
                if (!lastCellColors[cell].Equals(face) || lastCellNeighbors[cell] != neighbors)
                {
                    StampBrickTile(cell, face, resolution, BrickLightingByNeighbors[(int)neighbors], neighbors);
                    lastCellColors[cell] = face;
                    lastCellNeighbors[cell] = neighbors;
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
        // Draw the grid in one pass so fractional screen scaling cannot open seams between strips.
        var uv = new Rect(boardView.xMin / Size, 1f - boardView.yMax / Size,
            boardView.width / Size, boardView.height / Size);
        // Offset the shared silhouette so shadows follow the artwork without seams between pixels.
        var shadowDrop = Mathf.Clamp(CellPitch * .14f, .65f, 3f);
        var shadowUV = uv;
        shadowUV.y += uv.height * shadowDrop / area.height;
        shadowUV.height -= uv.height * shadowDrop / area.height;
        var shadowBounds = Rect.MinMaxRect(area.x, area.y + shadowDrop, area.xMax, area.yMax);
        var previousColor = GUI.color;
        GUI.color = previousColor * new Color(.18f, .12f, .23f, .30f);
        GUI.DrawTextureWithTexCoords(shadowBounds, boardTexture, shadowUV, true);
        GUI.color = previousColor;
        GUI.DrawTextureWithTexCoords(area, boardTexture, uv, true);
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
                (IsReferenceBoard && !multiCell && pixelHp[cell] > 1)))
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

    private bool IsDrawnBrick(int cell)
    {
        var owner = PixelOwner(cell);
        return board[owner] != Empty || pixelRules[owner] == PixelRule.Lake;
    }

    private BrickNeighbors GetBrickNeighbors(int cell)
    {
        var x = cell % Size;
        var below = cell + Size;
        var hasRowBelow = below < board.Length;
        var neighbors = BrickNeighbors.None;
        if (cell >= Size && IsDrawnBrick(cell - Size))
            neighbors |= BrickNeighbors.Above;
        if (hasRowBelow && IsDrawnBrick(below))
            neighbors |= BrickNeighbors.Below;
        if (x > 0 && IsDrawnBrick(cell - 1))
        {
            neighbors |= BrickNeighbors.Left;
            if (hasRowBelow && IsDrawnBrick(below - 1))
                neighbors |= BrickNeighbors.BelowLeft;
        }
        if (x + 1 < Size && IsDrawnBrick(cell + 1))
        {
            neighbors |= BrickNeighbors.Right;
            if (hasRowBelow && IsDrawnBrick(below + 1))
                neighbors |= BrickNeighbors.BelowRight;
        }
        return neighbors;
    }

    private static Vector2[][] CreateBrickLightingVariants()
    {
        var variants = new Vector2[64][];
        for (var index = 0; index < variants.Length; index++)
            variants[index] = CreateBrickLighting((BrickNeighbors)index, reflectionStrength: 0.18f);
        return variants;
    }

    private static Vector2[] CreateBrickLighting(BrickNeighbors neighbors, float reflectionStrength)
    {
        var lighting = new Vector2[TileTexels * TileTexels];
        const float antialias = TileTexels;
        var hasLeft = (neighbors & BrickNeighbors.Left) != 0;
        var hasRight = (neighbors & BrickNeighbors.Right) != 0;
        var hasFront = (neighbors & BrickNeighbors.Below) == 0;
        var frontHeight = hasFront ? ExposedBrickFrontHeight : 0f;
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
                var verticalFace = frontHeight == 0f ? sideLight : Mathf.Lerp(frontLight, sideLight,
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
                var frontLip = frontHeight == 0f ? 0f :
                    Mathf.Clamp01(1f - Mathf.Abs(v - frontHeight) * antialias * 0.65f);
                var shade = Mathf.Lerp(verticalFace, surfaceLight, topCoverage) + rim * rimLight +
                    frontLip * topCoverage * 0.06f;
                var lowerShadow = hasFront ? 1f - Mathf.SmoothStep(0f, 1f, v / 0.28f) : 0f;
                var leftShadow = hasLeft ? 0f : 1f - Mathf.SmoothStep(0f, 1f, u / 0.20f);
                var rightShadow = hasRight ? 0f : 1f - Mathf.SmoothStep(0f, 1f, (1f - u) / 0.20f);
                shade -= Mathf.Max(0.07f * lowerShadow, 0.04f * Mathf.Max(leftShadow, rightShadow));
                // Adjacent colors share the same lighting at their border. Keep the bevel on exposed edges.
                const float joinedTopLight = 0.11f;
                var joinedFrontLight = Mathf.Lerp(-0.31f, joinedTopLight, Mathf.SmoothStep(0f, 1f, frontDepth));
                var left = hasLeft ? JoinedBrickEdge(x) : 0f;
                var right = hasRight ? JoinedBrickEdge(TileTexels - 1 - x) : 0f;
                var topJoin = (neighbors & BrickNeighbors.Above) != 0 ? JoinedBrickEdge(TileTexels - 1 - y) : 0f;
                var bottomJoin = (neighbors & BrickNeighbors.Below) != 0 ? JoinedBrickEdge(y) : 0f;
                var leftLight = hasFront && (neighbors & BrickNeighbors.BelowLeft) == 0 ? joinedFrontLight : joinedTopLight;
                var rightLight = hasFront && (neighbors & BrickNeighbors.BelowRight) == 0 ? joinedFrontLight : joinedTopLight;
                shade = Mathf.Lerp(shade, leftLight, left);
                shade = Mathf.Lerp(shade, rightLight, right);
                var verticalJoin = Mathf.Max(topJoin, bottomJoin);
                shade = Mathf.Lerp(shade, joinedTopLight, verticalJoin);
                var join = Mathf.Max(verticalJoin, Mathf.Max(left, right));
                shade -= (1f - bodyCoverage) * join * 0.06f;
                bodyCoverage = Mathf.Lerp(bodyCoverage, 1f, join);
                lighting[y * TileTexels + x] = new Vector2(shade, bodyCoverage);
            }
        }
        return lighting;
    }

    private static float JoinedBrickEdge(int distanceInTexels) =>
        1f - Mathf.SmoothStep(0f, 1f, distanceInTexels / 3f);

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

    private void StampBrickTile(int cell, Color32 face, int resolution, Vector2[] lighting, BrickNeighbors neighbors)
    {
        var source = face.a > 0 ? GetPixelSprite(face) : null;
        var index = ((Size - 1 - cell / Size) * resolution + cell % Size) * TileTexels;
        for (var y = 0; y < TileTexels; y++)
        {
            for (var x = 0; x < TileTexels; x++)
                boardColors[index + y * resolution + x] = face.a == 0
                    ? Color.clear : StampPixelColor(source, x, y, lighting[y * TileTexels + x], face, neighbors);
        }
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
            var lighting = CreateBrickLighting(BrickNeighbors.None, reflectionStrength: 0.30f);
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
        if (boardTexture != null)
            Destroy(boardTexture);
        foreach (var texture in aircraftTextures)
            if (texture != null)
                Destroy(texture);
        if (aircraftCanopyTexture != null)
            Destroy(aircraftCanopyTexture);
        ReleaseMechanicColors();
    }
}
