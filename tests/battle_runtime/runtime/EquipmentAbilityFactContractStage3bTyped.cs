using System;
using System.Collections.Generic;
using Godot;

// Stage 3b typed condition results of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md.
// Reaction results come from BattleEquipmentAbilityConditionEvaluator.EvaluateConditionGroup
// with an explicit fact context; availability results from
// EquipmentAbilityUsageRuntime.EvaluateAvailabilityConditions with explicit battle state and
// catalogs. Only Pass enables; Fail and Unavailable both block but stay distinguishable.
public partial class run_equipment_ability_fact_contract_regression
{
    private void RunStage3bTypedCases()
    {
        TestMissingContextIsNotZero();
        TestEventTuPrecedesInjectedStateWithoutGlobalFallback();
        TestNearbyCountsUseExplicitFallback();
        TestDamageQueryFallbackBoundary();
        TestSummonAnchorIsResolvedPerReadAndNeverWidened();
        TestStatusPresenceAndUnavailableSubject();
        TestEquipmentTagDependenciesAndExistence();
    }

    private void TestDamageQueryFallbackBoundary()
    {
        EquipmentAbilityReactionDefinition[] Reactions(EquipmentConditionGroupDefinition condition) => new[]
        {
            new EquipmentAbilityReactionDefinition
            {
                ReactionId = "reaction.fact_query_fallback",
                Trigger = EquipmentAbilityTriggerKind.OnDamageRoll,
                Timing = EquipmentAbilityTimingKind.BeforeDamage,
                Actions = new[]
                {
                    new EquipmentAbilityActionDefinition
                    {
                        ActionId = "action.fact_query_fallback",
                        Kind = EquipmentAbilityActionKind.DamageReduction,
                        ConditionGroup = condition,
                        PayloadDefinition = new DamageReductionActionPayloadDefinition
                        {
                            TargetSelector = "holder",
                            Amount = 2,
                            DamageTags = new StringName[] { "fire" },
                        },
                    },
                },
            },
        };
        int Count(FactFixture fixture, BattleUnitState attacker, BattleUnitState holder, BattleState state) =>
            fixture.Runtime.GetEquipmentAbilityRuntimeService().DamageQuery.CollectDamageReductions(
                new BattleEquipmentAbilityDamageReductionContext
                {
                    SourceUnit = attacker,
                    TargetUnit = holder,
                    BattleState = state,
                    DamageTag = "fire",
                }
            ).Count;

        var nearby = SemanticsGroup(false, SemanticsCompare(new EquipmentAbilityFactQueryDefinition
        {
            QueryKind = "fact",
            FactId = EquipmentAbilityFactKind.NearbyEnemyCount,
            Subject = "source",
            ValueKind = "int",
            IntLiteral = 2,
        }, "eq", 1));
        using (FactFixture fixture = FactFixture.Create(Array.Empty<EquipmentAbilityActionDefinition>(), null, Reactions(nearby)))
        {
            _test.Eq(Count(fixture, fixture.Target, fixture.Holder, null), 1, "DamageQuery：附近敌人数从 fallback 战场读取。");
            BattleDamagePreviewWorkingSet detached = BattleDamagePreviewWorkingSet.CreateDetached(fixture.Target, fixture.Holder, fixture.State);
            try
            {
                detached.SourcePreview.SetAnchorCoord(new Vector2I(6, 5));
                _test.Eq(Count(fixture, detached.SourcePreview, detached.TargetPreview, detached.BattleState), 0, "DamageQuery：detached 主战场优先于 live fallback。");
            }
            finally
            {
                BattleTestFixture.DisposeBattleState(detached.BattleState);
            }
        }

        var currentTu = SemanticsGroup(false, SemanticsCompare(SemanticsIntFact("current_tu"), "eq", 0));
        using (FactFixture fixture = FactFixture.Create(Array.Empty<EquipmentAbilityActionDefinition>(), null, Reactions(currentTu)))
            _test.Eq(Count(fixture, fixture.Target, fixture.Holder, null), 0, "DamageQuery：fallback 不提供 current_tu 共享事实。");
    }

