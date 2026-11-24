"""EA-G01..G04 of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation-test-cases.md.

Every destructive case runs against a temporary repository root created by the test; the real
repository is only read (its manifest check, project files and CI workflow).
"""

import contextlib
import copy
import hashlib
import importlib.util
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ElementTree
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
TOOL_DIR = ROOT / "tools" / "equipment_ability_contract_codegen"
GENERATOR = TOOL_DIR / "generate_equipment_ability_contract.py"
TARGETS = TOOL_DIR / "EquipmentAbilityContractCodegen.targets"
CONTENT_DIR = "scripts/systems/content/equipment_abilities/generated"
PROGRESSION_DIR = "scripts/player/progression/equipment_abilities/generated"
MANIFEST_RELATIVE = "tools/equipment_ability_contract_codegen/equipment_ability_contract.json"
RUNTIME_VISIBLE = [
    "EquipmentAbilityActionKind",
    "EquipmentAbilityConditionKind",
    "EquipmentAbilityFactKind",
    "EquipmentAbilityKindWire",
]


def load_generator():
    spec = importlib.util.spec_from_file_location("generate_equipment_ability_contract", GENERATOR)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


gen = load_generator()


def small_manifest():
    """A test-owned manifest; it is not the production 28-kind allowlist."""
    return {
        "schema_version": 2,
        "runtime_visible_types": list(RUNTIME_VISIBLE),
        "conversion_defaults": {
            "from_dto": {"method": "FromDto", "arguments": ["value", "context", "pointer", "diagnostics"]},
            "to_dto": {"method": "ToDto", "arguments": ["value"]},
            "project": {"method": "ProjectPayload", "arguments": ["value"]},
        },
        "conditions": [
            {
                "order": 1,
                "wire_id": "probe_condition",
                "enum": "ProbeCondition",
                "dto": "ProbeConditionDto",
                "import_model": "ProbeConditionImport",
                "definition": "ProbeConditionDefinition",
                "validator": None,
                "fields": [
                    {"name": "status_id", "codec": "text"},
                    {
                        "name": "mode",
                        "codec": "text",
                        "default": "static",
                        "to_dto_coalesce": True,
                        "project_coalesce": True,
                        "project": "Rules.ToMode",
                    },
                    {"name": "count", "codec": "value", "project_min": 1},
                    {"name": "label", "codec": "value", "project_coalesce": True},
                    {"name": "tags", "codec": "string_names"},
                    {"name": "dice", "codec": "object", "project": "ProjectDice"},
                    {"name": "weights", "codec": "object_list", "project": "ProjectWeights"},
                    {"name": "extra", "codec": "named", "from_dto": "MapExtra", "to_dto": "MapExtra", "project": "ProjectExtra"},
                ],
            }
        ],
        "actions": [
            {
                "order": 2,
                "wire_id": "probe_beta",
                "enum": "ProbeBeta",
                "dto": "ProbeBetaDto",
                "import_model": "ProbeBetaImport",
                "definition": "ProbeBetaDefinition",
                "project": {"method": "ProjectBeta", "arguments": ["value"]},
                "validator": {"method": "Validators.ValidateBeta", "arguments": ["payload", "path", "trigger", "errors"]},
                "consumer_support": "execution",
                "state_access": "writes_declared_target_mark",
                "fatal_success": True,
            },
            {
                "order": 1,
                "wire_id": "probe_alpha",
                "enum": "ProbeAlpha",
                "dto": "ProbeAlphaDto",
                "import_model": "ProbeAlphaImport",
                "definition": "ProbeAlphaDefinition",
                "from_dto": {"method": "FromAlpha", "arguments": ["value"]},
                "validator": {"method": "ValidateAlpha", "arguments": ["payload", "context", "path", "errors"]},
                "consumer_support": "with_preview",
                "state_access": "none",
                "fatal_success": False,
            },
        ],
        "facts": [
            {
                "order": 1,
                "wire_id": "probe_count",
                "enum": "ProbeCount",
                "wire_authorable": True,
                "value_type": "int",
                "subject_policy": "required",
                "event_fact": False,
                "granted_availability": True,
                "aggregated": True,
            },
            {
                "order": 2,
                "wire_id": "probe_event",
                "enum": "ProbeEvent",
                "wire_authorable": True,
                "value_type": "bool",
                "subject_policy": "ignored",
                "event_fact": True,
                "granted_availability": False,
                "aggregated": False,
            },
            {"order": 3, "wire_id": "probe_internal", "enum": "ProbeInternal", "wire_authorable": False},
        ],
        "lanes": [
            {
                "order": 1,
                "lane_id": "probe.lane",
                "note": "Probe lane.",
                "trigger": "on_probe",
                "timing": "after_probe",
                "action_kinds": ["probe_beta", "probe_alpha"],
                "reaction_roll_gate": True,
                "action_roll_gate": False,
                "outcome_actions": True,
                "once_scope": False,
                "cooldown": True,
                "captured_event_facts": ["probe_event", "probe_internal"],
                "requires_linked_bonus_damage_state": True,
            }
        ],
        "compare_operators": ["eq", "gt"],
        "roll_gate_compare_operators": ["eq"],
        "subjects": {"reaction_unit": ["source"], "holder": ["", "source"], "holder_anchor": ["source"]},
        "vocabulary": {
            "triggers": [{"wire_id": "on_probe", "enum": "OnProbe"}],
            "timings": [{"wire_id": "after_probe", "enum": "AfterProbe"}],
            "condition_group_modes": ["", "all"],
            "fact_query_kinds": ["fact", "literal"],
            "fact_subjects": ["", "source"],
            "fact_aggregations": ["", "value"],
            "fact_value_kinds": ["", "bool", "int", "source"],
        },
        "json_serializable_support_types": ["ProbeRootDto", "System.Text.Json.JsonElement"],
        "nullability": {
            "shapes": {"nullable": [""], "rolled": ["", "roll/terms/*/bonus"]},
            "containers": {"main_actions": "/rows/*/actions/*", "side_actions": "/rows/*/side/*"},
            "action_wrapper_rules": [{"field": "gate", "shape": "rolled", "containers": ["main_actions"]}],
            "action_payload_rules": [
                {"field": "amount", "shape": "nullable", "actions": ["probe_alpha"], "containers": ["main_actions", "side_actions"]}
            ],
            "direct_rules": [{"path": "/rows/*/note", "shape": "nullable"}],
        },
    }


