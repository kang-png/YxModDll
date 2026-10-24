"""Validate real-game evidence and write the local main-thread tuning receipt."""
import argparse
import hashlib
import json
import re
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "artifacts/performance"
PREFIX = "dense-map-default-mod-engine-diagnosis-tuned"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def read_run(name, workers):
    path = OUT / name
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    if not lines or lines[-1] != "DONE" or any(x.startswith("FAIL ") for x in lines):
        raise ValueError(f"Incomplete or failed game run: {name}")
    worker_line = next(x for x in lines if x.startswith("ENGINE_WORKERS "))
    if f"actual={workers}; expected={workers}" not in worker_line:
        raise ValueError(f"Unverified native worker count: {name}")
    if not any("pointerBytes=8" in x for x in lines):
        raise ValueError(f"The run was not x64: {name}")
    phases = {}
    for line in lines:
        if not re.match(r"^(ENGINE_|NATIVE_PRODUCT_|DEPLOYED_DEFAULTS).* frames=", line):
            continue
        phase, rest = line.split(" ", 1)
        values = {key: float(value) for key, value in (part.split("=") for part in rest.split("; "))}
        if values["frames"] <= 0 or values.get("renderedFrames", 0) <= 0:
            raise ValueError(f"A timing did not exercise rendering: {name}/{phase}")
        phases[phase] = values
    return {"log": name, "sha256": digest(path), "workers": workers, "phases": phases,
            "passes": [x[5:] for x in lines if x.startswith("PASS ")],
            "map": next(x for x in lines if x.startswith("METADATA ")),
            "scene": next(x for x in lines if x.startswith("LOADED "))}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--game", type=Path, default=Path(r"E:\SteamLibrary\steamapps\common\Human Fall Flat"))
    parser.add_argument("--require-deployed", action="store_true")
    args = parser.parse_args()
    rows = []
    for map_id in (3575850864, 1880991247, 1781627395):
        suffix = "" if map_id == 3575850864 else f"-map{map_id}"
        before = read_run(f"{PREFIX}-original-scheduler{suffix}-camera-enabled-headless.txt", 31)
        after = read_run(f"{PREFIX}-native-product{suffix}-camera-enabled-headless.txt", 8)
        if before["map"] != after["map"]:
            raise ValueError(f"Map revision differs: {map_id}")
        original = [before["phases"][x] for x in ("ENGINE_BASELINE", "ENGINE_REPEAT")]
        mean_before = sum(x["frames"] * x["meanMs"] for x in original) / sum(x["frames"] for x in original)
        phase = "NATIVE_PRODUCT_PARALLEL" if "NATIVE_PRODUCT_PARALLEL" in after["phases"] else "NATIVE_PRODUCT_NOT_NEEDED"
        mean_after = after["phases"][phase]["meanMs"]
        if "native module hashing ran off the main thread" not in after["passes"]:
            raise ValueError(f"Missing background validation evidence: {map_id}")
        rows.append({"map_id": map_id, "baseline_ms": mean_before, "optimized_ms": mean_after,
                     "frame_time_reduction_percent": 100 * (1 - mean_after / mean_before),
                     "optimized_phase": phase, "before": before, "after": after})
    required = {
        "the known large-buffer regression map exercises real native data",
        "protected copy boundary checks pass with the expected workers",
        "actual engine copies pass through the protected native callback",
        "disabling restores both original engine call sites",
        "disabling joins every copy worker",
        "changing maps reuses the completed background verification",
        "the new map can restore its original native call sites",
    }
    if not required.issubset(rows[0]["after"]["passes"]):
        raise ValueError("The protected native lifecycle coverage is incomplete.")
    fixtures = json.loads((ROOT / "artifacts/x64/native-tests.json").read_text(encoding="utf-8-sig"))
    if not fixtures or not all(x["passed"] for x in fixtures):
        raise ValueError("Native startup fixtures failed.")
    binaries = {}
    for label, built, deployed in (
        ("mod", ROOT / "YxModDll/bin/Release/YxModDll-x64.dll", args.game / "YxModDll-x64.dll"),
        ("bootstrap", ROOT / "artifacts/x64/native/YXWIN64.dll", args.game / "YXWIN64.dll"),
    ):
        binaries[label] = {"built_sha256": digest(built), "deployed_sha256": digest(deployed)}
        binaries[label]["match"] = binaries[label]["built_sha256"] == binaries[label]["deployed_sha256"]
    remnants = [str(path) for path in (
        args.game / "YxModDenseMapProbePath.txt", args.game / "YxModEngineWorkerProbe.ini",
        args.game / "YxModEngineWorkerProbeResult.txt", OUT / "DenseMapProduct.dll", OUT / "DenseMapNativeProduct.dll",
        OUT / "DenseMapRenderProbe.dll", OUT / "DenseMapCandidate.dll",
    ) if path.exists()]
    if remnants:
        raise ValueError(f"Test restoration is incomplete: {remnants}")
    if args.require_deployed and not all(x["match"] for x in binaries.values()):
        raise ValueError("The deployed binaries differ from the tested build outputs.")
    defaults = None
    if args.require_deployed:
        name = "dense-map-default-mod-engine-diagnosis-native-defaults-camera-enabled-headless.txt"
        defaults = read_run(name, 8)
        exit_state = json.loads((OUT / name.replace(".txt", "-exit.json")).read_text(encoding="utf-8-sig"))
        if exit_state != {"exit_code": 0, "forced": False, "completed": True}:
            raise ValueError("The deployed default-mode game did not shut down cleanly.")
        defaults["exit"] = exit_state
        if len(defaults["passes"]) < 5:
            raise ValueError("The deployed defaults did not pass the activation gates.")
    receipt = {"created_utc": datetime.now(timezone.utc).isoformat(),
               "scope": "5950X / RX 7700 XT; x64 Unity 2017.4.13f1; normal simulation; 1280x720 headless manual camera; no desktop FPS claim",
               "maps": rows, "native_fixture_cases": fixtures, "binaries": binaries,
               "engine_sha256": digest(args.game / "UnityPlayer.dll"), "remnants": remnants,
               "deployed_default_smoke": defaults}
    (OUT / "main-thread-results.json").write_text(json.dumps(receipt, ensure_ascii=False, indent=2), encoding="utf-8")
    for row in rows:
        print(f"{row['map_id']}: {row['baseline_ms']:.3f} -> {row['optimized_ms']:.3f} ms; -{row['frame_time_reduction_percent']:.1f}%")
    print("Deployed hashes match:", all(x["match"] for x in binaries.values()))


if __name__ == "__main__":
    main()