    private void TestNearbyCountsUseExplicitFallback()
    {
        using SemanticsFixture live = SemanticsFixture.Create(null);
        using SemanticsFixture detached = SemanticsFixture.Create(null);
        live.AddSummon("nearby_ally", new Vector2I(1, 2));
        detached.Target.SetAnchorCoord(new Vector2I(6, 4));

        EquipmentConditionGroupDefinition Count(EquipmentAbilityFactKind fact, int expected) =>
            SemanticsGroup(false, SemanticsCompare(new EquipmentAbilityFactQueryDefinition
            {
                QueryKind = "fact",
                FactId = fact,
                Subject = "source",
                ValueKind = "int",
                IntLiteral = 2,
            }, "eq", expected));

        foreach (EquipmentAbilityFactKind fact in new[]
        {
            EquipmentAbilityFactKind.NearbyAllyCount,
            EquipmentAbilityFactKind.NearbyEnemyCount,
        })
        {
            _test.Eq(
                TypedReaction(live, Count(fact, 1), EquipmentAbilityFactContext.Empty).Outcome,
                EquipmentConditionOutcome.Pass,
                $"{fact}：没有主战场时使用 live fallback 计数 1。"
            );
            _test.Eq(
                TypedReaction(live, Count(fact, 0), EquipmentAbilityFactContext.FromBattleState(detached.State)).Outcome,
                EquipmentConditionOutcome.Pass,
                $"{fact}：主战场计数 0 优先于 fallback 计数 1。"
            );
        }

        EquipmentConditionResult currentTu = TypedReaction(
            live,
            SemanticsGroup(false, SemanticsCompare(SemanticsIntFact("current_tu"), "eq", 0)),
            EquipmentAbilityFactContext.Empty
        );
        _test.Eq(currentTu.Outcome, EquipmentConditionOutcome.Unavailable, "current_tu：即使存在 fallback，缺少主战场仍不可读取。");
        _test.Eq(currentTu.Reason, EquipmentAbilitySharedFacts.ReasonCurrentTuMissing, "current_tu：缺少主战场原因码。");
    }

