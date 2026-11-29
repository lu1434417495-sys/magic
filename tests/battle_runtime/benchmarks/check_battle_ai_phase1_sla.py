#!/usr/bin/env python3
"""Capture fresh benchmark evidence and check the four Phase 1 SLA metrics."""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import re
import subprocess
import sys
import threading
import uuid
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from run_regression_suite import (  # noqa: E402
	find_lifecycle_fatal_lines,
	find_output_error_lines,
	terminate_process_tree,
)


FULL_MODE = "decision_and_distance_band"
ALLOC_MODE = "decision_allocation_only"
DIAGNOSTICS = (
	"mutation_diagnostics",
	"preview_borrow_diagnostics",
	"preview_copy_diagnostics",
)
SHUTDOWN = re.compile(
	r"^\[lifecycle\] shutdown-report reason=TestComplete requested=(\d+) "
	r"effective=(\d+) phase=QuitRequested barrier_skipped=False duplicates=0 failures=0\s*$",
	re.MULTILINE,
)


def require(condition: bool, message: str) -> None:
	if not condition:
		raise ValueError(message)


def sha256(path: Path) -> str:
	with path.open("rb") as file:
		return hashlib.file_digest(file, "sha256").hexdigest()


def copy_output(stream, log) -> None:
	with stream:
		for line in stream:
			log.write(line)
			log.flush()


def capture(args: argparse.Namespace) -> int:
	output = args.output.resolve()
	log = output.with_suffix(".log")
	sidecar = output.with_suffix(".run.json")
	require(not any(path.exists() for path in (output, log, sidecar)), "output already exists")
	command = args.command
	if command and command[0] == "--":
		command = command[1:]
	require(bool(command), "missing benchmark command")
	assembly = args.assembly.resolve(strict=True)
	initial_hash = sha256(assembly)
	cwd = Path.cwd().resolve()
	git = ["git", "-c", f"safe.directory={cwd.as_posix()}"]
	revision = subprocess.check_output([*git, "rev-parse", "HEAD"], text=True).strip()
	status = subprocess.check_output(
		[*git, "status", "--porcelain=v1", "--untracked-files=all"], text=True
	).splitlines()
	output.parent.mkdir(parents=True, exist_ok=True)
	exit_code = 127
	with log.open("xb") as file:
		try:
			process = subprocess.Popen(
				command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, start_new_session=os.name != "nt"
			)
			log_thread = threading.Thread(target=copy_output, args=(process.stdout, file), daemon=True)
			log_thread.start()
			try:
				exit_code = process.wait(timeout=args.timeout_seconds)
			except subprocess.TimeoutExpired:
				terminate_process_tree(process)
				exit_code = 124
			except KeyboardInterrupt:
				terminate_process_tree(process)
				exit_code = 130
			log_thread.join(timeout=5)
			if log_thread.is_alive():
				raise ValueError("benchmark output did not close after process exit")
		except OSError as exception:
			file.write(f"Capture launch failed: {exception}\n".encode())
	sidecar.write_text(
		json.dumps(
			{
				"command": command,
				"cwd": str(cwd),
				"source_revision": revision,
				"worktree_status": status,
				"environment_sha256": sha256(args.environment),
				"expected_assembly_path": str(assembly),
				"assembly_sha256_before": initial_hash,
				"assembly_sha256_after": sha256(assembly),
				"output_sha256": sha256(output) if output.is_file() else None,
				"exit_code": exit_code,
			},
			indent=2,
		)
		+ "\n",
		encoding="utf-8",
	)
	print(f"Benchmark exit={exit_code}, log={log}, provenance={sidecar}", flush=True)
	return exit_code


