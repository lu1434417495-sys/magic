using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using Path = System.IO.Path;

public partial class run_battle_ai_large_scale_50x50_benchmark : LifecycleTestSceneTree
{
    private const string ScenarioId = "large_scale_50x50_120u";
    private const int MapWidth = 50;
    private const int MapHeight = 50;
    private const int ExpectedUnitCount = 120;
    private const int ExpectedRegularUnitCount = 72;
    private const int ExpectedComplexUnitCount = 48;
    private const int SectorCount = 3;
    private const int ActionThreshold = 120;
    private const int TimelineTicksPerStep = 1;
    private const int TimelineTuPerTick = 5;
    private const int DefaultWarmupAiTurns = 16;
    private const int DefaultMaxAiTurns = 80;
    private const int DefaultMeasuredRuns = 1;
    private const int DefaultMaxIterations = 20000;
    private const int DefaultTopHotspots = 20;
    private const int MaxIdleLoops = 25;
    private const int FixtureVersion = 3;
    private const string MutationGuardAbortProcessSetting = "battle_ai/fail_loud_abort_process";

    private static readonly int[] SectorBaseYs = { 5, 20, 35 };

    private static readonly StringName BrainMeleeAggressor = "melee_aggressor";
    private static readonly StringName BrainRangedSuppressor = "ranged_suppressor";
    private static readonly StringName BrainMageController = "mage_controller";
    private static readonly StringName BrainFrontlineBulwark = "frontline_bulwark";
    private static readonly StringName BrainHealerController = "healer_controller";

    private static readonly StringName SkillBasicAttack = "basic_attack";
    private static readonly StringName SkillBasicMeditation = "basic_meditation";
    private static readonly StringName SkillCharge = "charge";
    private static readonly StringName SkillHeavyStrike = "warrior_heavy_strike";
    private static readonly StringName SkillArmorBreakSlash = "warrior_armor_break_slash";
    private static readonly StringName SkillTaunt = "warrior_taunt";
    private static readonly StringName SkillGuard = "warrior_guard";
    private static readonly StringName SkillSuppressiveFire = "archer_suppressive_fire";
    private static readonly StringName SkillPinningShot = "archer_pinning_shot";
    private static readonly StringName SkillFireball = "mage_fireball";
    private static readonly StringName SkillChainLightning = "mage_chain_lightning";
    private static readonly StringName SkillRimeBurst = "mage_rime_burst";
    private static readonly StringName SkillSandstorm = "mage_sandstorm";
    private static readonly StringName SkillBlink = "mage_blink";
    private static readonly StringName SkillGustOfWind = "mage_gust_of_wind";
    private static readonly StringName SkillGlacialPrison = "mage_glacial_prison";
    private static readonly StringName SkillIceLance = "mage_ice_lance";
    private static readonly StringName SkillPrismaticSphere = "mage_prismatic_sphere";
    private static readonly StringName BarrierProfilePrismaticSphere = "prismatic_sphere";

    private static readonly StringName[] RegularMeleeSkills =
    {
        SkillCharge,
        SkillHeavyStrike,
        SkillBasicAttack,
    };

    private static readonly StringName[] RegularRangedSkills =
    {
        SkillSuppressiveFire,
        SkillPinningShot,
        SkillBasicAttack,
    };

    private static readonly StringName[] ComplexArchmageSkills =
    {
        SkillFireball,
        SkillChainLightning,
        SkillRimeBurst,
        SkillSandstorm,
        SkillBlink,
        SkillGustOfWind,
    };

    private static readonly StringName[] ComplexBulwarkSkills =
    {
        SkillCharge,
        SkillTaunt,
        SkillArmorBreakSlash,
        SkillHeavyStrike,
        SkillGuard,
    };

    private static readonly StringName[] ComplexWeaverSkills =
    {
        SkillGlacialPrison,
        SkillIceLance,
        SkillRimeBurst,
        SkillSandstorm,
        SkillBasicAttack,
    };

