using System;
using System.Collections.Generic;
using Godot;

// Stage 3b semantic fixes of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md,
// observed only through the production bool entry points: the after-hit reaction
// (ResolveAfterHit applies a marker when its condition passes) and granted availability
// (IsAvailableForGrant). Each case failed on the pre-3b evaluators; the old result is noted
// beside every assertion. This partial uses its own fixture so that it can be compiled
// against those evaluators unchanged.
public partial class run_equipment_ability_fact_contract_regression
{
    private const string SemanticsBindingId = "binding.fact_semantics";
    private const string SemanticsMarker = "fact_semantics_pass";
    private const string SemanticsSummonState = "fact_semantics_crows";

    private void RunStage3bSemanticsCases()
    {
        TestSourceStackModelsAgreeAcrossConsumers();
        TestSummonRadiusAroundHolderAgreesAcrossConsumers();
        TestUnreadableInputsBlockEvenUnderNegate();
    }

    // EA-F07: the three status-source models. No contribution entries: the aggregate source
    // counts. With entries: only the owner's entries count, never the aggregate as well,
    // and an empty aggregate source does not hide them. Before 3b availability counted the
    // aggregate source only, so models 2 and 3 read 0 there.
    private void TestSourceStackModelsAgreeAcrossConsumers()
    {
        foreach (
            (string label, Action<SemanticsFixture> arrange, int expected) in new (string, Action<SemanticsFixture>, int)[]
            {
                (
                    "无明细，聚合来源为持有者 4 层",
                    fixture => fixture.GiveStatus(fixture.Target, "fact_brand", 4, fixture.Holder),
                    4
                ),
                (
                    "两个目标的明细 holder=2/other=5 与 holder=3/other=7",
                    fixture =>
                    {
                        fixture.GiveContributedStatus(fixture.Target, "fact_brand", (fixture.Holder, 2), (fixture.Bystander, 5));
                        fixture.GiveContributedStatus(fixture.Bystander, "fact_brand", (fixture.Holder, 3), (fixture.Target, 7));
                    },
                    5
                ),
                (
                    "聚合来源为空、总 7 层，明细 holder=6/other=1",
                    fixture => fixture.GiveContributedStatus(fixture.Target, "fact_brand", (fixture.Holder, 6), (fixture.Bystander, 1)),
                    6
                ),
            }
        )
        {
            foreach ((int literal, bool expectedPass) in new[] { (expected, true), (expected + 1, false) })
            {
                EquipmentConditionGroupDefinition group = SemanticsGroup(
                    false,
                    SemanticsCompare(SemanticsIntFact("source_status_total_stacks", statusId: "fact_brand"), "eq", literal)
                );
                using SemanticsFixture fixture = SemanticsFixture.Create(group);
                arrange(fixture);
                _test.Eq(fixture.ReactionPasses(), expectedPass, $"F07 {label}：reaction source_status_total_stacks == {literal}。");
                _test.Eq(fixture.GrantAvailable(fixture.State), expectedPass, $"F07 {label}：availability source_status_total_stacks == {literal}（3b 前明细模型读 0）。");
            }
        }
    }

    // EA-F08 (availability part): a radius counts only summons within that distance of the
    // holder. Three matching crows at distance 1, 2 and 3 of the holder; radius 2 counts 2 in
    // both domains. Before 3b availability ignored the radius and counted 3.
    private void TestSummonRadiusAroundHolderAgreesAcrossConsumers()
    {
        var query = new EquipmentAbilityFactQueryDefinition
        {
            QueryKind = "fact",
            FactId = EquipmentAbilityFactKind.SummonedUnitCount,
            Subject = "source",
            BindingId = SemanticsBindingId,
            StateKey = SemanticsSummonState,
            ValueKind = "source",
            IntLiteral = 2,
        };
        foreach ((int literal, bool expectedPass) in new[] { (2, true), (3, false) })
        {
            using SemanticsFixture fixture = SemanticsFixture.Create(
                SemanticsGroup(false, SemanticsCompare(query, "eq", literal))
            );
            fixture.AddSummon("crow_near", new Vector2I(1, 2));
            fixture.AddSummon("crow_mid", new Vector2I(1, 3));
            fixture.AddSummon("crow_far", new Vector2I(1, 4));
            _test.Eq(fixture.ReactionPasses(), expectedPass, $"F08 半径 2 内召唤 == {literal}：reaction。");
            _test.Eq(fixture.GrantAvailable(fixture.State), expectedPass, $"F08 半径 2 内召唤 == {literal}：availability（3b 前忽略半径读 3）。");
        }
    }

