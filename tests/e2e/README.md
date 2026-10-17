# Application E2E tests

This folder covers the application boundary that the ordinary service/runtime regressions do not: the project main scene, canonical autoloads, real Godot input propagation, and cross-scene UI flows.

## Rules

- Start every scenario through `E2eSceneTree.LoadProjectMainSceneAsync<T>()`. The path is read from `application/run/main_scene`; tests do not instantiate a substitute login scene.
- Drive user actions through `E2eInputDriver`. Keyboard and action events use `Input.ParseInputEvent`; pointer events use `Viewport.PushInput`. Do not call button callbacks, emit `Pressed`, or invoke gameplay/runtime commands from an E2E scenario.
- Every press and release is separated by at least one process frame. `E2eSceneTree` also releases any held synthetic input before requesting the shared lifecycle shutdown.
- Wait for observable state with `E2eWait.UntilAsync` or `UntilValueAsync`. The usual overload has a process-frame cap; the real-time overload stops at either a frame cap or a monotonic millisecond deadline for production behavior that intentionally depends on wall-clock time. All variants poll once per process frame; do not add fixed sleeps or timers.
- Let `E2eSceneTree` finish through `TestHarness`, `TestResourceOwnership`, `TestExitCoordinator`, and `ApplicationLifetimeCoordinator`. Scenarios must not call `Quit`, force GC/finalizers, or implement their own shutdown path.
- Run scenarios through the dedicated outer E2E runner. It must isolate `user://` with temporary platform data directories so tests never read or overwrite player saves or display settings.
- Save-writing/loading flows require the outer runner's isolation marker and absolute sandbox root; the C# base verifies `OS.GetUserDataDir()` is actually inside that root before continuing. Directly launching those scripts is intentionally rejected.
- Scenarios that declare a deterministic random seed configure `TrueRandomSeedService` before the production main scene starts. This controls only randomness; UI input, battle rules, objective evaluation, writeback, and persistence still use their normal owners.

## Shared API

- `E2eSceneTree`: scenario template, main-scene loading, current-scene waits, failure capture, input cleanup, and unified shutdown.
- `E2eSceneTree.CreateTestGameThroughUiAsync`: reusable login-to-world flow that refuses to write unless the outer runner has marked user data as isolated.
- `E2eSceneTree.CreateSmallGameThroughUiAsync` and `LoadOnlySaveThroughUiAsync`: rendered preset selection and cold-load flows for multi-process acceptance scenarios that need a production world larger than the `test` preset.
- `E2eWait`: next-frame, bounded frame waits, and bounded predicate/value polling, including a wall-clock-bounded variant for real-time production delays.
- `E2eInputDriver`: action taps, key taps, Unicode text input, control-center clicks, coordinate clicks inside a live control, and best-effort release cleanup.

## Registered scenarios

