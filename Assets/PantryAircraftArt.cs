using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const string AircraftOwnedKey = "Pantry.Aircraft.Owned.";
    private const int AircraftGoldPrice = 500;
    private static bool AircraftCostsGold(int design) => design >= 1 && design <= 3;
    private static bool OwnsAircraft(int design) => design == 0 ||
        PlayerPrefs.GetInt(AircraftOwnedKey + AircraftDesigns[design].Name) == 1;
    private enum AircraftAbility { Standard, QuickStart, FastExit, OpeningShot, QuickTransfer, LastShot, FastTakeoff }

    private static readonly (string Name, Color Color, Vector2 WingTip, Vector2 TailTip, float BodyWidth,
        float FlightSpeed, float ShotInterval, float ShotTravelTime, AircraftAbility Ability)[] AircraftDesigns =
    {
        ("Classic", new Color32(76, 162, 246, 255), new Vector2(.405f, .61f), new Vector2(.215f, .86f), .145f,
            79f, RobotShotInterval, ProjectileDuration, AircraftAbility.Standard),
        ("Swift", new Color32(246, 105, 90, 255), new Vector2(.31f, .72f), new Vector2(.145f, .87f), .105f,
            96f, .42f, .18f, AircraftAbility.QuickStart),
        ("Albatross", new Color32(66, 194, 177, 255), new Vector2(.45f, .44f), new Vector2(.18f, .9f), .11f,
            75f, .38f, .18f, AircraftAbility.FastExit),
        ("Dart", new Color32(255, 182, 63, 255), new Vector2(.43f, .74f), new Vector2(.075f, .86f), .12f,
            89f, .44f, .14f, AircraftAbility.OpeningShot),
        ("Cargo", new Color32(143, 164, 80, 255), new Vector2(.44f, .55f), new Vector2(.28f, .83f), .22f,
            66f, .36f, .20f, AircraftAbility.QuickTransfer),
        ("Comet", new Color32(161, 127, 249, 255), new Vector2(.39f, .33f), new Vector2(.14f, .86f), .16f,
            84f, .40f, .16f, AircraftAbility.LastShot),
        ("Manta", new Color32(255, 124, 178, 255), new Vector2(.45f, .65f), new Vector2(.33f, .77f), .18f,
            81f, .45f, .15f, AircraftAbility.FastTakeoff)
    };
    private readonly Texture2D[] aircraftTextures = new Texture2D[AircraftDesigns.Length];
    private Texture2D aircraftCanopyTexture;
    private readonly Dictionary<int, int> aircraftByColor = new Dictionary<int, int>();

    private void AssignAircraftToLevelColors()
    {
        var fleet = new List<int>(AircraftDesigns.Length);
        for (var design = 0; design < AircraftDesigns.Length; design++)
            if (OwnsAircraft(design))
                fleet.Add(design);

        aircraftByColor.Clear();
        var next = (level - 1) % fleet.Count;
        foreach (var lane in pending)
        foreach (var block in lane)
        {
            if (block.Color < 0 || aircraftByColor.ContainsKey(block.Color))
                continue;
            aircraftByColor.Add(block.Color, fleet[next]);
            next = (next + 1) % fleet.Count;
        }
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

    private void DrawAircraft(Rect bounds, Color color, int design, bool shadow = false)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (design == 0 && PaintMechanic(bounds, "aircraft", color, fit: true, shadow: shadow)) return;
        if (aircraftTextures[design] == null)
            BuildAircraftTextures(design);
        var aircraftTexture = aircraftTextures[design];

        if (shadow)
            DrawArtShadow(bounds, aircraftTexture, ScaleMode.ScaleToFit);
        var previous = GUI.color;
        GUI.color = previous * color;
        GUI.DrawTexture(bounds, aircraftTexture, ScaleMode.ScaleToFit, true);
        GUI.color = previous;
        GUI.DrawTexture(bounds, aircraftCanopyTexture, ScaleMode.ScaleToFit, true);
    }

    private void BuildAircraftTextures(int design)
    {
        const int width = 96;
        const int height = 104;
        var bodyPixels = new Color32[width * height];
        var canopyPixels = aircraftCanopyTexture == null ? new Color32[bodyPixels.Length] : null;
        var model = AircraftDesigns[design];
        var wingRoot = new Vector2(0.065f, 0.43f);
        var tailRoot = new Vector2(0.035f, 0.76f);
        var glassDark = new Color32(22, 48, 72, 255);
        var glassLight = new Color32(142, 213, 239, 255);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var u = (x + 0.5f) / width - 0.5f;
                var v = (y + 0.5f) / height;
                var side = new Vector2(Mathf.Abs(u), v);
                var wing = AircraftRoundedSection(side, wingRoot, model.WingTip, 0.082f, 0.047f);
                var tail = AircraftRoundedSection(side, tailRoot, model.TailTip, 0.067f, 0.041f);
                var fuselage = new Vector2(u / model.BodyWidth, (v - 0.49f) / 0.445f);
                var body = (fuselage.magnitude - 1f) * model.BodyWidth;
                var edge = Mathf.Min(body, Mathf.Min(wing, tail));
                var shell = Mathf.Clamp01(0.5f - edge * width);
                var fuselageWeight = Mathf.Clamp01(0.5f - body * width);
                var wingShade = 0.70f + Mathf.Clamp01((0.66f - v) * 4f) * 0.24f;
                var bodyShade = 0.72f + Mathf.Clamp01(1f - Mathf.Abs(fuselage.x + 0.22f)) * 0.28f;
                var light = Mathf.Lerp(wingShade, bodyShade, fuselageWeight);
                light *= Mathf.Lerp(0.48f, 1f, Mathf.Clamp01(-edge * 105f));
                var index = (height - 1 - y) * width + x;
                bodyPixels[index] = new Color(light, light, light, shell);

                if (canopyPixels == null)
                    continue;
                var glass = new Vector2(u / 0.082f, (v - 0.29f) / 0.111f);
                var glassDistance = glass.magnitude;
                var canopy = Color.Lerp(glassDark, glassLight,
                    Mathf.Clamp01((0.75f - glass.y - glass.x * 0.53f) * 0.62f));
                canopy.a = Mathf.Clamp01(0.5f + (1f - glassDistance) * 8f);
                canopyPixels[index] = canopy;
            }
        }
        aircraftTextures[design] = MakeUiTexture(model.Name + " Aircraft", width, height, bodyPixels);
        if (canopyPixels != null)
            aircraftCanopyTexture = MakeUiTexture("Aircraft Canopy", width, height, canopyPixels);
    }

    private static float AircraftRoundedSection(Vector2 point, Vector2 root, Vector2 tip, float rootRadius, float tipRadius)
    {
        var axis = tip - root;
        var t = Mathf.Clamp01(Vector2.Dot(point - root, axis) / axis.sqrMagnitude);
        return Vector2.Distance(point, root + axis * t) - Mathf.Lerp(rootRadius, tipRadius, t);
    }

    private static Texture2D MakeUiTexture(string name, int width, int height, Color32[] pixels)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }
}
