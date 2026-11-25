# Existing Skill Quality Audit

## Audit Sequence

1. For an explicitly requested batch audit, run `python -B .agents/skills/design-godot-skill/scripts/audit_skill_content.py --repo-root . --summary-only` to inventory production JSON entries and file-local templates. It is a heuristic helper, not a substitute for strict import validation, and reports malformed, empty, or wrong-domain input as an error. For a single-skill power judgment, use the bounded [power assessment mechanism](../../../../docs/content/skills/skill_power_assessment.md) instead of a full inventory.
2. Use the production JSON parser/import-model validator for schema truth; do not treat legacy TRES inventory counts as the current catalog.
3. Group candidates by pattern without editing.
4. Apply the latest user-approved completed/deleted/skipped exclusions. Classify training, equipment-granted, race, profession, internal, dynamic, and special-profile cases individually rather than treating standard-cap heuristics as defects.
5. Read the resource, current typed owner, runtime consumer, AI path, descriptions, and focused tests for each remaining candidate.
6. Present a field-level preview and wait for approval before changing existing skill JSON unless direct implementation was already authorized.

## Finding Classes

- **Hard schema error**: production validator rejects the resource or reference.
- **Runtime gap**: authored data loads but no complete execution/targeting/preview consumer exists.
- **Description mismatch**: user-facing text disagrees with effective values or runtime semantics.
- **Progression candidate**: cap ladder, growth tier, reward timing, mastery, or learn source deserves review.
- **AI/presentation gap**: execution works but AI cannot value/use it or the HUD/log cannot explain it.
- **Balance/design question**: legal and implemented, but role, cost, leverage, or growth remains a product decision.

Never convert a candidate count into a bulk-fix count.

For a fixed-size implementation batch, preserve the exact selected IDs across follow-ups and track selection, mechanics, animation and verification separately. Reconcile previous completions/exclusions with current registrations and evidence before filling remaining slots. A historical “unoptimized” list must not reselect work that is now complete; a selected or delegated item is not a completed item. Keep working through the authorized batch unless the user changes scope or a concrete dependency blocks progress.

## Level And Growth Review

Check together:

- non-core cap, absolute cap, and any dynamic maximum
- trigger-lock timing and core promotion path
- effect and variant level windows
- `level_overrides` and effective getters
- `level_description_configs`
- mastery curve and reward facts
- `growth_tier` and attribute-growth budget
- `learn_source` and all acquisition pools

Changing a maximum without adding real effects, descriptions, mastery coverage, and progression meaning is not a complete repair.

## Evidence Packet

For each proposed change, include:

- resource path and `skill_id`
- current field values
- current effective runtime behavior
- validator and regression evidence
- similar valid resource, if used
- exact proposed fields and owner code
- a compatibility question only if a concrete old format/caller needs support and that support is not already approved
- validation commands

Resource validation proves loading and declared constraints. It does not prove content quality, balance, description accuracy, AI behavior, or acquisition safety.