    private static readonly StringName[] TrackedTraceLayers =
    {
        "advance:choose_command",
        "advance:create_ai_context",
        "advance:bind_ai_helpers",
        "movement:distance_band_path_targets",
        "movement_query_setup:rebuild_snapshot",
        "preview:skill",
        "build_skill_score_input",
        "build_action_score_input",
        "build_unit_action_plan",
    };

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(RunDeferred);
    }

    private void RunDeferred()
    {
        int exitCode = 1;
        try
        {
            exitCode = Run();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("AI large-scale 50x50 benchmark", exitCode));
        }
    }

    private int Run()
    {
        string seedText = ReadStringEnvironment("AI_LARGE_BENCH_FIXED_SEED", "");
        long? fixedSeed = null;
        if (seedText.Length > 0)
        {
            if (!long.TryParse(seedText, out long seed) || seed <= 0)
                throw new ArgumentException("AI_LARGE_BENCH_FIXED_SEED must be a positive integer.");
            fixedSeed = seed;
        }
        int warmupAiTurns = Math.Max(
            ReadIntEnvironment("AI_LARGE_BENCH_WARMUP_AI_TURNS", DefaultWarmupAiTurns),
            0
        );
        int maxAiTurns = Math.Max(
            ReadIntEnvironment("AI_LARGE_BENCH_MAX_AI_TURNS", DefaultMaxAiTurns),
            1
        );
        int measuredRuns = Math.Max(
            ReadIntEnvironment("AI_LARGE_BENCH_MEASURED_RUNS", DefaultMeasuredRuns),
            1
        );
        int maxIterations = ReadIntEnvironment(
            "AI_LARGE_BENCH_MAX_ITERATIONS",
            DefaultMaxIterations
        );
        if (maxIterations <= 0)
            maxIterations = int.MaxValue;
        int topHotspots = Math.Max(
            ReadIntEnvironment("AI_LARGE_BENCH_TOP_HOTSPOTS", DefaultTopHotspots),
            1
        );
        bool aiMutationGuardEnabled = ReadBoolEnvironment(
            "AI_LARGE_BENCH_MUTATION_GUARD_ENABLED",
            false
        );
        bool aiMutationGuardAbortProcess = ReadBoolEnvironment(
            "AI_LARGE_BENCH_MUTATION_GUARD_ABORT_PROCESS",
            ReadBoolEnvironment("AI_MUTATION_GUARD_ABORT_PROCESS", false)
        );
        ProjectSettings.SetSetting(
            MutationGuardAbortProcessSetting,
            aiMutationGuardAbortProcess
        );
        string outputPath = ResolveOptionalOutputPath();
        GDictionary assembly = string.IsNullOrEmpty(outputPath)
            ? null
            : AiBenchmarkDecisionEvidence.DescribeAssembly(AiBenchmarkDecisionEvidence.FullMode);

        ConsoleProcessOutput.WriteStandard(
            $"[AiLargeBench] config scenario={ScenarioId} map={MapWidth}x{MapHeight} ({MapWidth * MapHeight} cells) "
                + $"entities={ExpectedUnitCount} (regular={ExpectedRegularUnitCount}, complex={ExpectedComplexUnitCount}) "
                + $"completion_policy=bounded_ai_turns_diagnostic warmup_ai_turns={warmupAiTurns} "
                + $"max_ai_turns={maxAiTurns} measured_runs={measuredRuns} max_iterations={maxIterations} "
                + $"ai_mutation_guard={aiMutationGuardEnabled} top_hotspots={topHotspots} "
                + $"output={(string.IsNullOrEmpty(outputPath) ? "<none>" : outputPath)}"
        );

        if (warmupAiTurns > 0)
        {
            using var probeAttachment = BattleAiDecisionProbe.Attach(new BattleAiDecisionProbe());
            RunResult warmupResult = RunPass(
                maxAiTurns: warmupAiTurns,
                maxIterations: maxIterations,
                measured: false,
                aiMutationGuardEnabled: aiMutationGuardEnabled,
                fixedSeed: fixedSeed
            );
            ConsoleProcessOutput.WriteStandard(
                $"[AiLargeBench]   warmup: ai_decisions={warmupResult.AiDecisions} "
                    + $"(regular={warmupResult.RegularDecisionCount}, complex={warmupResult.ComplexDecisionCount}) "
                    + $"barriers={warmupResult.ActiveBarrierCount} terrain_cells={warmupResult.ActiveTerrainFieldCells} "
                    + $"final_tu={warmupResult.FinalTu} iterations={warmupResult.Iterations} "
                    + $"termination={warmupResult.TerminationReason} elapsed={warmupResult.ElapsedSeconds:F2}s"
            );
            if (_test.Failures.Count > 0 || warmupResult.TerminationReason == "fixture_contract_invalid")
                return 1;
        }

        var measuredResults = new List<RunResult>(measuredRuns);
        var probe = new BattleAiDecisionProbe();
        for (int runIndex = 0; runIndex < measuredRuns; runIndex++)
        {
            using var probeAttachment = BattleAiDecisionProbe.Attach(probe);
            RunResult runResult = RunPass(
                maxAiTurns: maxAiTurns,
                maxIterations: maxIterations,
                measured: true,
                aiMutationGuardEnabled: aiMutationGuardEnabled,
                fixedSeed: fixedSeed
            );
            measuredResults.Add(runResult);
            ConsoleProcessOutput.WriteStandard(
                $"[AiLargeBench]   measured {runIndex + 1}/{measuredRuns}: ai_decisions={runResult.AiDecisions} "
                    + $"(regular={runResult.RegularDecisionCount}, complex={runResult.ComplexDecisionCount}) "
                    + $"barriers={runResult.ActiveBarrierCount} terrain_cells={runResult.ActiveTerrainFieldCells} "
                    + $"final_tu={runResult.FinalTu} iterations={runResult.Iterations} "
                    + $"termination={runResult.TerminationReason} winner={runResult.WinnerFactionId} "
                    + $"factions={FormatFactionTerminalMetrics(runResult.FactionTerminalMetrics)} "
                    + $"gc_gen0/1/2={runResult.GcGen0Delta}/{runResult.GcGen1Delta}/{runResult.GcGen2Delta} "
                    + $"movement_rebuilds={runResult.MovementCacheDiagnostics.SnapshotRebuildCount} "
                    + $"path_cache={runResult.MovementCacheDiagnostics.PathTargetCacheHitCount}/{runResult.MovementCacheDiagnostics.PathTargetCacheMissCount} "
                    + $"actor_workspace={runResult.MovementCacheDiagnostics.ActorPathWorkspaceBuildCount}/{runResult.MovementCacheDiagnostics.ActorPathWorkspaceReuseCount}/{runResult.MovementCacheDiagnostics.ActorPathWorkspaceEntryCount} "
                    + $"elapsed={runResult.ElapsedSeconds:F2}s"
            );
            if (_test.Failures.Count > 0 || runResult.TerminationReason == "fixture_contract_invalid")
                return 1;
        }

        AggregateSummary aggregate = AggregateMeasuredRuns(measuredResults);
        if (aggregate.RegularChooseStats.CallCount <= 0 || aggregate.ComplexChooseStats.CallCount <= 0)
        {
            _test.Fail(
                $"Large-scale benchmark must cover both regular and complex AI decisions "
                    + $"(regular={aggregate.RegularChooseStats.CallCount}, complex={aggregate.ComplexChooseStats.CallCount})."
            );
            return 1;
        }
        if (!aggregate.TraceBalanced)
        {
            _test.Fail("AiTraceRecorder stack imbalance detected during large-scale benchmark.");
            return 1;
        }

        EmitSummaryReport(aggregate, topHotspots);

        if (!string.IsNullOrEmpty(outputPath))
        {
            GDictionary reportDoc = BuildJsonReport(
                aggregate,
                warmupAiTurns,
                maxAiTurns,
                measuredRuns,
                maxIterations,
                aiMutationGuardEnabled,
                aiMutationGuardAbortProcess,
                topHotspots,
                probe,
                assembly,
                fixedSeed
            );
            if (!AiBaselineDiff.WriteBaseline(outputPath, reportDoc))
            {
                ConsoleProcessOutput.WriteFailure(
                    $"[AiLargeBench] failed to write JSON summary at {outputPath}"
                );
                return 1;
            }
            ConsoleProcessOutput.WriteStandard(
                $"[AiLargeBench] wrote JSON summary {outputPath}"
            );
        }

        return 0;
    }

    private RunResult RunPass(
        int maxAiTurns,
        int maxIterations,
        bool measured,
        bool aiMutationGuardEnabled,
        long? fixedSeed
    )
    {
        ulong startMsec = Time.GetTicksMsec();
        AiTraceRecorder regularRecorder = null;
        AiTraceRecorder complexRecorder = null;
        BattleState state = null;
        GameSession gameSession = null;
        BattleRuntimeModule runtime = null;

        try
        {
            if (fixedSeed is long seed)
            {
                GD.Seed((ulong)seed);
                TrueRandomSeedService.ConfigureDeterministicForTests(seed);
            }
            gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameContentCatalog catalog = gameSession.GetContentCatalogTyped();
            runtime = new BattleRuntimeModule();
            runtime.setup(
                skill_definitions: catalog.GetSkillDefinitionsTyped(),
                enemy_templates: catalog.GetEnemyTemplateDefinitions(),
                enemy_ai_brains: catalog.GetEnemyAiBrainDefinitions(),
                item_defs: catalog.GetItemDefsTyped(),
                skill_catalog: catalog.GetSkillCatalogTyped(),
                battle_special_profile_view: catalog.GetBattleSpecialProfileView(),
                trait_defs: catalog.GetTraitDefsTyped(),
                equipment_ability_bindings: catalog.GetEquipmentAbilityBindingDefinitionsTyped(),
                barrier_profile_definitions: catalog.GetBarrierProfileDefinitionsTyped()
            );
            runtime._ai_service.MutationGuardMode = aiMutationGuardEnabled
                ? BattleAiMutationGuardMode.FullSnapshotDiagnostic
                : BattleAiMutationGuardMode.Disabled;

            if (!ValidateProductionCatalogContracts(catalog))
            {
                return InvalidFixtureResult(startMsec);
            }

            state = BuildLargeBattleState();
            Dictionary<StringName, UnitTier> unitTiers = new();
            List<BattleUnitState> barrierCasters = new();
            List<BattleUnitState> terrainCasters = new();
            if (
                !PopulateRoster(
                    runtime,
                    state,
                    catalog,
                    unitTiers,
                    barrierCasters,
                    terrainCasters
                )
            )
            {
                return InvalidFixtureResult(startMsec);
            }

            runtime.SetupStateForTests(state);
            runtime._initialize_unit_trait_hooks();
            runtime._timeline_driver.InitializeUnitActionThresholds();
            StaggerInitialActionProgress(state, unitTiers);
            runtime._battle_rating_system.InitializeBattleRatingStats();
            runtime._fate_runtime.BeginBattle(runtime.calamity_by_member_id);
            runtime._initialize_battle_metrics();

            if (!InstallActiveBarriersAndTerrainFields(runtime, state, catalog, barrierCasters, terrainCasters))
            {
                return InvalidFixtureResult(startMsec);
            }

            state.PhaseKind = BattlePhaseKind.TimelineRunning;
            state.active_unit_id = "";
            state.ModalStateKind = BattleModalStateKind.None;
            state.attack_roll_nonce = 0;

            runtime._build_ai_action_plans();

            if (measured)
            {
                regularRecorder = new AiTraceRecorder();
                regularRecorder.SetEventCaptureEnabled(false);
                regularRecorder.SetSampleCaptureEnabled(true);
                complexRecorder = new AiTraceRecorder();
                complexRecorder.SetEventCaptureEnabled(false);
                complexRecorder.SetSampleCaptureEnabled(true);
            }

            var executionLoop = new BattleSimExecutionLoop();
            string journalPath = measured
                ? ReadStringEnvironment("AI_LARGE_BENCH_JOURNAL_FILE", "")
                : "";
            using var journal = string.IsNullOrEmpty(journalPath)
                ? null
                : new BattleLargeScaleJournal(
                    journalPath, state, runtime.GetBattleMetricsTyped(),
                    Math.Max(1, ReadIntEnvironment("AI_LARGE_BENCH_STALEMATE_TU", 2000)),
                    Math.Max(1, ReadIntEnvironment("AI_LARGE_BENCH_STALEMATE_DECISIONS", 1024)));
            var regularStepUsecSamples = new List<long>();
            var complexStepUsecSamples = new List<long>();
            var regularAllocSamples = new List<long>();
            var complexAllocSamples = new List<long>();

            int gen0Before = GC.CollectionCount(0);
            int gen1Before = GC.CollectionCount(1);
            int gen2Before = GC.CollectionCount(2);
            long totalAllocBefore = GC.GetAllocatedBytesForCurrentThread();

            int iterations = 0;
            int idleLoops = 0;
            int timelineSteps = 0;
            int aiDecisions = 0;
            int regularDecisions = 0;
            int complexDecisions = 0;
            int progressInterval = measured ? ReadIntEnvironment("AI_LARGE_BENCH_PROGRESS_EVERY", 0) : 0;
            int lastReportedDecision = 0;

            while (iterations < maxIterations && aiDecisions < maxAiTurns)
            {
                if (state.PhaseKind == BattlePhaseKind.BattleEnded)
                    break;

                iterations++;
                int previousTu = state.timeline.current_tu;
                BattlePhaseKind previousPhase = state.PhaseKind;
                StringName previousActiveUnitId = state.active_unit_id;
                int previousLogCount = state.log_entries.Count;

                bool isAiActingStep = false;
                UnitTier activeTier = UnitTier.Regular;
                if (state.PhaseKind == BattlePhaseKind.UnitActing)
                {
                    BattleUnitState activeUnit = state.GetUnit(state.active_unit_id);
                    if (activeUnit == null || !activeUnit.IsAlive())
                    {
                        _test.Fail(
                            $"{ScenarioId}: invalid active unit {state.active_unit_id} at TU={state.timeline.current_tu}"
                        );
                        break;
                    }
                    if (activeUnit.ControlModeKind == BattleUnitControlMode.Ai)
                    {
                        isAiActingStep = true;
                        unitTiers.TryGetValue(activeUnit.unit_id, out activeTier);
                    }
                }

                long decisionAllocBefore = 0L;
                ulong decisionStartUsec = 0UL;
                if (measured && isAiActingStep)
                {
                    AiTraceRecorder.SetInstance(
                        activeTier == UnitTier.Complex ? complexRecorder : regularRecorder
                    );
                    decisionAllocBefore = GC.GetAllocatedBytesForCurrentThread();
                    decisionStartUsec = Time.GetTicksUsec();
                }
                else
                {
                    AiTraceRecorder.SetInstance(null);
                }

                BattleEventBatch batch = executionLoop.AdvanceStep(
                    runtime,
                    state,
                    "wait",
                    TimelineTicksPerStep
                );

                if (measured && isAiActingStep)
                {
                    ulong decisionElapsedUsec = Time.GetTicksUsec() - decisionStartUsec;
                    long decisionAllocBytes = Math.Max(
                        GC.GetAllocatedBytesForCurrentThread() - decisionAllocBefore,
                        0L
                    );
                    AiTraceRecorder.SetInstance(null);
                    if (IsAiDecisionBatch(batch))
                    {
                        aiDecisions++;
                        if (activeTier == UnitTier.Complex)
                        {
                            complexDecisions++;
                            complexStepUsecSamples.Add((long)decisionElapsedUsec);
                            complexAllocSamples.Add(decisionAllocBytes);
                        }
                        else
                        {
                            regularDecisions++;
                            regularStepUsecSamples.Add((long)decisionElapsedUsec);
                            regularAllocSamples.Add(decisionAllocBytes);
                        }
                    }
                }
                else if (isAiActingStep && IsAiDecisionBatch(batch))
                {
                    aiDecisions++;
                    if (activeTier == UnitTier.Complex)
                        complexDecisions++;
                    else
                        regularDecisions++;
                }

                if (state.timeline.current_tu != previousTu)
                    timelineSteps++;

                if (progressInterval > 0 && aiDecisions - lastReportedDecision >= progressInterval)
                {
                    lastReportedDecision = aiDecisions;
                    var factions = CaptureFactionTerminalMetrics(state, runtime.GetBattleMetricsTyped());
                    ConsoleProcessOutput.WriteStandard($"[AiLargeBench] progress decisions={aiDecisions} "
                        + $"tu={state.timeline.current_tu} factions={FormatFactionTerminalMetrics(factions)}");
                }

                if (journal != null)
                {
                    bool wasTracing = journal.TraceActive;
                    journal.RecordStep(iterations, aiDecisions, batch, runtime.GetAiTurnTracesTyped());
                    runtime.ClearAiTurnTraces();
                    if (wasTracing != journal.TraceActive)
                    {
                        runtime.SetAiTraceEnabled(journal.TraceActive);
                        runtime.AiCommandSubmissionObserver = journal.TraceActive
                            ? journal.RecordSubmission
                            : null;
                    }
                    if (journal.HasDetailedSample)
                        break;
                }

                bool madeProgress =
                    state.timeline.current_tu != previousTu
                    || state.PhaseKind != previousPhase
                    || state.active_unit_id != previousActiveUnitId
                    || state.log_entries.Count != previousLogCount;
                if (madeProgress)
                {
                    idleLoops = 0;
                }
                else
                {
                    idleLoops++;
                    if (idleLoops >= MaxIdleLoops)
                    {
                        _test.Fail(
                            $"{ScenarioId}: stalled at TU={state.timeline.current_tu} phase={state.phase}"
                        );
                        break;
                    }
                }
            }

            AiTraceRecorder.SetInstance(null);
            int gen0Delta = GC.CollectionCount(0) - gen0Before;
            int gen1Delta = GC.CollectionCount(1) - gen1Before;
            int gen2Delta = GC.CollectionCount(2) - gen2Before;
            long totalAllocBytes = Math.Max(
                GC.GetAllocatedBytesForCurrentThread() - totalAllocBefore,
                0L
            );

            Dictionary<string, RawTraceMetric> regularTrace = ExtractAllTraceMetrics(regularRecorder);
            Dictionary<string, RawTraceMetric> complexTrace = ExtractAllTraceMetrics(complexRecorder);

            bool battleEnded = state.PhaseKind == BattlePhaseKind.BattleEnded;
            string terminationReason = battleEnded
                ? "battle_ended"
                : journal?.HasDetailedSample == true
                    ? "stalemate_detailed_sample_complete"
                : idleLoops >= MaxIdleLoops
                    ? "idle_stall"
                    : aiDecisions >= maxAiTurns
                        ? "bounded_ai_turns_reached"
                        : "iteration_budget";
            journal?.Finish(iterations, aiDecisions, terminationReason);
            IReadOnlyList<FactionTerminalMetrics> factionTerminalMetrics =
                CaptureFactionTerminalMetrics(state, runtime.GetBattleMetricsTyped());

            return new RunResult
            {
                RegularTraceMetrics = regularTrace,
                ComplexTraceMetrics = complexTrace,
                RegularStepUsecSamples = regularStepUsecSamples,
                ComplexStepUsecSamples = complexStepUsecSamples,
                RegularAllocByteSamples = regularAllocSamples,
                ComplexAllocByteSamples = complexAllocSamples,
                GcGen0Delta = gen0Delta,
                GcGen1Delta = gen1Delta,
                GcGen2Delta = gen2Delta,
                TotalAllocatedBytes = totalAllocBytes,
                AiDecisions = aiDecisions,
                RegularDecisionCount = regularDecisions,
                ComplexDecisionCount = complexDecisions,
                ActiveBarrierCount = state.LayeredBarrierFieldCount,
                ActiveTerrainFieldCells = CountActiveTimedTerrainFieldCells(state),
                Iterations = iterations,
                TimelineSteps = timelineSteps,
                FinalTu = state.timeline.current_tu,
                BattleEnded = battleEnded,
                TerminationReason = terminationReason,
                WinnerFactionId = state.winner_faction_id.ToString(),
                FactionTerminalMetrics = factionTerminalMetrics,
                MovementCacheDiagnostics = runtime.GetAiMovementQueryCacheDiagnostics(),
                TraceBalanced =
                    (regularRecorder == null || regularRecorder.AssertBalanced())
                    && (complexRecorder == null || complexRecorder.AssertBalanced()),
                TraceTruncated =
                    (regularRecorder != null && regularRecorder.IsTruncated())
                    || (complexRecorder != null && complexRecorder.IsTruncated()),
                ElapsedSeconds = (Time.GetTicksMsec() - startMsec) / 1000.0,
            };
        }
        finally
        {
            if (fixedSeed.HasValue)
                TrueRandomSeedService.ClearDeterministicForTests();
            AiTraceRecorder.SetInstance(null);
            BattleTestFixture.DisposeBattleFixture(runtime, state);
            gameSession?.Dispose();
        }
    }

    private static bool IsAiDecisionBatch(BattleEventBatch batch)
    {
        return batch != null
            && batch.LogLinesTyped.Count > 0
            && batch.LogLinesTyped[0].StartsWith("AI[", StringComparison.Ordinal);
    }

    private static IReadOnlyList<FactionTerminalMetrics> CaptureFactionTerminalMetrics(
        BattleState state,
        BattleMetricsState metrics
    )
    {
        var aliveByFaction = new Dictionary<string, int>(StringComparer.Ordinal);
        var factionIds = new HashSet<string>(StringComparer.Ordinal);
        if (metrics != null)
        {
            foreach (string factionId in metrics.Factions.Keys)
                factionIds.Add(factionId);
        }
        foreach (BattleUnitState unit in state.Units())
        {
            string factionId = unit.faction_id.ToString();
            factionIds.Add(factionId);
            if (unit.IsAlive())
                aliveByFaction[factionId] = aliveByFaction.GetValueOrDefault(factionId) + 1;
        }

        return factionIds
            .OrderBy(factionId => factionId, StringComparer.Ordinal)
            .Select(factionId =>
            {
                BattleMetricEntry entry = metrics?.Factions.GetValueOrDefault(factionId);
                return new FactionTerminalMetrics(
                    factionId,
                    entry?.TotalDamageTaken ?? 0,
                    entry?.DeathCount ?? 0,
                    aliveByFaction.GetValueOrDefault(factionId)
                );
            })
            .ToArray();
    }

    private static string FormatFactionTerminalMetrics(
        IReadOnlyList<FactionTerminalMetrics> factionTerminalMetrics
    ) => string.Join(
        ",",
        factionTerminalMetrics.Select(metrics =>
            $"{metrics.FactionId}(actual_damage_taken={metrics.ActualDamageTaken},deaths={metrics.DeathCount},alive={metrics.AliveCount})"
        )
    );

    private static RunResult InvalidFixtureResult(ulong startMsec) =>
        new()
        {
            TerminationReason = "fixture_contract_invalid",
            ElapsedSeconds = (Time.GetTicksMsec() - startMsec) / 1000.0,
        };

    private bool ValidateProductionCatalogContracts(GameContentCatalog catalog)
    {
        IReadOnlyDictionary<StringName, SkillDefinition> skills = catalog.GetSkillDefinitionsTyped();
        IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> brains = catalog.GetEnemyAiBrainDefinitions();
        IReadOnlyDictionary<StringName, ItemDefinition> items = catalog.GetItemDefsTyped();
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
            catalog.GetEquipmentAbilityBindingDefinitionsTyped();
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barriers =
            catalog.GetBarrierProfileDefinitionsTyped();

        bool valid = true;

        StringName[] requiredBrains =
        {
            BrainMeleeAggressor,
            BrainRangedSuppressor,
            BrainMageController,
            BrainFrontlineBulwark,
            BrainHealerController,
        };
        foreach (StringName brainId in requiredBrains)
        {
            if (brains == null || !brains.ContainsKey(brainId))
            {
                _test.Fail($"Large-scale benchmark missing production AI brain '{brainId}'.");
                valid = false;
            }
        }

        StringName[] requiredSkills =
        {
            SkillBasicAttack,
            SkillCharge,
            SkillHeavyStrike,
            SkillArmorBreakSlash,
            SkillTaunt,
            SkillGuard,
            SkillSuppressiveFire,
            SkillPinningShot,
            SkillFireball,
            SkillChainLightning,
            SkillRimeBurst,
            SkillSandstorm,
            SkillBlink,
            SkillGustOfWind,
            SkillGlacialPrison,
            SkillIceLance,
            SkillPrismaticSphere,
        };
        foreach (StringName skillId in requiredSkills)
        {
            if (skills == null || !skills.TryGetValue(skillId, out SkillDefinition skillDef) || skillDef?.CombatProfile == null)
            {
                _test.Fail($"Large-scale benchmark missing production skill '{skillId}'.");
                valid = false;
            }
        }

        StringName[] requiredItems =
        {
            "armor_flame_mage_head",
            "armor_flame_mage_hands",
            "armor_abyss_gazer_head",
            "armor_abyss_gazer_body",
            "acc_abyss_gazer_cloak",
            "acc_abyss_gazer_necklace",
            "acc_abyss_gazer_badge",
            "armor_iron_bulwark_head",
            "armor_iron_bulwark_body",
            "armor_iron_bulwark_hands",
            "armor_iron_bulwark_feet",
            "acc_iron_bulwark_cloak_9",
            "acc_iron_bulwark_ring_1_9",
            "armor_frost_warden_feet",
            "acc_phoenix_rebirth_ring_2",
        };
        foreach (StringName itemId in requiredItems)
        {
            if (items == null || !items.ContainsKey(itemId))
            {
                _test.Fail($"Large-scale benchmark missing production item '{itemId}'.");
                valid = false;
            }
        }

        StringName[] requiredBindings =
        {
            "binding.equipment.flame_mage.head",
            "binding.equipment.flame_mage.hands",
            "binding.equipment.abyss_gazer.head",
            "binding.equipment.abyss_gazer.body",
            "binding.equipment.abyss_gazer.cloak",
            "binding.equipment.abyss_gazer.necklace",
            "binding.equipment.abyss_gazer.badge",
            "iron_bulwark_head_critical_downgrade",
            "iron_bulwark_body_formation",
            "iron_bulwark_hands_raise_guard",
            "iron_bulwark_feet_control_immunity",
            "iron_bulwark_cloak_defense",
            "iron_bulwark_ring_1_stand_and_wall",
            "iron_bulwark_8_hold_the_line",
            "binding.gear_set.frost_warden.10.frost_dragon",
            "binding.phoenix_rebirth.ash_ring.fire",
        };
        foreach (StringName bindingId in requiredBindings)
        {
            if (bindings == null || !bindings.ContainsKey(bindingId))
            {
                _test.Fail($"Large-scale benchmark missing production equipment ability binding '{bindingId}'.");
                valid = false;
            }
        }

        if (
            barriers == null
            || !barriers.TryGetValue(BarrierProfilePrismaticSphere, out BarrierProfileDefinition barrierProfile)
            || barrierProfile == null
            || barrierProfile.Layers.Count != 7
        )
        {
            _test.Fail(
                $"Large-scale benchmark expects 7-layer barrier profile '{BarrierProfilePrismaticSphere}' in production catalog."
            );
            valid = false;
        }

        return valid;
    }

    private static BattleState BuildLargeBattleState()
    {
        var state = new BattleState
        {
            battle_id = new StringName($"ai_large_bench_{ScenarioId}"),
            phase = "timeline_running",
            map_size = new Vector2I(MapWidth, MapHeight),
            terrain_profile_id = "default",
            timeline = new BattleTimelineState
            {
                tu_per_tick = TimelineTuPerTick,
                frozen = false,
            },
        };
        state.InitializeObjective(BattleEliminationObjectiveDefinition.Instance);
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new GDictionary { ["world_step"] = 0 }
            )
        );

        for (int y = 0; y < MapHeight; y++)
        {
            for (int x = 0; x < MapWidth; x++)
            {
                Vector2I coord = new(x, y);
                ResolveTerrainCell(x, y, out BattleTerrainKind terrainKind, out int baseHeight);
                var cell = new BattleCellState
                {
                    coord = coord,
                    base_terrain = BattleTerrainRules.ToStringName(terrainKind),
                    base_height = baseHeight,
                    height_offset = 0,
                };
                cell.RecalculateRuntimeValues();
                state.SetCell(coord, cell);
            }
        }

        state.RebuildCellColumns();
        return state;
    }

    private static void ResolveTerrainCell(
        int x,
        int y,
        out BattleTerrainKind terrainKind,
        out int baseHeight
    )
    {
        // Keep all spawn rectangles (x in [18..31], y in [5..45]) flat Land height 4 so 1x1 and 2x2
        // units always place cleanly without height-delta violations.
        bool inCentralSpawnBand = x >= 18 && x <= 31 && y >= 5 && y <= 45;
        if (inCentralSpawnBand)
        {
            bool inMidfieldGap =
                (x == 24 || x == 25) && ((y >= 16 && y <= 19) || (y >= 31 && y <= 34));
            terrainKind = inMidfieldGap
                ? ((x + y) % 2 == 0 ? BattleTerrainKind.Forest : BattleTerrainKind.Mud)
                : BattleTerrainKind.Land;
            baseHeight = 4;
            return;
        }

        // Elevated tactical ridges along outer flanks (step height 1 from central plain).
        bool onElevatedFlank =
            ((x >= 8 && x <= 14) || (x >= 35 && x <= 41)) && y >= 8 && y <= 41;
        baseHeight = onElevatedFlank ? 5 : 4;

        if ((x <= 5 || x >= 44) && ((x + y) % 3 == 0))
            terrainKind = BattleTerrainKind.Forest;
        else if ((y <= 3 || y >= 46) && (x >= 16 && x <= 33))
            terrainKind = (x % 2 == 0) ? BattleTerrainKind.Mud : BattleTerrainKind.ShallowWater;
        else if (onElevatedFlank && ((x + y) % 4 == 0))
            terrainKind = BattleTerrainKind.Forest;
        else if (y >= 16 && y <= 19 && (x >= 15 && x <= 17 || x >= 32 && x <= 34))
            terrainKind = BattleTerrainKind.Snow;
        else
            terrainKind = BattleTerrainKind.Land;
    }

    private bool PopulateRoster(
        BattleRuntimeModule runtime,
        BattleState state,
        GameContentCatalog catalog,
        Dictionary<StringName, UnitTier> unitTiers,
        List<BattleUnitState> barrierCasters,
        List<BattleUnitState> terrainCasters
    )
    {
        int failuresBefore = _test.Failures.Count;
        bool contractsValid = true;
        int regularCount = 0;
        int complexCount = 0;
        var validatedArchetypes = new HashSet<string>(StringComparer.Ordinal);
        BattlePracticeFrozenHeader meditation = ResolveRosterMeditation(catalog.GetPracticeDefinitionsTyped());
        if (meditation == null)
            return false;

        for (int sector = 0; sector < SectorCount; sector++)
        {
            int baseY = SectorBaseYs[sector];
            for (int side = 0; side < 2; side++)
            {
                bool isEnemy = side == 1;
                string sideTag = isEnemy ? "e" : "p";
                StringName factionId = isEnemy ? "enemy" : "player";

                // 3 Complex Bulwark Vanguards per side per sector (2x 2x2 Large + 1x 1x1 Medium)
                for (int i = 0; i < 3; i++)
                {
                    bool isLarge = i < 2;
                    bool hasPermafrostAura = (sector + i) % 2 == 0;
                    Vector2I coord = isEnemy
                        ? new Vector2I(26, baseY + (i == 0 ? 1 : i == 1 ? 5 : 9))
                        : new Vector2I(isLarge ? 22 : 23, baseY + (i == 0 ? 1 : i == 1 ? 5 : 9));

                    BattleUnitState bulwark = BuildComplexBulwark(
                        new StringName($"bench_s{sector}_{sideTag}_bulwark_{i}"),
                        $"S{sector} {(isEnemy ? "Enemy" : "Player")} Bulwark {i + 1}",
                        factionId,
                        coord,
                        isLarge,
                        hasPermafrostAura
                    );
                    contractsValid &= ConfigureAndValidateArchetype(
                        runtime,
                        bulwark,
                        "complex_bulwark",
                        meditation,
                        validatedArchetypes,
                        expectedWeaponFamily: "sword"
                    );
                    AddUnitToState(runtime, state, bulwark, isEnemy);
                    unitTiers[bulwark.unit_id] = UnitTier.Complex;
                    complexCount++;
                }

                // 3 Complex Archmages per side per sector (6 skills + flame_mage & abyss_gazer equipment)
                for (int i = 0; i < 3; i++)
                {
                    Vector2I coord = new(isEnemy ? 29 : 20, baseY + (i == 0 ? 1 : i == 1 ? 5 : 9));
                    BattleUnitState archmage = BuildComplexArchmage(
                        new StringName($"bench_s{sector}_{sideTag}_archmage_{i}"),
                        $"S{sector} {(isEnemy ? "Enemy" : "Player")} Archmage {i + 1}",
                        factionId,
                        coord
                    );
                    contractsValid &= ConfigureAndValidateArchetype(
                        runtime,
                        archmage,
                        "complex_archmage",
                        meditation,
                        validatedArchetypes
                    );
                    AddUnitToState(runtime, state, archmage, isEnemy);
                    unitTiers[archmage.unit_id] = UnitTier.Complex;
                    complexCount++;

                    // Select midfield Archmages to anchor the 3 active 7-layer prismatic spheres
                    if ((sector == 1 && i == 1) || (sector == 0 && !isEnemy && i == 1))
                    {
                        barrierCasters.Add(archmage);
                    }
                    // Select 4 Archmages across all 3 sectors to own active timed terrain fields
                    if ((sector == 0 && i == 0) || (sector == 2 && i == 0))
                    {
                        terrainCasters.Add(archmage);
                    }
                }

                // 2 Complex Frost Weavers per side per sector (5 skills + abyss_gazer & phoenix ash ring)
                for (int i = 0; i < 2; i++)
                {
                    Vector2I coord = new(isEnemy ? 30 : 19, baseY + (i == 0 ? 3 : 7));
                    BattleUnitState weaver = BuildComplexWeaver(
                        new StringName($"bench_s{sector}_{sideTag}_weaver_{i}"),
                        $"S{sector} {(isEnemy ? "Enemy" : "Player")} Weaver {i + 1}",
                        factionId,
                        coord
                    );
                    contractsValid &= ConfigureAndValidateArchetype(
                        runtime,
                        weaver,
                        "complex_weaver",
                        meditation,
                        validatedArchetypes
                    );
                    AddUnitToState(runtime, state, weaver, isEnemy);
                    unitTiers[weaver.unit_id] = UnitTier.Complex;
                    complexCount++;

                    if (sector == 1 && i == 0)
                    {
                        terrainCasters.Add(weaver);
                    }
                }

                // 6 Regular Melee units per side per sector (3 basic skills + steel_longsword)
                for (int i = 0; i < 6; i++)
                {
                    Vector2I coord = new(isEnemy ? 28 : 21, baseY + i * 2);
                    BattleUnitState melee = BuildRegularMelee(
                        new StringName($"bench_s{sector}_{sideTag}_melee_{i}"),
                        $"S{sector} {(isEnemy ? "Enemy" : "Player")} Melee {i + 1}",
                        factionId,
                        coord
                    );
                    contractsValid &= ConfigureAndValidateArchetype(
                        runtime,
                        melee,
                        "regular_melee",
                        meditation,
                        validatedArchetypes,
                        expectedWeaponFamily: "sword"
                    );
                    AddUnitToState(runtime, state, melee, isEnemy);
                    unitTiers[melee.unit_id] = UnitTier.Regular;
                    regularCount++;
                }

                // 6 Regular Ranged units per side per sector (3 basic skills + ash_longbow)
                for (int i = 0; i < 6; i++)
                {
                    Vector2I coord = new(isEnemy ? 31 : 18, baseY + i * 2);
                    BattleUnitState ranged = BuildRegularRanged(
                        new StringName($"bench_s{sector}_{sideTag}_ranged_{i}"),
                        $"S{sector} {(isEnemy ? "Enemy" : "Player")} Ranged {i + 1}",
                        factionId,
                        coord
                    );
                    contractsValid &= ConfigureAndValidateArchetype(
                        runtime,
                        ranged,
                        "regular_ranged",
                        meditation,
                        validatedArchetypes,
                        expectedWeaponFamily: "bow"
                    );
                    AddUnitToState(runtime, state, ranged, isEnemy);
                    unitTiers[ranged.unit_id] = UnitTier.Regular;
                    regularCount++;
                }
            }
        }

        _test.Eq(regularCount, ExpectedRegularUnitCount, "Regular unit count must match fixture contract.");
        _test.Eq(complexCount, ExpectedComplexUnitCount, "Complex unit count must match fixture contract.");
        _test.Eq(
            state.UnitCount,
            ExpectedUnitCount,
            "Total placed dynamic entities must be 120."
        );
        return contractsValid && _test.Failures.Count == failuresBefore;
    }

    private BattlePracticeFrozenHeader ResolveRosterMeditation(PracticeCatalogDefinition catalog)
    {
        if (catalog == null || !catalog.Methods.TryGetValue(SkillBasicMeditation, out var method)
            || method.DefaultSlotAffixIds.Count == 0 || method.UnlockLevels.FirstOrDefault(-1) != 0
            || !catalog.Affixes.TryGetValue(method.DefaultSlotAffixIds[0], out var affix))
        {
            _test.Fail("The benchmark requires the production basic meditation method and its level-zero affix.");
            return null;
        }

        return new BattlePracticeFrozenHeader(
            method.SkillId, "", false, false, 1UL << (int)affix.Kind, 0, PrimalAspectKind.None,
            method.RecoveryPercent);
    }

    private bool InstallActiveBarriersAndTerrainFields(
        BattleRuntimeModule runtime,
        BattleState state,
        GameContentCatalog catalog,
        IReadOnlyList<BattleUnitState> barrierCasters,
        IReadOnlyList<BattleUnitState> terrainCasters
    )
    {
        IReadOnlyDictionary<StringName, SkillDefinition> skills = catalog.GetSkillDefinitionsTyped();
        SkillDefinition prismaticSkill = skills[SkillPrismaticSphere];
        CombatEffectDefinition barrierEffect = prismaticSkill.CombatProfile.EffectDefinitions
            .FirstOrDefault(e => e != null && e.EffectKind == BattleEffectKind.LayeredBarrier);
        if (barrierEffect == null)
        {
            _test.Fail($"Production skill '{SkillPrismaticSphere}' is missing its layered_barrier effect.");
            return false;
        }

        using var setupBatch = new BattleEventBatch();
        int appliedBarriers = 0;
        foreach (BattleUnitState caster in barrierCasters)
        {
            BattleLayeredBarrierApplyResult result =
                runtime._layered_barrier_service.ApplyLayeredBarrierEffectResult(
                    caster,
                    caster,
                    prismaticSkill,
                    barrierEffect,
                    setupBatch
                );
            if (!result.Applied)
            {
                _test.Fail(
                    $"Failed to apply 7-layer barrier for {caster.unit_id}: error={result.ErrorCode}"
                );
                return false;
            }
            appliedBarriers++;
        }

        SkillDefinition rimeSkill = skills[SkillRimeBurst];
        CombatEffectDefinition rimeFieldEffect = ResolveTerrainEffect(rimeSkill, skillLevel: 3);
        SkillDefinition sandSkill = skills[SkillSandstorm];
        CombatEffectDefinition sandFieldEffect = ResolveTerrainEffect(sandSkill, skillLevel: 3);
        if (rimeFieldEffect == null || sandFieldEffect == null)
        {
            _test.Fail("Production terrain field skills (mage_rime_burst / mage_sandstorm) are missing terrain_effect definitions.");
            return false;
        }

        if (terrainCasters.Count < 6)
        {
            _test.Fail($"Expected at least 6 terrain casters, got {terrainCasters.Count}.");
            return false;
        }

        // Install 4 timed terrain field patches across the midfield engagement corridors
        // (including stacked frost + sandstorm overlap cells).
        var patchSpecs = new (BattleUnitState Caster, SkillDefinition Skill, CombatEffectDefinition Effect, List<Vector2I> Coords)[]
        {
            (
                terrainCasters[0],
                rimeSkill,
                rimeFieldEffect,
                BuildRectCoords(24, 6, 25, 14)
            ),
            (
                terrainCasters[1],
                sandSkill,
                sandFieldEffect,
                BuildRectCoords(24, 11, 25, 15)
            ),
            (
                terrainCasters[4],
                sandSkill,
                sandFieldEffect,
                BuildRectCoords(24, 21, 25, 29)
            ),
            (
                terrainCasters[2],
                rimeSkill,
                rimeFieldEffect,
                BuildRectCoords(24, 36, 25, 44)
            ),
        };

        foreach (var patch in patchSpecs)
        {
            BattleGroundTerrainEffectsResult terrainResult =
                runtime._ground_effect_service._apply_ground_terrain_effects_result(
                    patch.Caster,
                    patch.Skill,
                    new[] { patch.Effect },
                    patch.Coords,
                    setupBatch
                );
            if (!terrainResult.Applied)
            {
                _test.Fail(
                    $"Failed to apply timed terrain field '{patch.Effect.TerrainEffectId}' for {patch.Caster.unit_id}."
                );
                return false;
            }
        }

        if (state.LayeredBarrierFieldCount < appliedBarriers || appliedBarriers < 2)
        {
            _test.Fail(
                $"Expected at least 2 active 7-layer barrier instances, got {state.LayeredBarrierFieldCount}."
            );
            return false;
        }
        int activeTerrainCells = CountActiveTimedTerrainFieldCells(state);
        if (activeTerrainCells < 30)
        {
            _test.Fail(
                $"Expected at least 30 cells covered by active timed terrain fields, got {activeTerrainCells}."
            );
            return false;
        }
        return true;
    }

    private static CombatEffectDefinition ResolveTerrainEffect(SkillDefinition skill, int skillLevel)
    {
        if (skill?.CombatProfile?.EffectDefinitions == null)
            return null;
        return skill.CombatProfile.EffectDefinitions.FirstOrDefault(e =>
                e != null
                && e.EffectKind == BattleEffectKind.TerrainEffect
                && e.IsUnlockedAtSkillLevel(skillLevel)
                && e.DurationTu > 0
                && e.TickIntervalTu > 0
            )
            ?? skill.CombatProfile.EffectDefinitions.FirstOrDefault(e =>
                e != null
                && e.EffectKind == BattleEffectKind.TerrainEffect
                && e.DurationTu > 0
                && e.TickIntervalTu > 0
            );
    }

    private static List<Vector2I> BuildRectCoords(int xMin, int yMin, int xMax, int yMax)
    {
        var coords = new List<Vector2I>((xMax - xMin + 1) * (yMax - yMin + 1));
        for (int y = yMin; y <= yMax; y++)
        {
            for (int x = xMin; x <= xMax; x++)
                coords.Add(new Vector2I(x, y));
        }
        return coords;
    }

    private static int CountActiveTimedTerrainFieldCells(BattleState state)
    {
        if (state == null)
            return 0;
        int count = 0;
        for (int y = 0; y < state.map_size.Y; y++)
        {
            for (int x = 0; x < state.map_size.X; x++)
            {
                BattleCellState cell = state.GetCell(new Vector2I(x, y));
                if (cell != null && cell.timed_terrain_effects.Count > 0)
                    count++;
            }
        }
        return count;
    }

    private static void StaggerInitialActionProgress(
        BattleState state,
        IReadOnlyDictionary<StringName, UnitTier> unitTiers
    )
    {
        // Interleave Complex and Regular units across 5 early readiness waves [116, 111, 106, 101, 96]
        // so that even bounded runs (e.g. 60-120 AI decisions) exercise both tiers evenly across
        // all 3 battle sectors while active barriers (120 TU) and terrain fields (40-60 TU) remain live.
        var regularUnits = new List<BattleUnitState>();
        var complexUnits = new List<BattleUnitState>();
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            if (unit == null)
                continue;
            if (unitTiers.TryGetValue(unit.unit_id, out UnitTier tier) && tier == UnitTier.Complex)
                complexUnits.Add(unit);
            else
                regularUnits.Add(unit);
        }

        AssignWaves(complexUnits);
        AssignWaves(regularUnits);
    }

    private static void AssignWaves(List<BattleUnitState> units)
    {
        const int waveCount = 5;
        for (int i = 0; i < units.Count; i++)
        {
            int wave = i % waveCount;
            int initialProgress = ActionThreshold - 4 - (wave * TimelineTuPerTick);
            units[i].SetActionProgressTyped(Math.Clamp(initialProgress, 0, ActionThreshold - 1));
        }
    }

    private static BattleUnitState BuildRegularMelee(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord
    )
    {
        BattleUnitState unit = CreateBaseAiUnit(
            unitId,
            displayName,
            factionId,
            coord,
            BrainMeleeAggressor,
            hpMax: 220,
            mpMax: 120,
            staminaMax: 160,
            auraMax: 120,
            ap: 2,
            movePoints: 4,
            attackBonus: 14,
            armorClass: 18,
            baseStat: 14,
            skillIds: RegularMeleeSkills,
            skillLevel: 1
        );
        ApplyLongswordProjection(unit);
        return unit;
    }

    private static BattleUnitState BuildRegularRanged(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord
    )
    {
        BattleUnitState unit = CreateBaseAiUnit(
            unitId,
            displayName,
            factionId,
            coord,
            BrainRangedSuppressor,
            hpMax: 190,
            mpMax: 120,
            staminaMax: 160,
            auraMax: 120,
            ap: 2,
            movePoints: 4,
            attackBonus: 14,
            armorClass: 17,
            baseStat: 14,
            skillIds: RegularRangedSkills,
            skillLevel: 1
        );
        ApplyLongbowProjection(unit);
        return unit;
    }

    private static BattleUnitState BuildComplexArchmage(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord
    )
    {
        BattleUnitState unit = CreateBaseAiUnit(
            unitId,
            displayName,
            factionId,
            coord,
            BrainMageController,
            hpMax: 280,
            mpMax: 500,
            staminaMax: 140,
            auraMax: 120,
            ap: 3,
            movePoints: 4,
            attackBonus: 16,
            armorClass: 18,
            baseStat: 18,
            skillIds: ComplexArchmageSkills,
            skillLevel: 3
        );
        unit.SetUnarmedWeaponProjectionTyped();

        var equipment = new EquipmentState();
        var sources = new List<BattleEquipmentAbilitySourceState>();
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "head",
            itemId: "armor_flame_mage_head",
            bindingId: "binding.equipment.flame_mage.head"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "hands",
            itemId: "armor_flame_mage_hands",
            bindingId: "binding.equipment.flame_mage.hands"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "body",
            itemId: "armor_abyss_gazer_body",
            bindingId: "binding.equipment.abyss_gazer.body"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "cloak",
            itemId: "acc_abyss_gazer_cloak",
            bindingId: "binding.equipment.abyss_gazer.cloak"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "badge",
            itemId: "acc_abyss_gazer_badge",
            bindingId: "binding.equipment.abyss_gazer.badge"
        );
        unit.SetEquipmentView(equipment);
        unit.ReplaceEquipmentAbilityProjectionTyped(
            sources,
            Array.Empty<BattleTemporalProgressModifierState>()
        );
        return unit;
    }

    private static BattleUnitState BuildComplexBulwark(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord,
        bool isLarge,
        bool hasPermafrostAura
    )
    {
        BattleUnitState unit = CreateBaseAiUnit(
            unitId,
            displayName,
            factionId,
            coord,
            BrainFrontlineBulwark,
            hpMax: isLarge ? 420 : 320,
            mpMax: 160,
            staminaMax: 200,
            auraMax: 160,
            ap: 3,
            movePoints: 4,
            attackBonus: 17,
            armorClass: 21,
            baseStat: 18,
            skillIds: ComplexBulwarkSkills,
            skillLevel: 3
        );
        if (isLarge)
            unit.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
        ApplyLongswordProjection(unit);

        var equipment = new EquipmentState();
        var sources = new List<BattleEquipmentAbilitySourceState>();
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "head",
            itemId: "armor_iron_bulwark_head",
            bindingId: "iron_bulwark_head_critical_downgrade"
        );
        StringName bodyInstanceId = EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "body",
            itemId: "armor_iron_bulwark_body",
            bindingId: "iron_bulwark_body_formation"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "hands",
            itemId: "armor_iron_bulwark_hands",
            bindingId: "iron_bulwark_hands_raise_guard"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "cloak",
            itemId: "acc_iron_bulwark_cloak_9",
            bindingId: "iron_bulwark_cloak_defense"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "ring_1",
            itemId: "acc_iron_bulwark_ring_1_9",
            bindingId: "iron_bulwark_ring_1_stand_and_wall"
        );
        sources.Add(
            new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = new StringName($"{unitId}:set:iron_bulwark_8"),
                EquipmentDefId = "armor_iron_bulwark_body",
                SourceEquipmentInstanceId = bodyInstanceId,
                GearSetId = "iron_bulwark_set",
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold,
                AbilityIds = new List<StringName> { "iron_bulwark_8_hold_the_line" },
            }
        );

        if (hasPermafrostAura)
        {
            StringName feetInstanceId = new StringName($"eq_{unitId}_feet");
            equipment.SetEquippedEntry(
                "feet",
                "armor_frost_warden_feet",
                new[] { new StringName("feet") },
                EquipmentInstanceState.CreateInstance("armor_frost_warden_feet", feetInstanceId)
            );
            sources.Add(
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = new StringName($"{unitId}:set:frost_warden_10"),
                    EquipmentDefId = "armor_frost_warden_feet",
                    SourceEquipmentInstanceId = feetInstanceId,
                    GearSetId = "frost_warden_set",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold,
                    AbilityIds = new List<StringName>
                    {
                        "binding.gear_set.frost_warden.10.frost_dragon",
                    },
                }
            );
        }
        else
        {
            EquipWithAbility(
                equipment,
                sources,
                unitId,
                slotId: "feet",
                itemId: "armor_iron_bulwark_feet",
                bindingId: "iron_bulwark_feet_control_immunity"
            );
        }

        unit.SetEquipmentView(equipment);
        unit.ReplaceEquipmentAbilityProjectionTyped(
            sources,
            Array.Empty<BattleTemporalProgressModifierState>()
        );
        return unit;
    }

    private static BattleUnitState BuildComplexWeaver(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord
    )
    {
        BattleUnitState unit = CreateBaseAiUnit(
            unitId,
            displayName,
            factionId,
            coord,
            BrainHealerController,
            hpMax: 260,
            mpMax: 420,
            staminaMax: 140,
            auraMax: 120,
            ap: 3,
            movePoints: 4,
            attackBonus: 15,
            armorClass: 18,
            baseStat: 16,
            skillIds: ComplexWeaverSkills,
            skillLevel: 3
        );
        unit.SetUnarmedWeaponProjectionTyped();

        var equipment = new EquipmentState();
        var sources = new List<BattleEquipmentAbilitySourceState>();
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "head",
            itemId: "armor_abyss_gazer_head",
            bindingId: "binding.equipment.abyss_gazer.head"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "necklace",
            itemId: "acc_abyss_gazer_necklace",
            bindingId: "binding.equipment.abyss_gazer.necklace"
        );
        EquipWithAbility(
            equipment,
            sources,
            unitId,
            slotId: "ring_2",
            itemId: "acc_phoenix_rebirth_ring_2",
            bindingId: "binding.phoenix_rebirth.ash_ring.fire"
        );
        unit.SetEquipmentView(equipment);
        unit.ReplaceEquipmentAbilityProjectionTyped(
            sources,
            Array.Empty<BattleTemporalProgressModifierState>()
        );
        return unit;
    }

    private static StringName EquipWithAbility(
        EquipmentState equipment,
        List<BattleEquipmentAbilitySourceState> sources,
        StringName unitId,
        StringName slotId,
        StringName itemId,
        StringName bindingId
    )
    {
        StringName instanceId = new StringName($"eq_{unitId}_{slotId}");
        equipment.SetEquippedEntry(
            slotId,
            itemId,
            new[] { slotId },
            EquipmentInstanceState.CreateInstance(itemId, instanceId)
        );
        sources.Add(
            new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = new StringName($"{unitId}:{slotId}:{bindingId}"),
                EquipmentDefId = itemId,
                SourceEquipmentInstanceId = instanceId,
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { bindingId },
            }
        );
        return instanceId;
    }

    private static BattleUnitState CreateBaseAiUnit(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord,
        StringName brainId,
        int hpMax,
        int mpMax,
        int staminaMax,
        int auraMax,
        int ap,
        int movePoints,
        int attackBonus,
        int armorClass,
        int baseStat,
        IReadOnlyList<StringName> skillIds,
        int skillLevel
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = displayName,
            faction_id = factionId,
            control_mode = "ai",
            ai_brain_id = brainId,
            ai_state_id = "",
        }.WithCombatResourcesForTest(
            hp: hpMax,
            mp: mpMax,
            stamina: staminaMax,
            aura: auraMax,
            ap: ap,
            movePoints: movePoints,
            isAlive: true
        );
        unit.SetBaseCognitionKindTyped(BattleCognitionKind.Sapient);
        unit.SetActionThresholdTyped(ActionThreshold);
        unit.SetAnchorCoord(coord);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));

        int modifier = (baseStat - 10) / 2;
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, baseStat);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StrengthModifier), modifier);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AgilityModifier), modifier);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ConstitutionModifier), modifier);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.PerceptionModifier), modifier);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.IntelligenceModifier), modifier);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.WillpowerModifier), modifier);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), hpMax);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), mpMax);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), staminaMax);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AuraMax), auraMax);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), ap);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), attackBonus);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), armorClass);
        unit.attribute_snapshot.SetValue(
            AttributeContentRules.MovePointCapacityBonus,
            Math.Max(movePoints - 2, 0)
        );

        unit.SetKnownActiveSkillIds(Array.Empty<StringName>());
        foreach (StringName skillId in skillIds ?? Array.Empty<StringName>())
        {
            unit.AddKnownActiveSkill(skillId);
            unit.SetKnownSkillLevelTyped(skillId, skillId == SkillBasicAttack ? 0 : skillLevel);
        }
        return unit;
    }

    private static void ApplyLongswordProjection(BattleUnitState unit)
    {
        unit?.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = BattleUnitState.ToStringName(
                    BattleWeaponProfileKind.Equipped
                ),
                weapon_item_id = "steel_longsword",
                weapon_profile_type_id = "longsword",
                weapon_range_type = "melee",
                weapon_family = "sword",
                weapon_current_grip = BattleUnitState.ToStringName(
                    BattleWeaponGripKind.OneHanded
                ),
                weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 10 },
                weapon_is_versatile = true,
                weapon_uses_two_hands = false,
                weapon_physical_damage_tag = "physical_slash",
            }
        );
    }

    private static void ApplyLongbowProjection(BattleUnitState unit)
    {
        unit?.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = BattleUnitState.ToStringName(
                    BattleWeaponProfileKind.Equipped
                ),
                weapon_item_id = "ash_longbow",
                weapon_profile_type_id = "longbow",
                weapon_range_type = "ranged",
                weapon_family = "bow",
                weapon_current_grip = BattleUnitState.ToStringName(
                    BattleWeaponGripKind.TwoHanded
                ),
                weapon_attack_range = 4,
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_uses_two_hands = true,
                weapon_physical_damage_tag = "physical_pierce",
            }
        );
    }

    private bool ConfigureAndValidateArchetype(
        BattleRuntimeModule runtime,
        BattleUnitState unit,
        string archetypeKey,
        BattlePracticeFrozenHeader meditation,
        HashSet<string> validatedArchetypes,
        StringName expectedWeaponFamily = default
    )
    {
        if (unit.attribute_snapshot.GetValue(AttributeService.MP_MAX) > 0)
        {
            unit.PracticeState.InitializeFrozen(meditation, startAuraActive: false);
            unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            BattlePracticeAffixRules.RefreshManaWaterline(unit);
        }
        if (!validatedArchetypes.Add(archetypeKey))
            return true;

        bool valid = true;
        if (expectedWeaponFamily != default && expectedWeaponFamily != "")
        {
            BattleWeaponProjectionValues weaponProjection =
                unit.GetWeaponProjectionReadViewTyped().Values;
            if (weaponProjection.Family != expectedWeaponFamily)
            {
                _test.Fail(
                    $"Archetype '{archetypeKey}' expects weapon family '{expectedWeaponFamily}', got '{weaponProjection.Family}'."
                );
                valid = false;
            }
        }

        BattleKnownActiveSkillReadView knownSkills = unit.GetKnownActiveSkillsViewTyped();
        for (int skillIndex = 0; skillIndex < knownSkills.Count; skillIndex++)
        {
            StringName skillId = knownSkills[skillIndex];
            SkillDefinition skillDef = runtime.GetSkillDefinitionTyped(skillId);
            if (skillDef?.CombatProfile == null)
            {
                _test.Fail($"Archetype '{archetypeKey}' skill '{skillId}' is missing runtime definition.");
                valid = false;
                continue;
            }
            if (
                !BattleRangeService.UnitMatchesRequiredWeaponFamilies(
                    unit,
                    skillDef.CombatProfile.RequiredWeaponFamilies
                )
            )
            {
                _test.Fail(
                    $"Archetype '{archetypeKey}' skill '{skillId}' rejects weapon projection on {unit.unit_id}."
                );
                valid = false;
            }
            BattleSkillCastBlockReasonKind blockReason = runtime._get_skill_cast_block_reason(
                unit,
                skillDef
            );
            if (BattleSkillCastBlockReasonKinds.IsBlocked(blockReason))
            {
                _test.Fail(
                    $"Archetype '{archetypeKey}' skill '{skillId}' is blocked on {unit.unit_id}: {BattleSkillCastBlockReasonKinds.ToTraceKey(blockReason)}."
                );
                valid = false;
            }
        }
        return valid;
    }

    private void AddUnitToState(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        bool isEnemy
    )
    {
        state.SetUnit(unit);
        if (isEnemy)
            state.enemy_unit_ids.Add(unit.unit_id);
        else
            state.ally_unit_ids.Add(unit.unit_id);

        if (!runtime._grid_service.PlaceUnit(state, unit, unit.GetAnchorCoord(), ignore_height: true))
        {
            _test.Fail(
                $"Large-scale benchmark unit {unit.unit_id} (size={unit.GetFootprintSize()}) could not be placed at {unit.GetAnchorCoord()}."
            );
        }
    }

    private static Dictionary<string, RawTraceMetric> ExtractAllTraceMetrics(AiTraceRecorder recorder)
    {
        var result = new Dictionary<string, RawTraceMetric>(StringComparer.Ordinal);
        if (recorder == null)
            return result;

        using GodotProjectionLease<GDictionary> statsLease = recorder.GetFuncStatsLease();
        GDictionary stats = statsLease?.Value;
        if (stats == null)
            return result;

        foreach (Variant key in stats.Keys)
        {
            StringName traceName = ProgressionDataUtils.to_string_name(key);
            if (traceName == "")
                continue;
            if (stats[key].VariantType != Variant.Type.Dictionary)
                continue;
            GDictionary row = stats[key].AsGodotDictionary();
            long[] samples =
                row.ContainsKey("samples") && row["samples"].VariantType == Variant.Type.PackedInt64Array
                    ? row["samples"].AsInt64Array()
                    : Array.Empty<long>();
            result[traceName.ToString()] = new RawTraceMetric
            {
                CallCount = DictLong(row, "ncalls"),
                SelfUsec = DictLong(row, "self_usec"),
                TotalUsec = DictLong(row, "total_usec"),
                MaxUsec = DictLong(row, "max_usec"),
                Samples = new List<long>(samples),
            };
        }
        return result;
    }

    private static AggregateSummary AggregateMeasuredRuns(IReadOnlyList<RunResult> runs)
    {
        var mergedRegularTrace = new Dictionary<string, RawTraceMetric>(StringComparer.Ordinal);
        var mergedComplexTrace = new Dictionary<string, RawTraceMetric>(StringComparer.Ordinal);
        var mergedOverallTrace = new Dictionary<string, RawTraceMetric>(StringComparer.Ordinal);

        var regularStepSamples = new List<long>();
        var complexStepSamples = new List<long>();
        var overallStepSamples = new List<long>();

        var regularAllocSamples = new List<long>();
        var complexAllocSamples = new List<long>();
        var overallAllocSamples = new List<long>();

        int totalAiDecisions = 0;
        int totalRegularDecisions = 0;
        int totalComplexDecisions = 0;
        int totalGen0 = 0;
        int totalGen1 = 0;
        int totalGen2 = 0;
        long totalAllocatedBytes = 0L;
        double totalElapsedSeconds = 0.0;
        bool traceBalanced = true;
        bool traceTruncated = false;
        int lastActiveBarriers = 0;
        int lastActiveTerrainCells = 0;
        BattleMovementQueryService.CacheDiagnostics lastMoveDiag = default;

        foreach (RunResult run in runs)
        {
            MergeTraceMaps(mergedRegularTrace, run.RegularTraceMetrics);
            MergeTraceMaps(mergedComplexTrace, run.ComplexTraceMetrics);
            MergeTraceMaps(mergedOverallTrace, run.RegularTraceMetrics);
            MergeTraceMaps(mergedOverallTrace, run.ComplexTraceMetrics);

            regularStepSamples.AddRange(run.RegularStepUsecSamples);
            complexStepSamples.AddRange(run.ComplexStepUsecSamples);
            overallStepSamples.AddRange(run.RegularStepUsecSamples);
            overallStepSamples.AddRange(run.ComplexStepUsecSamples);

            regularAllocSamples.AddRange(run.RegularAllocByteSamples);
            complexAllocSamples.AddRange(run.ComplexAllocByteSamples);
            overallAllocSamples.AddRange(run.RegularAllocByteSamples);
            overallAllocSamples.AddRange(run.ComplexAllocByteSamples);

            totalAiDecisions += run.AiDecisions;
            totalRegularDecisions += run.RegularDecisionCount;
            totalComplexDecisions += run.ComplexDecisionCount;
            totalGen0 += run.GcGen0Delta;
            totalGen1 += run.GcGen1Delta;
            totalGen2 += run.GcGen2Delta;
            totalAllocatedBytes += run.TotalAllocatedBytes;
            totalElapsedSeconds += run.ElapsedSeconds;
            traceBalanced &= run.TraceBalanced;
            traceTruncated |= run.TraceTruncated;
            lastActiveBarriers = run.ActiveBarrierCount;
            lastActiveTerrainCells = run.ActiveTerrainFieldCells;
            lastMoveDiag = run.MovementCacheDiagnostics;
        }

        var hotspots = new List<HotspotSummary>(mergedOverallTrace.Count);
        foreach (KeyValuePair<string, RawTraceMetric> entry in mergedOverallTrace)
        {
            hotspots.Add(
                new HotspotSummary(
                    entry.Key,
                    SummarizeTraceMetric(entry.Value),
                    entry.Value.SelfUsec
                )
            );
        }
        hotspots.Sort((left, right) => right.Stats.Total.CompareTo(left.Stats.Total));

        return new AggregateSummary
        {
            Runs = runs,
            RegularTrace = mergedRegularTrace,
            ComplexTrace = mergedComplexTrace,
            OverallTrace = mergedOverallTrace,
            RegularChooseStats = SummarizeTraceLookup(mergedRegularTrace, "advance:choose_command"),
            ComplexChooseStats = SummarizeTraceLookup(mergedComplexTrace, "advance:choose_command"),
            OverallChooseStats = SummarizeTraceLookup(mergedOverallTrace, "advance:choose_command"),
            RegularStepStats = SummarizeSamples(regularStepSamples),
            ComplexStepStats = SummarizeSamples(complexStepSamples),
            OverallStepStats = SummarizeSamples(overallStepSamples),
            RegularAllocStats = SummarizeSamples(regularAllocSamples),
            ComplexAllocStats = SummarizeSamples(complexAllocSamples),
            OverallAllocStats = SummarizeSamples(overallAllocSamples),
            Hotspots = hotspots,
            TotalAiDecisions = totalAiDecisions,
            TotalRegularDecisions = totalRegularDecisions,
            TotalComplexDecisions = totalComplexDecisions,
            GcGen0Delta = totalGen0,
            GcGen1Delta = totalGen1,
            GcGen2Delta = totalGen2,
            TotalAllocatedBytes = totalAllocatedBytes,
            TotalElapsedSeconds = totalElapsedSeconds,
            TraceBalanced = traceBalanced,
            TraceTruncated = traceTruncated,
            ActiveBarrierCount = lastActiveBarriers,
            ActiveTerrainFieldCells = lastActiveTerrainCells,
            LastMovementCacheDiagnostics = lastMoveDiag,
        };
    }

    private static void MergeTraceMaps(
        Dictionary<string, RawTraceMetric> target,
        IReadOnlyDictionary<string, RawTraceMetric> source
    )
    {
        if (source == null)
            return;
        foreach (KeyValuePair<string, RawTraceMetric> entry in source)
        {
            if (!target.TryGetValue(entry.Key, out RawTraceMetric existing))
            {
                existing = new RawTraceMetric();
                target[entry.Key] = existing;
            }
            existing.CallCount += entry.Value.CallCount;
            existing.SelfUsec += entry.Value.SelfUsec;
            existing.TotalUsec += entry.Value.TotalUsec;
            if (entry.Value.MaxUsec > existing.MaxUsec)
                existing.MaxUsec = entry.Value.MaxUsec;
            existing.Samples.AddRange(entry.Value.Samples);
        }
    }

    private static DistributionStats SummarizeTraceLookup(
        IReadOnlyDictionary<string, RawTraceMetric> traceMap,
        string spanName
    )
    {
        return traceMap != null && traceMap.TryGetValue(spanName, out RawTraceMetric metric)
            ? SummarizeTraceMetric(metric)
            : default;
    }

    private static DistributionStats SummarizeTraceMetric(RawTraceMetric metric)
    {
        if (metric == null || metric.CallCount <= 0)
            return default;
        if (metric.Samples.Count == 0)
        {
            long avg = metric.TotalUsec / Math.Max(metric.CallCount, 1L);
            return new DistributionStats(
                metric.CallCount,
                metric.TotalUsec,
                avg,
                0L,
                0L,
                metric.MaxUsec
            );
        }
        var sorted = new List<long>(metric.Samples);
        sorted.Sort();
        return new DistributionStats(
            metric.CallCount,
            metric.TotalUsec,
            metric.TotalUsec / Math.Max(metric.CallCount, 1L),
            Percentile(sorted, 0.50),
            Percentile(sorted, 0.95),
            Math.Max(metric.MaxUsec, sorted[^1])
        );
    }

    private static DistributionStats SummarizeSamples(IReadOnlyList<long> samples)
    {
        if (samples == null || samples.Count == 0)
            return default;
        var sorted = new List<long>(samples);
        sorted.Sort();
        long total = 0L;
        for (int i = 0; i < sorted.Count; i++)
            total += sorted[i];
        return new DistributionStats(
            sorted.Count,
            total,
            total / sorted.Count,
            Percentile(sorted, 0.50),
            Percentile(sorted, 0.95),
            sorted[^1]
        );
    }

    private static long Percentile(IReadOnlyList<long> sorted, double quantile)
    {
        if (sorted == null || sorted.Count == 0)
            return 0L;
        int index = Math.Clamp((int)(sorted.Count * quantile), 0, sorted.Count - 1);
        return sorted[index];
    }

    private static void EmitSummaryReport(AggregateSummary summary, int topHotspots)
    {
        ConsoleProcessOutput.WriteStandard(
            $"[AiLargeBench] SUMMARY (bounded_ai_turns_diagnostic) map={MapWidth}x{MapHeight} entities={ExpectedUnitCount} "
                + $"barriers={summary.ActiveBarrierCount} terrain_cells={summary.ActiveTerrainFieldCells} "
                + $"ai_decisions={summary.TotalAiDecisions} (regular={summary.TotalRegularDecisions}, complex={summary.TotalComplexDecisions}) "
                + $"elapsed={summary.TotalElapsedSeconds:F2}s"
        );
        ConsoleProcessOutput.WriteStandard(
            FormatTierTimingLine("regular_units.choose_command", summary.RegularChooseStats)
        );
        ConsoleProcessOutput.WriteStandard(
            FormatTierTimingLine("complex_units.choose_command", summary.ComplexChooseStats)
        );
        ConsoleProcessOutput.WriteStandard(
            FormatTierTimingLine("overall.choose_command", summary.OverallChooseStats)
        );
        ConsoleProcessOutput.WriteStandard(
            FormatTierTimingLine("regular_units.ai_step_total", summary.RegularStepStats)
        );
        ConsoleProcessOutput.WriteStandard(
            FormatTierTimingLine("complex_units.ai_step_total", summary.ComplexStepStats)
        );
        ConsoleProcessOutput.WriteStandard(
            FormatGcAllocLine("regular_units.gc_alloc", summary.RegularAllocStats)
        );
        ConsoleProcessOutput.WriteStandard(
            FormatGcAllocLine("complex_units.gc_alloc", summary.ComplexAllocStats)
        );
        ConsoleProcessOutput.WriteStandard(
            FormatGcAllocLine("overall.gc_alloc", summary.OverallAllocStats)
                + $" total_thread_alloc_kb={summary.TotalAllocatedBytes / 1024.0:F1} "
                + $"gen0_delta={summary.GcGen0Delta} gen1_delta={summary.GcGen1Delta} gen2_delta={summary.GcGen2Delta}"
        );

        ConsoleProcessOutput.WriteStandard("[AiLargeBench] KEY_LAYERS (regular vs complex vs overall):");
        foreach (StringName layerName in TrackedTraceLayers)
        {
            string key = layerName.ToString();
            DistributionStats reg = SummarizeTraceLookup(summary.RegularTrace, key);
            DistributionStats cpx = SummarizeTraceLookup(summary.ComplexTrace, key);
            DistributionStats all = SummarizeTraceLookup(summary.OverallTrace, key);
            ConsoleProcessOutput.WriteStandard(
                $"[AiLargeBench]   layer={key} "
                    + $"regular(calls={reg.CallCount}, avg={reg.Avg}us, p95={reg.P95}us) "
                    + $"complex(calls={cpx.CallCount}, avg={cpx.Avg}us, p95={cpx.P95}us) "
                    + $"overall(calls={all.CallCount}, avg={all.Avg}us, p50={all.P50}us, p95={all.P95}us, max={all.Max}us)"
            );
        }

        ConsoleProcessOutput.WriteStandard(
            $"[AiLargeBench] TOP_HOTSPOTS (top {Math.Min(topHotspots, summary.Hotspots.Count)} by total_usec):"
        );
        int limit = Math.Min(topHotspots, summary.Hotspots.Count);
        for (int i = 0; i < limit; i++)
        {
            HotspotSummary hotspot = summary.Hotspots[i];
            ConsoleProcessOutput.WriteStandard(
                $"[AiLargeBench]   #{i + 1:00} {hotspot.Name} "
                    + $"calls={hotspot.Stats.CallCount} total={hotspot.Stats.Total / 1000.0:F2}ms "
                    + $"self={hotspot.SelfUsec / 1000.0:F2}ms avg={hotspot.Stats.Avg}us "
                    + $"p50={hotspot.Stats.P50}us p95={hotspot.Stats.P95}us max={hotspot.Stats.Max}us"
            );
        }
    }

    private static string FormatTierTimingLine(string label, DistributionStats stats)
    {
        return $"[AiLargeBench]   {label}: call_count={stats.CallCount} "
            + $"avg_usec={stats.Avg} p50_usec={stats.P50} p95_usec={stats.P95} max_usec={stats.Max} "
            + $"total_ms={stats.Total / 1000.0:F2}";
    }

    private static string FormatGcAllocLine(string label, DistributionStats stats)
    {
        return $"[AiLargeBench]   {label}: decisions={stats.CallCount} "
            + $"avg_bytes={stats.Avg} ({stats.Avg / 1024.0:F1} KB) "
            + $"p50_bytes={stats.P50} p95_bytes={stats.P95} ({stats.P95 / 1024.0:F1} KB) "
            + $"max_bytes={stats.Max} ({stats.Max / 1024.0:F1} KB)";
    }

    private static GDictionary BuildJsonReport(
        AggregateSummary summary,
        int warmupAiTurns,
        int maxAiTurns,
        int measuredRuns,
        int maxIterations,
        bool aiMutationGuardEnabled,
        bool aiMutationGuardAbortProcess,
        int topHotspots,
        BattleAiDecisionProbe probe,
        GDictionary assembly,
        long? fixedSeed
    )
    {
        var trackedLayersDoc = new GDictionary();
        foreach (StringName layerName in TrackedTraceLayers)
        {
            string key = layerName.ToString();
            trackedLayersDoc[key] = new GDictionary
            {
                ["regular"] = ToTimingDict(SummarizeTraceLookup(summary.RegularTrace, key)),
                ["complex"] = ToTimingDict(SummarizeTraceLookup(summary.ComplexTrace, key)),
                ["overall"] = ToTimingDict(SummarizeTraceLookup(summary.OverallTrace, key)),
            };
        }

        var hotspotsArray = new GArray();
        int limit = Math.Min(topHotspots, summary.Hotspots.Count);
        for (int i = 0; i < limit; i++)
        {
            HotspotSummary hotspot = summary.Hotspots[i];
            GDictionary row = ToTimingDict(hotspot.Stats);
            row["name"] = hotspot.Name;
            row["self_usec"] = hotspot.SelfUsec;
            hotspotsArray.Add(row);
        }

        var runsMeta = new GArray();
        foreach (RunResult run in summary.Runs)
        {
            runsMeta.Add(
                new GDictionary
                {
                    ["ai_decisions"] = run.AiDecisions,
                    ["regular_decisions"] = run.RegularDecisionCount,
                    ["complex_decisions"] = run.ComplexDecisionCount,
                    ["iterations"] = run.Iterations,
                    ["timeline_steps"] = run.TimelineSteps,
                    ["final_tu"] = run.FinalTu,
                    ["battle_ended"] = run.BattleEnded,
                    ["termination_reason"] = run.TerminationReason,
                    ["winner_faction_id"] = run.WinnerFactionId,
                    ["faction_terminal_metrics"] = ToFactionTerminalMetricsDict(
                        run.FactionTerminalMetrics
                    ),
                    ["elapsed_seconds"] = run.ElapsedSeconds,
                    ["gc_gen0_delta"] = run.GcGen0Delta,
                    ["gc_gen1_delta"] = run.GcGen1Delta,
                    ["gc_gen2_delta"] = run.GcGen2Delta,
                    ["total_allocated_bytes"] = run.TotalAllocatedBytes,
                    ["active_barrier_count"] = run.ActiveBarrierCount,
                    ["active_terrain_field_cells"] = run.ActiveTerrainFieldCells,
                    ["movement_snapshot_rebuild_count"] =
                        run.MovementCacheDiagnostics.SnapshotRebuildCount,
                    ["movement_path_cache_hit_count"] =
                        run.MovementCacheDiagnostics.PathTargetCacheHitCount,
                    ["movement_path_cache_miss_count"] =
                        run.MovementCacheDiagnostics.PathTargetCacheMissCount,
                    ["movement_actor_workspace_build_count"] =
                        run.MovementCacheDiagnostics.ActorPathWorkspaceBuildCount,
                    ["movement_actor_workspace_reuse_count"] =
                        run.MovementCacheDiagnostics.ActorPathWorkspaceReuseCount,
                    ["movement_actor_workspace_entry_count"] =
                        run.MovementCacheDiagnostics.ActorPathWorkspaceEntryCount,
                }
            );
        }

        var scenarioDoc = new GDictionary
        {
            ["completion_policy"] = "bounded_ai_turns_diagnostic",
            ["map_size"] = $"{MapWidth}x{MapHeight}",
            ["cell_count"] = MapWidth * MapHeight,
            ["entity_count"] = ExpectedUnitCount,
            ["regular_entity_count"] = ExpectedRegularUnitCount,
            ["complex_entity_count"] = ExpectedComplexUnitCount,
            ["active_barrier_count"] = summary.ActiveBarrierCount,
            ["active_terrain_field_cells"] = summary.ActiveTerrainFieldCells,
            ["warmup_ai_turns"] = warmupAiTurns,
            ["max_ai_turns"] = maxAiTurns,
            ["measured_runs"] = measuredRuns,
            ["max_iterations"] = maxIterations,
            ["ai_decisions_total"] = summary.TotalAiDecisions,
            ["regular_decisions_total"] = summary.TotalRegularDecisions,
            ["complex_decisions_total"] = summary.TotalComplexDecisions,
            ["trace_balanced"] = summary.TraceBalanced,
            ["trace_truncated"] = summary.TraceTruncated,
            ["tiers"] = new GDictionary
            {
                ["regular"] = new GDictionary
                {
                    ["choose_command"] = ToTimingDict(summary.RegularChooseStats),
                    ["ai_step_total"] = ToTimingDict(summary.RegularStepStats),
                    ["gc_alloc_per_decision"] = ToAllocDict(summary.RegularAllocStats),
                },
                ["complex"] = new GDictionary
                {
                    ["choose_command"] = ToTimingDict(summary.ComplexChooseStats),
                    ["ai_step_total"] = ToTimingDict(summary.ComplexStepStats),
                    ["gc_alloc_per_decision"] = ToAllocDict(summary.ComplexAllocStats),
                },
                ["overall"] = new GDictionary
                {
                    ["choose_command"] = ToTimingDict(summary.OverallChooseStats),
                    ["ai_step_total"] = ToTimingDict(summary.OverallStepStats),
                    ["gc_alloc_per_decision"] = ToAllocDict(summary.OverallAllocStats),
                },
            },
            ["gc_summary"] = new GDictionary
            {
                ["gen0_delta"] = summary.GcGen0Delta,
                ["gen1_delta"] = summary.GcGen1Delta,
                ["gen2_delta"] = summary.GcGen2Delta,
                ["total_allocated_bytes"] = summary.TotalAllocatedBytes,
            },
            ["layers"] = trackedLayersDoc,
            ["hotspots"] = hotspotsArray,
            ["runs_meta"] = runsMeta,
            ["decision_probe"] = AiBenchmarkDecisionEvidence.DescribeSamples(probe),
        };

        var scenariosDoc = new GDictionary
        {
            [ScenarioId] = scenarioDoc,
        };

        GDictionary doc = AiBaselineDiff.BuildBaselineDoc(
            scenariosDoc,
            AiProfileCapture.ResolveGitCommit()
        );
        doc["fixture_version"] = FixtureVersion;
        doc["seed_policy"] = fixedSeed.HasValue ? "fixed_godot_and_battle_per_pass" : "default_random";
        if (fixedSeed is long seed)
            doc["fixed_seed"] = seed;
        doc["mp_meditation_method_id"] = SkillBasicMeditation.ToString();
        doc["assembly"] = assembly;
        doc["completion_policy"] = "bounded_ai_turns_diagnostic";
        doc["ai_mutation_guard_enabled"] = aiMutationGuardEnabled;
        doc["ai_mutation_guard_abort_process"] = aiMutationGuardAbortProcess;
        doc["measurement_note"] =
            "Bounded large-scale diagnostic benchmark (50x50 = 2500 cells, 120 AI entities: 72 regular + 48 complex high-tier with 5-6 skills, equipment abilities, 2x2 multi-tile units, 3 active 7-layer prismatic_sphere barriers, and 4 active timed terrain field patches). Distinct from full-battle ai_baseline.json.";
        return doc;
    }

    private static GDictionary ToTimingDict(DistributionStats stats) =>
        new()
        {
            ["call_count"] = stats.CallCount,
            ["total_usec"] = stats.Total,
            ["avg_usec"] = stats.Avg,
            ["p50_usec"] = stats.P50,
            ["p95_usec"] = stats.P95,
            ["max_usec"] = stats.Max,
        };

    private static GDictionary ToFactionTerminalMetricsDict(
        IReadOnlyList<FactionTerminalMetrics> factionTerminalMetrics
    )
    {
        var result = new GDictionary();
        foreach (FactionTerminalMetrics metrics in factionTerminalMetrics)
        {
            result[metrics.FactionId] = new GDictionary
            {
                ["actual_damage_taken"] = metrics.ActualDamageTaken,
                ["death_count"] = metrics.DeathCount,
                ["alive_count"] = metrics.AliveCount,
            };
        }
        return result;
    }

    private static GDictionary ToAllocDict(DistributionStats stats) =>
        new()
        {
            ["decision_count"] = stats.CallCount,
            ["total_bytes"] = stats.Total,
            ["avg_bytes"] = stats.Avg,
            ["p50_bytes"] = stats.P50,
            ["p95_bytes"] = stats.P95,
            ["max_bytes"] = stats.Max,
        };

    private static string ResolveOptionalOutputPath()
    {
        string raw = ReadStringEnvironment("AI_LARGE_BENCH_OUTPUT_FILE", "");
        if (string.IsNullOrEmpty(raw))
            return "";
        if (raw.StartsWith("res://", StringComparison.Ordinal) || raw.StartsWith("user://", StringComparison.Ordinal))
            return ProjectSettings.GlobalizePath(raw);
        return Path.GetFullPath(raw).Replace('\\', '/');
    }

    private static string ReadStringEnvironment(string name, string fallback)
    {
        string raw = OS.GetEnvironment(name).StripEdges();
        return string.IsNullOrEmpty(raw) ? fallback : raw;
    }

    private static int ReadIntEnvironment(string name, int fallback)
    {
        string raw = OS.GetEnvironment(name).StripEdges();
        return int.TryParse(raw, out int value) ? value : fallback;
    }

    private static bool ReadBoolEnvironment(string name, bool fallback)
    {
        string raw = OS.GetEnvironment(name).StripEdges().ToLowerInvariant();
        if (string.IsNullOrEmpty(raw))
            return fallback;
        return raw == "1" || raw == "true" || raw == "yes" || raw == "on";
    }

    private static long DictLong(GDictionary dict, Variant key) =>
        dict != null && dict.ContainsKey(key) ? dict[key].AsInt64() : 0L;

    private enum UnitTier
    {
        Regular = 0,
        Complex = 1,
    }

    private readonly record struct DistributionStats(
        long CallCount,
        long Total,
        long Avg,
        long P50,
        long P95,
        long Max
    );

    private readonly record struct HotspotSummary(
        string Name,
        DistributionStats Stats,
        long SelfUsec
    );

    private sealed class RawTraceMetric
    {
        public long CallCount;
        public long SelfUsec;
        public long TotalUsec;
        public long MaxUsec;
        public List<long> Samples = new();
    }

    private sealed class RunResult
    {
        public Dictionary<string, RawTraceMetric> RegularTraceMetrics { get; init; } = new(StringComparer.Ordinal);
        public Dictionary<string, RawTraceMetric> ComplexTraceMetrics { get; init; } = new(StringComparer.Ordinal);
        public List<long> RegularStepUsecSamples { get; init; } = new();
        public List<long> ComplexStepUsecSamples { get; init; } = new();
        public List<long> RegularAllocByteSamples { get; init; } = new();
        public List<long> ComplexAllocByteSamples { get; init; } = new();
        public int GcGen0Delta { get; init; }
        public int GcGen1Delta { get; init; }
        public int GcGen2Delta { get; init; }
        public long TotalAllocatedBytes { get; init; }
        public int AiDecisions { get; init; }
        public int RegularDecisionCount { get; init; }
        public int ComplexDecisionCount { get; init; }
        public int ActiveBarrierCount { get; init; }
        public int ActiveTerrainFieldCells { get; init; }
        public int Iterations { get; init; }
        public int TimelineSteps { get; init; }
        public int FinalTu { get; init; }
        public bool BattleEnded { get; init; }
        public string TerminationReason { get; init; } = "invalid_runtime";
        public string WinnerFactionId { get; init; } = "";
        public IReadOnlyList<FactionTerminalMetrics> FactionTerminalMetrics { get; init; } =
            Array.Empty<FactionTerminalMetrics>();
        public BattleMovementQueryService.CacheDiagnostics MovementCacheDiagnostics { get; init; }
        public bool TraceBalanced { get; init; }
        public bool TraceTruncated { get; init; }
        public double ElapsedSeconds { get; init; }
    }

    private readonly record struct FactionTerminalMetrics(
        string FactionId,
        int ActualDamageTaken,
        int DeathCount,
        int AliveCount
    );

    private sealed class AggregateSummary
    {
        public IReadOnlyList<RunResult> Runs { get; init; } = Array.Empty<RunResult>();
        public Dictionary<string, RawTraceMetric> RegularTrace { get; init; } = new(StringComparer.Ordinal);
        public Dictionary<string, RawTraceMetric> ComplexTrace { get; init; } = new(StringComparer.Ordinal);
        public Dictionary<string, RawTraceMetric> OverallTrace { get; init; } = new(StringComparer.Ordinal);
        public DistributionStats RegularChooseStats { get; init; }
        public DistributionStats ComplexChooseStats { get; init; }
        public DistributionStats OverallChooseStats { get; init; }
        public DistributionStats RegularStepStats { get; init; }
        public DistributionStats ComplexStepStats { get; init; }
        public DistributionStats OverallStepStats { get; init; }
        public DistributionStats RegularAllocStats { get; init; }
        public DistributionStats ComplexAllocStats { get; init; }
        public DistributionStats OverallAllocStats { get; init; }
        public List<HotspotSummary> Hotspots { get; init; } = new();
        public int TotalAiDecisions { get; init; }
        public int TotalRegularDecisions { get; init; }
        public int TotalComplexDecisions { get; init; }
        public int GcGen0Delta { get; init; }
        public int GcGen1Delta { get; init; }
        public int GcGen2Delta { get; init; }
        public long TotalAllocatedBytes { get; init; }
        public double TotalElapsedSeconds { get; init; }
        public bool TraceBalanced { get; init; }
        public bool TraceTruncated { get; init; }
        public int ActiveBarrierCount { get; init; }
        public int ActiveTerrainFieldCells { get; init; }
        public BattleMovementQueryService.CacheDiagnostics LastMovementCacheDiagnostics { get; init; }
    }
}