def load_run(path: Path, scenario_id: str, mode: str, *, allow_relative_failure: bool = False):
	sidecar = json.loads(path.with_suffix(".run.json").read_text(encoding="utf-8"))
	exit_code = sidecar["exit_code"]
	require(exit_code != 124, "benchmark timed out (exit=124)")
	require(
		exit_code == 0 or (allow_relative_failure and exit_code == 1),
		f"benchmark process failed (exit={exit_code})",
	)
	require(sha256(path) == sidecar["output_sha256"], "report hash mismatch")
	report = json.loads(path.read_text(encoding="utf-8"))
	log = path.with_suffix(".log").read_text(encoding="utf-8", errors="replace")
	require(
		SHUTDOWN.findall(log) == [(str(exit_code), str(exit_code))],
		f"missing or abnormal lifecycle shutdown (exit={exit_code})",
	)
	require(
		not find_output_error_lines(log, "") and not find_lifecycle_fatal_lines(log, ""),
		"benchmark log contains output errors or lifecycle failures",
	)
	if exit_code == 1:
		require(report["baseline_regressions"] > 0, "exit=1 was not a relative baseline miss")
		print("6v40 relative baseline failed. Checking the current absolute samples independently.")
	require(report["ai_mutation_guard_enabled"] is False, "mutation guard was enabled")

	assembly = report["assembly"]
	module_id = assembly["assembly_mvid"]
	require(isinstance(module_id, str) and uuid.UUID(module_id).int != 0, "missing loaded assembly MVID")
	require(assembly["probe_schema"] == 1 and assembly["probe_mode"] == mode, "wrong probe mode")
	require(assembly["configuration"] in {"Debug", "Release"}, "unknown assembly configuration")
	require(all(assembly[key] is False for key in DIAGNOSTICS), "diagnostic defines were enabled")
	require(
		Path(assembly["assembly_path"]).resolve() == Path(sidecar["expected_assembly_path"]).resolve()
		and assembly["assembly_sha256"] == sidecar["assembly_sha256_before"]
		and assembly["assembly_sha256"] == sidecar["assembly_sha256_after"],
		"loaded assembly differs from captured build",
	)
	require(
		sidecar["source_revision"].startswith(report["git_commit"]) and len(report["git_commit"]) >= 7,
		"benchmark revision differs from checkout",
	)
	require(scenario_id in report["scenarios"], f"missing scenario {scenario_id}")
	return report, report["scenarios"][scenario_id], sidecar


def positive_count(value, name: str) -> int:
	require(type(value) is int and value > 0, f"{name} has zero/missing/invalid samples")
	return value


def average_usec(metric: dict, name: str) -> float:
	count = positive_count(metric["call_count"], name)
	total = metric["total_usec"]
	require(type(total) in (int, float) and math.isfinite(total) and total > 0, f"invalid {name} total")
	return total / count


def verify_full_battle(report: dict, scenario: dict) -> None:
	runs = scenario["runs_meta"]
	require(
		report["repeat_measured"] >= 3 and len(runs) == report["repeat_measured"],
		"6v40 did not produce at least three measured runs",
	)
	require(
		all(
			run["battle_ended"] is True
			and run["termination_reason"] == "battle_ended"
			and run["trace_balanced"] is True
			and run["trace_truncated"] is False
			for run in runs
		),
		"6v40 has a non-completing, imbalanced, or truncated run",
	)


def check_decision(path: Path) -> list[str]:
	report, scenario, _ = load_run(path, "large_6v40", FULL_MODE, allow_relative_failure=True)
	verify_full_battle(report, scenario)
	choose = scenario["layers"]["choose_command"]
	wall = scenario["decision_probe"]["timings"]["decision_wall"]
	choose_us = average_usec(choose, "choose_command")
	wall_us = average_usec(wall, "decision_wall")
	require(choose["call_count"] == wall["call_count"], "decision sample counts differ")
	print(f"6v40 choose_command {choose_us:.3f}µs (p95={choose['p95_usec']}µs), "
		f"decision_wall {wall_us:.3f}µs, n={wall['call_count']}")
	return [] if wall_us < 600 and choose_us < 600 else ["6v40 decision average must be <600µs"]


def check_movement(path: Path) -> list[str]:
	report, scenario, _ = load_run(path, "large_scale_50x50_120u", FULL_MODE)
	require(
		report["completion_policy"] == "bounded_ai_turns_diagnostic"
		and scenario["cell_count"] == 2500
		and scenario["entity_count"] == 120,
		"wrong large-scale fixture",
	)
	runs = scenario["runs_meta"]
	require(
		scenario["measured_runs"] >= 3 and len(runs) == scenario["measured_runs"]
		and scenario["trace_balanced"] is True and scenario["trace_truncated"] is False
		and all(
			run["termination_reason"] == "bounded_ai_turns_reached"
			and run["ai_decisions"] == scenario["max_ai_turns"]
			for run in runs
		),
		"50x50 has incomplete, imbalanced, or truncated runs",
	)
	probe = scenario["decision_probe"]
	timings = probe["timings"]
	for stage in (
		"distance_band", "move_cost_signature", "actor_grid_bake", "topology_lookup",
		"distance_field_lookup", "enumerate_goals", "search",
		"sort_goals", "sort_candidates", "materialize",
	):
		print(f"50x50 {stage} {average_usec(timings[stage], stage):.3f}µs, "
			f"n={timings[stage]['call_count']}")
	path_metric = timings["distance_band_with_search"]
	path_us = average_usec(path_metric, "distance_band_with_search")
	first_queries = positive_count(probe["decisions_with_distance_band_query"], "first queries")
	settled = positive_count(probe["settled_search_nodes"], "settled search nodes")
	print(f"50x50 distance_band_with_search {path_us:.3f}µs, "
		f"n={path_metric['call_count']}, settled_nodes={settled}")
	failures = [] if path_us < 400 else ["50x50 distance-band queries with search must average <400µs"]
	for cache in ("topology", "distance_field", "path_result"):
		counts = probe["caches"][cache]
		hits = counts["first_query_cross_step_hits"]
		other = counts["first_query_other_hits"]
		misses = counts["first_query_misses"]
		lookups = hits + other + misses
		require(
			0 < lookups <= first_queries
			and hits >= 0 and other >= 0 and misses >= 0
			and hits + other <= counts["hits"] and misses <= counts["misses"],
			f"{cache} has zero or inconsistent first-query samples",
		)
		print(f"50x50 {cache} {counts['hits']}/{counts['misses']} total hit/miss, "
			f"cross-step {hits}/{lookups} ({hits / lookups:.2%}), "
			f"other first-query hits={other}, bypassed={first_queries - lookups}")
		if cache != "path_result" and hits * 10 <= lookups * 9:
			failures.append(f"50x50 {cache} first-query cross-step hits must exceed 90%")
	return failures


