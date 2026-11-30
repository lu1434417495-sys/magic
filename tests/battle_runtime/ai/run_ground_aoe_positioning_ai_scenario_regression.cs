using System;
using System.Collections.Generic;
using Godot;

public partial class run_ground_aoe_positioning_ai_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName FireballSkillId = "mage_fireball";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestAiMovesToAllySafeTwoTargetFireballSetup();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Ground AOE positioning AI scenario regression"));
    }

    private void TestAiMovesToAllySafeTwoTargetFireballSetup()
    {
        using RuntimeScope scope = BuildRuntime();
        BattleRuntimeModule runtime = scope.Runtime;
        MoveToRangeActionDefinition moveAction = BuildAoeMoveAction();
        EnemyAiBrainDefinition brain = BuildBrain(moveAction);
        runtime.ReplaceEnemyAiBrainsTyped(
            new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain }
        );

        BattleState state = BuildFlatState(new Vector2I(10, 7));
        BattleUnitState caster = BuildCaster(brain, new Vector2I(1, 3));
        BattleUnitState enemyNorth = BuildUnit(
            "aoe_enemy_north",
            "player",
            new Vector2I(7, 2),
            controlMode: "manual"
        );
        BattleUnitState enemySouth = BuildUnit(
            "aoe_enemy_south",
            "player",
            new Vector2I(7, 4),
            controlMode: "manual"
        );
        BattleUnitState alliedScreen = BuildUnit(
            "aoe_allied_screen",
            "hostile",
            new Vector2I(6, 2),
            controlMode: "ai"
        );
        AddUnit(runtime, state, caster, hostile: true);
        AddUnit(runtime, state, alliedScreen, hostile: true);
        AddUnit(runtime, state, enemyNorth, hostile: false);
        AddUnit(runtime, state, enemySouth, hostile: false);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = caster.unit_id;
        runtime.SetupStateForTests(state);

        BattleCommand tacticallyPoorButLegal = new()
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = caster.unit_id,
            target_coord = new Vector2I(1, 2),
        };
        BattlePreview poorPreview = runtime.PreviewCommand(tacticallyPoorButLegal);
        try
        {
            _test.True(
                poorPreview?.allowed == true,
                "The northward control placement should be canonically legal; AI must reject it for AOE topology, not movement legality."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(poorPreview);
            BattleTestFixture.DisposeBattleCommand(tacticallyPoorButLegal);
        }

        Vector2I coordBefore = caster.GetAnchorCoord();
        int movePointsBefore = caster.GetCurrentMovePoints();
        int apBefore = caster.GetCurrentAp();
        int nonceBefore = state.attack_roll_nonce;
        BattleAiContext context = BuildAiContext(runtime, caster);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecision decision = runtime._ai_service
            .ChooseCommand(context, captureTrace: true)
            ?.Decision;
        try
        {
            _test.Eq(
                decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Move,
                "The production AI decision should select movement for the authored ground-AOE setup action."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(2, 3),
                "AI should move east to unlock the only ally-safe center covering both enemies."
            );
            _test.True(
                decision?.command?.target_coord != new Vector2I(1, 2),
                "AI should reject the legal northward placement whose two-target fireball center also covers its ally."
            );

            BattleAiScoreRuntimeMetadata metadata = decision?.score_input?.runtime_action_metadata;
            _test.True(metadata?.aoe_setup_bonus > 0, "The chosen move should carry a positive AOE setup bonus.");
            _test.Eq(metadata?.aoe_setup_skill_id ?? new StringName(""), FireballSkillId,
                "AOE setup scoring should be attributed to the authored fireball skill.");
            _test.Eq(metadata?.aoe_setup_kind ?? new StringName(""), new StringName("ground_aoe"),
                "The candidate should use the real ground-AOE setup lane.");
            _test.Eq(metadata?.aoe_setup_enemy_hit_count ?? 0, 2,
                "The selected future cast center should cover both hostile units.");
            _test.Eq(metadata?.aoe_setup_ally_hit_count ?? -1, 0,
                "The selected future cast center should avoid the allied screen.");
            _test.Eq(metadata?.aoe_setup_center ?? new Vector2I(-1, -1), new Vector2I(7, 3),
                "The selected cross center should be the ally-safe midpoint between the enemies.");
            _test.Eq(metadata?.aoe_setup_move_target ?? new Vector2I(-1, -1), new Vector2I(2, 3),
                "AOE metadata should separately retain the executable first step that immediately unlocks the safe cast center.");
            _test.False(metadata?.aoe_setup_future_discounted ?? true,
                "The chosen bonus should come from the immediate move target, not the route's discounted future anchor.");
            _test.Eq(metadata?.aoe_setup_area_pattern ?? new StringName(""), new StringName("cross"),
                "Level-7 fireball setup should use its production cross geometry.");
            _test.Eq(metadata?.aoe_setup_area_value ?? 0, 2,
                "Level-7 fireball setup should use its production radius-two override.");

            _test.Eq(caster.GetAnchorCoord(), coordBefore, "AI evaluation must not move the authoritative caster.");
            _test.Eq(caster.GetCurrentMovePoints(), movePointsBefore,
                "AI evaluation must not consume authoritative movement points.");
            _test.Eq(caster.GetCurrentAp(), apBefore, "AI evaluation must not consume authoritative AP.");
            _test.Eq(state.attack_roll_nonce, nonceBefore, "AI evaluation must not advance authoritative RNG.");
            BattleAiContext afterContext = BuildAiContext(runtime, caster);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    $"Ground-AOE decision evaluation must preserve authoritative state: "
                        + string.Join(" | ", before.CompareCurrentState(afterContext))
                );
            }
            finally
            {
                afterContext.ClearRuntimeBindings();
                runtime._runtime_services.ClearRuntimeBindings();
            }

            if (decision?.command == null)
                return;
            BattlePreview selectedPreview = runtime.PreviewCommand(decision.command);
            try
            {
                _test.True(
                    selectedPreview?.allowed == true,
                    $"The detached AI move should pass canonical re-preview: "
                        + string.Join(" | ", selectedPreview?.LogLinesTyped ?? Array.Empty<string>())
                );
                _test.Eq(selectedPreview?.resolved_anchor_coord ?? new Vector2I(-1, -1), new Vector2I(2, 3),
                    "Canonical preview should resolve the selected AOE setup endpoint unchanged.");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(selectedPreview);
            }

            BattleAiDecisionCommitter.Commit(caster, decision);
            using BattleEventBatch batch = runtime.IssueCommand(decision.command);
            _test.True(batch != null, "The selected AI move should enter real command execution.");
            _test.Eq(caster.GetAnchorCoord(), new Vector2I(2, 3),
                "Real command execution should move the caster to the scored AOE setup position.");
            _test.Eq(caster.GetCurrentMovePoints(), movePointsBefore - 1,
                "Real command execution should consume the canonical one movement point.");
            if (metadata?.aoe_setup_anchor is Vector2I routeDestination)
            {
                BattleGridService grid = runtime._grid_service;
                _test.True(
                    grid.CanUnitStepBetweenAnchors(state, caster, caster.GetAnchorCoord(), routeDestination),
                    "AOE metadata should retain a legal route destination beyond the executed first step."
                );
                int enemyDistance = Math.Min(
                    grid.GetDistance(routeDestination, enemyNorth.GetAnchorCoord()),
                    grid.GetDistance(routeDestination, enemySouth.GetAnchorCoord())
                );
                _test.True(
                    enemyDistance >= moveAction.DesiredMinDistance && enemyDistance <= moveAction.DesiredMaxDistance,
                    "The retained route destination should satisfy the authored enemy distance band."
                );
            }
            else
            {
                _test.Fail("AOE metadata must include the route destination.");
            }
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context?.ClearRuntimeBindings();
            runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private static MoveToRangeActionDefinition BuildAoeMoveAction() => new(
        actionId: "fireball_cluster_setup",
        scoreBucketId: "positioning",
        actionIntent: BattleAiActionIntent.Positioning,
        aiEvaluationMode: "candidate_request",
        targetSelector: "nearest_enemy",
        desiredMinDistance: 1,
        desiredMaxDistance: 5,
        rangeSkillIds: new StringName[] { FireballSkillId },
        screeningMode: "none",
        enableAoeSetupPositioning: true,
        aoeSetupMinTargetCount: 2,
        aoeSetupTargetCountWeight: 140,
        aoeSetupImprovementWeight: 220,
        aoeSetupFriendlyFirePenalty: 1000,
        screeningMinHpBasisPoints: 4000,
        screeningAllyMinAttackRange: 4,
        screeningEnemyMaxContactRange: 2,
        screeningThreatDistanceBuffer: 2,
        screeningPathBonus: 45
    );

    private static EnemyAiBrainDefinition BuildBrain(MoveToRangeActionDefinition moveAction)
    {
        var state = new EnemyAiStateDefinition(
            "engage",
            new EnemyAiActionDefinition[] { moveAction },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            "ground_aoe_positioning_brain",
            state.StateId,
            BattleAiScoreProfileDefinition.Default,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
    }

    private static RuntimeScope BuildRuntime()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        var runtime = new BattleRuntimeModule();
        runtime.setup(
            null,
            session.GetSkillDefinitionsTyped(),
            session.GetEnemyTemplateDefinitions(),
            session.GetEnemyAiBrainDefinitions(),
            null
        );
        return new RuntimeScope(runtime, session);
    }

    private static BattleState BuildFlatState(Vector2I mapSize)
    {
        var state = new BattleState
        {
            battle_id = "ground_aoe_positioning_ai_scenario",
            map_size = mapSize,
            timeline = new BattleTimelineState(),
        };
        for (int y = 0; y < mapSize.Y; y++)
        for (int x = 0; x < mapSize.X; x++)
        {
            var cell = new BattleCellState
            {
                coord = new Vector2I(x, y),
                base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.Land),
                base_height = 4,
            };
            cell.RecalculateRuntimeValues();
            state.SetCell(cell.coord, cell);
        }
        state.RebuildCellColumns();
        return state;
    }

    private static BattleUnitState BuildCaster(EnemyAiBrainDefinition brain, Vector2I coord)
    {
        BattleUnitState unit = BuildUnit("aoe_caster", "hostile", coord, "ai");
        unit.ai_brain_id = brain.BrainId;
        unit.ai_state_id = brain.DefaultStateId;
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 200);
        unit.SetCurrentMp(200);
        unit.AddKnownActiveSkill(FireballSkillId);
        unit.SetKnownSkillLevelTyped(FireballSkillId, 7);
        return unit;
    }

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        string controlMode
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
            control_mode = controlMode,
        }.WithCombatResourcesForTest(
            hp: 60,
            mp: 0,
            stamina: 30,
            ap: 2,
            movePoints: 1,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 12);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 60);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), 30);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 10);
        return unit;
    }

    private void AddUnit(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        bool hostile
    )
    {
        state.SetUnit(unit);
        if (hostile)
            state.enemy_unit_ids.Add(unit.unit_id);
        else
            state.ally_unit_ids.Add(unit.unit_id);
        _test.True(
            runtime.GetGridService().PlaceUnit(state, unit, unit.GetAnchorCoord(), true),
            $"Fixture unit {unit.unit_id} should be placeable."
        );
    }

    private static BattleAiContext BuildAiContext(BattleRuntimeModule runtime, BattleUnitState actor)
    {
        runtime._ensure_ai_action_plan_for_unit(actor);
        runtime.TryGetAiActionPlanForUnit(actor.unit_id, out BattleAiRuntimeActionPlan plan);
        var context = new BattleAiContext
        {
            state = runtime._state,
            unit_state = actor,
            grid_service = runtime.GetGridService(),
            runtime_action_plan = plan,
        };
        context.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
        runtime._bind_ai_helper_services_for_decision(actor, context);
        return context;
    }

    private sealed class RuntimeScope : IDisposable
    {
        private readonly GameSession _session;

        internal RuntimeScope(BattleRuntimeModule runtime, GameSession session)
        {
            Runtime = runtime;
            _session = session;
        }

        internal BattleRuntimeModule Runtime { get; }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?._state);
            _session?.Dispose();
        }
    }
}
