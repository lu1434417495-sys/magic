from __future__ import annotations

import importlib.util
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[1] / "export" / "run_windows_export_smoke.py"
spec = importlib.util.spec_from_file_location("windows_export_smoke", SCRIPT)
smoke = importlib.util.module_from_spec(spec)
spec.loader.exec_module(smoke)


class ExpectedContentTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        for domain in smoke.CONTENT_DOMAINS:
            directory = self.root / "data" / "configs" / "json" / domain
            directory.mkdir(parents=True)
            self.write_domain(domain, [{"id": domain}])

    def write_domain(self, domain, entries):
        path = self.root / "data" / "configs" / "json" / domain / "content.json"
        path.write_text(json.dumps({"domain": domain, "entries": entries}), encoding="utf-8")
        return path

    def test_growth_changes_count_and_hash(self):
        before = smoke._build_expected_content(self.root)
        self.write_domain("items", [{"id": "first"}, {"id": "second"}])
        after = smoke._build_expected_content(self.root)
        key = "res://data/configs/json/items/content.json"
        self.assertEqual(before["entry_counts"]["items"], 1)
        self.assertEqual(after["entry_counts"]["items"], 2)
        self.assertNotEqual(before["file_sha256"][key], after["file_sha256"][key])

    def test_snapshot_retains_missing_file_and_entry_expectations(self):
        item_path = self.write_domain("items", [{"id": "one"}, {"id": "two"}])
        baseline = smoke._build_expected_content(self.root)
        self.write_domain("items", [{"id": "one"}])
        reduced = smoke._build_expected_content(self.root)
        self.assertNotEqual(baseline["entry_counts"]["items"], reduced["entry_counts"]["items"])
        item_path.unlink()
        self.assertIn("res://data/configs/json/items/content.json", baseline["file_sha256"])
        with self.assertRaises(ValueError):
            smoke._build_expected_content(self.root)

    def test_invalid_sources_fail(self):
        path = self.write_domain("items", [None])
        with self.assertRaises(ValueError):
            smoke._build_expected_content(self.root)
        path.write_text('{"domain":"items","entries":[NaN]}', encoding="utf-8")
        with self.assertRaises(ValueError):
            smoke._build_expected_content(self.root)
        path.unlink()
        with self.assertRaises(ValueError):
            smoke._build_expected_content(self.root)

    @unittest.skipUnless(os.name == "nt", "launcher requires Windows")
    def test_all_cases_receive_fixed_pre_export_manifest(self):
        expected = smoke._build_expected_content(self.root)
        seen = []

        def run(command, *, cwd, timeout_seconds, env=None):
            if "--export-release" in command:
                Path(command[-1]).touch()
                self.write_domain("items", [{"id": "mutated"}, {"id": "later"}])
                return subprocess.CompletedProcess(command, 0, "", "")
            seen.append(json.loads(env[smoke.EXPECTED_CONTENT_ENV]))
            case = command[-1].split("=", 1)[1]
            _, code, marker = next(entry for entry in smoke.CASES if entry[0] == case)
            return subprocess.CompletedProcess(command, code, marker, "")

        with mock.patch.object(smoke, "__file__", str(self.root / "tests" / "export" / "script.py")), \
             mock.patch.object(smoke.shutil, "which", return_value="godot"), \
             mock.patch.object(smoke, "_run", side_effect=run):
            self.assertEqual(smoke.main(), 0)
        self.assertEqual(seen, [expected] * len(smoke.CASES))


    @unittest.skipUnless(os.name == "nt", "launcher requires Windows")
    def test_unexpected_failure_marker_does_not_pass_negative_cases(self):
        for failed_case, _, _ in smoke.CASES[1:]:
            with self.subTest(case=failed_case):
                def run(command, *, cwd, timeout_seconds, env=None):
                    if "--export-release" in command:
                        Path(command[-1]).touch()
                        return subprocess.CompletedProcess(command, 0, "", "")
                    case = command[-1].split("=", 1)[1]
                    _, code, marker = next(entry for entry in smoke.CASES if entry[0] == case)
                    if case == failed_case:
                        marker = f"WINDOWS_EXPORT_SMOKE_FAIL case={case}"
                    return subprocess.CompletedProcess(command, code, marker, "")

                with mock.patch.object(smoke, "__file__", str(self.root / "tests" / "export" / "script.py")), \
                     mock.patch.object(smoke.shutil, "which", return_value="godot"), \
                     mock.patch.object(smoke, "_run", side_effect=run):
                    self.assertEqual(smoke.main(), 1)


if __name__ == "__main__":
    unittest.main()
