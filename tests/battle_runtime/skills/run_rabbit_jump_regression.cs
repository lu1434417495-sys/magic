using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_rabbit_jump_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "racial_rabbit_leap";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(SkillId);
            TestContentContract(skill);
            TestAtWillIdentityProjection();
            TestTraitDistanceAndArcBonuses(skill);
            TestBonusDoesNotReachOtherRelocations();
            TestRuntimePreviewExecutionAndMovementLock(skill);
            TestMovementAndStandingGates(skill);
            TestAiUsesTheSameJumpGate(skill);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Rabbit jump regression"));
    }

    private void TestContentContract(SkillDefinition skill)
    {
        _test.True(skill != null, "兔裔蹬地跃应进入生产技能目录。");
        _test.Eq(skill?.MaxLevel ?? -1, 1, "蹬地跃出生即为唯一等级。");
        _test.Eq(skill?.NonCoreMaxLevel ?? -1, 1, "蹬地跃非核心上限应为1。");
        _test.Eq(skill?.LearnSource ?? new StringName(""), new StringName("subrace"), "蹬地跃来源应为亚种。");
        _test.Eq(skill?.MasterySources?.Count ?? -1, 0, "蹬地跃不应声明熟练度触发。");
        _test.Eq(skill?.AttributeGrowthProgress?.Count ?? -1, 0, "蹬地跃不应发放属性成长。");

        CombatSkillDefinition profile = skill?.CombatProfile;
        CombatSkillResourceCosts costs = profile?.GetEffectiveResourceCostValues(1)
            ?? CombatSkillResourceCosts.Zero;
        _test.Eq(profile?.TargetModeKind ?? BattleTargetMode.Unit, BattleTargetMode.Ground, "蹬地跃应选择地面落点。");
        _test.Eq(profile?.GetEffectiveRangeValue(1, 0) ?? -1, 4, "蹬地跃基础选点范围应为4。");
        _test.Eq(costs.ApCost, 1, "蹬地跃应消耗1AP。");
        _test.Eq(costs.StaminaCost, 10, "蹬地跃应消耗10体力。");
        _test.Eq(costs.MpCost, 0, "蹬地跃不消耗MP。");
        _test.Eq(costs.AuraCost, 0, "蹬地跃不消耗斗气。");
        _test.Eq(costs.CooldownTu, 40, "蹬地跃冷却应为40TU。");

        CombatEffectDefinition effect = FindJumpEffect(skill);
        _test.True(effect != null, "蹬地跃应投影一个typed jump效果。");
        _test.Eq(effect?.ForcedMoveDistance ?? -1, 4, "蹬地跃基础位移上限应为4。");
        _test.Eq(effect?.JumpBaseBudget ?? -1, 2, "蹬地跃基础预算应为2。");
        _test.True(Math.Abs((effect?.JumpStrScale ?? -1.0) - 0.3) < 0.0001, "蹬地跃力量系数应为0.3。");
        _test.True(Math.Abs((effect?.JumpArcRatio ?? -1.0) - 0.4) < 0.0001, "蹬地跃弧高比例应为0.4。");
        _test.Eq(effect?.JumpRangeMultiplier ?? -1, 1, "蹬地跃距离倍率应为1。");
    }

    private void TestTraitDistanceAndArcBonuses(SkillDefinition skill)
    {
        BattleGridService grid = new();
        BattleState state = BattleTestFixture.BuildFlatState("rabbit_jump_rules", new Vector2I(10, 4));
        BattleUnitState control = BuildJumper("rabbit_jump_control", "player", new Vector2I(1, 1), 10);
        BattleUnitState rabbit = BuildJumper("rabbit_jump_trait", "player", new Vector2I(1, 2), 10);
        ApplyRabbitJumpTraits(rabbit);
        state.SetUnit(control);
        state.SetUnit(rabbit);
        _test.True(grid.PlaceUnit(state, control, control.GetAnchorCoord(), true), "控制组应能放置。");
        _test.True(grid.PlaceUnit(state, rabbit, rabbit.GetAnchorCoord(), true), "兔裔组应能放置。");
        CombatEffectDefinition effect = FindJumpEffect(skill);

        _test.False(grid.CanJumpArc(state, control, new Vector2I(6, 1), effect), "力量10控制组不应跳到5格外。");
        _test.True(grid.CanJumpArc(state, rabbit, new Vector2I(6, 2), effect), "兔裔距离加成应让力量10跳到5格外。");
        _test.True(
            grid.CanJumpArc(state, new BattleUnitReadView(rabbit), new Vector2I(6, 2), effect),
            "只读预览应携带同一兔裔跳距加成。"
        );
        _test.Eq(BattleRangeService.GetEffectiveSkillRange(control, skill), 4, "控制组外层选点范围应保持4。");
        _test.Eq(BattleRangeService.GetEffectiveSkillRange(rabbit, skill), 6, "兔裔外层选点范围应只增加一次至6。");
        _test.Eq(
            BattleRangeService.GetEffectiveSkillRange(new BattleUnitReadView(rabbit), skill),
            6,
            "只读预览的外层选点范围也应为6。"
        );

        Vector2I controlMiddle = new(2, 1);
        Vector2I rabbitMiddle = new(2, 2);
        SetHeight(state, control.GetAnchorCoord(), 4);
        SetHeight(state, rabbit.GetAnchorCoord(), 4);
        SetHeight(state, new Vector2I(3, 1), 4);
        SetHeight(state, new Vector2I(3, 2), 4);
        SetHeight(state, controlMiddle, 7);
        SetHeight(state, rabbitMiddle, 7);
        _test.False(grid.CanJumpArc(state, control, new Vector2I(3, 1), effect), "控制组同距离弧顶等于高7障碍时应被挡住。");
        _test.True(grid.CanJumpArc(state, rabbit, new Vector2I(3, 2), effect), "兔裔应在短跳重分配后再获得1点弧高并越过高7障碍。");
        _test.True(
            grid.CanJumpArc(state, new BattleUnitReadView(rabbit), new Vector2I(3, 2), effect),
            "弧高加成的只读预览应与运行态一致。"
        );
        BattleTestFixture.DisposeBattleFixture(null, state);
    }

    private void TestAtWillIdentityProjection()
    {
        BattleUnitState rabbit = BuildJumper(
            "rabbit_jump_at_will_projection",
            "player",
            Vector2I.Zero,
            16
        );
        ApplyRabbitJumpTraits(rabbit);
        StringName chargeKey = new($"racial_skill_{SkillId}");

        _test.True(
            rabbit.HasAtWillIdentitySkillTyped(SkillId),
            "正式rabbit_half_orc投影应登记蹬地跃为at-will身份技能。"
        );
        _test.False(
            rabbit.HasPerBattleChargeTyped(chargeKey),
            "at-will蹬地跃不得伪造per-battle次数。"
        );
        _test.False(
            rabbit.HasPerTurnChargeTyped(chargeKey),
            "at-will蹬地跃不得伪造per-turn次数。"
        );

        BattleUnitState clone = rabbit.clone();
        _test.True(
            clone.HasAtWillIdentitySkillTyped(SkillId),
            "BattleUnitState clone应保留at-will身份技能集合。"
        );
        _test.True(
            new BattleUnitReadView(clone).HasAtWillIdentitySkill(SkillId),
            "detached read-view应保留at-will身份技能事实。"
        );
        _test.False(
            clone.HasPerBattleChargeTyped(chargeKey)
            || clone.HasPerTurnChargeTyped(chargeKey),
            "clone不得把at-will身份转换成有限次数。"
        );

        PassiveStatusOrchestrator.ApplyToUnit(rabbit, new PassiveSourceContext());
        _test.False(
            rabbit.HasAtWillIdentitySkillTyped(SkillId),
            "空PassiveSourceContext刷新应撤除旧的at-will身份投影。"
        );
        BattleTestFixture.DisposeBattleUnit(clone);
        BattleTestFixture.DisposeBattleUnit(rabbit);
    }

    private void TestBonusDoesNotReachOtherRelocations()
    {
        BattleUnitState rabbit = BuildJumper("rabbit_jump_scope", "player", Vector2I.Zero, 16);
        ApplyRabbitJumpTraits(rabbit);
        CombatEffectDefinition jump = BuildRelocationEffect("jump");
        CombatEffectDefinition blink = BuildRelocationEffect("blink");
        SkillDefinition unitJump = BuildRelocationSkill("unit_jump_scope", "unit", jump);
        SkillDefinition groundBlink = BuildRelocationSkill("ground_blink_scope", "ground", blink);

        _test.False(BattleGroundJumpRules.IsAutonomousGroundJumpSkill(unitJump), "unit-target Jump不属于施法者自主ground Jump。");
        _test.False(BattleGroundJumpRules.IsAutonomousGroundJumpSkill(groundBlink), "ground Blink不属于身体跳跃。");
        _test.Eq(BattleRangeService.GetEffectiveSkillRange(rabbit, unitJump), 4, "unit-target Jump不得获得外层+2。");
        _test.Eq(BattleRangeService.GetEffectiveSkillRange(rabbit, groundBlink), 4, "Blink不得获得外层+2。");
        BattleTestFixture.DisposeBattleUnit(rabbit);
    }

    private void TestRuntimePreviewExecutionAndMovementLock(SkillDefinition skill)
    {
        BattleUnitState rabbit = BuildJumper("rabbit_jump_runtime", "player", new Vector2I(1, 1), 16);
        ApplyRabbitJumpTraits(rabbit);
        BattleUnitState enemy = BuildJumper("rabbit_jump_runtime_enemy", "enemy", new Vector2I(9, 3), 10);
        using BattleTestFixture fixture = CreateFixture("rabbit_jump_runtime", skill, rabbit, enemy);
        Vector2I landing = new(7, 1);
        BattleCommand command = BuildJumpCommand(rabbit, landing);
        int movePointsBefore = rabbit.GetCurrentMovePoints();

        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(
            preview?.allowed == true,
            $"兔裔力量16应能预览6格蹬地跃。logs={string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}"
        );
        _test.Eq(rabbit.GetAnchorCoord(), new Vector2I(1, 1), "预览不得移动施法者。");
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.Eq(rabbit.GetAnchorCoord(), landing, "正式执行应落到6格外的玩家选定落点。");
        BattleJumpPresentation jumpPresentation =
            batch.ActionPresentations.OfType<BattleJumpPresentation>().SingleOrDefault();
        _test.True(jumpPresentation != null, "正式ground Jump应发布独立跳跃表现事实。");
        _test.Eq(jumpPresentation?.ArcHeight ?? -1, 4, "表现弧高应复用同一合法性计算结果并包含兔裔+1。");
        _test.True(jumpPresentation?.Relocated == true, "成功落点的跳跃表现事实应标记已位移。");
        _test.Eq(rabbit.GetCurrentAp(), 1, "执行应消耗1AP。");
        _test.Eq(rabbit.GetCurrentStamina(), 90, "执行应消耗10体力。");
        _test.Eq(rabbit.GetCooldownTyped(SkillId), 40, "执行应进入40TU冷却。");
        _test.Eq(rabbit.GetCurrentMovePoints(), movePointsBefore, "蹬地跃不得扣普通移动点数值。");
        _test.True(rabbit.IsNormalMovementLockedThisTurnTyped(), "正AP跳跃行动后应继续锁定普通移动。");

        rabbit.ResetTurnStateForTurnStartTyped();
        rabbit.SetCurrentAp(2);
        rabbit.SetCurrentStamina(100);
        rabbit.SetCooldownTyped(SkillId, 0);
        BattleCommand returnCommand = BuildJumpCommand(rabbit, new Vector2I(1, 1));
        BattlePreview returnPreview = fixture.Runtime.PreviewCommand(returnCommand);
        _test.True(
            returnPreview?.allowed == true,
            $"清除冷却并恢复新回合资源后，at-will蹬地跃应可再次预览。logs={string.Join(" | ", returnPreview?.LogLinesTyped ?? Array.Empty<string>())}"
        );
        using BattleEventBatch returnBatch = fixture.Runtime.IssueCommand(returnCommand);
        _test.Eq(rabbit.GetAnchorCoord(), new Vector2I(1, 1), "at-will蹬地跃第二次正式执行应返回起点。");
        _test.Eq(rabbit.GetCurrentAp(), 1, "第二次at-will跳跃仍应支付1AP。");
        _test.Eq(rabbit.GetCurrentStamina(), 90, "第二次at-will跳跃仍应支付10体力。");
        _test.Eq(rabbit.GetCooldownTyped(SkillId), 40, "第二次at-will跳跃仍应启动40TU冷却。");

        BattleTestFixture.DisposeBattlePreview(preview);
        BattleTestFixture.DisposeBattlePreview(returnPreview);
        BattleTestFixture.DisposeBattleCommand(command);
        BattleTestFixture.DisposeBattleCommand(returnCommand);
    }

    private void TestMovementAndStandingGates(SkillDefinition skill)
    {
        foreach (StringName statusId in new StringName[] { "rooted", "prone" })
        {
            BattleUnitState rabbit = BuildJumper($"rabbit_jump_{statusId}", "player", new Vector2I(1, 1), 16);
            ApplyRabbitJumpTraits(rabbit);
            rabbit.SetStatusEffect(new BattleStatusEffectState { status_id = statusId, duration = 20, stacks = 1 });
            BattleUnitState enemy = BuildJumper($"rabbit_jump_{statusId}_enemy", "enemy", new Vector2I(7, 3), 10);
            using BattleTestFixture fixture = CreateFixture($"rabbit_jump_{statusId}", skill, rabbit, enemy);
            BattleCommand command = BuildJumpCommand(rabbit, new Vector2I(3, 1));

            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            _test.False(preview?.allowed == true, $"{statusId} 应在正式预览中阻止自主跳跃。");
            _test.Eq(
                fixture.Runtime.GetSkillCastBlockReason(rabbit, skill),
                BattleSkillCastBlockReasonKind.MovementRestricted,
                $"{statusId} 应返回typed movement_restricted。"
            );
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.Eq(rabbit.GetAnchorCoord(), new Vector2I(1, 1), $"{statusId} 拒绝不得移动单位。");
            _test.Eq(rabbit.GetCurrentAp(), 2, $"{statusId} 拒绝不得消耗AP。");
            _test.Eq(rabbit.GetCurrentStamina(), 100, $"{statusId} 拒绝不得消耗体力。");
            _test.Eq(rabbit.GetCooldownTyped(SkillId), 0, $"{statusId} 拒绝不得启动冷却。");

            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void TestAiUsesTheSameJumpGate(SkillDefinition skill)
    {
        BattleUnitState rabbit = BuildJumper("rabbit_jump_ai", "hostile", new Vector2I(1, 1), 16);
        rabbit.control_mode = "ai";
        ApplyRabbitJumpTraits(rabbit);
        rabbit.SetStatusEffect(new BattleStatusEffectState { status_id = "prone", duration = 20, stacks = 1 });
        BattleUnitState threat = BuildJumper("rabbit_jump_ai_threat", "player", new Vector2I(2, 1), 10);
        using BattleTestFixture fixture = CreateFixture("rabbit_jump_ai", skill, threat, rabbit);
        UseGroundRepositionSkillActionDefinition action =
            TestEnemyDefinitionFactory.UseGroundRepositionSkill(
                "rabbit_jump_ai_probe",
                new StringName[] { SkillId },
                targetSelector: "nearest_enemy",
                minimumSafeDistance: 4,
                safeDistanceMargin: 0,
                desiredMaxDistanceBonus: 1,
                minSurvivalMarginGainToEscape: -1
            );

        BattleAiDecision decision = new BattleAiGroundRepositionActionEvaluator().Evaluate(
            action,
            BuildAiContext(fixture.Runtime, rabbit)
        );
        _test.True(decision == null, "AI应消费同一倒地施法门禁，不得生成随后才被preview拒绝的Jump命令。");
    }

    private static BattleTestFixture CreateFixture(
        StringName battleId,
        SkillDefinition skill,
        BattleUnitState ally,
        BattleUnitState enemy
    )
    {
        BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            battleId,
            new Vector2I(10, 5),
            new[] { ally },
            new[] { enemy }
        );
        fixture.Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = ally.unit_id;
        return fixture;
    }

    private static BattleUnitState BuildJumper(
        StringName id,
        StringName faction,
        Vector2I coord,
        int strength
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentAp: 2, currentHp: 100);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 2);
        unit.attribute_snapshot.SetValue("strength", strength);
        unit.SetCurrentStamina(100);
        unit.SetCurrentMovePoints(4);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        unit.AddKnownActiveSkill(SkillId);
        unit.SetKnownSkillLevelTyped(SkillId, 1);
        return unit;
    }

    private static void ApplyRabbitJumpTraits(BattleUnitState unit)
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        if (!content.IdentityCatalog.SubraceDefs.TryGetValue(
                "rabbit_half_orc",
                out SubraceDefinition rabbitSubrace
            ))
        {
            throw new InvalidOperationException("Production rabbit_half_orc subrace is missing.");
        }
        RaceTraitResolver.ApplyToUnit(
            unit,
            new PassiveSourceContext { subrace_def = rabbitSubrace }
        );
        unit.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = BattleInnateTraitRules.JumpDistanceStatusId,
                power = 2,
                stacks = 1,
            }
        );
        unit.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = BattleInnateTraitRules.JumpArcHeightStatusId,
                power = 1,
                stacks = 1,
            }
        );
    }

    private static void SetHeight(BattleState state, Vector2I coord, int height)
    {
        BattleCellState cell = state.GetCell(coord);
        cell.base_height = height;
        cell.RecalculateRuntimeValues();
    }

    private static BattleCommand BuildJumpCommand(BattleUnitState unit, Vector2I landing)
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = unit.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
            skill_id = SkillId,
            target_coord = landing,
        };
        command.AddTargetCoord(landing);
        return command;
    }

    private static BattleAiContext BuildAiContext(BattleRuntimeModule runtime, BattleUnitState unit)
    {
        runtime._ensure_ai_action_plan_for_unit(unit);
        runtime.TryGetAiActionPlanForUnit(unit.unit_id, out BattleAiRuntimeActionPlan actionPlan);
        var context = new BattleAiContext
        {
            state = runtime._state,
            unit_state = unit,
            grid_service = runtime._grid_service,
            runtime_action_plan = actionPlan,
            preview_command_callback = runtime.PreviewCommand,
            move_cost_callback = (candidate, target) =>
                runtime._get_ai_move_query_cost(
                    candidate.unit_id,
                    candidate.GetAnchorCoord(),
                    target
                ),
        };
        context.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
        runtime._bind_ai_helper_services_for_decision(unit, context);
        return context;
    }

    private static CombatEffectDefinition FindJumpEffect(SkillDefinition skill)
    {
        foreach (
            CombatEffectDefinition effect in skill?.CombatProfile?.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect?.ForcedMoveModeKind == BattleForcedMoveMode.Jump)
            {
                return effect;
            }
        }
        return null;
    }

    private static CombatEffectDefinition BuildRelocationEffect(StringName mode) =>
        TestSkillDefinitionProjection.BuildEffect(
            "forced_move",
            forcedMoveMode: mode,
            forcedMoveDistance: 4,
            jumpBaseBudget: mode == new StringName("jump") ? 2 : 0,
            jumpStrScale: mode == new StringName("jump") ? 0.3 : 0.0,
            jumpArcRatio: mode == new StringName("jump") ? 0.4 : 0.0
        );

    private static SkillDefinition BuildRelocationSkill(
        StringName id,
        StringName targetMode,
        CombatEffectDefinition effect
    ) =>
        TestSkillDefinitionProjection.BuildSkill(
            id,
            id.ToString(),
            TestSkillDefinitionProjection.BuildCombatProfile(
                id,
                new[] { effect },
                targetMode: targetMode,
                rangeValue: 4
            )
        );
}
