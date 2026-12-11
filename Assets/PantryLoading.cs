using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class PantryLoading : MonoBehaviour
{
    private const string GameplayPath = "Assets/Gameplay.unity";
#if DEVELOPMENT_BUILD || UNITY_EDITOR
    private const float MinimumVisibleSeconds = 5f;
#else
    private const float MinimumVisibleSeconds = .9f;
#endif
    private static readonly string[] Labels = { "Loading", "Loading.", "Loading..", "Loading..." };
    private static readonly Color Ink = new Color32(10, 16, 49, 255);
    private static readonly Color Track = new Color32(28, 49, 94, 255);
    private static readonly Color Fill = new Color32(55, 229, 255, 255);
    private static Texture2D artwork;
    private static GUIStyle labelStyle;
    private float started;
    private float progress;
    private bool hasPainted;

    private IEnumerator Start()
    {
        GetArtwork();
        // Start the minimum display time at the first painted frame.
        while (!hasPainted)
            yield return null;
        var operation = SceneManager.LoadSceneAsync(GameplayPath);
        operation.allowSceneActivation = false;

        while (operation.progress < .9f || Time.unscaledTime - started < MinimumVisibleSeconds)
        {
            float time = Mathf.Clamp01((Time.unscaledTime - started) / MinimumVisibleSeconds);
            progress = Mathf.Min(operation.progress / .9f, time);
            yield return null;
        }

        progress = 1;
        yield return null;
        operation.allowSceneActivation = true;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        if (!hasPainted)
        {
            started = Time.unscaledTime;
            hasPainted = true;
        }
        Draw(progress, Time.unscaledTime - started);
    }

    internal static void Draw(float progress, float elapsed, bool indeterminate = false)
    {
        if (Event.current.type != EventType.Repaint)
            return;

        var previousColor = GUI.color;
        var previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.identity;
        GUI.color = Color.white;
        var screen = new Rect(0, 0, Screen.width, Screen.height);
        var image = GetArtwork();
        if (image != null)
            GUI.DrawTexture(screen, image, ScaleMode.ScaleAndCrop);
        else
            DrawColor(screen, Ink);

        var safe = Screen.safeArea;
        float scale = safe.width / 1080f;
        float width = 660 * scale;
        float height = 22 * scale;
        float bottom = Screen.height - safe.yMin;
        var track = new Rect(safe.center.x - width * .5f, bottom - safe.height * .11f, width, height);
        DrawColor(track, Track);

        float fillWidth = track.width * (indeterminate ? .23f : Mathf.Clamp01(progress));
        float offset = indeterminate ? (track.width - fillWidth) * Mathf.PingPong(elapsed * 1.35f, 1f) : 0;
        if (fillWidth > 0)
            DrawColor(new Rect(track.x + offset, track.y, fillWidth, height), Fill);

        GUI.color = Color.white;
        labelStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        labelStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(42 * scale));
        labelStyle.normal.textColor = Color.white;
        int dots = Mathf.FloorToInt(Mathf.Max(0, elapsed) * 4f) % Labels.Length;
        GUI.Label(new Rect(track.x, track.y - 70 * scale, width, 60 * scale), Labels[dots], labelStyle);
        GUI.color = previousColor;
        GUI.matrix = previousMatrix;
    }

    private static Texture2D GetArtwork()
    {
        if (artwork == null)
            artwork = Resources.Load<Texture2D>("OrbitHuntLoading");
        return artwork;
    }

    private static void DrawColor(Rect bounds, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(bounds, Texture2D.whiteTexture);
    }
}
