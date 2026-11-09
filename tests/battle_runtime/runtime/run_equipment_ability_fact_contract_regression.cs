using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Fact and condition contracts of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md.
// Every condition is evaluated through both production evaluators: the reaction path
// (BattleEquipmentAbilityConditionEvaluator via ResolveAfterHit) and granted availability
// (EquipmentAbilityUsageRuntime.IsAvailableForGrant). EA-F04 additionally reads the same
// condition through the damage query lane (DamageQuery.CollectMitigationTiers), where the
// holder is the damage target. Stage 3b cases live in two partials, named outside the
// run_*.cs runner glob: EquipmentAbilityFactContractStage3bSemantics.cs uses only the bool
// entry points (its cases failed on the pre-3b evaluators) and
// EquipmentAbilityFactContractStage3bTyped.cs reads Pass/Fail/Unavailable.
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
            TestEvaluationAndDiagnosticOrder();
            TestTriStateTruthTable();
            TestSharedComparisonAndArithmetic();
            TestSharedFactNormalValues();
            TestLaterActionsReadCurrentState();
            RunStage3bSemanticsCases();
            RunStage3bTypedCases();
            TestBoolLiteralReadsItsBoolField();
            TestAttackCheckSkillIdentity();
        }
        catch (Exception exception)
        {
            _test.Fail($"Equipment ability fact contract regression crashed: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment ability fact contract regression"));
    }

    // EA-F02: null and empty groups pass, empty negate fails, all/any combine non-empty
    // leaves. An unknown mode (publishing rejects it; only programmatic definitions reach
    // the runtime) is Unavailable in both domains; before stage 3b availability combined it
    // as all.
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
            false,
            "未知 mode=xor：两侧均 Unavailable 并阻止"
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

    // EA-F03: the shared condition walk reads every leaf in authored order, conditions
    // before child groups, without short-circuiting even once the result is decided. Outer
    // leaves are a deciding value and U(missing-a); the any child holds another value and
    // U(missing-b). Diagnostics keep authored order; an Unavailable result takes the first
    // unreadable input as its primary reason. An unknown mode still reads its leaves.
    private void TestEvaluationAndDiagnosticOrder()
    {
        CompareFactConditionPayloadDefinition outerDecided = new();
        CompareFactConditionPayloadDefinition outerMissing = new();
        CompareFactConditionPayloadDefinition childDecided = new();
        CompareFactConditionPayloadDefinition childMissing = new();

        foreach (
            (string mode, EquipmentConditionResult outerLeaf, EquipmentConditionResult childLeaf, EquipmentConditionOutcome expected, string label) in new[]
            {
                ("all", EquipmentConditionResult.Fail, EquipmentConditionResult.Pass, EquipmentConditionOutcome.Fail, "F 决定 all"),
                ("any", EquipmentConditionResult.Fail, EquipmentConditionResult.Pass, EquipmentConditionOutcome.Pass, "子组 P 决定 any"),
                ("all", EquipmentConditionResult.Pass, EquipmentConditionResult.Fail, EquipmentConditionOutcome.Unavailable, "all 无确定 F"),
                ("any", EquipmentConditionResult.Fail, EquipmentConditionResult.Fail, EquipmentConditionOutcome.Unavailable, "any 无确定 P"),
            }
        )
        {
            var leafResults = new Dictionary<CompareFactConditionPayloadDefinition, (int Index, EquipmentConditionResult Result)>
            {
                [outerDecided] = (0, outerLeaf),
                [outerMissing] = (1, EquipmentConditionResult.Unavailable("missing-a")),
                [childDecided] = (2, childLeaf),
                [childMissing] = (3, EquipmentConditionResult.Unavailable("missing-b")),
            };
            EquipmentConditionGroupDefinition outer = new()
            {
                Mode = mode,
                Conditions = new[] { RecordedLeaf(outerDecided), RecordedLeaf(outerMissing) },
                Groups = new[]
                {
                    new EquipmentConditionGroupDefinition
                    {
                        Mode = "any",
                        Conditions = new[] { RecordedLeaf(childDecided), RecordedLeaf(childMissing) },
                    },
                },
            };
            var leaf = new RecordingLeafEvaluator(leafResults, new List<int>());
            var diagnostics = new List<EquipmentConditionDiagnostic>();
            EquipmentConditionResult result = EquipmentAbilityConditionRules.Evaluate(outer, ref leaf, diagnostics);
            _test.Eq(result.Outcome, expected, $"外层 {mode}（{label}）：结果。");
            _test.Eq(string.Join(",", leaf.ReadOrder), "0,1,2,3", $"外层 {mode}（{label}）：完整按序读取，先 conditions 后子组。");
            _test.Eq(
                string.Join(";", diagnostics.Select(diagnostic => $"{diagnostic.Reason}@{diagnostic.Path}")),
                "missing-a@conditions/1/payload;missing-b@groups/0/conditions/1/payload",
                $"外层 {mode}（{label}）：诊断按 authored 顺序并带组内路径。"
            );
            if (expected == EquipmentConditionOutcome.Unavailable)
            {
                _test.Eq(result.Reason, "missing-a", $"外层 {mode}（{label}）：主原因取首个不可读取项。");
                _test.Eq(result.Path, "conditions/1/payload", $"外层 {mode}（{label}）：主原因路径。");
            }
        }

        var unknownResults = new Dictionary<CompareFactConditionPayloadDefinition, (int Index, EquipmentConditionResult Result)>
        {
            [childDecided] = (0, EquipmentConditionResult.Pass),
        };
        var unknownLeaf = new RecordingLeafEvaluator(unknownResults, new List<int>());
        EquipmentConditionResult unknown = EquipmentAbilityConditionRules.Evaluate(
            new EquipmentConditionGroupDefinition
            {
                Mode = "xor",
                Negate = true,
                Conditions = new[] { RecordedLeaf(childDecided) },
            },
            ref unknownLeaf
        );
        _test.Eq(unknown.Outcome, EquipmentConditionOutcome.Unavailable, "未知 mode 为 Unavailable，negate 不改变。");
        _test.Eq(unknown.Reason, EquipmentAbilityConditionRules.ReasonUnknownMode, "未知 mode 的原因码。");
        _test.Eq(string.Join(",", unknownLeaf.ReadOrder), "0", "未知 mode 仍读取其叶子。");
    }

    // EA-F01: complete three-valued truth table for two-leaf all/any, negate, and the same
    // pairs nested as a child group under an outer all/any/negate.
    private void TestTriStateTruthTable()
    {
        var values = new (char Name, EquipmentConditionResult Result)[]
        {
            ('P', EquipmentConditionResult.Pass),
            ('F', EquipmentConditionResult.Fail),
            ('U', EquipmentConditionResult.Unavailable("u")),
        };
        const string all = "P,F,U,F,F,F,U,F,U";
        const string any = "P,P,P,P,F,U,P,U,U";
        foreach ((string mode, string expected) in new[] { ("all", all), ("any", any) })
        {
            var actual = new List<string>();
            var nestedActual = new List<string>();
            foreach ((char _, EquipmentConditionResult first) in values)
            {
                foreach ((char _, EquipmentConditionResult second) in values)
                {
                    actual.Add(OutcomeName(EvaluatePair(mode, first, second, nested: false)));
                    nestedActual.Add(OutcomeName(EvaluatePair(mode, first, second, nested: true)));
                }
            }
            _test.Eq(string.Join(",", actual), expected, $"二叶 {mode} 真值表（PP,PF,PU,FP,FF,FU,UP,UF,UU）。");
            _test.Eq(string.Join(",", nestedActual), expected, $"二叶 {mode} 作为子组时结果不变。");
        }
        foreach ((char name, EquipmentConditionResult result) in values)
        {
            EquipmentConditionResult negated = EvaluateSingle(result, negate: true);
            _test.Eq(OutcomeName(negated), name switch { 'P' => "F", 'F' => "P", _ => "U" }, $"negate {name}。");
        }
        // Outer negate over a child any[F,U] (U) stays U; over all[P,P] fails.
        _test.Eq(OutcomeName(EvaluatePair("any", values[1].Result, values[2].Result, nested: true, outerNegate: true)), "U", "negate(any[F,U]) 仍为 U。");
        _test.Eq(OutcomeName(EvaluatePair("all", values[0].Result, values[0].Result, nested: true, outerNegate: true)), "F", "negate(all[P,P]) 为 F。");
    }

    private EquipmentConditionResult EvaluatePair(
        string mode,
        EquipmentConditionResult first,
        EquipmentConditionResult second,
        bool nested,
        bool outerNegate = false
    )
    {
        CompareFactConditionPayloadDefinition a = new();
        CompareFactConditionPayloadDefinition b = new();
        var results = new Dictionary<CompareFactConditionPayloadDefinition, (int Index, EquipmentConditionResult Result)>
        {
            [a] = (0, first),
            [b] = (1, second),
        };
        EquipmentConditionGroupDefinition pair = new()
        {
            Mode = mode,
            Conditions = new[] { RecordedLeaf(a), RecordedLeaf(b) },
        };
        EquipmentConditionGroupDefinition group = nested
            ? new EquipmentConditionGroupDefinition { Mode = "all", Negate = outerNegate, Groups = new[] { pair } }
            : pair;
        var leaf = new RecordingLeafEvaluator(results, new List<int>());
        return EquipmentAbilityConditionRules.Evaluate(group, ref leaf);
    }

    private EquipmentConditionResult EvaluateSingle(EquipmentConditionResult value, bool negate)
    {
        CompareFactConditionPayloadDefinition a = new();
        var results = new Dictionary<CompareFactConditionPayloadDefinition, (int Index, EquipmentConditionResult Result)>
        {
            [a] = (0, value),
        };
        var leaf = new RecordingLeafEvaluator(results, new List<int>());
        return EquipmentAbilityConditionRules.Evaluate(
            new EquipmentConditionGroupDefinition { Mode = "all", Negate = negate, Conditions = new[] { RecordedLeaf(a) } },
            ref leaf
        );
    }

    private static string OutcomeName(EquipmentConditionResult result) =>
        result.Outcome switch
        {
            EquipmentConditionOutcome.Pass => "P",
            EquipmentConditionOutcome.Fail => "F",
            _ => "U",
        };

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
                FactId = EquipmentAbilityFactKind.EquipmentAbilityState,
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
            Kind = EquipmentAbilityConditionKind.CompareFact,
            PayloadDefinition = payload,
        };

    private readonly struct RecordingLeafEvaluator : IEquipmentConditionLeafEvaluator
    {
        private readonly Dictionary<CompareFactConditionPayloadDefinition, (int Index, EquipmentConditionResult Result)> _results;

        internal RecordingLeafEvaluator(
            Dictionary<CompareFactConditionPayloadDefinition, (int Index, EquipmentConditionResult Result)> results,
            List<int> readOrder
        )
        {
            _results = results;
            ReadOrder = readOrder;
        }

        internal List<int> ReadOrder { get; }

        public EquipmentConditionResult CompareFact(CompareFactConditionPayloadDefinition payload)
        {
            (int index, EquipmentConditionResult result) = _results[payload];
            ReadOrder.Add(index);
            return result;
        }

        public EquipmentConditionResult HasStatus(HasStatusConditionPayloadDefinition payload) =>
            EquipmentConditionResult.Fail;

        public EquipmentConditionResult HasEquipmentTag(HasEquipmentTagConditionPayloadDefinition payload) =>
            EquipmentConditionResult.Fail;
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
                FactId = EquipmentAbilityFactKind.SummonedUnitCount,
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
                FactId = EquipmentAbilityFactKind.EquipmentAbilityState,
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
                Kind = EquipmentAbilityConditionKind.CompareFact,
                PayloadDefinition = new CompareFactConditionPayloadDefinition
                {
                    Left = new EquipmentAbilityFactQueryDefinition
                    {
                        QueryKind = "fact",
                        FactId = EquipmentAbilityFactKind.BattleEnvironmentTag,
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

    // A value_kind=bool literal compares by its bool_literal (1/0). Before the fix both
    // evaluators read int_literal (0), so `is_opposing_faction eq true` only passed for
    // same-faction targets.
    private void TestBoolLiteralReadsItsBoolField()
    {
        AssertBoth(
            Group("all", false, CompareQueries(
                new EquipmentAbilityFactQueryDefinition
                {
                    QueryKind = "fact",
                    FactId = EquipmentAbilityFactKind.IsOpposingFaction,
                    Subject = "target",
                    ValueKind = "bool",
                },
                "eq",
                BoolLiteral(true)
            )),
            true,
            false,
            "is_opposing_faction(敌对) eq bool:true；availability 不支持该 fact"
        );
        AssertBoth(
            Group("all", false, CompareQueries(BoolLiteral(true), "eq", IntLiteralQuery(1))),
            true,
            true,
            "bool:true eq int:1"
        );
        AssertBoth(
            Group("all", false, CompareQueries(BoolLiteral(false), "eq", IntLiteralQuery(0))),
            true,
            true,
            "bool:false eq int:0"
        );
    }

    private static EquipmentAbilityConditionDefinition CompareQueries(
        EquipmentAbilityFactQueryDefinition left,
        string compare,
        EquipmentAbilityFactQueryDefinition right
    ) =>
        new()
        {
            ConditionId = $"condition.{left.FactId}.{compare}.query",
            Kind = EquipmentAbilityConditionKind.CompareFact,
            PayloadDefinition = new CompareFactConditionPayloadDefinition
            {
                Left = left,
                Compare = compare,
                Right = right,
            },
        };

    private static EquipmentAbilityFactQueryDefinition BoolLiteral(bool value) =>
        new() { QueryKind = "literal", ValueKind = "bool", BoolLiteral = value };

    private static EquipmentAbilityFactQueryDefinition IntLiteralQuery(int value) =>
        new() { QueryKind = "literal", ValueKind = "int", IntLiteral = value };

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

    private void TestAttackCheckSkillIdentity()
    {
        const string expectedSkill = "fact_attack_allowed";
        const string checkedStatus = "fact_checked_stacks";
        var condition = Group("all", false, new EquipmentAbilityConditionDefinition
        {
            ConditionId = "condition.attack_skill", Kind = EquipmentAbilityConditionKind.CompareFact,
            PayloadDefinition = new CompareFactConditionPayloadDefinition
            {
                Left = new EquipmentAbilityFactQueryDefinition
                    { QueryKind = "fact", FactId = EquipmentAbilityFactKind.SkillId, ValueKind = "string_name" },
                Compare = "eq",
                Right = new EquipmentAbilityFactQueryDefinition
                    { QueryKind = "literal", ValueKind = "string_name", StringNameLiteral = expectedSkill },
            },
        });
        foreach (bool gateReaction in new[] { true, false })
        {
            EquipmentConditionGroupDefinition reactionGate = gateReaction ? condition : null;
            EquipmentConditionGroupDefinition actionGate = gateReaction ? null : condition;
            var reactions = new[]
            {
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = "reaction.attack_query", Trigger = EquipmentAbilityTriggerKind.OnHit,
                    Timing = EquipmentAbilityTimingKind.BeforeHit, ConditionGroup = reactionGate,
                    Actions = new[]
                    {
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "action.skill_agility", Kind = EquipmentAbilityActionKind.AttackRollBonus, ConditionGroup = actionGate,
                            PayloadDefinition = new AttackRollBonusActionPayloadDefinition
                                { AttributeModifierId = "agility_modifier", TargetSelector = "target" },
                        },
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "action.skill_advantage", Kind = EquipmentAbilityActionKind.AttackRollAdvantage, ConditionGroup = actionGate,
                            PayloadDefinition = new AttackRollAdvantageActionPayloadDefinition
                                { Mode = "advantage", TargetSelector = "target" },
                        },
                    },
                },
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = "reaction.attack_checked", Trigger = EquipmentAbilityTriggerKind.OnAttackCheck,
                    Timing = EquipmentAbilityTimingKind.AfterAttackCheck, ConditionGroup = reactionGate,
                    Actions = new[]
                    {
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "action.skill_checked", Kind = EquipmentAbilityActionKind.ConsumeStatusStacks, ConditionGroup = actionGate,
                            PayloadDefinition = new ConsumeStatusStacksActionPayloadDefinition
                                { TargetSelector = "source", StatusId = checkedStatus, Count = 1 },
                        },
                    },
                },
            };
            using FactFixture fixture = FactFixture.Create(Array.Empty<EquipmentAbilityActionDefinition>(), null, reactions);
            fixture.Holder.attribute_snapshot.SetValue("agility_modifier", 7);
            fixture.GiveStatus(fixture.Holder, checkedStatus, 3, fixture.Holder);
            foreach (string skillId in new[] { expectedSkill, "fact_attack_other", "" })
            {
                var query = new BattleAttackCheckPolicyContext
                {
                    battle_state = fixture.State, attacker = fixture.Holder, target = fixture.Target,
                    skill_definition = skillId.Length == 0 ? null : TestSkillDefinitionProjection.BuildSkill(skillId),
                    check_route = "preview", delivery_kind = BattleAttackDeliveryKind.MeleeWeapon,
                };
                var modifiers = fixture.Runtime._equipment_ability_runtime_service.AttackCheckQuery
                    .CollectAttackRollModifierCandidates(query);
                bool match = skillId == expectedSkill;
                _test.Eq(modifiers.Count(m => m.applies_to == "attack_roll" && m.modifier_delta == 7), match ? 1 : 0,
                    $"skill_id {skillId} reactionGate={gateReaction}：敏捷加值只作用于指定技能。");
                _test.Eq(modifiers.Count(m => m.applies_to == "attack_advantage"), match ? 1 : 0,
                    $"skill_id {skillId} reactionGate={gateReaction}：ungated lane使用同一真实技能事实。");
                int before = fixture.Stacks(fixture.Holder, checkedStatus);
                fixture.Runtime._equipment_ability_runtime_service.ResolveAttackCheck(new BattleEquipmentAbilityAttackCheckContext
                {
                    SourceUnit = fixture.Holder, TargetUnit = fixture.Target, BattleState = fixture.State,
                    SkillId = skillId, AttackSucceeded = true,
                });
                _test.Eq(fixture.Stacks(fixture.Holder, checkedStatus), before - (match ? 1 : 0),
                    $"skill_id {skillId} reactionGate={gateReaction}：正式after_attack_check只消费匹配技能状态。");
            }
        }
        foreach (string laneId in new[] { "attack_roll_query.gated", "attack_roll_query.ungated", "attack_check" })
            _test.True(EquipmentAbilitySupportContract.Lanes.Single(lane => lane.LaneId == laneId)
                .CapturedEventFacts.Contains("skill_id"), $"{laneId}公开已经接通的skill_id事实。");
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

    private static EquipmentAbilityFactQueryDefinition IntFact(string factId, string statusId = "") =>
        new()
        {
            QueryKind = "fact",
            FactId = ParseTestFact(factId),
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
            Kind = EquipmentAbilityActionKind.ApplyStatus,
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
            EquipmentConditionGroupDefinition availability,
            EquipmentAbilityReactionDefinition[] replacementReactions = null
        )
        {
            var binding = new EquipmentAbilityBindingDefinition
            {
                BindingId = BindingId,
                TraitId = "trait.fact_contract",
                Reactions = replacementReactions ?? new[]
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
                                Kind = EquipmentAbilityActionKind.GrantMitigationTier,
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
            StringName chargeKey = EquipmentAbilityStateRules.BuildBindingStateChargeKey(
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

    private static EquipmentAbilityFactKind ParseTestFact(string factId) =>
        EquipmentAbilityKindWire.TryParseFact(factId, out EquipmentAbilityFactKind fact)
            ? fact
            : throw new ArgumentException($"Unknown fact '{factId}'.");
}
