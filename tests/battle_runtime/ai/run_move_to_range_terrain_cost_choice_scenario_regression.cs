using System;
using System.Collections.Generic;
using Godot;

public partial class run_move_to_range_terrain_cost_choice_scenario_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName RangeSkillId = "mage_shadow_bolt";
    private static readonly StringName MoveActionId = "shadow_bolt_terrain_approach";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RunMirroredTerrainCostScenario(mudOnTop: true);
            RunMirroredTerrainCostScenario(mudOnTop: false);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Move-to-range terrain cost choice scenario regression"));
        }
    }

    private void RunMirroredTerrainCostScenario(bool mudOnTop)
    {
        string label = mudOnTop ? "bottom_land_lane" : "top_land_lane";
        EnemyAiBrainDefinition brain = BuildBrain(label);
        using RuntimeScope scope = RuntimeScope.Create(brain, label);
        BattleRuntimeModule runtime = scope.Runtime;

        BattleUnitState caster = BuildCaster(brain, new Vector2I(1, 3));
        BattleUnitState target = BuildUnit(
            $"{label}_target",
            "player",
            new Vector2I(7, 3)
        );
        Vector2I topEndpoint = new(3, 2);
        Vector2I bottomEndpoint = new(3, 4);
        Vector2I expensiveEndpoint = mudOnTop ? topEndpoint : bottomEndpoint;
        Vector2I expectedEndpoint = mudOnTop ? bottomEndpoint : topEndpoint;
        Vector2I mudCoord = mudOnTop ? new Vector2I(2, 2) : new Vector2I(2, 4);

        scope.SetTerrain(new Vector2I(2, 3), BattleTerrainKind.DeepWater);
        scope.SetTerrain(new Vector2I(3, 3), BattleTerrainKind.DeepWater);
        scope.SetTerrain(mudCoord, BattleTerrainKind.Mud);
        scope.AddUnit(caster, isEnemy: true);
        scope.AddUnit(target, isEnemy: false);
        scope.Activate(caster);
        caster.attribute_snapshot.SetValue(AttributeContentRules.MovePointCapacityBonus, 2);
        caster.SetCurrentMovePoints(caster.GetMovePointCapacity());

        AssertCanonicalEndpoint(
            runtime,
            caster,
            expectedEndpoint,
            expectedCost: 3,
            label: $"{label} land endpoint"
        );
        AssertCanonicalEndpoint(
            runtime,
            caster,
            expensiveEndpoint,
            expectedCost: 4,
            label: $"{label} mud endpoint"
        );

        Vector2I coordBefore = caster.GetAnchorCoord();
        int movePointsBefore = caster.GetCurrentMovePoints();
        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();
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
                MoveActionId,
                $"{label}: chooser should dispatch the production move-to-range action."
            );
            _test.Eq(
                decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Move,
                $"{label}: terrain-aware approach should produce a move command."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                expectedEndpoint,
                $"{label}: equal-range endpoints should be resolved in favor of the lower-cost land lane."
            );
            _test.Eq(
                decision?.score_input?.position_objective_kind ?? new StringName(""),
                new StringName("distance_band_progress"),
                $"{label}: selected facts should retain the move-to-range tactical objective."
            );
            _test.Eq(
                decision?.score_input?.distance_to_primary_coord ?? -1,
                5,
                $"{label}: the selected endpoint should place the target exactly at production shadow-bolt range."
            );
            _test.Eq(
                decision?.score_input?.desired_max_distance ?? -1,
                5,
                $"{label}: authored shadow-bolt range should override the action's configured maximum."
            );
            _test.Eq(
                decision?.score_input?.move_cost ?? -1,
                3,
                $"{label}: selected score facts should use the canonical land-lane cost."
            );
            _test.Eq(
                result?.TurnTrace?.ActionId ?? "",
                MoveActionId.ToString(),
                $"{label}: top-level turn trace should attribute the detached decision to the candidate-request action."
            );
            _test.Eq(
                result?.TurnTrace?.Command?.TargetCoord ?? new Vector2I(-1, -1),
                expectedEndpoint,
                $"{label}: top-level turn trace should retain the selected terrain-aware endpoint."
            );
            _test.Eq(
                result?.TurnTrace?.ScoreInput?.move_cost ?? -1,
                3,
                $"{label}: top-level turn trace should retain the selected candidate's canonical movement cost."
            );

            _test.Eq(caster.GetAnchorCoord(), coordBefore,
                $"{label}: evaluation must not move the authoritative caster.");
            _test.Eq(caster.GetCurrentMovePoints(), movePointsBefore,
                $"{label}: evaluation must not consume movement points.");
            _test.Eq(caster.GetCurrentAp(), apBefore,
                $"{label}: evaluation must not consume AP.");
            _test.Eq(caster.GetCurrentMp(), mpBefore,
                $"{label}: evaluating approach for a spell must not consume MP.");
            _test.Eq(scope.State.attack_roll_nonce, nonceBefore,
                $"{label}: evaluation must not advance authoritative RNG.");

            BattleAiContext afterContext = scope.BuildAiContext(caster);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    $"{label}: move-to-range evaluation must preserve authoritative state: "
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
                    $"{label}: canonical re-preview should preserve the selected lane endpoint."
                );
                _test.Eq(selectedPreview?.move_cost ?? -1, 3,
                    $"{label}: canonical re-preview should preserve the lower terrain cost.");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(selectedPreview);
            }

            BattleAiDecisionCommitter.Commit(caster, decision);
            using BattleEventBatch batch = runtime.IssueCommand(decision.command);
            _test.True(batch != null,
                $"{label}: the selected approach should enter real command execution.");
            _test.Eq(caster.GetAnchorCoord(), expectedEndpoint,
                $"{label}: execution should move the caster through the chosen land lane.");
            _test.Eq(caster.GetCurrentMovePoints(), movePointsBefore - 3,
                $"{label}: execution should consume the selected canonical terrain cost.");
            _test.Eq(caster.GetCurrentAp(), apBefore,
                $"{label}: ordinary movement should not consume AP.");
            _test.Eq(caster.GetCurrentMp(), mpBefore,
                $"{label}: positioning should not cast shadow bolt or consume its MP.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void AssertCanonicalEndpoint(
        BattleRuntimeModule runtime,
        BattleUnitState caster,
        Vector2I endpoint,
        int expectedCost,
        string label
    )
    {
        BattleCommand command = new()
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = caster.unit_id,
            target_coord = endpoint,
        };
        BattlePreview preview = runtime.PreviewCommand(command);
        try
        {
            _test.True(
                preview?.allowed == true,
                $"{label} should be canonically legal before chooser evaluation: "
                    + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
            );
            _test.Eq(preview?.resolved_anchor_coord ?? new Vector2I(-1, -1), endpoint,
                $"{label} should preserve its requested endpoint.");
            _test.Eq(preview?.move_cost ?? -1, expectedCost,
                $"{label} should expose its authored terrain path cost.");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private static EnemyAiBrainDefinition BuildBrain(string label)
    {
        var action = new MoveToRangeActionDefinition(
            actionId: MoveActionId,
            scoreBucketId: "positioning",
            actionIntent: BattleAiActionIntent.Positioning,
            aiEvaluationMode: "candidate_request",
            targetSelector: "nearest_enemy",
            desiredMinDistance: 2,
            desiredMaxDistance: 3,
            rangeSkillIds: new StringName[] { RangeSkillId },
            screeningMode: "none",
            enableAoeSetupPositioning: false,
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
        var state = new EnemyAiStateDefinition(
            "engage",
            new EnemyAiActionDefinition[] { action },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            $"move_to_range_terrain_{label}_brain",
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
        BattleUnitState caster = BuildUnit("terrain_approach_caster", "hostile", coord);
        caster.control_mode = "ai";
        caster.ai_brain_id = brain.BrainId;
        caster.ai_state_id = brain.DefaultStateId;
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.MpMax),
            200
        );
        caster.SetCurrentMp(200);
        caster.AddKnownActiveSkill(RangeSkillId);
        caster.SetKnownSkillLevelTyped(RangeSkillId, 1);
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
            stamina: 100,
            ap: 2,
            movePoints: 2,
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
            100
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
                    $"move_to_range_terrain_{label}",
                    new Vector2I(9, 7)
                )
            );
        }

        internal void SetTerrain(Vector2I coord, BattleTerrainKind terrain)
        {
            BattleCellState cell = State.GetCell(coord);
            cell.base_terrain = BattleTerrainRules.ToStringName(terrain);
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
