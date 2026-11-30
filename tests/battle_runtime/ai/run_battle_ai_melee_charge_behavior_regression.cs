using System;
using System.Collections.Generic;
using Godot;
using GStringArray = Godot.Collections.Array<string>;

public partial class run_battle_ai_melee_charge_behavior_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestNaturalWeaponMeleeAggressorCanUseHeavyStrike();
            TestMeleeAggressorChargeDecisionMovesTowardTarget();
            TestFormalAdvanceCommitsDecisionStatePatchOnce();
            TestFrontlineBulwarkChargeDecisionMovesTowardTarget();
            TestFrontlineBulwarkTauntProducesGroundSkillCommand();
            TestFrontlineBulwarkTauntDeclinesWithoutProtectedAlly();
            TestShortRegularMovePrefersCloseInOverCharge();
            TestChargeActionScoresWithResolvedStopAnchor();
            TestChargeBlockedAtStartClosesLogicalAttack();
            TestChargeTraceBalancesWhenPreviewThrows();
            TestThreeUnitMeleeChargeEngagesNearTargetWithoutOscillatingSouth();
            TestZeroMovePointsWithNearAndFarTargetsStillChargesFarTarget();
            TestBlockedNearTargetByTerrainOrBarrierStillAllowsChargeToFarTarget();
            TestDamagingChargeSkillNotSuppressedWhenNearTargetWithinMinDistance();
            TestChargeStateWithoutMoveToRangeIsNotSuppressed();
            TestFrontlineBulwarkAndPackLeaderCloseInAtDistanceTwoWithoutSafetyGateRejection();
            TestSuppressedChargeFallbackPassesMutationGuardAndReleasesBindings();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Battle AI melee charge behavior regression"));
    }

    private void TestNaturalWeaponMeleeAggressorCanUseHeavyStrike()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(3, 1));
        BattleUnitState wolf = BuildAiUnit(
            "natural_basic_wolf",
            "基础攻击荒狼",
            "hostile",
            new Vector2I(0, 0),
            "melee_aggressor",
            "pressure",
            new[] { "warrior_heavy_strike", "basic_attack" },
            28,
            2
        );
        wolf.SetNaturalWeaponProjectionTyped(
            "natural_weapon",
            "physical_pierce",
            1,
            new WeaponDice
            {
                dice_count = 1,
                dice_sides = 6,
                flat_bonus = 0,
            }
        );
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "basic_attack_target",
            "玩家",
            "player",
            new Vector2I(1, 0),
            new[] { "basic_attack" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        runtime.SetupStateForTests(state);

        BattleSkillCastBlockReasonKind heavyStrikeBlockReason = runtime.GetSkillCastBlockReason(
            wolf,
            runtime.GetSkillDefinitionTyped("warrior_heavy_strike")
        );
        _test.Eq(
            heavyStrikeBlockReason,
            BattleSkillCastBlockReasonKind.None,
            $"体力充足时，近战型天生武器荒狼的重击应通过 runtime 武器门槛。 reason={heavyStrikeBlockReason}"
        );

        var heavyStrikeCommand = new BattleCommand
        {
            command_type = BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            unit_id = wolf.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill("warrior_heavy_strike"),
            skill_id = "warrior_heavy_strike",
            target_unit_id = player.unit_id,
            target_coord = player.GetAnchorCoord(),
        };
        BattlePreview heavyStrikePreview = runtime.PreviewCommand(heavyStrikeCommand);
        string heavyStrikePreviewLog = heavyStrikePreview != null
            ? string.Join(";", heavyStrikePreview.log_lines)
            : "<null>";
        _test.True(
            heavyStrikePreview?.allowed == true,
            $"近战型天生武器重击应通过 canonical preview。 log={heavyStrikePreviewLog}"
        );

        BattleAiDecision decision = runtime._ai_service
            .ChooseCommand(BuildAiContext(runtime, wolf), captureTrace: false)
            ?.Decision;
        _test.True(decision?.command != null, "天生武器单位在近身 pressure 状态下应能产出攻击指令。");
        BattlePreview preview = runtime.PreviewCommand(decision?.command);
        _test.True(preview?.allowed == true, "天生武器AI选择的攻击指令应通过 runtime preview。");
    }

    private void TestMeleeAggressorChargeDecisionMovesTowardTarget()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(6, 3));
        BattleUnitState wolf = BuildAiUnit(
            "wolf_01",
            "荒狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge", "warrior_heavy_strike" },
            36,
            2
        );
        wolf.SetCurrentMovePoints(0);
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "player_01",
            "玩家",
            "player",
            new Vector2I(5, 1),
            new[] { "warrior_heavy_strike" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = wolf.unit_id;
        runtime.SetupStateForTests(state);

        BattleEventBatch batch = runtime.advance(0);
        _test.True(batch != null, "AI advance 应返回有效 batch。");
        _test.True(batch.log_lines.Count > 0, $"AI advance 应回传行动反馈。 log={batch.log_lines}");
        _test.True(
            wolf.GetAnchorCoord() != new Vector2I(0, 1),
            $"melee_aggressor 在 engage 状态下应优先用 charge 接敌。 coord={wolf.GetAnchorCoord()} log={batch.log_lines}"
        );
    }

    private void TestFormalAdvanceCommitsDecisionStatePatchOnce()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(6, 3));
        BattleUnitState wolf = BuildAiUnit(
            "state_patch_wolf",
            "状态提交荒狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "pressure",
            new[] { "charge", "warrior_heavy_strike" },
            36,
            2
        );
        wolf.SetCurrentMovePoints(0);
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);
        wolf.ai_blackboard.last_action_id = "stale_action";
        BattleUnitState player = BuildManualUnit(
            "state_patch_target",
            "状态提交目标",
            "player",
            new Vector2I(5, 1),
            new[] { "warrior_heavy_strike" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = wolf.unit_id;
        runtime.SetupStateForTests(state);

        BattleEventBatch batch = runtime.advance(0);

        _test.True(batch != null, "正式 AI advance 应返回有效 batch。");
        _test.Eq(
            wolf.ai_state_id,
            new StringName("engage"),
            "远离敌人时，正式 AI turn 应提交 pressure -> engage 状态迁移。"
        );
        _test.Eq(
            wolf.ai_blackboard.last_transition_previous_state_id,
            new StringName("pressure"),
            "正式 AI turn 应保存迁移前状态。"
        );
        _test.Eq(
            wolf.ai_blackboard.last_transition_state_id,
            new StringName("engage"),
            "正式 AI turn 应保存迁移后状态。"
        );
        _test.Eq(
            wolf.ai_blackboard.last_transition_rule_id,
            new StringName("engage_default"),
            "正式 AI turn 应保存命中的状态迁移规则。"
        );
        _test.True(
            wolf.ai_blackboard.last_action_id != new StringName("stale_action")
                && wolf.ai_blackboard.last_action_id != new StringName(""),
            "正式 AI turn 应用当前 action 覆盖旧 blackboard action。"
        );
        _test.Eq(
            wolf.ai_blackboard.turn_decision_count,
            1,
            "一次正式 AI advance 只能提交一次 decision patch。"
        );
    }

    private void TestFrontlineBulwarkChargeDecisionMovesTowardTarget()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(7, 3));
        BattleUnitState vanguard = BuildAiUnit(
            "vanguard_01",
            "荒狼先锋",
            "hostile",
            new Vector2I(0, 1),
            "frontline_bulwark",
            "engage",
            new[] { "charge", "warrior_shield_bash", "warrior_taunt", "warrior_guard" },
            42,
            2
        );
        vanguard.SetCurrentMovePoints(0);
        vanguard.SetCurrentStamina(80);
        vanguard.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "player_01",
            "玩家",
            "player",
            new Vector2I(5, 1),
            new[] { "warrior_heavy_strike" }
        );
        AddUnitToState(runtime, state, vanguard, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = vanguard.unit_id;
        runtime.SetupStateForTests(state);

        BattleEventBatch batch = runtime.advance(0);
        _test.True(batch != null, "frontline_bulwark AI advance 应返回有效 batch。");
        _test.True(batch.log_lines.Count > 0, $"frontline_bulwark AI advance 应回传行动反馈。 log={batch.log_lines}");
        _test.True(
            vanguard.GetAnchorCoord() != new Vector2I(0, 1),
            $"frontline_bulwark 在 engage 状态下应优先用 charge 接敌。 coord={vanguard.GetAnchorCoord()} log={batch.log_lines}"
        );
    }

    private void TestFrontlineBulwarkTauntProducesGroundSkillCommand()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent(
            useFormalDamageEstimates: true
        );
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(4, 3));
        BattleUnitState vanguard = BuildAiUnit(
            "taunt_vanguard",
            "嘲讽先锋",
            "hostile",
            new Vector2I(0, 1),
            "frontline_bulwark",
            "pressure",
            new[] { "warrior_taunt" },
            42,
            2
        );
        vanguard.SetCurrentStamina(80);
        vanguard.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "taunt_target",
            "嘲讽目标",
            "player",
            new Vector2I(1, 1),
            new[] { "basic_attack" }
        );
        EquipThreateningRangedWeapon(player);
        player.SetActionThresholdTyped(120);
        player.SetActionProgressTyped(119);
        BattleUnitState protectedAlly = BuildManualUnit(
            "taunt_protected_ally",
            "受保护友军",
            "hostile",
            new Vector2I(3, 1),
            Array.Empty<string>()
        );
        AddUnitToState(runtime, state, vanguard, isEnemy: true);
        AddUnitToState(runtime, state, protectedAlly, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        runtime.SetupStateForTests(state);

        BattleAiContext context = BuildAiContext(runtime, vanguard);
        SkillDefinition tauntDefinition = runtime.GetSkillDefinitionTyped(
            "warrior_taunt"
        );
        var scorePreview = new BattlePreview { allowed = true };
        scorePreview.AddTargetUnitId(player.unit_id);
        scorePreview.AddTargetCoord(player.GetAnchorCoord());
        BattleAiScoreInput tauntScore = runtime._ai_service
            .GetScoreService()
            .BuildSkillScoreInput(
                context,
                tauntDefinition,
                null,
                scorePreview,
                tauntDefinition?.CombatProfile?.EffectDefinitions
            );
        _test.True(
            (tauntScore?.estimated_taunt_ally_damage_relief ?? 0) > 0,
            "即将攻击另一名友军的理性目标应给挑衅产生正向保护收益。"
                + $" relief={tauntScore?.estimated_taunt_ally_damage_relief ?? -1}"
                + $" cast_block={runtime.GetSkillCastBlockReason(player, runtime.GetSkillDefinitionTyped("basic_attack"))}"
                + $" stamina={player.GetCurrentStamina()} ap={player.GetCurrentAp()}"
                + $" weapon_range={BattleRangeService.GetWeaponAttackRange(player)}"
                + $" already_disadvantaged={state.IsAttackDisadvantage(player, protectedAlly)}"
        );
        context.trace_enabled = true;
        BattleAiDecisionResult decisionResult = runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = decisionResult?.Decision;
        string traceSummary = FormatActionTraces(
            decisionResult?.TurnTrace?.ActionTraces
        );

        _test.Eq(
            decision?.command?.skill_id ?? (StringName)"",
            new StringName("warrior_taunt"),
            $"frontline_bulwark 只有嘲讽可用时应产出嘲讽指令。 trace={traceSummary}"
        );
        _test.True(
            decision?.command?.TargetCoordsTyped.Count > 0
                && decision.command.target_unit_id == (StringName)"",
            $"嘲讽指令应使用 ground target coords，而不是 unit target id。 trace={traceSummary}"
        );
        _test.True(
            runtime.PreviewCommand(decision?.command)?.allowed == true,
            "frontline_bulwark 生成的嘲讽 ground 指令应通过正式 preview。"
        );
    }

    private void TestFrontlineBulwarkTauntDeclinesWithoutProtectedAlly()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent(
            useFormalDamageEstimates: true
        );
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(3, 3));
        BattleUnitState vanguard = BuildAiUnit(
            "solo_taunt_vanguard",
            "单挑嘲讽先锋",
            "hostile",
            new Vector2I(0, 1),
            "frontline_bulwark",
            "pressure",
            new[] { "warrior_taunt" },
            42,
            2
        );
        vanguard.SetCurrentStamina(80);
        vanguard.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "solo_taunt_target",
            "单挑目标",
            "player",
            new Vector2I(1, 1),
            new[] { "basic_attack" }
        );
        EquipThreateningRangedWeapon(player);
        player.SetActionThresholdTyped(120);
        player.SetActionProgressTyped(119);
        AddUnitToState(runtime, state, vanguard, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        runtime.SetupStateForTests(state);

        BattleAiContext context = BuildAiContext(runtime, vanguard);
        context.trace_enabled = true;
        BattleAiDecisionResult decisionResult = runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = decisionResult?.Decision;
        string traceSummary = FormatActionTraces(
            decisionResult?.TurnTrace?.ActionTraces
        );

        _test.Eq(
            decision?.action_id ?? (StringName)"",
            new StringName("vanguard_wait"),
            $"没有其他友军可保护时，frontline_bulwark 不应浪费嘲讽。 trace={traceSummary}"
        );
        _test.True(
            decision?.command?.command_type
                == BattleTypedNames.ToStringName(BattleCommandKind.Wait),
            $"没有嘲讽保护收益时应产出合法等待指令。 trace={traceSummary}"
        );
    }

    private void TestShortRegularMovePrefersCloseInOverCharge()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(4, 3));
        BattleUnitState wolf = BuildAiUnit(
            "short_charge_wolf",
            "短距冲锋狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge", "warrior_heavy_strike" },
            36,
            2
        );
        wolf.SetCurrentMovePoints(2);
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "short_charge_target",
            "短距目标",
            "player",
            new Vector2I(2, 1),
            new[] { "warrior_heavy_strike" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        runtime.SetupStateForTests(state);

        BattleAiDecision decision = runtime._ai_service
            .ChooseCommand(BuildAiContext(runtime, wolf), captureTrace: false)
            ?.Decision;
        _test.True(decision?.command != null, "短距离接敌应产出合法 AI 指令。");
        _test.Eq(
            decision?.action_id ?? (StringName)"",
            (StringName)"wolf_close_in",
            "短距离且普通移动可达时应走 close_in，而不是 charge_open。"
        );
        _test.Eq(
            decision?.command?.command_type ?? (StringName)"",
            BattleTypedNames.ToStringName(BattleCommandKind.Move),
            "短距离接敌应生成移动指令。"
        );
        _test.Eq(
            decision?.command?.target_coord ?? new Vector2I(-1, -1),
            new Vector2I(1, 1),
            "短距离接敌应移动到贴身格。"
        );
    }

    private void TestChargeActionScoresWithResolvedStopAnchor()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(6, 3));
        var blockedCoord = new Vector2I(2, 1);
        if (state.ContainsCell(blockedCoord))
        {
            BattleCellState blockedCell = state.GetCell(blockedCoord);
            blockedCell.base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.DeepWater);
            blockedCell.RecalculateRuntimeValues();
        }
        state.RebuildCellColumns();
        BattleUnitState wolf = BuildAiUnit(
            "charge_score_wolf",
            "冲锋评分狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge" },
            36,
            2
        );
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "charge_focus_target",
            "目标玩家",
            "player",
            new Vector2I(4, 1),
            new[] { "warrior_heavy_strike" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        runtime.SetupStateForTests(state);

        UseChargeActionDefinition action = TestEnemyDefinitionFactory.UseCharge(
            "charge_resolved_stop_anchor",
            "charge",
            targetSelector: "nearest_enemy",
            minimumChargeMoveDistance: 1
        );
        BattleAiDecision decision = new BattleAiChargeActionEvaluator().Evaluate(
            action,
            BuildAiContext(runtime, wolf)
        );
        _test.True(decision?.command != null, "charge 评分回归应能产出合法冲锋指令。");
        _test.True(
            decision?.command?.target_coord != new Vector2I(-1, -1),
            "charge 评分回归应保留有效的声明目标格。"
        );
        BattlePreview preview = runtime.PreviewCommand(decision?.command);
        _test.True(preview?.allowed == true, "charge 评分回归中的正式 preview 必须允许该冲锋指令。");
        _test.Eq(
            preview?.resolved_anchor_coord ?? new Vector2I(-1, -1),
            new Vector2I(1, 1),
            "charge preview 应暴露与正式执行一致的 resolved_anchor_coord。"
        );
    }

    private void TestChargeBlockedAtStartClosesLogicalAttack()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(6, 3));
        var blockedCoord = new Vector2I(1, 1);
        BattleCellState blockedCell = state.GetCell(blockedCoord);
        blockedCell.base_terrain =
            BattleTerrainRules.ToStringName(BattleTerrainKind.DeepWater);
        blockedCell.RecalculateRuntimeValues();
        state.RebuildCellColumns();

        BattleUnitState charger = BuildAiUnit(
            "blocked_start_charger",
            "起步受阻冲锋者",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge" },
            36,
            2
        );
        charger.SetCurrentStamina(80);
        charger.attribute_snapshot.SetValue("stamina_max", 80);
        AddUnitToState(runtime, state, charger, isEnemy: true);
        state.phase = "unit_acting";
        state.active_unit_id = charger.unit_id;
        runtime.SetupStateForTests(state);

        var command = new BattleCommand
        {
            command_type =
                BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            unit_id = charger.unit_id,
            skill_entry_id =
                BattleSkillEntryIds.KnownSkill("charge"),
            skill_id = "charge",
            skill_variant_id = "charge_line",
            target_coord = new Vector2I(4, 1),
        };
        command.AddTargetCoord(command.target_coord);
        BattlePreview preview = runtime.PreviewCommand(command);
        _test.True(
            preview?.allowed == true,
            "首格不可通行仍应是可结算的冲锋命令。"
        );
        _test.Eq(
            preview?.resolved_anchor_coord ?? new Vector2I(-1, -1),
            charger.GetAnchorCoord(),
            "首格不可通行时预览落点应保持在原地。"
        );

        int apBefore = charger.GetCurrentAp();
        int staminaBefore = charger.GetCurrentStamina();
        Vector2I anchorBefore = charger.GetAnchorCoord();
        using BattleEventBatch batch = runtime.IssueCommand(command);

        _test.Eq(
            charger.GetAnchorCoord(),
            anchorBefore,
            "起步受阻的冲锋不应移动单位。"
        );
        _test.Eq(
            charger.GetCurrentAp(),
            apBefore - 1,
            "起步受阻仍是已执行命令，AP 应且仅应扣除一次。"
        );
        _test.Eq(
            charger.GetCurrentStamina(),
            staminaBefore - 50,
            "起步受阻仍是已执行命令，体力应且仅应扣除一次。"
        );
        _test.Eq(
            charger.GetCooldownTyped("charge"),
            50,
            "起步受阻仍应进入冲锋冷却。"
        );
        _test.True(
            LogsContain(batch.LogLinesTyped, "起步时被拦下"),
            "起步受阻应保留明确的结算日志。"
        );
        _test.Eq(
            batch.ReportEntriesTyped.Count,
            0,
            "纯位移冲锋在零步结算时不应伪造攻击事实。"
        );
        _test.Eq(
            runtime._counterattackSystem.PendingCount,
            0,
            "零步冲锋不应留下待处理反击。"
        );
        _test.False(
            runtime._attackActionCoordinator.HasActiveBoundary,
            "IssueCommand 返回后不得残留 reaction boundary。"
        );
    }

    private void TestChargeTraceBalancesWhenPreviewThrows()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(6, 3));
        BattleUnitState wolf = BuildAiUnit(
            "charge_trace_wolf",
            "冲锋追踪狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge" },
            36,
            2
        );
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);
        BattleUnitState player = BuildManualUnit(
            "charge_trace_target",
            "冲锋追踪目标",
            "player",
            new Vector2I(4, 1),
            new[] { "warrior_heavy_strike" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        runtime.SetupStateForTests(state);

        UseChargeActionDefinition definition = TestEnemyDefinitionFactory.UseCharge(
            "charge_trace_exception",
            "charge",
            targetSelector: "nearest_enemy",
            minimumChargeMoveDistance: 1
        );
        BattleAiContext context = BuildAiContext(runtime, wolf);

        BattleAiTraceExceptionProbe.AssertPreservedAndBalanced(
            _test,
            "charge preview failure",
            expectedFailure =>
            {
                context.preview_command_callback = _ => throw expectedFailure;
                new BattleAiChargeActionEvaluator().Evaluate(definition, context);
            },
            "charge:formal_preview",
            "charge:evaluate_variant"
        );
    }

    private void TestThreeUnitMeleeChargeEngagesNearTargetWithoutOscillatingSouth()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(24, 46));
        BattleUnitState wolf = BuildAiUnit(
            "oscillation_repro_wolf",
            "防震荡荒狼",
            "hostile",
            new Vector2I(21, 37),
            "melee_aggressor",
            "engage",
            new[] { "charge", "basic_attack" },
            36,
            2
        );
        ApplyDefaultNaturalMeleeWeapon(wolf);
        wolf.SetCurrentMovePoints(4);
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);

        BattleUnitState northTarget = BuildManualUnit(
            "north_target",
            "北方目标",
            "player",
            new Vector2I(21, 31),
            new[] { "basic_attack" }
        );
        ApplyDefaultNaturalMeleeWeapon(northTarget);
        BattleUnitState southTarget = BuildManualUnit(
            "south_target",
            "南方目标",
            "player",
            new Vector2I(21, 43),
            new[] { "basic_attack" }
        );
        ApplyDefaultNaturalMeleeWeapon(southTarget);

        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, northTarget, isEnemy: false);
        AddUnitToState(runtime, state, southTarget, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = wolf.unit_id;
        runtime.SetupStateForTests(state);

        BattleAiDecision openDecision = runtime._ai_service
            .ChooseCommand(BuildProductionAiContext(runtime, wolf), captureTrace: false)
            ?.Decision;
        _test.Eq(
            openDecision?.action_id ?? (StringName)"",
            (StringName)"wolf_charge_open",
            "三单位开局距离均为 6 时，荒狼应先用 wolf_charge_open 冲锋接敌。"
        );
        _test.Eq(
            openDecision?.command?.skill_id ?? (StringName)"",
            (StringName)"charge",
            "开局冲锋应产出 charge 技能命令。"
        );
        using (BattleEventBatch openBatch = runtime.IssueCommand(openDecision.command))
        {
            _test.True(openBatch != null, "开局冲锋应成功结算。");
        }
        _test.Eq(
            wolf.GetAnchorCoord(),
            new Vector2I(21, 33),
            "开局向北冲锋 4 格后应停在 (21,33)，距离北方目标 2 格。"
        );

        wolf.ResetTurnStateForTurnStartTyped();
        wolf.SetCurrentAp(2);
        wolf.SetCurrentMovePoints(4);
        wolf.SetCurrentStamina(80);
        wolf.SetCooldownTyped("charge", 0);
        wolf.ai_state_id = "engage";

        BattleAiContext closeContext = BuildProductionAiContext(runtime, wolf);
        closeContext.trace_enabled = true;
        BattleAiDecisionResult closeResult = runtime._ai_service.ChooseCommand(
            closeContext,
            captureTrace: true
        );
        BattleAiDecision closeDecision = closeResult?.Decision;
        string closeTrace = FormatActionTraces(closeResult?.TurnTrace?.ActionTraces);
        _test.Eq(
            closeDecision?.action_id ?? (StringName)"",
            (StringName)"wolf_close_in",
            $"已贴近北方目标(距离 2)且普通移动可接敌攻击时，不得再向南方远敌冲锋震荡。 trace={closeTrace}"
        );
        _test.Eq(
            closeDecision?.command?.command_type ?? (StringName)"",
            BattleTypedNames.ToStringName(BattleCommandKind.Move),
            $"防震荡决策应输出普通移动指令。 trace={closeTrace}"
        );
        _test.Eq(
            closeDecision?.command?.target_coord ?? new Vector2I(-1, -1),
            new Vector2I(21, 32),
            $"应从 (21,33) 走到贴身格 (21,32) 接敌北方目标。 trace={closeTrace}"
        );
        using (BattleEventBatch moveBatch = runtime.IssueCommand(closeDecision.command))
        {
            _test.True(moveBatch != null, "向北方目标贴身的普通移动应成功执行。");
        }
        _test.Eq(
            wolf.GetAnchorCoord(),
            new Vector2I(21, 32),
            "普通移动后荒狼应落位在 (21,32)。"
        );

        int northHpBefore = northTarget.GetCurrentHp();
        BattleAiDecision attackDecision = runtime._ai_service
            .ChooseCommand(BuildProductionAiContext(runtime, wolf), captureTrace: false)
            ?.Decision;
        _test.True(
            attackDecision?.command?.IsSkill() == true
                && attackDecision.command.target_unit_id == northTarget.unit_id,
            $"贴身到 (21,32) 后，本回合剩余 AP 应直接攻击北方目标。 actual={attackDecision?.action_id}"
        );
        using (BattleEventBatch attackBatch = runtime.IssueCommand(attackDecision.command))
        {
            _test.True(attackBatch != null, "贴身攻击应成功结算。");
        }
        _test.True(
            northTarget.GetCurrentHp() < northHpBefore,
            $"贴身攻击应对北方目标造成真实伤害。 before={northHpBefore} after={northTarget.GetCurrentHp()}"
        );
    }

    private void TestZeroMovePointsWithNearAndFarTargetsStillChargesFarTarget()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(8, 5));
        BattleUnitState wolf = BuildAiUnit(
            "zero_mp_charge_wolf",
            "零移动力冲锋狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge", "basic_attack" },
            36,
            2
        );
        ApplyDefaultNaturalMeleeWeapon(wolf);
        wolf.SetCurrentMovePoints(0);
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);

        BattleUnitState nearTarget = BuildManualUnit(
            "zero_mp_near_target",
            "近处目标",
            "player",
            new Vector2I(0, 3),
            new[] { "basic_attack" }
        );
        BattleUnitState farTarget = BuildManualUnit(
            "zero_mp_far_target",
            "远处目标",
            "player",
            new Vector2I(6, 1),
            new[] { "basic_attack" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, nearTarget, isEnemy: false);
        AddUnitToState(runtime, state, farTarget, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = wolf.unit_id;
        runtime.SetupStateForTests(state);

        BattleAiDecision decision = runtime._ai_service
            .ChooseCommand(BuildProductionAiContext(runtime, wolf), captureTrace: false)
            ?.Decision;
        _test.Eq(
            decision?.action_id ?? (StringName)"",
            (StringName)"wolf_charge_open",
            "移动力为 0 时无法用普通移动接敌，应允许回退评估并冲锋远距目标。"
        );
        _test.Eq(
            decision?.command?.skill_id ?? (StringName)"",
            (StringName)"charge",
            "零移动力时仍应产出 charge 指令。"
        );
    }

    private void TestBlockedNearTargetByTerrainOrBarrierStillAllowsChargeToFarTarget()
    {
        // Case A: impassable DeepWater wall blocks all normal movement paths to near target.
        using (BattleRuntimeScope terrainScope = BuildRuntimeWithEnemyContent())
        {
            BattleRuntimeModule runtime = terrainScope.Runtime;
            BattleState state = BuildFlatState(new Vector2I(10, 5));
            for (int x = 0; x < 10; x++)
            {
                BattleCellState waterCell = state.GetCell(new Vector2I(x, 1));
                waterCell.base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.DeepWater);
                waterCell.RecalculateRuntimeValues();
            }
            state.RebuildCellColumns();

            BattleUnitState wolf = BuildAiUnit(
                "terrain_blocked_wolf",
                "地形阻断狼",
                "hostile",
                new Vector2I(4, 2),
                "melee_aggressor",
                "engage",
                new[] { "charge", "basic_attack" },
                36,
                2
            );
            ApplyDefaultNaturalMeleeWeapon(wolf);
            wolf.SetCurrentMovePoints(4);
            wolf.SetCurrentStamina(80);
            wolf.attribute_snapshot.SetValue("stamina_max", 80);

            BattleUnitState nearTarget = BuildManualUnit(
                "terrain_blocked_near",
                "隔水近敌",
                "player",
                new Vector2I(4, 0),
                new[] { "basic_attack" }
            );
            BattleUnitState farTarget = BuildManualUnit(
                "terrain_open_far",
                "同侧远敌",
                "player",
                new Vector2I(9, 2),
                new[] { "basic_attack" }
            );
            AddUnitToState(runtime, state, wolf, isEnemy: true);
            AddUnitToState(runtime, state, nearTarget, isEnemy: false);
            AddUnitToState(runtime, state, farTarget, isEnemy: false);
            state.phase = "unit_acting";
            state.active_unit_id = wolf.unit_id;
            runtime.SetupStateForTests(state);

            BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
                BuildProductionAiContext(runtime, wolf),
                captureTrace: true
            );
            BattleAiDecision decision = result?.Decision;
            string trace = FormatActionTraces(result?.TurnTrace?.ActionTraces);
            _test.Eq(
                decision?.action_id ?? (StringName)"",
                (StringName)"wolf_charge_open",
                $"近敌被不可通行地形阻断且普通移动不可达时，应允许冲锋同侧远敌。 winner={FormatDecisionScore(decision)} trace={trace}"
            );
            _test.Eq(
                decision?.command?.skill_id ?? (StringName)"",
                (StringName)"charge",
                $"地形阻断近敌场景下应产出 charge 技能指令。 winner={FormatDecisionScore(decision)} trace={trace}"
            );
        }

        // Case B: layered barrier enclosing near target blocks post-move attack against near target.
        using (BattleRuntimeScope barrierScope = BuildRuntimeWithEnemyContent())
        {
            BattleRuntimeModule runtime = barrierScope.Runtime;
            BattleState state = BuildFlatState(new Vector2I(10, 5));
            BattleUnitState wolf = BuildAiUnit(
                "barrier_blocked_wolf",
                "屏障阻断狼",
                "hostile",
                new Vector2I(4, 2),
                "melee_aggressor",
                "engage",
                new[] { "charge", "basic_attack" },
                36,
                2
            );
            ApplyDefaultNaturalMeleeWeapon(wolf);
            wolf.SetCurrentMovePoints(4);
            wolf.SetCurrentStamina(80);
            wolf.attribute_snapshot.SetValue("stamina_max", 80);

            BattleUnitState nearTarget = BuildManualUnit(
                "barrier_blocked_near",
                "屏障内近敌",
                "player",
                new Vector2I(4, 0),
                new[] { "basic_attack" }
            );
            BattleUnitState farTarget = BuildManualUnit(
                "barrier_open_far",
                "无屏障远敌",
                "player",
                new Vector2I(9, 2),
                new[] { "basic_attack" }
            );
            AddUnitToState(runtime, state, wolf, isEnemy: true);
            AddUnitToState(runtime, state, nearTarget, isEnemy: false);
            AddUnitToState(runtime, state, farTarget, isEnemy: false);

            var barrierLayer = new BattleBarrierLayerState
            {
                LayerId = "wall",
                DisplayName = "阻断屏障层",
                Order = 1,
                Broken = false,
            };
            barrierLayer.SetBlockedCategories(
                new[] { new StringName("physical"), new StringName("magic") }
            );
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "charge_near_target_barrier",
                ProfileId = "charge_near_target_barrier",
                DisplayName = "隔绝法球",
                SourceUnitId = nearTarget.unit_id,
                SourceSkillId = "barrier_probe",
                AnchorCoord = nearTarget.GetAnchorCoord(),
                RadiusCells = 0,
                AreaPattern = "single",
                RemainingTu = 60,
                CreatedTu = 0,
                SaveDc = 15,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { barrierLayer });
            state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);

            state.phase = "unit_acting";
            state.active_unit_id = wolf.unit_id;
            runtime.SetupStateForTests(state);

            BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
                BuildProductionAiContext(runtime, wolf),
                captureTrace: true
            );
            BattleAiDecision decision = result?.Decision;
            string trace = FormatActionTraces(result?.TurnTrace?.ActionTraces);
            _test.Eq(
                decision?.action_id ?? (StringName)"",
                (StringName)"wolf_charge_open",
                $"近敌被多层屏障隔绝且移动后无法攻击时，应允许冲锋无屏障远敌。 winner={FormatDecisionScore(decision)} trace={trace}"
            );
            _test.Eq(
                decision?.command?.skill_id ?? (StringName)"",
                (StringName)"charge",
                $"屏障阻断近敌场景下应产出 charge 技能指令。 winner={FormatDecisionScore(decision)} trace={trace}"
            );
        }
    }

    private void TestDamagingChargeSkillNotSuppressedWhenNearTargetWithinMinDistance()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(8, 5));
        BattleUnitState charger = BuildAiUnit(
            "damaging_charge_unit",
            "旋风冲锋测试者",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "warrior_whirlwind_slash", "basic_attack" },
            36,
            2
        );
        charger.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "test_greatsword",
                weapon_profile_type_id = "greatsword",
                weapon_range_type = "melee",
                weapon_family = "sword",
                weapon_current_grip = "two_handed",
                weapon_attack_range = 1,
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 10 },
                weapon_uses_two_hands = true,
                weapon_physical_damage_tag = "physical_slash",
            }
        );
        charger.SetCurrentMovePoints(4);
        charger.SetCurrentStamina(80);
        charger.attribute_snapshot.SetValue("stamina_max", 80);
        charger.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        charger.SetCurrentAura(120);
        charger.attribute_snapshot.SetValue("aura_max", 120);

        BattleUnitState nearTarget = BuildManualUnit(
            "damaging_charge_near",
            "近处目标",
            "player",
            new Vector2I(0, 3),
            new[] { "basic_attack" }
        );
        BattleUnitState farTarget = BuildManualUnit(
            "damaging_charge_far",
            "远处目标",
            "player",
            new Vector2I(6, 1),
            new[] { "basic_attack" }
        );
        AddUnitToState(runtime, state, charger, isEnemy: true);
        AddUnitToState(runtime, state, nearTarget, isEnemy: false);
        AddUnitToState(runtime, state, farTarget, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = charger.unit_id;
        runtime.SetupStateForTests(state);

        UseChargeActionDefinition action = TestEnemyDefinitionFactory.UseCharge(
            "damaging_charge_probe",
            "warrior_whirlwind_slash",
            scoreBucketId: "charge_open",
            targetSelector: "nearest_enemy",
            minimumChargeMoveDistance: 3
        );
        BattleAiContext context = BuildProductionAiContext(runtime, charger);
        context.trace_enabled = true;
        BattleAiDecision decision = null;
        try
        {
            decision = new BattleAiChargeActionEvaluator().Evaluate(action, context);
            string trace = FormatActionTraces(context.GetActionTracesTyped());
            _test.True(
                decision?.command != null,
                $"包含伤害/路径攻击效果的冲锋技能在近敌 <= 3 时不应被纯位移防震荡门槛提前截断。 block={runtime.GetSkillCastBlockReason(charger, runtime.GetSkillDefinitionTyped("warrior_whirlwind_slash"))} trace={trace}"
            );
            _test.Eq(
                decision?.command?.skill_id ?? (StringName)"",
                (StringName)"warrior_whirlwind_slash",
                $"非纯位移冲锋应继续评估并产出 warrior_whirlwind_slash 冲锋指令。 trace={trace}"
            );
            _test.False(
                trace.Contains("primary_target_engageable_by_normal_move", StringComparison.Ordinal),
                $"非纯位移冲锋不应触发纯位移防震荡早退。 trace={trace}"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }
    }

    private void TestChargeStateWithoutMoveToRangeIsNotSuppressed()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(8, 5));
        BattleUnitState wolf = BuildAiUnit(
            "charge_only_state_wolf",
            "无移动动作状态狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge", "basic_attack" },
            36,
            2
        );
        ApplyDefaultNaturalMeleeWeapon(wolf);
        wolf.SetCurrentMovePoints(4);
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);

        BattleUnitState nearTarget = BuildManualUnit(
            "charge_only_near",
            "近处目标",
            "player",
            new Vector2I(0, 3),
            new[] { "basic_attack" }
        );
        BattleUnitState farTarget = BuildManualUnit(
            "charge_only_far",
            "远处目标",
            "player",
            new Vector2I(6, 1),
            new[] { "basic_attack" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, nearTarget, isEnemy: false);
        AddUnitToState(runtime, state, farTarget, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = wolf.unit_id;
        runtime.SetupStateForTests(state);

        UseChargeActionDefinition chargeAction = TestEnemyDefinitionFactory.UseCharge(
            "charge_only_open",
            "charge",
            scoreBucketId: "charge_open",
            targetSelector: "nearest_enemy",
            minimumChargeMoveDistance: 3
        );
        using var customPlan = new BattleAiRuntimeActionPlan();
        customPlan.AddStateActions(
            "engage",
            new EnemyAiActionDefinition[]
            {
                chargeAction,
                TestEnemyDefinitionFactory.Wait("charge_only_wait"),
            }
        );

        BattleAiContext context = BuildProductionAiContext(runtime, wolf);
        context.runtime_action_plan = customPlan;
        BattleAiDecision decision = null;
        try
        {
            decision = new BattleAiChargeActionEvaluator().Evaluate(chargeAction, context);
            _test.True(
                decision?.command != null,
                "当前状态仅包含 use_charge + wait（无 move_to_range）时，不应抑制冲锋次选目标。"
            );
            _test.Eq(
                decision?.command?.skill_id ?? (StringName)"",
                (StringName)"charge",
                "无 move_to_range 状态下应正常产出 charge 指令。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
        }
    }

    private void TestFrontlineBulwarkAndPackLeaderCloseInAtDistanceTwoWithoutSafetyGateRejection()
    {
        (string BrainId, string StateId, string ExpectedCloseInActionId)[] cases =
        {
            ("frontline_bulwark", "engage", "vanguard_close_in"),
            ("pack_leader", "hunt", "pack_leader_close_in"),
        };

        foreach ((string brainId, string stateId, string expectedActionId) in cases)
        {
            using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
            BattleRuntimeModule runtime = runtimeScope.Runtime;
            BattleState state = BuildFlatState(new Vector2I(8, 8));
            BattleUnitState actor = BuildAiUnit(
                $"{brainId}_close_in_actor",
                $"{brainId} 贴身测试单位",
                "hostile",
                new Vector2I(0, 1),
                brainId,
                stateId,
                new[] { "charge", "basic_attack" },
                42,
                2
            );
            ApplyDefaultNaturalMeleeWeapon(actor);
            actor.SetCurrentMovePoints(4);
            actor.SetCurrentStamina(80);
            actor.attribute_snapshot.SetValue("stamina_max", 80);

            BattleUnitState nearTarget = BuildManualUnit(
                $"{brainId}_near_target",
                "近处威胁目标",
                "player",
                new Vector2I(2, 1),
                new[] { "basic_attack" }
            );
            ApplyDefaultNaturalMeleeWeapon(nearTarget);
            BattleUnitState farTarget = BuildManualUnit(
                $"{brainId}_far_target",
                "远处目标",
                "player",
                new Vector2I(0, 6),
                new[] { "basic_attack" }
            );
            ApplyDefaultNaturalMeleeWeapon(farTarget);

            AddUnitToState(runtime, state, actor, isEnemy: true);
            AddUnitToState(runtime, state, nearTarget, isEnemy: false);
            AddUnitToState(runtime, state, farTarget, isEnemy: false);
            state.phase = "unit_acting";
            state.active_unit_id = actor.unit_id;
            runtime.SetupStateForTests(state);

            BattleAiContext context = BuildProductionAiContext(runtime, actor);
            context.trace_enabled = true;
            BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
                context,
                captureTrace: true
            );
            BattleAiDecision decision = result?.Decision;
            string trace = FormatActionTraces(result?.TurnTrace?.ActionTraces);
            _test.Eq(
                decision?.action_id ?? (StringName)"",
                new StringName(expectedActionId),
                $"{brainId} 在距离 2 时应通过 {expectedActionId} 贴身，不得被 SafetyGate 拒绝或转去冲锋远敌。 trace={trace}"
            );
            _test.Eq(
                decision?.command?.command_type ?? (StringName)"",
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                $"{brainId} 在距离 2 应选择普通移动贴身。 trace={trace}"
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(1, 1),
                $"{brainId} 应移动到 (1,1) 贴身近敌。 trace={trace}"
            );
        }
    }

    private void TestSuppressedChargeFallbackPassesMutationGuardAndReleasesBindings()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
#if MAGIC_AI_MUTATION_DIAGNOSTICS
        runtime._ai_service.MutationGuardMode = BattleAiMutationGuardMode.FullSnapshotDiagnostic;
#endif
        BattleState state = BuildFlatState(new Vector2I(8, 5));
        BattleUnitState wolf = BuildAiUnit(
            "mutation_guard_charge_wolf",
            "变异守卫冲锋狼",
            "hostile",
            new Vector2I(0, 1),
            "melee_aggressor",
            "engage",
            new[] { "charge", "basic_attack" },
            36,
            2
        );
        ApplyDefaultNaturalMeleeWeapon(wolf);
        wolf.SetCurrentMovePoints(4);
        wolf.SetCurrentStamina(80);
        wolf.attribute_snapshot.SetValue("stamina_max", 80);

        BattleUnitState nearTarget = BuildManualUnit(
            "mutation_guard_near",
            "守卫近处目标",
            "player",
            new Vector2I(0, 3),
            new[] { "basic_attack" }
        );
        BattleUnitState farTarget = BuildManualUnit(
            "mutation_guard_far",
            "守卫远处目标",
            "player",
            new Vector2I(6, 1),
            new[] { "basic_attack" }
        );
        AddUnitToState(runtime, state, wolf, isEnemy: true);
        AddUnitToState(runtime, state, nearTarget, isEnemy: false);
        AddUnitToState(runtime, state, farTarget, isEnemy: false);
        state.phase = "unit_acting";
        state.active_unit_id = wolf.unit_id;
        runtime.SetupStateForTests(state);

        BattleAiContext context = BuildProductionAiContext(runtime, wolf);
        context.trace_enabled = true;
        BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = result?.Decision;
        string trace = FormatActionTraces(result?.TurnTrace?.ActionTraces);

        _test.Eq(
            decision?.action_id ?? (StringName)"",
            (StringName)"wolf_close_in",
            $"变异守卫下纯位移冲锋防震荡应让位于 wolf_close_in。 trace={trace}"
        );
        _test.Eq(
            decision?.command?.command_type ?? (StringName)"",
            BattleTypedNames.ToStringName(BattleCommandKind.Move),
            $"防震荡结果应为合法移动命令。 trace={trace}"
        );
        _test.False(
            context.HasRuntimeBindings,
            "ChooseCommand 结束后 BattleAiContext 不得残留任何 runtime bindings。"
        );
    }

    private static BattleAiContext BuildProductionAiContext(
        BattleRuntimeModule runtime,
        BattleUnitState unitState
    )
    {
        runtime._ensure_ai_action_plan_for_unit(unitState);
        BattleAiContext context = runtime._prepare_ai_context_for_decision(unitState);
        runtime._bind_ai_helper_services_for_decision(unitState, context);
        return context;
    }

    private static void ApplyDefaultNaturalMeleeWeapon(BattleUnitState unit)
    {
        unit?.SetNaturalWeaponProjectionTyped(
            "natural_weapon",
            "physical_pierce",
            1,
            new WeaponDice
            {
                dice_count = 1,
                dice_sides = 6,
                flat_bonus = 0,
            }
        );
    }

    private static BattleRuntimeScope BuildRuntimeWithEnemyContent(
        bool useFormalDamageEstimates = false
    )
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        var runtime = new BattleRuntimeModule();
        runtime.setup(
            null,
            gameSession.GetSkillDefinitionsTyped(),
            gameSession.GetEnemyTemplateDefinitions(),
            gameSession.GetEnemyAiBrainDefinitions(),
            null
        );
        runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
        BattleDamageResolver damageResolver = useFormalDamageEstimates
            ? new BattleDamageResolver()
            : new FixedSuccessOneDamageResolver();
        damageResolver.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
        runtime.ConfigureDamageResolverForTests(damageResolver);
        return new BattleRuntimeScope(runtime, gameSession);
    }

    private static BattleState BuildFlatState(Vector2I mapSize)
    {
        var state = new BattleState
        {
            battle_id = "ai_melee_charge_behavior_regression",
            phase = "timeline_running",
            map_size = mapSize,
            timeline = new BattleTimelineState(),
        };
        for (int y = 0; y < mapSize.Y; y++)
        {
            for (int x = 0; x < mapSize.X; x++)
            {
                var cell = new BattleCellState
                {
                    coord = new Vector2I(x, y),
                    base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.Land),
                    base_height = 4,
                    height_offset = 0,
                };
                cell.RecalculateRuntimeValues();
                state.SetCell(cell.coord, cell);
            }
        }
        state.RebuildCellColumns();
        return state;
    }

    private static BattleAiContext BuildAiContext(BattleRuntimeModule runtime, BattleUnitState unitState)
    {
        runtime._ensure_ai_action_plan_for_unit(unitState);
        runtime.TryGetAiActionPlanForUnit(
            unitState.unit_id,
            out BattleAiRuntimeActionPlan actionPlan
        );
        var context = new BattleAiContext
        {
            state = runtime._state,
            unit_state = unitState,
            grid_service = runtime._grid_service,
            move_cost_callback = (unit, targetCoord) =>
                runtime._get_ai_move_query_cost(unit.unit_id, unit.GetAnchorCoord(), targetCoord),
            runtime_action_plan = actionPlan,
        };
        context.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
        runtime._bind_ai_helper_services_for_decision(unitState, context);
        return context;
    }

    private static bool LogsContain(
        IReadOnlyList<string> logLines,
        string fragment
    )
    {
        foreach (string line in logLines ?? Array.Empty<string>())
        {
            if (
                line?.Contains(
                    fragment,
                    StringComparison.Ordinal
                ) == true
            )
            {
                return true;
            }
        }
        return false;
    }

    private static BattleUnitState BuildAiUnit(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord,
        StringName brainId,
        StringName stateId,
        IReadOnlyList<string> skillIds,
        int currentHp,
        int currentAp
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = displayName,
            faction_id = factionId,
            control_mode = "ai",
            ai_brain_id = brainId,
            ai_state_id = stateId,
        }.WithCombatResourcesForTest(
            hp: currentHp,
            mp: 120,
            stamina: 8,
            ap: currentAp,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        SeedBaseAttributesAndArmorClass(unit, Math.Max(currentHp, 24), 8, 12);
        unit.attribute_snapshot.SetValue("mp_max", 120);
        unit.attribute_snapshot.SetValue("action_points", Math.Max(currentAp, 2));
        foreach (string rawSkillId in skillIds)
        {
            StringName skillId = rawSkillId;
            unit.AddKnownActiveSkill(skillId);
            unit.SetKnownSkillLevelTyped(
                skillId,
                skillId.ToString().StartsWith("mage_", StringComparison.Ordinal) ? 3 : 1
            );
        }
        return unit;
    }

    private static string FormatActionTraces(
        IReadOnlyList<AiActionTrace> traces
    )
    {
        var parts = new List<string>();
        foreach (AiActionTrace trace in traces ?? Array.Empty<AiActionTrace>())
        {
            var blockReasons = new List<string>();
            foreach ((string reason, int count) in trace.BlockReasons)
            {
                blockReasons.Add($"{reason}={count}");
            }
            var candidateScores = new List<string>();
            foreach (AiCandidateSummary candidate in trace.TopCandidates)
            {
                candidateScores.Add(
                    $"{candidate.Label}:total={candidate.TotalScore},"
                        + $"cmd={candidate.Command?.CommandType}/{candidate.Command?.SkillId},"
                        + FormatScoreFacts(candidate.ScoreInput)
                );
            }
            string opportunity = trace.Metadata.TryGetValue(
                "combat_opportunity",
                out object opportunityValue
            )
                ? opportunityValue?.ToString() ?? ""
                : "";
            parts.Add(
                $"{trace.ActionId}[eval={trace.EvaluationCount},candidates={trace.CandidateCount},"
                    + $"blocked={trace.BlockedCount},preview_reject={trace.PreviewRejectCount},"
                    + $"chosen={trace.Chosen},opportunity={opportunity},"
                    + $"best={FormatScoreFacts(trace.BestScoreInput)},"
                    + $"scores={string.Join(",", candidateScores)},"
                    + $"reasons={string.Join(",", blockReasons)}]"
            );
        }
        return string.Join(";", parts);
    }

    private static string FormatDecisionScore(BattleAiDecision decision) =>
        decision?.command == null
            ? "none"
            : $"action={decision.action_id},cmd={decision.command.command_type},"
                + $"skill={decision.command.skill_id},{FormatScoreFacts(decision.score_input?.ToTraceDictionary())}";

    private static string FormatScoreFacts(IReadOnlyDictionary<string, object> score)
    {
        if (score == null || score.Count == 0)
            return "score=none";
        return $"kind={ReadScoreFact(score, "action_kind")},"
            + $"intent={ReadScoreFact(score, "action_intent")},"
            + $"hit={ReadScoreFact(score, "estimated_hit_rate_percent")},"
            + $"enemy_damage={ReadScoreFact(score, "estimated_enemy_damage")},"
            + $"ally_damage={ReadScoreFact(score, "estimated_ally_damage")},"
            + $"move_cost={ReadScoreFact(score, "move_cost")},"
            + $"bucket={ReadScoreFact(score, "score_bucket_id")}/"
            + ReadScoreFact(score, "score_bucket_priority");
    }

    private static string ReadScoreFact(
        IReadOnlyDictionary<string, object> score,
        string key
    ) => score != null && score.TryGetValue(key, out object value)
        ? value?.ToString() ?? ""
        : "";

    private static BattleUnitState BuildManualUnit(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord,
        IReadOnlyList<string> skillIds
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = displayName,
            faction_id = factionId,
            control_mode = "manual",
        }.WithCombatResourcesForTest(
            hp: 30,
            ap: 2,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        SeedBaseAttributesAndArmorClass(unit, 30, 8, 6);
        unit.attribute_snapshot.SetValue("action_points", 2);
        foreach (string rawSkillId in skillIds)
        {
            StringName skillId = rawSkillId;
            unit.AddKnownActiveSkill(skillId);
            unit.SetKnownSkillLevelTyped(
                skillId,
                skillId.ToString().StartsWith("mage_", StringComparison.Ordinal) ? 3 : 1
            );
        }
        return unit;
    }

    private static void EquipThreateningRangedWeapon(BattleUnitState unit)
    {
        unit?.UnlockCombatResource(
            CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina)
        );
        unit?.SetCurrentStamina(80);
        unit?.attribute_snapshot.SetValue("stamina_max", 80);
        unit?.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "taunt_test_bow",
                weapon_profile_type_id = "longbow",
                weapon_range_type = "ranged",
                weapon_family = "bow",
                weapon_current_grip = "two_handed",
                weapon_attack_range = 2,
                weapon_one_handed_dice = new WeaponDice(),
                weapon_two_handed_dice = new WeaponDice
                {
                    dice_count = 2,
                    dice_sides = 8,
                    flat_bonus = 2,
                },
                weapon_is_versatile = false,
                weapon_uses_two_hands = true,
                weapon_physical_damage_tag = "physical_pierce",
            }
        );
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
        {
            state.enemy_unit_ids.Add(unit.unit_id);
        }
        else
        {
            state.ally_unit_ids.Add(unit.unit_id);
        }
        _test.True(
            runtime._grid_service.PlaceUnit(state, unit, unit.GetAnchorCoord(), true),
            $"测试单位 {unit.unit_id} 应能放入测试战场。"
        );
    }

    private static void SeedBaseAttributesAndArmorClass(
        BattleUnitState unit,
        int hpMax,
        int staminaMax,
        int attackBonus
    )
    {
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
        {
            if (!unit.attribute_snapshot.HasValue(attributeId))
            {
                unit.attribute_snapshot.SetValue(attributeId, 10);
            }
        }
        unit.attribute_snapshot.SetValue("hp_max", hpMax);
        unit.attribute_snapshot.SetValue("stamina_max", staminaMax);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), attackBonus);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 10);
    }

    private sealed class BattleRuntimeScope : IDisposable
    {
        private readonly GameSession _gameSession;

        internal BattleRuntimeScope(BattleRuntimeModule runtime, GameSession gameSession)
        {
            Runtime = runtime;
            _gameSession = gameSession;
        }

        internal BattleRuntimeModule Runtime { get; }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?._state);
            _gameSession?.Dispose();
        }
    }
}