    // EA-F05/F11: an input that cannot be read blocks the condition, and negate does not turn
    // it into a pass. Before 3b each of these read as an ordinary false (or 0) and the
    // negated or zero-compared condition enabled the action or grant.
    private void TestUnreadableInputsBlockEvenUnderNegate()
    {
        using (
            SemanticsFixture fixture = SemanticsFixture.Create(
                SemanticsGroup(true, SemanticsCompare(SemanticsIntFact("hp_percent_bp"), "eq", 0))
            )
        )
        {
            fixture.Holder.attribute_snapshot = null;
            _test.False(fixture.ReactionPasses(), "无属性快照：negate(hp_percent_bp == 0) 不执行（3b 前按 max HP 1 读 10000 而执行）。");
            _test.False(fixture.GrantAvailable(fixture.State), "无属性快照：negate(hp_percent_bp == 0) 不可用（3b 前叶子失败经 negate 变为可用）。");
        }

        foreach (string factId in new[] { "source_status_total_stacks", "summoned_unit_count" })
        {
            var query = SemanticsIntFact(factId, statusId: factId == "source_status_total_stacks" ? "fact_brand" : "");
            if (factId == "summoned_unit_count")
            {
                query = new EquipmentAbilityFactQueryDefinition
                {
                    QueryKind = "fact",
                    FactId = ParseTestFact(factId),
                    Subject = "source",
                    BindingId = SemanticsBindingId,
                    StateKey = SemanticsSummonState,
                    ValueKind = "int",
                };
            }
            using SemanticsFixture fixture = SemanticsFixture.Create(SemanticsGroup(false, SemanticsCompare(query, "eq", 0)));
            _test.False(fixture.GrantAvailable(null), $"无战场：availability {factId} == 0 不可用（3b 前读作 0 而可用）。");
            _test.True(fixture.GrantAvailable(fixture.State), $"有战场且无匹配项：availability {factId} == 0 可用。");
        }

        var existence = new EquipmentConditionGroupDefinition
        {
            Mode = "all",
            Negate = true,
            Conditions = new[]
            {
                new EquipmentAbilityConditionDefinition
                {
                    ConditionId = "condition.fact_semantics.main_hand",
                    Kind = EquipmentAbilityConditionKind.HasEquipmentTag,
                    PayloadDefinition = new HasEquipmentTagConditionPayloadDefinition
                    {
                        Subject = "source",
                        EquipmentSelector = "main_hand",
                    },
                },
            },
        };
        using (SemanticsFixture fixture = SemanticsFixture.Create(existence))
        {
            _test.True(fixture.ReactionPasses(), "主手为空：negate(主手已装备) 执行。");
            _test.True(fixture.GrantAvailable(fixture.State, SemanticsItems()), "主手为空：negate(主手已装备) 可用。");
        }
        using (SemanticsFixture fixture = SemanticsFixture.Create(existence))
        {
            fixture.EquipMainHand("item.fact_semantics.uncataloged_blade");
            _test.False(fixture.ReactionPasses(), "主手物品不在 catalog：negate(主手已装备) 不执行（3b 前缺定义读作未装备而执行）。");
            _test.False(fixture.GrantAvailable(fixture.State, SemanticsItems()), "主手物品不在 catalog：negate(主手已装备) 不可用（3b 前同上而可用）。");
        }
    }

    private static Dictionary<StringName, ItemDefinition> SemanticsItems() =>
        new() { ["item.fact_semantics.other"] = SemanticsItem("item.fact_semantics.other") };

    internal static ItemDefinition SemanticsItem(StringName itemId, params StringName[] tags) =>
        new(
            itemId,
            itemId.ToString(),
            "",
            "",
            false,
            0,
            0,
            0,
            true,
            1,
            ItemDefinition.ToStringName(ItemCategoryKind.Misc),
            tags,
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<TraitRollGroupDefinition>(),
            Array.Empty<string>(),
            Array.Empty<AttributeModifierDefinition>(),
            "",
            Array.Empty<string>(),
            null,
            "",
            null,
            -1
        );

