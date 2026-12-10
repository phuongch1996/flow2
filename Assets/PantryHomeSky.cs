using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private readonly System.Random homeSkyRandom = new System.Random();
    private Texture2D homeCometTexture;
    private double nextHomeCometAt = -1;
    private double nextHomeFlightAt = -1;
    private readonly List<HomeSkyParticle> homeComets = new();
    private readonly List<HomeSkyParticle> homeFlights = new();
    private static readonly int[] HomeFlightCounts = { 1, 2, 3, 5 };

    private struct HomeSkyParticle
    {
        public double Started;
        public float Duration;
        public Vector2 Start, Control, End;
        public float Size;
        public int Design;
    }

    // Local device time: dawn 06:00–08:00, dusk 17:00–20:00.
    private static float HomeNightAmount(double localHour)
    {
        var hour = Mathf.Repeat((float)localHour, 24f);
        if (hour < 6f || hour >= 20f) return 1f;
        if (hour < 8f) return 1f - Mathf.SmoothStep(0f, 1f, (hour - 6f) / 2f);
        if (hour < 17f) return 0f;
        return Mathf.SmoothStep(0f, 1f, (hour - 17f) / 3f);
    }

    private void DrawHomeSpaceSky()
    {
        var night = HomeNightAmount(DateTime.Now.TimeOfDay.TotalHours);
        PaintArt(screenBounds, "homeSpace", tint: Color.Lerp(Color.white,
            new Color(.44f, .49f, .72f, 1f), night), scaleMode: ScaleMode.ScaleAndCrop);
        if (driftingStars == null) driftingStars = CreateDriftingStars();
        var now = Time.unscaledTimeAsDouble;
        var previousColor = GUI.color;
        try
        {
            // Reuse the in-game star texture; unscaled time keeps Home animated.
            for (var layer = 0; layer < 2; layer++)
            {
                var period = layer == 0 ? 336f : 520f;
                var speed = layer == 0 ? 1.5 : .55;
                var u = (float)((now * speed / period) % 1.0);
                var v = (float)((now * speed * 2.3 / period) % 1.0);
                var shimmer = .9f + .1f * Mathf.Sin((float)(now % 1000) * 1.2f + layer * 2f);
                GUI.color = new Color(.84f, .93f, 1f,
                    Mathf.Lerp(.32f, .88f, night) * shimmer * (layer == 0 ? 1f : .45f));
                GUI.DrawTextureWithTexCoords(screenBounds, driftingStars,
                    new Rect(u + layer * .37f, v, screenBounds.width / period, screenBounds.height / period));
            }
        }
        finally { GUI.color = previousColor; }
        UpdateHomeSkyEvents(now);
        DrawHomeComet(now, night);
        DrawHomeFlights(now);
    }

    private void UpdateHomeSkyEvents(double now)
    {
        homeComets.RemoveAll(p => now > p.Started + p.Duration);
        homeFlights.RemoveAll(p => now > p.Started + p.Duration);
        if (nextHomeCometAt < 0) nextHomeCometAt = now + 9 + homeSkyRandom.NextDouble() * 11;
        if (nextHomeFlightAt < 0) nextHomeFlightAt = now + 4 + homeSkyRandom.NextDouble() * 4;
        if (now >= nextHomeCometAt)
        {
            nextHomeCometAt = now + 9 + homeSkyRandom.NextDouble() * 11;
            var mode = homeSkyRandom.Next(3);
            var count = mode == 0 ? 1 : mode == 1 ? 2 : homeSkyRandom.Next(6, 11);
            var toRight = homeSkyRandom.Next(2) == 0;
            for (var i = 0; i < count; i++)
            {
                var top = .04f + (float)homeSkyRandom.NextDouble() * .55f;
                homeComets.Add(new HomeSkyParticle {
                    Started = now + i * .15 + homeSkyRandom.NextDouble() * .12,
                    Duration = 1.4f + (float)homeSkyRandom.NextDouble() * .7f,
                    Start = new Vector2(toRight ? -.35f : 1.35f, top),
                    End = new Vector2(toRight ? 1.35f : -.35f, top + .28f),
                    Size = 85 + (float)homeSkyRandom.NextDouble() * 65
                });
            }
        }
        if (now >= nextHomeFlightAt)
        {
            nextHomeFlightAt = now + 4 + homeSkyRandom.NextDouble() * 4;
            var count = HomeFlightCounts[homeSkyRandom.Next(HomeFlightCounts.Length)];
            var fromTop = homeSkyRandom.Next(2) == 0;
            var toRight = homeSkyRandom.Next(2) == 0;
            var startX = toRight ? .1f : .9f;
            var start = new Vector2(startX, fromTop ? -.15f : 1.15f);
            var control = new Vector2(startX, fromTop ? .65f : .35f);
            var end = new Vector2(toRight ? 1.2f : -.2f, fromTop ? .8f : .2f);
            var design = homeSkyRandom.Next(AircraftDesigns.Length);
            var duration = 3.1f + (float)homeSkyRandom.NextDouble() * .6f;
            for (var i = 0; i < count; i++)
            {
                // Delayed followers trace the same arc without overlapping.
                homeFlights.Add(new HomeSkyParticle {
                    Started = now + i * .24, Duration = duration,
                    Start = start, Control = control, End = end,
                    Design = design, Size = 25 + (float)homeSkyRandom.NextDouble() * 7
                });
            }
        }
    }

    private Vector2 HomeSkyPoint(Vector2 point) => new Vector2(
        screenBounds.xMin + point.x * screenBounds.width,
        screenBounds.yMin + point.y * screenBounds.height);

    private static Vector2 HomeFlightArc(Vector2 start, Vector2 control, Vector2 end, float t) =>
        (1 - t) * (1 - t) * start + 2 * (1 - t) * t * control + t * t * end;

    private void DrawHomeComet(double now, float night)
    {
        foreach (var comet in homeComets)
        {
            var progress = (float)((now - comet.Started) / comet.Duration);
            if (progress < 0 || progress > 1) continue;
            if (homeCometTexture == null) homeCometTexture = CreateHomeCometTexture();
            var start = HomeSkyPoint(comet.Start);
            var end = HomeSkyPoint(comet.End);
            var head = Vector2.Lerp(start, end, progress);
            var direction = end - start;
            var matrix = GUI.matrix;
            var color = GUI.color;
            try
            {
                GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, head);
                var fade = Mathf.SmoothStep(0f, 1f, progress / .15f) *
                    (1f - Mathf.SmoothStep(0f, 1f, (progress - .75f) / .25f));
                GUI.color = new Color(.8f, .93f, 1f, fade * Mathf.Lerp(.6f, .95f, night));
                GUI.DrawTexture(new Rect(head.x - comet.Size * .9f, head.y - 7, comet.Size, 14), homeCometTexture);
            }
            finally { GUI.matrix = matrix; GUI.color = color; }
        }
    }

    private void DrawHomeFlights(double now)
    {
        foreach (var flight in homeFlights)
        {
            var t = (float)((now - flight.Started) / flight.Duration);
            if (t < 0 || t > 1) continue;
            var start = HomeSkyPoint(flight.Start);
            var control = HomeSkyPoint(flight.Control);
            var end = HomeSkyPoint(flight.End);
            var position = HomeFlightArc(start, control, end, t);
            var tangent = 2 * (1 - t) * (control - start) + 2 * t * (end - control);
            var matrix = GUI.matrix;
            var color = GUI.color;
            try
            {
                // Aircraft sprites point upward; rotate their nose along the curve tangent.
                GUIUtility.RotateAroundPivot(Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg + 90, position);
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01(t * 8) * Mathf.Clamp01((1 - t) * 8));
                var bounds = new Rect(position.x - flight.Size * .5f, position.y - flight.Size * .5f,
                    flight.Size, flight.Size);
                DrawAircraft(bounds, AircraftDesigns[flight.Design].Color, flight.Design);
            }
            finally { GUI.matrix = matrix; GUI.color = color; }
        }
    }

    private static Texture2D CreateHomeCometTexture()
    {
        const int width = 256, height = 32;
        var pixels = new Color32[width * height];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var u = x / (float)(width - 1);
            var v = (y - (height - 1) * .5f) / (height * .5f);
            var tail = u <= .9f ? Mathf.Pow(u / .9f, 2.5f) * Mathf.Exp(-v * v * 22f) : 0f;
            var dx = (u - .9f) * width / height * 2f;
            var head = Mathf.Exp(-(dx * dx + v * v) * 8f);
            pixels[y * width + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(tail * .65f + head));
        }
        return MakeUiTexture("Home comet", width, height, pixels);
    }
}
