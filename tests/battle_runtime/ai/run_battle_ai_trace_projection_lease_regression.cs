using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_battle_ai_trace_projection_lease_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RunAssertions();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle AI trace projection lease regression"));
        }
    }

    private void RunAssertions()
    {
        LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        BattleAiTurnTraceProjection trace = BuildTrace();

        _test.True(
            Throws<InvalidOperationException>(
                () =>
                {
                    using GodotProjectionLease<GDictionary> rejected =
                        TraceDictionaryProjection.BuildLease(
                            new Dictionary<string, object>(StringComparer.Ordinal)
                            {
                                ["level_1"] = new Dictionary<string, object>(
                                    StringComparer.Ordinal
                                )
                                {
                                    ["level_2"] = new List<object>
                                    {
                                        new Dictionary<string, object>(StringComparer.Ordinal)
                                        {
                                            ["level_3"] = new object(),
                                        },
                                    },
                                },
                            },
                        "unknown_trace_value_test",
                        LifetimeDomain.Request,
                        "unknown_trace_value_test"
                    );
                }
            ),
            "Deep unknown trace values must fail instead of silently stringifying."
        );
        AssertReturnedToBaseline(baseline, "rejected deep unknown value");

        GodotProjectionLease<GDictionary> traceLease =
            BattleAiTurnTracePayloadProjection.BuildLease(trace);
        try
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            int ownerDelta = active.ActiveOwnerCount - baseline.ActiveOwnerCount;
            _test.Eq(
                active.ActiveLeaseCount,
                baseline.ActiveLeaseCount + 1,
                "AI trace projection should register exactly one root lease."
            );
            _test.Eq(
                active.ActiveScopeCount,
                baseline.ActiveScopeCount,
                "AI trace projection should not register an unrelated native scope."
            );
            _test.Eq(
                active.ActiveContentBorrowerCount,
                baseline.ActiveContentBorrowerCount,
                "AI trace projection should not register content borrowers."
            );

            GDictionary payload = traceLease.Value;
            _test.Eq(
                ownerDelta,
                CountContainers(payload),
                "Every dictionary and array in the trace graph must belong to the same root lease."
            );
            AssertTopLevelOrder(payload);
            AssertFixedLegacyGolden(payload);
            AssertMeteorSchema(payload);
            AssertLayeredBarrierSchema(payload);
            AssertShieldScoreSchema(payload);
            AssertEquipmentDurabilityScoreSchema(payload);
            AssertForcedMoveScoreSchema(payload);
            AssertLegacyTraceReference(trace, payload);
            using GDictionary score = payload["score_input"].AsGodotDictionary();
            AssertTacticalScoreValues(score, trace.ScoreInput);
            AssertDictionaryKeysAreStrings(payload, "trace");
            using GArray actionTraces = payload["action_traces"].AsGodotArray();
            using GDictionary actionTrace = actionTraces[0].AsGodotDictionary();
            using GDictionary metadata = actionTrace["metadata"].AsGodotDictionary();
            _test.Eq(
                metadata["source_kind"].VariantType,
                Variant.Type.StringName,
                "StringName trace values must not be minimized to strings."
            );
        }
        finally
        {
            traceLease.Dispose();
        }

        _test.True(
            Throws<ObjectDisposedException>(() => _ = traceLease.Value),
            "Closed AI trace leases must reject Value access."
        );

        AssertReturnedToBaseline(baseline, "trace projection");
        AssertStandaloneScoreSchema(baseline, trace.ScoreInput);
        AssertProfileStringNameMaps(baseline);
        AssertRunMixedLegacySummaryView(trace);
        AssertFinalUnitsSnapshotIsolation();
        AssertMovementAttackSnapshotProjection(baseline);
        Dictionary<string, object> unitSnapshot = AssertRealUnitSnapshot(baseline);
        AssertSimulationReportLease(baseline, trace, unitSnapshot);
        AssertCompactSaveEstimateEdgeParity(baseline);
        AssertJsonSafeFileBoundary(baseline, trace, unitSnapshot);
        AssertProgressLogExceptionCleanup(baseline);
    }

    private void AssertMovementAttackSnapshotProjection(LifecycleAuditSnapshot baseline)
    {
        const long serial = (long)int.MaxValue + 42;
        var unit = new BattleUnitState();
        unit.MovementAttackState.ConsumedActions["group"] = serial;
        unit.MovementAttackState.BleedReadyAtTu["group"] = 37;
        BattleMovementAttackState clone = unit.MovementAttackState.Clone();
        Dictionary<string, object> snapshot = BattleUnitStatePlainSnapshot.Build(unit);
        unit.MovementAttackState.ConsumedActions["group"] = 1;
        unit.MovementAttackState.BleedReadyAtTu["group"] = 2;
        _test.Eq(clone.ConsumedActions["group"], serial, "Clone must detach consumed actions.");
        _test.Eq(clone.BleedReadyAtTu["group"], 37, "Clone must detach bleed readiness.");
        var temporal = (IReadOnlyDictionary<string, object>)snapshot["equipment_temporal_state"];
        var movement = (IReadOnlyDictionary<string, object>)temporal["movement_attack"];
        var consumed = (IReadOnlyDictionary<string, object>)movement["consumed_actions"];
        var bleed = (IReadOnlyDictionary<string, object>)movement["bleed_ready_at"];
        _test.Eq((long)consumed["group"], serial, "Snapshot must detach consumed actions.");
        _test.Eq((int)bleed["group"], 37, "Snapshot must detach bleed readiness.");
        foreach (bool jsonSafe in new[] { false, true })
        {
            using GodotProjectionLease<GDictionary> lease = jsonSafe
                ? TraceDictionaryProjection.BuildJsonSafeLease(snapshot, "movement-snapshot", LifetimeDomain.Request, "movement-snapshot")
                : TraceDictionaryProjection.BuildLease(snapshot, "movement-snapshot", LifetimeDomain.Request, "movement-snapshot");
            _test.Eq(LifecycleAuditRegistry.Shared.CaptureSnapshot().ActiveOwnerCount - baseline.ActiveOwnerCount,
                CountContainers(lease.Value), "Each nested projection container must belong to the lease.");
            using GDictionary projectedTemporal = lease.Value["equipment_temporal_state"].AsGodotDictionary();
            using GDictionary projectedMovement = projectedTemporal["movement_attack"].AsGodotDictionary();
            using GDictionary projectedConsumed = projectedMovement["consumed_actions"].AsGodotDictionary();
            using GDictionary projectedBleed = projectedMovement["bleed_ready_at"].AsGodotDictionary();
            _test.Eq(projectedConsumed["group"].AsInt64(), serial, "Projection must retain 64-bit consumed action.");
            _test.Eq(projectedBleed["group"].AsInt32(), 37, "Projection must retain bleed readiness.");
        }
        AssertReturnedToBaseline(baseline, "movement attack snapshot projections");
    }

    private void AssertRunMixedLegacySummaryView(BattleAiTurnTraceProjection source)
    {
        IReadOnlyList<BattleAiTurnTraceProjection> views =
            RunMixed6v12MirrorAnalysis.BuildLegacyTraceSummaryViews(new[] { source });
        _test.Eq(views.Count, 1, "RunMixed trace-summary view count.");
        BattleAiTurnTraceProjection view = views[0];
        _test.Eq(view.TurnStartedTu, source.TurnStartedTu, "Minimal view turn TU.");
        _test.Eq(view.ActionId, source.ActionId, "Minimal view action id.");
        _test.Eq(view.Command.CommandType, "", "Minimal view must not retain command details.");
        _test.Eq(view.ActionTraces.Count, 0, "Minimal view must not retain action traces.");
        _test.Eq(
            view.DecisionTargetSnapshots.Count,
            0,
            "Minimal view must not retain decision snapshots."
        );
        _test.True(view.ExecutionResult == null, "Minimal view must not retain execution results.");
        _test.Eq(
            view.ScoreInput.score_bucket_id,
            source.ScoreInput.score_bucket_id,
            "Minimal view score bucket."
        );
        _test.Eq(
            view.ScoreInput.target_count,
            source.ScoreInput.target_count,
            "Minimal view target count."
        );
        _test.Eq(
            view.ScoreInput.total_score,
            source.ScoreInput.total_score,
            "Minimal view total score."
        );
        _test.Eq(
            view.ScoreInput.estimated_damage,
            0,
            "Minimal view must not retain rich score details."
        );
    }

    private void AssertFinalUnitsSnapshotIsolation()
    {
        var nested = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["hp"] = 12,
            ["coords"] = new List<object> { new Vector2I(1, 2) },
        };
        var source = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["unit_id"] = "original",
            ["nested"] = nested,
        };
        var report = new BattleSimRunReport { FinalUnits = new[] { source } };
        source["unit_id"] = "mutated_source";
        nested["hp"] = 1;
        IReadOnlyList<Dictionary<string, object>> firstRead = report.FinalUnits;
        _test.Eq((string)firstRead[0]["unit_id"], "original", "FinalUnits setter deep snapshot.");
        var firstNested = (Dictionary<string, object>)firstRead[0]["nested"];
        _test.Eq((int)firstNested["hp"], 12, "FinalUnits nested setter snapshot.");
        firstRead[0]["unit_id"] = "mutated_getter";
        firstNested["hp"] = 2;
        IReadOnlyList<Dictionary<string, object>> secondRead = report.FinalUnits;
        _test.Eq(
            (string)secondRead[0]["unit_id"],
            "original",
            "FinalUnits getter must not expose internal dictionaries."
        );
        _test.Eq(
            (int)((Dictionary<string, object>)secondRead[0]["nested"])["hp"],
            12,
            "FinalUnits getter must deep detach nested dictionaries."
        );
    }

    private void AssertCompactSaveEstimateEdgeParity(LifecycleAuditSnapshot baseline)
    {
        var estimate = new BattleAiScoreService.DamageSaveEstimate
        {
            DamageBeforeSave = 8,
            DamageAfterSaveEstimate = 3,
            DamageOnSaveSuccess = 2,
            SaveSuccessRatePercent = 55,
            Dc = 14,
            Ability = null,
            SaveTag = null,
            AdvantageState = null,
            HitCount = 0,
        };
        var score = new BattleAiScoreInput { score_bucket_id = "damage", total_score = 11 };
        score.save_estimates_by_target_id["target"] = new List<
            BattleAiScoreService.DamageSaveEstimate
        > { estimate };
        var trace = new BattleAiTurnTraceProjection
        {
            FactionId = "hostile",
            ScoreInput = score,
        };
        BattleSimScenarioReport report = BuildSimulationReport(
            trace,
            new Dictionary<string, object>(StringComparer.Ordinal),
            includeUnknown: false
        );
        using (
            GodotProjectionLease<GDictionary> lease =
                new BattleSimTraceSummaryBuilder().BuildLease(
                report,
                "edge.json",
                new BattleSimTraceSummaryBuilder.TraceSummaryOptionsData
                {
                    FocusFactionId = "hostile",
                }
            )
        )
        {
            using GArray runs = lease.Value["runs"].AsGodotArray();
            using GDictionary run = runs[0].AsGodotDictionary();
            using GArray turns = run["focus_turns"].AsGodotArray();
            using GDictionary turn = turns[0].AsGodotDictionary();
            using GDictionary compactScore = turn["score"].AsGodotDictionary();
            using GDictionary estimates = compactScore[
                "save_estimates_by_target_id"
            ].AsGodotDictionary();
            using GArray targetEstimates = estimates["target"].AsGodotArray();
            using GDictionary compact = targetEstimates[0].AsGodotDictionary();
            _test.Eq(
                compact["hit_count"].AsInt32(),
                1,
                "Typed compact save hit_count must clamp the fixture's zero hit count to one."
            );
            _test.Eq(
                compact["ability"].AsString(),
                "",
                "Typed compact save ability should project null as an empty string."
            );
            _test.Eq(
                compact["save_tag"].AsString(),
                "",
                "Typed compact save tag should project null as an empty string."
            );
            _test.Eq(
                compact["advantage_state"].AsString(),
                "",
                "Typed compact advantage state should project null as an empty string."
            );
        }
        AssertReturnedToBaseline(baseline, "compact save edge parity");
    }

    private void AssertJsonSafeFileBoundary(
        LifecycleAuditSnapshot baseline,
        BattleAiTurnTraceProjection trace,
        IReadOnlyDictionary<string, object> unitSnapshot
    )
    {
        var facts = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["coord"] = new Vector2I(3, 4),
            ["name"] = new StringName("arcane"),
            ["coords"] = new List<Vector2I> { new(1, 2) },
        };
        using (
            GodotProjectionLease<GDictionary> lease =
                TraceDictionaryProjection.BuildJsonSafeLease(
                    facts,
                    "json-safe-file-fixture",
                    LifetimeDomain.Request,
                    "json-safe-file-fixture"
                )
        )
        {
            string json = Json.Stringify(lease.Value);
            _test.Eq(
                json,
                "{\"coord\":{\"x\":3,\"y\":4},\"coords\":[{\"x\":1,\"y\":2}],\"name\":\"arcane\"}",
                "JSON-safe writer must preserve f25 Vector2I/StringName serialized schema."
            );
        }
        AssertReturnedToBaseline(baseline, "JSON-safe scalar fixture");

        BattleSimRunReport traceRun = new() { Seed = 17 };
        traceRun.SetFinalDecision(
            BattleObjectiveTestFactory.CreateEliminationDecision(
                "hostile",
                decisionTu: 23
            )
        );
        using (
            GodotProjectionLease<GDictionary> traceLease =
                BattleSimFilePayloadProjection.BuildFlattenedTraceLease(
                    trace,
                    "scenario",
                    "profile",
                    traceRun
                )
        )
        {
            _test.Eq(
                traceLease.Value["objective_mode"].AsString(),
                "elimination",
                "File trace should preserve objective mode."
            );
            _test.Eq(
                traceLease.Value["outcome"].AsString(),
                "player_failure",
                "File trace should preserve typed outcome."
            );
            _test.Eq(
                traceLease.Value["end_reason"].AsString(),
                "elimination_allies_defeated",
                "File trace should preserve typed end reason."
            );
            _test.Eq(
                traceLease.Value["decision_tu"].AsInt32(),
                23,
                "File trace should preserve decision TU."
            );
            _test.Eq(
                traceLease.Value["winner_faction_id"].AsString(),
                "hostile",
                "File trace winner should be a typed-outcome projection."
            );
            using GDictionary command = traceLease.Value["command"].AsGodotDictionary();
            using GDictionary targetCoord = command["target_coord"].AsGodotDictionary();
            _test.Eq(targetCoord["x"].AsInt32(), 3, "File trace target coord x.");
            _test.Eq(targetCoord["y"].AsInt32(), 4, "File trace target coord y.");
            using GArray actions = traceLease.Value["action_traces"].AsGodotArray();
            using GDictionary action = actions[0].AsGodotDictionary();
            using GDictionary metadata = action["metadata"].AsGodotDictionary();
            _test.Eq(
                metadata["source_kind"].VariantType,
                Variant.Type.String,
                "File trace StringName values must serialize as strings."
            );
        }
        AssertReturnedToBaseline(baseline, "JSON-safe flattened trace");

        BattleSimScenarioReport report = BuildSimulationReport(
            trace,
            unitSnapshot,
            includeUnknown: false
        );
        Vector2I expectedCoord = (Vector2I)unitSnapshot["coord"];
        Vector2I storedCoord = (Vector2I)report.ProfileEntries[0].Runs[0].FinalUnits[0]["coord"];
        _test.Eq(storedCoord, expectedCoord, "FinalUnits must retain the managed coord value.");
        using (
            GodotProjectionLease<GDictionary> reportLease =
                BattleSimFilePayloadProjection.BuildReportLease(report)
        )
        {
            using GArray profiles = reportLease.Value["profile_entries"].AsGodotArray();
            using GDictionary entry = profiles[0].AsGodotDictionary();
            using GArray runs = entry["runs"].AsGodotArray();
            using GDictionary run = runs[0].AsGodotDictionary();
            using GArray units = run["final_units"].AsGodotArray();
            using GDictionary unit = units[0].AsGodotDictionary();
            _test.Eq(
                unit["coord"].VariantType,
                Variant.Type.Dictionary,
                "File report final-unit coord must be JSON-safe."
            );
            using GDictionary coord = unit["coord"].AsGodotDictionary();
            _test.Eq(coord["x"].AsInt32(), expectedCoord.X, "File report final-unit coord x.");
            _test.Eq(coord["y"].AsInt32(), expectedCoord.Y, "File report final-unit coord y.");
        }
        AssertReturnedToBaseline(baseline, "JSON-safe report file projection");
    }

    private void AssertTopLevelOrder(GDictionary payload)
    {
        var keys = new List<string>();
        foreach (Variant key in payload.Keys)
            keys.Add(key.AsString());
        _test.Eq(
            string.Join(",", keys),
            "battle_id,turn_started_tu,unit_id,unit_name,faction_id,brain_id,state_id,action_id,reason_text,command,transition,score_input,action_traces,decision_target_snapshots,execution_result",
            "AI trace projection must preserve authored insertion order and optional-key order."
        );
    }

    private void AssertFixedLegacyGolden(GDictionary payload)
    {
        string golden = string.Join(
            "|",
            ReadText(payload, "battle_id"),
            payload["turn_started_tu"].AsInt32(),
            ReadText(payload, "unit_id"),
            ReadText(payload, "faction_id"),
            ReadText(payload, "brain_id"),
            ReadText(payload, "state_id"),
            ReadText(payload, "action_id"),
            ReadText(payload, "reason_text")
        );
        _test.Eq(
            golden,
            "battle_1|15|caster|hostile|mage|engage|cast_arc_bolt|best score",
            "Trace scalar schema must match the fixed legacy golden."
        );

        using GDictionary command = payload["command"].AsGodotDictionary();
        // AiCommandSummary prefixes the equipment-melee selection carried by the command.
        AssertKeyOrder(
            command,
            "equipment_discharge_pool_id,equipment_melee_burst_modifier_id,equipment_melee_burst_segments,command_type,unit_id,skill_id,skill_variant_id,target_unit_id,target_unit_ids,target_coord,target_coords,source_retreat_direction,forced_move_destination_coord,equipment_ranged_augment_modifier_id,equipment_ranged_augment_mode,equipment_ranged_augment_target_unit_ids",
            "command"
        );
        _test.Eq(ReadText(command, "command_type"), "skill", "Command type golden.");
        _test.Eq(ReadText(command, "skill_id"), "arc_bolt", "Command skill golden.");
        _test.Eq(
            command["target_coord"].AsVector2I(),
            new Vector2I(3, 4),
            "Command target coord golden."
        );

        using GDictionary transition = payload["transition"].AsGodotDictionary();
        AssertKeyOrder(
            transition,
            "previous_state_id,state_id,rule_id,reason,matched_conditions",
            "transition"
        );
        using GArray conditions = transition["matched_conditions"].AsGodotArray();
        _test.Eq(conditions.Count, 1, "Transition golden should keep one condition.");
        using GDictionary condition = conditions[0].AsGodotDictionary();
        AssertKeyOrder(
            condition,
            "predicate,basis_points,max_distance,state_ids,affordances",
            "transition condition"
        );
        _test.Eq(ReadText(condition, "predicate"), "distance", "Predicate golden.");
        _test.Eq(condition["basis_points"].AsInt32(), 10000, "Basis-points golden.");
        _test.Eq(condition["max_distance"].AsInt32(), 6, "Distance golden.");

        using GArray actionTraces = payload["action_traces"].AsGodotArray();
        using GDictionary actionTrace = actionTraces[0].AsGodotDictionary();
        AssertKeyOrder(
            actionTrace,
            "trace_id,action_id,score_bucket_id,metadata,evaluation_count,blocked_count,preview_reject_count,candidate_count,block_reasons,top_candidates,chosen,best_reason_text,best_command,best_score_input,chosen_reason_text,chosen_command,chosen_score_input,candidate_trace_counters,gate_rejected,gate_rejection_reason",
            "action trace"
        );
        _test.Eq(ReadText(actionTrace, "trace_id"), "trace_1", "Action trace id golden.");
        _test.Eq(actionTrace["evaluation_count"].AsInt32(), 3, "Evaluation-count golden.");
        _test.True(actionTrace["chosen"].AsBool(), "Chosen flag golden.");

        using GDictionary execution = payload["execution_result"].AsGodotDictionary();
        AssertKeyOrder(
            execution,
            "command_type,skill_id,skill_variant_id,changed_unit_ids,tracked_unit_ids,unit_results,log_lines,report_entries",
            "execution result"
        );
        using GArray reportEntries = execution["report_entries"].AsGodotArray();
        using GDictionary reportEntry = reportEntries[0].AsGodotDictionary();
        _test.Eq(
            reportEntry["entry_type"].VariantType,
            Variant.Type.StringName,
            "Execution report StringName values must match the legacy schema."
        );
        using GArray parts = reportEntry["parts"].AsGodotArray();
        _test.Eq(parts.Count, 2, "Execution report parts golden.");
        _test.Eq(parts[1].AsInt32(), 7, "Execution report damage golden.");
    }

    private void AssertMeteorSchema(GDictionary payload)
    {
        using GDictionary scoreInput = payload["score_input"].AsGodotDictionary();
        using GArray summaries = scoreInput["target_numeric_summary"].AsGodotArray();
        _test.Eq(summaries.Count, 1, "Legacy trace filters null numeric summaries.");
        using GDictionary summary = summaries[0].AsGodotDictionary();
        _test.Eq(ReadText(summary, "target_unit_id"), "target", "Meteor target golden.");

        using GArray saveProfiles = summary["save_profile_ids"].AsGodotArray();
        _test.Eq(saveProfiles.Count, 2, "Legacy trace must preserve empty save profile ids.");
        _test.Eq(saveProfiles[0].AsString(), "", "Empty save profile golden.");
        _test.Eq(saveProfiles[1].AsString(), "reflex_half", "Save profile golden.");
        using GArray statuses = summary["status_effect_ids"].AsGodotArray();
        _test.Eq(statuses.Count, 2, "Legacy trace must preserve empty status ids.");
        _test.Eq(
            statuses[0].VariantType,
            Variant.Type.StringName,
            "Status ids must retain StringName payload type."
        );
        _test.Eq(statuses[0].AsStringName().ToString(), "", "Empty status id golden.");
        _test.Eq(statuses[1].AsStringName().ToString(), "burning", "Status id golden.");

        using GDictionary resistance =
            summary["resistance_tiers_by_damage_tag"].AsGodotDictionary();
        _test.Eq(resistance.Count, 1, "Empty resistance keys and tiers must be filtered.");
        _test.Eq(ReadText(resistance, "fire"), "half", "Resistance map golden.");

        using GArray components = summary["component_breakdown"].AsGodotArray();
        using GDictionary component = components[0].AsGodotDictionary();
        AssertKeyOrder(
            component,
            "component_id,role_label,damage_tag,expected_damage,worst_case_damage,post_save_expected_damage,post_save_worst_case_damage,pre_save_expected_damage,pre_save_worst_case_damage,resistance_tier,save_profile_id,save_estimate,worst_save_estimate,half_source_labels,double_source_labels,immune_source_labels,fixed_mitigation_source_labels,shield_absorbed_estimate,shield_absorbed_worst",
            "legacy trace meteor component"
        );
        _test.False(
            component.ContainsKey("mitigation_sources"),
            "Legacy turn trace must not expose standalone mitigation_sources."
        );
        AssertLegacyLabelArray(component, "half_source_labels", "", "fire_resistance");
        AssertLegacyLabelArray(
            component,
            "double_source_labels",
            "fire_vulnerability",
            ""
        );
        AssertLegacyLabelArray(component, "immune_source_labels", "", "flame_ward");
        AssertLegacyLabelArray(
            component,
            "fixed_mitigation_source_labels",
            "",
            "stoneskin"
        );

        using GDictionary facts =
            scoreInput["special_profile_preview_facts"].AsGodotDictionary();
        _test.Eq(facts["impact_count"].AsInt32(), 3, "Meteor facts impact-count golden.");
        using GArray factSummaries = facts["target_numeric_summary"].AsGodotArray();
        _test.Eq(factSummaries.Count, 1, "Meteor facts must use the same numeric schema.");
    }

    private void AssertLayeredBarrierSchema(GDictionary payload)
    {
        using GDictionary scoreInput = payload["score_input"].AsGodotDictionary();
        _test.True(
            scoreInput.ContainsKey("layered_barrier_projection"),
            "AI trace score schema must expose layered-barrier tactical projection."
        );
        using GDictionary projection =
            scoreInput["layered_barrier_projection"].AsGodotDictionary();
        _test.Eq(
            projection.Count,
            0,
            "Non-barrier score fixtures must project an empty layered-barrier value object."
        );
    }

    private void AssertShieldScoreSchema(GDictionary payload)
    {
        using GDictionary scoreInput = payload["score_input"].AsGodotDictionary();
        _test.True(
            scoreInput.ContainsKey("estimated_shield_gain_basis_points"),
            "AI trace score schema must expose total expected shield gain."
        );
        _test.True(
            scoreInput.ContainsKey("estimated_ally_shield_gain_basis_points"),
            "AI trace score schema must expose ally expected shield gain."
        );
        _test.Eq(
            scoreInput["estimated_shield_gain_basis_points"].AsInt32(),
            0,
            "Non-shield trace fixture should project zero expected shield gain."
        );
        _test.Eq(
            scoreInput["estimated_ally_shield_gain_basis_points"].AsInt32(),
            0,
            "Non-shield trace fixture should project zero ally shield gain."
        );
    }

    private void AssertEquipmentDurabilityScoreSchema(GDictionary payload)
    {
        using GDictionary scoreInput = payload["score_input"].AsGodotDictionary();
        _test.True(
            scoreInput.ContainsKey("estimated_equipment_durability_loss_basis_points"),
            "AI trace score schema must expose expected equipment durability loss."
        );
        _test.True(
            scoreInput.ContainsKey("estimated_equipment_destruction_probability_basis_points"),
            "AI trace score schema must expose equipment destruction probability."
        );
        _test.Eq(
            scoreInput["estimated_equipment_durability_loss_basis_points"].AsInt32(),
            0,
            "Non-durability trace fixture should project zero expected durability loss."
        );
        _test.Eq(
            scoreInput["estimated_equipment_destruction_probability_basis_points"].AsInt32(),
            0,
            "Non-durability trace fixture should project zero destruction probability."
        );
    }

    private void AssertForcedMoveScoreSchema(GDictionary payload)
    {
        using GDictionary scoreInput = payload["score_input"].AsGodotDictionary();
        foreach (
            string key in new[]
            {
                "forced_move_distance",
                "forced_move_engagement_delta",
                "forced_move_landing_terrain_effect_delta",
                "forced_move_height_delta",
                "forced_move_caster_exposure_penalty",
                "forced_move_position_score",
            }
        )
        {
            _test.True(
                scoreInput.ContainsKey(key),
                $"AI trace score schema must expose typed forced-move fact '{key}'."
            );
            _test.Eq(
                scoreInput[key].AsInt32(),
                0,
                $"Non-forced-move trace fixture should project zero for '{key}'."
            );
        }
    }

    private void AssertLegacyLabelArray(
        GDictionary component,
        string key,
        string first,
        string second
    )
    {
        using GArray values = component[key].AsGodotArray();
        _test.Eq(values.Count, 2, $"Legacy {key} must preserve empty labels.");
        _test.Eq(values[0].AsString(), first, $"Legacy {key} first label golden.");
        _test.Eq(values[1].AsString(), second, $"Legacy {key} second label golden.");
    }

    private void AssertLegacyTraceReference(
        BattleAiTurnTraceProjection trace,
        GDictionary actual
    )
    {
        using GodotProjectionLease<GDictionary> expectedLease =
            TraceDictionaryProjection.BuildLease(
                trace.ToTraceDictionary(),
                "f25-turn-trace-reference",
                LifetimeDomain.Request,
                "f25ae938.BattleAiTurnTracePayloadProjection.Project"
            );
        _test.Eq(
            Json.Stringify(actual),
            Json.Stringify(expectedLease.Value),
            "Turn trace must equal the f25ae938 ToTraceDictionary reference projector."
        );
    }

    private void AssertStandaloneScoreSchema(
        LifecycleAuditSnapshot baseline,
        BattleAiScoreInput scoreInput
    )
    {
        using (GodotProjectionLease<GDictionary> lease =
            BattleAiScoreProjection.BuildLease(scoreInput))
        {
            using GArray summaries = lease.Value["target_numeric_summary"].AsGodotArray();
            using GDictionary summary = summaries[0].AsGodotDictionary();
            using GArray saveProfiles = summary["save_profile_ids"].AsGodotArray();
            using GArray statuses = summary["status_effect_ids"].AsGodotArray();
            _test.Eq(
                saveProfiles.Count,
                1,
                "Standalone f25 score projection filters empty save profile ids."
            );
            _test.Eq(
                statuses.Count,
                1,
                "Standalone f25 score projection filters empty status ids."
            );
            using GArray components = summary["component_breakdown"].AsGodotArray();
            using GDictionary component = components[0].AsGodotDictionary();
            using GArray mitigation = component["mitigation_sources"].AsGodotArray();
            _test.Eq(mitigation.Count, 3, "Standalone mitigation source count golden.");
            AssertMitigationSource(mitigation, 0, "half", "fire_resistance");
            AssertMitigationSource(mitigation, 1, "double", "fire_vulnerability");
            AssertMitigationSource(mitigation, 2, "immune", "flame_ward");
            using GArray fixedSources =
                component["fixed_mitigation_sources"].AsGodotArray();
            _test.Eq(fixedSources.Count, 1, "Standalone fixed mitigation count golden.");
            _test.True(
                lease.Value.ContainsKey("layered_barrier_projection"),
                "Standalone AI score schema must expose layered-barrier tactical projection."
            );
            using GDictionary barrierProjection =
                lease.Value["layered_barrier_projection"].AsGodotDictionary();
            _test.Eq(
                barrierProjection.Count,
                0,
                "Standalone non-barrier score must project an empty layered-barrier value object."
            );
            AssertTacticalScoreValues(lease.Value, scoreInput);
        }
        AssertReturnedToBaseline(baseline, "standalone AI score projection");
    }

    private void AssertMitigationSource(
        GArray mitigation,
        int index,
        string tier,
        string statusId
    )
    {
        using GDictionary source = mitigation[index].AsGodotDictionary();
        AssertKeyOrder(source, "tier,status_id", $"mitigation source {index}");
        _test.Eq(ReadText(source, "tier"), tier, $"Mitigation tier {index} golden.");
        _test.Eq(
            ReadText(source, "status_id"),
            statusId,
            $"Mitigation status {index} golden."
        );
    }

    private void AssertProfileStringNameMaps(LifecycleAuditSnapshot baseline)
    {
        using var profile = new BattleAiScoreProfile();
        profile.SetActionBaseScores(
            new[]
            {
                new KeyValuePair<StringName, int>("", 99),
                new KeyValuePair<StringName, int>("skill", 11),
            }
        );
        profile.SetBucketPriorities(
            new[]
            {
                new KeyValuePair<StringName, int>("", 99),
                new KeyValuePair<StringName, int>("offense", 77),
            }
        );

        using (GodotProjectionLease<GDictionary> lease =
            TraceDictionaryProjection.BuildLease(
                new Dictionary<string, object>(StringComparer.Ordinal),
                "profile-map-test",
                LifetimeDomain.Request,
                "profile-map-test"
            ))
        {
            GDictionary payload = BattleAiScoreProjection.WriteProfile(
                lease,
                BattleAiScoreProfileDefinition.FromDiagnosticFixture(profile),
                "profile-map-test.payload"
            );
            using GDictionary actionScores = payload["action_base_scores"].AsGodotDictionary();
            using GDictionary bucketPriorities = payload["bucket_priorities"].AsGodotDictionary();
            AssertSingleStringNameMapEntry(actionScores, "skill", 11, "action base scores");
            AssertSingleStringNameMapEntry(
                bucketPriorities,
                "offense",
                77,
                "bucket priorities"
            );
        }
        AssertReturnedToBaseline(baseline, "profile map projection");
    }

    private void AssertSingleStringNameMapEntry(
        GDictionary dictionary,
        StringName expectedKey,
        int expectedValue,
        string label
    )
    {
        _test.Eq(dictionary.Count, 1, $"{label} must filter empty keys.");
        Variant key = default;
        foreach (Variant candidate in dictionary.Keys)
        {
            key = candidate;
            break;
        }
        _test.Eq(
            key.VariantType,
            Variant.Type.StringName,
            $"{label} keys must retain StringName type."
        );
        _test.Eq(key.AsStringName(), expectedKey, $"{label} key golden.");
        _test.Eq(dictionary[key].AsInt32(), expectedValue, $"{label} value golden.");
    }

    private Dictionary<string, object> AssertRealUnitSnapshot(
        LifecycleAuditSnapshot baseline
    )
    {
        var rollValue = TraitRollValueState.CreateStringName("damage_kind", "fire");
        var trait = new BattleEffectiveTraitInstanceState
        {
            trait_id = "flame_trait",
            effective_instance_key = "flame_trait@weapon",
            source_type = "equipment",
            source_id = "staff",
            effect_type = "passive_stat",
            trigger_type = "passive",
            roll_values = new List<TraitRollValueState> { rollValue },
        };
        var status = new BattleStatusEffectState
        {
            status_id = "warded",
            source_unit_id = "caster",
            power = 2,
            save_bonus_by_tag = new Dictionary<StringName, int>
            {
                ["spell"] = 3,
            },
        };
        var unit = new BattleUnitState
        {
            unit_id = "caster",
            display_name = "Caster",
            faction_id = "hostile",
            control_mode = "ai",
        }.WithCombatResourcesForTest(
            hp: 20,
            mp: 8
        );
        unit.ReplaceEffectiveTraitsTyped(
            new List<BattleEffectiveTraitInstanceState>
            {
                trait,
            }
        );
        unit.SetCooldownTyped("arc_bolt", 9);
        unit.SetStatusEffect(status);
        unit.RelicUsage.ReverseFateUsed = true;
        unit.SummonState.IsSummoned = true;
        unit.SummonState.SourceUnitId = "summoner";
        unit.SummonState.ExpiresAtTu = 77;

        Dictionary<string, object> snapshot = BattleUnitStatePlainSnapshot.Build(unit);
        rollValue.string_name_value = "cold";
        unit.SetCooldownTyped("arc_bolt", 1);
        status.save_bonus_by_tag["spell"] = 8;
        unit.RelicUsage.ReverseFateUsed = false;
        unit.SummonState.IsSummoned = false;
        unit.SummonState.SourceUnitId = "changed_summoner";
        unit.SummonState.ExpiresAtTu = 101;

        var relicUsage = (IReadOnlyDictionary<string, object>)snapshot["relic_usage"];
        _test.True(
            (bool)relicUsage["reverse_fate_used"],
            "Unit snapshot relic usage must be detached from the typed owner."
        );
        var summonState = (IReadOnlyDictionary<string, object>)snapshot["summon_state"];
        _test.True(
            (bool)summonState["is_summoned"],
            "Unit snapshot summon identity must be detached from the typed owner."
        );
        _test.Eq(
            (string)summonState["source_unit_id"],
            "summoner",
            "Unit snapshot summon source must be detached from the typed owner."
        );
        _test.Eq(
            (int)summonState["expires_at_tu"],
            77,
            "Unit snapshot summon lifetime must be detached from the typed owner."
        );

        var traits = (List<object>)snapshot["effective_trait_instances"];
        var traitPayload = (Dictionary<string, object>)traits[0];
        var rollValues = (Dictionary<StringName, object>)traitPayload["roll_values"];
        _test.Eq(
            (StringName)rollValues["damage_kind"],
            (StringName)"fire",
            "Unit snapshot roll values must be deeply detached from source mutation."
        );
        var cooldowns = (Dictionary<StringName, int>)snapshot["cooldowns"];
        _test.Eq(
            cooldowns["arc_bolt"],
            9,
            "Unit snapshot cooldowns must be deeply detached from source mutation."
        );
        var statusEffects = (Dictionary<string, object>)snapshot["status_effects"];
        var statusPayload = (Dictionary<string, object>)statusEffects["warded"];
        var statusParams = (Dictionary<string, object>)statusPayload["params"];
        var saveBonusByTag = (Dictionary<StringName, int>)statusParams["save_bonus_by_tag"];
        _test.Eq(
            saveBonusByTag["spell"],
            3,
            "Unit snapshot status maps must be deeply detached from source mutation."
        );

        using (GodotProjectionLease<GDictionary> lease =
            TraceDictionaryProjection.BuildLease(
                snapshot,
                "real-unit-snapshot-test",
                LifetimeDomain.Request,
                "real-unit-snapshot-test"
            ))
        {
            // UnitCodec owns the root schema; projection must retain its captured insertion order.
            AssertKeyOrder(
                lease.Value,
                string.Join(",", snapshot.Keys),
                "real unit snapshot projection"
            );
            using GDictionary projectedRelicUsage =
                lease.Value["relic_usage"].AsGodotDictionary();
            _test.True(
                projectedRelicUsage["reverse_fate_used"].AsBool(),
                "Unit projection must retain captured relic usage."
            );
            using GDictionary projectedSummonState =
                lease.Value["summon_state"].AsGodotDictionary();
            _test.True(
                projectedSummonState["is_summoned"].AsBool(),
                "Unit projection must retain captured summon identity."
            );
            _test.Eq(
                projectedSummonState["source_unit_id"].AsString(),
                "summoner",
                "Unit projection must retain captured summon source."
            );
            _test.Eq(
                projectedSummonState["expires_at_tu"].AsInt32(),
                77,
                "Unit projection must retain captured summon lifetime."
            );
            using GDictionary projectedCooldowns =
                lease.Value["cooldowns"].AsGodotDictionary();
            AssertSingleStringNameMapEntry(
                projectedCooldowns,
                "arc_bolt",
                9,
                "unit cooldowns"
            );
            using GArray projectedTraits =
                lease.Value["effective_trait_instances"].AsGodotArray();
            using GDictionary projectedTrait = projectedTraits[0].AsGodotDictionary();
            using GDictionary projectedRollValues =
                projectedTrait["roll_values"].AsGodotDictionary();
            Variant rollKey = FirstKey(projectedRollValues);
            _test.Eq(
                rollKey.VariantType,
                Variant.Type.StringName,
                "Trait roll keys must retain legacy StringName type."
            );
            _test.Eq(
                projectedRollValues[rollKey].VariantType,
                Variant.Type.StringName,
                "Trait StringName roll values must retain legacy Variant type."
            );
            using GDictionary projectedStatuses =
                lease.Value["status_effects"].AsGodotDictionary();
            using GDictionary projectedStatus =
                projectedStatuses["warded"].AsGodotDictionary();
            using GDictionary projectedParams =
                projectedStatus["params"].AsGodotDictionary();
            using GDictionary projectedSaveBonuses =
                projectedParams["save_bonus_by_tag"].AsGodotDictionary();
            AssertSingleStringNameMapEntry(
                projectedSaveBonuses,
                "spell",
                3,
                "status save bonus map"
            );
        }
        AssertReturnedToBaseline(baseline, "real unit snapshot projection");
        return snapshot;
    }

    private void AssertSimulationReportLease(
        LifecycleAuditSnapshot baseline,
        BattleAiTurnTraceProjection trace,
        IReadOnlyDictionary<string, object> unitSnapshot
    )
    {
        BattleSimScenarioReport report = BuildSimulationReport(
            trace,
            unitSnapshot,
            includeUnknown: false
        );
        BattleSimUnitMetricsSnapshot typedFaction =
            report.ProfileEntries[0].Runs[0].MetricsSnapshot.Factions["hostile"];
        _test.Eq(
            typedFaction.SkillAttemptCounts["arc_bolt"],
            2,
            "Internal typed faction snapshot may retain full skill metrics."
        );
        GodotProjectionLease<GDictionary> reportLease =
            BattleSimReportProjection.BuildLease(report);
        try
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(
                active.ActiveOwnerCount - baseline.ActiveOwnerCount,
                CountContainers(reportLease.Value),
                "Simulation report must own its complete nested graph."
            );
            using GArray profiles = reportLease.Value["profile_entries"].AsGodotArray();
            using GDictionary profileEntry = profiles[0].AsGodotDictionary();
            using GArray runs = profileEntry["runs"].AsGodotArray();
            using GDictionary run = runs[0].AsGodotDictionary();
            using GDictionary metrics = run["metrics"].AsGodotDictionary();
            using GDictionary factions = metrics["factions"].AsGodotDictionary();
            using GDictionary hostile = factions["hostile"].AsGodotDictionary();
            AssertKeyOrder(
                hostile,
                "faction_id,unit_count,turn_count,action_counts,skill_attempt_counts,skill_success_counts,successful_skill_count,total_damage_done,total_healing_done,total_damage_taken,total_healing_received,kill_count,death_count",
                "simulation faction metrics"
            );
            AssertFactionCounterMaps(hostile, "simulation faction metrics");
            using GArray finalUnits = run["final_units"].AsGodotArray();
            _test.Eq(finalUnits.Count, 1, "Simulation final units golden.");
            using GDictionary startFailure = run["start_failure"].AsGodotDictionary();
            _test.Eq(
                startFailure.Count,
                0,
                "Successful simulation runs must expose an empty start failure payload."
            );
            using GArray traces = run["ai_turn_traces"].AsGodotArray();
            _test.Eq(traces.Count, 1, "Simulation report should retain the decision trace.");
            using GDictionary projectedTrace = traces[0].AsGodotDictionary();
            using GDictionary score = projectedTrace["score_input"].AsGodotDictionary();
            AssertTacticalScoreValues(score, trace.ScoreInput);
        }
        finally
        {
            reportLease.Dispose();
        }
        _test.True(
            Throws<ObjectDisposedException>(() => _ = reportLease.Value),
            "Closed simulation report leases must reject Value access."
        );
        AssertReturnedToBaseline(baseline, "simulation report projection");

        var summaryBuilder = new BattleSimTraceSummaryBuilder();
        using (GodotProjectionLease<GDictionary> summaryLease =
            summaryBuilder.BuildLease(
                report,
                "fixed_source.json",
                new BattleSimTraceSummaryBuilder.TraceSummaryOptionsData
                {
                    FocusFactionId = "hostile",
                }
            ))
        {
            using GArray runs = summaryLease.Value["runs"].AsGodotArray();
            using GDictionary compactRun = runs[0].AsGodotDictionary();
            using GDictionary compactStartFailure = compactRun["start_failure"].AsGodotDictionary();
            _test.Eq(
                compactStartFailure.Count,
                0,
                "Successful compact runs must expose an empty start failure payload."
            );
            using GDictionary compactFactions = compactRun["factions"].AsGodotDictionary();
            using GDictionary compactHostile = compactFactions["hostile"].AsGodotDictionary();
            AssertKeyOrder(
                compactHostile,
                "faction_id,unit_count,turn_count,action_counts,skill_attempt_counts,skill_success_counts,successful_skill_count,total_damage_done,total_healing_done,total_damage_taken,total_healing_received,kill_count,death_count",
                "compact faction metrics"
            );
            AssertFactionCounterMaps(compactHostile, "compact faction metrics");
            using GArray turns = compactRun["focus_turns"].AsGodotArray();
            using GDictionary turn = turns[0].AsGodotDictionary();
            using GDictionary execution = turn["execution_result"].AsGodotDictionary();
            using GArray reportEntries = execution["report_entries"].AsGodotArray();
            using GDictionary reportEntry = reportEntries[0].AsGodotDictionary();
            _test.Eq(
                reportEntry["entry_type"].VariantType,
                Variant.Type.StringName,
                "Compact trace report entries must write typed managed facts directly."
            );
        }
        AssertReturnedToBaseline(baseline, "compact trace summary projection");

        _test.True(
            Throws<InvalidOperationException>(
                () =>
                {
                    using GodotProjectionLease<GDictionary> rejected =
                        BattleSimReportProjection.BuildLease(
                            BuildSimulationReport(
                                trace,
                                unitSnapshot,
                                includeUnknown: true
                            )
                        );
                }
            ),
            "Simulation report projection must fail on deep unsupported final-unit values."
        );
        AssertReturnedToBaseline(baseline, "rejected simulation report");
    }

    private static BattleSimScenarioReport BuildSimulationReport(
        BattleAiTurnTraceProjection trace,
        IReadOnlyDictionary<string, object> unitSnapshot,
        bool includeUnknown
    )
    {
        var metricsState = new BattleMetricsState { BattleId = "sim_battle", Seed = 17 };
        var unit = new BattleMetricEntry
        {
            UnitId = "caster",
            DisplayName = "Caster",
            FactionId = "hostile",
            ControlMode = "ai",
            TurnCount = 2,
            TotalDamageDone = 9,
        };
        unit.SkillAttemptCounts["arc_bolt"] = 2;
        unit.SkillSuccessCounts["arc_bolt"] = 1;
        metricsState.Units["caster"] = unit;
        var faction = new BattleMetricEntry
        {
            FactionId = "hostile",
            UnitCount = 1,
            TurnCount = 2,
            TotalDamageDone = 9,
        };
        faction.SkillAttemptCounts["arc_bolt"] = 2;
        faction.SkillSuccessCounts["arc_bolt"] = 1;
        faction.ActionCounts["skill"] = 2;
        metricsState.Factions["hostile"] = faction;

        var finalUnit = new Dictionary<string, object>(
            unitSnapshot ?? new Dictionary<string, object>(StringComparer.Ordinal),
            StringComparer.Ordinal
        );
        if (includeUnknown)
        {
            finalUnit["deep"] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["values"] = new List<object> { "ok", new object() },
            };
        }

        var run = new BattleSimRunReport
        {
            ScenarioId = "scenario",
            ProfileId = "profile",
            Seed = 17,
            BattleId = "sim_battle",
            BattleEnded = true,
            MetricsSnapshot = BattleSimMetricsSnapshot.Capture(metricsState),
            AiTurnTraces = new[] { trace },
            FinalUnits = new[] { finalUnit },
        };
        run.SetFinalDecision(
            BattleObjectiveTestFactory.CreateEliminationDecision("hostile")
        );
        var entry = new BattleSimProfileReportEntry
        {
            Summary = new BattleSimProfileSummary(),
        };
        entry.Runs.Add(run);
        var report = new BattleSimScenarioReport();
        report.ProfileEntries.Add(entry);
        return report;
    }

    private void AssertProgressLogExceptionCleanup(LifecycleAuditSnapshot baseline)
    {
        const string path = "user://battle_sim_progress_scope_exception_regression.log";
        var runner = new BattleSimRunner(
            new BattleSimContentProvider(GameSessionTestFactory.GetProcessSnapshot())
        );
        runner.SetProgressLoggingEnabled(true);
        runner.SetProgressLogPath(path);
        _test.True(
            Throws<InvalidOperationException>(
                () =>
                    runner.RunInProgressLogScope<int>(
                        () => throw new InvalidOperationException("expected progress failure")
                    )
            ),
            "Progress-log scope must preserve the action exception."
        );
        AssertReturnedToBaseline(baseline, "progress-log exception cleanup");
        Error removeError = DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        _test.True(
            removeError is Error.Ok or Error.FileNotFound,
            "Progress-log FileAccess must be closed before cleanup."
        );
    }

    private void AssertTacticalScoreValues(GDictionary payload, BattleAiScoreInput expected)
    {
        _test.Eq(payload["total_score"].AsInt32(), expected.total_score, "Projection must retain total score.");
        _test.Eq(
            payload["estimated_incoming_attack_damage_relief"].AsInt32(),
            expected.estimated_incoming_attack_damage_relief,
            "Projection must retain incoming attack damage relief."
        );
        _test.Eq(
            payload["estimated_vulnerability_follow_up_damage"].AsInt32(),
            expected.estimated_vulnerability_follow_up_damage,
            "Projection must retain vulnerability follow-up damage."
        );
    }

    private static Variant FirstKey(GDictionary dictionary)
    {
        foreach (Variant key in dictionary.Keys)
            return key;
        return default;
    }

    private void AssertKeyOrder(GDictionary dictionary, string expected, string label)
    {
        var keys = new List<string>();
        foreach (Variant key in dictionary.Keys)
            keys.Add(key.AsString());
        _test.Eq(
            string.Join(",", keys),
            expected,
            $"{label} must preserve the expected key order."
        );
    }

    private void AssertFactionCounterMaps(GDictionary faction, string label)
    {
        _test.Eq(ReadText(faction, "faction_id"), "hostile", $"{label} faction id.");
        using GDictionary actionCounts = faction["action_counts"].AsGodotDictionary();
        using GDictionary attemptCounts = faction["skill_attempt_counts"].AsGodotDictionary();
        using GDictionary successCounts = faction["skill_success_counts"].AsGodotDictionary();
        _test.Eq(actionCounts["skill"].AsInt32(), 2, $"{label} action counts.");
        _test.Eq(attemptCounts["arc_bolt"].AsInt32(), 2, $"{label} skill attempts.");
        _test.Eq(successCounts["arc_bolt"].AsInt32(), 1, $"{label} skill successes.");
    }

    private static string ReadText(GDictionary dictionary, string key)
    {
        Variant value = dictionary[key];
        return value.VariantType switch
        {
            Variant.Type.String => value.AsString(),
            Variant.Type.StringName => value.AsStringName().ToString(),
            _ => value.ToString(),
        };
    }

    private void AssertDictionaryKeysAreStrings(GDictionary dictionary, string path)
    {
        foreach (Variant key in dictionary.Keys)
        {
            _test.Eq(
                key.VariantType,
                Variant.Type.String,
                $"{path} dictionary key should remain a string."
            );
            Variant value = dictionary[key];
            if (value.VariantType == Variant.Type.Dictionary)
            {
                using GDictionary nested = value.AsGodotDictionary();
                AssertDictionaryKeysAreStrings(nested, $"{path}.{key.AsString()}");
            }
            else if (value.VariantType == Variant.Type.Array)
            {
                using GArray nested = value.AsGodotArray();
                AssertArrayDictionaryKeysAreStrings(nested, $"{path}.{key.AsString()}");
            }
        }
    }

    private void AssertArrayDictionaryKeysAreStrings(GArray array, string path)
    {
        for (int index = 0; index < array.Count; index++)
        {
            Variant value = array[index];
            if (value.VariantType == Variant.Type.Dictionary)
            {
                using GDictionary nested = value.AsGodotDictionary();
                AssertDictionaryKeysAreStrings(nested, $"{path}[{index}]");
            }
            else if (value.VariantType == Variant.Type.Array)
            {
                using GArray nested = value.AsGodotArray();
                AssertArrayDictionaryKeysAreStrings(nested, $"{path}[{index}]");
            }
        }
    }

    private void AssertReturnedToBaseline(LifecycleAuditSnapshot baseline, string label)
    {
        LifecycleAuditSnapshot after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(
            after.ActiveOwnerCount,
            baseline.ActiveOwnerCount,
            $"{label} should return owner count to baseline."
        );
        _test.Eq(
            after.ActiveLeaseCount,
            baseline.ActiveLeaseCount,
            $"{label} should return lease count to baseline."
        );
        _test.Eq(
            after.ActiveScopeCount,
            baseline.ActiveScopeCount,
            $"{label} should keep native scope count at baseline."
        );
        _test.Eq(
            after.ActiveContentBorrowerCount,
            baseline.ActiveContentBorrowerCount,
            $"{label} should keep content borrower count at baseline."
        );
    }

    private static int CountContainers(GDictionary dictionary)
    {
        int count = 1;
        foreach (Variant key in dictionary.Keys)
        {
            Variant value = dictionary[key];
            if (value.VariantType == Variant.Type.Dictionary)
            {
                using GDictionary nested = value.AsGodotDictionary();
                count += CountContainers(nested);
            }
            else if (value.VariantType == Variant.Type.Array)
            {
                using GArray nested = value.AsGodotArray();
                count += CountContainers(nested);
            }
        }
        return count;
    }

    private static int CountContainers(GArray array)
    {
        int count = 1;
        foreach (Variant value in array)
        {
            if (value.VariantType == Variant.Type.Dictionary)
            {
                using GDictionary nested = value.AsGodotDictionary();
                count += CountContainers(nested);
            }
            else if (value.VariantType == Variant.Type.Array)
            {
                using GArray nested = value.AsGodotArray();
                count += CountContainers(nested);
            }
        }
        return count;
    }

    private static bool Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
    }

    private static BattleAiTurnTraceProjection BuildTrace()
    {
        var command = new AiCommandSummary(
            "skill",
            "caster",
            "arc_bolt",
            "wide",
            "target",
            new[] { new StringName("target") },
            new Vector2I(3, 4),
            new[] { new Vector2I(3, 4) }
        );
        var candidate = new AiCandidateSummary(
            "arc_bolt@target",
            command,
            42,
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["score_bucket_id"] = "offense",
                ["target_ids"] = new List<StringName> { "target" },
            }
        );
        var actionTrace = new AiActionTrace(
            "trace_1",
            "cast_arc_bolt",
            "offense",
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["source_kind"] = new StringName("authored_action"),
                ["origin"] = new Vector2I(1, 2),
            }
        )
        {
            EvaluationCount = 3,
            CandidateCount = 1,
            Chosen = true,
            BestCommand = command,
            ChosenCommand = command,
        };
        actionTrace.TopCandidates.Add(candidate);
        actionTrace.BlockReasons["blocked"] = 1;

        var numericSummary = new MeteorSwarmNumericSummary
        {
            CandidateAnchorCoord = new Vector2I(3, 4),
            TargetUnitId = "target",
            TargetFactionId = "player",
            DistanceFromAnchor = 0,
            ComponentExpectedDamage = 7,
            ComponentWorstCaseDamage = 12,
            SaveProfileIds = new List<string> { "", "reflex_half" },
            ResistanceTiersByDamageTag = new Dictionary<StringName, StringName>
            {
                [""] = "half",
                ["fire"] = "half",
                ["cold"] = "",
            },
            StatusEffectIds = new List<StringName> { "", "burning" },
        };
        numericSummary.ComponentBreakdown.Add(
            new MeteorSwarmComponentBreakdownEntry
            {
                ComponentId = "center_direct",
                RoleLabel = "center",
                DamageTag = "fire",
                ExpectedDamage = 7,
                WorstCaseDamage = 12,
                HalfSourceLabels = new List<string> { "", "fire_resistance" },
                DoubleSourceLabels = new List<string> { "fire_vulnerability", "" },
                ImmuneSourceLabels = new List<string> { "", "flame_ward" },
                FixedMitigationSourceLabels = new List<string> { "", "stoneskin" },
            }
        );
        var meteorFacts = new MeteorSwarmPreviewFacts
        {
            profile_id = "meteor_swarm",
            skill_id = "meteor_swarm",
            preview_fact_id = "meteor_preview",
            resolved_anchor_coord = new Vector2I(3, 4),
            impact_count = 3,
            expected_target_count = 1,
            target_numeric_summaries = new List<MeteorSwarmNumericSummary>
            {
                numericSummary,
                null,
            },
            friendly_fire_numeric_summary = new List<MeteorSwarmNumericSummary>
            {
                numericSummary,
                null,
            },
        };

        return new BattleAiTurnTraceProjection
        {
            BattleId = "battle_1",
            TurnStartedTu = 15,
            UnitId = "caster",
            UnitName = "Caster",
            FactionId = "hostile",
            BrainId = "mage",
            StateId = "engage",
            ActionId = "cast_arc_bolt",
            ReasonText = "best score",
            Command = command,
            Transition = new BattleAiTraceTransitionProjection
            {
                PreviousStateId = "idle",
                StateId = "engage",
                RuleId = "enter_engage",
                Reason = "matched",
                MatchedConditions = new[]
                {
                    new BattleAiTraceTransitionConditionProjection
                    {
                        Predicate = "distance",
                        BasisPoints = 10000,
                        MaxDistance = 6,
                        StateIds = new[] { "idle" },
                        Affordances = new[] { "offense" },
                    },
                },
            },
            ScoreInput = new BattleAiScoreInput
            {
                action_kind = "skill",
                action_label = "Arc Bolt",
                score_bucket_id = "offense",
                target_unit_ids = new List<StringName> { "target" },
                target_coords = new List<Vector2I> { new(3, 4) },
                target_count = 1,
                special_profile_preview_facts = meteorFacts,
                target_numeric_summary = new List<MeteorSwarmNumericSummary>
                {
                    numericSummary,
                    null,
                },
                friendly_fire_numeric_summary = new List<MeteorSwarmNumericSummary>
                {
                    numericSummary,
                    null,
                },
                total_score = 42,
                estimated_incoming_attack_damage_relief = 11,
                estimated_vulnerability_follow_up_damage = 17,
            },
            ActionTraces = new[] { actionTrace },
            DecisionTargetSnapshots = new[]
            {
                new BattleAiTraceUnitSnapshotProjection
                {
                    UnitId = "target",
                    DisplayName = "Target",
                    FactionId = "player",
                    Coord = "(3, 4)",
                    Alive = true,
                    Hp = 12,
                    HpMax = 20,
                },
            },
            ExecutionResult = new BattleAiTraceExecutionResultProjection
            {
                CommandType = "skill",
                SkillId = "arc_bolt",
                ChangedUnitIds = new[] { "target" },
                TrackedUnitIds = new[] { "caster", "target" },
                LogLines = new[] { "Target takes damage." },
                ReportEntries = new IReadOnlyDictionary<string, object>[]
                {
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["entry_type"] = new StringName("damage"),
                        ["parts"] = new List<object> { "target", 7 },
                    },
                },
            },
        };
    }
}