    private static EquipmentConditionGroupDefinition SemanticsGroup(
        bool negate,
        params EquipmentAbilityConditionDefinition[] conditions
    ) => new() { Mode = "all", Negate = negate, Conditions = conditions };

    private static EquipmentAbilityConditionDefinition SemanticsCompare(
        EquipmentAbilityFactQueryDefinition left,
        string compare,
        int literal
    ) =>
        new()
        {
            ConditionId = $"condition.semantics.{left.FactId}.{compare}.{literal}",
            Kind = EquipmentAbilityConditionKind.CompareFact,
            PayloadDefinition = new CompareFactConditionPayloadDefinition
            {
                Left = left,
                Compare = compare,
                Right = new EquipmentAbilityFactQueryDefinition
                {
                    QueryKind = "literal",
                    ValueKind = "int",
                    IntLiteral = literal,
                },
            },
        };

    private static EquipmentAbilityFactQueryDefinition SemanticsIntFact(string factId, string statusId = "") =>
        new()
        {
            QueryKind = "fact",
            FactId = ParseTestFact(factId),
            Subject = "source",
            StatusId = statusId,
            ValueKind = "int",
        };

    private sealed class SemanticsFixture : IDisposable
    {
        private readonly BattleEquipmentAbilitySourceState _source;
        private readonly Dictionary<StringName, EquipmentAbilityBindingDefinition> _index;