def layer_rules(visible=RUNTIME_VISIBLE, extra=()):
    overrides = [{"symbol": f"T:{name}", "layer": "content_definition"} for name in visible]
    overrides += [{"symbol": f"T:{name}", "layer": "content_definition"} for name in extra]
    overrides.append({"symbol": "T:UnrelatedType", "layer": "domain_state"})
    return {"schemaVersion": 1, "symbolOverrides": overrides}


class TempRepo:
    """A minimal repository root owned by one test."""

    def __init__(self, manifest=None, rules=None, name="root"):
        self._temp = tempfile.TemporaryDirectory(prefix="eac-codegen-")
        self.parent = Path(self._temp.name)
        self.root = self.parent / name
        (self.root / "tools" / "equipment_ability_contract_codegen").mkdir(parents=True)
        (self.root / "tools" / "architecture").mkdir(parents=True)
        self.write_manifest(manifest if manifest is not None else small_manifest())
        self.write_rules(rules if rules is not None else layer_rules())

    def write_manifest(self, manifest):
        text = manifest if isinstance(manifest, str) else json.dumps(manifest, indent=2)
        (self.root / MANIFEST_RELATIVE).write_text(text, encoding="utf-8", newline="\n")

    def write_rules(self, rules):
        (self.root / "tools" / "architecture" / "layer_rules.json").write_text(json.dumps(rules), encoding="utf-8")

    def path(self, relative):
        return self.root / relative

    def close(self):
        self._temp.cleanup()


def run_tool(root, *args):
    completed = subprocess.run(
        [sys.executable, str(GENERATOR), *args, "--repo-root", str(root)],
        capture_output=True,
        text=True,
        encoding="utf-8",
    )
    return completed.returncode, completed.stdout, completed.stderr


def tree(root):
    """Every file under root: relative path -> (sha256, mtime_ns)."""
    result = {}
    for path in sorted(Path(root).rglob("*")):
        if path.is_file():
            result[path.relative_to(root).as_posix()] = (
                hashlib.sha256(path.read_bytes()).hexdigest(),
                path.stat().st_mtime_ns,
            )
    return result


def strip_header(data: bytes) -> bytes:
    return data.split(b"\n", 2)[2]


GOLDEN_NULLABILITY_BODY = """
#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;

/// <summary>
/// Schema pointers where an explicit JSON null is legal, expanded from the manifest's named
/// nullable shapes. Template merge consults them before the payload kind is known.
/// </summary>
internal static class EquipmentAbilityNullabilityPaths
{
    internal static IReadOnlyList<string> Paths { get; } =
        new ReadOnlyCollection<string>(new[]
        {
            "/rows/*/actions/*/gate",
            "/rows/*/actions/*/gate/roll/terms/*/bonus",
            "/rows/*/actions/*/payload/amount",
            "/rows/*/note",
            "/rows/*/side/*/payload/amount",
        });
}
"""

