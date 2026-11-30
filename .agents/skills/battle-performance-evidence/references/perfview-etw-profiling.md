# PerfView ETW Mixed-Stack Profiling

Use PerfView ETW hardware sampling as the default profiler whenever you need to separate managed C# CPU, .NET GC stop-the-world (STW) pauses, CLR/JIT overhead, GodotSharp managed overhead, and native `godot.exe` C++ CPU.

## Why PerfView ETW Over `dotnet-trace` Alone

`dotnet-trace` (EventPipe `SampleProfiler`) is useful for zero-admin managed call trees, but has three known distortion traps that must be checked before citing its numbers:

1. **GC STW absorption into `UNMANAGED_CODE_TIME`**: `SampleProfiler` stops emitting samples during `SuspendForGC` / `SuspendForGCPrep`, while Speedscope expands each interval by wall-clock `dt` between adjacent samples. Heavy Gen1/Gen2 GC pauses can be absorbed into `UNMANAGED_CODE_TIME` (e.g., 20.25%W of 62.30%W in the 2026-11-30 50×50 baseline) and misread as pure native C++ execution.
2. **Flamegraph pruning distortion**: Aggregated HTML flamegraphs with a `1/2000` (`0.05%`) prune threshold keep top-level branches accurate but severely undercount fan-out leaves (`UNMANAGED_CODE_TIME` and `godotsharp_*`). Never compute leaf totals from a pruned HTML tree; recompute from the raw `.speedscope.json` / `.nettrace`.
3. **No native C++ or `coreclr` internals**: EventPipe cannot distinguish `coreclr` GC/JIT/alloc work from `godot.exe` native C++ execution.

PerfView ETW resolves all three in one capture:
- Kernel `PerfInfo/Sample` hardware CPU sampling with mixed C# + C++ stacks.
- Public Microsoft symbols (`coreclr.pdb`, `clrjit.pdb`, `ntdll.pdb`, `kernelbase.pdb`) resolve GC/JIT/OS frames automatically without compiling Godot.
- `GCStart`/`GCStop`/`GCSuspendEE`/`GCRestartEE` provide exact STW pause totals.
- `GCAllocationTick` estimates managed allocation volume by type and nearest `magic!*` caller. Use the benchmark's `total_allocated_bytes` for the measured thread's full allocation total.

## Prerequisites & Permissions

- **Install PerfView** (Windows):
  ```powershell
  winget install --id Microsoft.PerfView --exact --source winget
  ```
- **Elevation boundary**:
  - **Capture (`collect`)**: requires an **Administrator PowerShell** (ETW kernel `Profile` session).
  - **Analysis (`perfview_etw_analyzer` or PerfView GUI)**: runs in a normal **non-administrator** shell.
- **Artifact placement**: always write `.etl`, `.etl.zip`, `.etlx`, and capture logs outside the repository (e.g., `%TEMP%\magic-perfview\<timestamp>` or `C:\Temp\magic-etw`). Never place traces inside `docs/`, `tests/`, or `assets/`.

## Step 1: Capture (Administrator PowerShell)

Use the bundled capture script so Release binary deployment, trigger alignment, and Debug restoration stay reproducible:

```powershell
# Benchmark mode: backs up bin\Debug\magic.{dll,pdb,runtimeconfig.json},
# copies all three Release files, triggers 45s capture at decisions=32,
# and restores Debug in finally with SHA-256 verification.
powershell -ExecutionPolicy Bypass -File ".agents/skills/battle-performance-evidence/scripts/capture_perfview_battle.ps1" `
  -BuildRelease `
  -TriggerPattern "decisions=32\b" `
  -CollectSeconds 45 `
  -MaxAiTurns 256 `
  -OutDir "C:\Temp\magic-etw"
```

Attach-only mode (for an already-running or manually launched Godot process):

```powershell
powershell -ExecutionPolicy Bypass -File ".agents/skills/battle-performance-evidence/scripts/capture_perfview_battle.ps1" `
  -AttachOnly `
  -CollectSeconds 45 `
  -OutDir "C:\Temp\magic-etw"
```

### Critical Capture Guardrails

- **Replace all three Release files together**: Headless `godot_console.exe` loads `.godot\mono\temp\bin\Debug\magic.dll`. When deploying a Release build into `bin\Debug`, always copy `magic.dll`, `magic.pdb`, and `magic.runtimeconfig.json` together (and restore all three in `finally`). Copying only `.dll` leaves Debug's `runtimeconfig.json` and stale `.pdb` mismatched.
- **`/ClrEvents=Default` vs `-LowOverheadClrEvents`**:
  - `Default` enables `GCAllocationTick` (needed to pinpoint remaining GiB allocations) and `FinalizeObject` ETW events. If the workload finalizes many short-lived `StringName`/`Variant` wrappers, `coreclr!ETW::GCLog::SendFinalizeObjectEvent` can saturate the Finalizer thread and add ~10–15% wall-clock overhead.
  - Always keep a separate **unsampled Release benchmark run** for wall-clock timing comparisons, and use `-LowOverheadClrEvents` (`GC+JITSymbols+Exception+Loader+Stack`) when you want minimal Finalizer ETW overhead and do not need `GCAllocationTick`.