        private SemanticsFixture(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState holder,
            BattleUnitState target,
            BattleUnitState bystander,
            BattleEquipmentAbilitySourceState source,
            Dictionary<StringName, EquipmentAbilityBindingDefinition> index
        )
        {
            Runtime = runtime;
            State = state;
            Holder = holder;
            Target = target;
            Bystander = bystander;
            _source = source;
            _index = index;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Holder { get; }
        internal BattleUnitState Target { get; }
        internal BattleUnitState Bystander { get; }
        private EquipmentAbilityBindingDefinition Binding => _index[SemanticsBindingId];
        internal EquipmentAbilityBindingDefinition BindingDefinition => Binding;
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Index => _index;
        internal BattleEquipmentAbilitySourceReadView SourceView => new(_source);

        /// <summary>
        /// One binding whose after-hit reaction marks the holder and whose granted skill is
        /// available under the same condition group.
        /// </summary>
        internal static SemanticsFixture Create(
            EquipmentConditionGroupDefinition group,
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null
        )
        {
            var binding = new EquipmentAbilityBindingDefinition
            {
                BindingId = SemanticsBindingId,
                TraitId = "trait.fact_semantics",
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.fact_semantics",
                        Trigger = EquipmentAbilityTriggerKind.OnHit,
                        Timing = EquipmentAbilityTimingKind.AfterHit,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = "action.fact_semantics.mark",
                                Kind = EquipmentAbilityActionKind.ApplyStatus,
                                ConditionGroup = group,
                                PayloadDefinition = new ApplyStatusActionPayloadDefinition
                                {
                                    TargetSelector = "source",
                                    StatusId = SemanticsMarker,
                                    DurationTu = 600,
                                    StackDelta = 1,
                                    StackBehavior = "add",
                                    StackLimit = 64,
                                },
                            },
                        },
                    },
                },
                GrantedActions = new[]
                {
                    new EquipmentGrantedActionDefinition
                    {
                        GrantedActionId = "grant.fact_semantics",
                        GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = "fact_semantics_skill",
                        AvailabilityConditions = group,
                    },
                },
            };
            var index = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [binding.BindingId] = binding,
            };
            var runtime = new BattleRuntimeModule();
            runtime.setup(item_defs: itemDefinitions, equipment_ability_bindings: index);

            BattleUnitState holder = Unit("semantics_holder", "heroes", new Vector2I(1, 1));
            BattleUnitState target = Unit("semantics_target", "enemies", new Vector2I(2, 1));
            BattleUnitState bystander = Unit("semantics_bystander", "enemies", new Vector2I(6, 5));
            BattleState state = BattleTestFixture.BuildFlatState("equipment_fact_semantics", new Vector2I(8, 6));
            BattleTestFixture.InstallUnits(state, new[] { holder }, new[] { target, bystander });
            runtime.SetupStateForTests(state);
            var source = new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "projected:eq_fact_semantics",
                EquipmentDefId = "item.test.fact_semantics",
                SourceEquipmentInstanceId = "eq_fact_semantics",
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { binding.BindingId },
            };
            holder.ReplaceEquipmentAbilityProjectionTyped(new[] { source }, temporalProgressModifiers: null);
            return new SemanticsFixture(runtime, state, holder, target, bystander, source, index);
        }

        internal bool ReactionPasses()
        {
            using var batch = new BattleEventBatch();
            Runtime._equipment_ability_runtime_service.ResolveAfterHit(
                new BattleEquipmentAbilityAfterHitContext
                {
                    SourceUnit = Holder,
                    TargetUnit = Target,
                    BattleState = State,
                    AttackSucceeded = true,
                    Batch = batch,
                }
            );
            return (Holder.GetStatusEffect(SemanticsMarker)?.stacks ?? 0) > 0;
        }

        internal bool GrantAvailable(
            BattleState battleState,
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null
        ) =>
            EquipmentAbilityUsageRuntime.IsAvailableForGrant(
                Holder,
                new BattleEquipmentAbilitySourceReadView(_source),
                Binding,
                Binding.GrantedActions[0],
                0,
                battleState,
                _index,
                itemDefinitions ?? new Dictionary<StringName, ItemDefinition>(),
                out _
            );

        internal void GiveStatus(BattleUnitState unit, string statusId, int stacks, BattleUnitState statusSource) =>
            unit.SetStatusEffect(
                new BattleStatusEffectState
                {
                    status_id = statusId,
                    source_unit_id = statusSource.unit_id,
                    stacks = stacks,
                    stack_limit = 64,
                    duration = -1,
                }
            );

        internal void GiveContributedStatus(
            BattleUnitState unit,
            string statusId,
            params (BattleUnitState Source, int Stacks)[] contributions
        )
        {
            var status = new BattleStatusEffectState { status_id = statusId, stack_limit = 64, duration = -1 };
            foreach ((BattleUnitState contributor, int stacks) in contributions)
            {
                status.SetSourceContributionTyped(
                    new BattleStatusSourceContributionState
                    {
                        Identity = BattleStatusSourceIdentity.Skill(contributor.unit_id, "skill.fact_semantics_brand"),
                        Stacks = stacks,
                        DurationTu = -1,
                    }
                );
            }
            status.RebuildSourceContributionAggregateTyped();
            unit.SetStatusEffect(status);
        }

        internal void AddSummon(
            string unitId,
            Vector2I coord,
            bool alive = true,
            BattleUnitState owner = null,
            string instanceId = null,
            string bindingId = null,
            string stateKey = null
        )
        {
            BattleUnitState summon = Unit(unitId, "heroes", coord);
            if (!alive)
                summon.WithCombatResourcesForTest(hp: 0, isAlive: false);
            summon.ai_blackboard.summoned = true;
            summon.ai_blackboard.summon_source_unit_id = (owner ?? Holder).unit_id;
            summon.ai_blackboard.summon_source_equipment_instance_id =
                instanceId ?? _source.SourceEquipmentInstanceId.ToString();
            summon.ai_blackboard.summon_binding_id = bindingId ?? SemanticsBindingId;
            summon.ai_blackboard.summon_state_key = stateKey ?? SemanticsSummonState;
            State.SetUnit(summon);
            State.ally_unit_ids.Add(summon.unit_id);
        }

        internal void EquipMainHand(StringName itemId) => Equip("main_hand", itemId);

        internal void Equip(StringName slotId, StringName itemId) =>
            Holder.GetEquipmentView().SetEquippedEntry(
                slotId,
                itemId,
                new StringName[] { slotId },
                EquipmentInstanceState.CreateInstance(itemId, $"{itemId}_instance")
            );

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);

        private static BattleUnitState Unit(StringName unitId, StringName factionId, Vector2I coord)
        {
            BattleUnitState unit = new BattleUnitState
            {
                unit_id = unitId,
                display_name = unitId.ToString(),
                faction_id = factionId,
            }.WithCombatResourcesForTest(hp: 100, ap: 2, movePoints: 2, isAlive: true);
            unit.SetAnchorCoord(coord);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
            return unit;
        }
    }
}
