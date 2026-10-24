"""Validate the protected game smoke evidence and bind it to the deployed DLL."""
import hashlib
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "artifacts/performance"
GAME = Path(r"E:\SteamLibrary\steamapps\common\Human Fall Flat")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    log_path = OUT / "host-network-game.txt"
    log = log_path.read_text(encoding="utf-8-sig")
    assert log.splitlines()[-1] == "DONE" and not re.search(r"^FAIL", log, re.M)
    assert "pointerBytes=8" in log
    required = [
        "no-window batch mode",
        "all meaningful wire bits match the original synchronous encoder; unused padding excluded",
        "both host delta workers execute independently",
        "background assembly isolates both senders and both channels",
        "receive worker does not invoke game callbacks",
        "background reception does not apply ACK state",
        "main-thread pump routes original Delta ACK message",
        "stock ACK decoder preserves frame ID",
        "receive queue remains bounded under overload",
        "shutdown wakes a producer blocked by backpressure",
        "disconnect inside a queued callback safely stops the remaining batch",
        "cancelled or failed host startup releases the receiver",
        "real host map snapshots encode and send for eight synthetic peers",
        "no managed runtime exceptions or network worker errors",
    ]
    for item in required:
        assert f"PASS {item}" in log, item
    assert log.count("PASS host shutdown removes all receive and delta queues") == 2
    exit_state = json.loads((OUT / "host-network-exit.json").read_text(encoding="utf-8-sig"))
    assert exit_state == {"completed": True, "forced": False, "exit_code": 0}, exit_state
    inputs = json.loads((OUT / "host-network-inputs.json").read_text(encoding="utf-8-sig"))
    release = ROOT / "YxModDll/bin/Release/YxModDll-x64.dll"
    assert inputs["product_sha256"] == digest(release) == digest(GAME / release.name)
    assert inputs["assembly_csharp_sha256"] == digest(GAME / "Human_Data/Managed/Assembly-CSharp.dll")
    assert inputs["probe_source_sha256"] == digest(ROOT / "tests/HostNetworkGameProbe.cs")
    for relative in ("YxModDll/Mod/HostNetworkScheduling.cs", "YxModDll/Mod/NetworkReceiveWorker.cs", "YxModDll/Patches/Patcher_NetTransportSteam.cs", "YxModDll/YxModDll.csproj"):
        assert (ROOT / relative).stat().st_mtime <= release.stat().st_mtime, f"Source changed after build: {relative}"
    for path in (GAME / "YxModNetworkProbePath.txt", OUT / "HostNetworkOriginal.dll", OUT / "HostNetworkCandidate.dll", OUT / "HostNetworkProbe.dll"):
        assert not path.exists(), f"Test temporary remains: {path}"
    engine_log = (OUT / "host-network-engine.txt").read_text(encoding="utf-8-sig", errors="replace")
    assert "Exception:" not in engine_log, "Review game runtime exception"
    report = {
        "scope": "Actual x64 Unity Player; stock codec controls; eight synthetic peers; two private Steam host cycles; no real remote client acceptance or multiplayer FPS claim",
        "inputs": inputs,
        "log_sha256": digest(log_path),
        "engine_log_sha256": digest(OUT / "host-network-engine.txt"),
        "pass_count": len(re.findall(r"^PASS ", log, re.M)),
        "exit": exit_state,
        "measurements": [line for line in log.splitlines() if line.startswith(("INDEX_LOOKUP", "ENCODE", "HOST_MAP"))],
        "deployed": True,
        "assembly_csharp_unchanged": True,
    }
    (OUT / "host-network-results.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"PASS: {report['pass_count']} actual-game checks; protected DLL deployed; clean exit")


if __name__ == "__main__":
    main()