GOLDEN_FRAGMENTS = {
    f"{CONTENT_DIR}/EquipmentAbilitySupportContract.Generated.cs": [
        "public enum EquipmentAbilityActionKind\n{\n    None = 0,\n    ProbeAlpha,\n    ProbeBeta,\n}\n",
        "public enum EquipmentAbilityFactKind\n{\n    None = 0,\n    ProbeCount,\n    ProbeEvent,\n    ProbeInternal,\n}\n",
        '        (EquipmentAbilityActionKind.ProbeAlpha, "probe_alpha"),\n        (EquipmentAbilityActionKind.ProbeBeta, "probe_beta"),\n',
        "            EquipmentAbilityFactKind.None => false,\n            EquipmentAbilityFactKind.ProbeInternal => false,\n            _ => true,\n",
        '    internal static IReadOnlyList<string> FatalSuccessActionKinds { get; } =\n        Values("probe_beta");\n',
        '            // Probe lane.\n'
        '            Lane("probe.lane", "on_probe", "after_probe",\n'
        '                Values("probe_beta", "probe_alpha"),\n'
        "                reactionRollGate: true, actionRollGate: false, outcome: true,\n"
        "                onceScope: false, cooldown: true,\n"
        '                facts: Values("probe_event", "probe_internal")) with { RequiresLinkedBonusDamageState = true },\n',
        '            Fact("probe_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required, eventFact: false, availability: true),\n'
        '            Fact("probe_event", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true, availability: false),\n'
        "        });\n",
        '    internal static IReadOnlyList<string> RuntimeOnlyFacts { get; } =\n        Values("probe_internal");\n',
        '    internal static IReadOnlyList<string> AggregatedFacts { get; } =\n        Values("probe_count");\n',
    ],
    f"{CONTENT_DIR}/EquipmentAbilityClosedVocabulary.Generated.cs": [
        '    internal static IReadOnlyList<string> TriggerValues { get; } = Values("on_probe");\n'
        '    internal static IReadOnlyList<string> TimingValues { get; } = Values("after_probe");\n'
        '    internal static IReadOnlyList<string> ConditionGroupModeValues { get; } = Values("", "all");\n',
        "    internal static IReadOnlyList<string> FactIdValues { get; } = EquipmentAbilityKindWire.AuthorableFactWireIds;\n",
        '    internal static IReadOnlyList<string> FactValueKindValues { get; } = Values("", "bool", "int", "source");\n',
        '    internal static bool IsKnownFactSubject(string? value) => FactSubjectSet.Contains(value ?? "");\n',
    ],
    f"{CONTENT_DIR}/EquipmentAbilityImportGraphMapper.Payloads.Generated.cs": [
        "    internal static ProbeConditionImport FromDto(\n"
        "        ProbeConditionDto value,\n"
        "        JsonContentEntryContext context,\n"
        "        string pointer,\n"
        "        List<ContentJsonDiagnostic> diagnostics\n"
        "    )\n"
        "    {\n"
        "        ArgumentNullException.ThrowIfNull(value);\n"
        "        return new ProbeConditionImport\n"
        "        {\n"
        '            status_id = value.StatusId ?? "",\n'
        '            mode = value.Mode ?? "static",\n'
        "            count = value.Count,\n"
        "            label = value.Label,\n"
        "            tags = MapStringNames(value.Tags),\n"
        '            dice = value.Dice == null ? null! : FromDto(value.Dice, context, $"{pointer}/dice", diagnostics),\n'
        '            weights = Map(value.Weights, (item, index) => FromDto(item, context, $"{pointer}/weights/{index}", diagnostics)),\n'
        "            extra = MapExtra(value.Extra),\n"
        "        };\n"
        "    }\n",
        "    internal static ProbeConditionDto ToDto(ProbeConditionImport value)\n"
        "    {\n"
        "        ArgumentNullException.ThrowIfNull(value);\n"
        "        return new ProbeConditionDto\n"
        "        {\n"
        "            StatusId = value.status_id,\n"
        '            Mode = value.mode ?? "",\n'
        "            Count = value.count,\n"
        "            Label = value.label,\n"
        "            Tags = MapStringNamesToText(value.tags),\n"
        "            Dice = value.dice == null ? null! : ToDto(value.dice),\n"
        "            Weights = Map(value.weights, static (item, _) => ToDto(item)),\n"
        "            Extra = MapExtra(value.extra),\n"
        "        };\n"
        "    }\n",
    ],
    f"{CONTENT_DIR}/EquipmentAbilityPayloadKindCatalog.Generated.cs": [
        '            Spec<ProbeAlphaDto, ProbeAlphaImport>("probe_alpha"),\n            Spec<ProbeBetaDto, ProbeBetaImport>("probe_beta"),\n',
    ],
    f"{CONTENT_DIR}/EquipmentAbilityImportGraphMapper.Generated.cs": [
        '            case "probe_alpha":\n            {\n'
        "                ProbeAlphaDto? typed = element.Deserialize(EquipmentAbilityJsonSerializerContext.Default.ProbeAlphaDto);\n"
        "                import = typed == null ? null : FromAlpha(typed);\n                return true;\n",
        "                import = typed == null ? null : FromDto(typed, context, pointer, diagnostics);\n",
        "            ProbeBetaImport typed => JsonSerializer.SerializeToElement(ToDto(typed), EquipmentAbilityJsonSerializerContext.Default.ProbeBetaDto),\n",
    ],
    f"{CONTENT_DIR}/EquipmentAbilityJsonSerializerContext.Generated.cs": [
        "[JsonSerializable(typeof(ProbeRootDto))]\n[JsonSerializable(typeof(System.Text.Json.JsonElement))]\n"
        "[JsonSerializable(typeof(ProbeConditionDto))]\n[JsonSerializable(typeof(ProbeAlphaDto))]\n[JsonSerializable(typeof(ProbeBetaDto))]\n"
        "internal partial class EquipmentAbilityJsonSerializerContext : JsonSerializerContext { }\n",
    ],
    f"{PROGRESSION_DIR}/EquipmentAbilityBuiltInHandlerSpecs.Generated.cs": [
        "                [EquipmentAbilityTriggerKind.OnProbe] = new()\n"
        "                {\n"
        "                    Trigger = EquipmentAbilityTriggerKind.OnProbe,\n"
        "                    AllowedTimings = EquipmentAbilityReadOnlySet<EquipmentAbilityTimingKind>.From(\n"
        "                        new[] { EquipmentAbilityTimingKind.AfterProbe }\n"
        "                    ),\n"
        "                },\n",
        '                ["probe_condition"] = Condition("probe_condition", typeof(ProbeConditionDefinition)),\n',
        '                ["probe_alpha"] = Action(\n                    "probe_alpha",\n                    typeof(ProbeAlphaDefinition),\n'
        "                    stateAccess: EquipmentAbilityStateAccessSpec.Empty,\n"
        "                    consumerSupport: ConsumerSupport(includePreview: true)\n                ),\n",
        "                    stateAccess: WritesDeclaredTargetMark(),\n                    consumerSupport: ConsumerSupport(includePreview: false)\n",
    ],
    f"{PROGRESSION_DIR}/EquipmentAbilityDefinitionProjection.Generated.cs": [
        "            ProbeAlphaImport value => ProjectPayload(value),\n            ProbeBetaImport value => ProjectBeta(value),\n            _ => null,\n",
    ],
    f"{PROGRESSION_DIR}/EquipmentAbilityDefinitionProjection.Payloads.Generated.cs": [
        "    private static ProbeConditionDefinition ProjectPayload(ProbeConditionImport value) =>\n"
        "        new ProbeConditionDefinition\n"
        "        {\n"
        "            StatusId = value.status_id,\n"
        '            Mode = Rules.ToMode(value.mode ?? ""),\n'
        "            Count = Math.Max(value.count, 1),\n"
        '            Label = value.label ?? "",\n'
        "            Tags = CopyStringNames(value.tags),\n"
        "            Dice = ProjectDice(value.dice),\n"
        "            Weights = ProjectWeights(value.weights),\n"
        "            Extra = ProjectExtra(value.extra),\n"
        "        };\n",
    ],
    f"{PROGRESSION_DIR}/EquipmentAbilityBindingValidator.Generated.cs": [
        "            case ProbeConditionImport:\n                break;\n",
        "            case ProbeAlphaImport typed:\n                ValidateAlpha(typed, context, path, errors);\n                break;\n",
        "            case ProbeBetaImport typed:\n                Validators.ValidateBeta(typed, path, trigger, errors);\n                break;\n",
    ],
}

