using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_battle_projection_lease_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RunAssertions();
        }
        catch (Exception error)
        {
            _test.True(false, $"Unhandled projection regression exception: {error}");
            RequestTestExit(_test.Finish("Battle projection lease regression"));
        }
    }

    private void RunAssertions()
    {
        LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        BattleEventBatch batch = BuildBatch();
        BattlePreview preview = BuildPreview();

        AssertMutationIsolation();
        AssertLoggerScalarSchema();

        for (int index = 0; index < 8; index++)
        {
            _ = batch.ReportEntriesTyped.Count;
            _ = preview.LogLinesTyped.Count;
            _ = preview.DamagePreviewTyped;
            _ = preview.SaveBranchPreviewTyped;
        }
        AssertReturnedToBaseline(baseline, "plain core reads");

        _test.True(
            Throws<InvalidOperationException>(
                () =>
                {
                    BattlePreview rejected = BuildPreview();
                    rejected.SetSaveBranchPreview(
                        new BattleSaveBranchPreviewData
                        {
                            Kind = "test",
                            ResidualValues = new Dictionary<string, object>(StringComparer.Ordinal)
                            {
                                ["unknown"] = new object(),
                            },
                        }
                    );
                    using GodotProjectionLease<GDictionary> lease =
                        BattlePreviewProjection.BuildLease(rejected);
                }
            ),
            "Unknown preview values must fail instead of silently stringifying."
        );
        AssertReturnedToBaseline(baseline, "rejected preview");

        AssertStableBatchProjection(baseline, batch);
        AssertStablePreviewProjection(baseline, preview);
        AssertStableDamageResultProjection(baseline);
        AssertExtendedPreviewProjection(baseline);
        AssertExtendedDamageProjection(baseline);
        AssertReturnedToBaseline(baseline, "all battle projections");
        RequestTestExit(_test.Finish("Battle projection lease regression"));
    }

    private void AssertStableBatchProjection(
        LifecycleAuditSnapshot baseline,
        BattleEventBatch batch
    )
    {
        string fingerprint;
        int ownerDelta;
        using (GodotProjectionLease<GDictionary> lease =
            BattleEventBatchProjection.BuildLease(batch))
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            ownerDelta = active.ActiveOwnerCount - baseline.ActiveOwnerCount;
            AssertSingleRootLease(baseline, active, "event batch");
            _test.Eq(
                ownerDelta,
                CountContainers(lease.Value),
                "Every event batch container must belong to its root lease."
            );
            AssertOrder(
                lease.Value,
                "phase_changed,battle_ended,changed_unit_ids,changed_coords,log_lines,report_entries,progression_deltas,modal_requested",
                "event batch"
            );
            using GArray unitIds = lease.Value["changed_unit_ids"].AsGodotArray();
            _test.Eq(
                unitIds[0].VariantType,
                Variant.Type.StringName,
                "Event batch StringName values must keep their Variant type."
            );
            AssertBatchNestedSchema(lease.Value);
            AssertGolden(
                lease.Value,
                "1413:18f944277777e9de68896417ad2efc40e4a7779b084db67b20853bec9dd79d4f",
                "event batch fixed JSON golden"
            );
            fingerprint = Json.Stringify(lease.Value);
        }
        AssertReturnedToBaseline(baseline, "event batch first projection");

        GodotProjectionLease<GDictionary> repeated =
            BattleEventBatchProjection.BuildLease(batch);
        try
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(
                active.ActiveOwnerCount - baseline.ActiveOwnerCount,
                ownerDelta,
                "Repeated event batch projection must own the same container count."
            );
            _test.Eq(
                Json.Stringify(repeated.Value),
                fingerprint,
                "Repeated event batch projection must preserve its fingerprint."
            );
        }
        finally
        {
            repeated.Dispose();
        }
        _test.True(
            Throws<ObjectDisposedException>(() => _ = repeated.Value),
            "Closed event batch leases must reject Value access."
        );
        AssertReturnedToBaseline(baseline, "event batch repeated projection");
    }

    private void AssertStablePreviewProjection(
        LifecycleAuditSnapshot baseline,
        BattlePreview preview
    )
    {
        string fingerprint;
        int ownerDelta;
        using (GodotProjectionLease<GDictionary> lease =
            BattlePreviewProjection.BuildLease(preview))
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            ownerDelta = active.ActiveOwnerCount - baseline.ActiveOwnerCount;
            AssertSingleRootLease(baseline, active, "preview");
            _test.Eq(
                ownerDelta,
                CountContainers(lease.Value),
                "Every preview container must belong to its root lease."
            );
            AssertOrder(
                lease.Value,
                "allowed,bonus_step_endpoint_coords,bonus_step_endpoint_probability_basis_points,bonus_step_expected_contact_damage,stealth_probability_basis_points,stealth_duration_tu,stealth_is_invisibility,ambush_completion_invisibility_probability_basis_points,ambush_completion_invisibility_duration_tu,ambush_status_previews,ambush_preparation_expected_additional_damage,ambush_preparation_reachable_target_count,log_lines,target_unit_ids,target_coords,has_ground_terrain_effect_coords,ground_terrain_effect_coords,source_retreat_path,source_advance_path,random_chain_candidate_unit_ids,resolved_anchor_coord,move_cost,hit_preview,damage_preview,healing_previews,status_contribution_previews,fate_preview,save_branch_preview,equipment_ability_preview,terrain_contact_preview,shield_preview,equipment_durability_preview,forced_move_preview,position_swap_preview,ranged_weapon_reaction_preview,chain_damage_preview,special_profile_gate_result,special_profile_preview_facts",
                "preview"
            );
            using GDictionary shieldPreview =
                lease.Value["shield_preview"].AsGodotDictionary();
            _test.Eq(
                shieldPreview.Count,
                0,
                "Non-shield preview fixture must project an empty shield value object."
            );
            using GDictionary equipmentDurabilityPreview =
                lease.Value["equipment_durability_preview"].AsGodotDictionary();
            _test.Eq(
                equipmentDurabilityPreview.Count,
                0,
                "Non-durability preview fixture must project an empty durability value object."
            );
            using GDictionary forcedMovePreview =
                lease.Value["forced_move_preview"].AsGodotDictionary();
            _test.Eq(
                forcedMovePreview.Count,
                0,
                "Non-forced-move preview fixture must project an empty typed value object."
            );
            using GDictionary rangedWeaponReactionPreview =
                lease.Value["ranged_weapon_reaction_preview"].AsGodotDictionary();
            _test.Eq(
                rangedWeaponReactionPreview.Count,
                0,
                "Non-ranged-weapon preview fixture must project an empty typed value object."
            );
            using GDictionary saveBranch =
                lease.Value["save_branch_preview"].AsGodotDictionary();
            _test.Eq(
                saveBranch["variant_id"].VariantType,
                Variant.Type.StringName,
                "Preview residual StringName values must keep their Variant type."
            );
            AssertPreviewNestedSchema(lease.Value);
            // Freeze the current complete wire payload, including default optional-mechanic facts.
            AssertGolden(
                lease.Value,
                "3671:1886bc5f3229d8b8e284b150833eba619b2f2e33812ed9e281db1216daf726c6",
                "preview fixed JSON golden"
            );
            fingerprint = Json.Stringify(lease.Value);
        }
        AssertReturnedToBaseline(baseline, "preview first projection");

        GodotProjectionLease<GDictionary> repeated = BattlePreviewProjection.BuildLease(preview);
        try
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(
                active.ActiveOwnerCount - baseline.ActiveOwnerCount,
                ownerDelta,
                "Repeated preview projection must own the same container count."
            );
            _test.Eq(
                Json.Stringify(repeated.Value),
                fingerprint,
                "Repeated preview projection must preserve its fingerprint."
            );
        }
        finally
        {
            repeated.Dispose();
        }
        _test.True(
            Throws<ObjectDisposedException>(() => _ = repeated.Value),
            "Closed preview leases must reject Value access."
        );
        AssertReturnedToBaseline(baseline, "preview repeated projection");
    }

    private void AssertStableDamageResultProjection(LifecycleAuditSnapshot baseline)
    {
        BattleDamagePreviewSaveEstimate saveEstimate = BuildSaveEstimate();
        BattleDamagePreviewResult damage = BattleDamagePreviewResult.Create(
            applied: true,
            rollMode: "average",
            saveMode: "expected",
            preSaveDamage: 7,
            postSaveDamage: 5,
            hpDamage: 4,
            damage: 4,
            incomingBudgetDamage: 5,
            shieldAbsorbed: 1,
            damageEvents: new List<object>
            {
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["damage"] = 4,
                    ["tags"] = new List<object> { "fire" },
                },
            },
            saveEstimate: saveEstimate,
            saveEstimates: new[] { saveEstimate },
            sourcePreviewAfter: BuildUnit("source_after", "player", new Vector2I(1, 2)),
            targetPreviewAfter: BuildUnit("target_after", "enemy", new Vector2I(2, 2))
        );
        string fingerprint;
        int ownerDelta;
        using (GodotProjectionLease<GDictionary> lease =
            BattleDamagePreviewProjection.BuildLease(damage))
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            ownerDelta = active.ActiveOwnerCount - baseline.ActiveOwnerCount;
            AssertSingleRootLease(baseline, active, "damage result");
            _test.Eq(
                ownerDelta,
                CountContainers(lease.Value),
                "Every damage result container must belong to its root lease."
            );
            AssertOrder(
                lease.Value,
                "applied,pre_save_damage,post_save_damage,damage,hp_damage,healing,incoming_budget_damage,shield_absorbed,temporary_hp_absorbed,resource_transfer_kind,resource_drained,resource_restored,shield_broken,shield_hp_before,shield_hp_after,damage_events,equipment_durability_events,dispel_events,damage_dice_high_total_roll,skill_damage_dice_is_max,weapon_damage_dice_is_max,status_effect_ids,removed_status_effect_ids,source_status_effect_ids,terrain_effect_ids,height_delta,diagnostics,save_estimates,stable_lethal,lethal_probability_basis_points,fatal_intercept_probability_basis_points,expected_survival_hp,fatal_intercept_preview,equipment_action_previews,roll_mode,save_mode,save_estimate,source_preview_after,target_preview_after",
                "damage result"
            );
            using GDictionary sourceAfter =
                lease.Value["source_preview_after"].AsGodotDictionary();
            AssertOrder(
                sourceAfter,
                string.Join(",", BattleUnitStatePlainSnapshot.Build(damage.SourcePreviewAfter).Keys),
                "damage source unit snapshot"
            );
            AssertDefaultEquipmentSnapshotAdditions(sourceAfter);
            using GDictionary targetAfter = lease.Value["target_preview_after"].AsGodotDictionary();
            AssertDefaultEquipmentSnapshotAdditions(targetAfter);
            AssertDamageNestedSchema(lease.Value);
            // Freeze the complete current payload, including UnitCodec's detached ledgers.
            AssertGolden(
                lease.Value,
                "13182:af9fe702e69b709de9774fb376e6f780ddca950dfbad54593fa5c4f2323567b2",
                "damage result fixed JSON golden"
            );
            fingerprint = Json.Stringify(lease.Value);
        }
        AssertReturnedToBaseline(baseline, "damage result first projection");

        using GodotProjectionLease<GDictionary> repeated =
            BattleDamagePreviewProjection.BuildLease(damage);
        LifecycleAuditSnapshot repeatedActive = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(
            repeatedActive.ActiveOwnerCount - baseline.ActiveOwnerCount,
            ownerDelta,
            "Repeated damage result projection must own the same container count."
        );
        _test.Eq(
            Json.Stringify(repeated.Value),
            fingerprint,
            "Repeated damage result projection must preserve its fingerprint."
        );
    }

    private void AssertDefaultEquipmentSnapshotAdditions(GDictionary unit)
    {
        _test.Eq(unit["pending_movement_attack_plan"].VariantType, Variant.Type.String,
            "A unit without a pending cast projects the absent movement attack plan as a string.");
        _test.Eq(unit["pending_movement_attack_plan"].AsString(), "",
            "A unit without a pending cast has an empty movement attack plan.");
        using GDictionary defense = unit["equipment_defense_state"].AsGodotDictionary();
        _test.Eq(defense["evaluated_at_tu"].AsInt32(), 0,
            "A fresh unit's defense evaluation starts at TU zero.");
        using GArray timedGrants = defense["timed_grants"].AsGodotArray();
        _test.Eq(timedGrants.Count, 0, "The fixed fixture has no timed defense grants.");

        using GDictionary temporal = unit["equipment_temporal_state"].AsGodotDictionary();
        _test.Eq(temporal["timed_defense_capacity_bonus"].AsInt32(), 0,
            "A fresh unit has no timed defense movement capacity bonus.");
        using GDictionary movement = temporal["movement_attack"].AsGodotDictionary();
        AssertOrder(movement,
            "steps,straight,direction,normal_action,expected_step,expected_direction,sources,consumed_actions,bleed_ready_at",
            "movement attack default snapshot");
        _test.Eq(movement["steps"].AsInt32(), 0, "A fresh unit has no movement attack steps.");
        _test.Eq(movement["straight"].AsInt32(), 0, "A fresh unit has no straight movement attack steps.");
        _test.Eq(movement["direction"].AsVector2I(), Vector2I.Zero,
            "A fresh unit has no movement attack direction.");
        _test.Eq(movement["normal_action"].AsInt64(), -1L,
            "Movement attack has no accepted normal action in the fixed fixture.");
        _test.Eq(movement["expected_step"].VariantType, Variant.Type.String,
            "An absent expected movement step projects as a string.");
        _test.Eq(movement["expected_step"].AsString(), "", "No movement step is pending.");
        _test.Eq(movement["expected_direction"].AsVector2I(), Vector2I.Zero,
            "No expected movement direction is pending.");
        using GArray sources = movement["sources"].AsGodotArray();
        using GDictionary consumed = movement["consumed_actions"].AsGodotDictionary();
        using GDictionary bleed = movement["bleed_ready_at"].AsGodotDictionary();
        _test.Eq(sources.Count, 0, "The fixed fixture has no movement attack sources.");
        _test.Eq(consumed.Count, 0, "The fixed fixture has no consumed movement attack actions.");
        _test.Eq(bleed.Count, 0, "The fixed fixture has no movement attack bleed clocks.");
        using GDictionary followup = temporal["movement_followup"].AsGodotDictionary();
        _test.Eq(followup.Count, 0, "The fixed fixture has no movement followup ledgers.");
        using GDictionary healing = temporal["healing"].AsGodotDictionary();
        AssertOrder(healing, "areas,stationary", "equipment healing default snapshot");
        using GArray areas = healing["areas"].AsGodotArray();
        using GArray stationary = healing["stationary"].AsGodotArray();
        _test.Eq(areas.Count, 0, "The fixed fixture has no equipment healing areas.");
        _test.Eq(stationary.Count, 0, "The fixed fixture has no stationary equipment healing clocks.");
    }

    private void AssertExtendedPreviewProjection(LifecycleAuditSnapshot baseline)
    {
        var endpoints = new List<BattleBonusStepEndpoint> { new(new Vector2I(3, 4), 6500) };
        var cleansed = new List<StringName> { "poisoned" };
        var protectedStatuses = new List<StringName> { "curse" };
        var healing = new List<BattleHealingPreviewEntry>
        {
            new("fallen", 1, 5, true, cleansed, protectedStatuses, 40),
        };
        var ambushStatuses = new List<BattleAmbushStatusPreview>
        {
            new("target", "binding", "action", "poisoned", 60, 7200,
                "rooted", 20, 3100, 9000, 15, "constitution", "poison"),
        };
        BattlePreview preview = BuildPreview();
        preview.BonusStepPath = new(endpoints, 6);
        preview.StealthBenefit = new(7300, 80, true);
        preview.AmbushCompletionBenefit = new(6400, 50, true);
        preview.AmbushPreparationBenefit = new(9, 2);
        preview.AmbushStatusPreviews = ambushStatuses;
        preview.HealingPreviews = healing;
        preview.hit_preview.DefenderCriticalDowngradeBasisPoints = 2500;
        preview.SetFatePreview(new BattleFatePreviewData { DefenderCriticalDowngradeBasisPoints = 3500 });
        preview.SetDamagePreview(new BattleSkillDamagePreview(true, 3, 8,
            new[] { BuildDamageRange() }, "mp", 2, 6, 1, 3));

        using (GodotProjectionLease<GDictionary> lease = BattlePreviewProjection.BuildLease(preview))
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            AssertSingleRootLease(baseline, active, "extended preview");
            _test.Eq(active.ActiveOwnerCount - baseline.ActiveOwnerCount, CountContainers(lease.Value),
                "Every extended preview container must belong to its root lease.");

            endpoints.Clear();
            cleansed[0] = "changed";
            protectedStatuses.Clear();
            healing.Clear();
            ambushStatuses.Clear();
            preview.StealthBenefit = default;
            preview.AmbushCompletionBenefit = default;
            preview.AmbushPreparationBenefit = default;
            preview.hit_preview.DefenderCriticalDowngradeBasisPoints = 0;

            foreach (var (key, value) in new (string, int)[]
            {
                ("bonus_step_expected_contact_damage", 6), ("stealth_probability_basis_points", 7300),
                ("stealth_duration_tu", 80), ("ambush_completion_invisibility_probability_basis_points", 6400),
                ("ambush_completion_invisibility_duration_tu", 50),
                ("ambush_preparation_expected_additional_damage", 9), ("ambush_preparation_reachable_target_count", 2),
            })
                _test.Eq(lease.Value[key].AsInt32(), value, $"Extended preview must retain captured {key}.");
            _test.True(lease.Value["stealth_is_invisibility"].AsBool(), "Stealth kind must be captured.");
            using GArray coords = lease.Value["bonus_step_endpoint_coords"].AsGodotArray();
            using GArray probabilities = lease.Value["bonus_step_endpoint_probability_basis_points"].AsGodotArray();
            _test.Eq(coords.Count, 1, "Endpoint projection must detach the source list.");
            _test.Eq(coords[0].AsVector2I(), new Vector2I(3, 4), "Endpoint coordinate must retain its Variant type.");
            _test.Eq(probabilities[0].AsInt32(), 6500, "Endpoint probability must match its coordinate.");
            using GArray ambush = lease.Value["ambush_status_previews"].AsGodotArray();
            _test.Eq(ambush.Count, 1, "Ambush projection must detach the source list.");
            using GDictionary status = ambush[0].AsGodotDictionary();
            _test.Eq(status["status_id"].AsStringName(), new StringName("poisoned"), "Ambush status id must retain its type.");
            _test.Eq(status["additional_application_probability_basis_points"].AsInt32(), 3100,
                "Ambush additional status probability must survive projection.");
            using GArray heals = lease.Value["healing_previews"].AsGodotArray();
            _test.Eq(heals.Count, 1, "Healing projection must detach the source list.");
            using GDictionary heal = heals[0].AsGodotDictionary();
            _test.Eq(heal["target_unit_id"].AsStringName(), new StringName("fallen"), "Healing target must retain its type.");
            _test.True(heal["revives"].AsBool(), "Revival fact must survive projection.");
            _test.Eq(heal["minimum_healing"].AsInt32(), 1, "Minimum healing must survive projection.");
            _test.Eq(heal["maximum_healing"].AsInt32(), 5, "Maximum healing must survive projection.");
            _test.Eq(heal["revive_recovery_delay_tu"].AsInt32(), 40, "Revival recovery clock must survive projection.");
            using GArray projectedCleansed = heal["cleansed_status_ids"].AsGodotArray();
            using GArray projectedProtected = heal["protected_status_ids"].AsGodotArray();
            _test.Eq(projectedCleansed[0].AsStringName(), new StringName("poisoned"), "Cleansed ids must detach source mutations.");
            _test.Eq(projectedProtected[0].AsStringName(), new StringName("curse"), "Protected ids must detach source mutations.");
            using GDictionary hit = lease.Value["hit_preview"].AsGodotDictionary();
            using GDictionary fate = lease.Value["fate_preview"].AsGodotDictionary();
            _test.Eq(hit["defender_critical_downgrade_basis_points"].AsInt32(), 2500, "Hit downgrade probability must be captured.");
            _test.Eq(fate["defender_critical_downgrade_basis_points"].AsInt32(), 3500, "Fate downgrade probability must be projected.");
            using GDictionary transfer = lease.Value["damage_preview"].AsGodotDictionary();
            _test.Eq(transfer["resource_transfer_kind"].AsString(), "mp", "Range transfer kind must use the authored wire name.");
            foreach (var (key, value) in new (string, int)[]
            {
                ("min_resource_drained", 2), ("max_resource_drained", 6),
                ("min_resource_restored", 1), ("max_resource_restored", 3),
            })
                _test.Eq(transfer[key].AsInt32(), value, $"Range projection must retain {key}.");
        }
        AssertReturnedToBaseline(baseline, "extended preview projection");
    }

    private void AssertExtendedDamageProjection(LifecycleAuditSnapshot baseline)
    {
        BattleUnitState source = BuildUnit("source", "player", new Vector2I(1, 2));
        source.RelicUsage.ReverseFateUsed = true;
        source.SummonState.SourceUnitId = "summoner";
        BattleDamagePreviewSaveEstimate save = BuildSaveEstimate(predeterminedNaturalRoll: 17);
        BattleDamagePreviewResult damage = BattleDamagePreviewResult.Create(
            applied: true, temporaryHpAbsorbed: 3, resourceTransferKind: "mp", resourceDrained: 7,
            resourceRestored: 5, saveEstimate: save, saveEstimates: new[] { save }, sourcePreviewAfter: source);
        using (GodotProjectionLease<GDictionary> lease = BattleDamagePreviewProjection.BuildLease(damage))
        {
            LifecycleAuditSnapshot active = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            AssertSingleRootLease(baseline, active, "extended damage result");
            _test.Eq(active.ActiveOwnerCount - baseline.ActiveOwnerCount, CountContainers(lease.Value),
                "Every extended damage container must belong to its root lease.");
            source.SetCurrentHp(1);
            source.RelicUsage.ReverseFateUsed = false;
            source.SummonState.SourceUnitId = "changed";
            _test.Eq(lease.Value["temporary_hp_absorbed"].AsInt32(), 3, "Temporary HP absorption must survive projection.");
            _test.Eq(lease.Value["resource_transfer_kind"].AsStringName(), new StringName("mp"), "Damage resource kind must retain its type.");
            _test.Eq(lease.Value["resource_drained"].AsInt32(), 7, "Drained resource amount must survive projection.");
            _test.Eq(lease.Value["resource_restored"].AsInt32(), 5, "Restored resource amount must survive projection.");
            using GDictionary estimate = lease.Value["save_estimate"].AsGodotDictionary();
            _test.Eq(estimate["predetermined_natural_roll"].AsInt32(), 17, "Save estimate must preserve the fixed natural roll.");
            _test.True(estimate["reroll_locked_by_predetermined"].AsBool(), "A fixed natural roll must retain its reroll lock.");
            using GArray estimates = lease.Value["save_estimates"].AsGodotArray();
            using GDictionary listEstimate = estimates[0].AsGodotDictionary();
            _test.Eq(listEstimate["predetermined_natural_roll"].AsInt32(), 17, "Save estimate lists must preserve the same fixed roll.");
            using GDictionary sourceAfter = lease.Value["source_preview_after"].AsGodotDictionary();
            _test.Eq(sourceAfter["current_hp"].AsInt32(), 12, "Projected unit resources must detach the typed owner.");
            using GDictionary relic = sourceAfter["relic_usage"].AsGodotDictionary();
            using GDictionary summon = sourceAfter["summon_state"].AsGodotDictionary();
            _test.True(relic["reverse_fate_used"].AsBool(), "Projected relic ledger must detach the typed owner.");
            _test.Eq(summon["source_unit_id"].AsString(), "summoner", "Projected summon ledger must detach the typed owner.");
        }
        AssertReturnedToBaseline(baseline, "extended damage result projection");
    }

    private void AssertMutationIsolation()
    {
        var nestedReport = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["damage"] = 7,
        };
        var reportParts = new List<object> { "unit_a", nestedReport };
        var report = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["entry_type"] = "damage",
            ["parts"] = reportParts,
        };

        var batch = new BattleEventBatch();
        batch.AddReportEntry(report);
        nestedReport["damage"] = 99;
        reportParts.Add("late");
        IReadOnlyDictionary<string, object> batchSnapshot = batch.ReportEntriesTyped[0];
        var batchParts = (List<object>)batchSnapshot["parts"];
        _test.Eq(batchParts.Count, 2, "Batch report input list must be detached.");
        _test.Eq(
            ReadPlainInt((IReadOnlyDictionary<string, object>)batchParts[1], "damage"),
            7,
            "Batch report input dictionary must be detached."
        );
        batchParts.Add("getter mutation");
        ((Dictionary<string, object>)batchParts[1])["damage"] = 88;
        IReadOnlyDictionary<string, object> batchAfterGetterMutation =
            batch.ReportEntriesTyped[0];
        var batchAfterParts = (List<object>)batchAfterGetterMutation["parts"];
        _test.Eq(batchAfterParts.Count, 2, "Batch report getter list must be detached.");
        _test.Eq(
            ReadPlainInt((IReadOnlyDictionary<string, object>)batchAfterParts[1], "damage"),
            7,
            "Batch report getter dictionary must be detached."
        );

        var sourceDelta = new CharacterProgressionDelta { member_id = "hero" };
        sourceDelta.AddLeveledSkillId("skill_a");
        batch.AddProgressionDelta(sourceDelta);
        sourceDelta.AddLeveledSkillId("late_skill");
        CharacterProgressionDelta returnedDelta = batch.ProgressionDeltasTyped[0];
        _test.Eq(
            returnedDelta.LeveledSkillIdsTyped.Count,
            1,
            "Batch progression input must be detached."
        );
        returnedDelta.AddLeveledSkillId("getter_skill");
        _test.Eq(
            batch.ProgressionDeltasTyped[0].LeveledSkillIdsTyped.Count,
            1,
            "Batch progression getter must be detached."
        );

        var state = new BattleState();
        state.AddReportEntry(report);
        IReadOnlyDictionary<string, object> stateSnapshot = state.ReportEntriesTyped[0];
        var stateParts = (List<object>)stateSnapshot["parts"];
        stateParts.Clear();
        _test.Eq(
            ((List<object>)state.ReportEntriesTyped[0]["parts"]).Count,
            3,
            "BattleState report getter must be detached from stored report facts."
        );

        var outcome = new BattleCommonSkillOutcome();
        outcome.AddReportEntry(report);
        var outcomeParts = (List<object>)outcome.ReportEntriesTyped[0]["parts"];
        outcomeParts.Clear();
        _test.Eq(
            ((List<object>)outcome.ReportEntriesTyped[0]["parts"]).Count,
            3,
            "BattleCommonSkillOutcome report getter must be detached."
        );

        var sourceRanges = new List<BattleDamageEffectRange>
        {
            BuildDamageRange(),
        };
        var preview = new BattlePreview();
        preview.SetDamagePreview(
            new BattleSkillDamagePreview(true, 3, 8, sourceRanges)
        );
        sourceRanges.Clear();
        BattleSkillDamagePreview returnedPreview =
            preview.DamagePreviewTyped.Value;
        _test.Eq(
            returnedPreview.DamageRanges.Count,
            1,
            "Damage preview setter must detach caller-owned ranges."
        );
        ((List<BattleDamageEffectRange>)returnedPreview.DamageRanges)
            .Clear();
        _test.Eq(
            preview.DamagePreviewTyped.Value.DamageRanges.Count,
            1,
            "Damage preview getter must detach stored ranges."
        );

        var residualDetail = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["value"] = 3,
        };
        var residualDetails = new List<object> { residualDetail };
        var residual = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["details"] = residualDetails,
        };
        preview.SetSaveBranchPreview(
            new BattleSaveBranchPreviewData { Kind = "save", ResidualValues = residual }
        );
        residualDetail["value"] = 99;
        residualDetails.Clear();
        var returnedResidual = (Dictionary<string, object>)
            preview.SaveBranchPreviewTyped.ResidualValues;
        var returnedDetails = (List<object>)returnedResidual["details"];
        _test.Eq(returnedDetails.Count, 1, "Save residual input must be deep detached.");
        returnedDetails.Clear();
        _test.Eq(
            ((List<object>)preview.SaveBranchPreviewTyped.ResidualValues["details"]).Count,
            1,
            "Save residual getter must be deep detached."
        );
    }

    private void AssertLoggerScalarSchema()
    {
        using GDictionary entry = GameRuntimeCommandLogger.NormalizeReportEntryForLog(
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = new StringName("fixture_name"),
                ["coord"] = new Vector2I(4, 5),
                ["nested"] = new List<object>
                {
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["name"] = new StringName("nested_name"),
                        ["coord"] = new Vector2I(6, 7),
                    },
                },
            }
        );
        _test.Eq(
            entry["name"].VariantType,
            Variant.Type.String,
            "Logger must keep legacy StringName-to-string normalization."
        );
        using GDictionary coord = entry["coord"].AsGodotDictionary();
        AssertOrder(coord, "x,y", "logger Vector2I");
        _test.Eq(coord["x"].AsInt32(), 4, "Logger Vector2I x schema drifted.");
        _test.Eq(coord["y"].AsInt32(), 5, "Logger Vector2I y schema drifted.");
        using GArray nested = entry["nested"].AsGodotArray();
        using GDictionary nestedEntry = nested[0].AsGodotDictionary();
        _test.Eq(
            nestedEntry["name"].VariantType,
            Variant.Type.String,
            "Logger nested StringName must keep legacy string schema."
        );
        _test.Eq(
            Json.Stringify(entry),
            "{\"coord\":{\"x\":4,\"y\":5},\"name\":\"fixture_name\",\"nested\":[{\"coord\":{\"x\":6,\"y\":7},\"name\":\"nested_name\"}]}",
            "Logger StringName/Vector2I fixed schema drifted."
        );
    }

    private void AssertBatchNestedSchema(GDictionary root)
    {
        using GArray reports = root["report_entries"].AsGodotArray();
        using GDictionary report = reports[0].AsGodotDictionary();
        AssertOrder(report, "entry_type,parts", "event batch report entry");
        using GArray deltas = root["progression_deltas"].AsGodotArray();
        using GDictionary delta = deltas[0].AsGodotDictionary();
        AssertOrder(
            delta,
            "member_id,leveled_skill_ids,granted_skill_ids,changed_profession_ids,character_level_before,character_level_after,pending_profession_choices,needs_promotion_modal,unlocked_achievement_ids,mastery_changes,knowledge_changes,attribute_changes",
            "event batch progression delta"
        );
        using GArray choices = delta["pending_profession_choices"].AsGodotArray();
        using GDictionary choice = choices[0].AsGodotDictionary();
        AssertOrder(
            choice,
            "trigger_skill_ids,candidate_profession_ids,target_rank_map,qualifier_skill_pool_ids,assignable_skill_candidate_ids,required_qualifier_count,required_assigned_core_count,selection",
            "event batch pending profession choice"
        );
        using GArray mastery = delta["mastery_changes"].AsGodotArray();
        using GDictionary masteryEntry = mastery[0].AsGodotDictionary();
        AssertOrder(
            masteryEntry,
            "skill_id,skill_name,mastery_amount,source_type,source_label,reason_text",
            "event batch mastery change"
        );
        using GArray knowledge = delta["knowledge_changes"].AsGodotArray();
        using GDictionary knowledgeEntry = knowledge[0].AsGodotDictionary();
        AssertOrder(
            knowledgeEntry,
            "knowledge_id,knowledge_label,reason_text",
            "event batch knowledge change"
        );
        using GArray attributes = delta["attribute_changes"].AsGodotArray();
        using GDictionary attribute = attributes[0].AsGodotDictionary();
        AssertOrder(
            attribute,
            "attribute_id,attribute_label,delta,reason_text,progress_delta,progress_before,progress_after,attribute_before,attribute_after",
            "event batch attribute change with optionals"
        );
    }

    private void AssertPreviewNestedSchema(GDictionary root)
    {
        using GDictionary hit = root["hit_preview"].AsGodotDictionary();
        AssertOrder(
            hit,
            "summary_text,source,hit_rate_percent,success_rate_percent,base_hit_rate_percent,force_hit_no_crit,force_critical_on_hit,defender_critical_downgrade_basis_points,crit_locked,stage_hit_rates,stage_success_rates,stage_base_hit_rates,stage_required_rolls,stage_preview_texts,stage_reach_probability_basis_points,stage_damage_multiplier_percent,repeat_attack_expected_damage_basis_points,repeat_attack_potential_damage_basis_points,attack_roll_modifier_breakdown",
            "preview hit facts"
        );
        using GDictionary damage = root["damage_preview"].AsGodotDictionary();
        AssertOrder(
            damage,
            "has_damage,min_damage,max_damage,resource_transfer_kind,min_resource_drained,max_resource_drained,min_resource_restored,max_resource_restored,summary_text,damage_ranges",
            "preview damage range summary"
        );
        using GArray ranges = damage["damage_ranges"].AsGodotArray();
        _test.Eq(ranges.Count, 1, "Preview golden must exercise a non-empty damage range.");
        using GDictionary range = ranges[0].AsGodotDictionary();
        AssertOrder(
            range,
            "effect_index,power,add_weapon_dice,min_damage,max_damage,damage_dice_count,damage_dice_sides,damage_dice_bonus,damage_dice_min,damage_dice_max,weapon_damage_dice_count,weapon_damage_dice_sides,weapon_damage_dice_bonus,weapon_damage_dice_min,weapon_damage_dice_max",
            "preview damage range"
        );
        using GDictionary fate = root["fate_preview"].AsGodotDictionary();
        AssertOrder(
            fate,
            "uses_fate_attack,force_hit_no_crit,force_critical_on_hit,defender_critical_downgrade_basis_points,is_disadvantage,effective_luck,crit_gate_die,fumble_low_end,crit_threshold,crit_locked,mercy_active",
            "preview fate facts"
        );
        using GDictionary save = root["save_branch_preview"].AsGodotDictionary();
        AssertOrder(
            save,
            "kind,branch,save_tag,save_ability,save_dc,save_advantage_state,save_success_chance_basis_points,hit_chance_basis_points,threshold,current_hp,max_hp,failure_branch_text,success_branch_text,summary_text,variant_id,details",
            "preview save branch with residual"
        );
        using GDictionary chain = root["chain_damage_preview"].AsGodotDictionary();
        AssertOrder(
            chain,
            "primary_target_unit_id,normal_reached_target_count,summary_text,normal_hops,backlash_hops",
            "preview chain damage facts"
        );
        _test.Eq(
            chain["primary_target_unit_id"].VariantType,
            Variant.Type.StringName,
            "Chain preview unit ids must keep their StringName type."
        );
        _test.Eq(
            chain["normal_reached_target_count"].AsInt32(),
            2,
            "Chain preview reached count must include the primary and unblocked normal hop."
        );
        using GArray normalHops = chain["normal_hops"].AsGodotArray();
        using GArray backlashHops = chain["backlash_hops"].AsGodotArray();
        _test.Eq(normalHops.Count, 1, "Chain preview golden must include a normal hop.");
        _test.Eq(backlashHops.Count, 1, "Chain preview golden must include a backlash hop.");
        using GDictionary normalHop = normalHops[0].AsGodotDictionary();
        using GDictionary backlashHop = backlashHops[0].AsGodotDictionary();
        const string hopOrder =
            "hop_index,origin_unit_id,origin_coord,target_unit_id,target_coord,distance,outgoing_range,origin_was_conductive,blocked";
        AssertOrder(normalHop, hopOrder, "preview normal chain hop");
        AssertOrder(backlashHop, hopOrder, "preview backlash chain hop");
        _test.False(normalHop["blocked"].AsBool(), "Normal chain golden hop must be reachable.");
        _test.True(backlashHop["blocked"].AsBool(), "Backlash chain golden must exercise a blocked hop.");
    }

    private void AssertDamageNestedSchema(GDictionary root)
    {
        using GDictionary estimate = root["save_estimate"].AsGodotDictionary();
        AssertOrder(
            estimate,
            "has_save,damage_before_save,damage_after_save,damage_after_save_estimate,damage_after_save_worst,damage_on_save_failure,damage_on_save_success,save_partial_on_success,save_success_probability_basis_points,save_success_rate_percent,save_failure_probability_basis_points,dc,ability,save_tag,advantage_state,ability_value,ability_modifier,bonus,immune,predetermined_natural_roll,reroll_locked_by_predetermined,sources,save_failure_status_outcomes",
            "damage save estimate"
        );
        _test.True(estimate["has_save"].AsBool(), "Damage golden must exercise HasSave.");
        using GArray sources = estimate["sources"].AsGodotArray();
        _test.Eq(sources.Count, 1, "Damage golden must exercise save sources.");
        using GDictionary source = sources[0].AsGodotDictionary();
        AssertOrder(source, "source_id,type,tag,mode", "damage save source");
        using GArray weightedOutcomes = estimate["save_failure_status_outcomes"].AsGodotArray();
        _test.Eq(
            weightedOutcomes.Count,
            0,
            "Damage golden without weighted failure content must project an empty outcome list."
        );
        using GArray estimates = root["save_estimates"].AsGodotArray();
        _test.Eq(estimates.Count, 1, "Damage golden save estimate list drifted.");
    }

    private void AssertGolden(GDictionary payload, string expected, string label)
    {
        string json = Json.Stringify(payload);
        string hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(json))
        ).ToLowerInvariant();
        _test.Eq($"{json.Length}:{hash}", expected, label);
    }

    private static int ReadPlainInt(
        IReadOnlyDictionary<string, object> source,
        string key
    ) =>
        source != null && source.TryGetValue(key, out object value) && value is int number
            ? number
            : 0;

    private void AssertSingleRootLease(
        LifecycleAuditSnapshot baseline,
        LifecycleAuditSnapshot active,
        string label
    )
    {
        _test.Eq(
            active.ActiveLeaseCount,
            baseline.ActiveLeaseCount + 1,
            $"{label} should register one root lease."
        );
        _test.Eq(
            active.ActiveScopeCount,
            baseline.ActiveScopeCount,
            $"{label} should not register an unrelated scope."
        );
        _test.Eq(
            active.ActiveContentBorrowerCount,
            baseline.ActiveContentBorrowerCount,
            $"{label} should not register content borrowers."
        );
    }

    private void AssertOrder(
        GDictionary payload,
        string expected,
        string label
    )
    {
        var keys = new List<string>();
        foreach (Variant key in payload.Keys)
            keys.Add(key.AsString());
        _test.Eq(
            string.Join(",", keys),
            expected,
            $"{label} must preserve authored key order."
        );
    }

    private void AssertReturnedToBaseline(LifecycleAuditSnapshot baseline, string label)
    {
        LifecycleAuditSnapshot after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(after.ActiveOwnerCount, baseline.ActiveOwnerCount, $"{label}: owners");
        _test.Eq(after.ActiveLeaseCount, baseline.ActiveLeaseCount, $"{label}: leases");
        _test.Eq(after.ActiveScopeCount, baseline.ActiveScopeCount, $"{label}: scopes");
        _test.Eq(
            after.ActiveContentBorrowerCount,
            baseline.ActiveContentBorrowerCount,
            $"{label}: borrowers"
        );
    }

    private static BattleEventBatch BuildBatch()
    {
        var batch = new BattleEventBatch
        {
            phase_changed = true,
            modal_requested = true,
        };
        batch.AddChangedUnitId("unit_a");
        batch.AddChangedCoord(new Vector2I(2, 3));
        batch.AddLogLine("fixture log");
        batch.AddReportEntry(
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["entry_type"] = new StringName("damage"),
                ["parts"] = new List<object>
                {
                    "unit_a",
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["damage"] = 7,
                    },
                },
            }
        );
        var choice = new PendingProfessionChoice
        {
            required_qualifier_count = 1,
            required_assigned_core_count = 1,
            DefaultSelection = new PromotionCommitRequest("skill_a", 2,
                new StringName[] { "skill_b" }, new StringName[] { "skill_a" }),
        };
        choice.AddTriggerSkillId("skill_a");
        choice.AddCandidateProfessionId("mage");
        choice.SetTargetRank("mage", 2);
        choice.AddQualifierSkillPoolId("skill_a");
        choice.AddAssignableSkillCandidateId("skill_b");
        var delta = new CharacterProgressionDelta
        {
            member_id = "hero",
            character_level_before = 1,
            character_level_after = 2,
            needs_promotion_modal = true,
        };
        delta.AddLeveledSkillId("skill_a");
        delta.AddGrantedSkillId("skill_b");
        delta.AddChangedProfessionId("mage");
        delta.AddUnlockedAchievementId("level_two");
        delta.AddPendingProfessionChoice(choice);
        delta.AddMasteryChange(
            new CharacterMasteryChangeFact("skill_a", "Skill A", 2, "battle", "Battle", "hit")
        );
        delta.AddKnowledgeChange(
            new CharacterKnowledgeChangeFact("arcana", "Arcana", "level up")
        );
        delta.AddAttributeChange(
            new CharacterAttributeChangeFact(
                "intelligence",
                "Intelligence",
                1,
                "growth",
                progressDelta: 4,
                progressBefore: 6,
                progressAfter: 10,
                attributeBefore: 15,
                attributeAfter: 16
            )
        );
        batch.AddProgressionDelta(delta);
        return batch;
    }

    private static BattlePreview BuildPreview()
    {
        var preview = new BattlePreview
        {
            allowed = true,
            resolved_anchor_coord = new Vector2I(2, 3),
            move_cost = 2,
            hit_preview = new AttackPreviewData
            {
                SummaryText = "75%",
                HitRatePercent = 75,
                SuccessRatePercent = 75,
                BaseHitRatePercent = 70,
                Stages = new List<AttackPreviewStage>
                {
                    new(75, 75, 70, 6, 6, "75%"),
                },
            },
            special_profile_gate_result = new BattleSpecialProfileGateResult
            {
                Allowed = true,
                ProfileId = "fixture",
                SkillId = "skill_a",
            },
        };
        preview.AddLogLine("preview log");
        preview.AddTargetUnitId("unit_a");
        preview.AddTargetCoord(new Vector2I(2, 3));
        preview.AddRandomChainCandidateUnitId("unit_b");
        preview.SetDamagePreview(
            new BattleSkillDamagePreview(
                true,
                3,
                8,
                new List<BattleDamageEffectRange>
                {
                    BuildDamageRange(),
                }
            )
        );
        preview.SetFatePreview(BattleFatePreviewData.ForceHitNoCritPreview());
        preview.SetSaveBranchPreview(
            new BattleSaveBranchPreviewData
            {
                Kind = "save",
                Branch = "graded_save",
                SaveTag = "reflex",
                SaveAbility = "dexterity",
                SaveDc = 14,
                SaveAdvantageState = "advantage",
                SaveSuccessChanceBasisPoints = 6200,
                HitChanceBasisPoints = 3800,
                Threshold = 8,
                CurrentHp = 12,
                MaxHp = 20,
                FailureBranchText = "full damage",
                SuccessBranchText = "half damage",
                SummaryText = "fixture",
                ResidualValues = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["variant_id"] = new StringName("wide"),
                    ["details"] = new List<object>
                    {
                        new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            ["value"] = 3,
                        },
                    },
                },
            }
        );
        preview.SetChainDamagePreview(
            new BattleChainDamagePreviewData(
                "unit_a",
                new BattleChainDamagePreviewHopData[]
                {
                    new(
                        1,
                        "unit_a",
                        new Vector2I(2, 3),
                        "unit_b",
                        new Vector2I(3, 3),
                        1,
                        1,
                        false,
                        false
                    ),
                },
                new BattleChainDamagePreviewHopData[]
                {
                    new(
                        1,
                        "unit_a",
                        new Vector2I(2, 3),
                        "unit_c",
                        new Vector2I(4, 3),
                        2,
                        2,
                        true,
                        true
                    ),
                },
                "unit_a → unit_b"
            )
        );
        preview.special_profile_gate_result.DebugDetails["labels"] =
            new List<string> { "fixture" };
        return preview;
    }

    private static BattleDamagePreviewSaveEstimate BuildSaveEstimate(int predeterminedNaturalRoll = 0) =>
        BattleDamagePreviewSaveEstimate.Create(
            hasSave: true,
            damageBeforeSave: 7,
            damageAfterSave: 5,
            damageAfterSaveEstimate: 5,
            damageAfterSaveWorst: 7,
            damageOnSaveFailure: 7,
            damageOnSaveSuccess: 3,
            savePartialOnSuccess: true,
            saveSuccessProbabilityBasisPoints: 6200,
            saveSuccessRatePercent: 62,
            saveFailureProbabilityBasisPoints: 3800,
            dc: 14,
            ability: "dexterity",
            saveTag: "reflex",
            advantageState: "advantage",
            abilityValue: 16,
            abilityModifier: 3,
            bonus: 2,
            immune: false,
            sources: new[] { new BattleSaveSource("status_haste", "status", "reflex", "bonus") },
            predeterminedNaturalRoll: predeterminedNaturalRoll
        );

    private static BattleDamageEffectRange BuildDamageRange() =>
        new(
            EffectIndex: 0,
            Power: 2,
            AddWeaponDice: true,
            MinDamage: 3,
            MaxDamage: 8,
            SkillDiceRange: new BattleDamageDiceRange(1, 6, 1, 2, 7),
            WeaponDiceRange: new BattleDamageDiceRange(1, 1, 0, 1, 1)
        );

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
        }.WithCombatResourcesForTest(
            hp: 12,
            mp: 7,
            stamina: 5,
            aura: 3,
            ap: 2,
            movePoints: 1
        );
        unit.SetAnchorCoord(coord);
        unit.attribute_snapshot.SetValue("hp_max", 20);
        unit.attribute_snapshot.SetValue("aura_max", 6);
        unit.AddKnownActiveSkill("skill_a");
        unit.SetKnownSkillLevelTyped("skill_a", 2);
        unit.SetDamageResistanceTyped("fire", "half");
        unit.SetCooldownTyped("skill_a", 1);
        return unit;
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
}
