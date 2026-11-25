using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_phase_screening_path_cost_scenario_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName ScreenActionId = "phase_screening_move";
    private static readonly StringName ProtectedSkillId = "mage_shadow_bolt";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            int ordinaryPathCost = RunOrdinaryControl();
            RunPhaseScreeningScenario(ordinaryPathCost);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(
                _test.Finish("Phase screening path-cost scenario regression")
            );
        }
    }

    private int RunOrdinaryControl()
    {
        using RuntimeScope scope = RuntimeScope.Create("ordinary", phaseThreat: false);
        BattleAiContext context = scope.BuildAiContext(scope.Mover);
        BattleAiDecisionResult result = scope.Runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = result?.Decision;
        try
        {
            _test.True(decision?.command != null,
                "ordinary control should still produce a turn command around the wall opening.");
            int pathCost = ExtractThreatBasePathCost(result?.TurnTrace, scope.Threat.unit_id);
            _test.True(pathCost > 0 && pathCost < int.MaxValue,
                $"ordinary control should expose a finite detour contact cost. cost={pathCost}");
            PreviewAndExecuteChosenCommand(
                scope,
                decision,
                "ordinary screening control"
            );
            return pathCost;
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            scope.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void RunPhaseScreeningScenario(int ordinaryPathCost)
    {
        using RuntimeScope scope = RuntimeScope.Create("phase", phaseThreat: true);
        BattleRuntimeModule runtime = scope.Runtime;
        BattleUnitState mover = scope.Mover;
        BattleUnitState threat = scope.Threat;

        int now = BattleObservationRules.Now(scope.State);
        _test.True(
            threat.EquipmentSpatialState.Permissions.TryGetValue(
                "phase",
                out BattleSpatialPermission seededPermission
            ),
            "phase fixture must retain its typed permission after runtime setup and before any navigation query."
        );
        _test.True(
            seededPermission != null
                && seededPermission.ExpiresAtTu > now
                && seededPermission.WallEdgesRemaining == 1,
            $"phase fixture should expose one live wall crossing before chooser evaluation. now={now}, permission={seededPermission}"
        );
        _test.True(
            BattleEquipmentSpatialRules.IsPhaseActive(threat, now),
            "production phase rules must recognize the threat before its navigation grid is baked."
        );

        Vector2I coordBefore = mover.GetAnchorCoord();
        int movePointsBefore = mover.GetCurrentMovePoints();
        int apBefore = mover.GetCurrentAp();
        int nonceBefore = scope.State.attack_roll_nonce;
        BattleAiContext context = scope.BuildAiContext(mover);
        ActorNavigationGrid threatNavigation = context
            .GetAiQueryService()
            ?.GetMovementQueryService()
            ?.GetOrBakeActorNavigationGrid(threat.unit_id);
        _test.True(
            threatNavigation?.IsPhaseActive == true,
            "the production movement query must bake a phase-active threat grid before chooser screening."
        );
        _test.Eq(
            threatNavigation?.PhaseWallBudget ?? -1,
            1,
            "the baked threat grid should retain exactly one phase-passable wall crossing."
        );
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = result?.Decision;
        try
        {
            string traceSummary = FormatMoveTrace(result?.TurnTrace);
            _test.Eq(
                decision?.action_id ?? new StringName(""),
                new StringName("phase_screening_wait"),
                "phase transit defeats virtual body-block value, so the chooser should retain its higher-valued Wait fallback. "
                    + traceSummary
            );
            _test.Eq(
                decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Wait,
                "phase screening should not spend movement on a blocker that cannot increase the phase threat's route cost. "
                    + traceSummary
            );

            AiCandidateSummary chosenCandidate = FindPhaseScreeningCandidate(
                result?.TurnTrace,
                threat.unit_id
            );
            _test.True(chosenCandidate != null,
                "move-action trace should retain the evaluated phase-screening candidate even when Wait wins. "
                    + traceSummary);
            _test.Eq(
                chosenCandidate?.Command?.TargetCoord ?? new Vector2I(-1, -1),
                new Vector2I(6, 2),
                "move evaluation should consider the adjacent counter-pressure step independently of the final Wait choice."
            );
            int phasePathCost = ReadInt(
                chosenCandidate?.ExtraFields,
                "screening_base_path_cost",
                int.MaxValue
            );
            int blockedPathCost = ReadInt(
                chosenCandidate?.ExtraFields,
                "screening_blocked_path_cost",
                int.MaxValue
            );
            int pathCostDelta = ReadInt(
                chosenCandidate?.ExtraFields,
                "screening_path_cost_delta",
                0
            );
            _test.True(
                phasePathCost > 0 && phasePathCost < ordinaryPathCost,
                $"phase-passable wall should shorten the threat's contact route versus the ordinary detour. phase={phasePathCost}, ordinary={ordinaryPathCost}"
            );
            _test.Eq(
                blockedPathCost,
                phasePathCost,
                "a phase-capable threat should retain its route through the screening unit instead of being falsely body-blocked."
            );
            _test.Eq(
                pathCostDelta,
                0,
                "phase transit should not claim an artificial screening path-cost increase."
            );
            _test.True(
                ReadBool(chosenCandidate?.ExtraFields, "screening_keeps_contact"),
                "the selected guard step should remain useful by keeping counter-pressure contact with the phase threat."
            );
            _test.Eq(
                ReadString(chosenCandidate?.ExtraFields, "screening_protected_unit_id"),
                scope.Protected.unit_id.ToString(),
                "screening trace should attribute the route to the ranged ally being protected."
            );

            _test.Eq(mover.GetAnchorCoord(), coordBefore,
                "phase screening evaluation must not move the authoritative actor.");
            _test.Eq(mover.GetCurrentMovePoints(), movePointsBefore,
                "phase screening evaluation must not consume movement points.");
            _test.Eq(mover.GetCurrentAp(), apBefore,
                "phase screening evaluation must not consume AP.");
            _test.Eq(scope.State.attack_roll_nonce, nonceBefore,
                "phase screening evaluation must not advance authoritative RNG.");
            _test.True(
                threat.EquipmentSpatialState.Permissions.TryGetValue(
                    "phase",
                    out BattleSpatialPermission permission
                )
                && permission.WallEdgesRemaining == 1,
                "screening path estimation must read but not consume the threat's phase wall budget."
            );

            BattleAiContext afterContext = scope.BuildAiContext(mover);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    "phase screening ChooseCommand must preserve authoritative state: "
                        + string.Join(" | ", before.CompareCurrentState(afterContext))
                );
            }
            finally
            {
                afterContext.ClearRuntimeBindings();
                runtime._runtime_services.ClearRuntimeBindings();
            }

            PreviewAndExecuteChosenCommand(scope, decision, "phase screening fallback");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private static AiCandidateSummary FindPhaseScreeningCandidate(
        BattleAiTurnTraceProjection turnTrace,
        StringName threatId
    ) => (turnTrace?.ActionTraces ?? Array.Empty<AiActionTrace>())
        .Where(trace => trace.ActionId == ScreenActionId.ToString())
        .SelectMany(trace => trace.TopCandidates)
        .FirstOrDefault(candidate =>
            candidate?.Command?.TargetCoord == new Vector2I(6, 2)
            && ReadString(candidate.ExtraFields, "screening_threat_unit_id")
                == threatId.ToString()
        );

    private void PreviewAndExecuteChosenCommand(
        RuntimeScope scope,
        BattleAiDecision decision,
        string label
    )
    {
        BattleCommand command = decision?.command;
        _test.True(command != null, $"{label}: chooser must provide a command.");
        if (command == null)
            return;

        BattleUnitState mover = scope.Mover;
        Vector2I coordBefore = mover.GetAnchorCoord();
        int movePointsBefore = mover.GetCurrentMovePoints();
        BattlePreview preview = scope.Runtime.PreviewCommand(command);
        Vector2I resolvedAnchor = preview?.resolved_anchor_coord ?? new Vector2I(-1, -1);
        try
        {
            _test.True(
                preview?.allowed == true,
                $"{label}: actual chosen command should pass canonical preview: "
                    + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }

        BattleAiDecisionCommitter.Commit(mover, decision);
        using BattleEventBatch batch = scope.Runtime.IssueCommand(command);
        _test.True(batch != null, $"{label}: actual chosen command should enter execution.");
        if (command.CommandKind == BattleCommandKind.Move)
        {
            _test.Eq(mover.GetAnchorCoord(), resolvedAnchor,
                $"{label}: move execution should reach its canonical preview anchor.");
            _test.True(mover.GetCurrentMovePoints() < movePointsBefore,
                $"{label}: executed movement should consume movement points.");
            return;
        }

        _test.Eq(command.CommandKind, BattleCommandKind.Wait,
            $"{label}: fixture brain can only choose its evaluated move or explicit Wait fallback.");
        _test.Eq(mover.GetAnchorCoord(), coordBefore,
            $"{label}: Wait execution should preserve the screening actor's coordinate.");
        _test.True(batch.phase_changed,
            $"{label}: AI Wait execution should publish the activation-ending phase change.");
        _test.Eq(scope.State.PhaseKind, BattlePhaseKind.TimelineRunning,
            $"{label}: AI Wait execution should return control directly to the timeline.");
        _test.Eq(scope.State.active_unit_id, new StringName(""),
            $"{label}: ended AI activation should clear the authoritative active unit.");
    }

    private static string FormatMoveTrace(BattleAiTurnTraceProjection turnTrace)
    {
        AiActionTrace trace = (turnTrace?.ActionTraces ?? Array.Empty<AiActionTrace>())
            .FirstOrDefault(candidate => candidate.ActionId == ScreenActionId.ToString());
        if (trace == null)
            return "move_trace=<missing>";
        return $"move_trace[evaluated={trace.EvaluationCount}, candidates={trace.CandidateCount}, "
            + $"blocks={string.Join(",", trace.BlockReasons.Select(entry => $"{entry.Key}:{entry.Value}"))}, "
            + $"top={string.Join(";", trace.TopCandidates.Select(candidate => $"{candidate.Command?.TargetCoord}/base={ReadInt(candidate.ExtraFields, "screening_base_path_cost", -1)}/blocked={ReadInt(candidate.ExtraFields, "screening_blocked_path_cost", -1)}/delta={ReadInt(candidate.ExtraFields, "screening_path_cost_delta", -1)}"))}]";
    }

    private static int ExtractThreatBasePathCost(
        BattleAiTurnTraceProjection turnTrace,
        StringName threatId
    ) => (turnTrace?.ActionTraces ?? Array.Empty<AiActionTrace>())
        .Where(trace => trace.ActionId == ScreenActionId.ToString())
        .SelectMany(trace => trace.TopCandidates)
        .Where(candidate =>
            ReadString(candidate?.ExtraFields, "screening_threat_unit_id")
                == threatId.ToString()
        )
        .Select(candidate => ReadInt(
            candidate.ExtraFields,
            "screening_base_path_cost",
            int.MaxValue
        ))
        .DefaultIfEmpty(int.MaxValue)
        .Min();

    private static int ReadInt(
        IReadOnlyDictionary<string, object> source,
        string key,
        int fallback
    )
    {
        if (source == null || !source.TryGetValue(key, out object value))
            return fallback;
        return value switch
        {
            int intValue => intValue,
            long longValue => (int)longValue,
            _ => fallback,
        };
    }

    private static string ReadString(
        IReadOnlyDictionary<string, object> source,
        string key
    ) => source != null && source.TryGetValue(key, out object value)
        ? value?.ToString() ?? ""
        : "";

    private static bool ReadBool(
        IReadOnlyDictionary<string, object> source,
        string key
    ) => source != null
        && source.TryGetValue(key, out object value)
        && value is bool flag
        && flag;

    private static MoveToRangeActionDefinition BuildMoveAction() => new(
        actionId: ScreenActionId,
        scoreBucketId: "positioning",
        actionIntent: BattleAiActionIntent.Positioning,
        aiEvaluationMode: "inline_decide",
        targetSelector: "nearest_enemy",
        desiredMinDistance: 1,
        desiredMaxDistance: 1,
        rangeSkillIds: Array.Empty<StringName>(),
        screeningMode: "ranged_ally",
        enableAoeSetupPositioning: false,
        aoeSetupMinTargetCount: 2,
        aoeSetupTargetCountWeight: 140,
        aoeSetupImprovementWeight: 220,
        aoeSetupFriendlyFirePenalty: 1000,
        screeningMinHpBasisPoints: 4000,
        screeningAllyMinAttackRange: 4,
        screeningEnemyMaxContactRange: 2,
        screeningThreatDistanceBuffer: 20,
        screeningPathBonus: 60
    );

    private static EnemyAiBrainDefinition BuildBrain(string label)
    {
        var wait = new WaitActionDefinition(
            "phase_screening_wait",
            "",
            BattleAiActionIntent.Positioning,
            10,
            1
        );
        var state = new EnemyAiStateDefinition(
            "engage",
            new EnemyAiActionDefinition[] { BuildMoveAction(), wait },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            $"phase_screening_{label}_brain",
            state.StateId,
            BattleAiScoreProfileDefinition.Default,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
    }

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        string controlMode = "manual"
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
            control_mode = controlMode,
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

    private static void ApplyMeleeWeapon(BattleUnitState unit) =>
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "phase_screening_blade",
                weapon_profile_type_id = "longsword",
                weapon_range_type = "melee",
                weapon_family = "sword",
                weapon_current_grip = "one_handed",
                weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice
                {
                    dice_count = 1,
                    dice_sides = 6,
                },
                weapon_two_handed_dice = new WeaponDice(),
                weapon_physical_damage_tag = "physical_slash",
            }
        );

    private sealed class RuntimeScope : IDisposable
    {
        private readonly GameSession _session;

        private RuntimeScope(
            BattleRuntimeModule runtime,
            GameSession session,
            BattleState state,
            BattleUnitState mover,
            BattleUnitState protectedUnit,
            BattleUnitState threat
        )
        {
            Runtime = runtime;
            _session = session;
            State = state;
            Mover = mover;
            Protected = protectedUnit;
            Threat = threat;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Mover { get; }
        internal BattleUnitState Protected { get; }
        internal BattleUnitState Threat { get; }

        internal static RuntimeScope Create(StringName label, bool phaseThreat)
        {
            GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            EnemyAiBrainDefinition brain = BuildBrain(label.ToString());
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

            BattleState state = BattleTestFixture.BuildFlatState(
                $"phase_screening_{label}",
                new Vector2I(9, 5)
            );
            for (int y = 1; y < state.map_size.Y; y++)
            {
                bool installed = state.PutTemporaryEdgeFeature(
                    new BattleTemporaryEdgeFeatureState
                    {
                        OriginCoord = new Vector2I(3, y),
                        Direction = Vector2I.Right,
                        BindingId = $"phase_screen_wall_{y}",
                        ActionId = $"phase_screen_wall_{y}",
                        ExpiresAtTu = 600,
                        Feature = new BattleEdgeFeatureState
                        {
                            feature_kind = "wall",
                            render_kind = "wall",
                            render_layers = 1,
                            blocks_move = true,
                            blocks_occupancy = true,
                            phase_passable = true,
                        },
                    },
                    refreshExisting: true,
                    maxActiveEdges: 32
                );
                if (!installed)
                    throw new InvalidOperationException($"Failed to install phase wall {y}.");
            }

            BattleUnitState mover = BuildUnit(
                $"{label}_screen",
                "hostile",
                new Vector2I(5, 2),
                "ai"
            );
            mover.ai_brain_id = brain.BrainId;
            mover.ai_state_id = brain.DefaultStateId;
            BattleUnitState protectedUnit = BuildUnit(
                $"{label}_protected",
                "hostile",
                new Vector2I(1, 4)
            );
            protectedUnit.AddKnownActiveSkill(ProtectedSkillId);
            protectedUnit.SetKnownSkillLevelTyped(ProtectedSkillId, 1);
            BattleUnitState threat = BuildUnit(
                $"{label}_threat",
                "player",
                new Vector2I(7, 2)
            );
            ApplyMeleeWeapon(threat);
            AddUnit(runtime, state, mover, isEnemy: true);
            AddUnit(runtime, state, protectedUnit, isEnemy: true);
            AddUnit(runtime, state, threat, isEnemy: false);
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = mover.unit_id;
            state.timeline.ready_unit_ids.Add(mover.unit_id);
            runtime.SetupStateForTests(state);
            if (phaseThreat)
            {
                // Runtime setup reconciles source-less equipment state. Seed this focused
                // battle-state permission only after reconciliation and invalidate the same
                // production epoch used by actor-navigation-grid caching before any query.
                threat.EquipmentSpatialState.Permissions["phase"] =
                    new BattleSpatialPermission(
                        "phase_screening_fixture",
                        600,
                        false,
                        0,
                        1,
                        0
                    );
                state.MarkOccupancyChanged();
            }
            return new RuntimeScope(
                runtime,
                session,
                state,
                mover,
                protectedUnit,
                threat
            );
        }

        private static void AddUnit(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit,
            bool isEnemy
        )
        {
            state.SetUnit(unit);
            if (isEnemy)
                state.enemy_unit_ids.Add(unit.unit_id);
            else
                state.ally_unit_ids.Add(unit.unit_id);
            if (!runtime._grid_service.PlaceUnit(state, unit, unit.GetAnchorCoord(), true))
                throw new InvalidOperationException($"Failed to place {unit.unit_id}.");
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