EXPECTED_OUTPUTS = sorted(
    [f"{CONTENT_DIR}/.editorconfig", f"{PROGRESSION_DIR}/.editorconfig", f"{CONTENT_DIR}/EquipmentAbilityNullabilityPaths.Generated.cs"]
    + list(GOLDEN_FRAGMENTS)
)


class GenerationIsDeterministicTests(unittest.TestCase):
    """EA-G01."""

    def setUp(self):
        self.repo = TempRepo()
        self.addCleanup(self.repo.close)

    def test_generation_is_deterministic(self):
        code, out, err = run_tool(self.repo.root, "--write")
        self.assertEqual(code, 0, err)
        first = tree(self.repo.root)
        generated = sorted(name for name in first if "/generated/" in name)
        self.assertEqual(generated, EXPECTED_OUTPUTS)

        code, _, err = run_tool(self.repo.root, "--write")
        self.assertEqual(code, 0, err)
        self.assertEqual(tree(self.repo.root), first, "a second write leaves every byte and mtime unchanged")
        code, out, err = run_tool(self.repo.root, "--check")
        self.assertEqual((code, err), (0, ""))
        self.assertIn("up to date", out)

        manifest_hash = hashlib.sha256(self.repo.path(MANIFEST_RELATIVE).read_bytes()).hexdigest()
        temp_markers = {str(self.repo.parent), self.repo.parent.as_posix()}
        for relative in generated:
            data = self.repo.path(relative).read_bytes()
            text = data.decode("utf-8")
            self.assertFalse(data.startswith(b"\xef\xbb\xbf"), f"{relative} has no BOM")
            self.assertNotIn(b"\r", data, f"{relative} uses LF only")
            self.assertTrue(text.endswith("\n") and not text.endswith("\n\n"), f"{relative} ends with one newline")
            comment = "//" if relative.endswith(".cs") else "#"
            lines = text.split("\n")
            self.assertEqual(lines[0], f"{comment} {gen.HEADER_TITLE}")
            self.assertEqual(
                lines[1],
                f"{comment} generator-version: {gen.GENERATOR_VERSION} | manifest-schema-version: 2 | manifest-sha256: {manifest_hash}",
            )
            self.assertIsNone(re.search(r"\b20\d\d-\d\d-\d\d\b|\d\d:\d\d:\d\d", text), f"{relative} has no timestamp")
            for marker in temp_markers:
                self.assertNotIn(marker, text, f"{relative} has no machine path")

        self.assertEqual(
            strip_header(self.repo.path(f"{CONTENT_DIR}/EquipmentAbilityNullabilityPaths.Generated.cs").read_bytes()).decode("utf-8"),
            GOLDEN_NULLABILITY_BODY,
        )
        for relative, fragments in GOLDEN_FRAGMENTS.items():
            text = self.repo.path(relative).read_text(encoding="utf-8")
            for fragment in fragments:
                self.assertIn(fragment, text, f"{relative} contains the expected routing fragment")
        self.assertIn("[*.cs]\ngenerated_code = false\n", self.repo.path(f"{CONTENT_DIR}/.editorconfig").read_text(encoding="utf-8"))

    def test_one_declaration_changes_every_header_but_only_its_body(self):
        self.assertEqual(run_tool(self.repo.root, "--write")[0], 0)
        before = {name: self.repo.path(name).read_bytes() for name in EXPECTED_OUTPUTS}
        manifest = small_manifest()
        manifest["lanes"][0]["cooldown"] = False
        self.repo.write_manifest(manifest)
        self.assertEqual(run_tool(self.repo.root, "--write")[0], 0)
        new_hash = hashlib.sha256(self.repo.path(MANIFEST_RELATIVE).read_bytes()).hexdigest()
        changed_bodies = []
        for name in EXPECTED_OUTPUTS:
            after = self.repo.path(name).read_bytes()
            self.assertIn(new_hash.encode(), after.split(b"\n", 2)[1], f"{name} header carries the new manifest hash")
            if strip_header(after) != strip_header(before[name]):
                changed_bodies.append(name)
        self.assertEqual(changed_bodies, [f"{CONTENT_DIR}/EquipmentAbilitySupportContract.Generated.cs"])


