using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_ai_phase0_safety_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestScreeningEvaluationNeverMutatesLiveOccupancy();
            TestRuntimeAdvancePassesAuthoritativeGuardForConcealedDecision();
            TestAiDefensiveFacingIgnoresConcealedEnemies();
            TestScoreServiceHostileProjectionIgnoresConcealedEnemies();
            TestSpatialMovementQueryIgnoresConcealedEnemyOccupancy();
            TestThreatProfileCacheIsolatesDefenderResistances();
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure($"Battle AI Phase 0 safety regression crashed: {exception}");
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Battle AI Phase 0 safety regression"));
    }

    private void TestScreeningEvaluationNeverMutatesLiveOccupancy()
    {
        using var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        var runtime = new BattleRuntimeModule();
        BattleState state = null;
        BattleAiContext context = null;
        BattleAiDecision decision = null;
        try
        {
            runtime.setup(
                null,
                gameSession.GetSkillDefinitionsTyped(),
                gameSession.GetEnemyTemplateDefinitions(),
                gameSession.GetEnemyAiBrainDefinitions(),
                null
            );
            BattleTestFixture.ConfigureHitResolverForTests(runtime, new FixedHitResolver(10));
            var damageResolver = new FixedSuccessOneDamageResolver();
            damageResolver.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
            BattleTestFixture.ConfigureDamageResolverForTests(runtime, damageResolver);
            runtime._ai_service.MutationGuardMode = BattleAiMutationGuardMode.FullSnapshotDiagnostic;

            state = BattleTestFixture.BuildFlatState("phase0_screening_ro", new Vector2I(7, 8));
            Vector2I actorOrigin = new(1, 4);
            BattleUnitState wolf = BuildScreeningUnit(
                "phase0_screening_wolf",
                "hostile",
                actorOrigin,
                "melee_aggressor",
                "engage",
                new[] { "charge", "basic_attack" },
                hp: 28,
                movePoints: 2
            );
            BattleUnitState archer = BuildScreeningUnit(
                "phase0_screening_archer",
                "hostile",
                new Vector2I(3, 6),
                "ranged_archer",
                "pressure",
                new[] { "archer_aimed_shot" },
                hp: 28,
                movePoints: 2
            );
            ApplyBowWeapon(archer, 6);
            BattleUnitState player = BattleTestFixture.BuildUnit(
                "phase0_screening_threat",
                "player",
                new Vector2I(3, 3),
                currentAp: 2,
                currentHp: 30
            );
            player.ControlModeKind = BattleUnitControlMode.Manual;
            player.SetCurrentMovePoints(4);
            SeedBaseAttributes(player, 30, 8, 6);
            player.AddKnownActiveSkill("basic_attack");
            player.SetKnownSkillLevelTyped("basic_attack", 1);

            BattleTestFixture.InstallUnits(state, new[] { player }, new[] { wolf, archer });
            runtime.SetupStateForTests(state);
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = wolf.unit_id;

            context = runtime._prepare_ai_context_for_decision(wolf);
            runtime._bind_ai_helper_services_for_decision(wolf, context);

            long revisionBefore = state.MovementGeometryRevision;
            var guard = new BattleAiMutationGuard();
            _test.True(
                guard.Capture(context, state),
                "production-prepared AI context 应能从 authoritative state 捕获完整变异守卫快照。"
            );

            int moveCostProbeCount = 0;
            bool sawTransientOccupancyMutation = false;
            var watchedEmptyCoords = new[] { new Vector2I(3, 4), new Vector2I(2, 4), new Vector2I(2, 3) };
            Func<BattleUnitState, Vector2I, Vector2I, int> originalEdgeCost = context.move_edge_cost_callback;
            Func<BattleUnitState, Vector2I, int> originalMoveCost = context.move_cost_callback;
            context.move_edge_cost_callback = (unit, fromCoord, toCoord) =>
            {
                moveCostProbeCount++;
                if (state.GetCell(actorOrigin)?.occupant_unit_id != wolf.unit_id)
                {
                    sawTransientOccupancyMutation = true;
                }
                foreach (Vector2I emptyCoord in watchedEmptyCoords)
                {
                    if (state.GetCell(emptyCoord)?.occupant_unit_id != "")
                    {
                        sawTransientOccupancyMutation = true;
                    }
                }
                if (originalEdgeCost != null)
                {
                    return originalEdgeCost(unit, fromCoord, toCoord);
                }
                return originalMoveCost != null ? originalMoveCost(unit, toCoord) : 1;
            };

            MoveToRangeActionDefinition action = new(
                "phase0_screening_probe",
                "",
                "positioning",
                "inline_decide",
                "nearest_enemy",
                1,
                1,
                Array.Empty<StringName>(),
                BattleAiMoveToRangeActionEvaluator.ToStringName(
                    BattleAiMoveToRangeActionEvaluator.MoveToRangeScreeningMode.RangedAlly
                ),
                true,
                2,
                140,
                220,
                1000,
                4000,
                4,
                2,
                2,
                45
            );
            decision = new BattleAiMoveToRangeActionEvaluator().Evaluate(action, context);

            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(3, 4),
                "纯只读掩护评估应完整保留原掩护选格语义。"
            );
            _test.True(moveCostProbeCount > 0, "测试应确实触发掩护寻路代价回调以观测中途状态。");
            _test.False(
                sawTransientOccupancyMutation,
                "掩护评估期间不得对活体 BattleState 执行任何瞬时就地占位改写。"
            );
            _test.Eq(
                state.GetCell(actorOrigin)?.occupant_unit_id ?? new StringName(""),
                wolf.unit_id,
                "掩护评估后单位原占位格必须保持不变。"
            );
            _test.Eq(
                state.MovementGeometryRevision,
                revisionBefore,
                "掩护评估不得修改活体 MovementGeometryRevision。"
            );
            List<string> violations = guard.ValidateTyped(context);
            _test.Eq(
                violations.Count,
                0,
                $"掩护评估必须 0 差异通过 BattleAiMutationGuard: {string.Join(" | ", violations)}"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context?.ClearRuntimeBindings();
            runtime._runtime_services.ClearRuntimeBindings();
            BattleTestFixture.DisposeBattleFixture(runtime, state);
        }
    }

    private void TestRuntimeAdvancePassesAuthoritativeGuardForConcealedDecision()
    {
        using var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        var runtime = new BattleRuntimeModule();
        BattleState state = null;
        try
        {
            runtime.setup(
                null,
                gameSession.GetSkillDefinitionsTyped(),
                gameSession.GetEnemyTemplateDefinitions(),
                gameSession.GetEnemyAiBrainDefinitions(),
                null
            );
            BattleTestFixture.ConfigureHitResolverForTests(runtime, new FixedHitResolver(10));
            var damageResolver = new FixedSuccessOneDamageResolver();
            damageResolver.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
            BattleTestFixture.ConfigureDamageResolverForTests(runtime, damageResolver);
            runtime._ai_service.MutationGuardMode = BattleAiMutationGuardMode.FullSnapshotDiagnostic;

            state = BattleTestFixture.BuildFlatState(
                "phase0_runtime_guard_concealed",
                new Vector2I(7, 4)
            );
            BattleUnitState actor = BuildScreeningUnit(
                "phase0_runtime_guard_actor",
                "hostile",
                new Vector2I(1, 1),
                "melee_aggressor",
                "engage",
                new[] { "charge", "basic_attack" },
                hp: 28,
                movePoints: 2
            );
            BattleUnitState hiddenEnemy = BattleTestFixture.BuildUnit(
                "phase0_runtime_guard_hidden",
                "player",
                new Vector2I(4, 1),
                currentAp: 2,
                currentHp: 30
            );
            hiddenEnemy.ControlModeKind = BattleUnitControlMode.Manual;
            BattleTestFixture.InstallUnits(state, new[] { hiddenEnemy }, new[] { actor });
            runtime.SetupStateForTests(state);
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = actor.unit_id;

            var concealment = new BattleConcealmentService(
                state,
                runtime.GetGridService(),
                () => 20
            );
            concealment.GrantInvisibility(hiddenEnemy, "phase0_runtime_guard_veil", 120);
            _test.False(
                BattleObservationRules.CanTarget(
                    state,
                    runtime.GetGridService(),
                    actor,
                    hiddenEnemy
                ),
                "runtime guard fixture 应确保唯一敌人对 AI actor 不可观测。"
            );

            using BattleEventBatch batch = runtime.advance(0);

            _test.True(
                batch != null,
                "FullSnapshotDiagnostic runtime.advance 应完成 concealed read-only AI decision。"
            );
            _test.True(
                actor.ai_blackboard.turn_decision_count == 1,
                "runtime.advance 应通过 explicit authoritative guard handoff 提交一次 AI decision。"
            );
            _test.Eq(
                state.GetUnit(hiddenEnemy.unit_id)?.GetCurrentHp() ?? -1,
                30,
                "concealed read-only runtime decision 不得修改 hidden enemy。"
            );
        }
        finally
        {
            runtime._runtime_services.ClearRuntimeBindings();
            BattleTestFixture.DisposeBattleFixture(runtime, state);
        }
    }

    private void TestAiDefensiveFacingIgnoresConcealedEnemies()
    {
        BattleUnitState aiUnit = BattleTestFixture.BuildUnit("facing_ai", "enemy", new Vector2I(3, 3), 1, 60);
        aiUnit.ControlModeKind = BattleUnitControlMode.Ai;
        aiUnit.SetFacing(BattleFacing.North);

        BattleUnitState hiddenEnemy = BattleTestFixture.BuildUnit("facing_hidden", "player", new Vector2I(3, 6), 2, 60);
        hiddenEnemy.ControlModeKind = BattleUnitControlMode.Manual;

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "phase0_facing_concealment",
            new Vector2I(8, 8),
            new[] { hiddenEnemy },
            new[] { aiUnit }
        );
        BattleState state = fixture.State;
        BattleGridService grid = fixture.Runtime.GetGridService();
        var concealment = new BattleConcealmentService(state, grid, () => 20);
        concealment.GrantInvisibility(hiddenEnemy, "phase0_veil", 120);

        _test.False(
            BattleObservationRules.CanTarget(state, grid, aiUnit, hiddenEnemy),
            "距 3 格的隐形敌人对 AI 必须不可观测。"
        );
        _test.Eq(
            BattleFacingRules.ChooseDefensiveFacing(state, aiUnit, grid),
            BattleFacing.North,
            "带 gridService 的防御朝向不得转向未观测的隐匿敌人。"
        );

        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = aiUnit.unit_id;
        aiUnit.SetCurrentAp(1);
        BattleCommand waitHiddenCommand = new() { CommandKind = BattleCommandKind.Wait, unit_id = aiUnit.unit_id };
        try
        {
            using var waitBatch = fixture.Runtime.IssueCommand(waitHiddenCommand);
            _test.Eq(
                aiUnit.Facing,
                BattleFacing.North,
                "回合末 AI 自动防御朝向不得泄露并转向未观测的隐匿敌人。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(waitHiddenCommand);
        }

        concealment.DispelInvisibility(hiddenEnemy);
        _test.True(
            BattleObservationRules.CanTarget(state, grid, aiUnit, hiddenEnemy),
            "驱散隐形后敌人应恢复可观测。"
        );
        _test.Eq(
            BattleFacingRules.ChooseDefensiveFacing(state, aiUnit, grid),
            BattleFacing.South,
            "敌人可见后，AI 防御朝向应正常转向威胁所在方向。"
        );

        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = aiUnit.unit_id;
        aiUnit.SetCurrentAp(1);
        BattleCommand waitVisibleCommand = new() { CommandKind = BattleCommandKind.Wait, unit_id = aiUnit.unit_id };
        try
        {
            using var visibleWaitBatch = fixture.Runtime.IssueCommand(waitVisibleCommand);
            _test.Eq(
                aiUnit.Facing,
                BattleFacing.South,
                "敌人可见时，回合末 AI 自动防御朝向应正常面向敌人。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(waitVisibleCommand);
        }
    }

    private void TestScoreServiceHostileProjectionIgnoresConcealedEnemies()
    {
        SkillDefinition fireBolt = BuildSyntheticFireSkill("phase0_concealed_fire_bolt", power: 30, range: 4);
        SkillDefinition swapSkill = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_dimension_swap",
            "phase0_concealment_swap"
        );

        BattleUnitState caster = BattleTestFixture.BuildUnit("proj_caster", "player", new Vector2I(1, 2), 2, 80);
        caster.AddKnownActiveSkill(swapSkill.SkillId);
        caster.SetKnownSkillLevelTyped(swapSkill.SkillId, 0, preserveZero: true);
        caster.UnlockCombatResource("mp");
        caster.attribute_snapshot.SetValue(AttributeService.MP_MAX, 100);
        caster.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        caster.SetCurrentMp(100);
        caster.SetCurrentStamina(100);

        BattleUnitState ally = BattleTestFixture.BuildUnit("proj_ally", "player", new Vector2I(4, 2), 2, 80);
        BattleUnitState hiddenEnemy = BattleTestFixture.BuildUnit("proj_hidden_enemy", "enemy", new Vector2I(6, 2), 2, 80);
        hiddenEnemy.AddKnownActiveSkill(fireBolt.SkillId);

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "phase0_projection_concealment",
            new Vector2I(9, 5),
            new[] { caster, ally },
            new[] { hiddenEnemy }
        );
        var skills = new Dictionary<StringName, SkillDefinition>
        {
            [fireBolt.SkillId] = fireBolt,
            [swapSkill.SkillId] = swapSkill,
        };
        fixture.Runtime.setup(null, skills);
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = caster.unit_id;

        BattleGridService grid = fixture.Runtime.GetGridService();
        var concealment = new BattleConcealmentService(fixture.State, grid, () => 20);
        concealment.GrantInvisibility(hiddenEnemy, "phase0_proj_veil", 120);
        _test.False(
            BattleObservationRules.CanTarget(fixture.State, grid, caster, hiddenEnemy),
            "隐形施法敌人对施法者必须不可观测。"
        );
        _test.False(
            BattleObservationRules.CanTarget(fixture.State, grid, ally, hiddenEnemy),
            "距 2 格的隐形施法敌人对友军同样不可观测。"
        );

        var allyContext = new BattleAiContext
        {
            state = fixture.State,
            unit_state = ally,
            grid_service = grid,
        };
        allyContext.SetSkillDefinitions(skills);

        var casterContext = new BattleAiContext
        {
            state = fixture.State,
            unit_state = caster,
            grid_service = grid,
        };
        casterContext.SetSkillDefinitions(skills);

        using var damageResolver = new BattleDamageResolver();
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(damageResolver);
        scoreService.BeginDecisionScope(fixture.State, caster);
        try
        {
            BattleCommand waitCommand = new() { CommandKind = BattleCommandKind.Wait, unit_id = ally.unit_id };
            BattlePreview waitPreview = new() { allowed = true };
            BattleCommand swapCommand = new()
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = caster.unit_id,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(swapSkill.SkillId),
                skill_id = swapSkill.SkillId,
                target_unit_id = ally.unit_id,
                target_coord = ally.GetAnchorCoord(),
            };
            BattlePreview swapPreview = fixture.Runtime.PreviewCommand(swapCommand);
            try
            {
                BattleAiScoreInput survivalScore = scoreService.BuildActionScoreInput(
                    allyContext,
                    "move_to_range",
                    "survival_probe",
                    "archer_survival",
                    waitCommand,
                    waitPreview,
                    new Dictionary<string, object> { ["action_intent"] = "survival" }
                );
                _test.Eq(
                    survivalScore.pre_action_threat_count,
                    0,
                    "BattleAiScoreService 生存威胁投影不得计入未观测的隐匿敌人。"
                );
                _test.Eq(
                    survivalScore.pre_action_threat_expected_damage,
                    0,
                    "未观测隐匿敌人不得向当前威胁伤害贡献数值。"
                );

                _test.True(swapPreview?.allowed == true, "友军换位预览应允许执行。");
                BattleAiScoreInput swapScore = scoreService.BuildSkillScoreInput(
                    casterContext,
                    swapSkill,
                    swapCommand,
                    swapPreview,
                    swapSkill.CombatProfile.EffectDefinitions
                );
                _test.Eq(
                    swapScore.position_swap_utility_score,
                    0,
                    "PositionSwap 威胁评估不得计入未观测的隐匿敌人。"
                );
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(swapPreview);
                BattleTestFixture.DisposeBattleCommand(swapCommand);
                BattleTestFixture.DisposeBattlePreview(waitPreview);
                BattleTestFixture.DisposeBattleCommand(waitCommand);
            }
        }
        finally
        {
            scoreService.EndDecisionScope();
            allyContext.ClearRuntimeBindings();
            casterContext.ClearRuntimeBindings();
        }
    }

    private void TestSpatialMovementQueryIgnoresConcealedEnemyOccupancy()
    {
        using var grid = new BattleGridService();
        BattleState state = BattleTestFixture.BuildFlatState("phase0_spatial_concealment", new Vector2I(7, 3));
        try
        {
            BattleUnitState phaseActor = BattleTestFixture.BuildUnit("spatial_actor", "player", new Vector2I(1, 1), 2, 100);
            phaseActor.SetCurrentMovePoints(6);
            BattleUnitState hiddenEnemy = BattleTestFixture.BuildUnit("spatial_hidden", "enemy", new Vector2I(3, 1), 2, 100);
            BattleTestFixture.InstallUnits(state, new[] { phaseActor }, new[] { hiddenEnemy });

            var phaseProfile = new EquipmentSpatialProfileDefinition
            {
                Kind = EquipmentSpatialProfileKind.Phase,
                ProfileId = "phase0_spatial_phase",
                GroupId = "phase0_spatial_phase",
                DurationTu = 60,
                CooldownTu = 120,
            };
            phaseActor.EquipmentSpatialState.Sources = new[]
            {
                new BattleEquipmentSpatialSource(
                    "phase0_spatial_phase",
                    "phase0_spatial_phase",
                    "phase0_binding",
                    phaseProfile,
                    "phase0_instance"
                ),
            };
            var teleportFact = new BattleSuccessfulTeleportFact(
                1,
                phaseActor.unit_id,
                BattleTeleportReason.SelfVoluntary,
                new Vector2I(0, 1),
                new Vector2I(1, 1),
                new Vector2I(1, 1),
                true,
                true,
                true
            );
            BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, teleportFact, null);
            _test.True(
                BattleEquipmentSpatialRules.IsPhaseActive(phaseActor, BattleObservationRules.Now(state)),
                "相位测试夹具应处于相位移动激活状态。"
            );

            var concealment = new BattleConcealmentService(state, grid, () => 20);
            concealment.GrantInvisibility(hiddenEnemy, "phase0_spatial_veil", 120);
            _test.False(
                BattleObservationRules.CanTarget(state, grid, phaseActor, hiddenEnemy),
                "距 2 格的隐形敌人对相位单位必须不可观测。"
            );

            using var movementQuery = new BattleMovementQueryService();
            movementQuery.Setup(1, state, grid, (_, _, _) => 1);
            Vector2I concealedCell = new(3, 1);

            MovementReachabilityResult reachable = movementQuery.CollectReachableAnchors(
                phaseActor.unit_id,
                phaseActor.GetAnchorCoord(),
                6
            );
            _test.True(reachable.Ok, "相位可达格查询应成功返回。");
            _test.True(
                reachable.Coords.Contains(concealedCell),
                "相位可达格查询不得因未观测隐匿敌人占位而排除该格，防止泄露隐匿位置。"
            );

            MovementReachabilityResult pathToConcealed = movementQuery.resolve_current_turn_path_target(
                phaseActor.unit_id,
                phaseActor.GetAnchorCoord(),
                concealedCell,
                6
            );
            _test.True(
                pathToConcealed.Ok && pathToConcealed.TargetCoord == concealedCell,
                "相位路径规划到未观测隐匿敌人所在格不得提前失败泄露占位。"
            );
            _test.Eq(
                state.GetCell(concealedCell)?.occupant_unit_id ?? new StringName(""),
                hiddenEnemy.unit_id,
                "相位查询脱敏不得修改活体 BattleState 的真实占位。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private void TestThreatProfileCacheIsolatesDefenderResistances()
    {
        TestPositionSwapThreatProfileDefenderIsolation();
        TestCoverInterceptionThreatProfileDefenderIsolation();
        TestBattleResourceProtectionThreatProfileDefenderIsolation();
    }

    private void TestPositionSwapThreatProfileDefenderIsolation()
    {
        SkillDefinition fireNuke = BuildSyntheticFireSkill("phase0_swap_fire_nuke", power: 40, range: 5);
        SkillDefinition swapSkill = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_dimension_swap",
            "phase0_swap_defender_isolation"
        );

        BattleUnitState immuneCaster = BattleTestFixture.BuildUnit("swap_immune_caster", "player", new Vector2I(1, 1), 2, 100);
        immuneCaster.SetDamageResistanceTyped("fire", "immune");
        immuneCaster.AddKnownActiveSkill(swapSkill.SkillId);
        immuneCaster.SetKnownSkillLevelTyped(swapSkill.SkillId, 0, preserveZero: true);
        immuneCaster.UnlockCombatResource("mp");
        immuneCaster.attribute_snapshot.SetValue(AttributeService.MP_MAX, 100);
        immuneCaster.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        immuneCaster.SetCurrentMp(100);
        immuneCaster.SetCurrentStamina(100);

        BattleUnitState vulnerableAlly = BattleTestFixture.BuildUnit("swap_vulnerable_ally", "player", new Vector2I(4, 1), 2, 100);
        BattleUnitState immuneAlly = BattleTestFixture.BuildUnit("swap_immune_ally", "player", new Vector2I(3, 2), 2, 100);
        immuneAlly.SetDamageResistanceTyped("fire", "immune");

        BattleUnitState fireThreat = BattleTestFixture.BuildUnit("swap_fire_threat", "enemy", new Vector2I(7, 1), 2, 100);
        fireThreat.AddKnownActiveSkill(fireNuke.SkillId);

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "phase0_swap_threat_isolation",
            new Vector2I(10, 5),
            new[] { immuneCaster, vulnerableAlly, immuneAlly },
            new[] { fireThreat }
        );
        var skills = new Dictionary<StringName, SkillDefinition>
        {
            [fireNuke.SkillId] = fireNuke,
            [swapSkill.SkillId] = swapSkill,
        };
        fixture.Runtime.setup(null, skills);
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = immuneCaster.unit_id;

        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = immuneCaster,
            grid_service = fixture.Runtime.GetGridService(),
        };
        context.SetSkillDefinitions(skills);

        using var damageResolver = new BattleDamageResolver();
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(damageResolver);
        scoreService.BeginDecisionScope(fixture.State, immuneCaster);
        try
        {
            // Warm _threatProfileCache using fire-immune caster first.
            WarmActorThreatCache(scoreService, context, immuneCaster);

            BattleAiScoreInput vulnerableSwapScore = ScoreSwapCommand(
                fixture,
                scoreService,
                context,
                swapSkill,
                immuneCaster,
                vulnerableAlly
            );
            BattleAiScoreInput immuneSwapScore = ScoreSwapCommand(
                fixture,
                scoreService,
                context,
                swapSkill,
                immuneCaster,
                immuneAlly
            );
            _test.True(
                vulnerableSwapScore.position_swap_utility_score > immuneSwapScore.position_swap_utility_score * 5,
                $"PositionSwap 必须按目标友军自身抗性评估威胁，不得串用火免施法者缓存。vulnerable={vulnerableSwapScore.position_swap_utility_score}, immune={immuneSwapScore.position_swap_utility_score}"
            );
        }
        finally
        {
            scoreService.EndDecisionScope();
            context.ClearRuntimeBindings();
        }
    }

    private void TestCoverInterceptionThreatProfileDefenderIsolation()
    {
        SkillDefinition fireNuke = BuildSyntheticFireSkill("phase0_cover_fire_nuke", power: 40, range: 6);
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        wearer.SetDamageResistanceTyped("fire", "immune");

        BattleUnitState vulnerableAlly = IronBulwarkBattleFixture.Unit("cover_vulnerable_ally", "player", new Vector2I(4, 3), 180);
        BattleUnitState immuneAlly = IronBulwarkBattleFixture.Unit("cover_immune_ally", "player", new Vector2I(3, 4), 180);
        immuneAlly.SetDamageResistanceTyped("fire", "immune");

        BattleUnitState fireEnemy = IronBulwarkBattleFixture.Unit("cover_fire_enemy", "enemy", new Vector2I(6, 3), 240);
        fireEnemy.AddKnownActiveSkill(fireNuke.SkillId);
        fireEnemy.ApplyWeaponProjectionTyped(new WeaponProjection());

        fixture.Start(new[] { wearer, vulnerableAlly, immuneAlly }, new[] { fireEnemy });
        fixture.Reconcile();

        StringName coverSkillId = "equipment_iron_bulwark_cover";
        SkillDefinition coverSkill = fixture.Snapshot.Skills[coverSkillId];
        var mergedSkills = new Dictionary<StringName, SkillDefinition>(fixture.Snapshot.Skills)
        {
            [fireNuke.SkillId] = fireNuke,
        };

        var context = new BattleAiContext();
        context.ResetForDecision(
            battleState: fixture.State,
            actorUnitState: wearer,
            battleGridService: fixture.Runtime.GetGridService(),
            actionPlan: null,
            skillDefinitions: mergedSkills,
            traceEnabled: false,
            equipmentAbilityBindings: fixture.Snapshot.EquipmentAbilityBindings,
            itemDefinitions: fixture.Snapshot.Items
        );

        using var damageResolver = new BattleDamageResolver();
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(damageResolver);
        scoreService.BeginDecisionScope(fixture.State, wearer);
        try
        {
            // Warm _threatProfileCache using fire-immune protector first.
            WarmActorThreatCache(scoreService, context, wearer);

            BattleCommand coverVulnerableCmd = fixture.Command(coverSkillId, vulnerableAlly);
            BattlePreview coverVulnerablePreview = fixture.Runtime.PreviewCommand(coverVulnerableCmd);
            BattleCommand coverImmuneCmd = fixture.Command(coverSkillId, immuneAlly);
            BattlePreview coverImmunePreview = fixture.Runtime.PreviewCommand(coverImmuneCmd);
            try
            {
                _test.True(coverVulnerablePreview?.allowed == true, "掩护脆弱友军预览应合法。");
                _test.True(coverImmunePreview?.allowed == true, "掩护火免友军预览应合法。");

                BattleAiScoreInput vulnerableScore = scoreService.BuildSkillScoreInput(
                    context,
                    coverSkill,
                    coverVulnerableCmd,
                    coverVulnerablePreview,
                    coverSkill.CombatProfile.EffectDefinitions
                );
                BattleAiScoreInput immuneScore = scoreService.BuildSkillScoreInput(
                    context,
                    coverSkill,
                    coverImmuneCmd,
                    coverImmunePreview,
                    coverSkill.CombatProfile.EffectDefinitions
                );
                _test.True(
                    vulnerableScore.estimated_incoming_attack_damage_relief >= 30,
                    $"CoverInterception 对火弱/无抗友军应评估出真实受击减伤收益，actual={vulnerableScore.estimated_incoming_attack_damage_relief}"
                );
                _test.Eq(
                    immuneScore.estimated_incoming_attack_damage_relief,
                    0,
                    $"CoverInterception 对火免友军应评估出 0 火焰受击减伤收益，actual={immuneScore.estimated_incoming_attack_damage_relief}"
                );
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(coverVulnerablePreview);
                BattleTestFixture.DisposeBattlePreview(coverImmunePreview);
            }
        }
        finally
        {
            scoreService.EndDecisionScope();
            context.ClearRuntimeBindings();
        }
    }

    private void TestBattleResourceProtectionThreatProfileDefenderIsolation()
    {
        SkillDefinition fireNuke = BuildSyntheticFireSkill("phase0_resource_fire_nuke", power: 30, range: 6);
        using var fixture = new RustedGearRuntimeFixture();
        fixture.Source.SetDamageResistanceTyped("fire", "immune");
        fixture.Runtime.GetGridService().MoveUnitForce(fixture.State, fixture.Enemy, new Vector2I(7, 3));
        fixture.Enemy.AddKnownActiveSkill(fireNuke.SkillId);

        BattleUnitState immuneAlly = BattleTestFixture.BuildUnit("rusted_immune_ally", "player", new Vector2I(3, 4), currentHp: 240);
        immuneAlly.attribute_snapshot.SetValue("hp_max", 240);
        immuneAlly.SetDamageResistanceTyped("fire", "immune");
        immuneAlly.EnsureCooldownAnchorTyped(0);
        fixture.State.SetUnit(immuneAlly);
        fixture.State.ally_unit_ids.Add(immuneAlly.unit_id);
        fixture.Runtime.GetGridService().PlaceUnit(fixture.State, immuneAlly, immuneAlly.GetAnchorCoord());

        var mergedSkills = new Dictionary<StringName, SkillDefinition>(fixture.Snapshot.Skills)
        {
            [fireNuke.SkillId] = fireNuke,
        };
        var context = new BattleAiContext();
        context.ResetForDecision(
            battleState: fixture.State,
            actorUnitState: fixture.Source,
            battleGridService: fixture.Runtime.GetGridService(),
            actionPlan: null,
            skillDefinitions: mergedSkills,
            traceEnabled: false,
            equipmentAbilityBindings: fixture.Bindings,
            itemDefinitions: fixture.Snapshot.Items
        );

        using var damageResolver = new BattleDamageResolver();
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(damageResolver);
        scoreService.BeginDecisionScope(fixture.State, fixture.Source);
        try
        {
            // Warm _threatProfileCache using fire-immune caster first.
            WarmActorThreatCache(scoreService, context, fixture.Source);

            BattleCommand guardVulnerableCmd = fixture.Command("pressure_guard", fixture.Ally);
            BattlePreview guardVulnerablePreview = fixture.Runtime.PreviewCommand(guardVulnerableCmd);
            BattleCommand guardImmuneCmd = fixture.Command("pressure_guard", immuneAlly);
            BattlePreview guardImmunePreview = fixture.Runtime.PreviewCommand(guardImmuneCmd);
            try
            {
                _test.True(guardVulnerablePreview?.allowed == true, "对脆弱友军施放蒸汽护板预览应合法。");
                _test.True(guardImmunePreview?.allowed == true, "对火免友军施放蒸汽护板预览应合法。");
                SkillDefinition guardSkill = fixture.Snapshot.Skills[guardVulnerableCmd.skill_id];

                BattleAiScoreInput vulnerableScore = scoreService.BuildSkillScoreInput(
                    context,
                    guardSkill,
                    guardVulnerableCmd,
                    guardVulnerablePreview,
                    guardSkill.CombatProfile.EffectDefinitions
                );
                BattleAiScoreInput immuneScore = scoreService.BuildSkillScoreInput(
                    context,
                    guardSkill,
                    guardImmuneCmd,
                    guardImmunePreview,
                    guardSkill.CombatProfile.EffectDefinitions
                );
                _test.True(
                    vulnerableScore.estimated_temporary_hp_granted > 0,
                    $"BattleResources 保护预算必须按受保护友军抗性评估，不得串用火免施法者缓存。actual={vulnerableScore.estimated_temporary_hp_granted}"
                );
                _test.Eq(
                    immuneScore.estimated_temporary_hp_granted,
                    0,
                    $"对免疫该威胁的友军，BattleResources 保护预算应为 0。actual={immuneScore.estimated_temporary_hp_granted}"
                );
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(guardVulnerablePreview);
                BattleTestFixture.DisposeBattlePreview(guardImmunePreview);
            }
        }
        finally
        {
            scoreService.EndDecisionScope();
            context.ClearRuntimeBindings();
        }
    }

    private static void WarmActorThreatCache(
        BattleAiScoreService scoreService,
        BattleAiContext context,
        BattleUnitState actor
    )
    {
        BattleCommand waitCommand = new() { CommandKind = BattleCommandKind.Wait, unit_id = actor.unit_id };
        BattlePreview waitPreview = new() { allowed = true };
        try
        {
            scoreService.BuildActionScoreInput(
                context,
                "move_to_range",
                "warm_actor_threat_cache",
                "archer_survival",
                waitCommand,
                waitPreview,
                new Dictionary<string, object> { ["action_intent"] = "survival" }
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(waitPreview);
            BattleTestFixture.DisposeBattleCommand(waitCommand);
        }
    }

    private BattleAiScoreInput ScoreSwapCommand(
        BattleTestFixture fixture,
        BattleAiScoreService scoreService,
        BattleAiContext context,
        SkillDefinition swapSkill,
        BattleUnitState caster,
        BattleUnitState target
    )
    {
        BattleCommand command = new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(swapSkill.SkillId),
            skill_id = swapSkill.SkillId,
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, $"换位预览应允许目标 {target.unit_id}。");
            return scoreService.BuildSkillScoreInput(
                context,
                swapSkill,
                command,
                preview,
                swapSkill.CombatProfile.EffectDefinitions
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private static SkillDefinition BuildSyntheticFireSkill(StringName skillId, int power, int range)
    {
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            effectTargetTeamFilter: "enemy",
            power: power,
            damageTag: "fire"
        );
        return TestSkillDefinitionProjection.BuildSkill(
            skillId,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                skillId,
                effects: new[] { effect },
                targetMode: "unit",
                targetTeamFilter: "enemy",
                rangeValue: range
            )
        );
    }

    private static BattleUnitState BuildScreeningUnit(
        StringName unitId,
        StringName factionId,
        Vector2I anchorCoord,
        StringName brainId,
        StringName stateId,
        IReadOnlyList<string> skillIds,
        int hp,
        int movePoints
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, factionId, anchorCoord, 2, hp);
        unit.ControlModeKind = BattleUnitControlMode.Ai;
        unit.ai_brain_id = brainId;
        unit.ai_state_id = stateId;
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        unit.SetCurrentMp(120);
        unit.SetCurrentStamina(80);
        unit.SetCurrentMovePoints(movePoints);
        SeedBaseAttributes(unit, Math.Max(hp, 24), 80, 12);
        unit.attribute_snapshot.SetValue("mp_max", 120);
        unit.attribute_snapshot.SetValue("action_points", 2);
        foreach (string skillId in skillIds)
        {
            unit.AddKnownActiveSkill(skillId);
            unit.SetKnownSkillLevelTyped(skillId, 1);
        }
        return unit;
    }

    private static void SeedBaseAttributes(BattleUnitState unit, int hpMax, int staminaMax, int attackBonus)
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

    private static void ApplyBowWeapon(BattleUnitState unit, int attackRange)
    {
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped),
                weapon_item_id = "phase0_test_bow",
                weapon_profile_type_id = "longbow",
                weapon_range_type = "ranged",
                weapon_family = "bow",
                weapon_current_grip = BattleUnitState.ToStringName(BattleWeaponGripKind.TwoHanded),
                weapon_attack_range = attackRange,
                weapon_two_handed_dice = new WeaponDice
                {
                    dice_count = 1,
                    dice_sides = 8,
                    flat_bonus = 0,
                },
                weapon_uses_two_hands = true,
                weapon_physical_damage_tag = "physical_pierce",
            }
        );
    }
}
