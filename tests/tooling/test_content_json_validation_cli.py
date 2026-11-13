import copy
import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "tools" / "content_json_validation" / "Magic.ContentJsonValidation.Cli.csproj"
CLI_DLL = (
    ROOT
    / ".tmp"
    / "content_json_validation"
    / "bin"
    / "Debug"
    / "net8.0"
    / "Magic.ContentJsonValidation.Cli.dll"
)
CLI_ARTIFACTS = os.environ.get("MAGIC_CONTENT_JSON_CLI_ARTIFACTS")
if CLI_ARTIFACTS:
    CLI_DLL = Path(CLI_ARTIFACTS) / "bin" / "Debug" / "net8.0" / CLI_DLL.name


def document(entries, templates=None):
    return {
        "schema": 1,
        "domain": "schema_fixture",
        "family": "fixture",
        "templates": templates or {},
        "entries": entries,
    }


def valid_entry(entry_id="valid", **overrides):
    entry = {
        "fixture_id": entry_id,
        "display_name": "Visible fixture",
        "mode": "Manual",
        "quality": "common",
        "tags": ["fixture"],
        "action": {"kind": "counter", "payload": {"amount": 2}},
    }
    entry.update(overrides)
    return entry


def skill_document(entries, templates=None):
    return {
        "schema": 1,
        "domain": "skills",
        "family": "pilot",
        "templates": templates or {},
        "entries": entries,
    }


EQUIPMENT_SCHEMA = ROOT / "data" / "schemas" / "content" / "equipment_abilities.schema.json"
_EQUIPMENT_DEFS = None


def equipment_default(definition_name):
    """A fully populated instance of a tracked-schema definition: every required
    member at its type's zero value, nested objects expanded. Fixtures then set only
    the fields a case needs, so new DTO members do not break the tests."""
    global _EQUIPMENT_DEFS
    if _EQUIPMENT_DEFS is None:
        _EQUIPMENT_DEFS = json.loads(EQUIPMENT_SCHEMA.read_text(encoding="utf-8"))["$defs"]
    return _schema_default(_EQUIPMENT_DEFS[definition_name])


def _schema_default(schema):
    if "$ref" in schema:
        return _schema_default(_EQUIPMENT_DEFS[schema["$ref"].rsplit("/", 1)[-1]])
    if "const" in schema:
        return schema["const"]
    if "oneOf" in schema:
        return _schema_default(schema["oneOf"][0])
    kind = schema.get("type")
    if kind == "object":
        if "properties" not in schema:
            return {}
        return {
            name: _schema_default(schema["properties"][name])
            for name in schema.get("required", [])
        }
    return {"string": "", "integer": 0, "number": 0, "boolean": False, "array": []}[kind]


def equipment_action(kind, action_id="action.contract", **payload):
    action = equipment_default(f"EquipmentAbilityActionJsonDto__{kind}")
    action["action_id"] = action_id
    action["condition_group"] = None
    action["roll_gate"] = None
    action["payload"].update(payload)
    return action


def equipment_reaction(trigger, timing, actions, **fields):
    reaction = equipment_default("EquipmentAbilityReactionJsonDto")
    reaction.update(
        reaction_id="reaction.contract",
        trigger=trigger,
        timing=timing,
        actions=actions,
        condition_group=None,
        roll_gate=None,
        outcome_table=None,
    )
    reaction.update(fields)
    return reaction


def equipment_group(*conditions, mode="all"):
    return {"mode": mode, "negate": False, "conditions": list(conditions), "groups": []}


def equipment_compare(left, compare, right):
    return {
        "condition_id": "condition.contract",
        "kind": "compare_fact",
        "payload": {"left": left, "compare": compare, "right": right},
    }


def equipment_query(query_kind="fact", **fields):
    query = equipment_default("EquipmentAbilityFactQueryJsonDto")
    query["query_kind"] = query_kind
    query.update(fields)
    return query


def equipment_gate():
    gate = equipment_default("EquipmentRollGateJsonDto")
    gate.update(rng_stream="equipment_ability.guard_breaker", compare="lte", threshold=6)
    term = equipment_default("DiceExpressionTermJsonDto")
    term.update(dice_count=1, dice_sides=20, count_bonus_fact=None)
    gate["roll"]["terms"] = [term]
    return gate


