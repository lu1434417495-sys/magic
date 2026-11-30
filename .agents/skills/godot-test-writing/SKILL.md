---
name: godot-test-writing
description: Write and revise focused regression tests for this Godot 4.6 C# repository. Use when Codex needs to add, update, or evaluate tests under `tests/`; choose between service, runtime, headless, text, snapshot, lifecycle, or application E2E coverage; diagnose path-backed Resource fixture or shutdown/finalizer failures; distinguish a passing regression from line/branch coverage; decide what assertions belong in a test; reuse shared fixtures; or verify that a change has appropriate Godot headless regression coverage.
---

# Godot Test Writing

Use this skill to add narrow, maintainable regressions that protect runtime contracts. First decide whether a new test adds evidence: reuse existing checks for cosmetic/documentation changes and avoid implementation mirrors. A request to run all routine tests still requires the full suite.

## Load Context

1. Read `docs/design/project_context_units.md` first.
2. Map the requested change to the owning context unit and always include CU-19. Include CU-21 when the test drives `HeadlessGameTestSession`, `GameTextCommandRunner`, text snapshots, or command scripts.
3. Read existing tests in the nearest `tests/<domain>/` folder before writing a new runner. Use `rg --files` to discover actual filenames; do not guess test paths.
4. Read the owner code and nearby helpers that the existing tests use. Prefer matching local patterns over introducing a new test style.

## Choose Test Layer

Choose the narrowest layer that proves the behavior:

- **Pure service/rule test**: Instantiate the service, DTO, validator, or rules class directly when the bug is local and does not require scene or session state.
- **Runtime/facade test**: Use `GameRuntimeFacade`, `WorldMapRuntimeProxy`, or owner modules when the behavior is a cross-system command, modal, reward, warehouse, battle, or world transition.
- **Headless session test**: Use `HeadlessGameTestSession` when the behavior requires `GameSession + GameRuntimeFacade` lifecycle, save locks, content catalog setup, or world loading without UI.
- **Text command/snapshot test**: Use `GameTextCommandRunner` for automation-facing command behavior and snapshot fields. Follow `tests/text_runtime/README.md`.
- **Scene/UI schema test**: Test scene-facing payload shape, signal/callable contracts, and stable UI data. Do not use UI tests for rule logic that belongs in services.
- **Application E2E test**: Use `tests/e2e/` only when the contract requires the configured production main scene, canonical autoloads, real Godot input propagation, scene transitions, or a cold-process save/load journey. Drive UI through `E2eInputDriver`, isolate `user://` through `tests/run_e2e_suite.py`, and keep multi-process steps serialized in one declared sandbox group. A deterministic E2E seed may fix randomness, but must not invoke callbacks/runtime commands directly or force an outcome.
- **Lifecycle correctness test**: Use the production shutdown pipeline plus the outer lifecycle-correctness runner when the contract concerns wrapper ownership, borrower teardown, projection leases, finalizers, or process exit. Read [references/fixture-lifecycle.md](references/fixture-lifecycle.md).
- **Battle simulation or balance test**: Do not include routine numeric simulation, balance, benchmark, or analysis runners unless the user explicitly asks for simulation or balance work. Use `battle-sim-analysis` for that workflow.

Read [references/application-e2e.md](references/application-e2e.md) before adding or changing an E2E scenario. Read [references/coverage-vs-regression.md](references/coverage-vs-regression.md) when the request asks whether tests cover a feature, every trait/variant, or source lines/branches; distinguish these questions before choosing evidence.

## Reuse Shared Framework

Prefer existing project fixtures:

