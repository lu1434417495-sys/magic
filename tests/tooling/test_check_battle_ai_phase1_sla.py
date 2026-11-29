from __future__ import annotations

import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path


sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "battle_runtime" / "benchmarks"))
import check_battle_ai_phase1_sla as gate


class Phase1DecisionEvidenceTests(unittest.TestCase):
	def setUp(self) -> None:
		directory = tempfile.TemporaryDirectory()
		self.addCleanup(directory.cleanup)
		self.output = Path(directory.name) / "6v40.json"
		self.revision = "a" * 40
		self.dll = Path(directory.name) / "magic.dll"
		self.dll.write_bytes(b"test assembly")
		self.assembly_hash = gate.sha256(self.dll)
		self.scenario = {
			"layers": {
				"choose_command": {"call_count": 10, "total_usec": 5_000, "p95_usec": 550},
			},
			"decision_probe": {
				"timings": {"decision_wall": {"call_count": 10, "total_usec": 5_999}},
			},
			"runs_meta": [
				{
					"battle_ended": True,
					"termination_reason": "battle_ended",
					"trace_balanced": True,
					"trace_truncated": False,
				}
				for _ in range(3)
			],
		}
		self.report = {
			"git_commit": self.revision[:7],
			"repeat_measured": 3,
			"ai_mutation_guard_enabled": False,
			"baseline_regressions": 0,
			"assembly": {
				"assembly_path": str(self.dll),
				"assembly_sha256": self.assembly_hash,
				"assembly_mvid": "79b0d81f-6385-4531-803a-1220e287c739",
				"configuration": "Debug",
				"probe_schema": 1,
				"probe_mode": gate.FULL_MODE,
				**dict.fromkeys(gate.DIAGNOSTICS, False),
			},
			"scenarios": {"large_6v40": self.scenario},
		}
		capture_stdout = contextlib.redirect_stdout(io.StringIO())
		capture_stdout.__enter__()
		self.addCleanup(capture_stdout.__exit__, None, None, None)

	def write_evidence(self, exit_code: int = 0) -> None:
		self.output.write_text(json.dumps(self.report), encoding="utf-8")
		sidecar = {
			"exit_code": exit_code,
			"source_revision": self.revision,
			"output_sha256": gate.sha256(self.output),
			"expected_assembly_path": str(self.dll),
			"assembly_sha256_before": self.assembly_hash,
			"assembly_sha256_after": self.assembly_hash,
		}
		self.output.with_suffix(".run.json").write_text(json.dumps(sidecar), encoding="utf-8")
		self.output.with_suffix(".log").write_text(
			f"[lifecycle] shutdown-report reason=TestComplete requested={exit_code} "
			f"effective={exit_code} phase=QuitRequested barrier_skipped=False duplicates=0 failures=0\n",
			encoding="utf-8",
		)

	def test_exact_600_usec_boundary_fails(self) -> None:
		self.write_evidence()
		self.assertEqual(gate.check_decision(self.output), [])
		self.scenario["decision_probe"]["timings"]["decision_wall"]["total_usec"] = 6_000
		self.write_evidence()
		self.assertIn("<600", gate.check_decision(self.output)[0])

	def test_missing_scenario_and_metric_are_detected(self) -> None:
		del self.scenario["layers"]["choose_command"]
		self.write_evidence()
		with self.assertRaises(KeyError):
			gate.check_decision(self.output)
		self.report["scenarios"] = {}
		self.write_evidence()
		with self.assertRaisesRegex(ValueError, "missing scenario"):
			gate.check_decision(self.output)

	def test_zero_samples_fail(self) -> None:
		self.scenario["layers"]["choose_command"]["call_count"] = 0
		self.write_evidence()
		with self.assertRaisesRegex(ValueError, "zero/missing/invalid samples"):
			gate.check_decision(self.output)

	def test_abnormal_exit_cannot_authorize_a_complete_json(self) -> None:
		for exit_code in (1, 124, 137):
			with self.subTest(exit_code=exit_code):
				self.write_evidence(exit_code)
				with self.assertRaises(ValueError):
					gate.check_decision(self.output)

	def test_relative_failure_is_checked_separately_from_absolute_budget(self) -> None:
		self.report["baseline_regressions"] = 1
		self.write_evidence(exit_code=1)
		self.assertEqual(gate.check_decision(self.output), [])
		with self.output.with_suffix(".log").open("a", encoding="utf-8") as log:
			log.write("ERROR: lifecycle leak\n")
		with self.assertRaisesRegex(ValueError, "output errors"):
			gate.check_decision(self.output)

	def test_loaded_assembly_hash_must_match(self) -> None:
		self.report["assembly"]["assembly_sha256"] = "incorrect"
		self.write_evidence()
		with self.assertRaisesRegex(ValueError, "loaded assembly differs"):
			gate.check_decision(self.output)


if __name__ == "__main__":
	unittest.main()
