using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Stage 0a baselines for docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md.
// They lock the current dispatch order, candidate snapshot, RNG ownership, phase return
// values and per-chain gate sequence (once_scope / cooldown) before any runner refactor.
// Cases marked B† record current behavior that stage 2/3 is expected to replace.
public partial class run_equipment_ability_dispatch_contract_regression : LifecycleTestSceneTree
{
    private const string GateOpenStatusId = "dispatch_gate_open";
    private const string OrderStateKey = "order_state";
    private const string EdgeStateTag = "dispatch_rift";
    private const int CooldownTu = 40;

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestBindingOrderUsesMinimumReactionPriorityThenOrdinal();
            TestReactionsInsideBindingKeepAuthoredOrder();
            TestActiveCandidatesStayFixedWithinEvent();
            TestForcedRollOwnershipAndOutcomeOrdering();
            TestAttackCheckDirectActionPolicy();
            TestAttackCheckIgnoresOutcomeTable();
            TestTurnEndReturnValues();
            TestHitChainConsumesOnceScopeBeforeCondition();
            TestBonusDiceQueryConsumesOnceScopeAfterCondition();
            TestCooldownCommitsOnlyAfterConditionPassesOnEveryChain();
            TestHitChainCooldownNotCommittedWhenGateFails();
            TestGrantedSkillPreviewDoesNotCommitCooldown();
            TestCommitLaneBonusDiceConsumesOnceScope();
            TestEdgeFeatureCooldownPlacesOncePerWindow();
            TestTurnEndRunsBeforeNormalStatusConsumption();
            TestFatalSuccessUsesRescuedOwnerAndIgnoresActionGates();
            TestGateRecoveryAndAbilityCheckQueuesStayIndependent();
            TestPreviewBeforeCommitKeepsFormalRngSequence();
            TestEnterRadiusUsesEnteredFactAndTargetSelector();
        }
        catch (Exception exception)
        {
            _test.Fail($"Equipment ability dispatch contract regression crashed: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment ability dispatch contract regression"));
    }

    // EA-D01: binding order = minimum priority across all reactions, then BindingId ordinal.
    private void TestBindingOrderUsesMinimumReactionPriorityThenOrdinal()
    {
        EquipmentAbilityBindingDefinition bindingZ = Binding(
            "binding.dispatch.z",
            new[]
            {
                Reaction(
                    "reaction.z.turn_end_priority",
                    EquipmentAbilityTriggerKind.OnTurnEnd,
                    EquipmentAbilityTimingKind.AfterTurn,
                    priority: -20,
                    new[] { Action("action.z.noop", EquipmentAbilityActionKind.ModifyAbilityState, SetState("unused", 1)) }
                ),
                Reaction(
                    "reaction.z.consume_token",
                    EquipmentAbilityTriggerKind.OnHit,
                    EquipmentAbilityTimingKind.AfterHit,
                    priority: 50,
                    new[] { Action("action.z.clear_token", EquipmentAbilityActionKind.ClearStatus, ClearStatus("sort_token")) }
                ),
            }
        );
        EquipmentAbilityBindingDefinition bindingA = SingleReactionBinding(
            "binding.dispatch.a",
            Reaction(
                "reaction.a.requires_token",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[]
                {
                    Action(
                        "action.a.mark",
                        EquipmentAbilityActionKind.ApplyStatus,
                        ApplyStatus("a_ran"),
                        condition: HasStatus("sort_token")
                    ),
                }
            )
        );
        using (DispatchFixture fixture = DispatchFixture.Create(bindingA, bindingZ))
        {
            fixture.GiveStatus(fixture.Holder, "sort_token", 1);
            fixture.AfterHit();
            _test.Eq(fixture.Stacks(fixture.Holder, "sort_token"), 0, "binding.z 应先执行并清除 token。");
            _test.Eq(
                fixture.Stacks(fixture.Holder, "a_ran"),
                0,
                "binding 排序取全部 reaction 的最小 priority：不匹配当前事件的 -20 也应让 z 排在 a 之前。"
            );
        }

        EquipmentAbilityBindingDefinition consumerA = SingleReactionBinding(
            "binding.dispatch.tie_a",
            Reaction(
                "reaction.tie_a",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[] { Action("action.tie_a.clear", EquipmentAbilityActionKind.ClearStatus, ClearStatus("sort_token")) }
            )
        );
        EquipmentAbilityBindingDefinition consumerB = SingleReactionBinding(
            "binding.dispatch.tie_b",
            Reaction(
                "reaction.tie_b",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[]
                {
                    Action(
                        "action.tie_b.mark",
                        EquipmentAbilityActionKind.ApplyStatus,
                        ApplyStatus("b_ran"),
                        condition: HasStatus("sort_token")
                    ),
                }
            )
        );
        using (DispatchFixture fixture = DispatchFixture.Create(consumerB, consumerA))
        {
            fixture.GiveStatus(fixture.Holder, "sort_token", 1);
            fixture.AfterHit();
            _test.True(
                fixture.Stacks(fixture.Holder, "sort_token") == 0
                    && fixture.Stacks(fixture.Holder, "b_ran") == 0,
                "同 priority 时按 BindingId ordinal：tie_a 先清除 token，tie_b 不应执行。"
            );
        }
    }

    // EA-D01: reactions inside one binding run in authored order, not by reaction priority.
    private void TestReactionsInsideBindingKeepAuthoredOrder()
    {
        EquipmentAbilityBindingDefinition binding = Binding(
            "binding.dispatch.authored",
            new[]
            {
                Reaction(
                    "reaction.authored.first",
                    EquipmentAbilityTriggerKind.OnHit,
                    EquipmentAbilityTimingKind.AfterHit,
                    priority: 50,
                    new[] { Action("action.authored.set", EquipmentAbilityActionKind.ModifyAbilityState, SetState(OrderStateKey, 2)) }
                ),
                Reaction(
                    "reaction.authored.second",
                    EquipmentAbilityTriggerKind.OnHit,
                    EquipmentAbilityTimingKind.AfterHit,
                    priority: -10,
                    new[] { Action("action.authored.add", EquipmentAbilityActionKind.ModifyAbilityState, AddState(OrderStateKey, 3)) }
                ),
            }
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.AfterHit();
        _test.Eq(
            fixture.ReadState(binding, OrderStateKey),
            5,
            "binding 内按 authored 顺序执行 set 2 再 add 3；按 reaction priority 重排会得到 2。"
        );
    }

    // EA-D02: candidates are collected once per event; next event recollects.
    private void TestActiveCandidatesStayFixedWithinEvent()
    {
        EquipmentAbilityBindingDefinition binding = Binding(
            "binding.dispatch.status_armed",
            new[]
            {
                Reaction(
                    "reaction.armed",
                    EquipmentAbilityTriggerKind.OnHit,
                    EquipmentAbilityTimingKind.AfterHit,
                    priority: 0,
                    new[]
                    {
                        Action("action.armed.clear", EquipmentAbilityActionKind.ClearStatus, ClearStatus("armed")),
                        Action("action.armed.complete", EquipmentAbilityActionKind.ApplyStatus, ApplyStatus("snapshot_completed")),
                    }
                ),
            },
            activationStatusId: "armed"
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.GiveStatus(fixture.Holder, "armed", 1);
        fixture.AfterHit();
        _test.True(
            fixture.Stacks(fixture.Holder, "armed") == 0
                && fixture.Stacks(fixture.Holder, "snapshot_completed") == 1,
            "清除激活状态不应取消本次事件中已收集的 binding 的后续 action。"
        );

        fixture.Holder.EraseStatusEffect("snapshot_completed");
        fixture.AfterHit();
        _test.Eq(
            fixture.Stacks(fixture.Holder, "snapshot_completed"),
            0,
            "下一次事件应重新收集候选，激活状态已移除的 binding 不再执行。"
        );
    }

    // EA-D03: explicit forced value is reused by gates; outcome draws from the queue before
    // the first action and its actions run after the plain actions.
    private void TestForcedRollOwnershipAndOutcomeOrdering()
    {
        EquipmentAbilityBindingDefinition binding = SingleReactionBinding(
            "binding.dispatch.forced",
            Reaction(
                "reaction.forced",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[]
                {
                    Action(
                        "action.forced.set",
                        EquipmentAbilityActionKind.ModifyAbilityState,
                        SetState(OrderStateKey, 2),
                        gate: Gate(50)
                    ),
                },
                gate: Gate(50),
                outcome: new EquipmentOutcomeTableDefinition
                {
                    TableId = "table.forced",
                    Roll = Dice(1, 2),
                    Entries = new[]
                    {
                        new EquipmentOutcomeEntryDefinition
                        {
                            MinRoll = 2,
                            MaxRoll = 2,
                            Actions = new[]
                            {
                                Action(
                                    "action.forced.outcome_add",
                                    EquipmentAbilityActionKind.ModifyAbilityState,
                                    AddState(OrderStateKey, 3)
                                ),
                            },
                        },
                    },
                }
            )
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 2, 100 });
        BattleEquipmentAbilityAfterHitResult result = fixture.AfterHit(forcedRollValue: 40);

        string rolls = string.Join(
            ",",
            result.Rolls.Select(roll => $"{roll.ActionId}={roll.RolledValue}:{roll.Passed}")
        );
        _test.Eq(
            rolls,
            "=40:True,table.forced=2:True,action.forced.set=40:True",
            "取样顺序应为 reaction gate(显式40) → outcome(队列2) → 普通 action gate(复用40)。"
        );
        _test.Eq(
            fixture.ReadState(binding, OrderStateKey),
            5,
            "普通 action 先 set 2，被选 outcome action 后 add 3。"
        );
        _test.False(
            fixture.ProbeGate(50),
            "outcome 只消费队列首项；探针应读到剩余的 100 并失败。"
        );
    }

    // EA-D04: AttackCheck runs direct actions with reaction/action gates from the queue.
    private void TestAttackCheckDirectActionPolicy()
    {
        EquipmentAbilityBindingDefinition binding = AttackCheckBinding(withOutcome: false);
        using (DispatchFixture fixture = DispatchFixture.Create(binding))
        {
            fixture.GiveStatus(fixture.Holder, "attack_token", 2);
            fixture.Service.ConfigureRollGateValuesForTests(new[] { 1, 1, 73 });
            bool changed = fixture.AttackCheck();
            _test.True(changed, "AttackCheck 执行 state action 时应返回 changed。");
            _test.Eq(fixture.ReadState(binding, OrderStateKey), 7, "reaction 与 action gate 均通过时 state=7。");
            _test.Eq(fixture.Stacks(fixture.Holder, "attack_token"), 1, "无 gate 的消费 action 应消费 1 层。");
            _test.False(fixture.ProbeGate(50), "AttackCheck 只应消费两个队列值，探针读到 73。");
        }

        using (DispatchFixture fixture = DispatchFixture.Create(binding))
        {
            fixture.GiveStatus(fixture.Holder, "attack_token", 2);
            fixture.Service.ConfigureRollGateValuesForTests(new[] { 100 });
            bool changed = fixture.AttackCheck();
            _test.True(
                !changed
                    && fixture.ReadState(binding, OrderStateKey) == 0
                    && fixture.Stacks(fixture.Holder, "attack_token") == 2,
                "reaction gate 失败时 AttackCheck 两个 action 都不执行并返回 false。"
            );
        }
    }

    // EA-D04 B†: AttackCheck never draws an outcome table. Stage 3a replaces this with
    // a publish rejection (EA-C06).
    private void TestAttackCheckIgnoresOutcomeTable()
    {
        EquipmentAbilityBindingDefinition binding = AttackCheckBinding(withOutcome: true);
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.GiveStatus(fixture.Holder, "attack_token", 2);
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 1, 1, 73 });
        fixture.AttackCheck();
        _test.Eq(fixture.Stacks(fixture.Holder, "attack_outcome_marker"), 0, "B† AttackCheck 当前不执行 outcome action。");
        _test.False(fixture.ProbeGate(50), "B† AttackCheck 不抽 outcome，队列第三项 73 应保留。");
    }

    // EA-D05: TurnEnd reports state actions as changed even without a value change and
    // reports consumption only when a unit was affected.
    private void TestTurnEndReturnValues()
    {
        EquipmentAbilityBindingDefinition stateBinding = SingleReactionBinding(
            "binding.dispatch.turn_end_state",
            Reaction(
                "reaction.turn_end_state",
                EquipmentAbilityTriggerKind.OnTurnEnd,
                EquipmentAbilityTimingKind.AfterTurn,
                priority: 0,
                new[] { Action("action.turn_end.set", EquipmentAbilityActionKind.ModifyAbilityState, SetState(OrderStateKey, 1)) }
            )
        );
        using (DispatchFixture fixture = DispatchFixture.Create(stateBinding))
        {
            fixture.TurnEnd();
            _test.Eq(fixture.ReadState(stateBinding, OrderStateKey), 1, "第一次 TurnEnd 应把 state 设为 1。");
            _test.True(fixture.TurnEnd(), "state 已为 1 时再次 set 1，TurnEnd 仍返回 true。");
        }

        EquipmentAbilityBindingDefinition consumeBinding = SingleReactionBinding(
            "binding.dispatch.turn_end_consume",
            Reaction(
                "reaction.turn_end_consume",
                EquipmentAbilityTriggerKind.OnTurnEnd,
                EquipmentAbilityTimingKind.AfterTurn,
                priority: 0,
                new[]
                {
                    Action(
                        "action.turn_end.consume",
                        EquipmentAbilityActionKind.ConsumeStatusStacks,
                        ConsumeStacks("absent_status", 1)
                    ),
                }
            )
        );
        using (DispatchFixture fixture = DispatchFixture.Create(consumeBinding))
        {
            _test.False(fixture.TurnEnd(), "只消费不存在的状态时 TurnEnd 应返回 false。");
        }
    }

    // EA-D13: the hit chain consumes once_scope before evaluating the action condition.
    private void TestHitChainConsumesOnceScopeBeforeCondition()
    {
        EquipmentAbilityBindingDefinition binding = SingleReactionBinding(
            "binding.dispatch.once_hit",
            Reaction(
                "reaction.once_hit",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[]
                {
                    Action(
                        "action.once_hit.mark",
                        EquipmentAbilityActionKind.ApplyStatus,
                        ApplyStatus("once_hit_marker"),
                        condition: HasStatus(GateOpenStatusId)
                    ),
                },
                onceScope: "turn"
            )
        );
        using (DispatchFixture control = DispatchFixture.Create(binding))
        {
            control.GiveStatus(control.Holder, GateOpenStatusId, 1);
            control.AfterHit();
            control.AfterHit();
            _test.Eq(
                control.Stacks(control.Holder, "once_hit_marker"),
                1,
                "对照：condition 一开始就满足时本回合恰执行一次。"
            );
        }

        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.AfterHit();
        _test.Eq(fixture.Stacks(fixture.Holder, "once_hit_marker"), 0, "condition 不满足时不应执行动作。");

        fixture.GiveStatus(fixture.Holder, GateOpenStatusId, 1);
        fixture.AfterHit();
        _test.Eq(
            fixture.Stacks(fixture.Holder, "once_hit_marker"),
            0,
            "命中链在 condition 前消费 once_scope：同一回合 condition 转为满足后也不能再执行。"
        );
    }

    // EA-D13: the bonus-dice query lane only consumes once_scope after condition and gate.
    private void TestBonusDiceQueryConsumesOnceScopeAfterCondition()
    {
        EquipmentAbilityBindingDefinition binding = SingleReactionBinding(
            "binding.dispatch.once_dice",
            Reaction(
                "reaction.once_dice",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[]
                {
                    Action(
                        "action.once_dice.add",
                        EquipmentAbilityActionKind.AddDamageDice,
                        AddDice(2),
                        condition: HasStatus(GateOpenStatusId)
                    ),
                },
                onceScope: "turn"
            )
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        _test.Eq(fixture.BonusDiceQuery().Count, 0, "condition 不满足时附伤 query 不应返回骰项。");

        fixture.GiveStatus(fixture.Holder, GateOpenStatusId, 1);
        _test.Eq(
            fixture.BonusDiceQuery().Count,
            1,
            "附伤 query lane 在 condition 之后才消费 once_scope：失败的查询不占用本回合次数。"
        );
        _test.Eq(fixture.BonusDiceQuery().Count, 0, "成功一次后同一回合 once_scope 已用完。");
    }

    // EA-D13: every chain checks cooldown read-only and commits only after its condition
    // (and gate, where present) passes.
    private void TestCooldownCommitsOnlyAfterConditionPassesOnEveryChain()
    {
        AssertCooldownCommitTiming(
            "命中链",
            EquipmentAbilityTriggerKind.OnHit,
            EquipmentAbilityTimingKind.AfterHit,
            fixture => fixture.AfterHit()
        );
        AssertCooldownCommitTiming(
            "AttackCheck",
            EquipmentAbilityTriggerKind.OnAttackCheck,
            EquipmentAbilityTimingKind.AfterAttackCheck,
            fixture => fixture.AttackCheck()
        );
        AssertCooldownCommitTiming(
            "TurnEnd",
            EquipmentAbilityTriggerKind.OnTurnEnd,
            EquipmentAbilityTimingKind.AfterTurn,
            fixture => fixture.TurnEnd()
        );
        AssertCooldownCommitTiming(
            "击杀",
            EquipmentAbilityTriggerKind.OnKill,
            EquipmentAbilityTimingKind.AfterKill,
            fixture => fixture.OnKill()
        );
        AssertCooldownCommitTiming(
            "授予技能",
            EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
            EquipmentAbilityTimingKind.AfterSkill,
            fixture => fixture.GrantedSkillUsed(preview: false)
        );
    }

    private void AssertCooldownCommitTiming(
        string label,
        EquipmentAbilityTriggerKind trigger,
        EquipmentAbilityTimingKind timing,
        Action<DispatchFixture> fire
    )
    {
        EquipmentAbilityBindingDefinition binding = CooldownBinding(trigger, timing, gate: null);
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.SetBattleTu(10);

        fire(fixture);
        _test.True(
            fixture.ReadState(binding, OrderStateKey) == 0
                && fixture.CooldownCharge(binding) == -1,
            $"{label}：condition 不满足时既不执行也不写 cooldown。"
        );

        fixture.GiveStatus(fixture.Holder, GateOpenStatusId, 1);
        fire(fixture);
        _test.True(
            fixture.ReadState(binding, OrderStateKey) == 1 && fixture.CooldownCharge(binding) == 10,
            $"{label}：同一 TU 内 condition 转为满足后应执行并在此时提交 cooldown。"
        );

        fire(fixture);
        _test.Eq(fixture.ReadState(binding, OrderStateKey), 1, $"{label}：cooldown 期内不得再次执行。");

        fixture.SetBattleTu(10 + CooldownTu);
        fire(fixture);
        _test.Eq(fixture.ReadState(binding, OrderStateKey), 2, $"{label}：cooldown 到期后应再次执行。");
    }

    // EA-D13: a failed action gate on the hit chain must not commit cooldown.
    private void TestHitChainCooldownNotCommittedWhenGateFails()
    {
        EquipmentAbilityBindingDefinition binding = CooldownBinding(
            EquipmentAbilityTriggerKind.OnHit,
            EquipmentAbilityTimingKind.AfterHit,
            gate: Gate(50)
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.SetBattleTu(10);
        fixture.GiveStatus(fixture.Holder, GateOpenStatusId, 1);
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 100, 1 });

        fixture.AfterHit();
        _test.True(
            fixture.ReadState(binding, OrderStateKey) == 0 && fixture.CooldownCharge(binding) == -1,
            "命中链 action gate 失败时既不执行也不提交 cooldown。"
        );
        fixture.AfterHit();
        _test.True(
            fixture.ReadState(binding, OrderStateKey) == 1 && fixture.CooldownCharge(binding) == 10,
            "同一 TU 内 gate 通过后应执行并提交 cooldown。"
        );
    }

    // EA-D13: granted-skill preview reads cooldown but never commits it.
    private void TestGrantedSkillPreviewDoesNotCommitCooldown()
    {
        EquipmentAbilityBindingDefinition binding = CooldownBinding(
            EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
            EquipmentAbilityTimingKind.AfterSkill,
            gate: null
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.SetBattleTu(10);
        fixture.GiveStatus(fixture.Holder, GateOpenStatusId, 1);

        fixture.GrantedSkillUsed(preview: true);
        _test.Eq(fixture.CooldownCharge(binding), -1, "授予技能 preview 不得写入 cooldown。");

        fixture.GrantedSkillUsed(preview: false);
        _test.True(
            fixture.ReadState(binding, OrderStateKey) >= 1 && fixture.CooldownCharge(binding) == 10,
            "preview 之后正式执行仍应通过 cooldown 并提交。"
        );
    }

    // EA-D13 (stage 2 fix of the former B†): on the commit lane (ApplyDamageDiceActions=true)
    // the hit chain leaves once_scope to the add_damage_dice executor, which now consumes it,
    // so a second hit in the same turn adds no dice. The old executor never consumed it.
    private void TestCommitLaneBonusDiceConsumesOnceScope()
    {
        EquipmentAbilityBindingDefinition binding = SingleReactionBinding(
            "binding.dispatch.commit_dice",
            Reaction(
                "reaction.commit_dice",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[]
                {
                    Action("action.commit_dice.add", EquipmentAbilityActionKind.AddDamageDice, AddDice(2)),
                },
                onceScope: "turn"
            )
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        int first = fixture.AfterHit().BonusDamageDice.Count;
        int second = fixture.AfterHit().BonusDamageDice.Count;
        _test.True(
            first == 1 && second == 0,
            $"提交路径的附伤应由 executor 消费 once_scope，同一回合第二次命中不再产生骰项。 first={first} second={second}"
        );
    }

    // EA-D13 (stage 2 fix of the former B†): with cooldown_tu > 0 the hit chain no longer
    // commits cooldown before the apply_edge_feature executor; the executor commits it after
    // placing the edge. Previously the outer commit made the executor's own check fail, so
    // the edge was never placed. The cooldown-free control proves the grid fixture can place it.
    private void TestEdgeFeatureCooldownPlacesOncePerWindow()
    {
        using (DispatchFixture control = DispatchFixture.Create(EdgeFeatureBinding(cooldownTu: 0)))
        {
            control.SetBattleTu(10);
            control.AfterHit();
            _test.True(
                control.TemporaryEdgeCount() == 1 && control.HasRiftEdgeBetweenHolderAndTarget(),
                $"对照：cooldown=0 时命中后应在持有者与目标之间放置 1 条阻挡移动的地形边。 edges={control.TemporaryEdgeCount()}"
            );
        }

        EquipmentAbilityBindingDefinition binding = EdgeFeatureBinding(CooldownTu);
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.SetBattleTu(10);
        fixture.AfterHit();
        _test.True(
            fixture.TemporaryEdgeCount() == 1
                && fixture.HasRiftEdgeBetweenHolderAndTarget()
                && fixture.CooldownCharge(binding) == 10,
            $"cooldown>0 时首次命中应放置地形边，并在放置后提交 cooldown。 edges={fixture.TemporaryEdgeCount()} cooldown={fixture.CooldownCharge(binding)}"
        );

        fixture.SetBattleTu(10 + CooldownTu - 1);
        fixture.AfterHit();
        _test.Eq(
            fixture.CooldownCharge(binding),
            10,
            "cooldown 窗口内再次命中应被拒绝，不重新放置也不刷新 cooldown。"
        );

        fixture.SetBattleTu(10 + CooldownTu);
        fixture.AfterHit();
        _test.True(
            fixture.HasRiftEdgeBetweenHolderAndTarget()
                && fixture.CooldownCharge(binding) == 10 + CooldownTu,
            $"cooldown 到期后再次命中应重新放置并在放置后提交。 edges={fixture.TemporaryEdgeCount()} cooldown={fixture.CooldownCharge(binding)}"
        );
    }

    // EA-D05: through real Wait + ConfirmFacing commands, equipment TurnEnd runs in the
    // ConfirmFacing batch and before the normal post-turn status consumption.
    private void TestTurnEndRunsBeforeNormalStatusConsumption()
    {
        EquipmentAbilityBindingDefinition binding = SingleReactionBinding(
            "binding.dispatch.turn_end_order",
            Reaction(
                "reaction.turn_end_order",
                EquipmentAbilityTriggerKind.OnTurnEnd,
                EquipmentAbilityTimingKind.AfterTurn,
                priority: 0,
                new[]
                {
                    Action(
                        "action.turn_end_order.set",
                        EquipmentAbilityActionKind.ModifyAbilityState,
                        SetState(OrderStateKey, 9),
                        condition: HasStatus("turn_token")
                    ),
                }
            )
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.GiveStatus(fixture.Holder, "turn_token", 1, consumeAfterNormalTurn: true);
        fixture.ActivateHolder();

        using (
            BattleEventBatch waited = fixture.Runtime.IssueCommand(
                new BattleCommand
                {
                    CommandKind = BattleCommandKind.Wait,
                    unit_id = fixture.Holder.unit_id,
                }
            )
        )
        {
            _test.True(
                fixture.ReadState(binding, OrderStateKey) == 0
                    && fixture.Stacks(fixture.Holder, "turn_token") == 1,
                "Wait 只进入朝向确认，不应提前结算 TurnEnd 或消耗回合状态。"
            );
        }

        using BattleEventBatch confirmed = fixture.Runtime.IssueCommand(
            new BattleCommand
            {
                CommandKind = BattleCommandKind.ConfirmFacing,
                unit_id = fixture.Holder.unit_id,
                Facing = fixture.Holder.Facing,
            }
        );
        _test.Eq(
            fixture.ReadState(binding, OrderStateKey),
            9,
            "装备 TurnEnd 应先于正常回合后状态消耗执行，因此仍读到 turn_token。"
        );
        _test.Eq(fixture.Stacks(fixture.Holder, "turn_token"), 0, "正常回合后状态消耗应随后移除 turn_token。");
        _test.True(
            confirmed?.ChangedUnitIdsTyped.Contains(fixture.Holder.unit_id) == true,
            "ConfirmFacing 返回的 batch 应包含持有者 changed unit。"
        );
    }

    // EA-D08: fatal success actions use the rescued unit as action source. B†: they ignore
    // action condition and RollGate; stage 3a replaces this with publish rejections.
    private void TestFatalSuccessUsesRescuedOwnerAndIgnoresActionGates()
    {
        EquipmentAbilityActionDefinition success = Action(
            "action.fatal.saved",
            EquipmentAbilityActionKind.ApplyStatus,
            ApplyStatus("fatal_saved"),
            condition: HasStatus("never_present"),
            gate: Gate(1)
        );
        var binding = new EquipmentAbilityBindingDefinition
        {
            BindingId = "binding.dispatch.fatal",
            TraitId = "trait.binding.dispatch.fatal",
            FatalIntercepts = new[]
            {
                PercentFatalIntercept("fatal.dispatch.percent", 100, new[] { success }),
            },
        };
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        fixture.EquipSourceInstance();
        fixture.Holder.SetCurrentHp(5);
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 100 });

        BattleFatalInterceptResult result = fixture.FatalIntercept(attacker: fixture.Target);
        _test.True(
            result.Intercepted && fixture.Holder.GetCurrentHp() == 25,
            $"25% 恢复的 fatal 拦截应把受救者恢复到 25。 hp={fixture.Holder.GetCurrentHp()}"
        );
        _test.True(
            fixture.Stacks(fixture.Holder, "fatal_saved") == 1
                && fixture.Stacks(fixture.Target, "fatal_saved") == 0,
            "fatal success 以受救者为 action source：source 状态只落在受救者身上，攻击者不受影响。"
        );
        _test.False(
            fixture.ProbeGate(50),
            "B† success action 当前不求 condition 与 action gate，队列首值 100 应保留给探针。"
        );
    }

    // EA-D10: the generic gate queue, the terrain ability-check queue and the fatal
    // recovery queue are independent; percent recovery does not draw recovery dice.
    private void TestGateRecoveryAndAbilityCheckQueuesStayIndependent()
    {
        using DispatchFixture fixture = DispatchFixture.Create(RngEntryBinding());
        fixture.EquipSourceInstance();
        fixture.Holder.attribute_snapshot.SetValue("strength_modifier", 4);
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 7 });
        fixture.Service.ConfigureAbilityCheckRollValuesForTests(new[] { 19 });
        fixture.Service.ConfigureFatalRecoveryValuesForTests(new[] { 3 });

        BattleEquipmentAbilityAfterHitResult result = fixture.AfterHit(weaponHpDamage: 5);
        string rolls = string.Join(
            ",",
            result.Rolls.Select(roll => $"{roll.ActionId}={roll.RolledValue}:{roll.Passed}")
        );
        _test.Eq(
            rolls,
            "action.rng.gate_marker=7:True,action.rng.break_ground=23:True",
            "通用 gate 取通用队列 7，地形检定取能力检定队列 19+4=23，两者互不借用。"
        );
        _test.Eq(
            fixture.TerrainEffectCount(fixture.Target, "dispatch_broken_ground"),
            1,
            "检定通过后目标格应恰好有一个破碎地形。"
        );

        fixture.Holder.SetCurrentHp(5);
        BattleFatalInterceptResult percent = fixture.FatalIntercept(attacker: fixture.Target);
        _test.True(
            percent.Intercepted
                && percent.WinningInterceptId == "fatal.rng.percent"
                && fixture.Holder.GetCurrentHp() == 25,
            "百分比恢复先赢且恢复到 25，不取恢复骰。"
        );
        fixture.Holder.SetCurrentHp(5);
        BattleFatalInterceptResult dice = fixture.FatalIntercept(attacker: fixture.Target);
        _test.True(
            dice.Intercepted
                && dice.WinningInterceptId == "fatal.rng.dice"
                && fixture.Holder.GetCurrentHp() == 3,
            $"下一次 fatal 走骰子恢复，应取到仍保留的恢复队列值 3。 hp={fixture.Holder.GetCurrentHp()}"
        );
    }

    // EA-D10 control: two fixtures share one deterministic seed. The experiment group first
    // runs damage previews (finalized gate probability, fatal projection) and then the same
    // formal entries as the control group. Formal results and the RNG position afterwards
    // must match; only the two groups of this implementation are compared, no PRNG sequence
    // is hard-coded.
    private void TestPreviewBeforeCommitKeepsFormalRngSequence()
    {
        const long seed = 4242;
        string direct = RunFormalRngEntries(seed, previewFirst: false);
        string previewed = RunFormalRngEntries(seed, previewFirst: true);
        _test.Eq(
            previewed,
            direct,
            "同 seed 下先 preview 后 commit 与直接 commit 的正式结果及之后的 RNG 位置应一致。"
        );
    }

    private string RunFormalRngEntries(long seed, bool previewFirst)
    {
        using DispatchFixture fixture = DispatchFixture.Create(RngEntryBinding());
        fixture.EquipSourceInstance();
        fixture.Holder.attribute_snapshot.SetValue("strength_modifier", 4);
        TrueRandomSeedService.ConfigureDeterministicForTests(seed);
        try
        {
            if (previewFirst)
                PreviewRngEntries(fixture);

            BattleEquipmentAbilityAfterHitResult hit = fixture.AfterHit(weaponHpDamage: 5);
            string rolls = string.Join(
                ",",
                hit.Rolls.Select(roll => $"{roll.ActionId}={roll.RolledValue}:{roll.Passed}")
            );
            int terrain = fixture.TerrainEffectCount(fixture.Target, "dispatch_broken_ground");
            fixture.Holder.SetCurrentHp(5);
            BattleFatalInterceptResult percent = fixture.FatalIntercept(attacker: fixture.Target);
            int hpAfterPercent = fixture.Holder.GetCurrentHp();
            fixture.Holder.SetCurrentHp(5);
            BattleFatalInterceptResult dice = fixture.FatalIntercept(attacker: fixture.Target);
            int hpAfterDice = fixture.Holder.GetCurrentHp();
            int probe = TrueRandomSeedService.RandiRange(1, 1_000_000);
            _test.True(
                hit.Rolls.Count == 2
                    && percent.WinningInterceptId == "fatal.rng.percent"
                    && dice.WinningInterceptId == "fatal.rng.dice",
                $"previewFirst={previewFirst}：正式入口应各自取样（gate、能力检定、恢复骰）。 rolls={rolls} percent={percent.WinningInterceptId} dice={dice.WinningInterceptId}"
            );
            return $"rolls={rolls};terrain={terrain};percent={percent.WinningInterceptId}:{hpAfterPercent};dice={dice.WinningInterceptId}:{hpAfterDice};probe={probe}";
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
        }
    }

    // Non-vacuity guards keep the experiment group meaningful: the finalized gate must be
    // projected as a probability and both fatal candidates must appear in the projection.
    private void PreviewRngEntries(DispatchFixture fixture)
    {
        BattleDamagePreviewResult hitPreview = fixture.Runtime.GetDamageResolver().PreviewDamageEffectTyped(
            fixture.Target,
            fixture.Holder,
            DamageEffect(power: 5),
            DamageResolutionContext.ForSkill("skill.dispatch.preview_hit").WithBattleState(fixture.State)
        );
        _test.True(
            hitPreview.EquipmentActionPreviews.Any(action =>
                action.ActionId == "action.rng.finalized_marker"
                && action.TriggerProbabilityBasisPoints == 5000
                && action.Conditional
                && !action.Applied
            ),
            "preview 组：finalized gate 应投影为 50% 条件动作，而不是正式掷骰。"
        );

        fixture.Holder.SetCurrentHp(5);
        BattleDamagePreviewResult lethalPreview = fixture.Runtime.GetDamageResolver().PreviewDamageEffectTyped(
            fixture.Target,
            fixture.Holder,
            DamageEffect(power: 200),
            DamageResolutionContext.ForSkill("skill.dispatch.preview_lethal").WithBattleState(fixture.State)
        );
        _test.Eq(
            lethalPreview.FatalInterceptPreview.Candidates.Count,
            2,
            "preview 组：致死伤害预览应投影百分比与骰子两个 fatal 候选。"
        );
        fixture.Holder.SetCurrentHp(100);
    }

    private static EquipmentAbilityBindingDefinition RngEntryBinding()
    {
        var breakGround = new ApplyBattleTerrainEffectAfterCheckActionPayloadDefinition
        {
            AnchorSelector = "attack_target",
            TerrainEffectId = "dispatch_broken_ground",
            MoveCostDelta = 1,
            TargetTeamFilter = "any",
            StackBehavior = "ignore_existing",
            DisplayName = "dispatch broken ground",
            RenderOverlayId = "dispatch_broken_ground",
            OverlayPriority = 20,
            CheckAttributeModifierId = "strength_modifier",
            CheckCompare = "gt",
            CheckThreshold = 22,
            NaturalTwentyAutoSuccess = true,
        };
        return new EquipmentAbilityBindingDefinition
        {
            BindingId = "binding.dispatch.rng_queues",
            TraitId = "trait.binding.dispatch.rng_queues",
            Reactions = new[]
            {
                Reaction(
                    "reaction.rng_queues",
                    EquipmentAbilityTriggerKind.OnHit,
                    EquipmentAbilityTimingKind.AfterHit,
                    priority: 0,
                    new[]
                    {
                        Action(
                            "action.rng.gate_marker",
                            EquipmentAbilityActionKind.ApplyStatus,
                            ApplyStatus("rng_gate_marker"),
                            gate: Gate(50)
                        ),
                        Action(
                            "action.rng.break_ground",
                            EquipmentAbilityActionKind.ApplyBattleTerrainEffectAfterCheck,
                            breakGround
                        ),
                    }
                ),
                // Only reached by previews here; formal finalized damage never fires in D10.
                Reaction(
                    "reaction.rng_finalized",
                    EquipmentAbilityTriggerKind.OnDamageTakenFinalized,
                    EquipmentAbilityTimingKind.AfterDamage,
                    priority: 0,
                    new[]
                    {
                        Action(
                            "action.rng.finalized_marker",
                            EquipmentAbilityActionKind.ApplyStatus,
                            ApplyStatus("rng_finalized_marker")
                        ),
                    },
                    gate: Gate(50)
                ),
            },
            FatalIntercepts = new[]
            {
                PercentFatalIntercept("fatal.rng.percent", 100, Array.Empty<EquipmentAbilityActionDefinition>()),
                new EquipmentFatalInterceptDefinition
                {
                    InterceptId = "fatal.rng.dice",
                    ResolutionOrder = 200,
                    ProtectionPriority = 100,
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                    MaxAttemptsPerPeriod = 1,
                    ConsumeOnAttempt = true,
                    RecoveryKind = EquipmentFatalInterceptRecoveryKind.HpDice,
                    RecoveryDice = Dice(1, 10),
                },
            },
        };
    }

    // EA-D12: the enter-radius lane exposes entered_unit_id and passes the entered unit as
    // the ordinary target; detached clones never trigger the canonical reaction.
    private void TestEnterRadiusUsesEnteredFactAndTargetSelector()
    {
        var enteredIsRadiusEnemy = new EquipmentConditionGroupDefinition
        {
            Mode = "all",
            Conditions = new[]
            {
                new EquipmentAbilityConditionDefinition
                {
                    ConditionId = "condition.entered_is_radius_enemy",
                    Kind = EquipmentAbilityConditionKind.CompareFact,
                    PayloadDefinition = new CompareFactConditionPayloadDefinition
                    {
                        Left = new EquipmentAbilityFactQueryDefinition
                        {
                            QueryKind = "fact",
                            FactId = EquipmentAbilityFactKind.EnteredUnitId,
                            Subject = "source",
                            ValueKind = "string_name",
                        },
                        Compare = "eq",
                        Right = new EquipmentAbilityFactQueryDefinition
                        {
                            QueryKind = "literal",
                            ValueKind = "string_name",
                            StringNameLiteral = "radius_enemy",
                        },
                    },
                },
            },
        };
        EquipmentAbilityBindingDefinition binding = SingleReactionBinding(
            "binding.dispatch.enter_radius",
            Reaction(
                "reaction.enter_radius",
                EquipmentAbilityTriggerKind.OnUnitEnterRadius,
                EquipmentAbilityTimingKind.AfterUnitEnter,
                priority: 0,
                new[]
                {
                    Action(
                        "action.enter_radius.zap",
                        EquipmentAbilityActionKind.DealDamage,
                        new DealDamageActionPayloadDefinition
                        {
                            TargetSelector = "target",
                            Dice = Dice(1, 1),
                            DamageType = "lightning",
                        },
                        condition: enteredIsRadiusEnemy
                    ),
                },
                radius: 2,
                targetTeamFilter: "enemy"
            )
        );
        using DispatchFixture fixture = DispatchFixture.Create(binding);
        BattleUnitState entering = fixture.AddEnemy("radius_enemy", new Vector2I(5, 1), hp: 10);
        BattleUnitState decoy = fixture.AddEnemy("radius_decoy", new Vector2I(1, 5), hp: 10);

        using (BattleEventBatch batch = fixture.IssueMove(entering, new Vector2I(3, 1)))
        {
            _test.True(
                entering.GetAnchorCoord() == new Vector2I(3, 1)
                    && entering.GetCurrentHp() == 9
                    && fixture.Holder.GetCurrentHp() == 100,
                $"进入者应作为普通 target 受到 1 点伤害，持有者不受影响。 coord={entering.GetAnchorCoord()} hp={entering.GetCurrentHp()} logs={string.Join(" | ", batch?.LogLinesTyped ?? Array.Empty<string>())}"
            );
            _test.True(
                batch?.ChangedUnitIdsTyped.Contains(entering.unit_id) == true,
                "真实 Move 命令的 batch 应包含进入者 changed unit。"
            );
        }

        using (BattleEventBatch batch = fixture.IssueMove(decoy, new Vector2I(1, 3)))
        {
            _test.True(
                decoy.GetAnchorCoord() == new Vector2I(1, 3) && decoy.GetCurrentHp() == 10,
                $"entered_unit_id 不匹配的进入者不应触发伤害。 coord={decoy.GetAnchorCoord()} hp={decoy.GetCurrentHp()}"
            );
        }

        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(
            fixture.State,
            fixture.Holder,
            entering
        );
        try
        {
            BattleUnitState clone = detached.GetUnit(entering.unit_id);
            using var batch = new BattleEventBatch();
            int resolved = fixture.Service.ResolveUnitEnterRadius(clone, new Vector2I(5, 1), batch);
            _test.True(
                resolved == 0 && entering.GetCurrentHp() == 9 && clone.GetCurrentHp() == 9,
                "detached clone 不是 canonical 单位引用，进入半径入口应返回 0 且不改任何 HP。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(detached.State);
        }
    }

    private static EquipmentFatalInterceptDefinition PercentFatalIntercept(
        string interceptId,
        int resolutionOrder,
        EquipmentAbilityActionDefinition[] successActions
    ) =>
        new()
        {
            InterceptId = interceptId,
            ResolutionOrder = resolutionOrder,
            ProtectionPriority = 100,
            UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
            MaxAttemptsPerPeriod = 1,
            ConsumeOnAttempt = true,
            RecoveryKind = EquipmentFatalInterceptRecoveryKind.MaxHpPercent,
            RecoveryPercentBasisPoints = 2500,
            SuccessActions = successActions,
        };

    private static EquipmentAbilityBindingDefinition AttackCheckBinding(bool withOutcome)
    {
        EquipmentOutcomeTableDefinition outcome = withOutcome
            ? new EquipmentOutcomeTableDefinition
            {
                TableId = "table.attack_check",
                Roll = Dice(1, 100),
                Entries = new[]
                {
                    new EquipmentOutcomeEntryDefinition
                    {
                        MinRoll = 1,
                        MaxRoll = 100,
                        Actions = new[]
                        {
                            Action(
                                "action.attack_check.outcome",
                                EquipmentAbilityActionKind.ApplyStatus,
                                ApplyStatus("attack_outcome_marker")
                            ),
                        },
                    },
                },
            }
            : null;
        return SingleReactionBinding(
            withOutcome ? "binding.dispatch.attack_check_outcome" : "binding.dispatch.attack_check",
            Reaction(
                "reaction.attack_check",
                EquipmentAbilityTriggerKind.OnAttackCheck,
                EquipmentAbilityTimingKind.AfterAttackCheck,
                priority: 0,
                new[]
                {
                    Action(
                        "action.attack_check.set",
                        EquipmentAbilityActionKind.ModifyAbilityState,
                        SetState(OrderStateKey, 7),
                        gate: Gate(50)
                    ),
                    Action(
                        "action.attack_check.consume",
                        EquipmentAbilityActionKind.ConsumeStatusStacks,
                        ConsumeStacks("attack_token", 1)
                    ),
                },
                gate: Gate(50),
                outcome: outcome
            )
        );
    }

    private static EquipmentAbilityBindingDefinition CooldownBinding(
        EquipmentAbilityTriggerKind trigger,
        EquipmentAbilityTimingKind timing,
        EquipmentRollGateDefinition gate
    )
    {
        return Binding(
            $"binding.dispatch.cooldown.{trigger}",
            new[]
            {
                Reaction(
                    $"reaction.cooldown.{trigger}",
                    trigger,
                    timing,
                    priority: 0,
                    new[]
                    {
                        Action(
                            $"action.cooldown.{trigger}",
                            EquipmentAbilityActionKind.ModifyAbilityState,
                            AddState(OrderStateKey, 1),
                            condition: HasStatus(GateOpenStatusId),
                            gate: gate
                        ),
                    },
                    cooldownTu: CooldownTu
                ),
            },
            grants: new[]
            {
                new EquipmentGrantedActionDefinition
                {
                    GrantedActionId = DispatchFixture.GrantId,
                    GrantedKind = EquipmentGrantedActionKind.Skill,
                    SkillId = DispatchFixture.GrantSkillId,
                },
            }
        );
    }

    // Same edge payload shape as void.boundary_cut, plus an optional reaction cooldown.
    private static EquipmentAbilityBindingDefinition EdgeFeatureBinding(int cooldownTu) =>
        SingleReactionBinding(
            $"binding.dispatch.edge_feature.cd{cooldownTu}",
            Reaction(
                "reaction.edge_feature",
                EquipmentAbilityTriggerKind.OnHit,
                EquipmentAbilityTimingKind.AfterHit,
                priority: 0,
                new[]
                {
                    Action(
                        "action.edge_feature.rift",
                        EquipmentAbilityActionKind.ApplyEdgeFeature,
                        new ApplyEdgeFeatureActionPayloadDefinition
                        {
                            FromSelector = "source",
                            ToSelector = "attack_target",
                            DurationTu = 80,
                            MaxActiveEdges = 3,
                            RefreshExisting = true,
                            RequireAdjacent = true,
                            FeatureKind = "wall",
                            RenderKind = "wall",
                            RenderLayers = 1,
                            BlocksMove = true,
                            BlocksOccupancy = true,
                            BlocksLos = false,
                            InteractionKind = "none",
                            StateTag = EdgeStateTag,
                        }
                    ),
                },
                cooldownTu: cooldownTu
            )
        );

    private static EquipmentAbilityBindingDefinition SingleReactionBinding(
        string bindingId,
        EquipmentAbilityReactionDefinition reaction
    ) => Binding(bindingId, new[] { reaction });

    private static EquipmentAbilityBindingDefinition Binding(
        string bindingId,
        EquipmentAbilityReactionDefinition[] reactions,
        string activationStatusId = "",
        EquipmentGrantedActionDefinition[] grants = null
    ) =>
        new()
        {
            BindingId = bindingId,
            TraitId = $"trait.{bindingId}",
            ActivationStatusId = activationStatusId,
            Reactions = reactions,
            GrantedActions = grants ?? Array.Empty<EquipmentGrantedActionDefinition>(),
            StateSchemas = new[]
            {
                new EquipmentAbilityStateSchemaDefinition
                {
                    StateKey = OrderStateKey,
                    OwnerScope = "unit",
                    ValueKind = "int",
                    ResetTiming = "per_battle",
                },
            },
        };

    private static EquipmentAbilityReactionDefinition Reaction(
        string reactionId,
        EquipmentAbilityTriggerKind trigger,
        EquipmentAbilityTimingKind timing,
        int priority,
        EquipmentAbilityActionDefinition[] actions,
        EquipmentRollGateDefinition gate = null,
        EquipmentOutcomeTableDefinition outcome = null,
        string onceScope = "",
        int cooldownTu = 0,
        int radius = 0,
        string targetTeamFilter = ""
    ) =>
        new()
        {
            ReactionId = reactionId,
            Trigger = trigger,
            Timing = timing,
            Priority = priority,
            RollGate = gate,
            OutcomeTable = outcome,
            OnceScope = onceScope,
            CooldownTu = cooldownTu,
            Radius = radius,
            TargetTeamFilter = targetTeamFilter,
            Actions = actions,
        };

    private static EquipmentAbilityActionDefinition Action(
        string actionId,
        EquipmentAbilityActionKind kind,
        EquipmentAbilityActionPayloadDefinition payload,
        EquipmentConditionGroupDefinition condition = null,
        EquipmentRollGateDefinition gate = null
    ) =>
        new()
        {
            ActionId = actionId,
            Kind = kind,
            PayloadDefinition = payload,
            ConditionGroup = condition,
            RollGate = gate,
        };

    private static ModifyAbilityStateActionPayloadDefinition SetState(string key, int value) =>
        new() { TargetSelector = "source", StateKey = key, Operation = "set", IntDelta = value };

    private static ModifyAbilityStateActionPayloadDefinition AddState(string key, int delta) =>
        new() { TargetSelector = "source", StateKey = key, Operation = "add", IntDelta = delta };

    private static ApplyStatusActionPayloadDefinition ApplyStatus(string statusId) =>
        new()
        {
            TargetSelector = "source",
            StatusId = statusId,
            DurationTu = 600,
            StackDelta = 1,
            StackBehavior = "add",
            StackLimit = 64,
        };

    private static ClearStatusActionPayloadDefinition ClearStatus(string statusId) =>
        new() { TargetSelector = "source", StatusId = statusId };

    private static ConsumeStatusStacksActionPayloadDefinition ConsumeStacks(string statusId, int count) =>
        new()
        {
            TargetSelector = "source",
            StatusId = statusId,
            Count = count,
            RequireSourceUnitMatch = false,
        };

    private static AddDamageDiceActionPayloadDefinition AddDice(int sides) =>
        new() { Dice = Dice(1, sides) };

    private static DiceExpressionDefinition Dice(int count, int sides) =>
        new()
        {
            Terms = new[] { new DiceExpressionTermDefinition { DiceCount = count, DiceSides = sides } },
        };

    private static EquipmentRollGateDefinition Gate(int threshold) =>
        new() { Roll = Dice(1, 100), Compare = "lte", Threshold = threshold };

    private static CombatEffectDefinition DamageEffect(int power) =>
        TestSkillDefinitionProjection.BuildEffect(
            "damage",
            effectTargetTeamFilter: "enemy",
            power: power,
            damageTag: "physical_slash"
        );

    private static EquipmentConditionGroupDefinition HasStatus(string statusId) =>
        new()
        {
            Mode = "all",
            Conditions = new[]
            {
                new EquipmentAbilityConditionDefinition
                {
                    ConditionId = $"condition.has_{statusId}",
                    Kind = EquipmentAbilityConditionKind.HasStatus,
                    PayloadDefinition = new HasStatusConditionPayloadDefinition
                    {
                        Subject = "source",
                        StatusId = statusId,
                    },
                },
            },
        };

    private sealed class DispatchFixture : IDisposable
    {
        internal static readonly StringName GrantId = "grant.dispatch.cooldown";
        internal static readonly StringName GrantSkillId = "dispatch_granted_skill";

        private readonly BattleEquipmentAbilitySourceState _source;

        private DispatchFixture(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState holder,
            BattleUnitState target,
            BattleEquipmentAbilitySourceState source
        )
        {
            Runtime = runtime;
            State = state;
            Holder = holder;
            Target = target;
            _source = source;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Holder { get; }
        internal BattleUnitState Target { get; }
        internal BattleEquipmentAbilityRuntimeService Service =>
            Runtime._equipment_ability_runtime_service;

        internal static DispatchFixture Create(params EquipmentAbilityBindingDefinition[] bindings)
        {
            var index = new Dictionary<StringName, EquipmentAbilityBindingDefinition>();
            foreach (EquipmentAbilityBindingDefinition binding in bindings)
                index[binding.BindingId] = binding;
            var runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: index);
            var resolver = new FixedRollDamageResolver();
            BattleTestFixture.ConfigureDamageResolverForTests(runtime, resolver);
            BattleTestFixture.ConfigureHitResolverForTests(runtime, resolver.GetHitResolver());

            BattleUnitState holder = Unit("dispatch_holder", "heroes", new Vector2I(1, 1));
            BattleUnitState target = Unit("dispatch_target", "enemies", new Vector2I(2, 1));
            BattleState state = BattleTestFixture.BuildFlatState(
                "equipment_dispatch_contract",
                new Vector2I(8, 6)
            );
            BattleTestFixture.InstallUnits(state, new[] { holder }, new[] { target });
            runtime.SetupStateForTests(state);
            var source = new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "projected:eq_dispatch_contract",
                EquipmentDefId = "item.test.dispatch_contract",
                SourceEquipmentInstanceId = "eq_dispatch_contract",
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = bindings
                    .Where(binding => binding.ActivationStatusId == "")
                    .Select(binding => binding.BindingId)
                    .ToList(),
            };
            holder.ReplaceEquipmentAbilityProjectionTyped(
                new[] { source },
                temporalProgressModifiers: null
            );
            return new DispatchFixture(runtime, state, holder, target, source);
        }

        internal void SetBattleTu(int currentTu) => State.timeline.current_tu = currentTu;

        internal BattleEquipmentAbilityAfterHitResult AfterHit(
            int forcedRollValue = 0,
            int weaponHpDamage = 0
        )
        {
            using var batch = new BattleEventBatch();
            return Service.ResolveAfterHit(
                new BattleEquipmentAbilityAfterHitContext
                {
                    SourceUnit = Holder,
                    TargetUnit = Target,
                    BattleState = State,
                    AttackSucceeded = true,
                    ForcedRollValue = forcedRollValue,
                    WeaponHpDamage = weaponHpDamage,
                    Batch = batch,
                }
            );
        }

        internal BattleFatalInterceptResult FatalIntercept(BattleUnitState attacker)
        {
            using var batch = new BattleEventBatch();
            return Service.ResolveFatalIntercept(
                new BattleFatalInterceptContext
                {
                    SourceUnit = attacker,
                    TargetUnit = Holder,
                    BattleState = State,
                    DeathContext = BattleDeathResolutionRules.NormalFatalContext(),
                    HpBefore = Math.Max(Holder.GetCurrentHp(), 0),
                    HpDamage = Math.Max(Holder.GetCurrentHp(), 0) + 1,
                    ProjectedHp = -1,
                    WorldStep = 0,
                    Batch = batch,
                }
            );
        }

        // Fatal usage ledgers resolve the projected source instance on the holder.
        internal void EquipSourceInstance()
        {
            var equipment = new EquipmentState();
            equipment.SetEquippedEntry(
                "main_hand",
                _source.EquipmentDefId,
                new[] { new StringName("main_hand") },
                EquipmentInstanceState.CreateInstance(
                    _source.EquipmentDefId,
                    _source.SourceEquipmentInstanceId
                )
            );
            Holder.SetEquipmentView(equipment);
        }

        internal BattleUnitState AddEnemy(StringName unitId, Vector2I coord, int hp)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, "enemies", coord, currentHp: hp);
            State.SetUnit(unit);
            State.enemy_unit_ids.Add(unit.unit_id);
            Runtime.GetGridService().PlaceUnit(State, unit, coord, ignore_height: true);
            return unit;
        }

        internal BattleEventBatch IssueMove(BattleUnitState mover, Vector2I destination)
        {
            mover.WithCombatResourcesForTest(ap: 2, movePoints: 6);
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = mover.unit_id;
            return Runtime.IssueCommand(
                new BattleCommand
                {
                    CommandKind = BattleCommandKind.Move,
                    unit_id = mover.unit_id,
                    target_coord = destination,
                }
            );
        }

        internal void ActivateHolder()
        {
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = Holder.unit_id;
        }

        internal int TerrainEffectCount(BattleUnitState unit, StringName effectId) =>
            State.GetCell(unit.GetAnchorCoord())
                ?.timed_terrain_effects
                .Count(effect => effect?.effect_id == effectId) ?? 0;

        internal int TemporaryEdgeCount() => State.GetTemporaryEdgeFeaturesTyped().Count;

        internal bool HasRiftEdgeBetweenHolderAndTarget()
        {
            BattleEdgeFaceState edge = Runtime.GetGridService().GetEdgeFace(
                State,
                Holder.GetAnchorCoord(),
                Target.GetAnchorCoord()
            );
            return edge != null
                && edge.feature_state_tag == EdgeStateTag
                && edge.BlocksMove()
                && !Runtime.GetGridService().CanTraverse(
                    State,
                    Holder.GetAnchorCoord(),
                    Target.GetAnchorCoord()
                );
        }

        internal bool AttackCheck() =>
            Service.ResolveAttackCheck(
                new BattleEquipmentAbilityAttackCheckContext
                {
                    SourceUnit = Holder,
                    TargetUnit = Target,
                    BattleState = State,
                    AttackSucceeded = true,
                }
            );

        internal bool TurnEnd() =>
            Service.ResolveTurnEnd(
                new BattleEquipmentAbilityTurnEndContext { SourceUnit = Holder, BattleState = State }
            );

        internal void OnKill()
        {
            using var batch = new BattleEventBatch();
            Service.ResolveOnKill(
                new BattleEquipmentAbilityOnKillContext
                {
                    SourceUnit = Holder,
                    DefeatedUnit = Target,
                    BattleState = State,
                    Batch = batch,
                }
            );
        }

        internal void GrantedSkillUsed(bool preview)
        {
            using var batch = new BattleEventBatch();
            Service.ResolveGrantedSkillUsed(
                new BattleEquipmentAbilityGrantedSkillUsedContext
                {
                    SourceUnit = Holder,
                    TargetUnit = Target,
                    BattleState = State,
                    Batch = batch,
                    BindingId = $"binding.dispatch.cooldown.{EquipmentAbilityTriggerKind.OnGrantedSkillUsed}",
                    GrantedActionId = GrantId,
                    SkillId = GrantSkillId,
                    IsPreview = preview,
                }
            );
        }

        internal IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> BonusDiceQuery() =>
            Service.CollectBonusDamageDiceOnHit(
                new BattleEquipmentAbilityBonusDamageDiceContext
                {
                    SourceUnit = Holder,
                    TargetUnit = Target,
                    BattleState = State,
                    AttackSucceeded = true,
                }
            );

        internal bool ProbeGate(int threshold) =>
            Service.RollGatePasses(Gate(threshold), "probe", "probe", "probe", 0, null);

        internal void GiveStatus(
            BattleUnitState unit,
            string statusId,
            int stacks,
            bool consumeAfterNormalTurn = false
        )
        {
            unit.SetStatusEffect(
                new BattleStatusEffectState
                {
                    status_id = statusId,
                    source_unit_id = Holder.unit_id,
                    stacks = stacks,
                    stack_limit = 64,
                    duration = -1,
                    consume_after_normal_turn = consumeAfterNormalTurn,
                }
            );
        }

        internal int Stacks(BattleUnitState unit, string statusId) =>
            unit.GetStatusEffect(statusId)?.stacks ?? 0;

        internal int ReadState(EquipmentAbilityBindingDefinition binding, string stateKey)
        {
            StringName chargeKey = EquipmentAbilityStateRules.BuildBindingStateChargeKey(
                new BattleEquipmentAbilitySourceReadView(_source),
                binding,
                stateKey
            );
            return EquipmentAbilityStateRules.GetAbilityStateValue(
                Holder,
                binding,
                chargeKey,
                stateKey,
                0
            );
        }

        internal int CooldownCharge(EquipmentAbilityBindingDefinition binding)
        {
            EquipmentAbilityReactionDefinition reaction = binding.Reactions[0];
            StringName chargeKey = BattleEquipmentAbilityStateResolver.BuildReactionCooldownChargeKey(
                new BattleEquipmentAbilitySourceReadView(_source),
                binding,
                reaction,
                reaction.Actions[0]
            );
            return Holder.GetPerBattleChargeTyped(chargeKey, -1);
        }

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
