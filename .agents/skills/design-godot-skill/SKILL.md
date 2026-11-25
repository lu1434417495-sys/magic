---
name: design-godot-skill
description: Design, audit, or implement combat skill mechanics and progression in this Godot C# project, using production JSON and typed runtime owners. Applies to effects, targeting, costs, mastery, growth, and cross-path parity. Agent skill maintenance and visual-only animation polish are separate tasks.
---

# Design Godot Skill

Production skills live in `data/configs/json/skills/` and become immutable `SkillDefinition` graphs. `SkillDef`/`CombatSkillDef`/`CombatEffectDef` resources remain diagnostic fixtures. Use the production JSON parser, import model validator, definition projectors, and effective runtime getters as authority.

## Choose the Mode

- **Existing skill redesign:** inspect the current behavior and propose exact changes before editing gameplay content, unless direct implementation or that design is already approved. Preserve approved choices across turns; “下一个技能” moves to a new design candidate.
- **Defined bug or approved implementation:** fix the agreed behavior and verify it. Do not request a second approval for routine fields, tests, or generic support already implied by the agreed mechanic.
- **Batch audit:** inventory production JSON with file-local templates and DTO defaults, classify candidates, and preserve the latest completed/deleted/skipped exclusions. A heuristic warning is not a bulk-edit instruction.
- **Tooling or instruction maintenance:** deliver those artifacts within their requested scope; a pending gameplay proposal does not block them.

Ask only for unresolved choices that materially change gameplay, progression, or compatibility. Resolve technical questions through current callers and tests first.

## Load Only Relevant Context

Read `docs/design/project_context_units.md`. Start with the target JSON and its actual owner; use CU-13/14 for definitions/progression, CU-15/16 for battle behavior, and add AI, presentation, or headless context only when affected.

- For field/schema changes, read [skill-config-schema.md](references/skill-config-schema.md).
- For a requested batch audit or selecting the next candidate, read [existing-skill-quality-audit.md](references/existing-skill-quality-audit.md).
- For a new/shared mechanic, read [cross-path-effect-landing.md](references/cross-path-effect-landing.md) and trace all applicable consumers.
- For strength, cost, duration, cooldown, or progression payoff, use the [skill power assessment mechanism](../../../docs/content/skills/skill_power_assessment.md). Load the target and 1–3 relevant reviewed role anchors; reuse evidence while its declared dependencies remain current. Do not rescan all skills and systems for each iteration.

## Design and Assessment

For a redesign, connect the tactical role to target selection, weapon/range source, AP/resources, timing, level rewards, mastery, and acquisition/growth. Show current effective behavior beside proposed values, with owner evidence for disputed rules. For a localized correction, report the affected fields and dependencies; do not dump an unrelated full skill dossier.

When the user asks for mechanical differentiation, compare effective footprint, targeting/trajectory, damage profile, timing, cost and secondary effects against nearby role anchors. Different element names or shape labels do not prove different behavior; read the grid/resolver semantics. Carry approved changes forward, and keep proposed gameplay changes separate from visual-only authority.

For a power judgment, distinguish single-cast payoff, quantized recast cycle, finite-horizon payoff, and separate AP/MP/stamina/aura costs. Count actual affected events, refresh overlap, stacking and source identity. Recalculate when multiple axes change; raw TU or `growth_tier` alone does not establish strength. Missing role calibration stays uncalibrated.

For a complete redesign or any mastery/level/payoff change, include a mastery pace card: starting level, per-level and cumulative curve, qualifying runtime fact, deduplication unit, reward per event, assumed event frequency, estimated battles to the progression gate, and independent rating/training/quest sources. Verify level thresholds through progression owners. Do not keep an old curve merely because a new trigger parses, or equate zero cast mastery with zero total growth.

Run the [assessment helper](scripts/assess_skill_power.py) with the [example packet](assets/power-assessment/blur-example.json) to check the current baseline and bounded arithmetic. The example is a controlled assumption. The helper does not establish a balance verdict.

For a batch audit, run `python -B .agents/skills/design-godot-skill/scripts/audit_skill_content.py --repo-root . --summary-only`. It inventories production skill JSON, resolves file-local templates, and reports heuristic candidates. Malformed input and an empty catalog return a nonzero exit. Confirm candidates with the production validator and source. Run `--self-test` after changing the helper.

## Implementation Contracts

- Keep new mechanics generic and typed across JSON/DTO/import model/definition, validation, execution, preview, HUD/text, and AI as applicable. No runtime `skill_id` branches.
- Special profiles can own execution instead of `effect_defs`; inspect their manifest and resolver before treating an empty effect list as a defect.
- Resolve non-core cap, absolute cap, dynamic maximum, and trigger-lock timing through `SkillEffectiveMaxLevelRules` and progression owners. Missing `max_level` defaults to 1 in the current parser; absence is not itself proof of invalidity.
- The normal authored static cap ladder is 3→5, 5→7, 7→9, 9→10. It is a content design convention, not proof that a validator rejects all other pairs. Inspect innate, training, equipment, dynamic, and internal cases individually.
- `attribute_growth_progress` is the one-time promotion/trigger-lock reward and must match the tier budget. Core selection alone does not prove growth was applied or the absolute cap unlocked.
- Bow/weapon skills normally use equipped weapon range. Use explicit family/type gates; do not set damage `requires_weapon` merely to enforce eligibility. Read the range owner before interpreting a configured `range_value` as visible reach.
- Warrior defaults are AP plus stamina for routine martial actions and aura for high-impact/qi actions; MP needs an approved hybrid rationale. Mage defaults use MP, with AP/TU/cooldown/control risk expressing commitment. Preserve approved exceptions.
- Discover level override and effect fields from current JSON contracts/validators and immutable effective getters. JSON object keys are strings; do not copy TRES integer-key syntax into JSON. Add typed payloads instead of legacy `params` aliases.
- Follow repository compatibility policy. A current-schema default is not automatically a legacy migration.

## Completion

Build after C# or C# test edits, then run the relevant production import/schema and behavior regressions. Add preview/AI/mutation tests when those contracts change. Validate effective descriptions, level windows, mastery reachability and growth for affected content. Use native rendering for changed visuals; a headless content test cannot prove visual quality.

Complete every applicable row of the shared-mechanic matrix. A numeric or text correction does not require rerunning every lane. Follow `AGENTS.md` for full-suite scope, evidence reporting, and documentation placement.