    // EA-F05: each pair is an unreadable input (left) and a successfully read 0 or empty
    // value (right). Left is Unavailable in both domains, also under negate; right compares
    // as an ordinary value.
    private void TestMissingContextIsNotZero()
    {
        EquipmentAbilityFactQueryDefinition stateQuery = new()
        {
            QueryKind = "fact",
            FactId = EquipmentAbilityFactKind.EquipmentAbilityState,
            Subject = "source",
            BindingId = SemanticsBindingId,
            StateKey = "fact_semantics_state",
            ValueKind = "int",
        };
        EquipmentAbilityFactQueryDefinition summonQuery = new()
        {
            QueryKind = "fact",
            FactId = EquipmentAbilityFactKind.SummonedUnitCount,
            Subject = "source",
            BindingId = SemanticsBindingId,
            StateKey = SemanticsSummonState,
            ValueKind = "int",
        };
        Action<SemanticsFixture> none = _ => { };
        var pairs = new (string Label, EquipmentAbilityFactQueryDefinition Query, Action<SemanticsFixture> ArrangeLeft, TypedInputs Left, Action<SemanticsFixture> ArrangeRight, TypedInputs Right)[]
        {
            ("current_tu：无战场 / TU=0", SemanticsIntFact("current_tu"), none, TypedInputs.NoBattle, fixture => fixture.State.timeline.current_tu = 0, TypedInputs.Normal),
            ("hp_percent_bp：无属性快照 / HP 0/100", SemanticsIntFact("hp_percent_bp"), fixture => fixture.Holder.attribute_snapshot = null, TypedInputs.Normal, fixture => fixture.Holder.WithCombatResourcesForTestExact(hp: 0), TypedInputs.Normal),
            ("equipment_ability_state：无来源 / 声明初值 0", stateQuery, none, TypedInputs.NoSource, none, TypedInputs.Normal),
            ("status_stacks：主体缺失 / 无该状态", SemanticsIntFact("status_stacks", statusId: "fact_semantics_absent"), none, TypedInputs.NoHolder, none, TypedInputs.Normal),
            ("source_status_total_stacks：无战场 / 无匹配", SemanticsIntFact("source_status_total_stacks", statusId: "fact_brand"), none, TypedInputs.NoBattle, none, TypedInputs.Normal),
            ("summoned_unit_count：无战场 / 无召唤", summonQuery, none, TypedInputs.NoBattle, none, TypedInputs.Normal),
        };
        foreach ((string label, EquipmentAbilityFactQueryDefinition query, Action<SemanticsFixture> arrangeLeft, TypedInputs left, Action<SemanticsFixture> arrangeRight, TypedInputs right) in pairs)
        {
            foreach (bool negate in new[] { false, true })
            {
                EquipmentConditionGroupDefinition group = SemanticsGroup(negate, SemanticsCompare(query, "eq", 0));
                using (SemanticsFixture fixture = SemanticsFixture.Create(group))
                {
                    arrangeLeft(fixture);
                    AssertTypedBoth(fixture, group, left, EquipmentConditionOutcome.Unavailable, $"F05 {label}：左列 negate={negate}");
                }
                using (SemanticsFixture fixture = SemanticsFixture.Create(group))
                {
                    arrangeRight(fixture);
                    AssertTypedBoth(
                        fixture,
                        group,
                        right,
                        negate ? EquipmentConditionOutcome.Fail : EquipmentConditionOutcome.Pass,
                        $"F05 {label}：右列 negate={negate}"
                    );
                }
            }
        }

        EquipmentConditionGroupDefinition ash = SemanticsGroup(false, EnvironmentContains("ash"));
        using (SemanticsFixture fixture = SemanticsFixture.Create(ash))
        {
            AssertTypedBoth(fixture, ash, TypedInputs.NoBattle, EquipmentConditionOutcome.Unavailable, "F05 battle_environment_tag：无战场");
            AssertTypedBoth(fixture, ash, TypedInputs.Normal, EquipmentConditionOutcome.Fail, "F05 battle_environment_tag：有战场无 tag 为空集合");
        }
    }

    // EA-F06: the event's own TU wins over the injected battle's TU, the battle's TU is
    // used otherwise, and with neither the fact is Unavailable instead of reading the
    // runtime's live state.
    private void TestEventTuPrecedesInjectedStateWithoutGlobalFallback()
    {
        using SemanticsFixture fixture = SemanticsFixture.Create(null);
        fixture.State.timeline.current_tu = 37;
        _test.Eq(EquipmentAbilitySharedFacts.CurrentTu(41, fixture.State).Value, 41, "F06 owner：事件 TU 优先。");
        _test.Eq(EquipmentAbilitySharedFacts.CurrentTu(-1, fixture.State).Value, 37, "F06 owner：无事件 TU 时读注入战场。");
        _test.False(EquipmentAbilitySharedFacts.CurrentTu(-1, null).Available, "F06 owner：两者皆无时不可读取。");

        EquipmentConditionGroupDefinition tu41 = SemanticsGroup(false, SemanticsCompare(SemanticsIntFact("current_tu"), "eq", 41));
        EquipmentConditionGroupDefinition tu37 = SemanticsGroup(false, SemanticsCompare(SemanticsIntFact("current_tu"), "eq", 37));
        EquipmentAbilityFactContext injected = EquipmentAbilityFactContext.FromBattleState(fixture.State);
        _test.Eq(TypedReaction(fixture, tu41, injected.WithEventTu(41)).Outcome, EquipmentConditionOutcome.Pass, "F06 reaction：事件 41、战场 37 时 current_tu == 41。");
        _test.Eq(TypedReaction(fixture, tu37, injected.WithEventTu(41)).Outcome, EquipmentConditionOutcome.Fail, "F06 reaction：事件 TU 存在时不读战场 37。");
        _test.Eq(TypedReaction(fixture, tu37, injected).Outcome, EquipmentConditionOutcome.Pass, "F06 reaction：无事件 TU 时读注入战场 37。");

        // The evaluator's runtime holds a live battle at TU 99; a context that injects no
        // battle (a detached read) must not see it.
        fixture.State.timeline.current_tu = 99;
        EquipmentConditionResult detached = TypedReaction(
            fixture,
            SemanticsGroup(false, SemanticsCompare(SemanticsIntFact("current_tu"), "eq", 99)),
            EquipmentAbilityFactContext.Empty
        );
        _test.Eq(detached.Outcome, EquipmentConditionOutcome.Unavailable, "F06 reaction：未注入战场时不回查 live runtime 的 TU 99。");
        _test.Eq(detached.Reason, EquipmentAbilitySharedFacts.ReasonCurrentTuMissing, "F06 reaction：原因码。");
    }