- Use `tests/shared/TestHarness.cs` for assertions and the immutable `TestResult`. Avoid ad hoc `GD.PushError` assertion frameworks in new tests.
- Treat `TestHarness.Finish(...)` as assertion/result finalization only. Let `LifecycleTestSceneTree` and `TestExitCoordinator` submit the result through the production shutdown pipeline. Do not call forced GC/finalizer drains from ordinary runners.
- Use `SnapshotTestRuntime` for snapshot renderer tests instead of rebuilding a fake runtime source from scratch.
- Reuse deterministic damage resolvers in `tests/shared/` and domain helpers in `tests/battle_runtime/helpers/` before adding new battle test doubles.
- Use `HeadlessGameTestSession.GetGameSessionTyped()` / `GetRuntimeFacadeTyped()` and typed runtime APIs. Do not route formal test setup through `GodotObject.Call(...)` or string method names when typed APIs exist.
- Use `GameTextCommandRunner` for text automation flows and call `Dispose(true)` when finished.
- Put repeated helpers in `tests/shared/` or the nearest domain helper folder only after at least two tests need them. Keep one-off builders local to the runner.

## Write The Runner

1. Place the test beside its domain: `tests/warehouse`, `tests/equipment`, `tests/progression`, `tests/runtime`, `tests/world_map`, `tests/text_runtime`, or `tests/battle_runtime`.
2. Name C# runners `run_<behavior>_regression.cs`. Do not manually create or edit `.uid` files.
3. Use a `public partial class run_<behavior>_regression : LifecycleTestSceneTree` with a private `TestHarness`.
4. In `_Initialize()`, use `RunAfterProcessStartup(Run)` when the test needs autoloads, scene tree readiness, the process `ContentSnapshot`, async waits, or Godot resources that should settle before assertions. Direct `Run()` is acceptable for isolated pure logic runners. Do not use string-based `CallDeferred(nameof(...))` dispatch.
   When a runner uses `RunAfterProcessStartup(...)`, wrap the callback body in `try/catch/finally`, including any awaited work. Record unexpected exceptions in `TestHarness` and call `RequestTestExit(...)` from `finally`. Both synchronous and `async void` exceptions can reach Godot's callback trampoline while the SceneTree keeps running until the outer timeout.
5. Split assertions into small private methods named for the contract being protected.
6. Build the smallest fixture that exercises the behavior. Prefer typed setup APIs and formal content injection helpers already present in the codebase.
   `BattleState.SetUnit` normalizes geometry from body size. For a multi-cell fixture, verify the occupied cells after installation. If the test needs a custom footprint, apply it after `SetUnit` and assert the expected endpoints before checking visibility or obstruction.
   For weapon-dependent commands that cross battle activation or equipment reconciliation, give the unit an authored equipped instance linked to a real party member or an authored enemy template. Reconciliation rebuilds the weapon from those owners and can clear a projection installed directly by the fixture. Native presentation runners can use [NativePresentationEquipmentFixture](../../../tests/battle_runtime/helpers/NativePresentationEquipmentFixture.cs) for party equipment. When constructing the equipment view directly, pass `ItemDefinition.GetFinalOccupiedSlotIdsTyped(entrySlotId)` to `EquipmentState.SetEquippedEntry` so multi-slot equipment projects its abilities.
   In a world-map regression that asserts progress after exactly one battle tick, use `WorldMapRuntimeProxy.CommandBattleTick(1)` and check the elapsed TU. Realtime frame advancement can fast-forward an empty timeline gap in a single frame.

   When a focused world-map UI fixture pauses world processing and a tactical control stays disabled despite a legal runtime preview, wait for the board to finish loading and for the presentation barrier to clear. Then republish the current snapshot with `WorldMapSystem.RenderFromRuntime(false)` before driving input, so the fixture exercises current control state.

   After a command redraws a dialog or list, let the layout settle before reading its control rectangles or clicking. For an item inside a `ScrollContainer`, use `EnsureControlVisible` and wait for the scroll to settle as well. `IsVisibleInTree()` can still be true for an offscreen item.
7. Dispose owned sessions, runtimes, registries, windows, resources, and services in `finally` blocks when cleanup affects later assertions or finalizers, but do not run a local forced-GC/finalizer drain there.
8. If the runtime relationship, ownership boundary, or recommended read set changed, update `docs/design/project_context_units.md` after the code change.

For path-backed `.tres` fixtures, keep one scoped `TestContentResourceLoader` alive through projection and every assertion that borrows the projected graph. Prefer `CacheMode.IgnoreDeep` through the shared loader rather than repeated default-cache `GD.Load(...)`.

## Assert These Things

