#!/usr/bin/env python3
"""Check production IAP fulfillment and ad gates in an isolated Unity 6.3 project.

Uses the real IAP service, ledger, ad scripts and SDK packages. Only unrelated
gameplay and Firebase Remote Config are stubbed. No store/ad connections or real
purchases are made. The production project and its Library remain untouched.
"""

import argparse
import json
import pathlib
import shutil
import subprocess
import tempfile
import uuid


STUBS = """using System;
using System.Threading.Tasks;
using UnityEngine;
public sealed class PantryGameplay : MonoBehaviour {
    internal int AdsLevel => 100;
    internal bool AdsAtHome => true;
    internal bool AdsPopup => true;
}
internal sealed class PantryAdConfig {
    internal bool Flag(string key) => true;
    internal int Number(string key) => 0;
    internal string Unit(string key) => "";
    internal bool AdMob(string format) => true;
    internal Task LoadAsync(Action changed) => Task.CompletedTask;
}
"""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", default="/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity")
    parser.add_argument("--project", type=pathlib.Path, help="Reuse a project previously created by this runner")
    parser.add_argument("--prepare-only", action="store_true")
    args = parser.parse_args()
    source = pathlib.Path(__file__).resolve().parents[1]
    project = (args.project or pathlib.Path(tempfile.mkdtemp(prefix="orbit-hunt-iap-", dir="/private/tmp"))).resolve()
    if project == source or source in project.parents:
        parser.error("The isolated test project must be outside the source project")
    marker = project / ".orbit-hunt-iap-checks.json"
    if marker.exists():
        identity = json.loads(marker.read_text())
        if identity.get("suite") != "orbit-hunt-iap-checks":
            parser.error("The existing project was not created by this runner")
    else:
        if project.exists() and any(project.iterdir()):
            parser.error("Refusing to overwrite a nonempty directory without this runner's marker")
        project.mkdir(parents=True, exist_ok=True)
        identity = {"suite": "orbit-hunt-iap-checks", "product": "OrbitHuntIapChecks_" + uuid.uuid4().hex}
        marker.write_text(json.dumps(identity) + "\n")
    for folder in ("Assets/Editor", "Assets/Ads", "Packages", "ProjectSettings"):
        (project / folder).mkdir(parents=True, exist_ok=True)
    for relative in (
        "Assets/PantryIap.cs", "Assets/PantryIapLedger.cs", "Assets/PantryAds.cs",
        "Assets/Ads/PantryAds.Placements.cs", "Assets/Editor/PantryIapChecks.cs",
        "ProjectSettings/ProjectVersion.txt",
    ):
        shutil.copy2(source / relative, project / relative)
    (project / "Assets/TestDependencies.cs").write_text(STUBS)
    for package in ("com.google.ads.mobile", "com.unity.external-dependency-manager"):
        shutil.copytree(source / "Packages" / package, project / "Packages" / package,
                        dirs_exist_ok=True, ignore=shutil.ignore_patterns("._*"))
    (project / "Packages/manifest.json").write_text(json.dumps({"dependencies": {
        "com.unity.purchasing": "5.6.2",
        "com.unity.nuget.newtonsoft-json": "3.2.2",
        "com.google.ads.mobile": "11.7.0",
        "com.unity.external-dependency-manager": "2.1.1",
        "com.unity.modules.androidjni": "1.0.0",
        "com.unity.modules.audio": "1.0.0",
        "com.unity.modules.imgui": "1.0.0",
        "com.unity.modules.jsonserialize": "1.0.0",
    }}, indent=2) + "\n")
    (project / "ProjectSettings/ProjectSettings.asset").write_text(
        "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!129 &1\nPlayerSettings:\n"
        "  m_ObjectHideFlags: 0\n  serializedVersion: 28\n  companyName: Flow2Tests\n"
        f"  productName: {identity['product']}\n"
    )
    log = project / "iap-checks.log"
    print(f"Isolated Unity project: {project}", flush=True)
    if args.prepare_only:
        return
    command = [args.unity, "-batchmode", "-nographics", "-projectPath", str(project),
               "-executeMethod", "PantryIapChecks.Run", "-iapIsolatedChecks", "-logFile", str(log)]
    result = subprocess.run(command, check=False)
    passed = False
    if log.exists():
        for line in log.read_text(errors="replace").splitlines():
            if "IAP_CHECK" in line or "error CS" in line or "Exception:" in line:
                print(line)
            passed |= "IAP_CHECK PASS:" in line
    print(f"Unity log: {log}")
    raise SystemExit(result.returncode or (0 if passed else 1))


if __name__ == "__main__":
    main()