- **Stage representativeness**: A 45-second early-battle window (~decisions 33–82, nearly full 120 units, initial barriers/terrain active) is non-stationary and can be dominated by 1–2 complex-unit spikes. Never extrapolate early-window subsystem shares directly to a full natural-endgame run; re-capture mid-battle and endgame windows (preferably with a fixed `TrueRandomSeedService` seed) when validating late-battle changes.

### Full 50×50 Battle Capture

- Deploy the Release artifacts together and start PerfView before launching Godot. Use one measured run, `AI_LARGE_BENCH_WARMUP_AI_TURNS=0`, `AI_LARGE_BENCH_MAX_AI_TURNS=2147483647`, and `AI_LARGE_BENCH_MAX_ITERATIONS=0`. Leave the stalemate journal unset so its sample limit cannot terminate the battle.
- Use `PerfView start <trace.etl>` with `/CircularMB:0` and `/MaxCollectSec:0`. After Godot exits, use `PerfView stop /DataFile:<trace.etl>` with the same `/SessionName` if one was supplied. Restore all three Debug artifacts in `finally`. Verify `battle_ended=true`, `termination_reason=battle_ended`, and the process exit status before reporting a completed battle.
- Reserve space for the raw ETLs and the offline ETLX. Long runs with default CLR events can produce tens of GiB. After both sessions stop, keep `<trace>.etl`, `<trace>.kernel.etl`, and any `<trace>.clrRundown.etl` together. The analyzer can read the base `.etl` and discover its companions on the capture machine, so packaging them into a ZIP is optional. Use `--pid` to select the actual Godot engine process when a console launcher spawns it.

## Step 2: Offline Parsing (Non-Administrator Shell)

Run the bundled analyzer against `.etl.zip`, `.etl`, or `.etlx`:

```powershell
dotnet run --project ".agents/skills/battle-performance-evidence/scripts/perfview_etw_analyzer/perfview_etw_analyzer.csproj" -c Release -- `
  "C:\Temp\magic-etw\battle-perfview.etl.zip" `
  --symbol-dir "E:\game\magic\.godot\mono\temp\bin\Release" `
  --top 20
