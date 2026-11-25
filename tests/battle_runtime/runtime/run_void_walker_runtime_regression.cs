using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_void_walker_runtime_regression : LifecycleTestSceneTree
{
    private static readonly StringName CinderBoltSkillId = "mage_cinder_bolt";
    private static readonly StringName AbsorbSkillId = "equipment_void_walker_absorb_spell";
    private static readonly StringName ReleaseSkillId = "equipment_void_walker_release_force";
    private static readonly StringName DistortionTouchSkillId =
        "equipment_void_walker_distortion_touch";
    private static readonly StringName VoidStepSkillId = "equipment_void_walker_void_step";
    private static readonly StringName VoidVeilSkillId = "equipment_void_walker_void_veil";
    private static readonly StringName VoidGazeSkillId = "equipment_void_walker_void_gaze";
    private static readonly StringName DevourSkillId = "equipment_void_walker_void_devour";
    private static readonly StringName TouchSkillId = "equipment_void_walker_void_touch";
    private static readonly StringName BlackHoleSkillId = "equipment_void_walker_void_black_hole";
    private static readonly StringName ToggleEvasionSkillId =
        "equipment_void_walker_toggle_evasion";
    private static readonly StringName IncarnationSkillId = "equipment_void_walker_void_incarnation";
    private static readonly StringName EndIncarnationSkillId =
        "equipment_void_walker_end_void_incarnation";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            FullSetProjectionCarriesRealityAnchor();
            SpellAbsorptionUsesFormalCommandsAndStableReasons();
            SpellAbsorptionEnergyExpiresWithoutPreviewMutation();
            FatalSpellAbsorptionCompletesTheFormalCommand();
            DistortionTouchMovesOnlyAfterAFailedSave();
            VoidStepHasTwoFormalUsesPerBattle();
            VoidVeilBreaksWhenTheWearerAttacks();
            VoidGazeFrightensOnlyAfterAFailedSave();
            VoidDevourPreviewAiAndFormalCommandUseTheMpBranch();
            VoidTouchVariantsShareDailyUsageAndUseFormUpgrade();
            BlackHolePullsMultipleTargetsInStableOrder();
            RemovingEquipmentSourcesClearsRuntimeState();
        }
        catch (Exception ex)
        {
            _test.Fail(ex.ToString());
        }
        RequestTestExit(_test.Finish("Void Walker runtime regression"));
    }

    private void VoidDevourPreviewAiAndFormalCommandUseTheMpBranch()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        fixture.Source.SetCurrentMp(0);
        fixture.Enemy.SetCurrentMp(7);
        int sourceMpBefore = fixture.Source.GetCurrentMp();
        int targetMpBefore = fixture.Enemy.GetCurrentMp();
        int targetHpBefore = fixture.Enemy.GetCurrentHp();
        EquipmentInstanceState ring = fixture.RequireEquippedInstance("ring_1");
        int usageBefore = EquipmentAbilityUsageRuntime.GetUsedCount(
            ring,
            "void_devour",
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            WorldTimeSystem.StepToDay(0)
        );
        BattleCommand command = fixture.BuildEquipmentUnitCommand(
            DevourSkillId,
            fixture.Enemy
        );
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, "MP-target Void Devour has a legal production preview");
            BattleSkillDamagePreview? damage = preview?.DamagePreviewTyped;
            _test.True(damage.HasValue, "Void Devour publishes the typed damage/resource preview");
            if (damage is { } value)
            {
                _test.Eq(value.ResourceTransferKind, new StringName("mp"), "preview selects MP from target max MP");
                _test.True(value.MinResourceDrained > 0 && value.MaxResourceDrained > 0, "preview exposes positive MP drain");
                _test.True(value.MinResourceRestored > 0 && value.MaxResourceRestored > 0, "preview exposes positive MP restoration");
                _test.Eq(value.MaxResourceDrained, 7, "preview caps maximum drain at the target's current MP");
                _test.Eq(value.MaxResourceRestored, 7, "preview restores the drained MP when the caster has capacity");
                _test.False(value.HasDamage, "the MP branch reports no HP damage");
                _test.Eq(value.MinDamage, 0, "the MP branch minimum HP damage stays zero");
                _test.Eq(value.MaxDamage, 0, "the MP branch maximum HP damage stays zero");
            }

            SkillDefinition skill = fixture.Snapshot.Skills[DevourSkillId];
            using var scorer = new BattleAiScoreService();
            scorer.Setup(fixture.Runtime.GetDamageResolver());
            var context = new BattleAiContext
            {
                state = fixture.State,
                unit_state = fixture.Source,
                grid_service = fixture.Runtime.GetGridService(),
            };
            context.SetSkillDefinitions(fixture.Snapshot.Skills);
            BattleAiScoreInput score = scorer.BuildSkillScoreInput(
                context,
                skill,
                command,
                preview,
                skill.CombatProfile.EffectDefinitions
            );
            _test.True(score.estimated_enemy_mp_drained > 0, "AI sees positive enemy MP drain");
            _test.True(score.estimated_self_mp_restored > 0, "AI sees positive self MP restoration");
            _test.Eq(score.estimated_damage, 0, "AI does not misreport MP drain as HP damage");
            _test.True(score.hit_payoff_score > 0, "AI assigns positive resource utility");
            context.ClearRuntimeBindings();
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }

        // The same legal command must cap restoration separately from the target's drain.
        int casterMaxMp = fixture.Source.attribute_snapshot.HasValue(AttributeService.MP_MAX_UNRESERVED)
            ? fixture.Source.attribute_snapshot.GetValue(AttributeService.MP_MAX_UNRESERVED)
            : fixture.Source.attribute_snapshot.GetValue(AttributeService.MP_MAX);
        _test.True(casterMaxMp >= 2, "the caster has at least two MP of capacity");
        int capacityLimitedMp = Math.Max(casterMaxMp - 2, 0);
        fixture.Source.SetCurrentMp(capacityLimitedMp);
        BattlePreview cappedPreview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(cappedPreview?.allowed == true, "the capacity-limited preview remains legal");
            BattleSkillDamagePreview? cappedDamage = cappedPreview?.DamagePreviewTyped;
            _test.True(cappedDamage.HasValue, "the capacity-limited preview publishes resource values");
            if (cappedDamage is { } value)
            {
                _test.Eq(value.ResourceTransferKind, new StringName("mp"), "the capacity-limited preview remains an MP transfer");
                _test.Eq(value.MaxResourceDrained, 7, "caster capacity does not limit MP drained from the target");
                _test.Eq(value.MaxResourceRestored, 2, "restored MP is capped by the caster's missing MP");
                _test.False(value.HasDamage, "the capacity-limited MP branch reports no HP damage");
            }
            _test.Eq(fixture.Source.GetCurrentMp(), capacityLimitedMp, "capacity-limited preview does not mutate caster MP");
            _test.Eq(fixture.Enemy.GetCurrentMp(), targetMpBefore, "capacity-limited preview does not mutate target MP");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(cappedPreview);
            fixture.Source.SetCurrentMp(sourceMpBefore);
        }

        _test.Eq(fixture.Source.GetCurrentMp(), sourceMpBefore, "preview and AI scoring do not mutate source MP");
        _test.Eq(fixture.Enemy.GetCurrentMp(), targetMpBefore, "preview and AI scoring do not mutate target MP");
        _test.Eq(fixture.Enemy.GetCurrentHp(), targetHpBefore, "preview and AI scoring do not mutate target HP");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                ring,
                "void_devour",
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                WorldTimeSystem.StepToDay(0)
            ),
            usageBefore,
            "preview and AI scoring do not consume the daily allowance"
        );

        using (fixture.Execute(command)) { }
        _test.Eq(fixture.Enemy.GetCurrentMp(), 0, "formal Void Devour drains the target's available MP");
        _test.Eq(fixture.Source.GetCurrentMp(), 7, "formal Void Devour restores the exact drained MP");
        _test.Eq(fixture.Enemy.GetCurrentHp(), targetHpBefore, "formal MP branch deals zero HP damage");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                ring,
                "void_devour",
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                WorldTimeSystem.StepToDay(0)
            ),
            usageBefore + 1,
            "formal submission commits the shared persistent daily use"
        );
    }

    private void FullSetProjectionCarriesRealityAnchor()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        _test.Eq(
            fixture.Source.GetDamageResistanceTyped("force"),
            new StringName("half"),
            "the production three-piece trait projects force resistance"
        );
        _test.False(
            BattleEquipmentSpatialRules.AllowsTeleport(
                fixture.Source,
                BattleTeleportReason.EnemyForced
            ),
            "the production three-piece profile rejects enemy forced teleport and banishment"
        );
        _test.True(
            BattleEquipmentSpatialRules.AllowsTeleport(
                fixture.Source,
                BattleTeleportReason.SelfVoluntary
            ),
            "reality anchor preserves voluntary teleport"
        );
    }

    private void SpellAbsorptionUsesFormalCommandsAndStableReasons()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        BattleCommand unavailableRelease = fixture.BuildEquipmentUnitCommand(
            ReleaseSkillId,
            fixture.Enemy
        );
        BattleSkillAccessResult unavailable = fixture.Validate(unavailableRelease);
        _test.False(unavailable.Allowed, "zero stored energy blocks the production release entry");
        _test.Eq(
            unavailable.ErrorCode,
            new StringName("stored_spell_energy_unavailable"),
            "release exposes the generic stored-energy disabled reason"
        );

        using (fixture.CastEquipmentUnit(AbsorbSkillId, fixture.Source)) { }
        _test.True(
            fixture.Source.EquipmentSpellAbsorptionState.Preparation != null,
            "the production prepare command creates the timed absorption preparation"
        );
        _test.True(
            fixture.Source.EquipmentSpellAbsorptionState.Energy == null,
            "preparation alone does not invent stored energy"
        );

        using (fixture.CastEquipmentUnit(ToggleEvasionSkillId, fixture.Source)) { }
        _test.False(
            fixture.Source.EquipmentSpatialState.ReactionEnabled.GetValueOrDefault(
                "void_walker_set_evasion",
                true
            ),
            "the formal toggle disables reaction blink before the absorption probe"
        );
        int holderHpBefore = fixture.Source.GetCurrentHp();
        using BattleEventBatch incomingBatch = fixture.CastKnownUnit(
            CinderBoltSkillId,
            fixture.Enemy,
            fixture.Source
        );
        string incomingBatchDiagnostic = fixture.DescribeBatch(incomingBatch);
        _test.True(
            incomingBatch.LogLinesTyped.Any(line =>
                line.Contains("吸收了 18 点法术伤害。", StringComparison.Ordinal)
            ),
            "the formal command batch reports the exact pre-shield spell absorption; "
                + incomingBatchDiagnostic
        );
        BattleEquipmentSpellAbsorptionEnergy energy =
            fixture.Source.EquipmentSpellAbsorptionState.Energy;
        _test.True(
            energy != null && energy.Value > 0,
            "a formal normal spell consumes preparation and stores real damage"
        );
        if (energy == null)
            return;
        _test.Eq(energy.Value, 18, "level-one cinder bolt stores its exact maximum-roll 3D6 packet");
        _test.Eq(
            fixture.Source.GetCurrentHp(),
            holderHpBefore,
            "the stored packet is absorbed before it reaches HP"
        );
        _test.True(
            fixture.Source.EquipmentSpellAbsorptionState.Preparation == null,
            "successful absorption consumes the preparation"
        );

        BattleCommand readyRelease = fixture.BuildEquipmentUnitCommand(
            ReleaseSkillId,
            fixture.Enemy
        );
        _test.True(
            fixture.Validate(readyRelease).Allowed,
            "positive stored energy enables the same production release entry"
        );
        int enemyHpBefore = fixture.Enemy.GetCurrentHp();
        using (fixture.CastEquipmentUnit(ReleaseSkillId, fixture.Enemy)) { }
        _test.Eq(
            enemyHpBefore - fixture.Enemy.GetCurrentHp(),
            energy.Value,
            "release deals the exact stored value after a failed production save"
        );
        DamageEventResult[] releaseEvents = fixture.Resolver.ExecutionResults
            .SelectMany(result => result.DamageEvents ?? Array.Empty<DamageEventResult>())
            .ToArray();
        _test.Eq(releaseEvents.Length, 1, "release publishes one typed damage event");
        if (releaseEvents.Length == 1)
            _test.False(releaseEvents[0].CriticalHit, "stored release cannot become critical");
        _test.True(
            fixture.Source.EquipmentSpellAbsorptionState.Energy == null,
            "the formal release submission consumes stored energy"
        );

        fixture.BeginAction(fixture.Source);
        BattleSkillAccessResult spentRelease = fixture.Validate(
            fixture.BuildEquipmentUnitCommand(ReleaseSkillId, fixture.Enemy)
        );
        _test.False(spentRelease.Allowed, "release is unavailable again after consumption");
        _test.Eq(
            spentRelease.ErrorCode,
            new StringName("stored_spell_energy_unavailable"),
            "post-release availability keeps the generic disabled reason"
        );
        BattleSkillAccessResult spentPrepare = fixture.Validate(
            fixture.BuildEquipmentUnitCommand(AbsorbSkillId, fixture.Source)
        );
        _test.Eq(
            spentPrepare.ErrorCode,
            new StringName("equipment_skill_usage_exhausted"),
            "the prepare action consumes its one world-day use through the formal command"
        );
        EquipmentInstanceState body = fixture.RequireEquippedInstance("body");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                body,
                "void_absorption",
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                WorldTimeSystem.StepToDay(0)
            ),
            1,
            "the persistent body instance owns exactly one committed daily use"
        );
    }

    private void SpellAbsorptionEnergyExpiresWithoutPreviewMutation()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        using (fixture.CastEquipmentUnit(AbsorbSkillId, fixture.Source)) { }
        using (fixture.CastEquipmentUnit(ToggleEvasionSkillId, fixture.Source)) { }
        using (fixture.CastKnownUnit(CinderBoltSkillId, fixture.Enemy, fixture.Source)) { }

        BattleEquipmentSpellAbsorptionEnergy energy =
            fixture.Source.EquipmentSpellAbsorptionState.Energy;
        _test.True(energy != null && energy.Value > 0,
            "The hostile production spell capture must create energy before expiry is tested.");
        if (energy == null)
            return;

        fixture.State.timeline.current_tu = energy.ExpiresAtTu - 1;
        fixture.BeginAction(fixture.Source);
        BattleCommand release = fixture.BuildEquipmentUnitCommand(ReleaseSkillId, fixture.Enemy);
        int storedValue = energy.Value;
        int enemyHpBeforePreview = fixture.Enemy.GetCurrentHp();
        BattlePreview preview = fixture.Runtime.PreviewCommand(release);
        try
        {
            _test.True(preview?.allowed == true,
                "Stored energy remains releasable one TU before its absolute expiry.");
            _test.Eq(fixture.Source.EquipmentSpellAbsorptionState.Energy?.Value ?? -1, storedValue,
                "The valid release preview must not consume live stored energy.");
            _test.Eq(fixture.Enemy.GetCurrentHp(), enemyHpBeforePreview,
                "The valid release preview must not damage the live target.");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }

        fixture.State.timeline.current_tu = energy.ExpiresAtTu;
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.True(fixture.Source.EquipmentSpellAbsorptionState.Energy == null,
            "At the exact absolute-expiry TU, production temporal reconciliation discards stored energy.");

        fixture.BeginAction(fixture.Source);
        BattleSkillAccessResult expired = fixture.Validate(release);
        _test.False(expired.Allowed, "Expired energy blocks the formal release entry.");
        _test.Eq(expired.ErrorCode, new StringName("stored_spell_energy_unavailable"),
            "Expired energy uses the stable public unavailable reason rather than a stale-source leak.");
        BattlePreview expiredPreview = fixture.Runtime.PreviewCommand(release);
        try
        {
            _test.False(expiredPreview?.allowed == true,
                "The expired release command remains denied by the canonical preview path.");
            _test.Eq(fixture.Enemy.GetCurrentHp(), enemyHpBeforePreview,
                "Denied expired preview cannot damage the live target.");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(expiredPreview);
        }

        using (BattleEventBatch denied = fixture.Runtime.IssueCommand(release))
        {
            _test.True(denied != null, "Expired release still returns its formal denied command batch.");
        }
        _test.True(fixture.Source.EquipmentSpellAbsorptionState.Energy == null,
            "Denied expired submission cannot recreate or consume a second stored-energy record.");
        _test.Eq(fixture.Enemy.GetCurrentHp(), enemyHpBeforePreview,
            "Denied expired submission leaves the target unchanged.");
    }

    private void FatalSpellAbsorptionCompletesTheFormalCommand()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        using (fixture.CastEquipmentUnit(AbsorbSkillId, fixture.Source)) { }
        using (fixture.CastEquipmentUnit(ToggleEvasionSkillId, fixture.Source)) { }

        fixture.Enemy.SetKnownSkillLevelTyped(CinderBoltSkillId, 7);
        fixture.Source.SetDamageResistanceTyped("fire", "double");
        fixture.Source.SetCurrentHp(10);

        using BattleEventBatch batch = fixture.CastKnownUnit(
            CinderBoltSkillId,
            fixture.Enemy,
            fixture.Source
        );
        string diagnostic = fixture.DescribeBatch(batch);
        DamageEventResult fatalDamageEvent = fixture.Resolver.ExecutionResults
            .SelectMany(result => result.DamageEvents ?? Array.Empty<DamageEventResult>())
            .Single();
        _test.Eq(
            fatalDamageEvent.PreShieldAbsorbedDamage,
            60,
            "the typed production damage event commits the prepared absorption capacity"
        );
        _test.True(
            batch.LogLinesTyped.Any(line =>
                line.Contains("吸收了 60 点法术伤害。", StringComparison.Ordinal)
            ),
            "the production normal single-target spell absorbs its 60-point cap before lethal HP damage; "
                + diagnostic
        );
        _test.False(
            fixture.Source.IsAlive(),
            "the residual post-absorption damage kills the unguarded robe wearer"
        );
        _test.Eq(
            fixture.Source.GetCurrentHp(),
            0,
            "the formal damage command commits the lethal residual damage"
        );
        _test.True(
            fixture.Source.EquipmentSpellAbsorptionState.Preparation == null
                && fixture.Source.EquipmentSpellAbsorptionState.Energy == null,
            "death cleanup leaves neither the consumed preparation nor stored spell energy"
        );
    }

    private void DistortionTouchMovesOnlyAfterAFailedSave()
    {
        using (var failed = VoidWalkerRuntimeFixture.Build())
        {
            _test.True(
                failed.Runtime.GetGridService().PlaceUnit(
                    failed.State,
                    failed.Enemy,
                    new Vector2I(2, 3),
                    true
                ),
                "the failed-save target can be formally placed adjacent to the wearer"
            );
            int hpBefore = failed.Enemy.GetCurrentHp();
            using (failed.CastEquipmentUnit(DistortionTouchSkillId, failed.Enemy)) { }
            _test.Eq(
                hpBefore - failed.Enemy.GetCurrentHp(),
                32,
                "failed Constitution save takes the full production 4D8 damage"
            );
            _test.Eq(
                failed.Enemy.GetAnchorCoord(),
                new Vector2I(4, 3),
                "failed Constitution save uses the formal knockback path for two cells"
            );
        }

        using (var saved = VoidWalkerRuntimeFixture.Build())
        {
            _test.True(
                saved.Runtime.GetGridService().PlaceUnit(
                    saved.State,
                    saved.Enemy,
                    new Vector2I(2, 3),
                    true
                ),
                "the successful-save target can be formally placed adjacent to the wearer"
            );
            saved.Resolver.SaveRoll = 20;
            int hpBefore = saved.Enemy.GetCurrentHp();
            Vector2I coordBefore = saved.Enemy.GetAnchorCoord();
            using (saved.CastEquipmentUnit(DistortionTouchSkillId, saved.Enemy)) { }
            _test.Eq(
                hpBefore - saved.Enemy.GetCurrentHp(),
                16,
                "successful Constitution save halves the production 4D8 damage"
            );
            _test.Eq(
                saved.Enemy.GetAnchorCoord(),
                coordBefore,
                "successful Constitution save does not trigger the conditional knockback"
            );
        }
    }

    private void VoidStepHasTwoFormalUsesPerBattle()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        using (fixture.CastEquipmentGround(VoidStepSkillId, new Vector2I(4, 1))) { }
        _test.Eq(
            fixture.Source.GetAnchorCoord(),
            new Vector2I(4, 1),
            "the first formal Void Step commits its legal landing cell"
        );
        using (fixture.CastEquipmentGround(VoidStepSkillId, new Vector2I(7, 1))) { }
        _test.Eq(
            fixture.Source.GetAnchorCoord(),
            new Vector2I(7, 1),
            "the second formal Void Step commits another legal landing cell"
        );

        fixture.BeginAction(fixture.Source);
        BattleSkillAccessResult exhausted = fixture.Validate(
            fixture.BuildEquipmentGroundCommand(VoidStepSkillId, new Vector2I(9, 1))
        );
        _test.False(exhausted.Allowed, "Void Step rejects a third use in the same battle");
        _test.Eq(
            exhausted.ErrorCode,
            new StringName("equipment_skill_usage_exhausted"),
            "Void Step exposes the formal per-battle exhaustion reason after two uses"
        );
    }

    private void VoidVeilBreaksWhenTheWearerAttacks()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        using (fixture.CastEquipmentUnit(VoidVeilSkillId, fixture.Source)) { }
        BattleConcealmentSource invisible = fixture.Source.ConcealmentState.Invisible;
        _test.True(invisible != null, "the formal Void Veil command grants magical invisibility");
        if (invisible != null)
            _test.Eq(invisible.ExpiresAtTu, 120, "Void Veil uses the production 120 TU duration");

        _test.True(
            fixture.Runtime.GetGridService().PlaceUnit(
                fixture.State,
                fixture.Enemy,
                new Vector2I(2, 3),
                true
            ),
            "the attack target can be formally placed adjacent to the invisible wearer"
        );
        using (fixture.CastEquipmentUnit(DistortionTouchSkillId, fixture.Enemy)) { }
        _test.True(
            fixture.Source.ConcealmentState.Invisible == null,
            "committing an attack reveals the Void Veil wearer"
        );
    }

    private void VoidGazeFrightensOnlyAfterAFailedSave()
    {
        using (var failed = VoidWalkerRuntimeFixture.Build())
        {
            int hpBefore = failed.Enemy.GetCurrentHp();
            using (failed.CastEquipmentUnit(VoidGazeSkillId, failed.Enemy)) { }
            _test.Eq(
                hpBefore - failed.Enemy.GetCurrentHp(),
                36,
                "failed Willpower save takes the full production 6D6 damage"
            );
            BattleStatusEffectState frightened = failed.Enemy.GetStatusEffect("frightened");
            _test.True(frightened != null, "failed Willpower save applies frightened");
            if (frightened != null)
                _test.Eq(frightened.duration, 120, "Void Gaze applies frightened for 120 TU");
        }

        using (var saved = VoidWalkerRuntimeFixture.Build())
        {
            saved.Resolver.SaveRoll = 20;
            int hpBefore = saved.Enemy.GetCurrentHp();
            using (saved.CastEquipmentUnit(VoidGazeSkillId, saved.Enemy)) { }
            _test.Eq(
                hpBefore - saved.Enemy.GetCurrentHp(),
                18,
                "successful Willpower save halves the production 6D6 damage"
            );
            _test.False(
                saved.Enemy.HasStatusEffect("frightened"),
                "successful Willpower save blocks frightened"
            );
        }
    }

    private void VoidTouchVariantsShareDailyUsageAndUseFormUpgrade()
    {
        (StringName VariantId, BattleCommandCategory Category, bool InForm)[] cases =
        {
            ("void_touch_attack", BattleCommandCategory.Attack, false),
            ("void_touch_spell", BattleCommandCategory.Spell, false),
            ("void_touch_move", BattleCommandCategory.Move, true),
        };

        foreach ((StringName variantId, BattleCommandCategory category, bool inForm) in cases)
        {
            using var fixture = VoidWalkerRuntimeFixture.Build();
            if (inForm)
            {
                BattleSkillAccessResult inactiveEnd = fixture.Validate(
                    fixture.BuildEquipmentUnitCommand(EndIncarnationSkillId, fixture.Source)
                );
                _test.Eq(
                    inactiveEnd.ErrorCode,
                    new StringName("equipment_form_inactive"),
                    "end-form uses the generic inactive-form reason before activation"
                );
                using (fixture.CastEquipmentUnit(IncarnationSkillId, fixture.Source)) { }
                _test.True(
                    BattleEquipmentSpatialRules.IsFormActive(fixture.Source, 0),
                    "the production incarnation command activates the full-set form"
                );
            }

            int hpBefore = fixture.Enemy.GetCurrentHp();
            using (fixture.CastEquipmentUnit(TouchSkillId, fixture.Enemy, variantId)) { }
            int expectedDamage = inForm ? 60 : 40;
            _test.Eq(
                hpBefore - fixture.Enemy.GetCurrentHp(),
                expectedDamage,
                $"{variantId} uses the production {(inForm ? "6D10 form" : "4D10 base")} damage"
            );
            BattleStatusEffectState seal = fixture.Enemy.GetStatusEffect("command_seal");
            _test.True(seal != null, $"{variantId} applies command_seal on a failed save");
            if (seal != null)
            {
                _test.Eq(seal.CommandLockCategory, category, $"{variantId} freezes its selected category");
                _test.Eq(
                    seal.duration,
                    inForm ? 120 : 60,
                    $"{variantId} uses the correct base/form status duration"
                );
            }
            DamageEventResult damageEvent = fixture.Resolver.ExecutionResults
                .SelectMany(result => result.DamageEvents ?? Array.Empty<DamageEventResult>())
                .Single();
            _test.Eq(
                damageEvent.SaveResult.Dc,
                inForm ? 22 : 20,
                $"{variantId} uses the correct base/form save DC"
            );

            fixture.BeginAction(fixture.Source);
            StringName alternateVariant = variantId == "void_touch_attack"
                ? new StringName("void_touch_spell")
                : new StringName("void_touch_attack");
            BattleSkillAccessResult alternate = fixture.Validate(
                fixture.BuildEquipmentUnitCommand(TouchSkillId, fixture.Enemy, alternateVariant)
            );
            _test.False(alternate.Allowed, $"{variantId} spends the shared Void Touch allowance");
            _test.Eq(
                alternate.ErrorCode,
                new StringName("equipment_skill_usage_exhausted"),
                "all three variants share one world-day disabled reason"
            );
        }
    }

    private void BlackHolePullsMultipleTargetsInStableOrder()
    {
        foreach (bool reverseInstallation in new[] { false, true })
        {
            using var fixture = VoidWalkerRuntimeFixture.Build(reverseInstallation);
            Vector2I center = new(5, 3);
            int alphaHpBefore = fixture.Enemy.GetCurrentHp();
            int betaHpBefore = fixture.SecondEnemy.GetCurrentHp();
            using (fixture.CastEquipmentGround(BlackHoleSkillId, center)) { }
            _test.Eq(
                fixture.Enemy.GetCurrentHp(),
                alphaHpBefore - 48,
                "black hole damages the first production target"
            );
            _test.Eq(
                fixture.SecondEnemy.GetCurrentHp(),
                betaHpBefore - 48,
                "black hole damages the second production target"
            );
            _test.Eq(
                fixture.Enemy.GetAnchorCoord(),
                center,
                "lexically first target reaches the shared center"
            );
            _test.Eq(
                fixture.SecondEnemy.GetAnchorCoord(),
                new Vector2I(6, 3),
                "the next target stops at the last legal cell instead of overlapping"
            );
        }
    }

    private void RemovingEquipmentSourcesClearsRuntimeState()
    {
        using var fixture = VoidWalkerRuntimeFixture.Build();
        using (fixture.CastEquipmentUnit(AbsorbSkillId, fixture.Source)) { }
        using (fixture.CastEquipmentUnit(ToggleEvasionSkillId, fixture.Source)) { }
        using (fixture.CastKnownUnit(CinderBoltSkillId, fixture.Enemy, fixture.Source)) { }
        using (fixture.CastEquipmentUnit(IncarnationSkillId, fixture.Source)) { }
        _test.True(
            fixture.Source.EquipmentSpellAbsorptionState.Energy != null,
            "cleanup fixture has real stored spell energy"
        );
        _test.True(
            BattleEquipmentSpatialRules.IsFormActive(fixture.Source, 0),
            "cleanup fixture has an active full-set form"
        );

        fixture.Source.GetEquipmentView().ClearSlot("body");
        fixture.Runtime._unit_factory.RefreshBattleUnit(fixture.Source);
        fixture.Runtime.ReconcileEquipmentTemporalState();

        _test.Eq(
            fixture.Source.EquipmentSpellAbsorptionState.Sources.Count,
            0,
            "removing the robe removes the production absorption source"
        );
        _test.True(
            fixture.Source.EquipmentSpellAbsorptionState.Preparation == null
                && fixture.Source.EquipmentSpellAbsorptionState.Energy == null,
            "source reconciliation clears prepared and stored absorption state"
        );
        _test.False(
            BattleEquipmentSpatialRules.IsFormActive(fixture.Source, 0),
            "dropping below ten pieces immediately clears the incarnation permission"
        );
        _test.False(
            fixture.Source.EquipmentSpatialState.Sources.Any(source =>
                source.Profile.Kind == EquipmentSpatialProfileKind.Form
            ),
            "the removed full-set threshold no longer publishes a form source"
        );
    }

    internal sealed class InspectDamageResolver : FixedRollDamageResolver
    {
        // Command submission can query detached damage scenarios before committing the attack.
        internal readonly List<AttackEffectResolutionResult> ExecutionResults = new();
        internal int SaveRoll { get; set; } = 1;

        internal override AttackEffectResolutionResult ResolveAttackEffects(
            BattleUnitState source,
            BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        )
        {
            AttackEffectResolutionResult result = base.ResolveAttackEffects(
                source,
                target,
                effects,
                attackCheck,
                attackContext
            );
            if (attackContext?.IsPreview != true)
                ExecutionResults.Add(result);
            return result;
        }

        internal override AttackEffectResolutionResult ResolveEffects(
            BattleUnitState source,
            BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects,
            DamageResolutionContext context
        )
        {
            AttackEffectResolutionResult result = base.ResolveEffects(
                source,
                target,
                effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(
                    new[] { SaveRoll }
                )
            );
            if (context?.IsPreview != true)
                ExecutionResults.Add(result);
            return result;
        }
    }

    internal sealed class VoidWalkerRuntimeFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly InspectDamageResolver Resolver = new();
        internal readonly ContentSnapshot Snapshot;
        internal readonly BattleState State;
        internal readonly BattleUnitState Source;
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState SecondEnemy;

        internal static VoidWalkerRuntimeFixture Build(bool reverseEnemyInstallation = false) =>
            new(reverseEnemyInstallation);

        private VoidWalkerRuntimeFixture(bool reverseEnemyInstallation)
        {
            Snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var party = new PartyState();
            var member = new PartyMemberState
            {
                member_id = "void_walker",
                display_name = "Void Walker",
                progression = new UnitProgress
                {
                    unit_id = "void_walker",
                    display_name = "Void Walker",
                },
                equipment_state = new EquipmentState(),
            };
            foreach (
                (string slotId, string itemId) in new[]
                {
                    ("head", "armor_void_walker_head"),
                    ("body", "armor_void_walker_body"),
                    ("hands", "armor_void_walker_hands"),
                    ("feet", "armor_void_walker_feet"),
                    ("cloak", "acc_void_walker_cloak"),
                    ("necklace", "acc_void_walker_necklace"),
                    ("ring_1", "acc_void_walker_ring_1"),
                    ("ring_2", "acc_void_walker_ring_2"),
                    ("special_trinket", "acc_void_walker_trinket"),
                    ("badge", "acc_void_walker_badge"),
                }
            )
            {
                member.equipment_state.SetEquippedEntry(
                    slotId,
                    itemId,
                    new StringName[] { slotId },
                    EquipmentInstanceState.CreateInstance(itemId, $"test:{itemId}")
                );
            }
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
            party.leader_member_id = member.member_id;
            party.main_character_member_id = member.member_id;
            _characters.setup(
                party,
                Snapshot.Skills,
                Snapshot.Professions,
                Snapshot.Achievements,
                Snapshot.Items,
                Snapshot.Quests,
                Snapshot.Traits,
                null,
                new ProgressionIdentityCatalogData(),
                Snapshot.GearSets
            );
            Runtime.setup(
                _characters,
                Snapshot.Skills,
                item_defs: Snapshot.Items,
                trait_defs: Snapshot.Traits,
                equipment_ability_bindings: Snapshot.EquipmentAbilityBindings
            );
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(10));
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, Resolver);

            Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            ConfigureUnit(Source, "player", new Vector2I(1, 3), 400);
            Enemy = BattleTestFixture.BuildUnit(
                "alpha_enemy",
                "enemy",
                new Vector2I(3, 3),
                currentHp: 400
            );
            SecondEnemy = BattleTestFixture.BuildUnit(
                "beta_enemy",
                "enemy",
                new Vector2I(7, 3),
                currentHp: 400
            );
            ConfigureUnit(Enemy, "enemy", new Vector2I(3, 3), 400);
            ConfigureUnit(SecondEnemy, "enemy", new Vector2I(7, 3), 400);
            Enemy.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 100);
            Enemy.AddKnownActiveSkill(CinderBoltSkillId);
            Enemy.SetKnownSkillLevelTyped(CinderBoltSkillId, 1);

            State = BattleTestFixture.BuildFlatState("void_walker_runtime", new Vector2I(10, 7));
            State.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = 0 }
                )
            );
            BattleUnitState[] enemies = reverseEnemyInstallation
                ? new[] { SecondEnemy, Enemy }
                : new[] { Enemy, SecondEnemy };
            BattleTestFixture.InstallUnits(State, new[] { Source }, enemies);
            Runtime.SetupStateForTests(State);
            BeginAction(Source);
        }

        internal void BeginAction(BattleUnitState unit)
        {
            unit.SetCurrentAp(2);
            unit.ResetPerTurnCharges();
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = unit.unit_id;
            Runtime.OnEquipmentActivationAccepted(unit);
        }

        internal BattleCommand BuildEquipmentUnitCommand(
            StringName skillId,
            BattleUnitState target,
            StringName variantId = default
        )
        {
            BattleAvailableSkillEntry entry = EquipmentEntry(skillId);
            BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
                Source,
                target,
                entry,
                skillId
            );
            command.skill_variant_id = variantId ?? new StringName("");
            return command;
        }

        internal BattleSkillAccessResult Validate(BattleCommand command) =>
            new BattleSkillAvailabilityService(
                Snapshot.Skills,
                Snapshot.EquipmentAbilityBindings,
                Snapshot.Items
            ).ValidateSkillCommandEntryAccess(
                State,
                command,
                BattleSkillAvailabilityConsumer.PreviewExecution,
                0
            );

        internal BattleEventBatch CastEquipmentUnit(
            StringName skillId,
            BattleUnitState target,
            StringName variantId = default
        )
        {
            BeginAction(Source);
            return Execute(BuildEquipmentUnitCommand(skillId, target, variantId));
        }

        internal BattleEventBatch CastEquipmentGround(StringName skillId, Vector2I coord)
        {
            BeginAction(Source);
            return Execute(BuildEquipmentGroundCommand(skillId, coord));
        }

        internal BattleCommand BuildEquipmentGroundCommand(StringName skillId, Vector2I coord)
        {
            BattleAvailableSkillEntry entry = EquipmentEntry(skillId);
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = Source.unit_id,
                skill_entry_id = entry.EntryRef.SkillEntryId,
                skill_id = skillId,
                target_coord = coord,
            };
            command.AddTargetCoord(coord);
            return command;
        }

        internal BattleEventBatch CastKnownUnit(
            StringName skillId,
            BattleUnitState caster,
            BattleUnitState target
        )
        {
            BeginAction(caster);
            return Execute(BuildKnownUnitCommand(skillId, caster, target));
        }

        internal static BattleCommand BuildKnownUnitCommand(
            StringName skillId,
            BattleUnitState caster,
            BattleUnitState target
        )
        {
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = caster.unit_id,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
                skill_id = skillId,
                target_unit_id = target.unit_id,
                target_coord = target.GetAnchorCoord(),
            };
            command.AddTargetUnitId(target.unit_id);
            return command;
        }

        internal EquipmentInstanceState RequireEquippedInstance(StringName slotId)
        {
            EquipmentInstanceState instance = Source.GetEquipmentView()
                ?.GetEntry(slotId)
                ?.GetEquipmentInstance();
            return instance
                ?? throw new InvalidOperationException($"missing equipped instance in {slotId}");
        }

        private BattleAvailableSkillEntry EquipmentEntry(StringName skillId)
        {
            BattleSkillAvailabilityView view = new BattleSkillAvailabilityService(
                Snapshot.Skills,
                Snapshot.EquipmentAbilityBindings,
                Snapshot.Items
            ).BuildView(
                new BattleSkillAvailabilityQuery
                {
                    User = Source,
                    IncludeKnownSkills = false,
                    IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                    WorldStep = 0,
                    BattleState = State,
                }
            );
            return view.SkillEntries.Single(entry => entry.EntryRef.SkillId == skillId);
        }

        internal BattleEventBatch Execute(BattleCommand command)
        {
            LiveUnitStateSnapshot sourceBeforePreview = CaptureLiveUnitState(Source);
            LiveUnitStateSnapshot enemyBeforePreview = CaptureLiveUnitState(Enemy);
            LiveUnitStateSnapshot secondEnemyBeforePreview = CaptureLiveUnitState(SecondEnemy);
            BattlePreview preview = Runtime.PreviewCommand(command);
            try
            {
                if (preview?.allowed != true)
                {
                    throw new InvalidOperationException(
                        $"{command.skill_id} preview blocked: "
                            + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
                    );
                }
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
                LiveUnitStateSnapshot sourceAfterPreview = CaptureLiveUnitState(Source);
                LiveUnitStateSnapshot enemyAfterPreview = CaptureLiveUnitState(Enemy);
                LiveUnitStateSnapshot secondEnemyAfterPreview = CaptureLiveUnitState(SecondEnemy);
                if (
                    sourceAfterPreview != sourceBeforePreview
                    || enemyAfterPreview != enemyBeforePreview
                    || secondEnemyAfterPreview != secondEnemyBeforePreview
                )
                {
                    throw new InvalidOperationException(
                        $"{command.skill_id} preview mutated live unit state: "
                            + $"source {sourceBeforePreview} -> {sourceAfterPreview}; "
                            + $"enemy {enemyBeforePreview} -> {enemyAfterPreview}; "
                            + $"second_enemy {secondEnemyBeforePreview} -> {secondEnemyAfterPreview}"
                    );
                }
            }
            Resolver.ExecutionResults.Clear();
            return Runtime.IssueCommand(command)
                ?? throw new InvalidOperationException($"{command.skill_id} returned no event batch");
        }

        internal string DescribeBatch(BattleEventBatch batch)
        {
            if (batch == null)
                return "batch=<null>";
            string logs = string.Join(" || ", batch.LogLinesTyped.Select(line => line ?? "<null>"));
            string reports = string.Join(
                " || ",
                batch.ReportEntriesTyped.Select(FormatDiagnosticValue)
            );
            return $"logs=[{logs}], reports=[{reports}], "
                + $"source={CaptureLiveUnitState(Source)}, enemy={CaptureLiveUnitState(Enemy)}, "
                + $"second_enemy={CaptureLiveUnitState(SecondEnemy)}";
        }

        private static LiveUnitStateSnapshot CaptureLiveUnitState(BattleUnitState unit)
        {
            BattleEquipmentSpellAbsorptionPreparation preparation =
                unit?.EquipmentSpellAbsorptionState?.Preparation;
            BattleEquipmentSpellAbsorptionEnergy energy =
                unit?.EquipmentSpellAbsorptionState?.Energy;
            return new LiveUnitStateSnapshot(
                unit?.unit_id.ToString() ?? "<null>",
                preparation?.SourceKey ?? "",
                preparation?.ExpiresAtTu ?? -1,
                energy?.SourceKey ?? "",
                energy?.Value ?? -1,
                energy?.ExpiresAtTu ?? -1,
                unit?.GetCurrentHp() ?? -1,
                unit?.GetCurrentMp() ?? -1,
                unit?.GetAnchorCoord() ?? new Vector2I(int.MinValue, int.MinValue)
            );
        }

        private static string FormatDiagnosticValue(object value)
        {
            if (value == null)
                return "<null>";
            if (value is string text)
                return text;
            if (value is IReadOnlyDictionary<string, object> dictionary)
            {
                return "{"
                    + string.Join(
                        ",",
                        dictionary
                            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                            .Select(pair => $"{pair.Key}={FormatDiagnosticValue(pair.Value)}")
                    )
                    + "}";
            }
            if (value is IEnumerable values)
            {
                return "["
                    + string.Join(
                        ",",
                        values.Cast<object>().Select(FormatDiagnosticValue)
                    )
                    + "]";
            }
            return value.ToString() ?? "<null>";
        }

        private sealed record LiveUnitStateSnapshot(
            string UnitId,
            string PreparationSourceKey,
            int PreparationExpiresAtTu,
            string EnergySourceKey,
            int EnergyValue,
            int EnergyExpiresAtTu,
            int Hp,
            int Mp,
            Vector2I Anchor
        )
        {
            public override string ToString() =>
                $"{UnitId}(prep={PreparationSourceKey}@{PreparationExpiresAtTu},"
                + $"energy={EnergySourceKey}:{EnergyValue}@{EnergyExpiresAtTu},"
                + $"hp={Hp},mp={Mp},anchor=({Anchor.X},{Anchor.Y}))";
        }

        private static void ConfigureUnit(
            BattleUnitState unit,
            StringName factionId,
            Vector2I coord,
            int hp
        )
        {
            unit.faction_id = factionId;
            unit.control_mode = factionId == "player" ? "manual" : "ai";
            unit.SetAnchorCoord(coord);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
            unit.attribute_snapshot.SetValue(AttributeService.MP_MAX, 200);
            unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
            unit.attribute_snapshot.SetValue(AttributeService.CONSTITUTION_MODIFIER, 0);
            unit.attribute_snapshot.SetValue(AttributeService.AGILITY_MODIFIER, 0);
            unit.SetCurrentHp(hp);
            unit.SetCurrentMp(200);
            unit.SetCurrentStamina(200);
            unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
            _characters.Dispose();
        }
    }
}
