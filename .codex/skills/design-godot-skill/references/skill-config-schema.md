# Skill Schema Navigation

Read this when changing authored fields, validation, or effective values. Current source is authoritative; this is an owner map, not a copied schema catalog.

## Production Chain

`data/configs/json/skills/` → file-local template expansion → `SkillJsonImportParser` → normalized import model → `SkillImportModelValidator` → `SkillDefinitionProjector` → immutable definitions → effective runtime rules.

Inspect templates and parser defaults before judging missing fields. Diagnostic `SkillDef`/`CombatSkillDef`/`CombatEffectDef` resources may exercise the shared validator, but exported resource properties do not establish the production JSON shape.

| Question | Current navigation entry |
|---|---|
| JSON fields, closed values, parser defaults | `scripts/systems/content/skills/SkillJsonImportContracts.cs`, `SkillJsonImportParser.cs` and their partials |
| Authoring schema | `data/schemas/content/skills.schema.json` |
| Normalized graph validation | `scripts/systems/content/skills/SkillImportModelValidator.cs`, `SkillDefinition*Validator.cs` |
| Immutable projection and effective getters | `scripts/systems/content/skills/SkillDefinitionProjector.cs`, `scripts/player/progression/SkillDefinition.cs` |
| Level caps and promotion | `SkillEffectiveMaxLevelRules`, `ProfessionAssignmentService`, `ProgressionService`, `CharacterManagementModule` under `scripts/systems/progression/` |
| Attribute reward budget/application | `AttributeGrowthContentRules`, `AttributeGrowthService` |
| Range and weapon gates | `BattleRangeService`, `BattleRuntimeSkillTurnResolver`, equipment weapon projection |
| Runtime closed domains and effect consumers | `scripts/systems/battle/_interop/BattleTypedEnums.cs`, `BattleSkillResolutionRules`, relevant resolver |

Discover current partials and actual paths with `rg --files`. Search the affected field in its import, projection, effective getter, and runtime consumer; do not read all schema owners for an unrelated cosmetic edit.

## Authoring Pitfalls

- JSON keys are strings, including level-map keys. Inspect a nearby production entry for the exact current object/array shape; do not paste `.tres` dictionary syntax.
- Defaults and inherited values count as authored behavior. An omitted maximum or effect list can be legitimate; inspect dynamic levels and special-profile execution.
- Range, costs, level windows, and target counts must agree with effective getters, descriptions and preview. A JSON-schema PASS alone proves none of these runtime semantics.
- Broad weapon-family gates and exact weapon-type gates serve different purposes. Damage `requires_weapon` is a damage-resolution contract, not a substitute for either eligibility gate.
- Core selection, active trigger selection, promotion lock, and claimed attribute growth are distinct transitions. Trace them before explaining when the cap or attributes change.
- Use typed effect fields/payloads. Unsupported `params` should be repaired at the production typed boundary, not accepted through aliases.

## Verification

Build changed C# before Godot. Discover relevant runners under `tests/runtime/validation/` and `tests/progression/`; production import checks include `run_skill_json_import_contract_regression.cs`, `run_skill_json_directory_round_trip_regression.cs`, and `run_skill_canonical_json_schema_regression.cs`.

Choose the checks for the changed contract, then the nearest battle/progression regression. Diagnostic resource loading alone is insufficient evidence for production JSON authoring. Do not run numeric simulation as a substitute for schema/runtime correctness.
