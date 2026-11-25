---
name: battle-animation-production
description: Design, implement, and polish battle skill animations in this Godot C# repository using existing presentation templates, proactive model-tier delegation, early native playback, and focused acceptance checks. Applies to the animation part of mixed skill requests; gameplay-only balance and unrelated UI work use their domain skills.
---

# Battle Animation Production

Deliver the requested playable effect and inspectable native evidence. Use this repository's standing authorization for lower-cost subagents: actively dispatch suitable independent work instead of completing every slice with Astra. Explicit design-only requests stay design-only; an approved animation implementation does not reopen a design gate or authorize unrelated gameplay changes.

## Load and classify once

Read `docs/design/project_context_units.md`, starting with CU-18/19 and the target skill's production JSON. Inspect the runtime owner only as far as needed to establish actual targets, result order and branches. Reuse verified context from the current task; do not rescan all skills or the full battle architecture for each polish request.

- Read [animation templates](../../../docs/content/ui/battle_animation_templates.md) when choosing an existing family, preset, asset slot or content constraint.
- Read [native preview](../../../docs/design/ui/battle_animation_preview.md) when making samples, tuning, seeking or capturing playback.
- Read [shared presentation components](../../../docs/design/ui/battle_presentation_components.md) when implementing players, poses, contact feedback, events or cleanup.
- Read [branch acceptance](references/branch-acceptance.md) when working on synthetic preview facts, reactions, cancellation or state retained between playbacks.
- Use `design-godot-skill` for an actual gameplay/progression change, `algorithm-design` for an unresolved algorithm or ownership choice, and `godot-test-writing` when adding or revising regression tests. Pure visual tuning does not require those separate workstreams.

Classify by the missing capability, not the skill name or the number of files:

1. **Existing template and facts suffice:** use a named preset or a bounded visual edit. Confirm template eligibility; similar-looking effects can have different targeting or settlement semantics.
2. **Facts exist, visual implementation is new:** Sol can implement the effect/player using existing interfaces and cleanup components.
3. **Facts or shared ordering are missing:** Astra resolves and implements the contract/ownership slice first. Delegate independent reference gathering, asset preparation or evidence tooling while that work proceeds; release dependent player work only once its input contract is stable.

## Route and actually dispatch

| Work | Worker default | Escalation boundary |
| --- | --- | --- |
| Known-file extraction, manifest/report formatting, existing capture/transcode scripts | `gpt-5.6-luna`, low or medium | Ambiguous source facts, missing tooling or unexplained failures |
| Existing preset variants, bounded color/opacity/scale edits, asset registration, routine scenario execution | `gpt-5.6-terra`, medium | New visual design, unsupported template, nontrivial rendering defect |
| Visual direction, first playable effect, four-direction art integration, local shader/player work, focused tests and ordinary diagnosis | `gpt-5.6-sol`, medium; high for a difficult slice | New shared ownership, reaction/settlement ordering or unresolved cross-system failure |
| New presentation facts, shared queues/participant timelines, complex cancellation/state restoration, mechanism-plus-animation integration | `gpt-6-astra`, high | Retain coherent ownership; do not fragment a tightly coupled fix |

These model names are Codex defaults. On other hosts, use the available subagent tools and match worker capability to the assigned work. Check exposed model and effort options at dispatch. Do not change global configuration or the user's coordinator model. Reserve higher effort for a concrete unresolved need.

- At the start and after a material scope change, identify independent slices. If one can run alongside useful coordinator work, spawn the suitable worker now. Do not stop at a delegation plan, require the user to ask again, or spawn a ceremonial worker for a one-line serial edit.
- Select the model and reasoning effort explicitly where the current API supports it. In Codex, use a fresh fork with `fork_turns: "none"` when `collaboration.spawn_agent` requires it for model overrides. Use the compact card below for narrow work.
- Keep dependent mutations sequential. A worker may implement and verify its complete bounded slice; do not create a separate agent for every microstep. Reuse a suitable existing worker when its model still fits.
- Give each writable path one owner. Shared animation JSON, asset catalogs, action registries, preview selectors and project files belong to the integration owner unless explicitly transferred. A worker reports required edits outside its assigned paths before touching them.
- The coordinator schedules build and Godot access across all workers sharing output directories. Pause source edits while validating the integrated state; use a unique external task directory for evidence. Independent reads, asset preparation and report work can continue when they cannot invalidate the running checks.
- Workers return the actual diff/files, branch behavior, commands and exit codes, owned temporary evidence paths and unresolved issues. The coordinator inspects the relevant changes and captures, checks dependency freshness, then runs only missing integration checks; after inspection and integration, remove task-owned temporary captures and logs. A worker's PASS is not proof of full-suite, native or end-to-end acceptance.
- If the requested model is unavailable, select a suitable available worker. Complete the task locally when delegation is unavailable or the work is inseparable. Report material limits and the models actually used.

