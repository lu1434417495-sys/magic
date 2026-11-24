using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_iron_bulwark_ai_action_regression : LifecycleTestSceneTree
{
    private static readonly StringName BrainId = "frontline_bulwark";
    private static readonly StringName SupportStateId = "support";
    private static readonly StringName RaiseGuard = "equipment_iron_bulwark_raise_guard";
    private static readonly StringName Cover = "equipment_iron_bulwark_cover";
    private static readonly StringName ShieldWall = "equipment_iron_bulwark_shield_wall";
    private static readonly StringName Sacrifice = "equipment_iron_bulwark_sacrifice";
    private static readonly StringName Rally = "equipment_iron_bulwark_rally";
    private static readonly StringName HoldGround = "equipment_iron_bulwark_hold_ground";
    private static readonly StringName Fortress = "equipment_iron_bulwark_fortress_form";
    private static readonly StringName[] ActiveSkillIds =
    {
        RaiseGuard,
        Cover,
        ShieldWall,
        Sacrifice,
        Rally,
        HoldGround,
        Fortress,
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestAllProductionSkillsGenerateLegalPositiveCandidatesWithoutMutation();
            TestDetachedDefenseTargetQueryPreservesCommitOwnership();
            TestIllegalAllyTargetIsRemovedByCanonicalPreview();
            TestEmptyAllyAurasAreFilteredAsIneffective();
            TestDefenseThreatProjectionDoesNotInventRelief();
            TestFormalAiDecisionExecutesSelectedEquipmentCommand();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Iron Bulwark AI action regression"));
    }

    private void TestAllProductionSkillsGenerateLegalPositiveCandidatesWithoutMutation()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        BattleUnitState allyA = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_ally_a",
            "player",
            new Vector2I(4, 3),
            180
        );
        BattleUnitState allyB = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_ally_b",
            "player",
            new Vector2I(3, 4),
            180
        );
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_enemy",
            "enemy",
            new Vector2I(5, 3),
            300
        );
        ApplyMeleeWeapon(enemy);
        wearer.SetFacing(BattleFacing.East);
        fixture.Start(new[] { wearer, allyA, allyB }, new[] { enemy });
        fixture.Reconcile();

        using BattleAiRuntimeActionPlan plan = BuildProductionPlan(fixture);
        foreach (StringName skillId in ActiveSkillIds)
        {
            _test.True(
                plan.TryGetSkillAffordanceRecordTyped(
                    skillId,
                    out BattleAiSkillAffordanceRecord record
                ),
                $"{skillId}: production equipment skill should enter the AI affordance plan."
            );
            _test.True(record?.is_generatable == true, $"{skillId}: typed defense skill should be generatable.");
            _test.True(
                record?.affordances.Contains(new StringName("self_or_ally_buff")) == true,
                $"{skillId}: typed defense activation should project the support affordance."
            );

            BattleAiRuntimeActionEntry entry = FindGeneratedSkill(plan, skillId);
            _test.True(entry?.Action is UseUnitSkillActionDefinition, $"{skillId}: support slot should generate a unit-skill action.");
            if (entry?.Action is not UseUnitSkillActionDefinition action)
            {
                continue;
            }
            if (skillId == Cover || skillId == Sacrifice)
            {
                _test.Eq(
                    action.TargetSelector,
                    EnemyAiTargetSelectorRules.NearestAlly,
                    $"{skillId}: an ally-only skill must not inherit the support template's self selector."
                );
            }

            EvaluateAndAssertPositive(fixture, plan, entry, skillId);
        }
    }

    private void TestDetachedDefenseTargetQueryPreservesCommitOwnership()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(6);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_projected_ally", "player", new Vector2I(4, 3));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_projected_enemy", "enemy", new Vector2I(5, 3));
        ApplyMeleeWeapon(enemy);
        fixture.Start(new[] { wearer, ally }, new[] { enemy });
        fixture.Reconcile();
        using BattleAiRuntimeActionPlan plan = BuildProductionPlan(fixture);
        BattleAiContext context = BuildContext(fixture, plan);
        BattleUnitState projectedActor = wearer.DuplicateForPreview();
        try
        {
            BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
            BattleEquipmentDefenseSource source = BattleEquipmentDefenseRules.ActiveSources(projectedActor)
                .Single(entry => entry.Profile is EquipmentTemporaryAllyDefenseDefinition defense
                    && defense.ActivationSkillId == ShieldWall);
            var profile = (EquipmentTemporaryAllyDefenseDefinition)source.Profile;
            StringName[] targets = BattleEquipmentDefenseRules.TemporaryDefenseTargets(
                    fixture.State, fixture.Runtime.GetGridService(), projectedActor, projectedActor, profile)
                .Select(unit => unit.unit_id).ToArray();
            _test.True(targets.Length == 1 && targets[0] == ally.unit_id,
                "A detached equipment-skill scoring actor should retain its nearby ally beneficiary.");

            projectedActor.SetAnchorCoord(new Vector2I(10, 10));
            _test.Eq(BattleEquipmentDefenseRules.TemporaryDefenseTargets(fixture.State,
                fixture.Runtime.GetGridService(), projectedActor, projectedActor, profile).Count(), 0,
                "A read-only target query must use the projected position rather than the live actor position.");
            projectedActor.SetAnchorCoord(wearer.GetAnchorCoord());
            projectedActor.unit_id = "bulwark_ai_unowned_projection";
            _test.Eq(BattleEquipmentDefenseRules.TemporaryDefenseTargets(fixture.State,
                fixture.Runtime.GetGridService(), projectedActor, projectedActor, profile).Count(), 0,
                "A target query must still reject a source ID absent from its battle roster.");
            projectedActor.unit_id = wearer.unit_id;

            foreach (bool isPreview in new[] { false, true })
            {
                BattleEquipmentDefenseRuntime.OnGrantedSkill(new BattleEquipmentAbilityGrantedSkillUsedContext
                {
                    SourceUnit = projectedActor,
                    TargetUnit = projectedActor,
                    BattleState = fixture.State,
                    BindingId = source.BindingId,
                    SkillId = ShieldWall,
                    IsPreview = isPreview,
                    IsDetachedPreview = isPreview,
                }, fixture.Runtime.GetGridService());
                _test.Eq(ally.EquipmentDefenseState.TimedGrants.Count, 0,
                    "A detached source paired with the live board must not commit a defense grant.");
            }
            _test.True(before.MatchesCurrentState(context),
                "Detached target queries and rejected commits must preserve the entire live battle state.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(projectedActor);
            ClearContext(fixture, context);
        }
    }

    private void TestIllegalAllyTargetIsRemovedByCanonicalPreview()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(4);
        BattleUnitState farAlly = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_far_ally",
            "player",
            new Vector2I(6, 3)
        );
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_illegal_enemy",
            "enemy",
            new Vector2I(4, 3)
        );
        ApplyMeleeWeapon(enemy);
        fixture.Start(new[] { wearer, farAlly }, new[] { enemy });
        fixture.Reconcile();

        using BattleAiRuntimeActionPlan plan = BuildProductionPlan(fixture);
        BattleAiRuntimeActionEntry entry = FindGeneratedSkill(plan, Cover);
        _test.True(entry != null, "Cover should still have a generated action before target legality is known.");
        if (entry == null)
        {
            return;
        }

        BattleAiContext context = BuildContext(fixture, plan);
        BattleAiDecision decision = null;
        try
        {
            BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
            decision = new BattleAiDecisionEngine().EvaluateEntry(context, entry);
            _test.True(decision == null, "Cover must be removed when no other ally is inside its canonical one-cell range.");
            _test.True(
                before.MatchesCurrentState(context),
                $"Rejected cover evaluation must not mutate live state: {string.Join(" | ", before.CompareCurrentState(context))}"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            ClearContext(fixture, context);
        }
    }

    private void TestDefenseThreatProjectionDoesNotInventRelief()
    {
        using (var fixture = new IronBulwarkBattleFixture())
        {
            BattleUnitState wearer = fixture.Equip(2);
            BattleUnitState rangedEnemy = IronBulwarkBattleFixture.Unit(
                "bulwark_ai_ranged_enemy",
                "enemy",
                new Vector2I(4, 3)
            );
            ApplyRangedWeapon(rangedEnemy);
            fixture.Start(wearer, rangedEnemy);
            fixture.Reconcile();
            using BattleAiRuntimeActionPlan plan = BuildProductionPlan(fixture);
            BattleAiScoreInput score = EvaluateScore(fixture, plan, RaiseGuard);
            _test.True(score != null, "Raise Guard should remain a meaningful prepared status against future attacks.");
            _test.Eq(
                score?.estimated_incoming_attack_damage_relief ?? -1,
                0,
                "Raise Guard must not treat an adjacent ranged-only weapon as qualifying melee relief."
            );
        }

        using (var fixture = new IronBulwarkBattleFixture())
        {
            BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7);
            BattleUnitState ally = IronBulwarkBattleFixture.Unit(
                "bulwark_ai_independent_ally",
                "player",
                new Vector2I(4, 3)
            );
            BattleUnitState enemy = IronBulwarkBattleFixture.Unit(
                "bulwark_ai_independent_enemy",
                "enemy",
                new Vector2I(5, 3)
            );
            ApplyMeleeWeapon(enemy);
            wearer.SetFacing(BattleFacing.East);
            fixture.Start(new[] { wearer, ally }, new[] { enemy });
            fixture.Reconcile();
            using BattleAiRuntimeActionPlan plan = BuildProductionPlan(fixture);
            BattleAiScoreInput score = EvaluateScore(fixture, plan, HoldGround);
            _test.True(score != null, "Hold Ground should retain its own prepared-status value.");
            _test.Eq(
                score?.estimated_incoming_attack_damage_relief ?? -1,
                0,
                "An attack that can hit only the nearby ally must not be scored as same-attack Hold Ground relief."
            );
        }
    }

    private void TestEmptyAllyAurasAreFilteredAsIneffective()
    {
        foreach ((int equipmentIndex, StringName skillId) in new[]
        {
            (6, ShieldWall),
            (8, Rally),
        })
        {
            using var fixture = new IronBulwarkBattleFixture();
            BattleUnitState wearer = fixture.Equip(equipmentIndex);
            BattleUnitState enemy = IronBulwarkBattleFixture.Unit(
                $"bulwark_ai_empty_{skillId}",
                "enemy",
                new Vector2I(4, 3)
            );
            ApplyMeleeWeapon(enemy);
            fixture.Start(wearer, enemy);
            fixture.Reconcile();
            using BattleAiRuntimeActionPlan plan = BuildProductionPlan(fixture);
            BattleAiRuntimeActionEntry entry = FindGeneratedSkill(plan, skillId);
            _test.True(entry != null, $"{skillId}: activation should be generated before beneficiary scoring.");
            if (entry == null)
            {
                continue;
            }

            BattleAiContext context = BuildContext(fixture, plan);
            BattleAiDecision decision = null;
            try
            {
                BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
                decision = new BattleAiDecisionEngine().EvaluateEntry(context, entry);
                _test.True(
                    decision == null,
                    $"{skillId}: self-targeted aura should be filtered when no other ally can receive it."
                );
                _test.True(
                    before.MatchesCurrentState(context),
                    $"{skillId}: ineffective candidate filtering must not mutate live state."
                );
            }
            finally
            {
                decision?.ClearOwnedRuntimeReferences();
                ClearContext(fixture, context);
            }
        }
    }

    private void TestFormalAiDecisionExecutesSelectedEquipmentCommand()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        wearer.control_mode = "ai";
        wearer.ai_brain_id = BrainId;
        wearer.ai_state_id = SupportStateId;
        wearer.SetCurrentHp(150);
        wearer.SetFacing(BattleFacing.East);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_formal_ally",
            "player",
            new Vector2I(4, 3),
            150
        );
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit(
            "bulwark_ai_formal_enemy",
            "enemy",
            new Vector2I(5, 3),
            300
        );
        ApplyMeleeWeapon(enemy);
        fixture.Start(new[] { wearer, ally }, new[] { enemy });
        fixture.Reconcile();
        fixture.Runtime.ReplaceEnemyAiBrainsTyped(fixture.Snapshot.EnemyBrains);
        fixture.Runtime._ensure_ai_action_plan_for_unit(wearer);

        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(wearer);
        fixture.Runtime._bind_ai_helper_services_for_decision(wearer, context);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecision decision = fixture.Runtime._ai_service
            .ChooseCommand(context, captureTrace: true)
            ?.Decision;
        try
        {
            _test.True(decision?.command != null, "Formal BattleAiService decision should select a legal command.");
            if (decision?.command == null)
            {
                return;
            }
            _test.True(
                ActiveSkillIds.Contains(decision.command.skill_id),
                $"Formal AI decision should select one of the seven Iron Bulwark activations, actual={decision.command.skill_id}."
            );
            _test.True(
                (decision.skill_score_input ?? decision.score_input)?.total_score > 0,
                "The selected typed defense command should have positive tactical score."
            );

            BattleAiContext afterContext = fixture.Runtime._prepare_ai_context_for_decision(wearer);
            fixture.Runtime._bind_ai_helper_services_for_decision(wearer, afterContext);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    $"Formal AI choice must not consume AP, usage, or typed defense state before commit: {string.Join(" | ", before.CompareCurrentState(afterContext))}"
                );
            }
            finally
            {
                ClearContext(fixture, afterContext);
            }

            int apBefore = wearer.GetCurrentAp();
            int typedStateBefore = CountTypedActivationState(fixture.State);
            BattleAiDecisionCommitter.Commit(wearer, decision);
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(decision.command);
            _test.True(wearer.GetCurrentAp() < apBefore, "Executing the chosen command should consume its production AP cost.");
            _test.True(
                CountTypedActivationState(fixture.State) > typedStateBefore,
                "Executing the chosen command should create preparation, fortress form, or timed ally defense state."
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
        }
    }

    private void EvaluateAndAssertPositive(
        IronBulwarkBattleFixture fixture,
        BattleAiRuntimeActionPlan plan,
        BattleAiRuntimeActionEntry entry,
        StringName skillId
    )
    {
        BattleAiContext context = BuildContext(fixture, plan);
        BattleAiDecision decision = null;
        int previewCalls = 0;
        context.preview_command_callback = command =>
        {
            previewCalls++;
            return fixture.Runtime.PreviewCommand(command);
        };
        try
        {
            BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
            decision = new BattleAiDecisionEngine().EvaluateEntry(context, entry);
            BattleAiScoreInput score = decision?.skill_score_input ?? decision?.score_input;
            _test.True(decision?.command != null, $"{skillId}: evaluator should produce a legal command.");
            _test.Eq(decision?.command?.skill_id ?? new StringName(""), skillId, $"{skillId}: command should retain the production skill id.");
            _test.True(decision?.command?.skill_entry_id != "", $"{skillId}: command should retain its equipment grant entry.");
            _test.True(previewCalls > 0, $"{skillId}: evaluator must use runtime canonical preview.");
            _test.True(score?.effective_target_count > 0, $"{skillId}: typed defense projection should expose an effective target.");
            _test.True(score?.total_score > 0, $"{skillId}: reasonable production scenario should have positive tactical value.");
            _test.True(
                before.MatchesCurrentState(context),
                $"{skillId}: generation, preview, and scoring must not mutate live state: {string.Join(" | ", before.CompareCurrentState(context))}"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            ClearContext(fixture, context);
        }
    }

    private BattleAiScoreInput EvaluateScore(
        IronBulwarkBattleFixture fixture,
        BattleAiRuntimeActionPlan plan,
        StringName skillId
    )
    {
        BattleAiRuntimeActionEntry entry = FindGeneratedSkill(plan, skillId);
        _test.True(entry != null, $"{skillId}: expected generated action for score regression.");
        if (entry == null)
        {
            return null;
        }
        BattleAiContext context = BuildContext(fixture, plan);
        BattleAiDecision decision = null;
        try
        {
            decision = new BattleAiDecisionEngine().EvaluateEntry(context, entry);
            return BattleAiDecisionResult.CloneScoreInput(
                decision?.skill_score_input ?? decision?.score_input
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            ClearContext(fixture, context);
        }
    }

    private static BattleAiRuntimeActionPlan BuildProductionPlan(
        IronBulwarkBattleFixture fixture
    )
    {
        EnemyAiBrainDefinition brain = fixture.Snapshot.EnemyBrains[BrainId];
        return new BattleAiActionAssembler().BuildUnitActionPlan(
            fixture.Wearer,
            brain,
            fixture.Snapshot.Skills,
            skillCatalog: null,
            fixture.Snapshot.EquipmentAbilityBindings,
            fixture.Snapshot.Items,
            fixture.State,
            fixture.State.GetEnvironmentSnapshot().WorldStep
        );
    }

    private static BattleAiContext BuildContext(
        IronBulwarkBattleFixture fixture,
        BattleAiRuntimeActionPlan plan
    )
    {
        var context = new BattleAiContext();
        context.ResetForDecision(
            fixture.State,
            fixture.Wearer,
            fixture.Runtime.GetGridService(),
            plan,
            fixture.Snapshot.Skills,
            traceEnabled: true,
            skillCatalog: null,
            fixture.Snapshot.BarrierProfiles,
            fixture.Snapshot.EquipmentAbilityBindings,
            fixture.Snapshot.Items,
            fixture.Snapshot.GameplayConfiguration.BattleSkillRoles.BasicAttackSkillId
        );
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Wearer, context);
        return context;
    }

    private static void ClearContext(
        IronBulwarkBattleFixture fixture,
        BattleAiContext context
    )
    {
        context?.ClearRuntimeBindings();
        fixture.Runtime._runtime_services.ClearRuntimeBindings();
    }

    private static BattleAiRuntimeActionEntry FindGeneratedSkill(
        BattleAiRuntimeActionPlan plan,
        StringName skillId
    )
    {
        foreach (BattleAiRuntimeActionEntry entry in plan?.GetActionEntries(SupportStateId) ?? Array.Empty<BattleAiRuntimeActionEntry>())
        {
            if (entry?.Metadata.generated == true && entry.Metadata.skill_id == skillId)
            {
                return entry;
            }
        }
        return null;
    }

    private static int CountTypedActivationState(BattleState state)
    {
        int total = 0;
        IReadOnlyList<BattleUnitState> units = state != null
            ? state.GetUnitsTyped()
            : Array.Empty<BattleUnitState>();
        foreach (BattleUnitState unit in units)
        {
            total += unit?.EquipmentDefenseState.Preparations.Count ?? 0;
            total += unit?.EquipmentDefenseState.FormExpiresAtTu.Count ?? 0;
            total += unit?.EquipmentDefenseState.TimedGrants.Count ?? 0;
        }
        return total;
    }

    private static void ApplyMeleeWeapon(BattleUnitState unit)
    {
        unit.SetUnarmedWeaponProjectionTyped(
            "physical_slash",
            new WeaponDice { dice_count = 2, dice_sides = 8, flat_bonus = 4 },
            attackRange: 1
        );
    }

    private static void ApplyRangedWeapon(BattleUnitState unit)
    {
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped),
                weapon_item_id = "bulwark_ai_longbow",
                weapon_profile_type_id = "longbow",
                weapon_range_type = "ranged",
                weapon_family = "bow",
                weapon_current_grip = BattleUnitState.ToStringName(BattleWeaponGripKind.TwoHanded),
                weapon_attack_range = 4,
                weapon_two_handed_dice = new WeaponDice
                {
                    dice_count = 2,
                    dice_sides = 8,
                    flat_bonus = 4,
                },
                weapon_uses_two_hands = true,
                weapon_physical_damage_tag = "physical_pierce",
            }
        );
    }
}
