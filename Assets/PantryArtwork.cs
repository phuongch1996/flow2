using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private static readonly Dictionary<string, Texture2D> UiTextures = new();
    private static readonly Color Cocoa = new Color32(101, 46, 13, 255);
    private static readonly Color CoolInk = new Color32(24, 54, 89, 255);
    private static Texture2D homeIconShadow;
    private static Texture2D homeAircraftBadge;
    private static Texture2D popupBanner;
    private static HomeIconArtwork homeTrophyArt;
    private static HomeIconArtwork homeAvatarArt;
    private static readonly Rect HomeAvatarArtBounds = new Rect(5, 533, 94, 91);

    private sealed class HomeIconArtwork
    {
        public Texture2D Sprite;
        public Texture2D Backdrop;
    }
    private GUIStyle artworkText;
    private const float OverlayOpacity = 0.42f;
    private const float PressTime = .065f;
    private const float ReleaseTime = .15f;
    private string pressedButton;
    private Rect pressedButtonBounds;
    private float buttonPressedAt;
    private float buttonReleasedAt = float.NegativeInfinity;
    private float buttonReleaseDepth;
    private bool buttonHeld;

    private void UpdateButtonPress()
    {
        var pointer = Event.current;
        if (pointer.rawType == EventType.MouseDown && pointer.button == 0)
        {
            pressedButton = null;
            buttonHeld = false;
        }
        if (buttonHeld && ((pointer.rawType == EventType.MouseUp && pointer.button == 0) ||
            pointer.rawType == EventType.MouseLeaveWindow || !Application.isFocused))
        {
            var now = Time.unscaledTime;
            buttonReleaseDepth = Mathf.Max(.45f, Mathf.Clamp01((now - buttonPressedAt) / PressTime));
            buttonReleasedAt = now;
            buttonHeld = false;
        }
    }

    private Rect PressedButtonArt(Rect target, string key, Rect art)
    {
        var pointer = Event.current;
        if (GUI.enabled && pointer.type == EventType.MouseDown && pointer.button == 0 &&
            pressedButton == null && target.Contains(pointer.mousePosition))
        {
            pressedButton = key;
            pressedButtonBounds = target;
            buttonPressedAt = Time.unscaledTime;
            buttonHeld = true;
        }
        if (!GUI.enabled || pressedButton != key || pressedButtonBounds != target)
            return art;

        var now = Time.unscaledTime;
        float depth;
        if (buttonHeld)
            depth = Mathf.SmoothStep(0f, 1f, (now - buttonPressedAt) / PressTime);
        else
        {
            var progress = Mathf.Clamp01((now - buttonReleasedAt) / ReleaseTime);
            depth = buttonReleaseDepth * (1f - progress) * (1f - progress) * Mathf.Cos(progress * 4.5f);
        }

        var scaleX = 1f - depth * .05f;
        var scaleY = 1f - depth * .09f;
        var center = target.center;
        return new Rect(center.x + (art.x - center.x) * scaleX,
            center.y + (art.y - center.y) * scaleY + depth * 3f,
            art.width * scaleX, art.height * scaleY);
    }

    private static void PaintArt(Rect bounds, string name, Color? tint = null, Rect? uv = null, float cornerRadius = 0f,
        ScaleMode scaleMode = ScaleMode.StretchToFill, bool shadow = false)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (!UiTextures.TryGetValue(name, out var texture))
        {
            texture = Resources.Load<Texture2D>("PantryUI/" + name);
            UiTextures.Add(name, texture);
        }
        if (texture == null)
            return;
        if (shadow)
            DrawArtShadow(bounds, texture, scaleMode, cornerRadius);
        var previous = GUI.color;
        var color = tint ?? Color.white;
        if (cornerRadius > 0f && !uv.HasValue)
        {
            GUI.color = Color.white;
            GUI.DrawTexture(bounds, texture, scaleMode, true, 0f, color, 0f, cornerRadius);
        }
        else
        {
            GUI.color = color;
            if (uv.HasValue)
                GUI.DrawTextureWithTexCoords(bounds, texture, uv.Value);
            else
                GUI.DrawTexture(bounds, texture, scaleMode);
        }
        GUI.color = previous;
    }

    private static void PaintCoin(Rect bounds, bool pile = false)
    {
        PaintArt(bounds, pile ? "coins" : "coinClean", scaleMode: ScaleMode.ScaleToFit, shadow: true);
    }

    private static void DrawArtShadow(Rect bounds, Texture image, ScaleMode scaleMode, float cornerRadius = 0f, float opacity = 1f)
    {
        var depth = Mathf.Clamp(Mathf.Min(bounds.width, bounds.height) * .065f, 1f, 4f);
        var previous = GUI.color;
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(bounds.x - depth * .45f, bounds.y + depth * .75f,
                bounds.width + depth * .9f, bounds.height + depth),
            image, scaleMode, true, 0f, new Color32(48, 29, 24, (byte)Mathf.RoundToInt(24 * opacity)), 0f, cornerRadius);
        GUI.DrawTexture(new Rect(bounds.x, bounds.y + depth, bounds.width, bounds.height),
            image, scaleMode, true, 0f, new Color32(48, 29, 24, (byte)Mathf.RoundToInt(41 * opacity)), 0f, cornerRadius);
        GUI.color = previous;
    }

    private static void DrawPopupSurface(Rect bounds, float sideInset = 9f, float bottomInset = 17f)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        DrawArtShadow(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, 25f);
        PaintPopupLayer(bounds, new Color32(119, 61, 23, 255), 25f);
        PaintPopupLayer(Rect.MinMaxRect(bounds.x, bounds.y, bounds.xMax, bounds.yMax - 7),
            new Color32(199, 120, 43, 255), 24f);
        PaintPopupLayer(Rect.MinMaxRect(bounds.x + 1, bounds.y + 4, bounds.xMax - 1, bounds.yMax - 5),
            new Color32(165, 83, 15, 255), 24f);
        PaintPopupLayer(Rect.MinMaxRect(bounds.x + sideInset - 2, bounds.y + 8,
                bounds.xMax - sideInset + 2, bounds.yMax - bottomInset + 3),
            new Color32(195, 128, 68, 255), 20f);
        PaintPopupLayer(Rect.MinMaxRect(bounds.x + sideInset, bounds.y + 9,
                bounds.xMax - sideInset, bounds.yMax - bottomInset),
            new Color32(242, 201, 147, 255), 18f);
    }

    private static void PaintPopupLayer(Rect bounds, Color color, float radius)
    {
        GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
    }

    private static void DrawVictoryFireworks(float elapsed)
    {
        if (Event.current.type != EventType.Repaint || elapsed < 0f || elapsed > 2.1f)
            return;

        DrawVictoryBurst(new Vector2(64, 100), elapsed, .10f, 0.2f, new Color32(255, 202, 69, 255));
        DrawVictoryBurst(new Vector2(332, 83), elapsed, .28f, 1.1f, new Color32(100, 223, 255, 255));
        DrawVictoryBurst(new Vector2(46, 382), elapsed, .53f, 0.7f, new Color32(255, 121, 162, 255));
        DrawVictoryBurst(new Vector2(355, 434), elapsed, .72f, 1.5f, new Color32(176, 240, 114, 255));
    }

    private static void DrawVictoryBurst(Vector2 center, float elapsed, float delay, float angleOffset, Color color)
    {
        const float launchTime = .24f;
        const float burstTime = 1.05f;
        var age = elapsed - delay;
        if (age < 0f || age > launchTime + burstTime)
            return;

        if (age < launchTime)
        {
            var height = 75f * (1f - age / launchTime);
            for (var dot = 0; dot < 5; dot++)
                DrawVictorySpark(center + new Vector2(0, height + dot * 4f), 5f - dot * .7f,
                    color, 1f - dot * .18f);
            return;
        }

        var progress = (age - launchTime) / burstTime;
        var opacity = 1f - Mathf.SmoothStep(0f, 1f, progress);
        const int rays = 14;
        for (var ray = 0; ray < rays; ray++)
        {
            var angle = angleOffset + ray * (2f * Mathf.PI / rays);
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var reach = 42f + ray % 3 * 12f;
            var distance = reach * (1f - (1f - progress) * (1f - progress));
            var tip = center + direction * distance + new Vector2(0, 23f * progress * progress);
            for (var dot = 0; dot < 4; dot++)
                DrawVictorySpark(tip - direction * (distance * dot * .11f), 5f - dot,
                    dot == 0 ? Color.Lerp(color, Color.white, .62f) : color, opacity * (1f - dot * .20f));
        }
    }

    private static void DrawVictorySpark(Vector2 center, float size, Color color, float opacity)
    {
        color.a *= opacity;
        PaintPopupLayer(new Rect(center.x - size * .5f, center.y - size * .5f, size, size), color, size * .5f);
    }

    private void DrawPopupTitle(Rect panel, string title, int size = 27)
    {
        var width = panel.width - 62f;
        var banner = new Rect(panel.center.x - width * .5f, panel.y - 26f, width, 56f);
        DrawPopupTitleBanner(banner, title, size);
    }

    private void DrawRaisedPopup(Rect panel, string title, int titleSize = 36)
    {
        DrawPopupSurface(panel, sideInset: 12f, bottomInset: 23f);
        DrawPopupTitleBanner(new Rect(panel.x + 31f, panel.y - 32f, panel.width - 62f, 76f), title, titleSize);
    }

    private void DrawPopupTitleBanner(Rect banner, string title, int size)
    {
        if (Event.current.type == EventType.Repaint)
        {
            if (popupBanner == null)
                popupBanner = BuildPopupBanner();
            DrawArtShadow(banner, popupBanner, ScaleMode.StretchToFill);
            GUI.DrawTexture(banner, popupBanner);
        }
        banner.y -= 5;
        ArtText(banner, title, size, Color.white, new Color32(139, 61, 16, 255));
    }

    private static Texture2D BuildPopupBanner()
    {
        const int width = 256;
        const int height = 64;
        var pixels = new Color32[width * height];
        var outline = new Color32(158, 68, 15, 255);
        var orange = new Color32(248, 141, 38, 255);
        var highlight = new Color32(255, 226, 155, 255);
        var gold = new Color32(255, 188, 95, 255);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var across = x + .5f - width * .5f;
            var bow = across / (width * .5f);
            var down = y + .5f - 26f - 12f * bow * bow;
            var edge = RoundedBrickDistance(across, down, 127f, 25f, 23f);
            var color = Color.Lerp(outline, orange, Mathf.Clamp01(-edge - 1f));
            color = Color.Lerp(color, highlight, Mathf.Clamp01(-edge - 3f));
            var face = Color.Lerp(highlight, gold, Mathf.Clamp01((down + 22f) / 27f));
            color = Color.Lerp(color, face, Mathf.Clamp01(-edge - 5f));
            color.a = Mathf.Clamp01(.5f - edge);
            pixels[(height - 1 - y) * width + x] = color;
        }
        return MakeUiTexture("Popup Title Banner", width, height, pixels);
    }

    private bool PopupCloseButton(Rect panel, string tooltip)
    {
        var x = panel.xMax - 18f;
        var y = panel.y + 4f;
        var target = new Rect(x - 24, y - 24, 48, 48);
        var icon = PressedButtonArt(target, tooltip, new Rect(x - 18, y - 18, 36, 36));
        if (Event.current.type == EventType.Repaint)
        {
            DrawArtShadow(icon, Texture2D.whiteTexture, ScaleMode.StretchToFill, icon.width * .5f);
            PaintPopupLayer(icon, new Color32(255, 249, 227, 255), icon.width * .5f);
            var ring = Rect.MinMaxRect(icon.x + 2, icon.y + 2, icon.xMax - 2, icon.yMax - 2);
            PaintPopupLayer(ring, new Color32(174, 26, 17, 255), ring.width * .5f);
            var face = Rect.MinMaxRect(ring.x + 1, ring.y + 1, ring.xMax - 1, ring.yMax - 4);
            PaintPopupLayer(face, new Color32(237, 43, 32, 255), face.height * .5f);
        }
        ArtText(icon, "\u00D7", 26, Color.white, new Color32(157, 29, 22, 255));
        return AudioButton(target, tooltip);
    }

    private bool ArtButton(Rect bounds, string name, string tooltip, string label = null, int size = 17,
        bool fitLabel = true)
    {
        if (label != null && fitLabel)
        {
            artworkText ??= MakeStyle(size, Color.white, TextAnchor.MiddleCenter);
            artworkText.fontSize = size;
            var textWidth = artworkText.CalcSize(new GUIContent(label)).x;
            var width = Mathf.Min(bounds.width, Mathf.Ceil(textWidth + Mathf.Max(24f, bounds.height * .68f)));
            bounds.x += (bounds.width - width) * .5f;
            bounds.width = width;
            name = "play";
        }
        var art = PressedButtonArt(bounds, tooltip, bounds);
        PaintArt(art, name, GUI.enabled ? Color.white : new Color(.62f, .62f, .62f), shadow: true);
        if (label != null)
            ArtText(art, label, size, Color.white, name == "orange" ? Cocoa : new Color32(32, 66, 12, 255));
        return AudioButton(bounds, tooltip);
    }

    private bool AudioButton(Rect bounds, string tooltip)
    {
        if (!GUI.Button(bounds, new GUIContent(string.Empty, tooltip), GUIStyle.none))
            return false;
        PlaySound(SoundCue.Tap);
        return true;
    }

    private void ArtText(Rect bounds, string label, int size, Color ink, Color? stroke = null)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        artworkText ??= MakeStyle(size, ink, TextAnchor.MiddleCenter);
        artworkText.fontSize = size;
        if (stroke.HasValue)
        {
            artworkText.normal.textColor = stroke.Value;
            const float offset = 1.4f;
            GUI.Label(new Rect(bounds.x - offset, bounds.y, bounds.width, bounds.height), label, artworkText);
            GUI.Label(new Rect(bounds.x + offset, bounds.y, bounds.width, bounds.height), label, artworkText);
            GUI.Label(new Rect(bounds.x, bounds.y - offset, bounds.width, bounds.height), label, artworkText);
            GUI.Label(new Rect(bounds.x, bounds.y + offset, bounds.width, bounds.height), label, artworkText);
        }
        artworkText.normal.textColor = ink;
        GUI.Label(bounds, label, artworkText);
    }

    private void DrawHomeIconPress(Rect target, string tooltip, bool trophy)
    {
        var art = trophy ? new Rect(312, 110, 80, 82) : HomeAvatarArtBounds;
        var pressed = PressedButtonArt(target, tooltip, art);
        if (Event.current.type != EventType.Repaint || (trophy && pressed == art))
            return;

        var icon = trophy
            ? homeTrophyArt ??= BuildHomeIconArtwork(art, true)
            : homeAvatarArt ??= BuildHomeIconArtwork(art, false);
        GUI.DrawTexture(art, icon.Backdrop);
        if (trophy)
            GUI.DrawTexture(pressed, icon.Sprite);
        else
            DrawProfileAvatar(pressed, SavedProfileAvatar);
    }

    private static HomeIconArtwork BuildHomeIconArtwork(Rect art, bool trophy)
    {
        var source = Resources.Load<Texture2D>("PantryUI/home");
        var width = Mathf.CeilToInt(art.width * source.width / 400f);
        var height = Mathf.CeilToInt(art.height * source.height / 704f);
        var backdrop = new Color32[width * height];
        var sprite = trophy ? new Color32[backdrop.Length] : null;
        var center = trophy ? new Vector2(352, 153) : new Vector2(51, 578);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var point = new Vector2(art.x + (x + .5f) * art.width / width,
                art.y + (y + .5f) * art.height / height);
            var edge = HomeIconEdge(point, trophy);
            var index = (height - 1 - y) * width + x;
            if (trophy && edge <= .6f)
            {
                var color = SampleHomeArtwork(source, point);
                color.a = Mathf.Clamp01(.5f - edge);
                sprite[index] = color;
            }
            if (edge >= 1.1f)
                continue;

            // Extend the background inward along the nearest edge normal. A radial fill
            // would pull the diagonal postcard border sideways above the avatar.
            var horizontal = Vector2.right * .5f;
            var vertical = Vector2.up * .5f;
            var direction = new Vector2(
                HomeIconEdge(point + horizontal, trophy) - HomeIconEdge(point - horizontal, trophy),
                HomeIconEdge(point + vertical, trophy) - HomeIconEdge(point - vertical, trophy)).normalized;
            if (direction == Vector2.zero)
                direction = (point - center + Vector2.up * .01f).normalized;
            var outside = point + direction * (1.1f - edge);
            while (HomeIconEdge(outside, trophy) < .9f)
                outside += direction;
            var background = SampleHomeArtwork(source, outside);
            background.a = Mathf.Clamp01(1.1f - edge);
            backdrop[index] = background;
        }
        return new HomeIconArtwork
        {
            Sprite = trophy ? MakeUiTexture("Home Trophy", width, height, sprite) : null,
            Backdrop = MakeUiTexture("Home Icon Backdrop", width, height, backdrop)
        };
    }

    private static float HomeIconEdge(Vector2 point, bool trophy)
    {
        if (!trophy)
            return RoundedBrickDistance(point.x - 51.25f, point.y - 578.2f, 42.6f, 42.1f, 15f);

        var medal = Vector2.Distance(point, new Vector2(352.3f, 146.65f)) - 34.25f;
        var label = RoundedBrickDistance(point.x - 352.5f, point.y - 179.2f, 35f, 10.75f, 10.5f);
        return Mathf.Min(medal, label);
    }

    private static Color SampleHomeArtwork(Texture2D source, Vector2 point) =>
        source.GetPixelBilinear(point.x / 400f, 1f - point.y / 704f);

    private static void DrawHomeAircraftBadge(Rect bounds)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (homeAircraftBadge == null)
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            var faceLight = new Color32(59, 187, 250, 255);
            var faceDark = new Color32(38, 171, 238, 255);
            var innerRim = new Color32(58, 130, 184, 255);
            var outerRimLight = new Color32(251, 253, 255, 255);
            var outerRimDark = new Color32(169, 199, 228, 255);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var point = new Vector2((x + .5f) * 2f / size - 1f, (y + .5f) * 2f / size - 1f);
                var radius = point.magnitude;
                var lighting = Mathf.Clamp01(.55f + point.y * .38f - point.x * .18f);
                var face = Color.Lerp(faceDark, faceLight, lighting);
                var bevel = Mathf.SmoothStep(0f, 1f, (radius - .81f) / .10f);
                var rim = Color.Lerp(outerRimDark, outerRimLight, lighting);
                rim = Color.Lerp(rim, outerRimLight, Mathf.Clamp01((radius - .94f) / .035f));
                var color = Color.Lerp(Color.Lerp(face, innerRim, bevel), rim,
                    Mathf.SmoothStep(0f, 1f, (radius - .88f) / .065f));
                color.a = Mathf.Clamp01((1f - radius) * size * .5f);
                pixels[y * size + x] = color;
            }
            homeAircraftBadge = MakeUiTexture("Home Aircraft Badge", size, size, pixels);
        }
        DrawArtShadow(bounds, homeAircraftBadge, ScaleMode.StretchToFill);
        GUI.DrawTexture(bounds, homeAircraftBadge);
    }

    private void PaintHomeBackground(Rect artBounds)
    {
        if (Event.current.type != EventType.Repaint)
            return;

        // The baked icons stay aligned with their hit areas while the artwork above
        // and below them extends to the physical screen edges.
        const float iconsTop = 99f;
        const float iconsBottom = 632f;
        PaintHomeStrip(artBounds, screenBounds.yMin, iconsTop, artBounds.yMin, iconsTop);
        PaintHomeStrip(artBounds, iconsTop, iconsBottom, iconsTop, iconsBottom);
        PaintHomeStrip(artBounds, iconsBottom, screenBounds.yMax, iconsBottom, artBounds.yMax);
        DrawHomeIconShadows();
    }

    private void PaintHomeStrip(Rect artBounds, float top, float bottom, float sourceTop, float sourceBottom)
    {
        var bounds = new Rect(screenBounds.xMin, top, screenBounds.width, bottom - top);
        var uv = new Rect((screenBounds.xMin - artBounds.xMin) / artBounds.width,
            (artBounds.yMax - sourceBottom) / artBounds.height, screenBounds.width / artBounds.width,
            (sourceBottom - sourceTop) / artBounds.height);
        PaintArt(bounds, "home", uv: uv);
    }

    private static void DrawHomeIconShadows()
    {
        if (homeIconShadow == null)
        {
            const int size = 32;
            homeIconShadow = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                var dy = 2f * y / (size - 1) - 1f;
                for (var x = 0; x < size; x++)
                {
                    var dx = 2f * x / (size - 1) - 1f;
                    var distance = Mathf.Clamp01(1f - dx * dx - dy * dy);
                    var alpha = (byte)Mathf.RoundToInt(Mathf.SmoothStep(0f, 92f, distance));
                    pixels[y * size + x] = new Color32(48, 29, 24, alpha);
                }
            }
            homeIconShadow.SetPixels32(pixels);
            homeIconShadow.Apply(false, true);
        }

        // These three illustrations are baked into the Home backdrop.
        GUI.DrawTexture(new Rect(13, 187, 68, 11), homeIconShadow);
        GUI.DrawTexture(new Rect(318, 187, 68, 11), homeIconShadow);
        GUI.DrawTexture(new Rect(12, 617, 81, 14), homeIconShadow);
    }

    private void DimScreen()
    {
        Fill(screenBounds, new Color(0, 0, 0, OverlayOpacity));
    }
}