- `run_cold_boot_e2e.cs`: starts the configured main scene and verifies the canonical application owners, usable login actions, and keyboard navigation through settings and back to the menu.
- `run_new_game_e2e.cs` + `run_load_game_e2e.cs`: two separate Godot processes create a game and then cold-start against the same isolated sandbox to load it through the login UI.
- `run_world_save_mutation_e2e.cs` + `run_world_save_reload_e2e.cs`: two separate Godot processes move through the real world-map input path, let canonical shutdown persist the pending runtime state, and cold-load the same sandbox to verify the restored coordinate and world step.
- `run_enter_battle_e2e.cs`: enters a generated encounter through world-map input and waits for the battle surface to become ready.
- `run_battle_round_trip_e2e.cs`: enters a generated encounter, uses the real skill grid, battle-board coordinates, movement, and resolve button to play the encounter, confirms any required promotion/reward UI, and verifies formal encounter cleanup, save flush, save-lock release, and return to the world map. The declared deterministic seed fixes the production random stream for repeatability; it does not inject commands or force victory.
- `run_quest_opening_journey_e2e.cs`: rendered-only opening journey. It creates a fresh save through the production login and character-creation UI, accepts `tutorial_first_blood` from the village chief, wins enough natural `wolf_wilds` battles to reach 3/3, retraces the keyboard route to the village, claims 50 gold, confirms the 80-point heavy-strike reward, and records optional screenshots outside the repository. The `test` generation caps the whole map at challenge rating 2, so this scenario does not claim native coverage for the old-hunter, border, mist, rift, recruitment, or Ashen Gate chain.
- `controlled_boss_objective`: three rendered processes prepare an explicitly test-only controlled `small` save, load it through the real save-list UI, accept `main_crack_seal` from the rendered contract board, enter the unique quest-owned `main_crack_seal_boss` anchor through world input, play the battle without forced victory, and cold-load again to verify the claimable quest plus permanent world-anchor removal. The fixture stages the declared prerequisite, ample gold, and a production companion through `RecruitmentService`; materializes the earlier wolf-alpha `warrior_guard` reward for the main character; and uses the production skill-mastery thresholds, promotion offers, and promotion service to train both members only as far as warrior rank 4 before a formal settlement rest. Their default equipment is preserved. This is a controlled chapter-start save rather than evidence of natural rank growth from a new game, and it does not accept the quest, inject objective progress, issue runtime battle commands, or represent a natural journey through earlier chapters.
- `controlled_defense_objective` and `controlled_rescue_objective`: reuse the same explicitly controlled three-process boundary for `main_border_patrol_defense` and `folk_missing_child_rescue`. Their chapter-start fixtures materialize the earlier wolf-alpha `warrior_guard` reward for the main character, learn only the minimum melee qualifications, train exactly two growth triggers through production mastery thresholds, and promote both members to warrior rank 2 before a formal settlement rest; default equipment remains unchanged. This staged strength represents arrival after the alpha chapter and is not evidence of natural growth from a new game. Defense waits for the production 200-TU decision while protecting the rendered scout. Rescue approaches and clicks the rendered child through the battle board's real move/interact path. The missing-child quest intentionally remains active after rescue because its separate moonfern submission is outside this encounter-objective acceptance; the cleared rescue anchor and 1/1 encounter objective must still survive cold load.

Run the ordinary headless scenarios from the repository root:

```bash
dotnet build magic.csproj
# On a fresh checkout, import resources once before the first E2E run:
godot --headless --import --quit --path .
python tests/run_e2e_suite.py --fail-on-output-error
```

Run the rendered opening-quest acceptance separately. The capture directory must be absolute and outside the repository:

```powershell
dotnet build magic.csproj
$capture = Join-Path $env:TEMP "magic-quest-opening"
python tests/run_e2e_suite.py --scenario quest_opening_journey --native --capture-dir $capture --test-timeout-seconds 600 --fail-on-output-error

$bossCapture = Join-Path $env:TEMP "magic-quest-controlled-boss"
python tests/run_e2e_suite.py --scenario controlled_boss_objective --native --capture-dir $bossCapture --test-timeout-seconds 900 --fail-on-output-error --stop-on-failure

$objectiveCapture = Join-Path $env:TEMP "magic-quest-controlled-objectives"
python tests/run_e2e_suite.py --scenario controlled_rescue_objective --scenario controlled_defense_objective --native --capture-dir $objectiveCapture --test-timeout-seconds 900 --fail-on-output-error --stop-on-failure
```

Select one scenario with `--scenario cold_boot`, `--scenario new_and_load`, `--scenario world_save_round_trip`, `--scenario enter_battle`, `--scenario battle_round_trip`, `--scenario quest_opening_journey`, `--scenario controlled_boss_objective`, `--scenario controlled_defense_objective`, or `--scenario controlled_rescue_objective`. Use `--list` to inspect the registered process steps. The ordinary `run_regression_suite.py` deliberately excludes this folder; application E2E is serialized and opt-in because it owns isolated process-level user data.

Headless runs prove semantic scene and UI behavior, not pixel output, native window behavior, DPI, or mouse hit geometry under a real display server. Rendered smoke coverage belongs in a separate non-headless mode.
