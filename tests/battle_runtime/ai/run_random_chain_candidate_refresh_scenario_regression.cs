using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_random_chain_candidate_refresh_scenario_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_hundred_shadow_final_dance";
    private static readonly StringName ActionId = "candidate_refresh_random_chain";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            AssertAuthoredSkill(snapshot);
            RunCandidateRefreshScenario();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(
                _test.Finish("Random-chain candidate refresh scenario regression")
            );
        }
    }

    private void AssertAuthoredSkill(ContentSnapshot snapshot)
    {
        _test.True(
            snapshot.Skills.TryGetValue(SkillId, out SkillDefinition skill),
            "Production content should register warrior_hundred_shadow_final_dance."
        );
        CombatSkillDefinition combat = skill?.CombatProfile;
        _test.True(
            combat != null
                && combat.TargetModeKind == BattleTargetMode.Unit
                && combat.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain,
            "Authored Hundred Shadow Final Dance should remain a unit random-chain skill."
        );
        _test.Eq(combat?.RangeValue ?? -1, 3,
            "Authored random chain should retain its three-cell candidate radius.");
        _test.Eq(combat?.MaxHitsPerTarget ?? -1, 2,
            "Authored random chain should allow two attempts per surviving candidate.");
        CombatSkillResourceCosts costs = combat?.GetEffectiveResourceCostValues(1)
            ?? default;
        _test.Eq(costs.ApCost, 1,
            "Authored random chain should cost one AP at level one.");
        _test.Eq(costs.AuraCost, 75,
            "Authored random chain should cost 75 aura at level one.");
        _test.Eq(costs.CooldownTu, 160,
            "Authored random chain should retain its 160 TU cooldown.");
    }

    private void RunCandidateRefreshScenario()
    {
        EnemyAiBrainDefinition brain = BuildBrain();
        using RuntimeScope scope = RuntimeScope.Create(brain);
        BattleRuntimeModule runtime = scope.Runtime;
        BattleUnitState caster = BuildCaster(brain, new Vector2I(1, 2));
        BattleUnitState expiring = BuildTarget("random_chain_expiring", new Vector2I(2, 2));
        BattleUnitState survivor = BuildTarget("random_chain_survivor", new Vector2I(1, 3));

        scope.AddUnit(caster, isEnemy: true);
        scope.AddUnit(expiring, isEnemy: false);
        scope.AddUnit(survivor, isEnemy: false);
        scope.Activate(caster);

        int casterApBefore = caster.GetCurrentAp();
        int casterAuraBefore = caster.GetCurrentAura();
        int expiringHpBefore = expiring.GetCurrentHp();
        int survivorHpBefore = survivor.GetCurrentHp();
        int nonceBefore = scope.State.attack_roll_nonce;
        AssertInitialCandidatePool(runtime, caster, expiring, survivor);
        _test.Eq(caster.GetCurrentAp(), casterApBefore,
            "Canonical pool preflight must not spend AP.");
        _test.Eq(caster.GetCurrentAura(), casterAuraBefore,
            "Canonical pool preflight must not spend aura.");

        BattleAiContext context = scope.BuildAiContext(caster);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecisionResult result = runtime._ai_service.ChooseCommand(
            context,
            captureTrace: true
        );
        BattleAiDecision decision = result?.Decision;
        try
        {
            string traceSummary = FormatTrace(result?.TurnTrace);
            _test.Eq(decision?.action_id ?? new StringName(""), ActionId,
                "Chooser should select the typed random-chain action while two legal candidates satisfy its gate. "
                    + traceSummary);
            _test.Eq(decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Skill,
                "Selected random-chain decision should be a formal skill command. " + traceSummary);
            _test.Eq(decision?.command?.skill_id ?? new StringName(""), SkillId,
                "Selected decision should use the authored Hundred Shadow Final Dance skill.");
            bool selectedAuthoredSkill = decision?.command?.CommandKind
                    == BattleCommandKind.Skill
                && decision.command.skill_id == SkillId;
            if (!selectedAuthoredSkill)
                return;
            _test.Eq(decision?.command?.TargetUnitIdsTyped.Count ?? -1, 0,
                "Random-chain decisions must preserve a stochastic pool instead of locking target ids.");
            _test.Eq(decision?.score_input?.random_chain_candidate_pool_count ?? -1, 2,
                "AI scoring should observe both living candidates before invalidation.");
            AssertContains(
                decision?.score_input?.random_chain_candidate_unit_ids,
                expiring.unit_id,
                "AI scoring should include the soon-to-expire candidate in its original pool."
            );
            AssertContains(
                decision?.score_input?.random_chain_candidate_unit_ids,
                survivor.unit_id,
                "AI scoring should include the eventual survivor in its original pool."
            );
            _test.Eq(
                decision?.score_input?.random_chain_pool_refresh_policy ?? new StringName(""),
                new StringName("before_each_attempt"),
                "Selected score facts should expose the production per-attempt pool refresh policy."
            );

            _test.Eq(caster.GetCurrentAp(), casterApBefore,
                "ChooseCommand must not spend authoritative AP.");
            _test.Eq(caster.GetCurrentAura(), casterAuraBefore,
                "ChooseCommand must not spend authoritative aura.");
            _test.Eq(expiring.GetCurrentHp(), expiringHpBefore,
                "ChooseCommand must not damage a candidate.");
            _test.Eq(survivor.GetCurrentHp(), survivorHpBefore,
                "ChooseCommand must not damage the surviving candidate.");
            _test.Eq(scope.State.attack_roll_nonce, nonceBefore,
                "ChooseCommand must not consume authoritative combat RNG.");

            BattleAiContext afterContext = scope.BuildAiContext(caster);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    "Random-chain evaluation must preserve authoritative battle state: "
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

            expiring.SetCurrentHp(0);
            scope.State.MarkOccupancyChanged();
            _test.False(expiring.IsAlive(),
                "Fixture invalidation should make the first candidate non-living before re-preview.");

            BattlePreview preview = runtime.PreviewCommand(decision.command);
            try
            {
                _test.True(
                    preview?.allowed == true,
                    "The stale decision command should remain legal while one living candidate remains: "
                        + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
                );
                _test.Eq(preview?.TargetUnitIdsTyped.Count ?? -1, 0,
                    "Canonical re-preview must not convert the refreshed pool into deterministic targets.");
                _test.Eq(preview?.RandomChainCandidateUnitIdsTyped.Count ?? -1, 1,
                    "Canonical re-preview should rebuild the random pool from current living state.");
                _test.False(
                    preview?.RandomChainCandidateUnitIdsTyped.Contains(expiring.unit_id) == true,
                    "Canonical re-preview must evict the newly dead candidate."
                );
                _test.True(
                    preview?.RandomChainCandidateUnitIdsTyped.Contains(survivor.unit_id) == true,
                    "Canonical re-preview should retain the living in-range candidate."
                );
                _test.Eq(caster.GetCurrentAp(), casterApBefore,
                    "Canonical re-preview must not spend AP.");
                _test.Eq(caster.GetCurrentAura(), casterAuraBefore,
                    "Canonical re-preview must not spend aura.");
                _test.Eq(survivor.GetCurrentHp(), survivorHpBefore,
                    "Canonical re-preview must not resolve random-chain damage.");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
            }

            BattleAiDecisionCommitter.Commit(caster, decision);
            using BattleEventBatch batch = runtime.IssueCommand(decision.command);
            _test.True(batch != null,
                "Refreshed random-chain command should enter formal execution.");
            _test.Eq(expiring.GetCurrentHp(), 0,
                "Execution must not resurrect or strike the invalidated candidate.");
            _test.True(survivor.GetCurrentHp() < survivorHpBefore,
                "Formal random-chain execution should damage the sole living refreshed candidate.");
            _test.Eq(caster.GetCurrentAp(), casterApBefore - 1,
                "Formal execution should spend the authored one AP cost exactly once.");
            _test.Eq(caster.GetCurrentAura(), casterAuraBefore - 75,
                "Formal execution should spend the authored aura cost exactly once.");
            _test.Eq(caster.GetCooldownTyped(SkillId), 160,
                "Formal execution should start the authored random-chain cooldown.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void AssertInitialCandidatePool(
        BattleRuntimeModule runtime,
        BattleUnitState caster,
        BattleUnitState expiring,
        BattleUnitState survivor
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
            skill_id = SkillId,
        };
        BattlePreview preview = runtime.PreviewCommand(command);
        try
        {
            _test.True(
                preview?.allowed == true,
                "Authored random-chain skill should pass canonical preflight after activation: "
                    + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
            );
            _test.Eq(preview?.RandomChainCandidateUnitIdsTyped.Count ?? -1, 2,
                "Initial canonical pool should contain both independently visible target rays.");
            _test.True(
                preview?.RandomChainCandidateUnitIdsTyped.Contains(expiring.unit_id) == true,
                "Initial canonical pool should contain the candidate later invalidated."
            );
            _test.True(
                preview?.RandomChainCandidateUnitIdsTyped.Contains(survivor.unit_id) == true,
                "Initial canonical pool should contain the candidate that remains alive."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private static EnemyAiBrainDefinition BuildBrain()
    {
        var randomChain = new UseRandomChainSkillActionDefinition(
            actionId: ActionId,
            scoreBucketId: "random_chain_offense",
            actionIntent: BattleAiActionIntent.Offense,
            skillIds: new StringName[] { SkillId },
            targetSelector: "nearest_enemy",
            desiredMinDistance: 0,
            desiredMaxDistance: 3,
            distanceReference: "candidate_pool",
            minimumCandidateCount: 2
        );
        var state = new EnemyAiStateDefinition(
            "engage",
            new EnemyAiActionDefinition[] { randomChain },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            "candidate_refresh_random_chain_brain",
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
        BattleUnitState caster = BuildUnit(
            "random_chain_caster",
            "hostile",
            coord,
            hp: 120
        );
        caster.control_mode = "ai";
        caster.ai_brain_id = brain.BrainId;
        caster.ai_state_id = brain.DefaultStateId;
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        caster.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.AuraMax),
            100
        );
        caster.SetCurrentAura(100);
        caster.AddKnownActiveSkill(SkillId);
        caster.SetKnownSkillLevelTyped(SkillId, 1);
        ApplyWeapon(caster);
        return caster;
    }

    private static BattleUnitState BuildTarget(StringName unitId, Vector2I coord) =>
        BuildUnit(unitId, "player", coord, hp: 120);

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        int hp
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
            control_mode = "manual",
        }.WithCombatResourcesForTest(
            hp: hp,
            stamina: 20,
            ap: 2,
            movePoints: 2,
            isAlive: true
        );
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 12);
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.HpMax),
            hp
        );
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.StaminaMax),
            20
        );
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.ActionPoints),
            2
        );
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.AttackBonus),
            12
        );
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.ArmorClass),
            10
        );
        unit.SetAnchorCoord(coord);
        return unit;
    }

    private static void ApplyWeapon(BattleUnitState caster)
    {
        caster.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "candidate_refresh_sword",
                weapon_profile_type_id = "test_sword",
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
    }

    private void AssertContains(
        IEnumerable<StringName> values,
        StringName expected,
        string message
    ) => _test.True(values?.Contains(expected) == true, message);

    private static string FormatTrace(BattleAiTurnTraceProjection trace)
    {
        AiActionTrace action = (trace?.ActionTraces ?? Array.Empty<AiActionTrace>())
            .FirstOrDefault(candidate => candidate.ActionId == ActionId.ToString());
        if (action == null)
            return " random_chain_trace=<missing>";
        return $" random_chain_trace[evaluated={action.EvaluationCount}, candidates={action.CandidateCount}, blocks={string.Join(",", action.BlockReasons.Select(entry => $"{entry.Key}:{entry.Value}"))}]";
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

        internal static RuntimeScope Create(EnemyAiBrainDefinition brain)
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
            var damageResolver = new FixedSuccessOneDamageResolver();
            damageResolver.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
            runtime.ConfigureDamageResolverForTests(damageResolver);
            runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
            return new RuntimeScope(
                runtime,
                session,
                BattleTestFixture.BuildFlatState(
                    "random_chain_candidate_refresh",
                    new Vector2I(7, 5)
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
                throw new InvalidOperationException($"Failed to place {unit.unit_id}.");
        }

        internal void Activate(BattleUnitState actor)
        {
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = actor.unit_id;
            State.timeline.ready_unit_ids.Add(actor.unit_id);
            Runtime.SetupStateForTests(State);
            actor.SetCurrentAp(2);
            actor.SetCurrentAura(100);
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
