using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_ground_terrain_counterfactual_cover_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName SandstormSkillId = "mage_sandstorm";
    private static readonly StringName ShooterSkillId = "mage_shadow_bolt";
    private static readonly StringName SandstormFieldId = "sandstorm_field";
    private static readonly StringName SandstormActionId = "counterfactual_sand_cover";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            AssertProductionSkills(snapshot);
            RunMirroredShooterScenario(snapshot, shooterAtTop: true);
            RunMirroredShooterScenario(snapshot, shooterAtTop: false);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(
            _test.Finish("Ground terrain counterfactual cover scenario regression")
        );
    }

    private void AssertProductionSkills(ContentSnapshot snapshot)
    {
        _test.True(
            snapshot.Skills.TryGetValue(SandstormSkillId, out SkillDefinition sandstorm),
            "Production content should register mage_sandstorm."
        );
        _test.True(
            snapshot.Skills.TryGetValue(ShooterSkillId, out SkillDefinition shadowBolt),
            "Production content should register mage_shadow_bolt."
        );
        _test.True(
            sandstorm?.CombatProfile?.EffectDefinitions.Any(effect =>
                effect.EffectKind == BattleEffectKind.TerrainEffect
                && effect.TerrainEffectId == SandstormFieldId
                && effect.TerrainMaxActiveInstancesPerSource == 1
                && effect.TerrainReplaceExistingFromSource
                && effect.AccuracyModifierSpec?.AppliesToKind
                    == BattleAttackRollModifierApplyTarget.AttackDisadvantage
                && effect.AccuracyModifierSpec.CoverageModeKind
                    == BattleAttackRollModifierCoverageMode.AttackRay
            ) == true,
            "Production sandstorm should author an attack-ray disadvantage terrain field."
        );
        _test.True(
            shadowBolt?.CombatProfile != null
                && shadowBolt.CombatProfile.TargetModeKind == BattleTargetMode.Unit,
            "Production shadow bolt should remain a unit-targeted attack-roll threat."
        );
    }

    private void RunMirroredShooterScenario(ContentSnapshot snapshot, bool shooterAtTop)
    {
        string label = shooterAtTop ? "top_shooter" : "bottom_shooter";
        EnemyAiBrainDefinition brain = BuildBrain(label);
        using RuntimeScope scope = RuntimeScope.Create(snapshot, brain, label);
        BattleRuntimeModule runtime = scope.Runtime;

        BattleUnitState caster = BuildCaster(brain, new Vector2I(1, 4));
        BattleUnitState topEnemy = BuildUnit("cover_top_enemy", "player", new Vector2I(3, 1));
        BattleUnitState bottomEnemy = BuildUnit(
            "cover_bottom_enemy",
            "player",
            new Vector2I(3, 7)
        );
        BattleUnitState shooter = BuildUnit(
            "cover_allied_shooter",
            "hostile",
            shooterAtTop ? new Vector2I(0, 1) : new Vector2I(0, 7)
        );
        BattleUnitState threatenedEnemy = shooterAtTop ? topEnemy : bottomEnemy;
        BattleUnitState relocationTarget = shooterAtTop ? bottomEnemy : topEnemy;
        Vector2I existingRayCoverCoord = shooterAtTop
            ? new Vector2I(2, 1)
            : new Vector2I(2, 7);
        ConfigureProductionShooter(shooter);

        scope.AddUnit(caster, isEnemy: true);
        scope.AddUnit(shooter, isEnemy: true);
        scope.AddUnit(topEnemy, isEnemy: false);
        scope.AddUnit(bottomEnemy, isEnemy: false);
        scope.MarkReady(caster);
        scope.MarkReady(shooter);
        InstallExistingShooterCover(
            scope.State,
            snapshot,
            caster,
            existingRayCoverCoord
        );
        scope.Activate(caster);

        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();
        int nonceBefore = scope.State.attack_roll_nonce;
        long fieldSequenceBefore = scope.State.terrain_field_creation_sequence;
        Vector2I casterCoordBefore = caster.GetAnchorCoord();
        Vector2I shooterCoordBefore = shooter.GetAnchorCoord();
        Vector2I threatenedCoordBefore = threatenedEnemy.GetAnchorCoord();
        Vector2I relocationCoordBefore = relocationTarget.GetAnchorCoord();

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
                SandstormActionId,
                $"{label}: actual AI selection should choose the terrain-cover action.{FormatTrace(result?.TurnTrace)}"
            );
            _test.Eq(
                decision?.command?.skill_id ?? new StringName(""),
                SandstormSkillId,
                $"{label}: selected terrain-cover command should use production sandstorm."
            );
            _test.True(
                decision?.score_input?.ground_control_score > 0,
                $"{label}: relocating the caster's existing sand away from its allied shooter's only legal ray should have positive counterfactual value. score={decision?.score_input?.ground_control_score}"
            );
            _test.True(
                decision?.score_input?.effective_target_count == 1,
                $"{label}: mirrored candidates should remain equal one-target damage choices before ray value breaks the tie."
            );

            _test.Eq(caster.GetAnchorCoord(), casterCoordBefore,
                $"{label}: AI evaluation must not move the caster.");
            _test.Eq(shooter.GetAnchorCoord(), shooterCoordBefore,
                $"{label}: AI evaluation must not move the shooter.");
            _test.Eq(threatenedEnemy.GetAnchorCoord(), threatenedCoordBefore,
                $"{label}: AI evaluation must not move the shooter's reachable enemy.");
            _test.Eq(relocationTarget.GetAnchorCoord(), relocationCoordBefore,
                $"{label}: AI evaluation must not move the relocation target.");
            _test.Eq(caster.GetCurrentAp(), apBefore,
                $"{label}: AI evaluation must not consume AP.");
            _test.Eq(caster.GetCurrentMp(), mpBefore,
                $"{label}: AI evaluation must not consume MP.");
            _test.Eq(scope.State.attack_roll_nonce, nonceBefore,
                $"{label}: AI evaluation must not consume authoritative RNG.");
            _test.Eq(scope.State.terrain_field_creation_sequence, fieldSequenceBefore,
                $"{label}: counterfactual field scoring must not allocate a live terrain sequence.");
            _test.Eq(CountLiveSandCells(scope.State), 1,
                $"{label}: counterfactual scoring must preserve the single existing live cover cell.");

            BattleAiContext afterContext = scope.BuildAiContext(caster);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    $"{label}: ChooseCommand must preserve live battle state: "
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
            Vector2I[] previewFieldCoords = Array.Empty<Vector2I>();
            try
            {
                _test.True(
                    preview?.allowed == true,
                    $"{label}: selected sandstorm should pass canonical re-preview: "
                        + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
                );
                previewFieldCoords = preview?.GroundTerrainEffectCoords?.ToArray()
                    ?? Array.Empty<Vector2I>();
                _test.True(
                    preview?.TargetUnitIdsTyped.Contains(relocationTarget.unit_id) == true,
                    $"{label}: chosen damage area should relocate sand to the enemy outside the allied shooter's range."
                );
                _test.False(
                    preview?.TargetUnitIdsTyped.Contains(threatenedEnemy.unit_id) == true,
                    $"{label}: AI should reject the equal-damage placement that keeps suppressing its allied shooter's legal ray."
                );
                _test.True(
                    previewFieldCoords.Contains(relocationCoordBefore),
                    $"{label}: canonical field geometry should cover the off-ray relocation target."
                );
                _test.False(
                    previewFieldCoords.Contains(existingRayCoverCoord),
                    $"{label}: replacement geometry should expose the interior cell of the allied shooter's only legal ray."
                );
                _test.Eq(CountLiveSandCells(scope.State), 1,
                    $"{label}: canonical preview must preserve the existing live terrain until issue.");
                _test.Eq(scope.State.terrain_field_creation_sequence, fieldSequenceBefore,
                    $"{label}: canonical preview must not allocate a live field sequence.");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
            }

            BattleAiDecisionCommitter.Commit(caster, decision);
            using BattleEventBatch batch = runtime.IssueCommand(decision.command);
            _test.True(batch != null, $"{label}: selected sandstorm should enter real execution.");
            _test.Eq(caster.GetCurrentAp(), apBefore - 3,
                $"{label}: level-one production sandstorm should consume three AP.");
            _test.Eq(caster.GetCurrentMp(), mpBefore - 55,
                $"{label}: level-one production sandstorm should consume 55 MP.");
            _test.Eq(caster.GetCooldownTyped(SandstormSkillId), 160,
                $"{label}: production sandstorm should start its level-one cooldown.");
            _test.True(scope.State.terrain_field_creation_sequence > fieldSequenceBefore,
                $"{label}: real execution should allocate authoritative terrain provenance.");
            _test.True(CountLiveSandCells(scope.State) > 0,
                $"{label}: real execution should create live sandstorm terrain.");
            _test.True(
                previewFieldCoords.Any(coord => CellHasCasterSand(scope.State, coord, caster.unit_id)),
                $"{label}: real terrain should occupy canonical preview cells with caster provenance."
            );
            _test.True(
                CellHasCasterSand(scope.State, relocationCoordBefore, caster.unit_id),
                $"{label}: executed replacement field should cover the selected off-ray enemy."
            );
            _test.False(
                CellHasCasterSand(scope.State, existingRayCoverCoord, caster.unit_id),
                $"{label}: executed replacement should remove the old field from the allied shooter's ray interior."
            );
            _test.False(
                CellHasCasterSand(scope.State, threatenedCoordBefore, caster.unit_id),
                $"{label}: executed field should expose the allied shooter's only in-range enemy ray."
            );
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
        var groundAction = new UseGroundSkillActionDefinition(
            actionId: SandstormActionId,
            scoreBucketId: "mist_control",
            actionIntent: BattleAiActionIntent.Positioning,
            skillIds: new StringName[] { SandstormSkillId },
            minimumHitCount: 1,
            allowEmptyGroundControl: false,
            allowGroundControlSupplementPartialHits: false,
            minimumGroundControlScore: 1,
            minimumAllyThreatHitCount: 0,
            maximumFriendlyFireTargetCount: 0,
            allowFriendlyLethal: false,
            threatMinimumSafeDistance: 0,
            threatSafeDistanceMargin: 0,
            desiredMinDistance: 0,
            desiredMaxDistance: 5,
            distanceReference: "target_coord"
        );
        var waitAction = new WaitActionDefinition(
            actionId: "counterfactual_cover_wait",
            scoreBucketId: "",
            actionIntent: BattleAiActionIntent.Positioning,
            activeRestActionBaseScore: 10,
            activeRestMinStaminaResidue: 1
        );
        var state = new EnemyAiStateDefinition(
            "engage",
            new EnemyAiActionDefinition[] { groundAction, waitAction },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        BattleAiScoreProfileDefinition profile = BattleAiScoreProfileDefinition.Default with
        {
            TerrainWeight = 100,
        };
        return new EnemyAiBrainDefinition(
            $"counterfactual_cover_{label}_brain",
            state.StateId,
            profile,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
    }

    private static BattleUnitState BuildCaster(
        EnemyAiBrainDefinition brain,
        Vector2I coord
    )
    {
        BattleUnitState caster = BuildUnit("counterfactual_cover_caster", "hostile", coord);
        caster.control_mode = "ai";
        caster.ai_brain_id = brain.BrainId;
        caster.ai_state_id = brain.DefaultStateId;
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 200);
        caster.SetCurrentMp(200);
        caster.SetCurrentAp(3);
        caster.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 3);
        caster.AddKnownActiveSkill(SandstormSkillId);
        caster.SetKnownSkillLevelTyped(SandstormSkillId, 1);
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
            hp: 200,
            mp: 100,
            stamina: 100,
            ap: 3,
            movePoints: 3,
            isAlive: true
        );
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 12);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 200);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 100);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), 100);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 3);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), 8);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 12);
        unit.SetAnchorCoord(coord);
        return unit;
    }

    private static void ConfigureProductionShooter(BattleUnitState shooter)
    {
        shooter.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        shooter.SetCurrentMp(100);
        shooter.AddKnownActiveSkill(ShooterSkillId);
        shooter.SetKnownSkillLevelTyped(ShooterSkillId, 1);
    }

    private static void InstallExistingShooterCover(
        BattleState state,
        ContentSnapshot snapshot,
        BattleUnitState caster,
        Vector2I coord
    )
    {
        CombatEffectDefinition effect = snapshot.Skills[SandstormSkillId]
            .CombatProfile
            .EffectDefinitions
            .Single(candidate =>
                candidate.IsUnlockedAtSkillLevel(1)
                && candidate.EffectKind == BattleEffectKind.TerrainEffect
                && candidate.TerrainEffectId == SandstormFieldId
            );
        BattleCellState cell = state.GetCell(coord);
        long sequence = state.AllocateTerrainFieldCreationSequence();
        cell.timed_terrain_effects.Add(
            new BattleTerrainEffectState
            {
                field_instance_id = $"existing_shooter_cover_{sequence}",
                effect_id = effect.TerrainEffectId,
                source_unit_id = caster.unit_id,
                source_skill_id = SandstormSkillId,
                source_skill_level = 1,
                field_created_tu = state.timeline?.current_tu ?? 0,
                field_lifetime_updated_tu = state.timeline?.current_tu ?? 0,
                field_creation_sequence = sequence,
                placement_height = cell.current_height,
                remaining_tu = effect.DurationTu,
                lifetime_policy = effect.LifetimePolicy,
                target_team_filter = effect.EffectTargetTeamFilter,
                does_not_stack_with_status_id = effect.DoesNotStackWithStatusId,
                does_not_stack_with_status_ids = new List<StringName>(
                    effect.DoesNotStackWithStatusIds
                ),
                accuracy_modifier_spec = effect.AccuracyModifierSpec?.Clone(),
            }
        );
    }

    private static int CountLiveSandCells(BattleState state)
    {
        int count = 0;
        foreach (BattleCellState cell in state?.Cells() ?? Array.Empty<BattleCellState>())
        {
            if (cell?.timed_terrain_effects?.Any(effect => effect?.effect_id == SandstormFieldId) == true)
                count++;
        }
        return count;
    }

    private static bool CellHasCasterSand(
        BattleState state,
        Vector2I coord,
        StringName casterId
    ) => state?.GetCell(coord)?.timed_terrain_effects?.Any(effect =>
        effect?.effect_id == SandstormFieldId
        && effect.source_unit_id == casterId
        && effect.source_skill_id == SandstormSkillId
        && effect.accuracy_modifier_spec?.CoverageModeKind
            == BattleAttackRollModifierCoverageMode.AttackRay
    ) == true;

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
            EnemyAiBrainDefinition brain,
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
                new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain }
            );
            return new RuntimeScope(
                runtime,
                BattleTestFixture.BuildFlatState(
                    $"ground_counterfactual_cover_{label}",
                    new Vector2I(9, 9)
                )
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

        internal void MarkReady(BattleUnitState unit)
        {
            if (!State.timeline.ready_unit_ids.Contains(unit.unit_id))
                State.timeline.ready_unit_ids.Add(unit.unit_id);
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
