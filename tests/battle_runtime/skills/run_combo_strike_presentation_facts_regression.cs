using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_combo_strike_presentation_facts_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestMissAndFrozenSnapshots();
            TestStopsWithoutInventingStages();
            TestShieldAndCriticalFacts();
            TestBarrierBeforeFirstStage();
            TestFixedRepeatContinuesAfterMiss();
            TestStageGuardAndLevels();
            TestNestedFactsAndOuterCounterattack();
            TestSynchronousEquipmentRetaliationSnapshots();
            TestAggregationRetainsGameplayChanges();
            TestRejectedCommand();
        }
        catch (Exception exception) { _test.Fail($"Combo presentation facts: {exception}"); }
        finally { RequestTestExit(_test.Finish("Combo strike presentation facts regression")); }
    }

    private void TestMissAndFrozenSnapshots()
    {
        using var fixture = new Fixture();
        using BattleEventBatch batch = fixture.Execute();
        BattleRepeatAttackPresentation fact = SingleFact(batch);
        _test.Eq(fact.Stages.Count, 4, "三次成功后一次失败保留四个真实出手。");
        _test.Eq(fact.Stages.Count(stage => stage.Hit), 3, "失败段不能增加命中数。");
        _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.Miss, "未命中由真实退出分支记录。");
        _test.Eq(fixture.Actor.GetCurrentStamina(), 55, "首段30与三次追加5体力只由正式命令支付。");
        AssertOrderedSnapshots(fact);
        _test.Eq(fact.Stages[^1].HpDamage, 0, "失败段不制造伤害。");
        _test.Eq(fact.Stages[^1].TargetBefore.Hp, fact.Stages[^1].TargetAtImpact.Hp, "失败段保留真实HP。");
        int originalHp = fact.Stages[0].TargetBefore.Hp;
        int firstImpactHp = fact.Stages[0].TargetAtImpact.Hp;
        Vector2I originalAnchor = fact.TargetBefore.Anchor;
        fixture.Target.SetCurrentHp(1);
        fixture.Target.SetAnchorCoord(new(4, 4));
        fixture.Target.SetFacing(BattleFacing.North);
        _test.Eq(fact.Stages[0].TargetBefore.Hp, originalHp, "live单位后续变更不会污染段前快照。");
        _test.Eq(fact.Stages[0].TargetAtImpact.Hp, firstImpactHp, "live单位后续变更不会污染接触快照。");
        _test.Eq(fact.TargetBefore.Anchor, originalAnchor, "事实不保存live坐标引用。");
        BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(batch);
        _test.Eq(delta.ActionPresentations.Single().As<BattleRepeatAttackPresentation>().Stages.Count, 4, "delta完整保序携带段事实。");

        using var firstMiss = new Fixture(successfulStages: 0);
        using BattleEventBatch missBatch = firstMiss.Execute();
        BattleRepeatAttackPresentation miss = SingleFact(missBatch);
        _test.Eq(miss.Stages.Count, 1, "首段失败也保留一次空挥。");
        _test.False(miss.Stages[0].Hit, "首段失败没有虚假命中。");
        _test.Eq(firstMiss.Target.GetCurrentHp(), 100, "首段失败不伤害目标。");
    }

    private void TestStopsWithoutInventingStages()
    {
        using (var fixture = new Fixture(stamina: 40, successfulStages: 32))
        {
            using BattleEventBatch batch = fixture.Execute();
            BattleRepeatAttackPresentation fact = SingleFact(batch);
            _test.Eq(fact.Stages.Count, 3, "40体力只允许三次出手，不伪造第四段空挥。");
            _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.InsufficientResource, "资源不足有独立结束原因。");
            _test.Eq(fixture.Actor.GetCurrentStamina(), 0, "实际资源归零。");
        }
        using (var fixture = new Fixture(successfulStages: 32))
        {
            fixture.Actor.SetStatusEffect(new BattleStatusEffectState
                { status_id = "crown_break_broken_hand", stacks = 1, duration = 100 });
            using BattleEventBatch batch = fixture.Execute();
            BattleRepeatAttackPresentation fact = SingleFact(batch);
            _test.Eq(fact.Stages.Count, 1, "追击封锁仍允许首段但没有后续假段。");
            _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.FollowUpLocked, "追击受阻不能误报未命中。");
        }
        using (var fixture = new Fixture(successfulStages: 32))
        {
            fixture.Target.SetCurrentHp(1);
            using BattleEventBatch batch = fixture.Execute();
            BattleRepeatAttackPresentation fact = SingleFact(batch);
            _test.Eq(fact.Stages.Count, 1, "击杀停止后续出手。");
            _test.True(fact.TargetBefore.IsAlive && !fact.Stages[0].TargetAtImpact.IsAlive,
                "接触前目标保留，接触事实包含真实倒地。");
            _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.TargetDown, "击杀记录目标倒地原因。");
        }
    }

    private void TestShieldAndCriticalFacts()
    {
        using (var fixture = new Fixture(stamina: 30, successfulStages: 1))
        {
            fixture.Target.ReplaceShieldStateTyped(50, 50, 100, "combo_test_shield", fixture.Target.unit_id, "test");
            using BattleEventBatch batch = fixture.Execute();
            BattleRepeatAttackPresentationStage stage = SingleFact(batch).Stages.Single();
            _test.True(stage.Hit && stage.ShieldAbsorbed > 0, "全护盾仍是真实命中并记录吸收。");
            _test.Eq(stage.HpDamage, 0, "全护盾不能将通用Damage冒充HP损失。");
            _test.Eq(stage.TargetBefore.Hp, stage.TargetAtImpact.Hp, "全护盾保持HP。");
            _test.True(stage.TargetAtImpact.Shield < stage.TargetBefore.Shield, "护盾快照在接触时改变。");
        }
        using (var fixture = new Fixture(stamina: 30, successfulStages: 1, critical: true))
        {
            using BattleEventBatch batch = fixture.Execute();
            _test.True(SingleFact(batch).Stages.Single().CriticalHit, "暴击来自真实解析metadata。");
        }
    }

    private void TestFixedRepeatContinuesAfterMiss()
    {
        using var fixture = new Fixture(skill: ComboStrikePresentationFixture.FixedRepeatSkill(), firstMissThenHit: true);
        using BattleEventBatch batch = fixture.Execute();
        BattleRepeatAttackPresentation fact = SingleFact(batch);
        _test.Eq(fact.Stages.Count, 3, "固定连击完整捕获三段。");
        _test.False(fact.Stages[0].Hit, "固定连击保留首段失败。");
        _test.True(fact.Stages[1].Hit && fact.Stages[2].Hit, "固定连击失败后继续按真实规则命中。");
        _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.Completed, "固定段数结束记录完成。");
        AssertOrderedSnapshots(fact);
    }

    private void TestBarrierBeforeFirstStage()
    {
        using var fixture = new Fixture();
        var barrier = new BattleBarrierInstanceState
        {
            BarrierInstanceId = "combo_barrier", ProfileId = "combo_barrier", DisplayName = "连击测试屏障",
            SourceUnitId = "barrier_owner", AnchorCoord = fixture.Target.GetAnchorCoord(),
            RadiusCells = 0, AreaPattern = "diamond", RemainingTu = 100, CatchAllProjectedEffects = true,
        };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "combo_layer", DisplayName = "屏障" } });
        fixture.State.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        using BattleEventBatch batch = fixture.Execute();
        // The batch retains contacts for consumers without an owning action;
        // the publication boundary removes contacts embedded in that action.
        BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(batch);
        _test.Eq(delta.ActionPresentations.Count, 1, "正式发布队列只播放一次已聚合的屏障连击动作。");
        BattleRepeatAttackPresentation fact = delta.ActionPresentations.Single().As<BattleRepeatAttackPresentation>();
        _test.True(fact != null, "屏障阻挡发布连击typed事实。");
        _test.Eq(fact.BarrierInteractions.Count, 1, "真实屏障接触由连击动作持有。");
        _test.True(batch.ActionPresentations.OfType<BattleBarrierPresentation>().All(contact =>
            fact.BarrierInteractions.Any(embedded => ReferenceEquals(embedded, contact))),
            "批次中的屏障接触与动作嵌入同一事实，不另造重复接触。");
        _test.Eq(fact.Stages.Count, 0, "屏障提前阻挡不能伪造已执行攻击段。");
        _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.BarrierBlocked, "屏障阻挡有独立结束原因。");
        _test.True(fact.BlockedCoord.HasValue, "有实际拦截时保存权威接触点。");
        _test.Eq(fixture.Target.GetCurrentHp(), 100, "屏障阻挡不伤害目标。");
    }

    private void TestStageGuardAndLevels()
    {
        using (var fixture = new Fixture(stamina: 300, successfulStages: 40, targetHp: 1000))
        {
            using BattleEventBatch batch = fixture.Execute();
            BattleRepeatAttackPresentation fact = SingleFact(batch);
            _test.Eq(fact.Stages.Count, BattleRepeatAttackEffectRules.StageGuard, "内部保护边界保留全部真实段。");
            _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.StageLimit, "保护结束不能误报体力不足。");
            AssertOrderedSnapshots(fact);
        }
        foreach (int level in new[] { 2, 4, 7 })
        {
            using var fixture = new Fixture(level: level);
            using BattleEventBatch batch = fixture.Execute();
            _test.Eq(SingleFact(batch).Stages.Count, 4, "不同等级事实仍以实际出手为准。");
        }
    }

    private void TestRejectedCommand()
    {
        using var fixture = new Fixture(stamina: 0);
        using BattleEventBatch batch = fixture.Execute();
        _test.Eq(batch.ActionPresentations.Count, 0, "首付不足不生成成功动作事实。");
        _test.Eq(fixture.Target.GetCurrentHp(), 100, "拒绝命令不伤害目标。");
    }

    private void TestNestedFactsAndOuterCounterattack()
    {
        StringName counterId = "combo_counter_action";
        SkillDefinition counter = TestSkillDefinitionProjection.BuildSkill(counterId,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(counterId,
                new[] { TestSkillDefinitionProjection.BuildEffect("damage", addWeaponDice: true,
                    useWeaponPhysicalDamageTag: true) }, rangeValue: 1, staminaCost: 2));
        using var fixture = new Fixture(additionalSkill: counter);
        foreach (BattleUnitState unit in new[] { fixture.Actor, fixture.Target })
            unit.SetStatusEffect(new BattleStatusEffectState
                { status_id = "facing_locked", stacks = 1, duration = 100, lock_facing = true });
        fixture.Target.attribute_snapshot.SetValue("stamina_max", 100);
        fixture.Target.SetCurrentStamina(100);
        fixture.Target.SetKnownSkillLevelTyped(counterId, 1);
        ComboStrikePresentationFixture.ApplyWeapon(fixture.Target);
        fixture.Target.InitializeReactionBudgetTyped(0, new BattleReactionBudgetConfig(3, 60), startFull: true);
        fixture.Target.ReplaceCounterattackCapabilitiesTyped(new[]
        {
            new BattleCounterattackCapability("combo_counter", BattleCounterattackTriggerKind.MeleeHitReceived,
                SelectionPriority: 1, ChancePercent: 100, AttackRollBonus: 0, WeaponActionDefinitionId: counterId),
        });
        using BattleEventBatch batch = fixture.Execute();
        _test.Eq(batch.ActionPresentations.Count, 2,
            "被锁向者每段内部近战事实合并，整组之后仅保留一次真实反击动作。");
        _test.True(batch.ActionPresentations[0].As<BattleRepeatAttackPresentation>() != null, "连击组先于外层反击。");
        _test.True(batch.ActionPresentations[1].As<BattleMeleeStrikePresentation>() != null, "外层反击没有被段scope吞掉。");
        BattleRepeatAttackPresentation fact = batch.ActionPresentations[0].As<BattleRepeatAttackPresentation>();
        _test.Eq(fact.Stages.Count, 4, "nested近战捕获不改变原先四次出手。");
        _test.True(fact.Stages.All(stage => stage.SourceAtImpact.Hp == 100), "段间没有虚构通用反击。");
        _test.Eq(fixture.Hits.ReactionCalls, 1, "整次逻辑连击只执行一次反击。");
        _test.Eq(fixture.Target.GetCurrentStamina(), 98, "整组反击只扣一次体力。");
        _test.Eq(fixture.Target.CaptureReactionRawTyped().ChargesRemaining, 2, "整组反击只用一份反应预算。");
        _test.True(fixture.Actor.GetCurrentHp() < 100, "最终runtime包含外层反击真实伤害。");
        _test.Eq(fact.UnitsAfter.Single(unit => unit.UnitId == fixture.Actor.unit_id).Hp, 100,
            "组后snapshot明确止于外层反击之前。");
    }

    private void TestAggregationRetainsGameplayChanges()
    {
        using var fixture = new Fixture();
        using BattleEventBatch command = fixture.Execute();
        BattleUnitState mover = fixture.State.GetUnit("combo_sentinel");
        mover.control_mode = "manual";
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.active_unit_id = mover.unit_id;
        using BattleEventBatch movement = fixture.Runtime.IssueCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Move, unit_id = mover.unit_id,
            target_coord = mover.GetAnchorCoord() + Vector2I.Up,
        });
        _test.Eq(movement.Presentations<BattleMovementPresentation>().Count, 1, "聚合回归使用正式移动命令产生旁路动作事实。");
        using var combined = new BattleEventBatch();
        combined.MergeFrom(command);
        int logsBefore = combined.LogLinesTyped.Count;
        using (BattleEventBatch.ActionPresentationAggregationScope outer = combined.BeginActionPresentationAggregation())
        {
            combined.MergeFrom(command);
            combined.MergeFrom(movement);
            using (combined.BeginActionPresentationAggregation())
            {
                combined.MergeFrom(command);
                combined.MergeFrom(movement);
            }
            _test.True(outer.ChangedUnitIds.Contains(fixture.Target.unit_id),
                "嵌套merge即使mark已有unit，也记录该段参与者。");
        }
        BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(combined);
        _test.Eq(delta.ActionPresentations.Count, 1, "nestedscope去掉内部动作重播，保留scope之前真实动作。");
        _test.Eq(delta.Presentations<BattleMovementPresentation>().Count, 0, "scope同时收拢movement旁路列表，避免被旧播放入口重播。");
        _test.True(combined.LogLinesTyped.Count > logsBefore, "聚合作用域保留所有真实日志。");
        _test.True(combined.ContainsChangedUnitId(fixture.Target.unit_id), "聚合作用域保留正式变更标记。");
        combined.MergeFrom(command);
        _test.Eq(BattlePresentationDeltaFactory.Create(combined).ActionPresentations.Count, 2,
            "scope关闭后新的外层动作照常发布。");
    }

    private void TestSynchronousEquipmentRetaliationSnapshots()
    {
        StringName triggeredId = "combo_equipment_retaliation";
        SkillDefinition triggered = TestSkillDefinitionProjection.BuildSkill(triggeredId,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(triggeredId,
                new[] { TestSkillDefinitionProjection.BuildEffect("damage", power: 7, damageTag: "fire") },
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 99));
        var binding = new EquipmentAbilityBindingDefinition
        {
            BindingId = "combo_retaliation_binding", TraitId = "trait.combo_retaliation",
            Reactions = new[]
            {
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = "combo_retaliation_damage", Trigger = EquipmentAbilityTriggerKind.OnDamageTakenFinalized,
                    Timing = EquipmentAbilityTimingKind.AfterDamage,
                    ConditionGroup = new EquipmentConditionGroupDefinition
                        { Mode = "all", Conditions = Array.Empty<EquipmentAbilityConditionDefinition>() },
                    Actions = new[]
                    {
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "combo_retaliation_trigger", Kind = EquipmentAbilityActionKind.TriggerSkill,
                            PayloadDefinition = new TriggerSkillActionPayloadDefinition
                                { SkillId = triggeredId, SkillLevel = 1, TargetSelector = "target" },
                        },
                    },
                },
            },
        };
        using var fixture = new Fixture(additionalSkill: triggered, equipmentBinding: binding);
        fixture.Actor.SetStatusEffect(new BattleStatusEffectState
            { status_id = "facing_locked", stacks = 1, duration = 100, lock_facing = true });
        fixture.Target.ReplaceEquipmentAbilityProjectionTyped(new[]
        {
            new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "projected:combo_retaliation", EquipmentDefId = "item.combo_retaliation",
                SourceEquipmentInstanceId = "combo_retaliation", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { binding.BindingId },
            },
        }, temporalProgressModifiers: null);
        using BattleEventBatch batch = fixture.Execute();
        BattleRepeatAttackPresentation fact = SingleFact(batch);
        _test.Eq(fact.Stages.Count, 4, "装备同步反伤不改变真实连击段数。");
        _test.Eq(fixture.Actor.GetCurrentHp(), 79, "三个真实命中各同步触发7点装备反伤，失败段不触发。");
        for (int index = 0; index < fact.Stages.Count; index++)
        {
            BattleRepeatAttackPresentationStage stage = fact.Stages[index];
            int before = 100 - Math.Min(index, 3) * 7;
            int after = 100 - Math.Min(index + 1, 3) * 7;
            _test.Eq(stage.SourceBefore.Hp, before, "段前快照承接之前已完成的装备反伤。");
            _test.Eq(stage.SourceAtImpact.Hp, after, "接触快照包含本段同步装备反伤。");
            _test.Eq(stage.ParticipantsAfterStage.Single(unit => unit.UnitId == fixture.Actor.unit_id).Hp,
                after, "段末参与者快照包含反伤后的正式HP。");
        }
        _test.Eq(fact.UnitsAfter.Single(unit => unit.UnitId == fixture.Actor.unit_id).Hp, 79,
            "连击组最终快照保留全部装备反伤。");
        _test.Eq(BattlePresentationDeltaFactory.Create(batch).ActionPresentations.Count, 1,
            "真实反伤与逐段锁向melee捕获不会生成组尾重复播放。");
    }

    private BattleRepeatAttackPresentation SingleFact(BattleEventBatch batch)
    {
        _test.Eq(batch.ActionPresentations.Count, 1, "一次正式连击只发布一个聚合动作。");
        BattleRepeatAttackPresentation fact = batch.ActionPresentations.Single().As<BattleRepeatAttackPresentation>();
        _test.True(fact != null, "动作带有连击typed事实。");
        return fact ?? throw new InvalidOperationException("Missing repeat attack fact");
    }

    private void AssertOrderedSnapshots(BattleRepeatAttackPresentation fact)
    {
        for (int index = 0; index < fact.Stages.Count; index++)
        {
            BattleRepeatAttackPresentationStage stage = fact.Stages[index];
            _test.Eq(stage.Index, index, "段索引对应真实执行顺序。");
            _test.Eq(stage.TargetBefore.UnitId, fact.TargetBefore.UnitId, "整个连击保持真实同一目标。");
            BattleActionUnitSnapshot after = stage.ParticipantsAfterStage.Single(unit => unit.UnitId == stage.TargetBefore.UnitId);
            _test.Eq(after.Hp, stage.TargetAtImpact.Hp, "无同步反应fixture中段末与接触快照一致。");
            if (index + 1 < fact.Stages.Count)
                _test.Eq(fact.Stages[index + 1].TargetBefore.Hp, after.Hp, "下一段从上一段正式结算后HP开始。");
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Target;
        internal readonly ComboStrikeSequenceHitResolver Hits;
        private readonly SkillDefinition _skill;
        internal Fixture(int stamina = 100, int successfulStages = 3, int targetHp = 100,
            int level = 0, bool critical = false, SkillDefinition skill = null, bool firstMissThenHit = false,
            SkillDefinition additionalSkill = null, EquipmentAbilityBindingDefinition equipmentBinding = null)
        {
            _skill = skill ?? TestSkillDefinitionProjection.LoadSkillDefinition("warrior_combo_strike");
            var skills = new Dictionary<StringName, SkillDefinition> { [_skill.SkillId] = _skill };
            if (additionalSkill != null) skills.Add(additionalSkill.SkillId, additionalSkill);
            Runtime.setup(null, skills, equipment_ability_bindings: equipmentBinding == null ? null
                : new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [equipmentBinding.BindingId] = equipmentBinding });
            State = BattleTestFixture.BuildFlatState("combo_presentation", new(6, 6));
            Actor = ComboStrikePresentationFixture.Actor(new(2, 2), stamina, level, _skill.SkillId);
            Target = ComboStrikePresentationFixture.Unit("combo_target", "enemy", new(3, 2),
                "battle.unit.player.shield_warrior", targetHp);
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Target,
                ComboStrikePresentationFixture.Unit("combo_sentinel", "enemy", new(5, 5), "battle.unit.player.archer") });
            Runtime.SetupStateForTests(State);
            Hits = ComboStrikePresentationFixture.Configure(Runtime, successfulStages, critical, firstMissThenHit);
        }
        internal BattleEventBatch Execute() => Runtime.IssueCommand(ComboStrikePresentationFixture.Command(Actor, Target, _skill.SkillId));
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