def check_allocations(before_path: Path, after_path: Path) -> list[str]:
	before, before_scenario, before_run = load_run(before_path, "large_6v40", ALLOC_MODE)
	after, after_scenario, after_run = load_run(after_path, "large_6v40", ALLOC_MODE)
	require(
		before["assembly"]["assembly_sha256"] != after["assembly"]["assembly_sha256"],
		"reference and candidate use the same binary",
	)
	require(
		before_run["environment_sha256"] == after_run["environment_sha256"],
		"environment fingerprint differs",
	)
	for key in ("godot_version", "fixture_version", "fixture_contract", "repeat_total",
				"repeat_measured", "completion_policy", "max_iterations", "seed_policy"):
		require(before[key] == after[key], f"allocation fixture/build differs in {key}")
	for key in ("configuration", "runtime", "os", "architecture", "processor_count"):
		require(before["assembly"][key] == after["assembly"][key], f"allocation build differs in {key}")

	samples = []
	for report, scenario in ((before, before_scenario), (after, after_scenario)):
		verify_full_battle(report, scenario)
		probe = scenario["decision_probe"]
		count = positive_count(probe["timings"]["decision_wall"]["call_count"], "allocation decisions")
		byte_count = positive_count(probe["decision_allocated_bytes"], "allocated bytes")
		samples.append((byte_count, count))
	(before_bytes, before_count), (after_bytes, after_count) = samples
	old = before_bytes / before_count
	new = after_bytes / after_count
	reduction = 1 - new / old
	print(f"6v40 allocations {old:.2f} B/decision (n={before_count}) → "
		f"{new:.2f} B/decision (n={after_count}), reduction={reduction:.2%}")
	return [] if after_bytes * before_count * 10 < before_bytes * after_count else [
		"6v40 decision allocations must fall by more than 90%"
	]


def check(args: argparse.Namespace) -> int:
	failures = []
	for label, action, paths in (
		("6v40 decision", check_decision, (args.six,)),
		("50x50 movement", check_movement, (args.large,)),
		("6v40 allocations", check_allocations, (args.before_alloc, args.after_alloc)),
	):
		try:
			failures.extend(action(*paths))
		except (OSError, KeyError, TypeError, ValueError) as exception:
			failures.append(f"{label}: invalid or missing evidence: {exception}")
	for failure in failures:
		print(f"T1.6 FAIL: {failure}", file=sys.stderr)
	return int(bool(failures))


def main() -> int:
	sys.stdout.reconfigure(encoding="utf-8", line_buffering=True)
	sys.stderr.reconfigure(encoding="utf-8", line_buffering=True)
	parser = argparse.ArgumentParser(description=__doc__)
	subparsers = parser.add_subparsers(required=True)
	record = subparsers.add_parser("capture")
	record.add_argument("--output", type=Path, required=True)
	record.add_argument("--assembly", type=Path, required=True)
	record.add_argument("--environment", type=Path, required=True)
	record.add_argument("--timeout-seconds", type=int, default=45 * 60)
	record.add_argument("command", nargs=argparse.REMAINDER)
	record.set_defaults(handler=capture)
	verify = subparsers.add_parser("check")
	verify.add_argument("--six", type=Path, required=True)
	verify.add_argument("--large", type=Path, required=True)
	verify.add_argument("--before-alloc", type=Path, required=True)
	verify.add_argument("--after-alloc", type=Path, required=True)
	verify.set_defaults(handler=check)
	args = parser.parse_args()
	try:
		return args.handler(args)
	except (OSError, subprocess.CalledProcessError, ValueError) as exception:
		print(f"T1.6 FAIL: {exception}", file=sys.stderr)
		return 1


if __name__ == "__main__":
	raise SystemExit(main())
