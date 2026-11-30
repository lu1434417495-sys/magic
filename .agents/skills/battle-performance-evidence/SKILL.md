---
name: battle-performance-evidence
description: Analyze battle-runtime performance, PerfView ETW mixed-stack traces, dotnet-trace flamegraphs, benchmark evidence, hot paths, and C# line or branch coverage for this Godot 4.6 repository. Use when the user asks for performance-only analysis, profiling, PerfView capture or parsing, benchmark comparison, allocation or pathfinding cost review, iterative battle optimization, coverage percentages, Cobertura recovery, current dirty-worktree coverage, or whether a runner PASS proves production coverage. Keep analysis read-only unless implementation is explicitly authorized.
---

# Battle Performance Evidence

Build an evidence chain before proposing optimization or reporting coverage. Never present a historical artifact, another worktree, an unverified `UNMANAGED_CODE_TIME` bucket, or a passing runner as current proof.

## Workflow

1. Establish provenance.
- Read `docs/design/project_context_units.md` and select the owning battle context units, normally CU-15, CU-16, and CU-19.
- Capture the actual checkout path, HEAD, branch, dirty state, and relevant changed files.
- Distinguish source checkout, compiled assembly (`assembly_sha256`, `assembly_mvid`, `configuration`), loaded `GodotSharp.dll` (`Api\Debug` vs `Api\Release`), benchmark process, coverage instrumented source, report path, and remote CI.
- When the user says performance-only, remain read-only. Ask before editing even when an optimization looks straightforward.

2. Choose the evidence lane.
- Use a focused regression (`--fail-on-output-error --lifecycle-correctness`) for correctness, CoW isolation, and behavioral parity.
- Use the **unsampled** Release `run_battle_ai_large_scale_50x50_benchmark.cs` for wall time and layer timings. Its JSON records main-thread bytes in `runs_meta[].total_allocated_bytes` and collections in `gc_gen0_delta`, `gc_gen1_delta` and `gc_gen2_delta` on each run. The console reports allocation in KiB.
- Use **PerfView ETW mixed-stack profiling** (preferred over `dotnet-trace` alone) to separate real hardware CPU (`Managed:magic`, `Managed:BCL`, `Managed:GodotSharp`, `Native:coreclr/jit`, `Native:godot.exe`, `Native:OS/Kernel`), exact GC STW pauses, and `GCAllocationTick` allocation sites.
- Use `dotnet-trace` only as a zero-admin supplement; always cross-check `release.nettrace` `GCSuspendEE` events before attributing `UNMANAGED_CODE_TIME` to native C++ execution, and never sum leaf percentages from a `1/2000`-pruned HTML flamegraph.
- Use formal battle simulation only when explicitly requested; it is not routine performance validation.
- Use Cobertura or another instrumented report for line/branch coverage. A runner PASS is not coverage.