class DriftTests(unittest.TestCase):
    """EA-G02."""

    def setUp(self):
        self.repo = TempRepo()
        self.addCleanup(self.repo.close)
        self.assertEqual(run_tool(self.repo.root, "--write")[0], 0)
        self.clean = tree(self.repo.root)

    def assert_check_fails_without_touching(self, code_fragment):
        snapshot = tree(self.repo.root)
        code, _, err = run_tool(self.repo.root, "--check")
        self.assertEqual(code, 1, err)
        self.assertIn(code_fragment, err)
        self.assertNotIn("Traceback", err)
        self.assertEqual(tree(self.repo.root), snapshot, "check changes no file, hash or mtime")

    def assert_write_restores(self):
        code, _, err = run_tool(self.repo.root, "--write")
        self.assertEqual(code, 0, err)
        self.assertEqual(run_tool(self.repo.root, "--check")[0], 0)
        current = tree(self.repo.root)
        self.assertEqual(sorted(current), sorted(self.clean))
        self.assertEqual({k: v[0] for k, v in current.items()}, {k: v[0] for k, v in self.clean.items()})

    def test_missing_output(self):
        self.repo.path(f"{PROGRESSION_DIR}/EquipmentAbilityBindingValidator.Generated.cs").unlink()
        self.assert_check_fails_without_touching("EACG010")
        self.assert_write_restores()

    def test_one_changed_byte(self):
        target = self.repo.path(f"{CONTENT_DIR}/EquipmentAbilityPayloadKindCatalog.Generated.cs")
        data = bytearray(target.read_bytes())
        data[-2] = ord("X")
        target.write_bytes(bytes(data))
        self.assert_check_fails_without_touching("EACG011")
        self.assert_write_restores()

    def test_stale_managed_output_is_the_only_file_write_deletes(self):
        header = self.repo.path(f"{CONTENT_DIR}/EquipmentAbilityPayloadKindCatalog.Generated.cs").read_bytes().split(b"\n", 2)
        stale = self.repo.path(f"{CONTENT_DIR}/EquipmentAbilityRetired.Generated.cs")
        stale.write_bytes(header[0] + b"\n" + header[1] + b"\ninternal static class Retired { }\n")
        self.assert_check_fails_without_touching("EACG012")
        self.assert_write_restores()
        self.assertFalse(stale.exists())

    def test_failed_single_file_replace_keeps_old_bytes_and_stays_drift(self):
        target_name = f"{CONTENT_DIR}/EquipmentAbilityImportGraphMapper.Generated.cs"
        target = self.repo.path(target_name)
        drifted = target.read_bytes() + b"// drift\n"
        target.write_bytes(drifted)

        def failing_replace(source, destination):
            if Path(destination).name == target.name:
                raise OSError(28, "No space left on device (injected)")
            os.replace(source, destination)

        stderr = io.StringIO()
        with mock.patch.object(gen, "_replace_file", failing_replace), contextlib.redirect_stderr(stderr), contextlib.redirect_stdout(io.StringIO()):
            code = gen.run(self.repo.root, write=True)
        self.assertNotEqual(code, 0)
        self.assertIn("EACG002", stderr.getvalue())
        self.assertEqual(target.read_bytes(), drifted, "the failed file keeps its complete previous bytes")
        self.assertEqual([p.name for p in target.parent.iterdir() if p.name.endswith(".tmp")], [], "no temporary file survives")
        self.assert_check_fails_without_touching("EACG011")
        self.assert_write_restores()