    // EA-F08 (reaction part): the anchor is resolved on every read. A target anchor counts
    // around the target; a missing anchor is Unavailable, never the whole-battle count. Each
    // decoy within the radius breaks exactly one ownership filter.
    private void TestSummonAnchorIsResolvedPerReadAndNeverWidened()
    {
        EquipmentAbilityFactQueryDefinition Query(int radius, string anchor) => new()
        {
            QueryKind = "fact",
            FactId = EquipmentAbilityFactKind.SummonedUnitCount,
            Subject = "source",
            BindingId = SemanticsBindingId,
            StateKey = SemanticsSummonState,
            ValueKind = anchor,
            IntLiteral = radius,
        };
        using SemanticsFixture fixture = SemanticsFixture.Create(null);
        // Target at (2, 1): crows at distance 1, 2 and 3 of it (2, 3 and 4 of the holder).
        fixture.AddSummon("crow_1", new Vector2I(2, 2));
        fixture.AddSummon("crow_2", new Vector2I(2, 3));
        fixture.AddSummon("crow_3", new Vector2I(2, 4));
        fixture.AddSummon("decoy_dead", new Vector2I(3, 1), alive: false);
        fixture.AddSummon("decoy_source", new Vector2I(3, 2), owner: fixture.Target);
        fixture.AddSummon("decoy_instance", new Vector2I(4, 1), instanceId: "eq_other");
        fixture.AddSummon("decoy_binding", new Vector2I(3, 0), bindingId: "binding.other");
        fixture.AddSummon("decoy_state", new Vector2I(1, 2), stateKey: "other_state");
        EquipmentAbilityFactContext context = EquipmentAbilityFactContext.FromBattleState(fixture.State);

        _test.Eq(TypedReaction(fixture, SemanticsGroup(false, SemanticsCompare(Query(0, "int"), "eq", 3)), context).Outcome, EquipmentConditionOutcome.Pass, "F08 半径 0：全场计数 3。");
        _test.Eq(TypedReaction(fixture, SemanticsGroup(false, SemanticsCompare(Query(2, "target"), "eq", 2)), context).Outcome, EquipmentConditionOutcome.Pass, "F08 target 锚点半径 2：计数 2。");
        _test.Eq(TypedReaction(fixture, SemanticsGroup(false, SemanticsCompare(Query(2, "source"), "eq", 1)), context).Outcome, EquipmentConditionOutcome.Pass, "F08 source 锚点半径 2：计数 1。");
        EquipmentConditionResult missing = TypedReaction(
            fixture,
            SemanticsGroup(false, SemanticsCompare(Query(2, "target"), "eq", 3)),
            context,
            targetPresent: false
        );
        _test.Eq(missing.Outcome, EquipmentConditionOutcome.Unavailable, "F08 target 锚点缺失：不可读取，不退成全场 3。");
        _test.Eq(missing.Reason, EquipmentAbilitySharedFacts.ReasonSummonAnchorMissing, "F08 锚点缺失原因码。");
        _test.Eq(
            TypedAvailability(fixture, SemanticsGroup(false, SemanticsCompare(Query(2, "target"), "eq", 2)), fixture.Holder, fixture.State).Outcome,
            EquipmentConditionOutcome.Unavailable,
            "F08 availability 不能解析 target 锚点（发布阶段另行拒绝）。"
        );
    }

