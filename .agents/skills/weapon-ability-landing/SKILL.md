---
name: weapon-ability-landing
description: Land a concrete weapon and its configured abilities using production JSON and existing typed equipment mechanics in this Godot C# repository. Use evolve-equipment-ability-runtime when the primary work is a shared framework contract rather than weapon content.
---

# Weapon Ability Landing

Turn a weapon entry under `docs/content/weapons/by_family/` into usable game content with a real runtime regression. Source prose is design intent; current importers and runtime owners determine support.

## Scope and Approval

Read the repository context index, selected weapon, nearest implemented JSON examples, and relevant equipment/progression/battle owners. Before implementing an unapproved weapon design, present the exact weapon, proposed mechanics, balance values and use cases. If the user already selected and approved that behavior or directly requested its specified implementation, proceed without repeating the gate.

Convert source durations into explicit TU values before landing: status/mark expiry, cooldown, delayed effect, summon/terrain lifetime and lockout. Reuse an approved conversion in this task. If no supported conversion exists and the value materially affects balance, propose a concrete value for the unresolved decision while continuing independent work.

## Content and Ownership

Production authoring is under `data/configs/json/items/`, `traits/`, `equipment_abilities/`, and `skills/`. Follow each domain's current JSON grouping and strict importer. Do not create production gameplay `.tres` files; resource-shaped classes are diagnostic fixtures.

| Surface | Contract |
|---|---|
| Item | Base item, weapon family/type, equipment requirements, fixed trait IDs and pricing. Preserve semantic IDs; do not copy source-list numbers into identity. |
| Trait | Feature identity/source and typed static passives. Display text or `effect_type = equipment_ability` alone does not implement behavior. |
| Ability pack | Trigger, conditions, roll gate/outcome, typed actions, usage/state schema, granted actions, overlays and world effects. Use stable binding IDs. |
| Selectable action | Grant a skill through normal availability; the skill owns targeting, AP/resources, cooldown and resolution. |
| Runtime | Generic handlers/facts/actions and canonical battle services. No weapon/trait/skill ID branches. |

Inspect `ItemContentRegistry`, `TraitContentRegistry`, `EquipmentAbilityContentRegistry`, their JSON/import owners, `EquipmentInstanceState`, `BattleEquipmentAbilityProjectionService`, `BattleEquipmentAbilityRuntimeService`, and skill availability only as the mechanic requires. Discover current filenames with `rg --files`.

## Translate the Mechanic

- Permanent-while-equipped behavior belongs to typed passive/source projection, with removal on unequip.
- “On weapon hit” requires the contributing weapon's actual attack/damage facts, not any skill used by the holder. “On damage dealt” uses resolved damage, including mitigation.
- Reuse canonical hit/save/damage/status/death/movement owners. AC changes for one attack should not mutate permanent armor class unless a status explicitly requires it.
- Define state provenance, source identity, stacking, period counters, expiry, death/removal cleanup and battle-end/writeback where applicable.
- Read creature categories from battle unit facts, not enemy template shortcuts.
- New configurable behavior needs a typed payload/import definition, validation and generic consumer. Use `evolve-equipment-ability-runtime` for a substantive shared mechanism.
- Follow repository compatibility policy. Keep design provenance in authoring/review documents, not runtime data fields.

## Implementation and Verification

Implement the approved content and the smallest necessary generic support. Use `godot-test-writing` for focused regressions; prefer a failing reproduction for a new mechanic or bug, without imposing a red/green ceremony on a text-only correction.

For a newly landed weapon, cover each applicable behavior through the real owner path:

- production content loading and equipment requirement success/rejection;
- equip projection, skill availability, and removal without stale state;
- actual attack/hit/damage or granted-skill execution rather than only handler stubs;
- conditions, saves, resistances, usage counts and exact TU expiry;
- source/target death, unequip, combat end or period reset when state requires it.

Build changed C# before running discovered schema and runtime runners. Search `scripts/` for the landed weapon/trait IDs to catch special cases. Report configured behavior, generic changes, verification and any agreed deferral. Update current docs/context index only when their ownership/read-set contracts change.

For multiple weapons with explicitly authorized subagents, split disjoint content/tests by weapon and assign shared runtime/schema changes to one owner. Integrate before validating the combined result.