class NonMutatingFailureTests(unittest.TestCase):
    """EA-G03."""

    def setUp(self):
        self.repo = TempRepo()
        self.addCleanup(self.repo.close)
        self.assertEqual(run_tool(self.repo.root, "--write")[0], 0)

    def assert_both_modes(self, expected_code, reason):
        for mode in ("--check", "--write"):
            snapshot = tree(self.repo.parent)
            code, _, err = run_tool(self.repo.root, mode)
            self.assertEqual(code, expected_code, f"{mode}: {err}")
            self.assertIn(reason, err, f"{mode} reports a stable reason")
            self.assertNotIn("Traceback", err)
            self.assertEqual(tree(self.repo.parent), snapshot, f"{mode} leaves the whole tree unchanged")

    def test_godot_uid_sidecar_only_allowed_for_expected_generated_cs(self):
        owned = self.repo.path(f"{CONTENT_DIR}/EquipmentAbilityNullabilityPaths.Generated.cs.uid")
        owned.write_text("uid://owned\n", encoding="utf-8")
        snapshot = tree(self.repo.parent)
        for mode in ("--check", "--write"):
            code, _, err = run_tool(self.repo.root, mode)
            self.assertEqual(code, 0, f"{mode}: {err}")
            self.assertEqual(tree(self.repo.parent), snapshot)

        orphan = self.repo.path(f"{CONTENT_DIR}/Retired.Generated.cs.uid")
        orphan.write_text("uid://orphan\n", encoding="utf-8")
        self.assert_both_modes(1, "EACG013")

    def test_unmanaged_files_block_check_and_write(self):
        # A pending drift proves write did not fix anything before refusing.
        self.repo.path(f"{CONTENT_DIR}/EquipmentAbilityNullabilityPaths.Generated.cs").unlink()
        manual = self.repo.path(f"{PROGRESSION_DIR}/Manual.cs")
        manual.write_text("internal static class Manual { }\n", encoding="utf-8")
        self.assert_both_modes(1, "EACG013")
        manual.write_text(f"// {gen.HEADER_TITLE}\n// generator-version: x\ninternal static class Manual {{ }}\n", encoding="utf-8")
        self.assert_both_modes(1, "EACG013")
        manual.unlink()
        nested = self.repo.path(f"{CONTENT_DIR}/nested")
        nested.mkdir()
        self.assert_both_modes(1, "EACG013")

    def test_invalid_manifests_exit_two_without_writing(self):
        def broken(mutate):
            manifest = small_manifest()
            mutate(manifest)
            return manifest

        cases = {
            "unknown shape": broken(lambda m: m["nullability"]["direct_rules"].append({"path": "/rows/*/x", "shape": "ghost"})),
            "unknown container": broken(lambda m: m["nullability"]["action_wrapper_rules"][0]["containers"].append("ghost_actions")),
            "unknown action 'ghost'": broken(lambda m: m["nullability"]["action_payload_rules"][0]["actions"].append("ghost")),
            "unknown action 'ghost_kind'": broken(lambda m: m["lanes"][0]["action_kinds"].append("ghost_kind")),
            "duplicate order": broken(lambda m: m["actions"][0].update(order=1)),
            "duplicate wire_id": broken(lambda m: m["actions"][0].update(wire_id="probe_alpha")),
            "duplicate nullable path": broken(lambda m: m["nullability"]["direct_rules"].append({"path": "/rows/*/note", "shape": "nullable"})),
            "must not be empty": broken(lambda m: m["nullability"]["action_wrapper_rules"][0].update(field="")),
            "invalid relative path": broken(lambda m: m["nullability"]["action_payload_rules"][0].update(field="amount//x")),
            "must be an absolute JSON pointer": broken(lambda m: m["nullability"]["direct_rules"].append({"path": "", "shape": "nullable"})),
            "invalid value 'Bad-Dto'": broken(lambda m: m["actions"][0].update(dto="Bad-Dto")),
            "invalid value 'Foo;Bar'": broken(lambda m: m["actions"][1]["validator"].update(method="Foo;Bar")),
            "unknown argument 'ctx'": broken(lambda m: m["actions"][1]["validator"].update(arguments=["payload", "ctx"])),
            "unknown key 'output_path'": broken(lambda m: m.update(output_path="../escape")),
            "unknown key 'project_min'": broken(lambda m: m["conditions"][0]["fields"][0].update(project_min=0)),
            "codec 'object' requires 'project'": broken(lambda m: m["conditions"][0]["fields"][5].pop("project")),
            "duplicate name 'count'": broken(lambda m: m["conditions"][0]["fields"].append({"name": "count", "codec": "value"})),
            "'project_min' and 'project' are exclusive": broken(lambda m: m["conditions"][0]["fields"][2].update(project="Clamp")),
            "must be one of": broken(lambda m: m["conditions"][0]["fields"][0].update(codec="reflect")),
            "invalid value 'Bad Name'": broken(lambda m: m["conditions"][0]["fields"][0].update(name="Bad Name")),
            "uses the default conversion entry points": broken(
                lambda m: m["actions"][0].update(fields=[{"name": "amount", "codec": "value"}])
            ),
            "generated field copies need a plain method": broken(
                lambda m: m["conversion_defaults"]["from_dto"].update(arguments=["value"])
            ),
            "lane value 'on_ghost' is not in the vocabulary": broken(lambda m: m["lanes"][0].update(trigger="on_ghost")),
            "'after_ghost' has no lane": broken(
                lambda m: m["vocabulary"]["timings"].append({"wire_id": "after_ghost", "enum": "AfterGhost"})
            ),
            "is not in vocabulary.fact_subjects": broken(lambda m: m["vocabulary"].update(fact_subjects=["", "owner"])),
            "is not in vocabulary.fact_value_kinds": broken(
                lambda m: m["vocabulary"].update(fact_value_kinds=["", "int", "source"])
            ),
            "unsupported version": broken(lambda m: m.update(schema_version=99)),
            "not valid UTF-8 JSON": "{ not json",
        }
        for reason, manifest in cases.items():
            with self.subTest(reason=reason):
                self.repo.write_manifest(manifest)
                self.assert_both_modes(2, reason)
                self.assertIn("EACG001", run_tool(self.repo.root, "--check")[2])

    def test_layer_override_mismatch_is_drift(self):
        self.repo.write_rules(layer_rules(visible=RUNTIME_VISIBLE[:-1]))
        self.assert_both_modes(1, "needs symbolOverride T:EquipmentAbilityKindWire")
        self.repo.write_rules(layer_rules(extra=("EquipmentAbilityPayloadKindCatalog",)))
        self.assert_both_modes(1, "is not runtime-visible but has symbolOverride T:EquipmentAbilityPayloadKindCatalog")

    def test_output_path_guard_rejects_escapes(self):
        before_parent = tree(self.repo.parent)
        candidates = [
            Path("../outside.cs"),
            Path(f"{CONTENT_DIR}/../Escaped.cs"),
            Path(f"{CONTENT_DIR}/../../../../../outside.cs"),
            Path(CONTENT_DIR),
            self.repo.parent / "outside.cs",
            Path("scripts/systems/content/equipment_abilities/generated_sibling/X.cs"),
        ]
        for candidate in candidates:
            with self.subTest(candidate=str(candidate)):
                with self.assertRaises(gen.ToolError):
                    gen.ensure_inside_output_dir(self.repo.root, candidate)
                with self.assertRaises(gen.ToolError):
                    gen.atomic_write(self.repo.root, candidate.as_posix(), b"escape\n")
        self.assertEqual(
            gen.ensure_inside_output_dir(self.repo.root, Path(f"{CONTENT_DIR}/Inside.Generated.cs")),
            (self.repo.root / CONTENT_DIR / "Inside.Generated.cs").resolve(),
        )
        self.assertEqual(tree(self.repo.parent), before_parent, "no file appears inside or outside the root")


