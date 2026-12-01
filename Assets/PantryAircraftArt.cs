using UnityEngine;

public sealed partial class PantryGameplay
{
    private static Vector2 AircraftHoverOffset(float time, int bay)
    {
        var phase = time * 5f + bay * 0.9f;
        return new Vector2(Mathf.Sin(phase * 0.62f) * 1.1f, Mathf.Sin(phase) * 2f);
    }

    private static void DrawAircraftThrusters(Rect bounds, float time, int bay)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        var flicker = 0.5f + 0.5f * Mathf.Sin(time * 22f + bay * 1.7f);
        var flameLength = bounds.height * (0.16f + 0.11f * flicker);
        var width = Mathf.Max(2f, bounds.width * 0.105f);
        var y = bounds.yMax - bounds.height * 0.08f;
        for (var engine = -1; engine <= 1; engine += 2)
        {
            var x = bounds.center.x + engine * bounds.width * 0.12f;
            Fill(new Rect(x - width * 0.5f, y, width, flameLength), new Color(0.17f, 0.65f, 1f, 0.8f));
            Fill(new Rect(x - width * 0.25f, y, width * 0.5f, flameLength * 0.65f), new Color(0.8f, 0.97f, 1f, 1f));
        }
    }

    private Texture2D aircraftTexture;
    private static readonly Vector2[] AircraftOutline =
    {
        new Vector2(12, 0), new Vector2(14, 2), new Vector2(15, 9),
        new Vector2(22, 13), new Vector2(24, 16), new Vector2(24, 21),
        new Vector2(17, 18), new Vector2(16, 22), new Vector2(20, 24),
        new Vector2(20, 27), new Vector2(15, 25), new Vector2(12, 27),
        new Vector2(9, 25), new Vector2(4, 27), new Vector2(4, 24),
        new Vector2(8, 22), new Vector2(7, 18), new Vector2(0, 21),
        new Vector2(0, 16), new Vector2(2, 13), new Vector2(9, 9),
        new Vector2(10, 2)
    };

    private static bool InsideAircraft(float x, float y)
    {
        // A compact top-down fighter: nose, swept wings and twin tail fins.
        var inside = false;
        for (var i = 0; i < AircraftOutline.Length; i++)
        {
            var a = AircraftOutline[i];
            var b = AircraftOutline[(i + 1) % AircraftOutline.Length];
            if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    private void DrawAircraft(Rect bounds, Color color)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (aircraftTexture == null)
        {
            const int width = 25;
            const int height = 28;
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    if (!InsideAircraft(x + 0.5f, y + 0.5f))
                        continue;
                    var edge = !InsideAircraft(x - 0.5f, y + 0.5f) || !InsideAircraft(x + 1.5f, y + 0.5f) ||
                        !InsideAircraft(x + 0.5f, y - 0.5f) || !InsideAircraft(x + 0.5f, y + 1.5f);
                    var cockpit = x >= 11 && x <= 13 && y >= 5 && y <= 11;
                    var seam = (x == 9 || x == 15) && y >= 12 && y <= 22;
                    var shade = edge ? 0.27f : cockpit ? 0.20f : seam ? 0.48f :
                        x == 11 || y == 13 ? 1f : 0.8f;
                    pixels[(height - 1 - y) * width + x] = (Color32)new Color(shade, shade, shade, 1f);
                }
            aircraftTexture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Aircraft",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            aircraftTexture.SetPixels32(pixels);
            aircraftTexture.Apply(false, true);
        }
        var previous = GUI.color;
        GUI.color = previous * color;
        GUI.DrawTexture(bounds, aircraftTexture, ScaleMode.ScaleToFit, true);
        GUI.color = previous;
    }
}
