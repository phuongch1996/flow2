using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

internal sealed class PantryReleaseGuard : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        var build = report.summary;
        var bundle = build.platform == BuildTarget.Android &&
            (EditorUserBuildSettings.buildAppBundle ||
             build.outputPath.EndsWith(".aab", StringComparison.OrdinalIgnoreCase));
        if (!bundle && build.platform != BuildTarget.iOS)
            return;

        const BuildOptions debugOptions = BuildOptions.Development | BuildOptions.AllowDebugging |
            BuildOptions.ConnectWithProfiler | BuildOptions.EnableDeepProfilingSupport;
        if ((build.options & debugOptions) != 0)
            throw new BuildFailedException("Orbit Hunt AAB and iOS builds require Development Build, " +
                "Script Debugging and profiling to be disabled.");
    }
}