class SharedTargetsTests(unittest.TestCase):
    """EA-G04."""

    @staticmethod
    def imports(project):
        root = ElementTree.parse(project).getroot()
        return [
            (project.parent / element.get("Project")).resolve()
            for element in root.iter("Import")
            if element.get("Project")
        ]

    @staticmethod
    def compile_includes(project):
        root = ElementTree.parse(project).getroot()
        return [element.get("Include") for element in root.iter("Compile") if element.get("Include")]

    def test_projects_import_the_shared_targets_once(self):
        magic = ROOT / "magic.csproj"
        cli = ROOT / "tools" / "content_json_validation" / "Magic.ContentJsonValidation.Cli.csproj"
        for project in (magic, cli):
            self.assertEqual(self.imports(project).count(TARGETS.resolve()), 1, f"{project.name} imports the targets once")

        self.assertEqual(self.compile_includes(magic), [], "magic.csproj relies on default globbing for generated files")
        content = [item for item in self.compile_includes(cli) if "equipment_abilities" in item]
        self.assertEqual(
            content,
            ["../../scripts/systems/content/equipment_abilities/**/*.cs"],
            "the CLI links the pure content directory (vocabulary included) once and no progression generated file",
        )

        targets = ElementTree.parse(TARGETS).getroot()
        target = next(element for element in targets.iter("Target") if element.get("Name") == "CheckEquipmentAbilityContractGeneration")
        self.assertEqual(target.get("BeforeTargets"), "CoreCompile")
        self.assertEqual(target.get("Condition"), "'$(DesignTimeBuild)' != 'true'")
        self.assertIsNone(target.get("Inputs"), "the check is never skipped by timestamps")
        command = next(target.iter("Exec")).get("Command")
        self.assertIn("--check", command)
        self.assertNotIn("--write", command)

    def test_ci_discovers_generator_and_cli_tests_and_gates_regressions(self):
        workflow = (ROOT / ".github" / "workflows" / "ci.yml").read_text(encoding="utf-8")
        jobs = re.split(r"\n  (?=[a-z-]+:\n)", workflow.split("\njobs:\n", 1)[1])
        by_name = {job.split(":", 1)[0].strip(): job for job in jobs}
        contracts = by_name["content-contracts"]
        self.assertIn("generate_equipment_ability_contract.py --check", contracts)
        self.assertIn("-p 'test_equipment_ability_contract_codegen.py'", contracts)
        self.assertIn("-p 'test_content_json_validation_cli.py'", contracts)
        self.assertIn("Magic.ContentJsonValidation.Cli.csproj", contracts)
        self.assertIn("needs: content-contracts", by_name["regressions"])
        self.assertIn("needs: [content-contracts, regressions]", by_name["validate"])
        self.assertIn('test "${CONTRACTS_RESULT}" = success', by_name["validate"])

    @unittest.skipIf(shutil.which("dotnet") is None, "dotnet is not installed")
    def test_shared_targets_enforce_read_only_check(self):
        # The harness copies the real targets and generator into a root whose path contains a
        # space, and points MagicEquipmentAbilityContractPython at a wrapper in another
        # spaced directory. The targets resolve this root from their own location.
        repo = TempRepo(name="eac harness")
        self.addCleanup(repo.close)
        tool_dir = repo.root / "tools" / "equipment_ability_contract_codegen"
        shutil.copy2(TARGETS, tool_dir / TARGETS.name)
        shutil.copy2(GENERATOR, tool_dir / GENERATOR.name)
        self.assertEqual(run_tool(repo.root, "--write")[0], 0)

        wrapper_dir = repo.parent / "python with space"
        wrapper_dir.mkdir()
        if os.name == "nt":
            wrapper = wrapper_dir / "python wrapper.cmd"
            wrapper.write_text(f'@"{sys.executable}" %*\r\n', encoding="utf-8")
        else:
            wrapper = wrapper_dir / "python wrapper"
            wrapper.write_text(f'#!/bin/sh\nexec "{sys.executable}" "$@"\n', encoding="utf-8")
            wrapper.chmod(0o755)

        project_dir = repo.root / "harness project"
        project_dir.mkdir()
        (project_dir / "Harness.csproj").write_text(
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n"
            "  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>\n"
            "  <Import Project=\"../tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets\" />\n"
            "</Project>\n",
            encoding="utf-8",
        )
        (project_dir / "Probe.cs").write_text("internal static class Probe { }\n", encoding="utf-8")

        def build(*extra):
            completed = subprocess.run(
                ["dotnet", "build", str(project_dir / "Harness.csproj"), "-nologo", "-v:n",
                 f"-p:MagicEquipmentAbilityContractPython={wrapper}", *extra],
                capture_output=True,
                text=True,
                encoding="utf-8",
                errors="replace",
                env=dict(os.environ, DOTNET_CLI_UI_LANGUAGE="en", DOTNET_NOLOGO="1"),
            )
            return completed.returncode, completed.stdout + completed.stderr

        code, log = build()
        self.assertEqual(code, 0, log)
        self.assertIn("generated files up to date", log)
        code, log = build()
        self.assertEqual(code, 0, log)
        self.assertIn("generated files up to date", log, "an incremental build runs the check again")

        stale = repo.path(f"{CONTENT_DIR}/EquipmentAbilityNullabilityPaths.Generated.cs")
        stale.write_bytes(stale.read_bytes() + b"// drift\n")
        sources = {name: value for name, value in tree(repo.root).items() if "/generated/" in name}
        code, log = build()
        self.assertNotEqual(code, 0, log)
        self.assertIn("EACG011", log)
        self.assertEqual({k: v for k, v in tree(repo.root).items() if "/generated/" in k}, sources, "the build never writes sources")

        code, log = build("-p:DesignTimeBuild=true")
        self.assertEqual(code, 0, log)
        self.assertNotIn("EACG", log, "design-time builds skip the check")
        self.assertNotIn("generated files up to date", log)


class RepositoryManifestTests(unittest.TestCase):
    def test_committed_outputs_match_the_committed_manifest(self):
        code, out, err = run_tool(ROOT, "--check")
        self.assertEqual(code, 0, err)
        self.assertIn("up to date", out)


if __name__ == "__main__":
    unittest.main()
