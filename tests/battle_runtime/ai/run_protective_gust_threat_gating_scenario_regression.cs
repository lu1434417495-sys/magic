using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_protective_gust_threat_gating_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName ProductionBrainId = "mage_controller";
    private static readonly StringName ProductionStateId = "pressure";
    private static readonly StringName ProtectiveGustActionId = "mage_protective_gust";
    private static readonly StringName WaitActionId = "mage_wait";
    private static readonly StringName GustSkillId = "mage_gust_of_wind";
    private static readonly StringName HostileRangeSkillId = "mage_fireball";
    private static readonly StringName NonHostileRangeSkillId = "mage_blink";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(
                snapshot.EnemyBrains.TryGetValue(
                    ProductionBrainId,
                    out EnemyAiBrainDefinition productionBrain
                ),
                "Production content should register mage_controller."
            );
            UseGroundSkillActionDefinition protectiveGust = FindAction<UseGroundSkillActionDefinition>(
                productionBrain,
                ProductionStateId,
                ProtectiveGustActionId
            );
            WaitActionDefinition wait = FindAction<WaitActionDefinition>(
                productionBrain,
                ProductionStateId,
                WaitActionId
            );
            AssertAuthoredContract(protectiveGust, wait);
            if (protectiveGust == null || wait == null)
            {
                RequestTestExit(_test.Finish("Protective gust threat-gating scenario regression"));
                return;
            }

            RunVariant(
                snapshot,
                productionBrain,
                protectiveGust,
                wait,
                label: "weapon_range_contact",
                threatCoord: new Vector2I(2, 4),
                protectedAllyCoord: new Vector2I(5, 5),
                threatWeaponRange: 1,
                threatSkillId: "",
                expectProtectiveGust: true
            );
            RunVariant(
                snapshot,
                productionBrain,
                protectiveGust,
                wait,
                label: "weapon_outside_range",
                threatCoord: new Vector2I(4, 4),
                protectedAllyCoord: new Vector2I(6, 5),
                threatWeaponRange: 2,
                threatSkillId: "",
                expectProtectiveGust: false
            );
            RunVariant(
                snapshot,
                productionBrain,
                protectiveGust,
                wait,
                label: "known_hostile_skill_threatens_caster",
                threatCoord: new Vector2I(2, 4),
                protectedAllyCoord: new Vector2I(5, 5),
                threatWeaponRange: 1,
                threatSkillId: HostileRangeSkillId,
                expectProtectiveGust: true
            );
            RunVariant(
                snapshot,
                productionBrain,
                protectiveGust,
                wait,
                label: "non_hostile_skill_does_not_extend_threat",
                threatCoord: new Vector2I(4, 4),
                protectedAllyCoord: new Vector2I(5, 5),
                threatWeaponRange: 1,
                threatSkillId: NonHostileRangeSkillId,
                expectProtectiveGust: false
            );
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Protective gust threat-gating scenario regression"));
    }

    private void AssertAuthoredContract(
        UseGroundSkillActionDefinition protectiveGust,
        WaitActionDefinition wait
    )
    {
        _test.True(
            protectiveGust != null,
            "mage_controller pressure state should expose the authored mage_protective_gust action."
        );
        _test.True(
            wait != null,
            "mage_controller pressure state should expose its authored wait control action."
        );
        if (protectiveGust == null)
            return;
        _test.True(
            protectiveGust.SkillIds.Contains(GustSkillId),
            "The authored protective action should use mage_gust_of_wind."
        );
        _test.Eq(
            protectiveGust.MinimumAllyThreatHitCount,
            1,
            "Protective gust should require one hit enemy that threatens an ally."
        );
        _test.Eq(
            protectiveGust.ThreatMinimumSafeDistance,
            1,
            "Protective gust should preserve its authored minimum threat distance."
        );
        _test.Eq(
            protectiveGust.MaximumFriendlyFireTargetCount,
            0,
            "Protective gust should preserve its authored no-friendly-fire contract."
        );
    }

    private void RunVariant(
        ContentSnapshot snapshot,
        EnemyAiBrainDefinition productionBrain,
        UseGroundSkillActionDefinition protectiveGust,
        WaitActionDefinition wait,
        string label,
        Vector2I threatCoord,
        Vector2I protectedAllyCoord,
        int threatWeaponRange,
        StringName threatSkillId,
        bool expectProtectiveGust
    )
    {
        StringName isolatedBrainId = $"protective_gust_{label}_brain";
        EnemyAiBrainDefinition isolatedBrain = BuildIsolatedBrain(
            isolatedBrainId,
            productionBrain.ScoreProfile,
            protectiveGust,
            wait
        );
        using RuntimeScope scope = RuntimeScope.Create(snapshot, isolatedBrain, label);
        BattleRuntimeModule runtime = scope.Runtime;

        BattleUnitState caster = BuildCaster(isolatedBrain, new Vector2I(1, 4));
        BattleUnitState threat = BuildUnit("gust_threat", "player", threatCoord);
        ApplyWeaponProjection(threat, "melee", threatWeaponRange);
        if (threatSkillId != "")
        {
            threat.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            threat.attribute_snapshot.SetValue(
                AttributeService.ToStringName(AttributeIdKind.MpMax),
                300
            );
            threat.SetCurrentMp(300);
            threat.AddKnownActiveSkill(threatSkillId);
            threat.SetKnownSkillLevelTyped(threatSkillId, 1);
        }
        BattleUnitState protectedAlly = BuildUnit(
            "gust_protected_ally",
            "hostile",
            protectedAllyCoord
        );
        ApplyWeaponProjection(protectedAlly, "ranged", 4);

        scope.AddUnit(caster, isEnemy: true);
        scope.AddUnit(protectedAlly, isEnemy: true);
        scope.AddUnit(threat, isEnemy: false);
        scope.Activate(caster);

        Vector2I casterCoordBefore = caster.GetAnchorCoord();
        Vector2I threatCoordBefore = threat.GetAnchorCoord();
        Vector2I allyCoordBefore = protectedAlly.GetAnchorCoord();
        int casterApBefore = caster.GetCurrentAp();
        int casterMpBefore = caster.GetCurrentMp();
        int nonceBefore = scope.State.attack_roll_nonce;
        BattleAiContext context = scope.BuildAiContext(caster);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = result?.Decision;
        Vector2I previewThreatDestination = threatCoordBefore;
        bool previewThreatCanMove = false;
        try
        {
            StringName expectedAction = expectProtectiveGust
                ? ProtectiveGustActionId
                : WaitActionId;
            _test.Eq(
                decision?.action_id ?? new StringName(""),
                expectedAction,
                $"{label}: protective gust should require a hit enemy that threatens an allied unit, including the caster.{FormatTrace(result?.TurnTrace)}"
            );
            if (expectProtectiveGust)
            {
                _test.Eq(
                    decision?.command?.skill_id ?? new StringName(""),
                    GustSkillId,
                    $"{label}: the accepted protective action should issue mage_gust_of_wind."
                );
                _test.Eq(
                    decision?.command?.target_coord ?? new Vector2I(-1, -1),
                    casterCoordBefore + Vector2I.Right,
                    $"{label}: the adjacent east direction anchor should select the cone containing the threat."
                );
            }
            else
            {
                _test.Eq(
                    decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                    BattleCommandKind.Wait,
                    $"{label}: failure of the ally-threat gate should leave the authored wait action."
                );
            }

            _test.Eq(caster.GetAnchorCoord(), casterCoordBefore,
                $"{label}: AI evaluation must not move the caster.");
            _test.Eq(threat.GetAnchorCoord(), threatCoordBefore,
                $"{label}: AI evaluation must not pre-apply forced movement.");
            _test.Eq(protectedAlly.GetAnchorCoord(), allyCoordBefore,
                $"{label}: AI evaluation must not move the protected ally.");
            _test.Eq(caster.GetCurrentAp(), casterApBefore,
                $"{label}: AI evaluation must not consume AP.");
            _test.Eq(caster.GetCurrentMp(), casterMpBefore,
                $"{label}: AI evaluation must not consume MP.");
            _test.Eq(scope.State.attack_roll_nonce, nonceBefore,
                $"{label}: AI evaluation must not advance authoritative RNG.");

            BattleAiContext afterContext = scope.BuildAiContext(caster);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    $"{label}: AI candidate evaluation must preserve authoritative state: "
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
            BattlePreview preview = runtime.PreviewCommand(decision.command);
            try
            {
                _test.True(
                    preview?.allowed == true,
                    $"{label}: the detached AI command should pass canonical re-preview: "
                        + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
                );
                if (expectProtectiveGust)
                {
                    BattleForcedMoveTargetPreviewData threatPreview = preview
                        ?.ForcedMovePreviewTyped
                        ?.Targets
                        .FirstOrDefault(target => target.TargetUnitId == threat.unit_id);
                    _test.True(
                        threatPreview != null,
                        $"{label}: canonical preview should expose the threatened unit's real wind-push branch, including a legal blocked endpoint when applicable."
                    );
                    if (threatPreview != null)
                    {
                        previewThreatDestination = threatPreview.DestinationCoord;
                        previewThreatCanMove = threatPreview.CanMoveOnFailedSave;
                        _test.Eq(threatPreview.SourceCoord, threatCoordBefore,
                            $"{label}: forced-move preview should retain the authoritative source tile.");
                        _test.Eq(
                            threatPreview.DestinationCoord,
                            threatPreview.CanMoveOnFailedSave
                                ? threatCoordBefore + Vector2I.Right
                                : threatCoordBefore,
                            $"{label}: forced-move preview should expose either the legal eastward landing or a blocked no-move branch."
                        );
                    }
                    _test.Eq(threat.GetAnchorCoord(), threatCoordBefore,
                        $"{label}: canonical preview must remain non-mutating.");
                }
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
            }

            BattleAiDecisionCommitter.Commit(caster, decision);
            using BattleEventBatch batch = runtime.IssueCommand(decision.command);
            _test.True(batch != null, $"{label}: selected command should enter real execution.");
            if (expectProtectiveGust)
            {
                _test.Eq(caster.GetCurrentAp(), casterApBefore - 1,
                    $"{label}: real gust execution should consume one AP.");
                _test.Eq(caster.GetCurrentMp(), casterMpBefore - 100,
                    $"{label}: level-one gust should consume its production MP cost.");
                _test.Eq(caster.GetCooldownTyped(GustSkillId), 240,
                    $"{label}: real gust execution should start its production cooldown.");
                Vector2I executedThreatCoord = threat.GetAnchorCoord();
                _test.True(
                    executedThreatCoord == threatCoordBefore
                        || (previewThreatCanMove && executedThreatCoord == previewThreatDestination),
                    $"{label}: execution should resolve to the legal save-success source tile or canonical failed-save endpoint. actual={executedThreatCoord}, preview={previewThreatDestination}"
                );
                _test.Eq(protectedAlly.GetAnchorCoord(), allyCoordBefore,
                    $"{label}: the ally outside the cone must not be moved.");
            }
            else
            {
                _test.Eq(threat.GetAnchorCoord(), threatCoordBefore,
                    $"{label}: wait execution must not move the rejected gust target.");
                _test.Eq(protectedAlly.GetAnchorCoord(), allyCoordBefore,
                    $"{label}: wait execution must not move the protected ally.");
                _test.Eq(caster.GetCooldownTyped(GustSkillId), 0,
                    $"{label}: a threat-gated rejection must not start gust cooldown.");
            }
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private static EnemyAiBrainDefinition BuildIsolatedBrain(
        StringName brainId,
        BattleAiScoreProfileDefinition scoreProfile,
        UseGroundSkillActionDefinition protectiveGust,
        WaitActionDefinition wait
    )
    {
        var state = new EnemyAiStateDefinition(
            ProductionStateId,
            new EnemyAiActionDefinition[] { protectiveGust, wait },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            brainId,
            state.StateId,
            scoreProfile,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
    }

    private static BattleUnitState BuildCaster(
        EnemyAiBrainDefinition brain,
        Vector2I coord
    )
    {
        BattleUnitState caster = BuildUnit("protective_gust_caster", "hostile", coord);
        caster.control_mode = "ai";
        caster.ai_brain_id = brain.BrainId;
        caster.ai_state_id = brain.DefaultStateId;
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 300);
        caster.SetCurrentMp(300);
        caster.AddKnownActiveSkill(GustSkillId);
        caster.SetKnownSkillLevelTyped(GustSkillId, 1);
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
            hp: 100,
            mp: 0,
            stamina: 30,
            ap: 2,
            movePoints: 2,
            isAlive: true
        );
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 12);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 100);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), 30);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 10);
        unit.SetAnchorCoord(coord);
        return unit;
    }

    private static void ApplyWeaponProjection(
        BattleUnitState unit,
        StringName rangeType,
        int attackRange
    )
    {
        bool ranged = rangeType == "ranged";
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = ranged ? "protective_gust_test_bow" : "protective_gust_test_blade",
                weapon_profile_type_id = ranged ? "longbow" : "longsword",
                weapon_range_type = rangeType,
                weapon_family = ranged ? "bow" : "sword",
                weapon_current_grip = ranged ? "two_handed" : "one_handed",
                weapon_attack_range = attackRange,
                weapon_one_handed_dice = ranged
                    ? new WeaponDice()
                    : new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = ranged
                    ? new WeaponDice { dice_count = 1, dice_sides = 8 }
                    : new WeaponDice(),
                weapon_is_versatile = false,
                weapon_uses_two_hands = ranged,
                weapon_physical_damage_tag = ranged ? "physical_pierce" : "physical_slash",
            }
        );
    }

    private static T FindAction<T>(
        EnemyAiBrainDefinition brain,
        StringName stateId,
        StringName actionId
    ) where T : EnemyAiActionDefinition
    {
        foreach (
            EnemyAiActionDefinition action in
            brain?.GetState(stateId)?.Actions ?? Array.Empty<EnemyAiActionDefinition>()
        )
        {
            if (action?.ActionId == actionId)
                return action as T;
        }
        return null;
    }

    private static string FormatTrace(BattleAiTurnTraceProjection trace)
    {
        if (trace == null)
            return " trace=<null>";
        return $" chosen={trace.ActionId} reason={trace.ReasonText}; "
            + string.Join(
                "; ",
                (trace.ActionTraces ?? Array.Empty<AiActionTrace>()).Select(action =>
                    $"{action.ActionId}: candidates={action.CandidateCount}, "
                        + $"blocks=[{string.Join(",", action.BlockReasons.Select(reason => $"{reason.Key}:{reason.Value}"))}]"
                )
            );
    }

    private sealed class RuntimeScope : IDisposable
    {
        private RuntimeScope(BattleRuntimeModule runtime, BattleState state)
        {
            Runtime = runtime;
            State = state;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }

        internal static RuntimeScope Create(
            ContentSnapshot snapshot,
            EnemyAiBrainDefinition isolatedBrain,
            StringName label
        )
        {
            var runtime = new BattleRuntimeModule();
            runtime.setup(
                skill_definitions: snapshot.Skills,
                enemy_templates: snapshot.EnemyTemplates,
                enemy_ai_brains: snapshot.EnemyBrains,
                item_defs: snapshot.Items,
                battle_special_profile_view: snapshot.BattleSpecialProfiles,
                trait_defs: snapshot.Traits,
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings,
                barrier_profile_definitions: snapshot.BarrierProfiles
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [isolatedBrain.BrainId] = isolatedBrain,
                }
            );
            return new RuntimeScope(
                runtime,
                BattleTestFixture.BuildFlatState($"protective_gust_{label}", new Vector2I(10, 10))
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
            {
                throw new InvalidOperationException(
                    $"Failed to place {unit.unit_id} at {unit.GetAnchorCoord()}."
                );
            }
        }

        internal void Activate(BattleUnitState actor)
        {
            State.phase = "unit_acting";
            State.active_unit_id = actor.unit_id;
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

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