```

The analyzer compiles its `bin/`/`obj/` outputs into `%TEMP%\magic-perfview-analyzer\` (via `Directory.Build.props`, with `<UseAppHost>false</UseAppHost>`) so `.agents/skills/` stays clean and Windows Application Control does not block running newly built DLLs under `E:\`.

### What the Analyzer Checks Automatically

1. **Module & Symbol Provenance**:
   - Verifies `magic.pdb`, `coreclr.pdb`, `clrjit.pdb`, `ntdll.pdb`, `kernelbase.pdb` loaded.
   - **Flags `GodotSharp\Api\Debug\GodotSharp.dll`**: Headless Godot editor loads the unoptimized Debug `GodotSharp.dll`, which disables JIT inlining of `StringName`/`Vector2I` operators and can inflate `Managed:GodotSharp` to ~35–40% of battle-thread CPU. Always state this when reporting headless editor numbers versus exported Release builds.
   - **Checks `godot*.exe` native PDB status**: Official Windows Godot 4.6.2 Mono ships stripped (`Debug Directory RVA=0`).
2. **Thread & GC STW Summary**:
   - Lists hardware CPU sample counts per thread and flags `SendFinalizeObjectEvent` ETW overhead on the Finalizer thread.
   - Reports exact `Gen0/Gen1/Gen2` counts, `GCStart..GCStop` duration, and `SuspendForGC`/`SuspendForGCPrep` STW wall-clock percentage.
3. **Layer & Subtree Attribution**:
   - Splits main battle-thread hardware CPU into `Managed:GodotSharp`, `Native:coreclr/jit`, `Managed:magic`, `Managed:BCL`, `Native:OS/Kernel`, `Unknown`, and `Native:godot.exe`, both globally and under `ChooseCommand`, `IssueCommand`, `RefreshObservations`, `EstimateTerrainRayDisadvantageDelta`, and `PreviewSkillCommand`.
4. **Actionable Hotspot Tables**:
   - Top inclusive `magic!*` methods and top exclusive mixed-stack frames.
   - `Native:godot.exe` callers and decision gate on whether compiling a custom Godot engine is justified.
   - Top `magic!*` callers of `UTF32Encoding` (residual `StringName.ToString()` / `ConvertStringToManaged`).
   - `GCAllocationTick` Top Allocated Types, Top `magic!*` Allocators, Top `Godot.StringName` Allocators, `HasClearTargetLine` allocations, and residual `BattleState.CellEntries(bool)` callers.

### Source Call-Site Attribution

- Interpret the analyzer's %W in CPU subtree tables as a share of main-thread CPU samples. Nested paths can overlap. For a concrete bottleneck, filter the same stacks by both the workload owner and its callee and report the sample counts and denominator.
- Verify the captured Release portable PDB and source checksums before citing sequence points. Inlined frames and return addresses can map to adjacent statements. Confirm the specific operation by reading the named call path.
- When the benchmark stores only a maximum duration, compare it to the longest continuous sampled decision window, then query CPU, GC pauses, and allocations for that window. State the match tolerance and which action or candidate identifiers the trace recorded.

## Decision Gate: Do You Need a Custom Symbol-Bearing Godot Engine?

Always run PerfView against the official `godot_console.exe` first.
- If `Native:godot.exe` hardware CPU is **low (< 15%)** (for example, `0.97%` after eliminating hot `StringName`/`GDictionary` interop), **do not** spend time installing MSVC Build Tools or compiling Godot C++. Focus on managed CPU, GC allocations, and CoW/algorithm hotspots.
- Only compile a symbol-bearing Godot 4.6.2 engine (`platform=windows target=editor module_mono_enabled=yes production=yes debug_symbols=yes separate_debug_symbols=yes`) if `Native:godot.exe` remains a dominant hardware CPU share **and** you need C++-internal attribution (encoding vs allocation vs `StringName` table lock vs `Dictionary` hashing). Never guess C++ internal timings from managed interop entry names.

## Latest Iterative Optimization Loop

When implementation is authorized, follow this repeatable loop:

1. **Unsampled Release baseline**: Run the target benchmark without profiler attachment and record `assembly_sha256`, `assembly_mvid`, `elapsed`, per-layer `total_ms`/`avg`/`p95`, `total_thread_alloc_kb`, and `gc_gen0/1/2`.
2. **PerfView ETW mixed-stack capture**: Capture the same Release binary via `scripts/capture_perfview_battle.ps1` in an elevated PowerShell.
3. **Parse & classify**: Run `scripts/perfview_etw_analyzer` (non-admin) and separate confirmed hardware-CPU / allocation / STW facts from unmeasured inferences.
4. **Apply strictly logic-equivalent fixes** (never alter gameplay rules, tie-breaking, validation rejection, or lifecycle ownership without explicit approval):
   - Replace read-only `BattleState.CellEntries(...)` / `state.Units()` with `EnumerateCellEntriesReadOnly()` / `EnumerateUnitsReadOnly()` / `GetCellStateReadOnly()` so CoW previews are never privatized by readers.
   - Replace native `GDictionary` round-trip clones (`ToDictionaryLease` + `FromDictionary`) with pure C# validated clones that preserve every field, check, and normalization rule.
   - Cache **compile-time literal** `StringName` constants as `private static readonly StringName`, replace `== ""` and `.ToString()` empty checks with `value == null || value.IsEmpty` (only after verifying pure empty-string semantics, not `IsNullOrWhiteSpace`), and never store dynamic runtime `StringName` values in `static` fields (use per-battle instance caches instead).
   - Avoid boxing value-type read views (`BattleOccupiedCoordReadView`) and enumerators in hot loops, and hoist invariant per-ray state (`edgeFaces`, single-cell terrain entry capability) outside cell-stepping loops.
5. **Verify before measuring**:
   - `dotnet build magic.csproj -v minimal` (Debug: 0 warnings, 0 errors).
   - `dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj -v minimal` (`CONTENT_JSON_OFFLINE` parity: 0 warnings, 0 errors).
   - Focused & domain regressions via `python tests/run_regression_suite.py --godot godot_console.exe --jobs 4 --fail-on-output-error --lifecycle-correctness --pattern <domain>` (0 failures, 0 lifecycle failures).
6. **Unsampled Release re-benchmark & restore**: Build Release, run the same workload, compare timing, thread-allocated bytes and GC collection deltas, then restore the Debug files in `finally` with SHA-256 verification.
7. **Re-profile after major shifts**: Because eliminating one bottleneck (e.g., native interop + GC STW) shifts the next bottleneck dramatically (e.g., to `HasClearTargetLine` or residual `UTF32Encoding` / `StringName` allocations), capture a fresh PerfView ETW trace before starting the next round.
