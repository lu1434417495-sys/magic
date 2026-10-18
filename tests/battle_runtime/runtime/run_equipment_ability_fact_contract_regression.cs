using System;
using System.Collections.Generic;
using Godot;

// Stage 0a fact baselines for docs/proposals/battle/equipment_ability/dispatch_fact_consolidation.md.
// Every condition is evaluated through both production evaluators: the reaction path
// (BattleEquipmentAbilityConditionEvaluator via ResolveAfterHit) and granted availability
// (EquipmentAbilityUsageRuntime.IsAvailableForGrant). EA-F04 additionally reads the same
// condition through the damage query lane (DamageQuery.CollectMitigationTiers), where the
// holder is the damage target. Cases marked B† lock a current divergence that stage 3
// replaces with a publish rejection.
public partial class run_equipment_ability_fact_contract_regression : LifecycleTestSceneTree
{
    private const string BindingId = "binding.fact_contract";
    private const string GrantId = "grant.fact_contract";
    private const string MitigationActionId = "action.fact_contract.tier";
    private const string PassMarkerStatusId = "fact_contract_pass";
    private const string ChargeStateKey = "fact_charges";
    private const string SummonStateKey = "fact_crows";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestEmptyGroupsAndModes();
            TestEvaluationReadOrder();
            TestSharedComparisonAndArithmetic();
            TestSharedFactNormalValues();
            TestMissingAttributeSnapshotDivergence();
            TestLaterActionsReadCurrentState();
        }
        catch (Exception exception)
        {
            _test.Fail($"Equipment ability fact contract regression crashed: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment ability fact contract regression"));
    }

    // EA-F02: null and empty groups pass, empty negate fails, all/any combine non-empty
    // leaves; an unknown mode fails in reactions but is treated as all by availability (B†).
    private void TestEmptyGroupsAndModes()
    {
        AssertBoth(null, true, true, "null group");
        foreach (string mode in new[] { "", "all", "any" })
        {
            AssertBoth(Group(mode), true, true, $"空组 mode=\"{mode}\"");
            AssertBoth(Group(mode, negate: true), false, false, $"空组 mode=\"{mode}\" negate");
        }
        AssertBoth(Group("all", false, TrueLeaf(), FalseLeaf()), false, false, "all[真,假]");
        AssertBoth(Group("any", false, TrueLeaf(), FalseLeaf()), true, true, "any[真,假]");
        AssertBoth(
            Group("xor", false, TrueLeaf()),
            false,
            true,
            "B† 未知 mode=xor：reaction 失败，availability 按 all 处理"
        );
        AssertBoth(
            new EquipmentConditionGroupDefinition
            {
                Mode = "all",
                Conditions = new[] { TrueLeaf() },
                Groups = new[] { Group("any", false, FalseLeaf(), TrueLeaf()) },
            },
            true,
            true,
            "all[真] 含 any[假,真] 子组"
        );
        AssertBoth(
            new EquipmentConditionGroupDefinition
            {
                Mode = "all",
                Negate = true,
                Conditions = new[] { TrueLeaf() },
                Groups = new[] { Group("any", false, FalseLeaf()) },
            },
            true,
            true,
            "negate(all[真] 含 any[假]) 最后取反"
        );
    }

    // EA-F03 (stage 1 read order): the shared condition walk reads every leaf in authored
    // order, conditions before child groups, without short-circuiting, under both mode
    // policies. Outer leaves are F and an unreadable leaf (false until stage 3b adds U);
    // the any child holds P and another unreadable leaf. An unknown mode under the reaction
    // policy fails before reading any leaf.
    private void TestEvaluationReadOrder()
    {
        CompareFactConditionPayloadDefinition outerFail = new();
        CompareFactConditionPayloadDefinition outerMissing = new();
        CompareFactConditionPayloadDefinition childPass = new();
        CompareFactConditionPayloadDefinition childMissing = new();
        var leafResults = new Dictionary<CompareFactConditionPayloadDefinition, (int Index, bool Passed)>
        {
            [outerFail] = (0, false),
            [outerMissing] = (1, false),
            [childPass] = (2, true),
            [childMissing] = (3, false),
        };
        EquipmentConditionGroupDefinition child = new()
        {
            Mode = "any",
            Conditions = new[] { RecordedLeaf(childPass), RecordedLeaf(childMissing) },
        };

        foreach (
            EquipmentConditionUnknownModePolicy policy in new[]
            {
                EquipmentConditionUnknownModePolicy.FailGroup,
                EquipmentConditionUnknownModePolicy.CombineAsAll,
            }
        )
        {
            foreach ((string mode, bool expected) in new[] { ("all", false), ("any", true) })
            {
                EquipmentConditionGroupDefinition outer = new()
                {
                    Mode = mode,
                    Conditions = new[] { RecordedLeaf(outerFail), RecordedLeaf(outerMissing) },
                    Groups = new[] { child },
                };
                var leaf = new RecordingLeafEvaluator(leafResults, new List<int>());
                bool passed = EquipmentAbilityConditionRules.GroupPasses(outer, policy, ref leaf);
                _test.Eq(passed, expected, $"{policy} 外层 {mode}：结果。");
                _test.Eq(
                    string.Join(",", leaf.ReadOrder),
                    "0,1,2,3",
                    $"{policy} 外层 {mode}：完整按序读取，先 conditions 后子组。"
                );
            }
        }

        EquipmentConditionGroupDefinition unknownMode = new()
        {
            Mode = "xor",
            Conditions = new[] { RecordedLeaf(childPass) },
        };
        var reactionLeaf = new RecordingLeafEvaluator(leafResults, new List<int>());
        _test.False(
            EquipmentAbilityConditionRules.GroupPasses(
                unknownMode,
                EquipmentConditionUnknownModePolicy.FailGroup,
                ref reactionLeaf
            ),
            "B† reaction 策略下未知 mode 失败。"
        );
        _test.Eq(reactionLeaf.ReadOrder.Count, 0, "B† reaction 策略下未知 mode 不读取叶子。");
        var availabilityLeaf = new RecordingLeafEvaluator(leafResults, new List<int>());
        _test.True(
            EquipmentAbilityConditionRules.GroupPasses(
                unknownMode,
                EquipmentConditionUnknownModePolicy.CombineAsAll,
                ref availabilityLeaf
            ),
            "B† availability/overlay 策略下未知 mode 按 all 组合。"
        );
        _test.Eq(string.Join(",", availabilityLeaf.ReadOrder), "2", "按 all 组合时读取叶子。");
    }

    // Shared comparison and arithmetic owned by EquipmentAbilityConditionRules; the
    // production HP and state values are covered through both evaluators in EA-F04.
    private void TestSharedComparisonAndArithmetic()
    {
        foreach ((string compare, bool expected) in new[]
        {
            ("lte", true), ("lt", false), ("gte", true), ("gt", false), ("eq", true), ("ne", false), ("", false),
        })
        {
            _test.Eq(
                EquipmentAbilityConditionRules.CompareInt(5, compare, 5),
                expected,
                $"CompareInt 5 {compare} 5。"
            );
        }
        _test.True(EquipmentAbilityConditionRules.CompareInt(4, "lt", 5), "CompareInt 4 lt 5。");
        _test.True(EquipmentAbilityConditionRules.CompareInt(6, "gt", 5), "CompareInt 6 gt 5。");

        StringName[] tags = { "ash", "night" };
        _test.True(EquipmentAbilityConditionRules.SetContains(tags, "night"), "contains 命中。");
        _test.False(EquipmentAbilityConditionRules.SetContains(tags, "dawn"), "contains 未命中。");
        _test.False(EquipmentAbilityConditionRules.SetContains(tags, ""), "contains 空值失败。");
        _test.False(EquipmentAbilityConditionRules.SetContains(null, "ash"), "contains 缺集合失败。");
        _test.True(EquipmentAbilityConditionRules.StringNamesEqual("melee", "melee"), "eq 相同名。");
        _test.False(EquipmentAbilityConditionRules.StringNamesEqual("", ""), "eq 两侧空值失败。");

        _test.Eq(EquipmentAbilityConditionRules.HpPercentBp(5, 0), 10000, "max HP 下界 1 后钳制到 10000。");
        _test.Eq(EquipmentAbilityConditionRules.HpPercentBp(-5, 100), 0, "负 HP 钳制到 0。");

        _test.Eq(AggregateFact("", 0, 7), 7, "空 aggregation 保留原值。");
        _test.Eq(AggregateFact("value", 0, 7), 7, "value 保留原值。");
        _test.Eq(AggregateFact("floor_div", 2, 7), 3, "floor_div 2 向下取整。");
        _test.Eq(AggregateFact("floor_div", 0, 7), 7, "floor_div 除数下界 1。");
        _test.Eq(AggregateFact("value", 0, -4), 0, "负原值读作 0。");
        _test.Eq(
            AggregateFact("value", 0, (long)int.MaxValue + 9),
            int.MaxValue,
            "超出 int 时钳制到 int.MaxValue。"
        );
    }

    private static int AggregateFact(string aggregation, int intLiteral, long rawValue) =>
        EquipmentAbilityConditionRules.ApplyFactIntAggregation(
            new EquipmentAbilityFactQueryDefinition
            {
                QueryKind = "fact",
                FactId = "equipment_ability_state",
                Aggregation = aggregation,
                IntLiteral = intLiteral,
            },
            rawValue
        );

    private static EquipmentAbilityConditionDefinition RecordedLeaf(
        CompareFactConditionPayloadDefinition payload
    ) =>
        new()
        {
            ConditionId = "condition.recorded",
            Kind = "compare_fact",
            PayloadDefinition = payload,
        };

    private readonly struct RecordingLeafEvaluator : IEquipmentConditionLeafEvaluator
    {
        private readonly Dictionary<CompareFactConditionPayloadDefinition, (int Index, bool Passed)> _results;

        internal RecordingLeafEvaluator(
            Dictionary<CompareFactConditionPayloadDefinition, (int Index, bool Passed)> results,
            List<int> readOrder
        )
        {
            _results = results;
            ReadOrder = readOrder;
        }

        internal List<int> ReadOrder { get; }

        public bool CompareFact(CompareFactConditionPayloadDefinition payload)
        {
            (int index, bool passed) = _results[payload];
            ReadOrder.Add(index);
            return passed;
        }

        public bool HasStatus(HasStatusConditionPayloadDefinition payload) => false;

        public bool HasEquipmentTag(HasEquipmentTagConditionPayloadDefinition payload) => false;
    }

    // EA-F04: the shared facts read the same normal values in reactions, granted availability
    // and the mitigation-tier query; a mismatching literal fails on all three.
    private void TestSharedFactNormalValues()
    {
        AssertFactEquals(
            "hp_percent_bp 25/100",
            fixture => fixture.SetHp(25, 100),
            IntFact("hp_percent_bp"),
            2500
        );
        AssertFactEquals(
            "hp_percent_bp 1/3",
            fixture => fixture.SetHp(1, 3),
            IntFact("hp_percent_bp"),
            3333
        );
        AssertFactEquals(
            "hp_percent_bp 0/100",
            fixture => fixture.SetHpExact(0, 100),
            IntFact("hp_percent_bp"),
            0
        );
        AssertFactEquals(
            "hp_percent_bp 150/100 上限钳制",
            fixture => fixture.SetHpExact(150, 100),
            IntFact("hp_percent_bp"),
            10000
        );
        AssertFactEquals(
            "summoned_unit_count 全场（每个诱饵只破坏一个过滤条件）",
            fixture =>
            {
                fixture.AddSummon("crow_1", new Vector2I(6, 1), alive: true);
                fixture.AddSummon("crow_2", new Vector2I(6, 2), alive: true);
                fixture.AddSummon("decoy_dead", new Vector2I(6, 3), alive: false);
                fixture.AddSummon("decoy_source", new Vector2I(6, 4), alive: true, owner: fixture.Target);
                fixture.AddSummon("decoy_instance", new Vector2I(7, 1), alive: true, instanceId: "eq_other");
                fixture.AddSummon("decoy_binding", new Vector2I(7, 2), alive: true, bindingId: "binding.other");
                fixture.AddSummon("decoy_state", new Vector2I(7, 3), alive: true, stateKey: "other_state");
            },
            new EquipmentAbilityFactQueryDefinition
            {
                QueryKind = "fact",
                FactId = "summoned_unit_count",
                Subject = "source",
                BindingId = BindingId,
                StateKey = SummonStateKey,
                ValueKind = "int",
                IntLiteral = 0,
            },
            2
        );
        AssertFactEquals(
            "current_tu 37",
            fixture => fixture.State.timeline.current_tu = 37,
            IntFact("current_tu"),
            37
        );
        AssertFactEquals(
            "status_stacks 3",
            fixture => fixture.GiveStatus(fixture.Holder, "fact_stack", 3, fixture.Holder),
            IntFact("status_stacks", statusId: "fact_stack"),
            3
        );
        AssertFactEquals(
            "source_status_total_stacks 无明细两来源 2+3",
            fixture =>
            {
                fixture.GiveStatus(fixture.Target, "fact_brand", 2, fixture.Holder);
                fixture.GiveStatus(fixture.Bystander, "fact_brand", 3, fixture.Holder);
                fixture.GiveStatus(fixture.Holder, "fact_brand", 4, fixture.Target);
            },
            IntFact("source_status_total_stacks", statusId: "fact_brand"),
            5
        );
        AssertFactEquals(
            "equipment_ability_state per-battle 3",
            fixture => fixture.SetChargeState(3),
            new EquipmentAbilityFactQueryDefinition
            {
                QueryKind = "fact",
                FactId = "equipment_ability_state",
                Subject = "source",
                BindingId = BindingId,
                StateKey = ChargeStateKey,
                ValueKind = "int",
            },
            3
        );

        EquipmentConditionGroupDefinition ashTag = Group(
            "all",
            false,
            new EquipmentAbilityConditionDefinition
            {
                ConditionId = "condition.environment_ash",
                Kind = "compare_fact",
                PayloadDefinition = new CompareFactConditionPayloadDefinition
                {
                    Left = new EquipmentAbilityFactQueryDefinition
                    {
                        QueryKind = "fact",
                        FactId = "battle_environment_tag",
                        Subject = "source",
                        ValueKind = "string_name_set",
                    },
                    Compare = "contains",
                    Right = new EquipmentAbilityFactQueryDefinition
                    {
                        QueryKind = "literal",
                        ValueKind = "string_name",
                        StringNameLiteral = "ash",
                    },
                },
            }
        );
        AssertBoth(
            ashTag,
            true,
            true,
            "battle_environment_tag [ash,night] contains ash",
            fixture => fixture.SetEnvironmentTags("ash", "night"),
            expectedMitigation: true
        );
        AssertBoth(
            ashTag,
            false,
            false,
            "battle_environment_tag [night] contains ash",
            fixture => fixture.SetEnvironmentTags("night"),
            expectedMitigation: false
        );
    }

    // B† (stage 1 keeps, stage 3b replaces with Unavailable on both sides): without an
    // attribute snapshot the reaction reads max HP as 1, so HP 100 clamps to 10000bp,
    // while granted availability fails the same condition.
    private void TestMissingAttributeSnapshotDivergence()
    {
        AssertBoth(
            Group("all", false, Compare(IntFact("hp_percent_bp"), "eq", 10000)),
            true,
            false,
            "B† hp_percent_bp 无属性快照：reaction 按 max=1 钳制为 10000，availability 失败",
            fixture => fixture.Holder.attribute_snapshot = null
        );
    }

    // EA-F09: each action condition re-reads live state written by earlier actions.
    private void TestLaterActionsReadCurrentState()
    {
        EquipmentAbilityActionDefinition addStacks = Action(
            "action.live.add",
            ApplyStatus("fact_live", stackDelta: 2),
            condition: null
        );
        EquipmentAbilityActionDefinition markWhenTwo = Action(
            "action.live.mark",
            ApplyStatus(PassMarkerStatusId, stackDelta: 1),
            condition: Group(
                "all",
                false,
                Compare(IntFact("status_stacks", statusId: "fact_live"), "eq", 2)
            )
        );

        using (FactFixture fixture = FactFixture.Create(new[] { addStacks, markWhenTwo }, null))
        {
            fixture.AfterHit();
            _test.True(
                fixture.Stacks(fixture.Holder, "fact_live") == 2
                    && fixture.Stacks(fixture.Holder, PassMarkerStatusId) == 1,
                "后一个 action 的 condition 应读到前一个 action 刚施加的 2 层。"
            );
        }

        using (FactFixture fixture = FactFixture.Create(new[] { markWhenTwo, addStacks }, null))
        {
            fixture.AfterHit();
            _test.True(
                fixture.Stacks(fixture.Holder, "fact_live") == 2
                    && fixture.Stacks(fixture.Holder, PassMarkerStatusId) == 0,
                "交换顺序后先求值的 condition 读到 0 层，不应执行。"
            );
        }
    }

    private void AssertFactEquals(
        string label,
        Action<FactFixture> arrange,
        EquipmentAbilityFactQueryDefinition fact,
        int expected
    )
    {
        AssertBoth(
            Group("all", false, Compare(fact, "eq", expected)),
            true,
            true,
            $"{label} == {expected}",
            arrange,
            expectedMitigation: true
        );
        AssertBoth(
            Group("all", false, Compare(fact, "eq", expected + 1)),
            false,
            false,
            $"{label} != {expected + 1}",
            arrange,
            expectedMitigation: false
        );
    }

    // expectedMitigation, when set, also checks the mitigation-tier query: a passing
    // condition must yield exactly one tier, a failing one none.
    private void AssertBoth(
        EquipmentConditionGroupDefinition group,
        bool expectedReaction,
        bool expectedAvailability,
        string label,
        Action<FactFixture> arrange = null,
        bool? expectedMitigation = null
    )
    {
        EquipmentAbilityActionDefinition mark = Action(
            "action.fact_contract.mark",
            ApplyStatus(PassMarkerStatusId, stackDelta: 1),
            condition: group
        );
        using FactFixture fixture = FactFixture.Create(new[] { mark }, group);
        arrange?.Invoke(fixture);
        fixture.AfterHit();
        bool reactionPassed = fixture.Stacks(fixture.Holder, PassMarkerStatusId) > 0;
        bool available = fixture.IsGrantAvailable(out StringName reason);
        _test.Eq(reactionPassed, expectedReaction, $"{label}：reaction 求值。");
        _test.Eq(available, expectedAvailability, $"{label}：availability 求值。 reason={reason}");
        if (expectedMitigation is bool mitigation)
        {
            IReadOnlyList<BattleEquipmentAbilityMitigationTierResult> tiers = fixture.CollectMitigationTiers();
            bool exactlyOne = tiers.Count == 1 && tiers[0].ActionId == MitigationActionId;
            _test.True(
                mitigation ? exactlyOne : tiers.Count == 0,
                $"{label}：CollectMitigationTiers 求值，预期 {(mitigation ? "恰 1 个" : "0 个")} tier。 count={tiers.Count}"
            );
        }
    }

    private static EquipmentConditionGroupDefinition Group(
        string mode,
        bool negate = false,
        params EquipmentAbilityConditionDefinition[] conditions
    ) =>
        new() { Mode = mode, Negate = negate, Conditions = conditions };

    private static EquipmentAbilityConditionDefinition TrueLeaf() =>
        Compare(IntFact("hp_percent_bp"), "gte", 0);

    private static EquipmentAbilityConditionDefinition FalseLeaf() =>
        Compare(IntFact("hp_percent_bp"), "gte", 20000);

    private static EquipmentAbilityConditionDefinition Compare(
        EquipmentAbilityFactQueryDefinition left,
        string compare,
        int literal
    ) =>
        new()
        {
            ConditionId = $"condition.{left.FactId}.{compare}.{literal}",
            Kind = "compare_fact",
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

    private static EquipmentAbilityFactQueryDefinition IntFact(string factId, string statusId = "") =>
        new()
        {
            QueryKind = "fact",
            FactId = factId,
            Subject = "source",
            StatusId = statusId,
            ValueKind = "int",
        };

    private static EquipmentAbilityActionDefinition Action(
        string actionId,
        ApplyStatusActionPayloadDefinition payload,
        EquipmentConditionGroupDefinition condition
    ) =>
        new()
        {
            ActionId = actionId,
            Kind = "apply_status",
            PayloadDefinition = payload,
            ConditionGroup = condition,
        };

    private static ApplyStatusActionPayloadDefinition ApplyStatus(string statusId, int stackDelta) =>
        new()
        {
            TargetSelector = "source",
            StatusId = statusId,
            DurationTu = 600,
            StackDelta = stackDelta,
            StackBehavior = "add",
            StackLimit = 64,
        };

    private sealed class FactFixture : IDisposable
    {
        private readonly BattleEquipmentAbilitySourceState _source;
        private readonly Dictionary<StringName, EquipmentAbilityBindingDefinition> _index;

        private FactFixture(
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
        private EquipmentAbilityBindingDefinition Binding => _index[BindingId];

        internal static FactFixture Create(
            EquipmentAbilityActionDefinition[] actions,
            EquipmentConditionGroupDefinition availability
        )
        {
            var binding = new EquipmentAbilityBindingDefinition
            {
                BindingId = BindingId,
                TraitId = "trait.fact_contract",
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.fact_contract",
                        Trigger = EquipmentAbilityTriggerKind.OnHit,
                        Timing = EquipmentAbilityTimingKind.AfterHit,
                        Actions = actions,
                    },
                    // Damage query lane: the availability group gates one fire mitigation tier.
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.fact_contract.tier",
                        Trigger = EquipmentAbilityTriggerKind.OnDamageRoll,
                        Timing = EquipmentAbilityTimingKind.BeforeDamage,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = MitigationActionId,
                                Kind = BattleEquipmentAbilityRuntimeService.ActionKindGrantMitigationTier,
                                PayloadDefinition = new GrantMitigationTierActionPayloadDefinition
                                {
                                    TargetSelector = "holder",
                                    MitigationTier = "half",
                                    DamageTags = new StringName[] { "fire" },
                                },
                                ConditionGroup = availability,
                            },
                        },
                    },
                },
                GrantedActions = new[]
                {
                    new EquipmentGrantedActionDefinition
                    {
                        GrantedActionId = GrantId,
                        GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = "fact_contract_skill",
                        AvailabilityConditions = availability,
                    },
                },
                StateSchemas = new[]
                {
                    new EquipmentAbilityStateSchemaDefinition
                    {
                        StateKey = ChargeStateKey,
                        OwnerScope = "unit",
                        ValueKind = "int",
                        ResetTiming = "per_battle",
                    },
                },
            };
            var index = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [binding.BindingId] = binding,
            };
            var runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: index);

            BattleUnitState holder = Unit("fact_holder", "heroes", new Vector2I(1, 1));
            BattleUnitState target = Unit("fact_target", "enemies", new Vector2I(2, 1));
            BattleUnitState bystander = Unit("fact_bystander", "enemies", new Vector2I(4, 3));
            BattleState state = BattleTestFixture.BuildFlatState(
                "equipment_fact_contract",
                new Vector2I(8, 6)
            );
            BattleTestFixture.InstallUnits(state, new[] { holder }, new[] { target, bystander });
            runtime.SetupStateForTests(state);
            var source = new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "projected:eq_fact_contract",
                EquipmentDefId = "item.test.fact_contract",
                SourceEquipmentInstanceId = "eq_fact_contract",
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { binding.BindingId },
            };
            holder.ReplaceEquipmentAbilityProjectionTyped(
                new[] { source },
                temporalProgressModifiers: null
            );
            return new FactFixture(runtime, state, holder, target, bystander, source, index);
        }

        internal void AfterHit()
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
        }

        internal bool IsGrantAvailable(out StringName reason) =>
            EquipmentAbilityUsageRuntime.IsAvailableForGrant(
                Holder,
                new BattleEquipmentAbilitySourceReadView(_source),
                Binding,
                Binding.GrantedActions[0],
                0,
                State,
                _index,
                new Dictionary<StringName, ItemDefinition>(),
                out reason
            );

        // The holder is the damage target; the condition's "source" subject still resolves
        // to the holder because the query passes it as the evaluator's source unit.
        internal IReadOnlyList<BattleEquipmentAbilityMitigationTierResult> CollectMitigationTiers() =>
            Runtime._equipment_ability_runtime_service.DamageQuery.CollectMitigationTiers(
                new BattleEquipmentAbilityMitigationTierContext
                {
                    SourceUnit = Target,
                    TargetUnit = Holder,
                    BattleState = State,
                    SkillId = "fact_contract_fire",
                    DamageTag = "fire",
                    DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
                }
            );

        internal void SetHp(int hp, int hpMax)
        {
            Holder.attribute_snapshot.SetValue(AttributeService.HP_MAX, hpMax);
            Holder.SetCurrentHp(hp);
        }

        // Writes the raw resource value so the fact formula, not the setter, owns clamping.
        internal void SetHpExact(int hp, int hpMax)
        {
            Holder.attribute_snapshot.SetValue(AttributeService.HP_MAX, hpMax);
            Holder.WithCombatResourcesForTestExact(hp: hp);
        }

        internal void AddSummon(
            string unitId,
            Vector2I coord,
            bool alive,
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
            summon.ai_blackboard.summon_binding_id = bindingId ?? BindingId;
            summon.ai_blackboard.summon_state_key = stateKey ?? SummonStateKey;
            State.SetUnit(summon);
            State.ally_unit_ids.Add(summon.unit_id);
        }

        internal void SetEnvironmentTags(params string[] tags)
        {
            var names = new List<StringName>();
            foreach (string tag in tags)
                names.Add(tag);
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(names, 0));
        }

        internal void SetChargeState(int value)
        {
            StringName chargeKey = BattleEquipmentAbilityStateResolver.BuildBindingStateChargeKey(
                new BattleEquipmentAbilitySourceReadView(_source),
                Binding,
                ChargeStateKey
            );
            Holder.SetPerBattleChargeTyped(chargeKey, value);
        }

        internal void GiveStatus(
            BattleUnitState unit,
            string statusId,
            int stacks,
            BattleUnitState statusSource
        )
        {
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
        }

        internal int Stacks(BattleUnitState unit, string statusId) =>
            unit.GetStatusEffect(statusId)?.stacks ?? 0;

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
        }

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
            unit.attribute_snapshot.SetValue("agility", 10);
            return unit;
        }
    }
}