## Compact production card

Include only what the assigned slice needs, in the delegation message or a small task artifact:

- **Object and authority:** exact skill ID, requested outcome, approved mechanic values, design-only versus implementation scope.
- **Sources and ownership:** relevant JSON/definition/fact/player paths, reusable template/reference, exact writable paths and integration owner.
- **Visual intent:** character action, silhouette, palette, virtual/solid quality, scale and sound; distinguish an ordinary attack from an ultimate before polishing assets.
- **Batch identity, when applicable:** exact selected IDs, current completion state and how each effect differs from its nearest batch neighbor in motion, silhouette, trajectory or contact/recovery rhythm. Shared primitives are useful; file separation or color swaps alone do not establish distinct animation.
- **Timing and branches:** actual start/contact/recovery triggers; applicable miss, shield, barrier, death, persistent-state and reaction cases. Do not invent unsupported results.
- **Acceptance:** requested appearances/directions, distance/height/occlusion, resolution, relevant runners and an explicit external task-owned capture path; identify any build/Godot scheduling dependency. Captures and recordings are temporary unless the user explicitly requests final media.
- **Return/escalation:** changed files, measured evidence, incomplete checks and the concrete point where the worker must return an ownership or contract question.

Preserve this card across follow-ups. A request such as “虚一点” normally narrows the visual edit; “接触瞬间反击” requires checking whether event ordering changes before treating it as a speed parameter.

## Production loop

1. Establish the target's actual behavior and choose the reusable template or missing contract. Resolve material gameplay ambiguity from current owners before asking the user. Carry previous approvals forward.
2. Specify the visual identity and anticipation/contact/recovery rhythm. For ambiguous spectacle, prepare an early native motion sample rather than writing a long storyboard as the final implementation deliverable.
3. Produce one representative direction through the production renderer early, once the required fact contract is stable. Inspect normal-speed motion before completing all variants or a large capture matrix; a successful runner exit does not establish readability. An attack must have readable character action when requested; shaking a standing sprite alone does not satisfy it.
4. Refine assets, trajectories, materials, sound, hit stop and camera response; then complete applicable directions, appearances and result branches. Use the same production players for preview. Image-generation tools produce raster assets; the coding worker owns their specification, integration and inspection.
5. Keep presentation driven by committed facts: no recalculated hit/damage/RNG/TU, guessed path or fixed projectile count. HP/status/reactions become visible at the corresponding contact; persistent visuals reflect actual remaining state. Cancellation cleans temporary resources and reprojects the real final state.
6. Build after C# changes before Godot. Run proportionate behavior regressions and inspect native playback across the changed phases. Check caption clearance above the actual health bar, foot/cast/weapon anchors, near/far distances and terrain/occlusion as relevant. A 4K requirement means native 3840×2160; inherited resolution requirements remain in force.
7. Inspect a normal-speed recording, useful key frames and optional clearly labeled slow motion. Report the executed checks and exits, unresolved limits, and whether the inspected capture was a controlled production-rendering fixture or a natural game journey. Deliver final media only when explicitly requested. Remove task-owned temporary captures after inspection and integration. Do not call a preview sample a formal command test or a focused run a full suite.

For a small polish request, collapse this loop to the affected owner, visual edit and targeted recheck. Do not repeat finished design, expand to every profession, or run the full suite unless the change or user requires it. If the user explicitly takes over manual validation, stop game automation and identify the static checks performed.

For an exact-size batch, complete and report each selected item against its mechanics, animation and evidence scope; do not close the batch after one representative sample. If feedback asks for changes to range, damage or other gameplay, route that portion to `design-godot-skill` while retaining existing approvals and completed visual work.

## Escalate without wasting retries

Escalate the slice when it needs a new fact/shared contract, cannot establish event or state ownership, leaves incorrect HP/position/facing/status after cancellation, or keeps expanding across shared systems. Two unsuccessful attempts at the same cause require a stronger owner or a changed diagnosis before another patch. Routine import/build/environment failures should first be classified, not “fixed” by weakening assertions or altering gameplay.

Astra reviews the risky contract and integrated boundary; it need not redo every Sol/Terra implementation or Luna report. Keep successful temporary evidence only through inspection and integration, then delete the task-owned captures, recordings, and logs. Retain only explicitly requested final media in the repository's approved production or deliverable location. Report actual delegations and material fallbacks concisely; claim cost savings only when measured across implementation, retries and review.