    // EA-F10: has_status is Pass/Fail/Unavailable for present/absent/missing subject; negate
    // swaps only Pass and Fail. Both domains block on Fail and Unavailable alike.
    private void TestStatusPresenceAndUnavailableSubject()
    {
        foreach (bool negate in new[] { false, true })
        {
            var group = new EquipmentConditionGroupDefinition
            {
                Mode = "all",
                Negate = negate,
                Conditions = new[]
                {
                    new EquipmentAbilityConditionDefinition
                    {
                        ConditionId = "condition.fact_semantics.marker",
                        Kind = EquipmentAbilityConditionKind.HasStatus,
                        PayloadDefinition = new HasStatusConditionPayloadDefinition
                        {
                            Subject = "source",
                            StatusId = "fact_semantics_flag",
                        },
                    },
                },
            };
            using (SemanticsFixture fixture = SemanticsFixture.Create(group))
            {
                fixture.GiveStatus(fixture.Holder, "fact_semantics_flag", 1, fixture.Holder);
                AssertTypedBoth(fixture, group, TypedInputs.Normal, negate ? EquipmentConditionOutcome.Fail : EquipmentConditionOutcome.Pass, $"F10 有状态 negate={negate}");
            }
            using (SemanticsFixture fixture = SemanticsFixture.Create(group))
            {
                AssertTypedBoth(fixture, group, TypedInputs.Normal, negate ? EquipmentConditionOutcome.Pass : EquipmentConditionOutcome.Fail, $"F10 无状态 negate={negate}");
                AssertTypedBoth(fixture, group, TypedInputs.NoHolder, EquipmentConditionOutcome.Unavailable, $"F10 主体缺失 negate={negate}");
            }
        }
    }

    // EA-F11: has_equipment_tag over a complete catalog. Matching all/any tags pass, a
    // mismatch or a known empty slot fails, an occupied slot whose item the catalog lacks is
    // Unavailable. Without required tags the leaf tests slot occupancy.
    private void TestEquipmentTagDependenciesAndExistence()
    {
        var items = new Dictionary<StringName, ItemDefinition>
        {
            ["item.fact_semantics.plate"] = SemanticsItem("item.fact_semantics.plate", "armor", "metal", "heavy_armor"),
            ["item.fact_semantics.blade"] = SemanticsItem("item.fact_semantics.blade", "weapon"),
        };
        EquipmentConditionGroupDefinition Tag(string selector, bool negate, StringName[] all, StringName[] any) => new()
        {
            Mode = "all",
            Negate = negate,
            Conditions = new[]
            {
                new EquipmentAbilityConditionDefinition
                {
                    ConditionId = "condition.fact_semantics.tag",
                    Kind = EquipmentAbilityConditionKind.HasEquipmentTag,
                    PayloadDefinition = new HasEquipmentTagConditionPayloadDefinition
                    {
                        Subject = "source",
                        EquipmentSelector = selector,
                        AllTags = all ?? Array.Empty<StringName>(),
                        AnyTags = any ?? Array.Empty<StringName>(),
                    },
                },
            },
        };
        StringName[] allArmorMetal = { "armor", "metal" };
        StringName[] anyHeavyLight = { "heavy_armor", "light_armor" };
        StringName[] anyCloth = { "cloth" };
        foreach (bool negate in new[] { false, true })
        {
            EquipmentConditionOutcome pass = negate ? EquipmentConditionOutcome.Fail : EquipmentConditionOutcome.Pass;
            EquipmentConditionOutcome fail = negate ? EquipmentConditionOutcome.Pass : EquipmentConditionOutcome.Fail;
            foreach (
                (string label, string selector, string itemId, StringName[] all, StringName[] any, EquipmentConditionOutcome expected) in new[]
                {
                    ("body 重甲 all+any 命中", "body", "item.fact_semantics.plate", allArmorMetal, anyHeavyLight, pass),
                    ("body 重甲 any=cloth", "body", "item.fact_semantics.plate", null, anyCloth, fail),
                    ("body 空槽", "body", "", allArmorMetal, null, fail),
                    ("body 物品不在 catalog", "body", "item.fact_semantics.unknown", allArmorMetal, null, EquipmentConditionOutcome.Unavailable),
                    ("main_hand 已装备（无 tag 要求）", "main_hand", "item.fact_semantics.blade", null, null, pass),
                    ("main_hand 空槽（无 tag 要求）", "main_hand", "", null, null, fail),
                }
            )
            {
                EquipmentConditionGroupDefinition group = Tag(selector, negate, all, any);
                using SemanticsFixture fixture = SemanticsFixture.Create(group, items);
                if (itemId != "")
                    fixture.Equip(selector, itemId);
                AssertTypedBoth(fixture, group, TypedInputs.Normal, expected, $"F11 {label} negate={negate}", items);
            }
        }
    }

