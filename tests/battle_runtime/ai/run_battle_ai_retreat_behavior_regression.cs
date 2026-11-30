using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_ai_retreat_behavior_regression : LifecycleTestSceneTree
{
    private const string BrainId = "mage_controller";
    private const string StateId = "retreat";
    private const string ActionId = "mage_retreat";
    private const string WolfBrainId = "melee_aggressor";
    private const string WolfActionId = "wolf_retreat";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestFormalTypedRetreatUsesMostUnsafeDynamicThreat();
            TestRetreatReachesMultiStepDestination();
            TestSafeWolfDoesNotChaseExactDistanceOrFoldBack();
            TestMageRetreatImprovesDangerButDoesNotFoldBackAfterThreatMoves();
            TestThreatRangeStillDrivesRetreatBeyondAuthoredFloor();
            TestRetreatStateKeepsLegalAttackCandidate();
            TestRetreatWithoutRecoveryExecutesGroundAttackBeforeWait();
            TestSupportDefenseWithoutRecoveryDoesNotHideAttack();
            TestHostileAttackFallbackUsesBasicWeapon();
            TestHostileAttackFallbackSkipsImmuneNearestTarget();
            TestHostileAttackFallbackUsesGroundDamageAgainstSingleEnemy();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle AI retreat behavior regression"));
        }
    }

    private void TestFormalTypedRetreatUsesMostUnsafeDynamicThreat()
    {
        using RuntimeScope scope = RuntimeScope.Create(
            "battle_ai_retreat_behavior_regression",
            new Vector2I(10, 7)
        );
        BattleUnitState actor = BuildUnit(
            "retreat_actor",
            "撤退法师",
            "hostile",
            new Vector2I(4, 3),
            controlMode: "ai",
            brainId: BrainId,
            stateId: StateId
        );
        actor.SetCurrentMovePoints(1);
        BattleUnitState nearbyMelee = BuildUnit(
            "nearby_melee_threat",
            "近身威胁",
            "player",
            new Vector2I(4, 2),
            controlMode: "manual",
            brainId: "",
            stateId: ""
        );
        AddBasicAttack(nearbyMelee, attackRange: 1);
        BattleUnitState rangedThreat = BuildUnit(
            "ranged_unsafe_threat",
            "远程高危威胁",
            "player",
            new Vector2I(0, 3),
            controlMode: "manual",
            brainId: "",
            stateId: ""
        );
        AddBasicAttack(rangedThreat, attackRange: 8);

        scope.AddUnit(actor, isEnemy: true);
        scope.AddUnit(nearbyMelee, isEnemy: false);
        scope.AddUnit(rangedThreat, isEnemy: false);
        scope.ActivateState();

        BattleAiContext context = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiRuntimeActionEntry entry = FindFormalActionEntry(
            scope,
            context,
            StateId,
            ActionId
        );
        int initialRangedDistance = scope.Runtime._grid_service.GetDistanceBetweenUnits(
            actor,
            rangedThreat
        );
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecision decision = null;
        try
        {
            decision = EvaluateThroughDecisionEngine(context, entry);

            _test.True(decision?.command?.IsMove() == true, "typed retreat 应产出 plain move command。");
            _test.Eq(
                decision?.action_id ?? new StringName(""),
                new StringName(ActionId),
                "DecisionEngine 应按 formal action kind 分派 mage_retreat。"
            );
            _test.Eq(
                decision?.command?.unit_id ?? new StringName(""),
                actor.unit_id,
                "retreat command 应保留行动单位。"
            );
            int resolvedDistance = decision?.score_input?.distance_to_primary_coord ?? -1;
            _test.True(
                resolvedDistance > initialRangedDistance,
                "dynamic retreat 应相对最不安全的远程威胁增加距离。"
            );
            _test.Eq(
                decision?.score_input?.desired_min_distance ?? -1,
                9,
                "dynamic retreat safe distance 应使用 threat range 8 + margin 1，而不是只用固定最小值 4。"
            );
            _test.True(
                decision?.action_trace_id != new StringName(""),
                "retreat decision 应关联 plain action trace。"
            );
            AiActionTrace trace = FindTrace(context, ActionId);
            _test.True(trace != null && trace.CandidateCount > 0, "retreat trace 应记录正式候选。" );
            _test.Eq(
                ReadTraceText(trace?.Metadata, "focus_target_unit_id"),
                rangedThreat.unit_id.ToString(),
                "dynamic retreat 应在 trace 中标识 unsafe gap 最大的远程目标。"
            );
            _test.Eq(
                ReadTraceInt(trace?.Metadata, "resolved_safe_distance", -1),
                9,
                "retreat trace 应公开动态 threat safe distance。"
            );
            _test.True(
                before.MatchesCurrentState(context),
                $"retreat evaluator 不应改写 battle state：{string.Join(" | ", before.CompareCurrentState(context))}"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
        }
    }

    private void TestRetreatReachesMultiStepDestination()
    {
        using RuntimeScope scope = RuntimeScope.Create(
            "battle_ai_retreat_multi_step_regression",
            new Vector2I(10, 7)
        );
        BattleUnitState actor = BuildUnit(
            "retreat_actor",
            "撤退法师",
            "hostile",
            new Vector2I(2, 3),
            controlMode: "ai",
            brainId: BrainId,
            stateId: StateId
        );
        // Threat range 3 puts the safe distance at 4. From (2,3) that is two steps away, so a
        // single-step evaluator can only ever land inside the threat band.
        actor.SetCurrentMovePoints(3);
        BattleUnitState rangedThreat = BuildUnit(
            "ranged_unsafe_threat",
            "远程高危威胁",
            "player",
            new Vector2I(0, 3),
            controlMode: "manual",
            brainId: "",
            stateId: ""
        );
        AddBasicAttack(rangedThreat, attackRange: 3);

        scope.AddUnit(actor, isEnemy: true);
        scope.AddUnit(rangedThreat, isEnemy: false);
        scope.ActivateState();

        BattleAiContext context = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiRuntimeActionEntry entry = FindFormalActionEntry(
            scope,
            context,
            StateId,
            ActionId
        );
        Vector2I origin = actor.GetAnchorCoord();
        int initialDistance = scope.Runtime._grid_service.GetDistanceBetweenUnits(
            actor,
            rangedThreat
        );
        BattleAiDecision decision = null;
        try
        {
            decision = EvaluateThroughDecisionEngine(context, entry);

            _test.True(decision?.command?.IsMove() == true, "多步 retreat 应产出 plain move command。");
            _test.Eq(
                decision?.score_input?.desired_min_distance ?? -1,
                4,
                "threat range 3 + margin 1 应把 safe distance 解析为 4。"
            );
            Vector2I destination = decision?.command?.target_coord ?? origin;
            int stepDistance = scope.Runtime._grid_service.GetDistance(origin, destination);
            _test.True(
                stepDistance > 1,
                $"retreat 应使用整回合可达区，而不是只看相邻四格：destination={destination} 距起点 {stepDistance} 格。"
            );
            // From distance 2, one step can only ever reach 3 — still inside the threat band.
            _test.True(
                (decision?.score_input?.distance_to_primary_coord ?? -1) >= 4,
                $"retreat 应真正撤出威胁带（起始距离 {initialDistance}，safe distance 4），"
                    + $"实际 {decision?.score_input?.distance_to_primary_coord ?? -1}。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
        }
    }

    private void TestSafeWolfDoesNotChaseExactDistanceOrFoldBack()
    {
        using RuntimeScope scope = RuntimeScope.Create("retreat_safe_wolf", new(50, 50));
        BattleUnitState wolf = BuildUnit(
            "safe_wolf", "低生命荒狼", "hostile", new(28, 20), "ai", WolfBrainId, StateId
        );
        BattleUnitState threat = BuildUnit(
            "fixed_threat", "固定远程威胁", "player", new(20, 20), "manual"
        );
        wolf.SetCurrentHp(10);
        AddBasicAttack(wolf, 1);
        AddBasicAttack(threat, 10);
        scope.AddUnit(wolf, true);
        scope.AddUnit(threat, false);
        scope.RestrictMovementToPair(new(28, 20), new(27, 20));
        scope.ActivateState(wolf);

        foreach ((Vector2I origin, Vector2I paired) in new[]
        {
            (new Vector2I(28, 20), new Vector2I(27, 20)),
            (new Vector2I(27, 20), new Vector2I(28, 20)),
        })
        {
            if (wolf.GetAnchorCoord() != origin)
                _test.True(scope.PlaceUnit(wolf, origin), $"应能放置荒狼到 {origin}。");
            wolf.ResetTurnStateForTurnStartTyped();
            wolf.SetCurrentMovePoints(1);
            AssertBasicAttackPreview(scope, threat, wolf, true, $"敌方 range-10 在 {origin} 可攻击");
            AssertBasicAttackPreview(scope, wolf, threat, false, $"荒狼在 {origin} 近战够不到敌方");
            CheckRetreatOnPair(scope, wolf, threat, WolfActionId, paired, expectMove: false);
            BattleAiDecision turn = scope.Runtime._ai_service
                .ChooseCommand(scope.BuildAiContext(wolf, traceEnabled: false), captureTrace: false)?.Decision;
            if (origin == new Vector2I(28, 20))
            {
                _test.True(
                    turn?.command?.IsMove() == true
                        && turn.command.target_coord == paired,
                    $"retreat evaluator 在 {origin} 不折返后，完整决策应允许向 {paired} 持续接敌。"
                );
            }
            else
            {
                _test.True(
                    turn?.command?.IsWait() == true,
                    $"荒狼在 {origin} 只有远离敌人的落点时应等待。"
                );
            }
            turn?.ClearOwnedRuntimeReferences();
        }
    }

    private void TestMageRetreatImprovesDangerButDoesNotFoldBackAfterThreatMoves()
    {
        using RuntimeScope scope = RuntimeScope.Create("retreat_moving_threat", new(50, 50));
        BattleUnitState mage = BuildUnit(
            "retreat_mage", "低生命法师", "hostile", new(18, 37), "ai", BrainId, StateId
        );
        BattleUnitState archer = BuildUnit(
            "moving_archer", "移动射手", "player", new(19, 41), "manual"
        );
        mage.SetCurrentHp(5);
        mage.SetCurrentMovePoints(1);
        AddBasicAttack(archer, 5);
        scope.AddUnit(mage, true);
        scope.AddUnit(archer, false);
        scope.RestrictMovementToPair(new(18, 37), new(18, 36));
        scope.ActivateState(mage);

        AssertBasicAttackPreview(scope, archer, mage, true, "射手在 (19,41) 威胁 (18,37)");
        CheckRetreatOnPair(scope, mage, archer, ActionId, new(18, 36), expectMove: true);
        AssertBasicAttackPreview(scope, archer, mage, false, "法师撤到第 6 格后已脱离射程。");

        _test.True(scope.PlaceUnit(archer, new(20, 41)), "应能移动射手到 (20,41)。");
        mage.ResetTurnStateForTurnStartTyped();
        mage.SetCurrentMovePoints(1);
        AssertBasicAttackPreview(scope, archer, mage, false, "射手移动后已无法攻击安全侧法师");
        CheckRetreatOnPair(scope, mage, archer, ActionId, new(18, 37), expectMove: false);
        scope.Runtime.SetAiScoreProfile(
            BattleAiScoreProfileDefinition.Default with { MovementCostWeight = 0 }
        );
        CheckRetreatOnPair(scope, mage, archer, ActionId, new(18, 37), expectMove: false, expectScoreTie: true);
        _test.True(scope.PlaceUnit(archer, new(19, 41)), "射手应能返回原格。");
        CheckRetreatOnPair(scope, mage, archer, ActionId, new(18, 37), expectMove: false);
    }

    private void TestThreatRangeStillDrivesRetreatBeyondAuthoredFloor()
    {
        using RuntimeScope scope = RuntimeScope.Create("retreat_real_threat_relief", new(50, 50));
        BattleUnitState wolf = BuildUnit(
            "lethal_range_wolf", "濒死荒狼", "hostile", new(27, 20), "ai", WolfBrainId, StateId
        );
        BattleUnitState threat = BuildUnit(
            "range_seven_threat", "射程七威胁", "player", new(20, 20), "manual"
        );
        wolf.SetCurrentHp(1);
        wolf.SetCurrentMovePoints(1);
        AddBasicAttack(threat, 7);
        scope.AddUnit(wolf, true);
        scope.AddUnit(threat, false);
        scope.RestrictMovementToPair(new(27, 20), new(28, 20));
        scope.ActivateState(wolf);

        AssertBasicAttackPreview(scope, threat, wolf, true, "距离 7 仍在实际致死射程内");
        CheckRetreatOnPair(scope, wolf, threat, WolfActionId, new(28, 20), expectMove: true);
        AssertBasicAttackPreview(scope, threat, wolf, false, "狼退至距离 8 后已脱离致死射程。");
    }

    private void TestRetreatStateKeepsLegalAttackCandidate()
    {
        using RuntimeScope scope = RuntimeScope.Create("retreat_legal_attack", new(8, 5));
        BattleUnitState wolf = BuildUnit(
            "attack_wolf", "可反击荒狼", "hostile", new(4, 2), "ai", WolfBrainId, StateId
        );
        BattleUnitState target = BuildUnit(
            "attack_target", "濒死邻接目标", "player", new(3, 2), "manual"
        );
        wolf.SetCurrentHp(10);
        target.SetCurrentHp(1);
        AddBasicAttack(wolf, 1);
        scope.AddUnit(wolf, true);
        scope.AddUnit(target, false);
        scope.ActivateState(wolf);

        BattleAiContext context = scope.BuildAiContext(wolf, traceEnabled: true);
        BattleAiDecision decision = null;
        try
        {
            decision = scope.Runtime._ai_service.ChooseCommand(context, true)?.Decision;
            _test.Eq(decision?.state_id ?? new StringName(""), new StringName(StateId),
                "低生命狼应进入 retreat。");
            _test.Eq(decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Skill, "retreat 状态应保留正式攻击候选。");
            _test.Eq(decision?.command?.skill_id ?? new StringName(""), new StringName("basic_attack"),
                "retreat 状态应保留对邻接濒死目标的攻击。");
            _test.True(scope.Runtime.PreviewCommand(decision?.command)?.allowed == true,
                "选出的攻击必须通过 canonical preview。");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }

    }

    private void TestRetreatWithoutRecoveryExecutesGroundAttackBeforeWait()
    {
        using RuntimeScope scope = RuntimeScope.Create(
            "retreat_ground_attack_before_wait",
            new Vector2I(50, 50)
        );
        BattleUnitState actor = BuildUnit(
            "retreat_ground_caster",
            "低血量地面法师",
            "hostile",
            new Vector2I(20, 20),
            "ai",
            WolfBrainId,
            "engage"
        );
        BattleUnitState target = BuildUnit(
            "retreat_ground_victim",
            "可伤害目标",
            "player",
            new Vector2I(23, 20),
            "manual"
        );
        actor.SetCurrentHp(5);
        actor.AddKnownActiveSkill("mage_fireball");
        actor.SetKnownSkillLevelTyped("mage_fireball", 1);
        actor.attribute_snapshot.SetValue("mp_max", 200);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        actor.SetCombatResources(5, 200, 30, 0, 2, 2);
        scope.AddUnit(actor, true);
        scope.AddUnit(target, false);
        scope.ActivateState(actor);
        BattleTestFixture.ConfigureDamageResolverForTests(
            scope.Runtime,
            new FixedHitMaxDamageResolver()
        );
        BattleTestFixture.ConfigureHitResolverForTests(
            scope.Runtime,
            new FixedHitResolver()
        );

        BattleAiContext context = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiDecision decision = null;
        int hpBefore = target.GetCurrentHp();
        try
        {
            decision = scope.Runtime._ai_service
                .ChooseCommand(context, captureTrace: true)
                ?.Decision;
            _test.Eq(
                decision?.state_id ?? new StringName(""),
                new StringName(StateId),
                "低血量单位应由正式 transition 进入 retreat 状态。"
            );
            _test.Eq(
                decision?.action_id ?? new StringName(""),
                new StringName("fallback_hostile_ground_attack"),
                "retreat 的普通撤退/等待都无有效收益时，应选择通用敌对攻击兜底。"
            );
            _test.Eq(
                decision?.command?.skill_id ?? new StringName(""),
                new StringName("mage_fireball"),
                "正式 brain/decision entry 应在 wait 前选择可兑现的地面伤害。"
            );
            _test.True(
                decision?.score_input?.estimated_enemy_damage > 0
                    && scope.Runtime.PreviewCommand(decision.command)?.allowed == true,
                "被选中的兜底攻击必须有敌方伤害并通过 canonical preview。"
            );

            BattleAiDecisionCommitter.Commit(actor, decision);
            using BattleEventBatch batch = scope.Runtime.IssueCommand(decision.command);
            _test.True(
                target.GetCurrentHp() < hpBefore,
                $"正式执行兜底攻击应降低目标 HP：before={hpBefore}, after={target.GetCurrentHp()}。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }
    }

    private void TestSupportDefenseWithoutRecoveryDoesNotHideAttack()
    {
        using RuntimeScope scope = RuntimeScope.Create(
            "support_defense_does_not_hide_attack",
            new Vector2I(8, 5)
        );
        BattleUnitState actor = BuildUnit(
            "support_bulwark",
            "低血量防线卫士",
            "hostile",
            new Vector2I(4, 2),
            "ai",
            "frontline_bulwark",
            "engage"
        );
        BattleUnitState target = BuildUnit(
            "support_bulwark_target",
            "邻接物理威胁",
            "player",
            new Vector2I(3, 2),
            "manual"
        );
        actor.SetCurrentHp(16);
        actor.AddKnownActiveSkill("warrior_rock_armor");
        actor.SetKnownSkillLevelTyped("warrior_rock_armor", 1);
        actor.attribute_snapshot.SetValue("aura_max", 100);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        actor.SetCombatResources(16, 0, 30, 30, 2, 2);
        AddBasicAttack(actor, 1);
        AddBasicAttack(target, 1);
        target.SetActionThresholdTyped(120);
        target.SetActionProgressTyped(90);
        scope.AddUnit(actor, true);
        scope.AddUnit(target, false);
        scope.ActivateState(actor);

        BattleAiContext defenseContext = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiDecision defenseDecision = null;
        try
        {
            BattleAiRuntimeActionEntry defenseEntry = FindRuntimeActionEntryForSkill(
                defenseContext,
                "support",
                "warrior_rock_armor"
            );
            defenseDecision = EvaluateThroughDecisionEngine(defenseContext, defenseEntry);
            BattleAiScoreInput defenseScore = defenseDecision?.score_input;
            _test.Eq(
                defenseDecision?.command?.skill_id ?? new StringName(""),
                new StringName("warrior_rock_armor"),
                "frontline_bulwark 的 support 槽应真实生成自护技能候选。"
            );
            _test.True(
                defenseScore?.effective_target_count > 0
                    && defenseScore.estimated_ally_shield_gain_basis_points > 0,
                "自护候选应通过正式 preview/score 产生有效护盾收益。"
            );
            _test.Eq(
                defenseScore?.score_bucket_id ?? new StringName(""),
                new StringName("frontline_guard"),
                "自护候选应保留防御脑的 frontline_guard bucket。"
            );
            _test.True(
                defenseScore?.score_bucket_priority > 0,
                "自护候选应带有真实的高优先级 bucket，而不是伪造空分。"
            );
            _test.False(
                BattleAiCombatRecovery.HasRecoveryBenefit(defenseContext, defenseScore),
                "只提供护盾的自护技能不应被当作可兑现恢复。"
            );
        }
        finally
        {
            defenseDecision?.ClearOwnedRuntimeReferences();
            defenseContext.ClearRuntimeBindings();
        }

        BattleAiContext choiceContext = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiDecision choice = null;
        try
        {
            choice = scope.Runtime._ai_service
                .ChooseCommand(choiceContext, captureTrace: true)
                ?.Decision;
            _test.Eq(
                choice?.state_id ?? new StringName(""),
                new StringName("support"),
                "低生命且拥有自护技能的防御脑应由正式 transition 进入 support。"
            );
            _test.Eq(
                choice?.action_id ?? new StringName(""),
                new StringName("fallback_hostile_unit_attack"),
                "无恢复收益的高 bucket 自护候选不应遮蔽有效敌对攻击。"
            );
            _test.Eq(
                choice?.command?.skill_id ?? new StringName(""),
                new StringName("basic_attack"),
                "正常 ChooseCommand 应在邻接可伤害敌人时选择普攻。"
            );
            _test.True(
                choice?.score_input?.estimated_enemy_damage > 0
                    && scope.Runtime.PreviewCommand(choice.command)?.allowed == true,
                "竞争胜出的攻击必须有真实敌方伤害并通过 canonical preview。"
            );
        }
        finally
        {
            choice?.ClearOwnedRuntimeReferences();
            choiceContext.ClearRuntimeBindings();
        }
    }

    private void TestHostileAttackFallbackUsesBasicWeapon()
    {
        using RuntimeScope scope = RuntimeScope.Create("hostile_attack_basic_weapon", new(8, 5));
        BattleUnitState actor = BuildUnit(
            "fallback_swordsman", "兜底剑士", "hostile", new(4, 2), "ai"
        );
        BattleUnitState target = BuildUnit(
            "fallback_basic_target", "兜底目标", "player", new(3, 2), "manual"
        );
        AddBasicAttack(actor, 1);
        scope.AddUnit(actor, true);
        scope.AddUnit(target, false);
        scope.ActivateState(actor);

        BattleAiContext context = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecision decision = null;
        try
        {
            decision = BattleAiHostileAttackPolicy.Evaluate(context);
            _test.Eq(
                decision?.command?.skill_id ?? new StringName(""),
                new StringName("basic_attack"),
                "通用有效进攻兜底应发现当前装备支持的普通武器攻击。"
            );
            _test.Eq(
                decision?.command?.target_unit_id ?? new StringName(""),
                target.unit_id,
                "普通武器兜底应攻击可见的邻接敌方。"
            );
            _test.True(
                decision?.score_input?.preview?.allowed == true
                    && decision.score_input.estimated_enemy_damage > 0,
                "普通武器兜底必须保留 canonical preview 允许且有实际敌方伤害的 scored candidate。"
            );
            _test.True(
                before.MatchesCurrentState(context),
                $"普通武器兜底评估不得改写 battle state：{string.Join(" | ", before.CompareCurrentState(context))}"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }

    }

    private void TestHostileAttackFallbackSkipsImmuneNearestTarget()
    {
        using RuntimeScope scope = RuntimeScope.Create("hostile_attack_skip_immune", new(10, 5));
        BattleUnitState actor = BuildUnit(
            "fallback_archer", "兜底射手", "hostile", new(4, 2), "ai"
        );
        BattleUnitState immuneTarget = BuildUnit(
            "fallback_immune_target", "近处免疫目标", "player", new(3, 2), "manual"
        );
        BattleUnitState vulnerableTarget = BuildUnit(
            "fallback_vulnerable_target", "远处可杀伤目标", "player", new(7, 2), "manual"
        );
        AddBasicAttack(actor, 5);
        immuneTarget.SetDamageResistanceTyped("physical_slash", "immune");
        scope.AddUnit(actor, true);
        scope.AddUnit(immuneTarget, false);
        scope.AddUnit(vulnerableTarget, false);
        scope.ActivateState(actor);

        BattleAiContext context = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiDecision decision = null;
        try
        {
            decision = BattleAiHostileAttackPolicy.Evaluate(context);
            _test.Eq(
                decision?.command?.target_unit_id ?? new StringName(""),
                vulnerableTarget.unit_id,
                "兜底应在候选比较前剔除近处免疫目标，并保留远处可造成直接伤害的攻击。"
            );
            _test.True(
                decision?.score_input?.estimated_enemy_damage > 0,
                "跳过免疫目标后返回的候选必须仍有实际敌方伤害。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }
    }

    private void TestHostileAttackFallbackUsesGroundDamageAgainstSingleEnemy()
    {
        using RuntimeScope scope = RuntimeScope.Create("hostile_attack_ground_single", new(50, 50));
        BattleUnitState actor = BuildUnit(
            "fallback_ground_mage", "兜底地面法师", "hostile", new(20, 20), "ai"
        );
        BattleUnitState target = BuildUnit(
            "fallback_ground_target", "残局唯一目标", "player", new(23, 20), "manual"
        );
        actor.AddKnownActiveSkill("mage_fireball");
        actor.SetKnownSkillLevelTyped("mage_fireball", 1);
        actor.attribute_snapshot.SetValue("mp_max", 200);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        actor.SetCombatResources(30, 200, 30, 0, 2, 2);
        scope.AddUnit(actor, true);
        scope.AddUnit(target, false);
        scope.ActivateState(actor);

        BattleAiContext context = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiDecision decision = null;
        try
        {
            decision = BattleAiHostileAttackPolicy.Evaluate(context);
            _test.Eq(
                decision?.command?.skill_id ?? new StringName(""),
                new StringName("mage_fireball"),
                "只有地面伤害技能时，残局单敌也应生成有效进攻。"
            );
            _test.True(
                decision?.command?.target_coord == target.GetAnchorCoord(),
                "地面伤害兜底应只检查并选择可见敌人的必要落点。"
            );
            _test.True(
                decision?.score_input?.preview?.allowed == true
                    && decision.score_input.effective_target_count >= 1
                    && decision.score_input.estimated_enemy_damage > 0,
                "地面伤害兜底必须通过 canonical preview、命中残局单敌并造成实际敌方伤害。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }

        target.SetDamageResistanceTyped("fire", "immune");
        BattleAiContext immuneContext = scope.BuildAiContext(actor, traceEnabled: false);
        BattleAiDecision immuneDecision = null;
        try
        {
            immuneDecision = BattleAiHostileAttackPolicy.Evaluate(immuneContext);
            _test.True(
                immuneDecision == null,
                "唯一目标免疫地面技能直接伤害时，通用进攻兜底应返回 null。"
            );
        }
        finally
        {
            immuneDecision?.ClearOwnedRuntimeReferences();
            immuneContext.ClearRuntimeBindings();
        }
    }

    private BattleAiRuntimeActionEntry FindFormalActionEntry(
        RuntimeScope scope,
        BattleAiContext context,
        StringName stateId,
        StringName actionId
    )
    {
        EnemyAiBrainDefinition brain = scope.GameSession
            .GetEnemyAiBrainDefinitions()
            .GetValueOrDefault(context.unit_state.ai_brain_id);
        EnemyAiActionDefinition snapshotAction = null;
        foreach (EnemyAiActionDefinition action in brain?.GetState(stateId)?.Actions ?? Array.Empty<EnemyAiActionDefinition>())
        {
            if (action?.ActionId == actionId)
            {
                snapshotAction = action;
                break;
            }
        }

        BattleAiRuntimeActionEntry planEntry = null;
        foreach (BattleAiRuntimeActionEntry entry in context.GetRuntimeActionEntriesTyped(stateId))
        {
            if (entry?.ActionId == actionId)
            {
                planEntry = entry;
                break;
            }
        }
        _test.True(snapshotAction != null, $"process snapshot 应包含 formal {actionId} definition。" );
        _test.True(
            planEntry != null && ReferenceEquals(planEntry.Action, snapshotAction),
            $"runtime plan 应直接借用 process snapshot 的 immutable {actionId} definition。"
        );
        return planEntry;
    }

    private BattleAiRuntimeActionEntry FindRuntimeActionEntryForSkill(
        BattleAiContext context,
        StringName stateId,
        StringName skillId
    )
    {
        BattleAiRuntimeActionEntry result = null;
        foreach (BattleAiRuntimeActionEntry entry in context.GetRuntimeActionEntriesTyped(stateId))
        {
            foreach (StringName declaredSkillId in entry?.Action?.DeclaredSkillIds ?? Array.Empty<StringName>())
            {
                if (declaredSkillId == skillId)
                {
                    result = entry;
                    break;
                }
            }
            if (result != null)
                break;
        }
        _test.True(
            result != null,
            $"runtime plan 的 {stateId} 状态应包含技能 {skillId} 的生成候选。"
        );
        return result;
    }

    private static BattleAiDecision EvaluateThroughDecisionEngine(
        BattleAiContext context,
        BattleAiRuntimeActionEntry entry
    )
    {
        context.PushActionMetadata(entry?.Metadata);
        try
        {
            return new BattleAiDecisionEngine().EvaluateEntry(context, entry);
        }
        finally
        {
            context.PopActionMetadata();
        }
    }

    private static AiActionTrace FindTrace(BattleAiContext context, string actionId)
    {
        IReadOnlyList<AiActionTrace> traces = context?.GetActionTracesTyped();
        if (traces == null)
            return null;
        for (int index = traces.Count - 1; index >= 0; index--)
        {
            if (traces[index]?.ActionId == actionId)
                return traces[index];
        }
        return null;
    }

    private static string ReadTraceText(
        IReadOnlyDictionary<string, object> metadata,
        string key
    ) =>
        metadata != null && metadata.TryGetValue(key, out object value)
            ? value?.ToString() ?? ""
            : "";

    private static int ReadTraceInt(
        IReadOnlyDictionary<string, object> metadata,
        string key,
        int fallback
    ) =>
        metadata != null && metadata.TryGetValue(key, out object value)
            ? value switch
            {
                int intValue => intValue,
                long longValue => checked((int)longValue),
                _ => fallback,
            }
            : fallback;

    private static IReadOnlyDictionary<string, object> ReadTraceDictionary(
        IReadOnlyDictionary<string, object> metadata,
        string key
    ) =>
        metadata != null
        && metadata.TryGetValue(key, out object value)
        && value is IReadOnlyDictionary<string, object> dictionary
            ? dictionary
            : null;

    private static Vector2I ReadTraceCoord(
        IReadOnlyDictionary<string, object> metadata,
        string key
    ) =>
        metadata != null
        && metadata.TryGetValue(key, out object value)
        && value is Vector2I coord
            ? coord
            : new Vector2I(-1, -1);

    private void CheckRetreatOnPair(
        RuntimeScope scope,
        BattleUnitState actor,
        BattleUnitState threat,
        StringName actionId,
        Vector2I pairedCoord,
        bool expectMove,
        bool expectScoreTie = false
    )
    {
        scope.SetActiveUnit(actor);
        BattleAiContext context = scope.BuildAiContext(actor, traceEnabled: true);
        BattleAiDecision decision = null;
        try
        {
            Dictionary<Vector2I, int> reachable =
                BattleAiActionEvaluatorUtilities.CollectReachableAnchorCosts(context, actor);
            bool found = reachable.TryGetValue(pairedCoord, out int moveCost);
            _test.True(
                reachable.Count == 1 && found && moveCost == 1,
                $"{actor.GetAnchorCoord()} 的唯一一步落点应为 {pairedCoord}，actual=[{string.Join(", ", reachable)}]。"
            );
            BattleCommand pairedMove = EnemyAiActionHelper.BuildMoveCommand(
                context, pairedCoord
            );
            _test.True(
                context.PreviewCommand(pairedMove)?.allowed == true,
                $"对端 {pairedCoord} 必须通过 canonical movement preview。"
            );

            BattleAiRuntimeActionEntry entry = FindFormalActionEntry(
                scope, context, StateId, actionId
            );
            decision = EvaluateThroughDecisionEngine(context, entry);
            AiActionTrace trace = FindTrace(context, actionId);
            IReadOnlyDictionary<string, object> originScore = ReadTraceDictionary(
                trace?.Metadata, "origin_position_score"
            );
            _test.True(trace?.CandidateCount > 0, $"{actionId} 应实际评分唯一移动候选。");
            _test.True(originScore?.Count > 0, $"{actionId} 应记录真实原地 typed score。");
            _test.Eq(
                ReadTraceCoord(originScore, "position_anchor_coord"),
                actor.GetAnchorCoord(),
                "原地 score 应保留当前锚点。"
            );
            _test.Eq(ReadTraceInt(originScore, "move_cost", -1), 0, "原地移动成本应为 0。");
            _test.Eq(
                ReadTraceInt(originScore, "distance_to_primary_coord", -1),
                scope.Runtime._grid_service.GetDistanceBetweenUnits(actor, threat),
                "原地 score 应保留正式距离。"
            );

            if (expectMove)
            {
                _test.Eq(
                    decision?.command?.target_coord ?? new Vector2I(-1, -1),
                    pairedCoord,
                    $"{actionId} 应选择有真实改善的对端。"
                );
                _test.True(
                    scope.Runtime.PreviewCommand(decision?.command)?.allowed == true,
                    "选出的撤退命令必须通过 canonical preview。"
                );
            }
            else
            {
                _test.True(
                    decision == null,
                    $"{actionId} 不应从 {actor.GetAnchorCoord()} 折返，actual={decision?.command?.target_coord}。"
                );
            }

            if (expectScoreTie)
            {
                AiCandidateSummary pairedCandidate = trace?.TopCandidates.Find(
                    candidate => candidate?.Command?.TargetCoord == pairedCoord
                );
                _test.True(pairedCandidate != null, "trace 应保留双格对端候选。");
                _test.Eq(
                    ReadTraceInt(originScore, "total_score", int.MinValue),
                    pairedCandidate?.TotalScore ?? int.MaxValue,
                    "移动成本权重为 0 时原地与安全对端应全分同分，原地必须稳定优先。"
                );
            }

            if (expectMove && decision?.command != null)
            {
                BattleAiDecisionCommitter.Commit(actor, decision);
                using BattleEventBatch batch = scope.Runtime.IssueCommand(decision.command);
                _test.Eq(actor.GetAnchorCoord(), pairedCoord, "正式撤退命令应到达对端。");
            }
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }
    }

    private void AssertBasicAttackPreview(
        RuntimeScope scope,
        BattleUnitState attacker,
        BattleUnitState target,
        bool expectedAllowed,
        string message
    )
    {
        scope.SetActiveUnit(attacker);
        bool allowed = scope.Runtime.PreviewCommand(
            BuildBasicAttackCommand(attacker, target)
        )?.allowed == true;
        _test.Eq(allowed, expectedAllowed, message);
    }

    private static BattleUnitState BuildUnit(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord,
        string controlMode,
        string brainId = "",
        string stateId = ""
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = displayName,
            faction_id = factionId,
            control_mode = controlMode,
            ai_brain_id = new StringName(brainId ?? ""),
            ai_state_id = new StringName(stateId ?? ""),
        }.WithCombatResourcesForTest(
            hp: 30,
            stamina: 30,
            ap: 2,
            movePoints: 2,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 10);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 30);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), 8);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 10);
        return unit;
    }

    private static void AddBasicAttack(BattleUnitState unit, int attackRange)
    {
        bool ranged = attackRange > 1;
        unit.AddKnownActiveSkill("basic_attack");
        unit.SetKnownSkillLevelTyped("basic_attack", 1);
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped),
                weapon_item_id = "retreat_threat_weapon",
                weapon_profile_type_id = "retreat_threat_weapon",
                weapon_range_type = ranged ? "ranged" : "melee",
                weapon_family = ranged ? "bow" : "test",
                weapon_current_grip = BattleUnitState.ToStringName(
                    ranged ? BattleWeaponGripKind.TwoHanded : BattleWeaponGripKind.OneHanded
                ),
                weapon_attack_range = attackRange,
                weapon_one_handed_dice = ranged
                    ? new WeaponDice()
                    : new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = ranged
                    ? new WeaponDice { dice_count = 1, dice_sides = 6 }
                    : new WeaponDice(),
                weapon_uses_two_hands = ranged,
                weapon_physical_damage_tag = "physical_slash",
            }
        );
    }

    private static BattleCommand BuildBasicAttackCommand(
        BattleUnitState attacker,
        BattleUnitState target
    ) => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = attacker.unit_id,
        skill_entry_id = BattleSkillEntryIds.KnownSkill("basic_attack"),
        skill_id = "basic_attack",
        target_unit_id = target.unit_id,
        target_coord = target.GetAnchorCoord(),
    };

    private sealed class RuntimeScope : IDisposable
    {
        private RuntimeScope(GameSession gameSession, BattleRuntimeModule runtime, BattleState state)
        {
            GameSession = gameSession;
            Runtime = runtime;
            State = state;
        }

        internal GameSession GameSession { get; }
        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }

        internal static RuntimeScope Create(StringName battleId, Vector2I mapSize)
        {
            GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            var runtime = new BattleRuntimeModule();
            runtime.setup(
                null,
                gameSession.GetSkillDefinitionsTyped(),
                gameSession.GetEnemyTemplateDefinitions(),
                gameSession.GetEnemyAiBrainDefinitions(),
                null
            );
            return new RuntimeScope(
                gameSession,
                runtime,
                BattleTestFixture.BuildFlatState(battleId, mapSize)
            );
        }

        internal void AddUnit(BattleUnitState unit, bool isEnemy)
        {
            State.SetUnit(unit);
            if (isEnemy)
                State.enemy_unit_ids.Add(unit.unit_id);
            else
                State.ally_unit_ids.Add(unit.unit_id);
            if (!Runtime._grid_service.PlaceUnit(State, unit, unit.GetAnchorCoord(), true))
                throw new InvalidOperationException($"Failed to place {unit.unit_id} at {unit.GetAnchorCoord()}.");
        }

        internal void ActivateState(BattleUnitState activeUnit = null)
        {
            State.active_unit_id = activeUnit?.unit_id ?? State.active_unit_id;
            Runtime.SetupStateForTests(State);
        }

        internal void SetActiveUnit(BattleUnitState unit) =>
            State.active_unit_id = unit?.unit_id ?? new StringName("");

        internal bool PlaceUnit(BattleUnitState unit, Vector2I coord) =>
            Runtime._grid_service.PlaceUnit(State, unit, coord, true);

        internal void RestrictMovementToPair(Vector2I first, Vector2I second)
        {
            // Adjacent mud costs two movement points and leaves the line of sight open.
            foreach (Vector2I origin in new[] { first, second })
            {
                foreach (Vector2I coord in Runtime._grid_service.GetNeighbors4(State, origin))
                {
                    if (coord != first && coord != second
                        && !Runtime._grid_service.SetBaseTerrain(State, coord, "mud"))
                        throw new InvalidOperationException($"Failed to set mud at {coord}.");
                }
            }
        }

        internal BattleAiContext BuildAiContext(BattleUnitState actor, bool traceEnabled)
        {
            Runtime._ensure_ai_action_plan_for_unit(actor);
            Runtime.TryGetAiActionPlanForUnit(
                actor.unit_id,
                out BattleAiRuntimeActionPlan actionPlan
            );
            var context = new BattleAiContext
            {
                state = State,
                unit_state = actor,
                grid_service = Runtime._grid_service,
                move_cost_callback = (unit, targetCoord) =>
                    Runtime._get_ai_move_query_cost(unit.unit_id, unit.GetAnchorCoord(), targetCoord),
                runtime_action_plan = actionPlan,
                trace_enabled = traceEnabled,
            };
            context.SetSkillDefinitions(Runtime.GetSkillDefinitionIndexTyped());
            Runtime._bind_ai_helper_services_for_decision(actor, context);
            return context;
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
            GameSession?.Dispose();
        }
    }
}