def equipment_document(**binding_fields):
    binding = equipment_default("EquipmentAbilityBindingJsonDto")
    binding.update(binding_id="binding.contract", trait_id="trait.contract", override_mode="add")
    binding.update(binding_fields)
    pack = equipment_default("EquipmentAbilityContentPackJsonDto")
    pack.update(pack_id="pack.contract", schema_version=1, bindings=[binding])
    return {
        "schema": 1,
        "domain": "equipment_abilities",
        "family": "contract",
        "templates": {},
        "entries": [pack],
    }


class ContentJsonValidationCliTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        build_arguments = []
        if CLI_ARTIFACTS:
            build_arguments = [
                "-p:BaseOutputPath=" + str(Path(CLI_ARTIFACTS) / "bin") + "/",
                "-p:BaseIntermediateOutputPath=" + str(Path(CLI_ARTIFACTS) / "obj") + "/",
            ]
        completed = subprocess.run(
            ["dotnet", "build", str(PROJECT), "--nologo", "--verbosity", "quiet", *build_arguments],
            cwd=ROOT,
            text=True,
            encoding="utf-8",
            errors="replace",
            capture_output=True,
            timeout=120,
            check=False,
        )
        if completed.returncode != 0:
            raise AssertionError(
                "content JSON CLI build failed\n"
                + completed.stdout
                + "\n"
                + completed.stderr
            )

    def run_cli(self, input_path, output_format="json", domain="schema_fixture"):
        completed = subprocess.run(
            [
                "dotnet",
                str(CLI_DLL),
                "--domain",
                domain,
                "--input",
                str(input_path),
                "--format",
                output_format,
            ],
            cwd=ROOT,
            text=True,
            encoding="utf-8",
            errors="strict",
            capture_output=True,
            timeout=30,
            check=False,
        )
        self.assertNotIn("Godot Engine", completed.stdout + completed.stderr)
        return completed

    @staticmethod
    def write_json(path, payload):
        path.write_text(
            json.dumps(payload, ensure_ascii=False, separators=(",", ":")),
            encoding="utf-8",
        )

    def test_single_file_validates_without_starting_game_and_locks_json_success(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_path = Path(temporary_directory) / "single.json"
            self.write_json(input_path, document([valid_entry()]))

            completed = self.run_cli(input_path)

        self.assertEqual(completed.returncode, 0, completed.stdout + completed.stderr)
        self.assertEqual(completed.stderr, "")
        self.assertEqual(
            completed.stdout,
            "{\n"
            '  "protocol": "magic.content_json.validation/v1",\n'
            '  "domain": "schema_fixture",\n'
            '  "success": true,\n'
            '  "validated_entry_count": 1,\n'
            '  "diagnostic_count": 0,\n'
            '  "diagnostics": []\n'
            "}\n",
        )

    def test_multilevel_templates_deep_merge_direct_closed_kind_fragments(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_path = Path(temporary_directory) / "template_chain.json"
            self.write_json(
                input_path,
                document(
                    [
                        {
                            "template": "counter_payload",
                            "fixture_id": "chained",
                            "display_name": "Chained fixture",
                        }
                    ],
                    templates={
                        "base": {
                            "mode": "Manual",
                            "quality": "common",
                            "tags": ["fixture"],
                            "action": {"kind": "counter"},
                        },
                        "counter_payload": {
                            "template": "base",
                            "action": {"payload": {"amount": 2}},
                        },
                    },
                ),
            )

            completed = self.run_cli(input_path)

        self.assertEqual(completed.returncode, 0, completed.stdout + completed.stderr)
        payload = json.loads(completed.stdout)
        self.assertTrue(payload["success"])
        self.assertEqual(payload["validated_entry_count"], 1)
        self.assertEqual(payload["diagnostic_count"], 0)

    def test_domain_directory_aggregates_entry_errors_and_exits_one_fail_closed(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_directory = Path(temporary_directory)
            strict_bad = valid_entry("strict_bad", unexpected=True)
            domain_bad = valid_entry("domain_bad", display_name="")
            self.write_json(input_directory / "a_strict.json", document([strict_bad]))
            self.write_json(input_directory / "b_domain.json", document([domain_bad]))
            self.write_json(input_directory / "c_good.json", document([valid_entry("good")]))
            (input_directory / "ignored.txt").write_text("not json", encoding="utf-8")

            completed = self.run_cli(input_directory)

        self.assertEqual(completed.returncode, 1, completed.stdout + completed.stderr)
        payload = json.loads(completed.stdout)
        self.assertFalse(payload["success"])
        self.assertEqual(payload["validated_entry_count"], 0)
        self.assertEqual(payload["diagnostic_count"], 2)
        actual = [
            (item["rule_id"], item["source_label"], item["json_pointer"])
            for item in payload["diagnostics"]
        ]
        self.assertEqual(
            actual,
            [
                (
                    "schema_fixture.dto.invalid_entry",
                    "a_strict.json#strict_bad",
                    "/entries/0/unexpected",
                ),
                (
                    "schema_fixture.display_name.required",
                    "b_domain.json#domain_bad",
                    "/entries/0/display_name",
                ),
            ],
        )

    def test_ndjson_is_deterministic_and_ends_with_machine_summary(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_path = Path(temporary_directory) / "bad.json"
            self.write_json(input_path, document([valid_entry("bad", display_name="")]))

            first = self.run_cli(input_path, "ndjson")
            second = self.run_cli(input_path, "ndjson")

        self.assertEqual(first.returncode, 1)
        self.assertEqual(second.returncode, 1)
        self.assertEqual(first.stdout, second.stdout)
        records = [json.loads(line) for line in first.stdout.splitlines()]
        self.assertEqual([record["type"] for record in records], ["diagnostic", "summary"])
        self.assertEqual(records[0]["source_label"], "bad.json#bad")
        self.assertEqual(records[0]["json_pointer"], "/entries/0/display_name")
        self.assertEqual(records[0]["rule_id"], "schema_fixture.display_name.required")
        self.assertFalse(records[-1]["success"])
        self.assertEqual(records[-1]["diagnostic_count"], 1)

    def test_unknown_domain_uses_v1_envelope_and_exit_two(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_path = Path(temporary_directory) / "valid.json"
            self.write_json(input_path, document([valid_entry()]))

            completed = self.run_cli(input_path, domain="missing_domain")

        self.assertEqual(completed.returncode, 2)
        payload = json.loads(completed.stdout)
        self.assertEqual(payload["protocol"], "magic.content_json.validation/v1")
        self.assertEqual(payload["domain"], "missing_domain")
        self.assertEqual(payload["diagnostics"][0]["rule_id"], "content.json.cli.unknown_domain")
        self.assertNotIn("stack", completed.stdout.lower())

    def test_skill_domain_invalid_field_reports_exact_machine_location(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_path = Path(temporary_directory) / "skill_bad.json"
            self.write_json(
                input_path,
                skill_document(
                    [
                        {
                            "skill_id": "mage_focus",
                            "display_name": "Focus",
                            "skill_typo": "active",
                        }
                    ]
                ),
            )

            completed = self.run_cli(input_path, domain="skills")

        self.assertEqual(completed.returncode, 1, completed.stdout + completed.stderr)
        self.assertEqual(completed.stderr, "")
        payload = json.loads(completed.stdout)
        self.assertEqual(payload["domain"], "skills")
        self.assertEqual(payload["diagnostic_count"], 1)
        self.assertEqual(
            (
                payload["diagnostics"][0]["rule_id"],
                payload["diagnostics"][0]["source_label"],
                payload["diagnostics"][0]["json_pointer"],
            ),
            (
                "skill.dto.invalid_entry",
                "skill_bad.json#mage_focus",
                "/entries/0/skill_typo",
            ),
        )

    def test_skill_domain_accepts_template_and_current_layered_barrier_pilot(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_path = Path(temporary_directory) / "skill_valid.json"
            self.write_json(
                input_path,
                skill_document(
                    [
                        {
                            "template": "ward",
                            "skill_id": "mage_prismatic_red_ward",
                            "display_name": "Prismatic Red Ward",
                        }
                    ],
                    templates={
                        "ward_base": {
                            "max_level": 5,
                            "mastery_curve": [100, 200, 300, 400, 500],
                            "combat_profile": {
                                "skill_id": "mage_prismatic_red_ward",
                                "target_team_filter": "self",
                                "range_value": 0,
                                "area_pattern": "self",
                            },
                        },
                        "ward": {
                            "template": "ward_base",
                            "combat_profile": {
                                "effect_defs": [
                                    {
                                        "effect_type": "layered_barrier",
                                        "payload": {
                                            "area_pattern": "diamond",
                                            "profile_id": "prismatic_red_ward",
                                            "radius_cells": 1,
                                            "save_dc": 16,
                                        },
                                    }
                                ],
                            },
                        }
                    },
                ),
            )

            completed = self.run_cli(input_path, domain="skills")

        self.assertEqual(completed.returncode, 0, completed.stdout + completed.stderr)
        payload = json.loads(completed.stdout)
        self.assertTrue(payload["success"])
        self.assertEqual(payload["validated_entry_count"], 1)
        self.assertEqual(payload["diagnostic_count"], 0)

    def test_skill_domain_semantic_failures_are_rejected(self):
        source = json.loads((ROOT / "data/configs/json/skills/misc_01.json").read_text(encoding="utf-8"))
        basic_attack = next(entry for entry in source["entries"] if entry["skill_id"] == "basic_attack")
        cases = [
            ("mastery length", {"max_level": 2, "mastery_curve": [100]}, None),
            ("mastery threshold", {"max_level": 1, "mastery_curve": [0]}, None),
            ("nested damage contract", {}, {"use_weapon_physical_damage_tag": False}),
        ]
        for label, fields, effect_fields in cases:
            with self.subTest(label=label), tempfile.TemporaryDirectory() as temporary_directory:
                entry = copy.deepcopy(basic_attack)
                entry.update(fields)
                if effect_fields:
                    entry["combat_profile"]["effect_defs"][0].update(effect_fields)
                input_path = Path(temporary_directory) / "skill_semantic.json"
                self.write_json(input_path, skill_document([entry]))
                completed = self.run_cli(input_path, domain="skills")
                self.assertEqual(completed.returncode, 1, completed.stdout + completed.stderr)
                payload = json.loads(completed.stdout)
                self.assertFalse(payload["success"])
                self.assertGreater(payload["diagnostic_count"], 0)
                self.assertTrue(all(d["source_label"] == "skill_semantic.json#basic_attack" for d in payload["diagnostics"]))

    def test_skill_domain_accepts_entire_production_directory(self):
        completed = self.run_cli(ROOT / "data/configs/json/skills", domain="skills")
        self.assertEqual(completed.returncode, 0, completed.stdout + completed.stderr)
        payload = json.loads(completed.stdout)
        self.assertTrue(payload["success"])
        self.assertGreater(payload["validated_entry_count"], 100)

    def run_equipment(self, payload):
        with tempfile.TemporaryDirectory() as temporary_directory:
            input_path = Path(temporary_directory) / "equipment.json"
            self.write_json(input_path, payload)
            return self.run_cli(input_path, domain="equipment_abilities")

    def test_equipment_contract_accepts_minimal_reaction_pack(self):
        completed = self.run_equipment(
            equipment_document(
                reactions=[
                    equipment_reaction(
                        "on_hit", "after_hit", [equipment_action("heal", target_selector="source")]
                    )
                ]
            )
        )

        self.assertEqual(completed.returncode, 0, completed.stdout + completed.stderr)
        payload = json.loads(completed.stdout)
        self.assertEqual(payload["protocol"], "magic.content_json.validation/v1")
        self.assertTrue(payload["success"])
        self.assertEqual(payload["validated_entry_count"], 1)

    def test_equipment_contract_matrix_reports_rule_and_pointer(self):
        hp_damage = equipment_query(fact_id="hp_damage", subject="source", value_kind="int")
        zero = equipment_query("literal", value_kind="int")
        overlay = equipment_default("EquipmentWeaponProfileOverlayJsonDto")
        overlay["overlay_id"] = "overlay.contract"
        has_status = equipment_default("HasStatusConditionPayloadJsonDto")
        has_status.update(subject="source", status_id="status.contract")
        overlay["condition_group"] = equipment_group(
            {"condition_id": "condition.status", "kind": "has_status", "payload": has_status}
        )
        world_effect = equipment_default("EquipmentWorldEffectJsonDto")
        world_effect.update(world_effect_id="world.contract", trigger="on_hit", timing="after_hit")
        fatal = equipment_default("EquipmentFatalInterceptJsonDto")
        fatal.update(intercept_id="fatal.contract", roll_gate=None, recovery_dice=None)
        fatal_condition = dict(fatal, success_actions=[
            dict(equipment_action("trigger_skill"), condition_group=equipment_group())
        ])
        # Success-action gates admit no explicit null inside, so the gate roll has no terms.
        fatal_gate = dict(fatal, success_actions=[
            dict(equipment_action("trigger_skill"), roll_gate=dict(equipment_gate(), roll=equipment_default("DiceExpressionJsonDto")))
        ])
        grant = equipment_default("EquipmentGrantedActionJsonDto")
        grant.update(
            granted_action_id="grant.contract",
            availability_conditions=equipment_group(equipment_compare(hp_damage, "eq", zero)),
        )
        cases = [
            (
                "overlay leaf",
                equipment_document(weapon_profile_overlays=[overlay]),
                "equipment_ability.contract.overlay.condition_leaf_unsupported",
                "/entries/0/bindings/0/weapon_profile_overlays/0/condition_group/conditions/0/kind",
            ),
            (
                "world effects",
                equipment_document(world_effects=[world_effect]),
                "equipment_ability.contract.world_effect.unsupported",
                "/entries/0/bindings/0/world_effects",
            ),
            (
                "fatal condition",
                equipment_document(fatal_intercepts=[fatal_condition]),
                "equipment_ability.contract.fatal_success.condition_group_unsupported",
                "/entries/0/bindings/0/fatal_intercepts/0/success_actions/0/condition_group",
            ),
            (
                "fatal gate",
                equipment_document(fatal_intercepts=[fatal_gate]),
                "equipment_ability.contract.fatal_success.roll_gate_unsupported",
                "/entries/0/bindings/0/fatal_intercepts/0/success_actions/0/roll_gate",
            ),
            (
                "heal amount type",
                equipment_document(reactions=[equipment_reaction("on_hit", "after_hit", [
                    equipment_action(
                        "heal_from_fact",
                        target_selector="source",
                        multiplier_percent=100,
                        amount_fact=equipment_query(fact_id="weapon_range_type", subject="source", value_kind="string_name"),
                    )
                ])]),
                "equipment_ability.contract.fact.value_type_mismatch",
                "/entries/0/bindings/0/reactions/0/actions/0/payload/amount_fact/value_kind",
            ),
            (
                "granted skill reaction gate",
                equipment_document(reactions=[equipment_reaction(
                    "on_granted_skill_used", "after_skill",
                    [equipment_action("heal", target_selector="source")],
                    roll_gate=equipment_gate(),
                )]),
                "equipment_ability.contract.action.gate_unsupported",
                "/entries/0/bindings/0/reactions/0/roll_gate",
            ),
            (
                "availability event fact",
                equipment_document(granted_actions=[grant]),
                "equipment_ability.contract.fact.domain_unsupported",
                "/entries/0/bindings/0/granted_actions/0/availability_conditions/conditions/0/payload/left/fact_id",
            ),
        ]
        for label, payload, rule_id, pointer in cases:
            with self.subTest(label):
                completed = self.run_equipment(payload)

                self.assertEqual(completed.returncode, 1, completed.stdout + completed.stderr)
                result = json.loads(completed.stdout)
                self.assertEqual(result["protocol"], "magic.content_json.validation/v1")
                self.assertFalse(result["success"])
                self.assertEqual(
                    [(item["rule_id"], item["json_pointer"]) for item in result["diagnostics"]],
                    [(rule_id, pointer)],
                )

    def test_godot_virtual_path_is_rejected_before_host_file_io(self):
        completed = self.run_cli("res://data/configs/json/schema_fixture")

        self.assertEqual(completed.returncode, 2)
        payload = json.loads(completed.stdout)
        self.assertEqual(
            payload["diagnostics"][0]["rule_id"],
            "content.json.cli.unsupported_virtual_path",
        )
        self.assertEqual(
            payload["diagnostics"][0]["source_label"],
            "content_json_validation_cli",
        )


if __name__ == "__main__":
    unittest.main()
