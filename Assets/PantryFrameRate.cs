using UnityEngine;

internal sealed class PantryFrameRate : MonoBehaviour
{
    private const float SampleSeconds = 0.5f;
    private float elapsed;
    private float slowestFrame;
    private int frames;
    private string label = "Measuring FPS…";

    private void Awake() => ApplyTarget();

    private static void ApplyTarget()
    {
        if (!Application.isMobilePlatform)
            return;

        double refreshRate = Screen.currentResolution.refreshRateRatio.value;
        int target = refreshRate > 0 ? Mathf.RoundToInt((float)refreshRate) : 60;
        if (Application.targetFrameRate != target)
            Application.targetFrameRate = target;
    }

    private void OnApplicationPause(bool paused)
    {
        ResetSample();
        if (!paused)
            ApplyTarget();
    }

    private void Update()
    {
        float frameTime = Time.unscaledDeltaTime;
        elapsed += frameTime;
        slowestFrame = Mathf.Max(slowestFrame, frameTime);
        frames++;
        if (elapsed < SampleSeconds)
            return;

        ApplyTarget();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        double hz = Screen.currentResolution.refreshRateRatio.value;
        label = $"{frames / elapsed:F0} FPS  |  {hz:F0} Hz\nTarget {Application.targetFrameRate}  |  Max {slowestFrame * 1000:F1} ms";
#endif
        ResetSample();
    }

    private void ResetSample()
    {
        elapsed = slowestFrame = 0;
        frames = 0;
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint)
            return;
        int previousDepth = GUI.depth;
        GUI.depth = -100;
        var safe = Screen.safeArea;
        float scale = Mathf.Max(.8f, Screen.width / 720f);
        var previous = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        GUI.Box(new Rect(safe.xMin / scale + 6, (Screen.height - safe.yMax) / scale + 6, 174, 42), label);
        GUI.matrix = previous;
        GUI.depth = previousDepth;
    }
#endif
}
