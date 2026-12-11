#!/usr/bin/env python3
"""Run real Pantry speed runtime checks in an isolated Unity project.

Only the advertising adapter is stubbed; game scripts and level resources are
copied unchanged. This project uses the Leaderboards SDK and leaves the working Unity
project and its Library untouched. The checks are in Assets/Editor/PantrySpeedChecks.cs.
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
    public static bool SpeedTestAvailable = true;
    public static bool SpeedTestAutoReward = true;
    public static System.Action SpeedTestPendingReward;
    internal bool TryShowReward(System.Action action) {
        if (!SpeedTestAvailable) return false;
        SpeedTestPendingReward = action;
        if (SpeedTestAutoReward) action();
        return true;
    }
}
"""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", default="/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity")
    parser.add_argument("--project", type=pathlib.Path, help="Reuse an existing isolated test directory")
    parser.add_argument("--prepare-only", action="store_true")
    args = parser.parse_args()
    source = pathlib.Path(__file__).resolve().parents[1]
    project = args.project or pathlib.Path(tempfile.mkdtemp(prefix="pantry-speed-", dir="/private/tmp"))
    if project.resolve() == source:
        parser.error("The test project must be separate from the source project")
    for folder in ("Assets/Editor", "Assets/Resources", "Packages", "ProjectSettings"):
        (project / folder).mkdir(parents=True, exist_ok=True)
    for script in (source / "Assets").glob("Pantry*.cs"):
        if script.name != "PantryAds.cs":
            shutil.copy2(script, project / "Assets" / script.name)
    (project / "Assets/PantryAds.cs").write_text(ADS_STUB)
    shutil.copy2(source / "Assets/Editor/PantrySpeedChecks.cs", project / "Assets/Editor/PantrySpeedChecks.cs")
    for resource in (source / "Assets/Resources").glob("*.txt"):
        if not resource.name.startswith("._"):
            shutil.copy2(resource, project / "Assets/Resources" / resource.name)
    shutil.copy2(source / "ProjectSettings/ProjectVersion.txt", project / "ProjectSettings/ProjectVersion.txt")
    (project / "Packages/manifest.json").write_text(json.dumps({"dependencies": {
        "com.unity.modules.imgui": "1.0.0",
        "com.unity.modules.audio": "1.0.0",
        "com.unity.modules.jsonserialize": "1.0.0",
        "com.unity.services.leaderboards": "2.4.0",
        "com.unity.purchasing": "5.6.2",
        "com.unity.nuget.newtonsoft-json": "3.2.2",
    }}, indent=2) + "\n")
    log = project / "speed-checks.log"
    print(f"Isolated Unity project: {project}", flush=True)
    if args.prepare_only:
        return
    command = [args.unity, "-batchmode", "-nographics", "-projectPath", str(project),
               "-executeMethod", "PantrySpeedChecks.Run", "-logFile", str(log)]
    result = subprocess.run(command, check=False)
    if log.exists():
        for line in log.read_text(errors="replace").splitlines():
            if "SPEED_CHECK" in line or "error CS" in line or "Exception:" in line:
                print(line)
    print(f"Unity log: {log}")
    raise SystemExit(result.returncode)


if __name__ == "__main__":
    main()
