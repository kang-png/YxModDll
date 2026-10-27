import hashlib
import json
import statistics
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "artifacts/workshop-preview-benchmark"
POLICIES = ("keep128", "keep16", "clear8", "keep128_batch2")
PHASES = ("first_open", "reopen_5", "browse_all", "browse_back", "closed")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    result = (OUT / "results.txt").read_text(encoding="utf-8-sig").strip()
    assert result.startswith("DONE "), result
    samples = [json.loads(line) for line in (OUT / "benchmark.jsonl").read_text(encoding="utf-8-sig").splitlines()]
    assert len(samples) == len(POLICIES) * len(PHASES) * 3
    assert len({(row["policy"], row["phase"], row["trial"]) for row in samples}) == len(samples)
    counts = {row["dataset"] for row in samples}
    assert len(counts) == 1
    summaries = []
    for policy in POLICIES:
        def values(phase, field):
            rows = [row for row in samples if row["policy"] == policy and row["phase"] == phase]
            assert {row["trial"] for row in rows} == {0, 1, 2}
            return [row[field] for row in rows]

        def median(phase, field):
            return statistics.median(values(phase, field))

        summaries.append({
            "policy": policy,
            "first_8_ready_ms": median("first_open", "readyMs"),
            "first_8_max_frame_work_ms": median("first_open", "maxFrameWorkMs"),
            "reopen_8_mean_work_ms": median("reopen_5", "workMs") / 5,
            "reopen_8_mean_ready_ms": median("reopen_5", "readyMs") / 5,
            "reopen_5_total_decodes": median("reopen_5", "loads"),
            "browse_back_decodes": median("browse_back", "loads"),
            "browse_back_work_ms": median("browse_back", "workMs"),
            "browse_all_max_frame_work_ms": median("browse_all", "maxFrameWorkMs"),
            "browse_all_p95_frame_work_ms": median("browse_all", "p95FrameWorkMs"),
            "peak_cached_count": median("browse_all", "peakCached"),
            "peak_estimated_texture_mib": median("browse_all", "peakEstimatedTextureMiB"),
            "closed_cached_count": median("closed", "endCached"),
            "closed_estimated_texture_mib": median("closed", "endEstimatedTextureMiB"),
        })
    sources = [
        "YxModDll/Mod/UI_WorkShop.cs", "YxModDll/Mod/Emoji/UrlImage.cs",
        "YxModDll/obj/Release/YxModDll-x64.dll", "tests/WorkshopPreviewBenchmark.cs",
        "tools/x64/test-workshop-preview.ps1",
    ]
    report = {
        "runtime": result,
        "conditions": {
            "local_map_thumbnails": next(iter(counts)), "visible_thumbnails": 8,
            "trials": 3, "aggregation": "median of three trials",
            "filesystem_cache": "warmed equally before measurement",
            "measured_path": "production local PNG/JPEG decoder, resizer, cache lookup and LRU eviction",
            "excluded": ["Steam install-folder lookup", "network", "menu layout/drawing", "full-scene frame rate"],
            "memory": "estimated RGBA32 cache storage from actual decoded dimensions; excludes driver overhead and temporary textures",
            "batch_pacing": "60 Hz idle time modeled explicitly because Unity batchmode ignores targetFrameRate",
        },
        "source_sha256": {path: digest(ROOT / path) for path in sources},
        "summaries": summaries,
    }
    (OUT / "summary.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