    private enum TypedInputs
    {
        Normal,
        NoBattle,
        NoHolder,
        NoSource,
    }

    private void AssertTypedBoth(
        SemanticsFixture fixture,
        EquipmentConditionGroupDefinition group,
        TypedInputs inputs,
        EquipmentConditionOutcome expected,
        string label,
        IReadOnlyDictionary<StringName, ItemDefinition> items = null
    )
    {
        BattleState state = inputs == TypedInputs.NoBattle ? null : fixture.State;
        bool holderPresent = inputs != TypedInputs.NoHolder;
        bool sourcePresent = inputs != TypedInputs.NoSource;
        EquipmentAbilityFactContext context = state == null
            ? EquipmentAbilityFactContext.Empty
            : EquipmentAbilityFactContext.FromBattleState(state);
        EquipmentConditionResult reaction = TypedReaction(fixture, group, context, holderPresent, sourcePresent);
        EquipmentConditionResult availability = TypedAvailability(
            fixture,
            group,
            holderPresent ? fixture.Holder : null,
            state,
            items,
            sourcePresent
        );
        _test.Eq(reaction.Outcome, expected, $"{label}：reaction 三态。 reason={reaction.Reason}");
        _test.Eq(availability.Outcome, expected, $"{label}：availability 三态。 reason={availability.Reason}");
        // The bool entry point always passes the fixture's holder and source.
        if (holderPresent && sourcePresent)
        {
            _test.Eq(
                fixture.GrantAvailable(state, items),
                expected == EquipmentConditionOutcome.Pass,
                $"{label}：只有 Pass 使授予技能可用。"
            );
        }
    }

    private static EquipmentConditionResult TypedReaction(
        SemanticsFixture fixture,
        EquipmentConditionGroupDefinition group,
        EquipmentAbilityFactContext context,
        bool holderPresent = true,
        bool sourcePresent = true,
        bool targetPresent = true
    )
    {
        var stateResolver = new BattleEquipmentAbilityStateResolver();
        stateResolver.Setup(fixture.Runtime.GetEquipmentAbilityBindingIndexTyped);
        var evaluator = new BattleEquipmentAbilityConditionEvaluator();
        evaluator.Setup(fixture.Runtime.GetItemDefIndexTyped, null, stateResolver);
        var active = new BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding(
            sourcePresent ? fixture.SourceView : null,
            fixture.BindingDefinition
        );
        return evaluator.EvaluateConditionGroup(
            group,
            holderPresent ? fixture.Holder : null,
            targetPresent ? fixture.Target : null,
            context,
            active,
            fallbackBattleState: fixture.Runtime.GetState()
        );
    }

    private static EquipmentConditionResult TypedAvailability(
        SemanticsFixture fixture,
        EquipmentConditionGroupDefinition group,
        BattleUnitState unit,
        BattleState state,
        IReadOnlyDictionary<StringName, ItemDefinition> items = null,
        bool withSource = true
    ) =>
        EquipmentAbilityUsageRuntime.EvaluateAvailabilityConditions(
            group,
            unit,
            withSource ? fixture.SourceView : null,
            fixture.BindingDefinition,
            state,
            fixture.Index,
            items ?? new Dictionary<StringName, ItemDefinition>()
        );

    private static EquipmentAbilityConditionDefinition EnvironmentContains(string tag) =>
        new()
        {
            ConditionId = $"condition.semantics.environment.{tag}",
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
                    StringNameLiteral = tag,
                },
            },
        };
}