3. Establish a baseline and profile before diagnosing. For source-only analysis, inspect current callers and label performance hypotheses as unmeasured; do not automatically run a benchmark.
- Record command, configuration, assembly SHA-256/MVID, sample size, warmup, process lifetime, scenario, seed policy, iteration limit, and whether the run completed normally.
- When deploying a Release build into `.godot\mono\temp\bin\Debug\` for headless Godot, back up and swap **all three files** (`magic.dll`, `magic.pdb`, `magic.runtimeconfig.json`), verify SHA-256, and restore Debug in `finally`.
- For PerfView ETW capture (Administrator PowerShell required) and offline parsing (non-admin):
  - Capture: `powershell -ExecutionPolicy Bypass -File .agents/skills/battle-performance-evidence/scripts/capture_perfview_battle.ps1 -BuildRelease -OutDir <external-dir>`
  - Parse: `dotnet run --project .agents/skills/battle-performance-evidence/scripts/perfview_etw_analyzer/perfview_etw_analyzer.csproj -c Release -- <trace.etl.zip> --symbol-dir .godot/mono/temp/bin/Release`
- Measure the full user-visible cost and the suspected layer metric. Do not declare an improvement from a narrow layer metric when total AI-turn or command cost regresses.
- Read [references/performance-investigation.md](references/performance-investigation.md) for hot-path and parity gates, and [references/perfview-etw-profiling.md](references/perfview-etw-profiling.md) for the PerfView ETW capture/parsing workflow, `Api\Debug\GodotSharp.dll` caveat, and custom-engine decision gate.

4. Audit coverage provenance when coverage is part of the request; skip this lane for a timing-only investigation.
- Search the current checkout, Git history, sibling worktrees, and existing artifacts before concluding that no coverage workflow exists.
- Re-instrument the current source when the user asks for current dirty-worktree coverage.
- Parse a Cobertura report with:

```powershell
python .agents/skills/battle-performance-evidence/scripts/summarize_cobertura.py <report.xml> --repo-root . --include-prefix scripts/systems/battle/
```

- If checkout metadata has a Git ownership error for a trusted checkout, use the [process-scoped checkout setting](../mixed-worktree-delivery/references/mixed-worktree-protocol.md#git-checkout-ownership) and rerun.
- Read [references/coverage-provenance.md](references/coverage-provenance.md) before reporting percentages.

5. Execute iterative optimization rounds (only when implementation is authorized).
- Follow the evidence-driven loop in [references/perfview-etw-profiling.md](references/perfview-etw-profiling.md#latest-iterative-optimization-loop):
  1. Confirm hotspots from PerfView ETW hardware CPU + `GCAllocationTick` + `SuspendForGC` STW (check whether `Native:godot.exe` is actually significant before considering a custom symbol-bearing Godot engine).
  2. Apply strictly logic-equivalent fixes (CoW read-only enumeration, pure C# validated cloning, compile-time `static readonly StringName` constants, `StringName.IsEmpty`, zero-boxing value views, per-battle instance caches — never static dynamic `StringName` caches).
  3. Verify `dotnet build magic.csproj` (Debug, 0 warnings/0 errors), `Magic.ContentJsonValidation.Cli.csproj` (`CONTENT_JSON_OFFLINE`), and affected regression suites with `--fail-on-output-error --lifecycle-correctness` (0 failures, 0 lifecycle failures).
  4. Compare timing, main-thread allocation and GC counts on matched unsampled Release runs, then restore Debug.
  5. Re-profile with PerfView ETW before the next round because hotspot structure shifts substantially after each round.

6. Compare like with like and report the result.
- Keep scenario, workload, build configuration, diagnostic flags, sampling attachment state, and sample scale fixed (or explicitly flag sampling/RNG differences).
- Preserve algorithm ordering and tie-breaking unless the intended behavior change is explicit.
- Treat bounded early-window diagnostics, mid/endgame windows, timed-out runs, unfinished simulations, and moving-source binaries as separate evidence classes.
- Separate confirmed bottlenecks, inferred bottlenecks, rejected hypotheses, and unmeasured areas (never guess C++ internal breakdown from managed interop entry names).
- Report benchmark evidence, ETW/profiling evidence, correctness/lifecycle evidence, and coverage evidence independently.
- Name the exact authorization still needed before implementation when the task was analysis-only.

## Guardrails

- Do not optimize preview by sharing mutable live state or skipping CoW write isolation when mutation is possible.
- Do not cache dynamic runtime `StringName` instances in `static` fields (use per-battle instance caches to respect GodotSharp lifecycle teardown).
- Do not present `dotnet-trace` `UNMANAGED_CODE_TIME` as pure native C++ time without checking `.nettrace` `GCSuspendEE` STW overlap or verifying with PerfView ETW hardware sampling.
- Do not infer production relevance from a file's coverage percentage without checking current callers.
- Do not report an aggregate percentage without numerator, denominator, filters, and report provenance.
- Do not use a historical Cobertura report as a current dirty-worktree measurement.
- Do not store `.etl`, `.etl.zip`, `.etlx`, or `.nettrace` files inside the repository.
- Do not add benchmark or battle-simulation runners to the routine full regression suite.
- Do not update `docs/design/project_context_units.md` for a measurement-only finding or a micro-optimization that leaves ownership/read sets unchanged.

## Resources

- `scripts/capture_perfview_battle.ps1`: elevated PerfView ETW mixed-stack capture script with synchronized Release `.dll`/`.pdb`/`.runtimeconfig.json` deployment, stdout trigger alignment, and guaranteed Debug restoration.
- `scripts/perfview_etw_analyzer/`: offline (non-admin) .NET 8 TraceEvent analyzer for `.etl.zip`/`.etl`/`.etlx` reporting module provenance (`Api\Debug\GodotSharp.dll`, native PDB check), GC STW, hardware CPU layers/subtrees, `Native:godot.exe` attribution, `UTF32Encoding` callers, and `GCAllocationTick` hotspots.
- `scripts/summarize_cobertura.py`: read-only filtered Cobertura summary with report hash and optional checkout facts.
- `references/perfview-etw-profiling.md`: PerfView ETW mixed-stack capture/parsing guide, `dotnet-trace` caveats, custom-engine decision gate, and iterative optimization loop.
- `references/performance-investigation.md`: baseline, hot-path, equivalence, and measurement checklist.
- `references/coverage-provenance.md`: coverage source classification and reporting contract.
