using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_multi_unit_reposition_lane_choice_scenario_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName MissileSkillId = "mage_arcane_missile";
    private static readonly StringName RepositionActionId = "arcane_missile_reposition";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RunMirroredLaneScenario(blockTopLane: true);
            RunMirroredLaneScenario(blockTopLane: false);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(
            _test.Finish("Multi-unit reposition lane choice scenario regression")
        );
    }

    private void RunMirroredLaneScenario(bool blockTopLane)
    {
        string label = blockTopLane ? "bottom_lane_open" : "top_lane_open";
        EnemyAiBrainDefinition brain = BuildBrain(label);
        using RuntimeScope scope = RuntimeScope.Create(brain, label);
        BattleRuntimeModule runtime = scope.Runtime;

        BattleUnitState caster = BuildCaster(brain, new Vector2I(1, 3));
        BattleUnitState topTarget = BuildUnit(
            $"{label}_top_target",
            "player",
            new Vector2I(6, 1)
        );
        BattleUnitState middleTarget = BuildUnit(
            $"{label}_middle_target",
            "player",
            new Vector2I(6, 3)
        );
        BattleUnitState bottomTarget = BuildUnit(
            $"{label}_bottom_target",
            "player",
            new Vector2I(6, 5)
        );
        Vector2I blockedFlank = blockTopLane
            ? new Vector2I(3, 2)
            : new Vector2I(3, 4);
        Vector2I expectedEndpoint = blockTopLane
            ? new Vector2I(3, 4)
            : new Vector2I(3, 2);
        BattleUnitState expectedFlankTarget = blockTopLane ? bottomTarget : topTarget;

        scope.SetDeepWater(new Vector2I(2, 3));
        scope.SetDeepWater(blockedFlank);
        scope.AddUnit(caster, isEnemy: true);
        scope.AddUnit(topTarget, isEnemy: false);
        scope.AddUnit(middleTarget, isEnemy: false);
        scope.AddUnit(bottomTarget, isEnemy: false);
        scope.Activate(caster);
        // SetupStateForTests reconciles the actor's turn resources from its snapshot.
        // Seed this scenario's three-step detour budget after that canonical activation.
        caster.attribute_snapshot.SetValue(AttributeContentRules.MovePointCapacityBonus, 1);
        caster.SetCurrentMovePoints(caster.GetMovePointCapacity());

        BattleCommand intendedEndpointProbe = new()
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = caster.unit_id,
            target_coord = expectedEndpoint,
        };
        BattlePreview intendedPreview = runtime.PreviewCommand(intendedEndpointProbe);
        try
        {
            _test.True(
                intendedPreview?.allowed == true,
                $"{label}: the open-flank endpoint must be canonically reachable before AI evaluation: "
                    + string.Join(
                        " | ",
                        intendedPreview?.LogLinesTyped ?? Array.Empty<string>()
                    )
            );
            _test.Eq(
                intendedPreview?.resolved_anchor_coord ?? new Vector2I(-1, -1),
                expectedEndpoint,
                $"{label}: canonical probing should preserve the intended flank endpoint."
            );
            _test.Eq(
                intendedPreview?.move_cost ?? -1,
                3,
                $"{label}: reaching the open flank should consume the seeded three-point budget."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(intendedPreview);
            BattleTestFixture.DisposeBattleCommand(intendedEndpointProbe);
        }

        BattleCommand blockedEndpointProbe = new()
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = caster.unit_id,
            target_coord = blockedFlank,
        };
        BattlePreview blockedPreview = runtime.PreviewCommand(blockedEndpointProbe);
        try
        {
            _test.False(
                blockedPreview?.allowed == true,
                $"{label}: the flooded competing flank must be canonically unavailable."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(blockedPreview);
            BattleTestFixture.DisposeBattleCommand(blockedEndpointProbe);
        }

        Vector2I coordBefore = caster.GetAnchorCoord();
        int movePointsBefore = caster.GetCurrentMovePoints();
        int apBefore = caster.GetCurrentAp();
        int nonceBefore = scope.State.attack_roll_nonce;
        BattleAiContext context = scope.BuildAiContext(caster);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = result?.Decision;
        try
        {
            _test.Eq(
                decision?.action_id ?? new StringName(""),
                RepositionActionId,
                $"{label}: chooser should dispatch the multi-unit reposition action."
            );
            _test.Eq(
                decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Move,
                $"{label}: multi-unit setup should produce a movement command."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                expectedEndpoint,
                $"{label}: AI should use the open flank that brings two distinct enemies into missile range."
            );
            _test.True(
                decision?.score_input?.target_count == 2,
                $"{label}: reposition score facts should expose the two-target improvement."
            );
            _test.True(
                decision?.score_input?.target_unit_ids?.Contains(middleTarget.unit_id) == true,
                $"{label}: the shared middle target should enter the future multi-unit group."
            );
            _test.True(
                decision?.score_input?.target_unit_ids?.Contains(expectedFlankTarget.unit_id) == true,
                $"{label}: the target on the open flank should enter the future multi-unit group."
            );
            _test.False(
                decision?.score_input?.target_unit_ids?.Contains(
                    blockTopLane ? topTarget.unit_id : bottomTarget.unit_id
                ) == true,
                $"{label}: the target beyond the open flank's range must not be credited."
            );
            _test.True(
                result?.TurnTrace?.ActionTraces?.Any(trace =>
                    trace.ActionId == RepositionActionId
                    && trace.CandidateCount > 0
                ) == true,
                $"{label}: chooser trace should retain offered reposition candidates."
            );

            _test.Eq(caster.GetAnchorCoord(), coordBefore,
                $"{label}: evaluation must not move the authoritative caster.");
            _test.Eq(caster.GetCurrentMovePoints(), movePointsBefore,
                $"{label}: evaluation must not consume movement points.");
            _test.Eq(caster.GetCurrentAp(), apBefore,
                $"{label}: evaluation must not consume AP.");
            _test.Eq(scope.State.attack_roll_nonce, nonceBefore,
                $"{label}: evaluation must not advance authoritative RNG.");

            BattleAiContext afterContext = scope.BuildAiContext(caster);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    $"{label}: chooser evaluation must preserve authoritative state: "
                        + string.Join(" | ", before.CompareCurrentState(afterContext))
                );
            }
            finally
            {
                afterContext.ClearRuntimeBindings();
                runtime._runtime_services.ClearRuntimeBindings();
            }

            if (
                decision?.command?.CommandKind != BattleCommandKind.Move
                || decision.command.target_coord != expectedEndpoint
            )
                return;
            BattlePreview selectedPreview = runtime.PreviewCommand(decision.command);
            try
            {
                _test.True(
                    selectedPreview?.allowed == true,
                    $"{label}: detached AI move should pass canonical re-preview: "
                        + string.Join(
                            " | ",
                            selectedPreview?.LogLinesTyped ?? Array.Empty<string>()
                        )
                );
                _test.Eq(
                    selectedPreview?.resolved_anchor_coord ?? new Vector2I(-1, -1),
                    expectedEndpoint,
                    $"{label}: canonical preview should preserve the selected open-flank endpoint."
                );
                _test.Eq(
                    selectedPreview?.move_cost ?? -1,
                    3,
                    $"{label}: the flank route should cost three orthogonal movement points around the flooded center."
                );
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(selectedPreview);
            }

            BattleAiDecisionCommitter.Commit(caster, decision);
            using BattleEventBatch batch = runtime.IssueCommand(decision.command);
            _test.True(batch != null,
                $"{label}: the selected reposition should enter real command execution.");
            _test.Eq(caster.GetAnchorCoord(), expectedEndpoint,
                $"{label}: execution should move the caster onto the scored flank.");
            _test.Eq(caster.GetCurrentMovePoints(), movePointsBefore - 3,
                $"{label}: execution should consume the canonical detour cost.");
            _test.Eq(caster.GetCurrentAp(), apBefore,
                $"{label}: ordinary reposition execution should not consume AP.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private static EnemyAiBrainDefinition BuildBrain(string label)
    {
        var action = new MoveToMultiUnitSkillPositionActionDefinition(
            RepositionActionId,
            "arcane_pressure",
            BattleAiActionIntent.Positioning,
            new StringName[] { MissileSkillId },
            "nearest_enemy",
            0,
            4,
            EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetUnit),
            6,
            12,
            80
        );
        var state = new EnemyAiStateDefinition(
            "engage",
            new EnemyAiActionDefinition[] { action },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            $"multi_unit_lane_{label}_brain",
            state.StateId,
            BattleAiScoreProfileDefinition.Default,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
    }

    private static BattleUnitState BuildCaster(
        EnemyAiBrainDefinition brain,
        Vector2I coord
    )
    {
        BattleUnitState caster = BuildUnit("multi_unit_lane_caster", "hostile", coord);
        caster.control_mode = "ai";
        caster.ai_brain_id = brain.BrainId;
        caster.ai_state_id = brain.DefaultStateId;
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.MpMax),
            200
        );
        caster.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.StaminaMax),
            200
        );
        caster.SetCurrentMp(200);
        caster.SetCurrentStamina(200);
        caster.AddKnownActiveSkill(MissileSkillId);
        caster.SetKnownSkillLevelTyped(MissileSkillId, 1);
        return caster;
    }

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
            control_mode = "manual",
        }.WithCombatResourcesForTest(
            hp: 120,
            mp: 200,
            stamina: 200,
            ap: 2,
            movePoints: 3,
            isAlive: true
        );
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 12);
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.HpMax),
            120
        );
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.MpMax),
            200
        );
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.StaminaMax),
            200
        );
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.ActionPoints),
            2
        );
        unit.SetAnchorCoord(coord);
        return unit;
    }

    private sealed class RuntimeScope : IDisposable
    {
        private readonly GameSession _session;

        private RuntimeScope(
            BattleRuntimeModule runtime,
            GameSession session,
            BattleState state
        )
        {
            Runtime = runtime;
            _session = session;
            State = state;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }

        internal static RuntimeScope Create(
            EnemyAiBrainDefinition brain,
            StringName label
        )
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
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );
            return new RuntimeScope(
                runtime,
                session,
                BattleTestFixture.BuildFlatState(
                    $"multi_unit_lane_{label}",
                    new Vector2I(8, 7)
                )
            );
        }

        internal void SetDeepWater(Vector2I coord)
        {
            BattleCellState cell = State.GetCell(coord);
            cell.base_terrain = BattleTerrainRules.ToStringName(
                BattleTerrainKind.DeepWater
            );
            cell.RecalculateRuntimeValues();
            State.RebuildCellColumns();
        }

        internal void AddUnit(BattleUnitState unit, bool isEnemy)
        {
            State.SetUnit(unit);
            if (isEnemy)
                State.enemy_unit_ids.Add(unit.unit_id);
            else
                State.ally_unit_ids.Add(unit.unit_id);
            if (!Runtime._grid_service.PlaceUnit(State, unit, unit.GetAnchorCoord(), true))
                throw new InvalidOperationException($"Failed to place {unit.unit_id}.");
        }

        internal void Activate(BattleUnitState actor)
        {
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = actor.unit_id;
            State.timeline.ready_unit_ids.Add(actor.unit_id);
            Runtime.SetupStateForTests(State);
        }

        internal BattleAiContext BuildAiContext(BattleUnitState actor)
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
                runtime_action_plan = actionPlan,
                trace_enabled = true,
            };
            context.SetSkillDefinitions(Runtime.GetSkillDefinitionIndexTyped());
            Runtime._bind_ai_helper_services_for_decision(actor, context);
            return context;
        }

        public void Dispose()
        {
            Runtime.SetupStateForTests(null);
            Runtime.Dispose();
            _session.Dispose();
        }
    }
}
