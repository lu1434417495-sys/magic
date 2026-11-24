using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_charge_command_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly StringName BindingId = "test_charge_binding";
    private static readonly StringName PoolId = "test_charge_pool";
    private static readonly StringName RangeBindingId = "test_charge_range_bonus";
    private const string SourceKey = "test:equipment::test_charge_binding";
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestSourceLedgerAndMovement();
            TestEquipmentRangeBonusExtendsFormalChargeAndGrantsOpportunity();
            TestShieldThenAbsorptionAndBranches();
            TestCommandPacketsReservationsAndDeath();
            TestConvertedComponentsStayNonNative();
            TestFatalContinuationConsumesOnlySurvivingBranch();
            TestRealAiCandidateSelectsAndScoresOptions();
            TestEquipmentSkillParentResonance();
            TestPendingCastReservationCompletionAndCancellation();
            TestWindupReservationCompletionAndInterruption();
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        RequestTestExit(_test.Finish("Equipment charge command regression"));
    }

    private void TestEquipmentRangeBonusExtendsFormalChargeAndGrantsOpportunity()
    {
        SkillDefinition charge = TestSkillDefinitionProjection.LoadSkillDefinition("charge");
        BattleUnitState source = ChargeUnit("range_charger", "ally", new Vector2I(1, 1));
        BattleUnitState target = ChargeUnit("range_target", "enemy", new Vector2I(8, 1));
        var rangeBinding = new EquipmentAbilityBindingDefinition
        {
            BindingId = RangeBindingId,
            ChargeRangeBonus = 2,
            Reactions = new[]
            {
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = "reaction.test_charge_opportunity",
                    Trigger = EquipmentAbilityTriggerKind.OnDamageRoll,
                    Timing = EquipmentAbilityTimingKind.BeforeDamage,
                    Actions = new[]
                    {
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "action.test_charge_opportunity",
                            Kind = EquipmentAbilityActionKind.AddDamageDice,
                            PayloadDefinition = new AddDamageDiceActionPayloadDefinition
                            {
                                TargetSelector = "holder",
                                DamageTypeMode =
                                    EquipmentAbilityDamageTypeModeContentRules.InheritPrimary,
                                RequireWeaponDamage = false,
                                OncePerCommandTarget = true,
                                MeleeOnly = true,
                                RequireChargeOpportunity = true,
                                ReplacementGroupId = "test_charge_damage",
                                ReplacementPriority = 20,
                                Dice = new DiceExpressionDefinition
                                {
                                    Terms = new[]
                                    {
                                        new DiceExpressionTermDefinition
                                        {
                                            DiceCount = 1,
                                            DiceSides = 4,
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            [RangeBindingId] = rangeBinding,
        };
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "equipment_charge_range_bonus",
            new Vector2I(10, 4),
            new[] { source },
            new[] { target }
        );
        fixture.Runtime.setup(
            equipment_ability_bindings: bindings,
            skill_definitions: new Dictionary<StringName, SkillDefinition>
            {
                [charge.SkillId] = charge,
            }
        );
        fixture.Runtime.SetupStateForTests(fixture.State);
        source.AddKnownActiveSkill(charge.SkillId);
        source.SetKnownSkillLevelTyped(charge.SkillId, 0, preserveZero: true);
        source.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "projected:test_charge_range_instance",
                    EquipmentDefId = "item.test.charge_range",
                    SourceEquipmentInstanceId = "test_charge_range_instance",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new List<StringName> { RangeBindingId },
                },
            },
            Array.Empty<BattleTemporalProgressModifierState>()
        );

        BattleCommand withinBonusRange = ChargeCommand(source, charge, new Vector2I(6, 1));
        BattleCommand beyondBonusRange = ChargeCommand(source, charge, new Vector2I(7, 1));
        BattlePreview allowedPreview = fixture.Runtime.PreviewCommand(withinBonusRange);
        BattlePreview blockedPreview = fixture.Runtime.PreviewCommand(beyondBonusRange);
        try
        {
            _test.True(
                allowedPreview.allowed,
                $"base range 3 plus equipment +2 should allow a five-cell formal charge: {string.Join(" | ", allowedPreview.log_lines)}"
            );
            _test.False(
                blockedPreview.allowed,
                "a charge six cells away should remain outside the equipment-extended range."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(allowedPreview);
            BattleTestFixture.DisposeBattlePreview(blockedPreview);
        }

        BattleEquipmentAbilityRuntimeService equipmentService =
            fixture.Runtime.GetEquipmentAbilityRuntimeService();
        var previewOnlyMelee = new BattleAttackActionContext(
            new BattleAttackActionId(9000),
            1,
            BattleEffectOrigin.PlayerCommand(),
            BattleAttackDeliveryKind.MeleeWeapon,
            new BattleRootDamageCommandState()
        );
        equipmentService.ConsumeChargeOpportunityForAttack(source, target, previewOnlyMelee);
        _test.Eq(
            previewOnlyMelee.ReservedChargeOpportunitySourceKey,
            "",
            "formal charge preview must not grant a live first-melee opportunity."
        );

        using BattleEventBatch batch = fixture.Runtime.IssueCommand(withinBonusRange);
        _test.Eq(
            source.GetAnchorCoord(),
            new Vector2I(6, 1),
            $"the formally submitted charge should move through all five cells: {string.Join(" | ", batch.LogLinesTyped)}"
        );
        fixture.Runtime.GetGridService().MoveUnitForce(
            fixture.State,
            target,
            new Vector2I(7, 1)
        );
        var firstMelee = new BattleAttackActionContext(
            new BattleAttackActionId(9001),
            1,
            BattleEffectOrigin.PlayerCommand(),
            BattleAttackDeliveryKind.MeleeWeapon,
            new BattleRootDamageCommandState()
        );
        equipmentService.ConsumeChargeOpportunityForAttack(source, target, firstMelee);
        _test.True(
            firstMelee.ReservedChargeOpportunitySourceKey.Length > 0,
            "a real charge move should grant its next melee attempt the charge opportunity."
        );
        _test.Eq(
            firstMelee.ReservedChargeOpportunityTargetId,
            target.unit_id,
            "the post-charge opportunity should bind to the first melee attempt target."
        );
    }

    private static BattleCommand ChargeCommand(
        BattleUnitState source,
        SkillDefinition charge,
        Vector2I targetCoord
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = source.unit_id,
            skill_id = charge.SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(charge.SkillId),
            skill_variant_id = "charge_line",
            target_coord = targetCoord,
        };
        command.AddTargetCoord(targetCoord);
        return command;
    }

    private static BattleUnitState ChargeUnit(
        StringName id,
        StringName faction,
        Vector2I coord
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 100);
        unit.ControlModeKind = BattleUnitControlMode.Manual;
        unit.SetCurrentStamina(100);
        unit.SetCurrentMovePoints(12);
        unit.attribute_snapshot.SetValue("stamina_max", 100);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetUnarmedWeaponProjectionTyped();
        return unit;
    }
    private void TestSourceLedgerAndMovement()
    {
        using var fixture = new Fixture();
        var service = fixture.Runtime.GetEquipmentAbilityRuntimeService();
        var source = fixture.Source;
        source.EquipmentChargeState = new();
        service.InitializeCharges(source);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),1,"initial source grants one token");
        service.InitializeCharges(source);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),1,"initial marker prevents second grant");
        service.ChargeMoveEnded(source,Vector2I.Zero,new(2,0),true,0);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),1,"net distance two cannot charge");
        service.ChargeMoveEnded(source,Vector2I.Zero,new(3,0),false,0);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),1,"forced movement cannot charge");
        service.ChargeMoveEnded(source,Vector2I.Zero,new(3,0),true,0,new HashSet<string> { SourceKey });
        _test.Eq(source.EquipmentChargeState.Available(PoolId),2,"ordinary net distance three charges");
        service.ChargeMoveEnded(source,Vector2I.Zero,new(3,0),true,79);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),2,"79 TU retains cooldown");
        service.ChargeMoveEnded(source,Vector2I.Zero,new(3,0),true,80);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),3,"80 TU expires cooldown");
        service.ChargeMoveEnded(source,Vector2I.Zero,new(3,0),true,160);
        _test.Eq(source.EquipmentChargeState.NextMoveChargeTu[PoolId],160,"full pool does not restart cooldown");
        var clone = source.DuplicateForPreview();
        clone.EquipmentChargeState.RemoveSource(SourceKey);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),3,"detached tokens are independent");
        source.EquipmentChargeState.RemoveSource(SourceKey);
        service.InitializeCharges(source);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),0,"source re-equip cannot replay initial grant");
        _test.Eq(source.EquipmentChargeState.NextMoveChargeTu[PoolId],160,"source loss preserves move ledger");
        source.EquipmentChargeState.Add(PoolId,3,"other",true);
        service.RefillCharges(source,PoolId,SourceKey);
        _test.Eq(source.EquipmentChargeState.Available(PoolId),3,"form matures existing and fills capacity");
        _test.True(source.EquipmentChargeState.Pools[PoolId].Tokens.Any(t => t.SourceKey == "other"),"refill preserves original token provenance");
    }
    private void TestShieldThenAbsorptionAndBranches()
    {
        using var fixture = new Fixture();
        var unit = fixture.Source;
        var attacker = fixture.Target;
        unit.EquipmentChargeState = new();
        unit.SetDamageResistanceTyped("lightning","half");
        unit.ReplaceShieldStateTyped(4,4,100,"test_shield",unit.unit_id,"test");
        var rolls = new BattleIncomingDamageConversionRollSnapshot();
        rolls.RollResults["charge_absorb::"+SourceKey+"::battery"] = true;
        var context = Context(fixture.State).WithIncomingConversionRollSnapshot(rolls);
        var result = fixture.Runtime.GetDamageResolver().ResolveEffects(attacker,unit,new[] { Damage("lightning",20) },context);
        _test.Eq(result.ShieldAbsorbed,4,"shield is drained before absorb");
        _test.Eq(result.HpDamage,0,"successful absorb prevents the six remaining HP damage");
        _test.Eq(unit.EquipmentChargeState.Pending(PoolId),1,"absorption adds one next-activation token");
        _test.Eq(unit.EquipmentChargeState.Available(PoolId),0,"absorbed token cannot discharge immediately");
        fixture.Runtime.GetEquipmentAbilityRuntimeService().ChargeActivationStarted(unit);
        _test.Eq(unit.EquipmentChargeState.Available(PoolId),1,"own activation matures token");
        unit.EquipmentChargeState = new();
        unit.SetCurrentHp(100);
        unit.ReplaceShieldStateTyped(4,4,100,"test_shield",unit.unit_id,"test");
        rolls = new(); rolls.RollResults["charge_absorb::"+SourceKey+"::battery"] = false;
        result = fixture.Runtime.GetDamageResolver().ResolveEffects(attacker,unit,new[] { Damage("lightning",20) },
            Context(fixture.State).WithIncomingConversionRollSnapshot(rolls));
        _test.Eq(result.HpDamage,6,"failed absorb retains canonical postshield HP damage");
        _test.Eq(unit.EquipmentChargeState.Available(PoolId),1,"surviving primary HP loss charges immediately");
        _test.Eq(unit.EquipmentChargeState.Pending(PoolId),0,"failure cannot also add pending token");
        unit.EquipmentChargeState = new(); unit.SetCurrentHp(100);
        unit.ReplaceShieldStateTyped(4,4,100,"test_shield",unit.unit_id,"test");
        var working = BattleDamagePreviewWorkingSet.CreateDetached(attacker,unit,fixture.State);
        var preview = fixture.Runtime.GetDamageResolver().PreviewDamageScoreOnWorkingSetTyped(working,Damage("lightning",20),Context(fixture.State));
        _test.Eq(preview.HpDamage,3,"50 percent preview enumerates zero and six HP branches");
        _test.Eq(unit.GetCurrentHp(),100,"preview never mutates real HP");
        _test.Eq(unit.GetShieldStateTyped().CurrentHp,4,"preview never drains real shield");
        _test.Eq(unit.EquipmentChargeState.Available(PoolId)+unit.EquipmentChargeState.Pending(PoolId),0,"preview never adds real tokens");
        _test.True(working.HasContinuationState,"absorption branches retain distinct continuation state");
        result = fixture.Runtime.GetDamageResolver().ResolveEffects(unit,unit,new[] { Damage("lightning",20) },Context(fixture.State));
        _test.Eq(unit.EquipmentChargeState.Available(PoolId)+unit.EquipmentChargeState.Pending(PoolId),0,"self damage cannot charge");
    }
    private void TestConvertedComponentsStayNonNative()
    {
        using (var fixture = new Fixture("lightning","fire"))
        {
            var target=fixture.Source; target.EquipmentChargeState=new();
            target.SetDamageResistanceTyped("fire","half");
            target.ReplaceShieldStateTyped(4,4,100,"test_shield",target.unit_id,"test");
            var working=BattleDamagePreviewWorkingSet.CreateDetached(fixture.Target,target,fixture.State);
            var preview=fixture.Runtime.GetDamageResolver().PreviewDamageScoreOnWorkingSetTyped(working,Damage("lightning",20),Context(fixture.State));
            _test.Eq(preview.HpDamage,8,"converted fire survives both absorption branches: mean of five and eleven");
            var rolls=new BattleIncomingDamageConversionRollSnapshot();
            rolls.RollResults["charge_absorb::"+SourceKey+"::battery"]=true;
            var result=fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Target,target,new[]{Damage("lightning",20)},
                Context(fixture.State).WithIncomingConversionRollSnapshot(rolls));
            _test.Eq(result.HpDamage,5,"absorption removes only native lightning remainder, not converted fire");
            _test.Eq(result.ShieldAbsorbed,4,"conversion and absorption retain one parent shield budget");
            _test.Eq(result.DamageEvents.Length,1,"converted components stay within one native event");
            _test.Eq(result.DamageEvents[0].EquipmentAbsorbedHpDamage,6,"trace exposes six native damage absorbed");
            _test.Eq(target.EquipmentChargeState.Pending(PoolId),1,"native absorption adds one delayed token");
            _test.Eq(target.EquipmentChargeState.Available(PoolId),0,"remaining converted fire cannot also charge");
        }
        using (var fixture = new Fixture("physical_slash","lightning"))
        {
            var target=fixture.Source; target.EquipmentChargeState=new();
            target.SetDamageResistanceTyped("lightning","half");
            var rolls=new BattleIncomingDamageConversionRollSnapshot();
            rolls.RollResults["charge_absorb::"+SourceKey+"::battery"]=true;
            var result=fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Target,target,new[]{Damage("physical_slash",20)},
                Context(fixture.State).WithIncomingConversionRollSnapshot(rolls));
            _test.Eq(result.HpDamage,15,"converted lightning is not a native lightning event");
            _test.Eq(result.DamageEvents[0].EquipmentAbsorbedHpDamage,0,"converted lightning cannot absorb");
            _test.Eq(target.EquipmentChargeState.Available(PoolId)+target.EquipmentChargeState.Pending(PoolId),0,"converted lightning cannot generate either token kind");
        }
    }
    private void TestFatalContinuationConsumesOnlySurvivingBranch()
    {
        using var fixture=new Fixture(fatalChance:5000);
        var source=fixture.Source;var target=fixture.Target;
        source.EquipmentChargeState=new();fixture.Runtime.GetEquipmentAbilityRuntimeService().InitializeCharges(source);
        target.SetCurrentHp(10);
        var command=new BattleCommand {command_type="skill"};
        command.SetEquipmentMeleeAugment(PoolId,"burst",1);
        fixture.BeginCommand(command,out _);
        var working=BattleDamagePreviewWorkingSet.CreateDetached(source,target,fixture.State);
        var estimate=fixture.Runtime.GetDamageResolver().PreviewDamageEffectOnWorkingSetTyped(working,Damage("physical_slash",20,true),
            Context(fixture.State),BattleDamagePreviewRollMode.Maximum);
        _test.Eq(estimate.LethalProbabilityBasisPoints,10000,"surviving fatal branch is then killed by discharge");
        _test.Eq(working.ContinuationBranches.Count,2,"dead parent and rescued-then-discharged branches retain different resources");
        _test.True(working.ContinuationBranches.All(branch=>!branch.TargetUnit.IsAlive()),"all final continuations include postrescue followup damage");
        _test.Eq(working.ContinuationBranches.Count(branch=>branch.SourceUnit.EquipmentChargeState.Available(PoolId)==0),1,
            "only rescued branch spends one token");
        _test.True(working.ContinuationBranches.All(branch=>branch.SourceUnit.EquipmentChargeState.CurrentCommand.BurstRemaining==1),
            "discharge lethal branch never submits or spends ring");
        _test.Eq(source.EquipmentChargeState.Available(PoolId),1,"fatal branching leaves live token unchanged");
        _test.Eq(target.GetCurrentHp(),10,"fatal branching leaves live target unchanged");
    }
    private void TestRealAiCandidateSelectsAndScoresOptions()
    {
        using var fixture=new Fixture();
        var source=fixture.Source;
        source.EquipmentChargeState=new();fixture.Runtime.GetEquipmentAbilityRuntimeService().InitializeCharges(source);
        using var scores=new BattleAiScoreService();scores.Setup(fixture.Runtime.GetDamageResolver());
        var context=new BattleAiContext();
        context.ResetForDecision(fixture.State,source,fixture.Runtime.GetGridService(),null,fixture.Skills,false,
            equipmentAbilityBindings:fixture.Bindings,basicAttackSkillId:fixture.Skill.SkillId);
        context.preview_command_callback=fixture.Runtime.PreviewCommand;
        context.skill_cast_block_reason_callback=(_,_)=>BattleSkillCastBlockReasonKind.None;
        context.skill_score_input_callback=(scoreContext,definition,command,preview,effects,metadata,facts)=>
            scores.BuildSkillScoreInput(scoreContext,definition,command,preview,effects,metadata,facts);
        var baseline=new BattleCommand {command_type="skill",unit_id=source.unit_id,skill_id=fixture.Skill.SkillId,target_unit_id=fixture.Target.unit_id};
        var baselinePreview=fixture.Runtime.PreviewCommand(baseline);
        var baselineScore=scores.BuildSkillScoreInput(context,fixture.Skill,baseline,baselinePreview,fixture.Skill.CombatProfile.EffectDefinitions);
        var guard=new BattleAiMutationGuard();guard.Capture(context);
        scores.BeginDecisionScope(fixture.State,source);
        BattleAiDecision decision=null;
        try
        {
            var action=new UseUnitSkillActionDefinition("test_charge_ai","test",BattleAiActionIntent.Offense,
                new[]{fixture.Skill.SkillId},"nearest_enemy",1,0,false,0,4,
                EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetUnit));
            decision=new BattleAiUnitSkillCandidateEvaluator().Evaluate(action,context);
            _test.True(decision?.command!=null,"production evaluator produces melee command");
            if(decision?.command==null)return;
            _test.Eq(decision.command.GetEquipmentDischargePoolId(),PoolId,"production evaluator opts into charge discharge");
            _test.Eq(decision.command.GetEquipmentMeleeBurstModifierId(),new StringName("burst"),"production evaluator opts into ring");
            _test.Eq(decision.command.GetEquipmentMeleeBurstSegments(),1,"single-segment evaluator reserves only useful one use");
            var selectedPreview=fixture.Runtime.PreviewCommand(decision.command);
            var selectedScore=scores.BuildSkillScoreInput(context,fixture.Skill,decision.command,selectedPreview,fixture.Skill.CombatProfile.EffectDefinitions);
            _test.True(selectedScore.estimated_enemy_damage>baselineScore.estimated_enemy_damage,"canonical scorer includes actual opt-in followup damage");
            _test.Eq(guard.ValidateTyped(context).Count,0,"production AI candidate preview does not mutate live state");
            BattleTestFixture.DisposeBattlePreview(selectedPreview);
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();context.ClearRuntimeBindings();scores.EndDecisionScope();
            BattleTestFixture.DisposeBattlePreview(baselinePreview);
        }
    }
    private void TestPendingCastReservationCompletionAndCancellation()
    {
        using (var fixture = new Fixture(castingTimeTu: 10))
        {
            StartDelayedCommand(fixture);
            if (!fixture.Source.HasPendingCast()) return;
            fixture.State.phase = "timeline_running";
            fixture.State.active_unit_id = "";
            fixture.State.timeline.ready_unit_ids.Clear();
            using var first = fixture.Runtime.advance(1);
            _test.True(fixture.Source.HasPendingCast(), "Half of the delay retains pending cast.");
            _test.Eq(BurstAvailable(fixture), 1, "Two reserved ring uses remain unavailable during delay.");
            using var completed = fixture.Runtime.advance(1);
            _test.False(fixture.Source.HasPendingCast(), "Real timeline completion clears pending cast.");
            _test.Eq(fixture.Source.EquipmentChargeState.Commands.Count, 0, "Completion releases command scope.");
            _test.Eq(fixture.Source.EquipmentChargeState.Available(PoolId), 0, "Delayed melee consumes the frozen discharge token.");
            _test.Eq(BurstAvailable(fixture), 1, "Both completed parent segments commit their reserved ring uses.");
            _test.True(fixture.Target.GetCurrentHp() < 95, "Delayed completion applies actual followup damage.");
        }
        using (var fixture = new Fixture(castingTimeTu: 10))
        {
            StartDelayedCommand(fixture);
            if (!fixture.Source.HasPendingCast()) return;
            using var canceled = fixture.Runtime.IssueCommand(new BattleCommand
                { CommandKind = BattleCommandKind.CancelCast, unit_id = fixture.Source.unit_id });
            _test.False(fixture.Source.HasPendingCast(), $"Real cancel command clears pending cast; phase={fixture.State.phase}; logs={string.Join(" | ", canceled.LogLinesTyped)}");
            _test.Eq(fixture.Source.EquipmentChargeState.Commands.Count, 0, "Cancel releases unused command reservation.");
            _test.Eq(BurstAvailable(fixture), 3, "Cancel restores all unused ring quota.");
            _test.Eq(fixture.Source.EquipmentChargeState.Available(PoolId), 1, "Cancel never spends frozen discharge token.");
            _test.Eq(fixture.Target.GetCurrentHp(), 100, "Cancel applies no damage.");
        }
    }
    private void StartDelayedCommand(Fixture fixture)
    {
        fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver(20));
        fixture.Source.SetActionThresholdTyped(1_000_000);
        fixture.Target.SetActionThresholdTyped(1_000_000);
        fixture.State.timeline.tu_per_tick = 5;
        var command = new BattleCommand { command_type = "skill", unit_id = fixture.Source.unit_id,
            skill_id = fixture.Skill.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(fixture.Skill.SkillId),
            target_unit_id = fixture.Target.unit_id, target_coord = fixture.Target.GetAnchorCoord() };
        command.SetEquipmentMeleeAugment(PoolId, "burst", 2);
        command.AddTargetUnitId(fixture.Target.unit_id);
        using var started = fixture.Runtime.IssueCommand(command);
        _test.True(fixture.Source.HasPendingCast(), $"Real command starts delayed melee: {string.Join(" | ", started.LogLinesTyped)}");
        _test.True(fixture.Source.pending_cast?.CostTransaction?.EquipmentMeleeCommandId is > 0,
            "Pending cost transaction retains the original melee scope.");
        _test.Eq(fixture.Source.EquipmentChargeState.Commands.Count, 1, "IssueCommand exit keeps deferred reservation alive.");
        _test.Eq(BurstAvailable(fixture), 1, "Pending two-segment command reserves exactly two ring uses.");
        _test.Eq(fixture.Target.GetCurrentHp(), 100, "Starting pending cast does not apply early damage.");
        if (fixture.Source.HasPendingCast())
        {
            using var facing = fixture.Runtime.IssueCommand(new BattleCommand
            {
                CommandKind = BattleCommandKind.ConfirmFacing, unit_id = fixture.Source.unit_id,
                Facing = fixture.Source.Facing,
            });
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning,
                $"Confirm facing exits the initiating activation before pending cast cancel; logs={string.Join(" | ", facing.LogLinesTyped)}");
        }
    }
    private static int BurstAvailable(Fixture fixture) => BattleEquipmentMeleeOptionRules.Query(
        fixture.Source, fixture.State, fixture.Bindings).Single(option => option.BurstModifierId == "burst").BurstRemaining;

    private void TestWindupReservationCompletionAndInterruption()
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition("warrior_heavy_blow", "charge_windup_lifecycle");
        foreach (bool interrupt in new[] { false, true })
        {
            using var fixture = new Fixture(skillOverride: skill);
            fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver(20));
            fixture.Source.attribute_snapshot.SetValue("strength_modifier", 3);
            fixture.Source.attribute_snapshot.SetValue("constitution_modifier", 2);
            fixture.Source.attribute_snapshot.SetValue("stamina_max", 100);
            fixture.Source.SetCurrentStamina(100);
            fixture.Source.SetActionThresholdTyped(1_000_000);
            fixture.Target.SetActionThresholdTyped(1_000_000);
            fixture.Source.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "test_windup_weapon", weapon_instance_id = "test_windup_weapon",
                weapon_profile_type_id = "greatsword", weapon_range_type = "melee", weapon_family = "greatsword",
                weapon_current_grip = "two_handed", weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice(), weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 1 },
                weapon_uses_two_hands = true, weapon_is_heavy = true, weapon_physical_damage_tag = "physical_slash",
            });
            var command = new BattleCommand { command_type = "skill", unit_id = fixture.Source.unit_id,
                skill_id = skill.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
                target_unit_id = fixture.Target.unit_id, target_coord = fixture.Target.GetAnchorCoord(), windup_tier = 1 };
            command.SetEquipmentMeleeAugment(PoolId, "burst", 1);
            command.AddTargetUnitId(fixture.Target.unit_id);
            using var started = fixture.Runtime.IssueCommand(command);
            _test.True(fixture.Source.pending_cast?.IsWindup == true,
                $"Real heavy weapon command starts windup: {string.Join(" | ", started.LogLinesTyped)}");
            if (!fixture.Source.HasPendingCast()) continue;
            _test.True(fixture.Source.pending_cast.CostTransaction?.EquipmentMeleeCommandId is > 0,
                "Windup cost transaction retains melee scope.");
            _test.Eq(BurstAvailable(fixture), 2, "Windup retains one ring reservation.");
            if (interrupt)
            {
                fixture.Source.SetStatusEffect(new BattleStatusEffectState { status_id = "stunned", duration = 60, stacks = 1 });
                fixture.Runtime._casting_time_service.ReconcilePendingCasts(new BattleEventBatch());
                _test.False(fixture.Source.HasPendingCast(), "Hard control interrupts windup through the production owner.");
                _test.Eq(BurstAvailable(fixture), 3, "Interrupted windup releases its unused ring reservation.");
                _test.Eq(fixture.Source.EquipmentChargeState.Available(PoolId), 1, "Interrupted windup preserves token.");
                _test.Eq(fixture.Target.GetCurrentHp(), 100, "Interrupted windup does not attack.");
            }
            else
            {
                fixture.State.phase = "timeline_running";
                fixture.State.active_unit_id = "";
                fixture.State.timeline.ready_unit_ids.Clear();
                fixture.State.timeline.tu_per_tick = 5;
                using var completed = fixture.Runtime.advance(2);
                _test.False(fixture.Source.HasPendingCast(), "Timeline completes 10 TU windup.");
                _test.Eq(BurstAvailable(fixture), 2, "Completed windup commits one ring use.");
                _test.Eq(fixture.Source.EquipmentChargeState.Available(PoolId), 0, "Completed windup submits discharge.");
                _test.True(fixture.Target.GetCurrentHp() < 95, "Windup applies followups after its weapon hit.");
            }
            _test.Eq(fixture.Source.EquipmentChargeState.Commands.Count, 0, "Windup completion or interruption releases its command scope.");
        }
    }

    private void TestEquipmentSkillParentResonance()
    {
        using var fixture=new Fixture();
        var context=Context(fixture.State).WithDamageOriginKind(BattleDamageOriginKind.EquipmentTriggeredSkill);
        var result=fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Source,fixture.Target,new[]{Damage("lightning",20)},context);
        _test.Eq(result.HpDamage,26,"equipment-triggered skill lightning parent receives one resonance");
        _test.Eq(result.DamageEvents.Length,2,"equipment-triggered parent resonance never recurses");
        fixture.Source.EquipmentChargeState=new();fixture.Source.SetDamageResistanceTyped("lightning","half");
        result=fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Source,fixture.Source,new[]{Damage("lightning",20)},context);
        _test.Eq(result.HpDamage,13,"self-targeting equipment skill includes resisted resonance");
        _test.Eq(fixture.Source.EquipmentChargeState.Available(PoolId)+fixture.Source.EquipmentChargeState.Pending(PoolId),0,
            "self-targeting equipment skill and resonance never charge or absorb");
    }
    private void TestCommandPacketsReservationsAndDeath()
    {
        using var fixture = new Fixture();
        var source = fixture.Source; var target = fixture.Target;
        var service = fixture.Runtime.GetEquipmentAbilityRuntimeService();
        source.EquipmentChargeState = new(); service.InitializeCharges(source);
        var command = new BattleCommand { command_type="skill" };
        command.SetEquipmentMeleeAugment(PoolId, "burst", 3);
        var negativeReservation = new BattleCommand { command_type = "skill" };
        negativeReservation.SetEquipmentMeleeAugment("", "", -1);
        _test.Eq(fixture.BeginCommand(negativeReservation, out _), 0L, "negative reservation is rejected");
        var missingSegments = new BattleCommand { command_type = "skill" };
        missingSegments.SetEquipmentMeleeAugment("", "burst", 0);
        _test.Eq(fixture.BeginCommand(missingSegments, out _), 0L, "modifier without segment count is rejected");
        var nonSkillOption = new BattleCommand { command_type = "move" };
        nonSkillOption.SetEquipmentMeleeAugment(PoolId, "", 0);
        _test.Eq(fixture.BeginCommand(nonSkillOption, out _), 0L, "non-skill options are rejected");
        long scope = fixture.BeginCommand(command, out var reason);
        _test.True(scope > 0 && reason == "", "command freezes charge candidates and reserves three daily uses");
        var nestedCommand = new BattleCommand { command_type = "skill" };
        nestedCommand.SetEquipmentMeleeAugment("", "burst", 1);
        long nested = fixture.BeginCommand(nestedCommand, out _);
        _test.Eq(nested,0L,"nested command cannot oversell reserved daily uses");
        var effect = Damage("physical_slash",1,true);
        var context = Context(fixture.State);
        var projected = BattleDamagePreviewWorkingSet.CreateDetached(source,target,fixture.State);
        for (int segment=0;segment<3;segment++)
        {
            var estimate=fixture.Runtime.GetDamageResolver().PreviewDamageEffectOnWorkingSetTyped(projected,effect,context);
            _test.True(estimate.PostSaveDamage >= estimate.HpDamage,"preview budget includes followup packages");
        }
        _test.Eq(projected.SourcePreview.EquipmentChargeState.Available(PoolId),0,"preview consumes one frozen token across segments");
        _test.Eq(projected.SourcePreview.EquipmentChargeState.CurrentCommand.BurstRemaining,0,"preview advances reserved segment usage");
        _test.Eq(source.EquipmentChargeState.Available(PoolId),1,"preview leaves live charge untouched");
        _test.Eq(source.EquipmentChargeState.CurrentCommand.BurstRemaining,3,"preview leaves live ring reservation untouched");
        var result = fixture.Runtime.GetDamageResolver().ResolveEffects(source,target,new[] { effect,effect,effect },context);
        _test.Eq(result.DamageEvents.Length,12,"three parent segments each submit discharge burst and resonance");
        _test.Eq(source.EquipmentChargeState.Available(PoolId),0,"one command consumes only one token");
        _test.Eq(source.EquipmentChargeState.CurrentCommand.BurstRemaining,0,"three submitted burst packages consume three uses");
        if (result.DamageEvents.Length != 12) return;
        _test.True(result.DamageEvents[0].ParentDamagePackageId == result.DamageEvents[3].ParentDamagePackageId
            && result.DamageEvents[0].ParentDamagePackageId != result.DamageEvents[4].ParentDamagePackageId,
            "each native segment has one distinct parent shared by its children");
        _test.Eq(result.DamageEvents[1].Damage,6,"discharge is first child");
        _test.Eq(result.DamageEvents[2].Damage,8,"daily burst is independent d8 child");
        _test.Eq(result.DamageEvents[3].Damage,6,"storm resonance occurs once per parent");
        service.EndMeleeCommand(source,scope);
        _test.Eq(source.EquipmentChargeState.Commands.Count,0,"scope end releases command state");
        source.EquipmentChargeState.Add(PoolId,3,SourceKey,false);
        var dischargeCommand = new BattleCommand { command_type = "skill" };
        dischargeCommand.SetEquipmentMeleeAugment(PoolId, "", 0);
        scope = fixture.BeginCommand(dischargeCommand, out _);
        target.SetCurrentHp(1);
        result=fixture.Runtime.GetDamageResolver().ResolveEffects(source,target,new[] {effect},context);
        _test.Eq(result.DamageEvents.Length,1,"primary lethal segment gets no corpse children");
        _test.Eq(source.EquipmentChargeState.Available(PoolId),1,"primary kill does not consume charge");
        service.EndMeleeCommand(source,scope);
    }
    private static DamageResolutionContext Context(BattleState state) => DamageResolutionContext.Create(false,true,true,
        damageRollMode:"maximum").WithBattleState(state).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
    private static CombatEffectDefinition Damage(StringName tag,int power,bool weapon=false) =>
        TestSkillDefinitionProjection.BuildEffect("damage",damageTag:tag,power:power,addWeaponDice:weapon);
    private sealed class Fixture : IDisposable
    {
        internal BattleRuntimeModule Runtime;
        internal BattleState State;
        internal BattleUnitState Source,Target;
        internal Dictionary<StringName,EquipmentAbilityBindingDefinition> Bindings;
        internal Dictionary<StringName,SkillDefinition> Skills;
        internal SkillDefinition Skill;
        internal long BeginCommand(BattleCommand command,out StringName reason) =>
            BattleEquipmentMeleeCommandRules.BeginProjectedMeleeCommand(Source,command,State,Bindings,out reason,
                new[] { Damage("physical_slash",1,true) });
        internal Fixture(string convertFrom="",string convertTo="",int fatalChance=0,int castingTimeTu=0,SkillDefinition skillOverride=null)
        {
            var binding = new EquipmentAbilityBindingDefinition
            {
                FatalIntercepts=fatalChance==0 ? Array.Empty<EquipmentFatalInterceptDefinition>() : new[]{new EquipmentFatalInterceptDefinition
                {InterceptId="test_revival",ResolutionOrder=1,ProtectionPriority=100,UsagePeriodKind=EquipmentAbilityUsagePeriodKind.PerBattle,
                    MaxAttemptsPerPeriod=1,ConsumeOnAttempt=true,RecoveryKind=EquipmentFatalInterceptRecoveryKind.HpDice,
                    RecoveryDice=new DiceExpressionDefinition {FlatBonus=5},RollGate=new EquipmentRollGateDefinition
                    {RngStream="test_revival",Compare="lte",Threshold=fatalChance,
                        Roll=new DiceExpressionDefinition {Terms=new[]{new DiceExpressionTermDefinition {DiceCount=1,DiceSides=10000}}}}}},
                BindingId=BindingId,
                Profiles=new EquipmentAbilityBindingProfileSet.Builder()
                    .Add(convertFrom=="" ? Array.Empty<EquipmentIncomingDamageConversionDefinition>()
                        : new[]{new EquipmentIncomingDamageConversionDefinition {ConversionId="test_conversion",FromDamageTag=convertFrom,
                            ToDamageTag=convertTo,ConvertedPercentBasisPoints=5000,ChanceBasisPoints=10000,MainDirectOnly=true}})
                    .Add(new EquipmentChargeProfileDefinition
                    {ProfileId="battery",PoolId=PoolId,Capacity=3,InitialTokens=1,MoveMinDistance=3,MoveCooldownTu=80,
                     IncomingDamageTag="lightning",GainOnHpDamage=true,AbsorbChanceBasisPoints=5000,
                     AllowsDischarge=true,DischargeDamageTag="lightning",DischargeDiceCount=1,DischargeDiceSides=6})
                    .Add(new EquipmentMeleeBurstDefinition {ModifierId="burst",DamageTag="lightning",DiceCount=1,DiceSides=8,
                        UsageKey="burst",UsagePeriod=EquipmentAbilityUsagePeriodKind.PerWorldDay,MaxUses=3})
                    .Add(new EquipmentDamageResonanceDefinition {ModifierId="resonance",ParentDamageTag="lightning",
                        DamageTag="lightning",DiceCount=1,DiceSides=6,EnvironmentTag="storm"})
                    .Build(),
            };
            Bindings=new(){{BindingId,binding}};
            Skill=skillOverride ?? TestSkillDefinitionProjection.BuildSkill("test_melee",combatProfile:TestSkillDefinitionProjection.BuildCombatProfile(
                "test_melee",effects:castingTimeTu > 0 ? new[]{Damage("physical_slash",1,true),Damage("physical_slash",1,true)}
                    : new[]{Damage("physical_slash",1,true)},rangeValue:1,apCost:1,rangePattern:"diamond",castingTimeTu:castingTimeTu));
            Skills=new(){{Skill.SkillId,Skill}};
            Runtime=new(); Runtime.setup(equipment_ability_bindings:Bindings,skill_definitions:Skills);
            Source=Unit("source","ally",new(1,1));Target=Unit("target","enemy",new(2,1));
            Source.AddKnownActiveSkill(Skill.SkillId);Source.SetKnownSkillLevelTyped(Skill.SkillId,1);
            Source.attribute_snapshot.SetValue("base_attack_bonus",10);
            Source.GetEquipmentView().SetEquippedEntry("ring_1","test_ring",new StringName[]{"ring_1"},
                new EquipmentInstanceState {instance_id="test_instance",item_id="test_ring"});
            Source.ReplaceEquipmentAbilityProjectionTyped(new[]{new BattleEquipmentAbilitySourceState
                {EffectiveInstanceKey="test:equipment",EquipmentDefId="test_ring",SourceEquipmentInstanceId="test_instance",
                 SourceKind=EquipmentAbilitySourceKind.PlayerPersistentEquipment,AbilityIds=new(){BindingId}}},Array.Empty<BattleTemporalProgressModifierState>());
            if(fatalChance>0)
                Target.ReplaceEquipmentAbilityProjectionTyped(new[]{new BattleEquipmentAbilitySourceState
                    {EffectiveInstanceKey="test:fatal",EquipmentDefId="test_ring",SourceEquipmentInstanceId="fatal_instance",
                        SourceKind=EquipmentAbilitySourceKind.PlayerPersistentEquipment,AbilityIds=new(){BindingId}}},Array.Empty<BattleTemporalProgressModifierState>());
            State=BattleTestFixture.BuildFlatState("charge_fixture",new(4,4));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[]{"storm"},0));
            BattleTestFixture.InstallUnits(State,new[]{Source},new[]{Target});Runtime.SetupStateForTests(State);
        }
        private static BattleUnitState Unit(StringName id,StringName faction,Vector2I coord)
        {
            var unit=new BattleUnitState {unit_id=id,faction_id=faction,display_name=id.ToString()};
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX,100);
            unit.attribute_snapshot.SetValue("armor_class",10);
            unit.SetCombatResources(100,0,0,0,2,2);unit.SetAnchorCoord(coord);unit.SetUnarmedWeaponProjectionTyped();unit.SetEquipmentView(new());return unit;
        }
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime,State);
    }
}
