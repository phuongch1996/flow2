#!/usr/bin/env python3
"""Run real Pantry heart-unlock runtime checks in an isolated Unity project.

Only the advertising adapter is stubbed; game scripts and level resources are
copied unchanged. This project uses the Leaderboards SDK and leaves the working Unity
project and its Library untouched. Use --streak for win streak rewards and revives.
"""

import argparse
import json
import pathlib
import shutil
import subprocess
import tempfile


ADS_STUB = """using UnityEngine;
public sealed class PantryAds : MonoBehaviour {
    internal const float BottomFraction = 0.11f;
    internal static Rect ContentArea(Rect area, int height) {
        var bottom = Mathf.Max(area.yMin, Mathf.Ceil(height * BottomFraction));
        return Rect.MinMaxRect(area.xMin, Mathf.Min(bottom, area.yMax), area.xMax, area.yMax);
    }
    internal bool NeedsPrivacyOptions => false;
    internal void ShowPrivacyOptions() {}
    internal bool TryShowReward(System.Action action) { action(); return true; }
}
"""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", default="/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity")
    parser.add_argument("--project", type=pathlib.Path, help="Reuse an existing isolated test directory")
    parser.add_argument("--prepare-only", action="store_true")
    parser.add_argument("--streak", action="store_true", help="Run the win streak and revive checks instead")
    args = parser.parse_args()
    target = "PantryWinStreakChecks" if args.streak else "PantryHeartChecks"
    source = pathlib.Path(__file__).resolve().parents[1]
    project = args.project or pathlib.Path(tempfile.mkdtemp(prefix="pantry-hearts-"))
    if project.resolve() == source:
        parser.error("The test project must be separate from the source project")
    settings = project / "ProjectSettings/ProjectSettings.asset"
    if args.streak and settings.exists() and "productName: WinStreakChecks" not in settings.read_text():
        parser.error("Use a fresh, disposable directory for --streak")
    for folder in ("Assets/Editor", "Assets/Resources", "Packages", "ProjectSettings"):
        (project / folder).mkdir(parents=True, exist_ok=True)
    for script in (source / "Assets").glob("Pantry*.cs"):
        if script.name != "PantryAds.cs":
            shutil.copy2(script, project / "Assets" / script.name)
    (project / "Assets/PantryAds.cs").write_text(ADS_STUB)
    shutil.copy2(source / f"Assets/Editor/{target}.cs", project / f"Assets/Editor/{target}.cs")
    for resource in (source / "Assets/Resources").glob("*.txt"):
        if not resource.name.startswith("._"):
            shutil.copy2(resource, project / "Assets/Resources" / resource.name)
    shutil.copy2(source / "ProjectSettings/ProjectVersion.txt", project / "ProjectSettings/ProjectVersion.txt")
    if args.streak:
        settings.write_text(
            "%YAML 1.1\n--- !u!129 &1\nPlayerSettings:\n  companyName: CodexIsolatedChecks\n  productName: WinStreakChecks\n")
    (project / "Packages/manifest.json").write_text(json.dumps({"dependencies": {
        "com.unity.modules.imgui": "1.0.0",
        "com.unity.modules.audio": "1.0.0",
        "com.unity.modules.jsonserialize": "1.0.0",
        "com.unity.services.leaderboards": "2.4.0",
        "com.unity.purchasing": "5.6.2",
        "com.unity.nuget.newtonsoft-json": "3.2.2",
    }}, indent=2) + "\n")
    log = project / ("win-streak-checks.log" if args.streak else "heart-checks.log")
    print(f"Isolated Unity project: {project}", flush=True)
    if args.prepare_only:
        return
    command = [args.unity, "-batchmode", "-nographics", "-projectPath", str(project),
               "-executeMethod", f"{target}.Run", "-logFile", str(log)]
    result = subprocess.run(command, check=False)
    if log.exists():
        for line in log.read_text(errors="replace").splitlines():
            if "HEART_CHECK" in line or "WIN_STREAK_CHECK" in line or "error CS" in line or "Exception:" in line:
                print(line)
    print(f"Unity log: {log}")
    raise SystemExit(result.returncode)


if __name__ == "__main__":
    main()
