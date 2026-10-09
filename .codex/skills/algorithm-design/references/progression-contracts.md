# Race, Age and Attribute Progression

Use for cross-system progression design or landing review. Read CU-11/13/14 and add creation, save or battle owners only when the requested behavior reaches them. Consult Git history when the user refers to an earlier design; history and proposals do not override current production owners.

## Separate Inputs from Derived Values

Trace the affected values through generation, creation preview, confirmation, saved raw state and runtime derivation:

- shared base ROLL or other initial generation;
- fixed race/subrace/origin modifiers;
- biological age and stage bookkeeping;
- racial maturation/growth progress and its benefit curve;
- training or other earned attribute progress;
- equipment, temporary effects and final effective attributes.

Preserve the repository's shared base ROLL. Keep raw rolled attributes separate from applied modifiers so preview, creation and reload neither reroll nor apply bonuses twice. Read current formulas and rounding from owners instead of freezing a session's numeric values in this skill.

Do not equate removing an immature penalty with removing growth benefits. Distinguish fixed bonuses, positive maturation, penalties and stage metadata, then apply the user's exact approved change.

## Claims and Reachable Entry Points

For each material mechanic, record its source, state owner, actual trigger/consumer and current status. A stored growth field is not an annual growth system; an event type or helper is not evidence that gameplay calls it. Distinguish current usable inputs, approved future inputs and entry points still to implement.

Keep production facts separate from proposed numbers and unresolved choices. In a design-only task, update the proposal and its landing gaps. In an authorized implementation, follow the agreed scope through content, creation, runtime consumers and persistence without reopening settled choices.

## Verification Boundaries

Choose boundary values that can expose double application or missing growth: low rolls, maturation thresholds, sibling subraces, repeated projection and save/reload. Follow a racial trait to its actual roll, damage, movement, mastery or turn-reset consumer; a label or marker confirms projection only.

For an all-traits coverage request, use the [behavior coverage matrix](../../godot-test-writing/references/coverage-vs-regression.md). Keep code landing, executed assertions and native creation journeys as separate evidence.