Assert stable contracts and failure modes:

- Command success/failure, typed result code, and stable error code.
- Public typed API output, owner-visible state transition, and mutation/no-mutation behavior.
- Snapshot fields and short stable text fragments that are part of the automation surface.
- Payload boundary normalization, rejection, defensive copy behavior, lifecycle cleanup, save locks, and content catalog binding when those are the intended contracts.
- Cross-table validation errors by domain and count when the validator surface defines those counts.

Private fields are allowed only when the existing project exposes no cleaner setup seam and the test is explicitly an architecture or ownership contract regression. Keep the assertion tied to the observable contract being protected, not incidental storage shape.

## Do Not Assert These Things

Avoid brittle or misleading coverage:

- Do not assert private cache identity, backing collection type, helper call order, or internal field layout unless the change is specifically an ownership, defensive-copy, or stale-reference contract.
- Do not assert full log dumps, full text snapshots, full rendered UI text, or incidental Chinese/English phrasing unless the text surface itself is the contract. Prefer fields, stable event IDs, error codes, and short fragments.
- Do not pin incidental RNG outcomes, AI score totals, target ordering, benchmark timings or balance numbers. A controlled RNG result or deterministic tie-break/order assertion is appropriate when that behavior is the actual contract; use a bounded fixture and explain the invariant.
- Do not duplicate production enum validation, legal-value `HashSet`s, schema allowlists, or rule tables inside tests. Test the production owner API instead.
- Do not read source files or serialized resource files as text to assert implementation tokens. Put static architecture constraints in analyzers or review rules; verify authored resources through the production loader/registry and runtime contracts through typed owner behavior.
- Do not drive formal runtime behavior through `GDictionary` options, public Godot dictionary projections, string-key fallback, or `GodotObject.Call(...)` when the repo has typed APIs for that path.
- Do not add compatibility tests for old payloads, legacy aliases, fallback migrations, or old schema support without explicit user confirmation.
- Do not make tests depend on `.godot/`, `.uid`, generated cache files, local save artifacts, benchmark output, or personal capture artifacts.

## Validate

Run the narrowest relevant validation. After editing any C# source or C# runner, build before the first Godot headless run. Godot may otherwise execute the previously compiled assembly and report a false pass for a test that was not compiled yet:

```bash
dotnet build magic.csproj
godot --headless --script tests/<domain>/run_<behavior>_regression.cs
```

For a domain sweep, use:

```bash
python tests/run_regression_suite.py --pattern tests/<domain>
```

For application E2E, validate the outer runner separately after the build:

```bash
python tests/tooling/test_run_e2e_suite.py
python tests/run_e2e_suite.py --scenario <name> --fail-on-output-error
```

For an explicitly requested complete routine suite, use the current full-suite command and evidence rules in `AGENTS.md`. Diagnose failures by cause; prefer semantic assertions over payload length/hash goldens when the real contract is field behavior. Do not remove a golden that intentionally protects byte-level serialization without replacing its evidence.

Once relevant checks pass, expand or repeat only for new changes, failures, an unresolved contract, or the requested wider scope.

Do not add `tests/e2e/` to the routine regression sweep. These scenarios own isolated process-level user data and must remain explicit, serialized, and opt-in.

Do not pass `--include-simulation` or `--include-benchmarks` unless the user explicitly requested those classes of tests.

## Keep This Skill Current

After using this skill, check whether the actual workflow exposed a confirmed stale instruction, missing decision rule, or broken helper that could mislead a later task. When it did and task scope permits edits, update the owning project skill in the same task with the smallest verified correction, as required by `AGENTS.md`; verify the changed guidance against the case. Do not turn one-off bugs, transient paths, or unconfirmed concerns into skill edits.

Do not record one-off bugs, transient paths, current test counts, or temporary artifacts here.

## References

- `references/fixture-lifecycle.md`: Resource ownership, loader scope, shutdown, and cross-platform CI diagnosis.
- `references/application-e2e.md`: production-main-scene input, sandbox, polling, and journey design.
- `references/coverage-vs-regression.md`: evidence classes and coverage-report provenance.
