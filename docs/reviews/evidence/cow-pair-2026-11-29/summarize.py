"""Verify paired preview benchmark captures and print comparable metrics as JSON."""

from __future__ import annotations

import argparse
import json
import math
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / "tests" / "battle_runtime" / "benchmarks"))
from check_battle_ai_phase1_sla import ALLOC_MODE, FULL_MODE, load_run, sha256  # noqa: E402


def normalize(metric: dict) -> dict:
    calls = metric["call_count"]
    if type(calls) is not int or calls < 0:
        raise ValueError(f"invalid sample count: {calls}")
    usec = metric["total_usec"]
    byte_count = metric["total_bytes"]
    if not (math.isfinite(usec) and usec >= 0 and type(byte_count) is int and byte_count >= 0):
        raise ValueError(f"invalid measurement: {metric}")
    if calls == 0 and (usec != 0 or byte_count != 0):
        raise ValueError(f"non-zero totals without a sample: {metric}")
    return {
        **metric,
        "usec_per_call": usec / calls if calls else None,
        "bytes_per_call": byte_count / calls if calls else None,
    }


def load_summary(path: Path, scenario_id: str, mode: str) -> tuple[dict, dict]:
    report, scenario, provenance = load_run(path, scenario_id, mode)
    probe = scenario["decision_probe"]
    metrics = probe["preview_comparison"]
    timing_keys = (
        "preview:skill",
        "BoardFork",
        "BranchSignature",
        "board_fork_inside_preview_skill",
        "branch_signature_inside_preview_skill",
    )
    timings = {key: normalize(metrics[key]) for key in timing_keys}
    for phase, keys in {
        "fork_backed_samples": ("fork_input_owned_counts", "fork_result_owned_counts"),
        "BranchSignature": ("signature_owned_counts", "signature_serialized_counts"),
    }.items():
        expected = metrics[phase] if phase == "fork_backed_samples" else timings[phase]["call_count"]
        for key in keys:
            if sum(metrics[key].values()) != expected:
                raise ValueError(f"{path}: {key} sample count differs from {phase}")
    decision = normalize({
        **probe["timings"]["decision_wall"],
        "total_bytes": probe["decision_allocated_bytes"],
    })
    runs = scenario["runs_meta"]
    if mode == ALLOC_MODE:
        if len(runs) != report["repeat_measured"] or any(
            not run["battle_ended"] or run["termination_reason"] != "battle_ended" for run in runs
        ):
            raise ValueError(f"{path}: incomplete full battle")
        recorded_decisions = sum(run["ai_turns"] for run in runs)
    else:
        if len(runs) != scenario["measured_runs"] or any(
            run["termination_reason"] != "bounded_ai_turns_reached"
            or run["ai_decisions"] != scenario["max_ai_turns"] for run in runs
        ):
            raise ValueError(f"{path}: incomplete bounded prefix")
        recorded_decisions = sum(run["ai_decisions"] for run in runs)
    if decision["call_count"] != recorded_decisions:
        raise ValueError(f"{path}: decision counts differ")
    return {
        "source_revision": provenance["source_revision"],
        "environment_sha256": provenance["environment_sha256"],
        "raw_report_sha256": sha256(path),
        "exit_code": provenance["exit_code"],
        "assembly": report["assembly"],
        "seed_policy": report["seed_policy"],
        "decision_wall": decision,
        "timings": timings,
        "counts": {key: value for key, value in metrics.items() if key not in timing_keys},
        "runs": [{key: value for key, value in run.items() if key != "hotspots"} for run in runs],
    }, report | scenario


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("before_6v40", type=Path)
    parser.add_argument("after_6v40", type=Path)
    parser.add_argument("before_50x50", type=Path)
    parser.add_argument("after_50x50", type=Path)
    args = parser.parse_args()
    result = {}
    for label, scenario, mode, before_path, after_path, fixture_keys in (
        ("6v40", "large_6v40", ALLOC_MODE, args.before_6v40, args.after_6v40,
         ("fixture_version", "completion_policy", "max_iterations", "repeat_total", "repeat_measured")),
        ("50x50", "large_scale_50x50_120u", FULL_MODE, args.before_50x50, args.after_50x50,
         ("fixture_version", "completion_policy", "entity_count", "regular_entity_count",
          "complex_entity_count", "preview_comparison_seeded_prefix", "warmup_ai_turns",
          "max_ai_turns", "max_iterations", "measured_runs")),
    ):
        before, before_report = load_summary(before_path, scenario, mode)
        after, after_report = load_summary(after_path, scenario, mode)
        comparisons = ["source_revision", "environment_sha256", "seed_policy"]
        for key in comparisons:
            if before[key] != after[key]:
                raise ValueError(f"{label}: different {key}")
        for key in fixture_keys:
            if before_report[key] != after_report[key]:
                raise ValueError(f"{label}: different fixture/workload setting {key}")
        if before["assembly"]["assembly_sha256"] == after["assembly"]["assembly_sha256"]:
            raise ValueError(f"{label}: both runs loaded an identical binary")
        for key in ("configuration", "runtime", "os", "architecture", "processor_count"):
            if before["assembly"][key] != after["assembly"][key]:
                raise ValueError(f"{label}: mismatched runtime field {key}")
        result[label] = {
            "fixture": {key: before_report[key] for key in fixture_keys},
            "before": before,
            "after": after,
        }
    for side in ("before", "after"):
        small = result["6v40"][side]["assembly"]["assembly_sha256"]
        large = result["50x50"][side]["assembly"]["assembly_sha256"]
        if small != large:
            raise ValueError(f"{side}: scenarios used different assemblies")
    print(json.dumps(result, ensure_ascii=True, indent=2))


if __name__ == "__main__":
    main()
