"""Validate synthetic host load measurements against the restored product DLL."""
import csv
import hashlib
import json
from pathlib import Path
import re
import statistics

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "artifacts/performance/network-load-20261026"
GAME = Path(r"E:\SteamLibrary\steamapps\common\Human Fall Flat")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    log = (OUT / "host-network-game.txt").read_text(encoding="utf-8-sig")
    assert log.splitlines()[-1] == "DONE" and not re.search(r"^FAIL", log, re.M)
    exit_state = json.loads((OUT / "host-network-exit.json").read_text(encoding="utf-8-sig"))
    assert exit_state == {"completed": True, "forced": False, "exit_code": 0}, exit_state
    inputs = json.loads((OUT / "host-network-inputs.json").read_text(encoding="utf-8-sig"))
    assert inputs["product_sha256"] == digest(GAME / "YxModDll-x64.dll")
    assert inputs["assembly_csharp_sha256"] == digest(GAME / "Human_Data/Managed/Assembly-CSharp.dll")
    assert inputs["probe_source_sha256"] == digest(ROOT / "tests/HostNetworkGameProbe.cs")
    for path in (GAME / "YxModNetworkProbePath.txt", OUT / "HostNetworkOriginal.dll", OUT / "HostNetworkCandidate.dll", OUT / "HostNetworkProbe.dll", OUT / "measure-load.flag"):
        assert not path.exists(), path
    assert log.count("PASS host shutdown removes all receive and delta queues") == 2
    rows = []
    for line in log.splitlines():
        if not line.startswith("LOAD "):
            continue
        item = {key: float(value) for key, value in re.findall(r"(\w+)=([\d.]+)", line)}
        count = int(item["peers"])
        frames = list(csv.DictReader((OUT / f"load-{count}-frames.csv").open(encoding="utf-8")))
        assert len(frames) == item["frames"] > 100
        assert item["delivered"] >= item["injected"] - count
        for metric in ("flush", "ondata", "pump"):
            assert item[f"{metric}Calls"] > 0 and item[f"{metric}TotalMs"] > 0
            item[f"{metric}AvgFrameMs"] = item[f"{metric}TotalMs"] / item["frames"]
        item["frameAvgMs"] = statistics.mean(float(frame["frame_ms"]) for frame in frames)
        item["feedAvgFrameMs"] = item["feedMs"] / item["frames"]
        item["receiveContainersPerPeerSecond"] = item["injected"] / count / (item["durationMs"] / 1000)
        rows.append(item)
    assert [int(row["peers"]) for row in rows] == [8, 16, 20, 24]
    engine = (OUT / "host-network-engine.txt").read_text(encoding="utf-8-sig", errors="replace")
    assert not re.search(r"(?:\w+Exception:|主机状态编码失败|后台收包失败|后台收包队列已隔离坏包)", engine)
    report = {
        "scope": "Actual deployed protected x64 DLL in Unity batchmode; synthetic input/ACK via the original receive pump; native Steam sends intercepted. No actual remote peers, network congestion or foreground FPS measurement.",
        "nested_metrics": "ondata is included in pump; do not add these two values",
        "inputs": inputs,
        "load_probe_source_sha256": digest(ROOT / "tests/HostNetworkLoadMeasure.cs"),
        "exit": exit_state,
        "restored_original_dll": True,
        "measurements": rows,
    }
    (OUT / "results.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("players,frame_avg_ms,flush_avg_ms,flush_p95_ms,flush_max_ms,pump_avg_ms,pump_p95_ms,pump_max_ms,ondata_avg_ms,feed_avg_ms")
    for row in rows:
        print(",".join(f"{row[key]:.4f}" for key in ("totalPlayers", "frameAvgMs", "flushAvgFrameMs", "flushP95FrameMs", "flushMaxFrameMs", "pumpAvgFrameMs", "pumpP95FrameMs", "pumpMaxFrameMs", "ondataAvgFrameMs", "feedAvgFrameMs")))


if __name__ == "__main__":
    main()
