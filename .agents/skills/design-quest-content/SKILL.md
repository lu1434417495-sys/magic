---
name: design-quest-content
description: Design, audit, or implement production JSON quests, provider/offer flows, objectives, progression-safe rewards, and claim/save transactions in this Godot C# repository.
---

# Quest Content

Treat a quest as a provider-to-save transaction. Production content is under `data/configs/json/quests/`; `QuestDef` resource fixtures are not the authoring source.

## Scope and Context

An audit/design request stays read-only. A defined repair, new quest implementation, or already-approved change authorizes the corresponding content/runtime/test work without another approval cycle. Ask only for unresolved product choices or concrete compatibility support under `AGENTS.md`.

Read `docs/design/project_context_units.md`, then the target JSON and relevant provider/progress/claim owners. Start with the context unit that owns the requested behavior; expand to save, progression, UI or headless consumers only when affected.

- Read [provider-runtime-chain.md](references/provider-runtime-chain.md) when tracing offers, acceptance or progress.
- Read [reward-economy.md](references/reward-economy.md) and `docs/design/foundations/skill_centric_game_architecture.md` for reward/progression changes.
- Read [save-transaction.md](references/save-transaction.md) for claim, rollback, persistence and pending-reward changes.

## Audit and Implement

For a single quest, inspect its effective fields and actual consumers. Inventory the full catalog only for a requested batch audit. Use `python -B .agents/skills/design-quest-content/scripts/audit_quest_content.py --repo-root . --summary-only` for a heuristic inventory of current quest JSON and its production skill JSON index. It resolves file-local JSON templates, uses current `kind`/`payload` reward and objective shapes, and reports malformed, empty, or wrong-domain input instead of treating it as an empty catalog. Run `--self-test` after modifying the helper. Its findings remain manual-review candidates; use the production loader/validators for schema truth.

Trace the affected behavior through authoring/import validation → immutable definition → provider/listing → accept requirements → objective events → claim gateway → transaction/save → UI/text feedback. Confirm the actual event producer can advance each objective; a loadable objective type does not prove gameplay support.

For a complete quest design, specify identity/provider, listing and settlement restrictions, prerequisites, repeat/failure/restart policy, objective targets, rewards/recipient, duplicate acquisition behavior and focused tests. A localized repair needs only the affected fields and dependencies.

## Reward Rules

- Skills drive power and build choice. Check `growth_tier`, tactical leverage, acquisition/learning gates, starting pools, duplicate rewards and the target character.
- Ordinary early rewards should support the skill loop: modest mastery for a known skill, a deliberate basic-skill milestone, gentle attribute progress or useful resources.
- Intermediate/advanced/ultimate skills, extra actions, strong control, summons, long mobility or broad area effects need an explicit milestone rationale before being placed in ordinary early quests.
- Ensure the target exists in the journey and already-owned rewards remain meaningful. Validate that awarded items/states have a usable runtime path.

## Verification

Build changed C# before Godot. Verify production JSON import and the closest provider/progress/claim/save regressions for changed contracts. Cover rollback, repeated claim and pending rewards when transactions change; add UI/headless checks only for affected surfaces.

Follow `AGENTS.md` for full-suite scope and visual evidence. Report actual behavior and validation, with any incomplete transaction/offer surface made explicit. Update the context index only for ownership or read-set changes.
