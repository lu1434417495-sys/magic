using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Runtime facts only. The scene runner separately verifies playback and native rendering.
public partial class run_mage_fireball_presentation_facts_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_fireball";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(
                SkillId.ToString(), "fireball_presentation_facts");
            _test.Eq(skill.CombatProfile.GroundPresentationStyle, BattleGroundPresentationStyle.Fireball,
                "正式火球内容显式选择火球表现。");
            TestDamageAndBurnHaveIndependentSaves(skill);
            TestFactsAreDetachedAndMergeInCommandOrder(skill);
            TestEmptyProtectedAndFullyBlockedCasts(skill);
            TestAutomaticGroundEntryPublishesReleasedFacts(skill);
            TestNestedReactionFreezesAllTargetsAndKeepsDamageSourcesSeparate(skill);
            TestPaidCastInterruptedByRealSpellReaction(skill);
        }
        catch (Exception exception) { _test.Fail($"Fireball presentation facts: {exception}"); }
        RequestTestExit(_test.Finish("Mage fireball presentation facts regression"));
    }

    private void TestDamageAndBurnHaveIndependentSaves(SkillDefinition skill)
    {
        using Fixture fixture = new(skill, saveRoll: 10);
        fixture.Target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "first_save_only", source_unit_id = fixture.Target.unit_id,
            duration = -1, power = 1, stacks = 1, save_bonus = 100, consume_on_next_save = true,
        });
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.Command());
        BattleGroundImpactTarget target = batch.Presentations<BattleGroundImpactPresentation>().Single().Targets
            .Single(result => result.TargetBefore.UnitId == fixture.Target.unit_id);
        _test.True(target.DamageSaveSucceeded, "一次性豁免加值使伤害豁免成功。");
        _test.True(target.BurningApplied && fixture.Target.HasStatusEffect("burning"),
            "加值消费后独立灼烧豁免失败，事实保留真实灼烧。");
        _test.False(fixture.Target.HasStatusEffect("first_save_only"), "一次性加值确实由正式豁免消耗。");
        _test.Eq(target.SaveResults.Count, 2, "伤害与灼烧保留两份独立豁免结果。");
        _test.Eq(target.SaveResults.Count(save => save.Success), 1, "两次豁免分别成功与失败。");
        _test.True(target.SaveResults.All(save => save.HasSave && save.NaturalRoll == 10),
            "独立判定来自相同受控自然骰，不依赖随机碰巧分支。");
        _test.True(target.Damage > 0, "伤害豁免成功仍有实际半伤。");
        _test.Eq(target.TargetBefore.Hp - target.TargetAtImpact.Hp, target.Damage,
            "无反应时直接伤害与接触 HP 一致。");
        AssertFrozenCollection(target.SaveResults, "逐次豁免事实");
    }

    private void TestFactsAreDetachedAndMergeInCommandOrder(SkillDefinition skill)
    {
        using Fixture fixture = new(skill, largeTarget: true);
        using BattleEventBatch move = fixture.Runtime.IssueCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Move, unit_id = fixture.Caster.unit_id,
            target_coord = fixture.Caster.GetAnchorCoord() + Vector2I.Right,
        });
        _test.Eq(move.Presentations<BattleMovementPresentation>().Count, 1, "顺序测试首条为真实移动。");
        using BattleEventBatch cast = fixture.Runtime.IssueCommand(fixture.Command());
        BattleGroundImpactPresentation fact = cast.Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationDelta firstDelta = BattlePresentationDeltaFactory.Create(cast);
        BattleGroundImpactTarget target = fact.Targets.Single(result => result.TargetBefore.UnitId == fixture.Target.unit_id);
        int capturedHp = target.TargetAtImpact.Hp;
        int capturedHeight = fact.AllowedCells.Single(cell => cell.Coord == fixture.Aim).Height;
        _test.Eq(target.TargetBefore.FootprintHeights.Count, 4, "大体型保存全部脚底高度。");
        _test.Eq(target.TargetBefore.FootprintHeights[^1], 5, "快照保存不同占格的真实高度。");
        _test.Eq(fact.Targets.Count(result => result.TargetBefore.UnitId == fixture.Target.unit_id), 1,
            "多格覆盖的大体型只产生一次单位接触。");

        AutoCastRequest request = fixture.AutoRequest(fixture.Reactor, fixture.Aim, 1);
        using var automatic = new BattleEventBatch();
        _test.True(ExecuteAutomatic(fixture.Runtime, request, automatic),
            "合并队列前自动火球必须经正式执行入口成功施放：" + string.Join(" | ", automatic.log_lines));
        using var merged = new BattleEventBatch();
        merged.MergeFrom(move); merged.MergeFrom(cast); merged.MergeFrom(automatic);
        BattlePresentationDelta mergedDelta = BattlePresentationDeltaFactory.Create(merged);
        _test.Eq(mergedDelta.ActionPresentations.Count, 3, "真实移动与两次施放合并为三个动作。");
        if (mergedDelta.ActionPresentations.Count != 3) return;
        _test.True(mergedDelta.ActionPresentations[0].As<BattleMovementPresentation>() != null, "合并保留移动首位。");
        _test.Eq(mergedDelta.ActionPresentations[1].As<BattleGroundImpactPresentation>().SourceBefore.UnitId,
            fixture.Caster.unit_id, "普通火球位于自动火球之前。");
        _test.Eq(mergedDelta.ActionPresentations[2].As<BattleGroundImpactPresentation>().SourceBefore.UnitId,
            fixture.Reactor.unit_id, "自动火球保留独立来源与顺序。");

        fixture.Target.SetCurrentHp(1);
        fixture.Target.SetAnchorCoord(new(7, 5));
        fixture.Target.SetBodySizeProjection(BattleUnitState.BodySizeMedium);
        fixture.Target.EraseStatusEffect("burning");
        fixture.State.GetCell(fixture.Aim).SetBaseHeight(7);
        fixture.State.GetCell(fixture.Aim + Vector2I.One).SetBaseHeight(7);
        fixture.Caster.SetCurrentHp(2);
        _test.Eq(target.TargetAtImpact.Hp, capturedHp, "后续施法与 live HP 修改不改写旧接触快照。");
        _test.Eq(target.TargetBefore.Anchor, fixture.Aim, "live 坐标修改不改写旧目标锚点。");
        _test.Eq(target.TargetBefore.FootprintHeights.Count, 4, "live 体型修改不改写旧占格。");
        _test.Eq(target.TargetBefore.FootprintHeights[^1], 5, "live 地形修改不改写旧脚底高度。");
        _test.Eq(fact.AllowedCells.Single(cell => cell.Coord == fixture.Aim).Height, capturedHeight,
            "作用格高度为 detached 值。");
        _test.Eq(firstDelta.Presentations<BattleGroundImpactPresentation>().Count, 1, "后续批次合并不扩充已交付的旧 delta。");
        AssertFrozenCollection(firstDelta.Presentations<BattleGroundImpactPresentation>(), "delta 火球列表");
        AssertFrozenCollection(firstDelta.ActionPresentations, "delta 动作列表");
        AssertFrozenCollection(fact.RawCells, "原始作用格");
        AssertFrozenCollection(fact.AllowedCells, "允许作用格");
        AssertFrozenCollection(fact.UnitsBefore, "全体接触前快照");
        AssertFrozenCollection(fact.UnitsAfter, "动作结束快照");
        AssertFrozenCollection(fact.Targets, "直接单位结果");
        AssertFrozenCollection(target.TargetBefore.FootprintHeights, "大体型高度数组");
    }

    private void TestEmptyProtectedAndFullyBlockedCasts(SkillDefinition skill)
    {
        foreach (string branch in new[] { "empty", "protected", "blocked" })
        {
            using Fixture fixture = new(skill, spellRoll: branch == "protected" ? 1 : 10);
            Vector2I aim = branch == "empty" ? Vector2I.Zero : fixture.Aim;
            if (branch == "blocked") fixture.AddBarrier();
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.Command(aim));
            _test.Eq(batch.Presentations<BattleGroundImpactPresentation>().Count, 1, branch + " 分支发布实际施放阶段。");
            BattleGroundImpactPresentation fact = batch.Presentations<BattleGroundImpactPresentation>().Single();
            _test.Eq(fact.Targets.Count, 0, branch + " 分支不伪造单位受击。");
            _test.Eq(fixture.Target.GetCurrentHp(), Fixture.InitialHp, branch + " 分支不伤害目标。");
            _test.Eq(BattlePresentationDeltaFactory.Create(batch).ActionPresentations.Count, 1,
                branch + " 无数值效果分支仍经过正式展示 gateway。");
            if (branch == "protected")
            {
                _test.Eq(fact.Outcome, BattleGroundImpactOutcome.ProtectedFumble, "保护大失败只保留聚火取消阶段。");
                _test.Eq(fact.RawCells.Count, 0, "保护失败没有释放作用格。");
                _test.True(fact.ExtraMpDrained > 0, "保留真实额外法力消耗。");
            }
            else
            {
                _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released, "空地与全挡均已真实释放。");
                _test.True(fact.RawCells.Count > 0, "已释放记录实际原始范围。");
                if (branch == "blocked")
                {
                    _test.Eq(fact.AllowedCells.Count, 0, "全挡没有允许的贴地爆焰格。");
                    _test.Eq(fact.BlockedCells.Count, fact.RawCells.Count, "所有原始格都记录正式屏障裁剪。");
                    _test.True(fact.BarrierContacts.Count > 0 && fact.BarrierContacts.All(contact =>
                        contact.BarrierId == "facts_barrier" && contact.LayerId == "facts_layer"),
                        "交点归属真实选中的屏障与层。");
                    AssertFrozenCollection(fact.BlockedCells, "阻挡格");
                    AssertFrozenCollection(fact.BarrierContacts, "屏障交点");
                }
                else _test.True(fact.AllowedCells.Count > 0, "空地保留允许爆炸的实际地格。");
            }
        }
    }

    private void TestAutomaticGroundEntryPublishesReleasedFacts(SkillDefinition skill)
    {
        foreach (bool empty in new[] { false, true })
        {
            using Fixture fixture = new(skill);
            Vector2I aim = empty ? new(2, 1) : fixture.Aim;
            AutoCastRequest request = fixture.AutoRequest(fixture.Reactor, aim, 1);
            int ap = fixture.Reactor.GetCurrentAp(), mp = fixture.Reactor.GetCurrentMp();
            using var batch = new BattleEventBatch();
            bool applied = ExecuteAutomatic(fixture.Runtime, request, batch);
            if (!empty) _test.True(applied, "真实自动地面施放提交伤害。");
            _test.Eq(batch.Presentations<BattleGroundImpactPresentation>().Count, 1, "自动入口发布自身的一份表现事实。");
            BattleGroundImpactPresentation fact = batch.Presentations<BattleGroundImpactPresentation>().Single();
            _test.Eq(fact.SourceBefore.UnitId, fixture.Reactor.unit_id, "自动火球使用实际自动施术者。");
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released, "自动空地施放也记录已释放。");
            _test.Eq(fact.TargetCoord, aim, "自动施放保存实际落点。");
            _test.Eq(fact.Targets.Count == 0, empty, "自动空地施放不虚构目标。");
            _test.Eq(fixture.Reactor.GetCurrentAp(), ap, "自动路径保持原有免 AP 语义。");
            _test.Eq(fixture.Reactor.GetCurrentMp(), mp, "自动路径保持原有免 MP 语义。");
            _test.False(fixture.Reactor.KnowsActiveSkill(SkillId), "自动级别作用域不添加正式已学技能。");
        }
    }

    private void TestNestedReactionFreezesAllTargetsAndKeepsDamageSourcesSeparate(SkillDefinition skill)
    {
        using Fixture fixture = new(skill);
        var reaction = new FireballPresentationReactionFixture(fixture.Runtime,
            fixture.Caster, fixture.Reactor, fixture.Aim + Vector2I.Up, triggerOnDamageNumber: 2);
        fixture.Runtime.GetDamageResolver().SetEquipmentAbilityPorts(null, reaction);
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.Command());
        _test.True(reaction.Fired && reaction.Applied, "真实 finalized damage reaction seam 内提交独立自动火球。");
        _test.Eq(batch.Presentations<BattleGroundImpactPresentation>().Count, 1, "同步反应由共同接触表示，不在公共队列重复播放子火球。");
        BattleGroundImpactPresentation outer = batch.Presentations<BattleGroundImpactPresentation>().Single();
        BattleGroundImpactPresentation nested = reaction.NestedImpact;
        _test.True(nested != null, "真实子施放已完成并提供独立直接结果用于核算。");
        if (nested == null) return;
        _test.Eq(batch.ActionPresentations.Count, 1, "接触已包含反应后结果时只保留一次公共动画。");
        _test.Eq(batch.ActionPresentations[0].As<BattleGroundImpactPresentation>().SourceBefore.UnitId, fixture.Caster.unit_id,
            "外层预留的动作顺序不会被先完成的反应抢占。");
        _test.True(outer.UnitsBefore.All(unit => unit.Hp == Fixture.InitialHp),
            "全体目标与反应额外参与者不会从已扣血状态开始显示。");
        _test.True(nested.UnitsBefore.Any(unit => unit.Hp < Fixture.InitialHp),
            "嵌套作用域则观察其真正开始时已发生的外层伤害。");
        _test.True(outer.Targets.Any(target => target.TargetAfterResolution.Hp > target.TargetAtImpact.Hp),
            "后处理目标触发的反应继续伤害前面目标，统一接触不能使用其过早快照。");
        foreach (BattleUnitState unit in new[] { fixture.Target, fixture.LaterTarget })
        {
            BattleGroundImpactTarget direct = outer.Targets.Single(target => target.TargetBefore.UnitId == unit.unit_id);
            BattleGroundImpactTarget secondary = nested.Targets.Single(target => target.TargetBefore.UnitId == unit.unit_id);
            _test.Eq(direct.TargetBefore.Hp, Fixture.InitialHp, "每份直接结果复用全体已冻结的接触前快照。");
            _test.True(direct.Damage > 0 && secondary.Damage > 0, "两个来源都实际产生各自伤害。");
            _test.Eq(unit.GetCurrentHp(), Fixture.InitialHp - direct.Damage - secondary.Damage,
                "火球直接 Damage 不把嵌套反应伤害重复计入。");
            _test.True(direct.TargetBefore.Hp - direct.TargetAtImpact.Hp > direct.Damage,
                "接触后 HP 可包含同步反应，但伤害标签仍只记录直接来源。");
            _test.Eq(direct.TargetAtImpact.Hp, unit.GetCurrentHp(),
                "所有直接目标共同接触使用整个范围处理结束后的视觉 HP。");
            _test.Eq(outer.UnitsAtImpact.Single(snapshot => snapshot.UnitId == unit.unit_id).Hp,
                unit.GetCurrentHp(), "统一接触参与者与目标最终视觉 HP 一致。");
        }
        BattleUnitState extra = fixture.ReactionOnlyTarget;
        _test.False(outer.Targets.Any(target => target.TargetBefore.UnitId == extra.unit_id),
            "仅被子反应波及的单位不伪装成直接火球目标。");
        _test.Eq(outer.UnitsBefore.Single(unit => unit.UnitId == extra.unit_id).Hp, Fixture.InitialHp,
            "范围外反应参与者也保存作用域入口 HP。");
        _test.Eq(outer.UnitsAtImpact.Single(unit => unit.UnitId == extra.unit_id).Hp, extra.GetCurrentHp(),
            "范围外反应受害者与直接目标在同一接触帧刷新。");
        _test.True(extra.GetCurrentHp() < Fixture.InitialHp, "反应确实波及原始十字范围外的单位。");
        AssertFrozenCollection(outer.UnitsAtImpact, "统一接触单位快照");

        // A separate auto-cast after the synchronous aggregation scope closes is a
        // new action, even when it is appended to this same event batch.
        AutoCastRequest outside = fixture.AutoRequest(fixture.Reactor, fixture.Aim, 1);
        ExecuteAutomatic(fixture.Runtime, outside, batch);
        _test.Eq(batch.ActionPresentations.Count, 2, "聚合作用域结束后的独立自动施放正常排队。");
        _test.Eq(batch.Presentations<BattleGroundImpactPresentation>().Count, 2, "后续独立施放保留自己的 ground 事实。");
        _test.Eq(batch.ActionPresentations[1].As<BattleGroundImpactPresentation>().SourceBefore.UnitId, fixture.Reactor.unit_id,
            "后续独立施放来源保持正确。");
    }

    private void AssertFrozenCollection<T>(IReadOnlyList<T> values, string label)
    {
        // This explicitly protects the ownership boundary, not its backing collection type.
        if (values is not IList<T> list || list.Count == 0) return;
        T first = list[0];
        try
        {
            list[0] = default;
            _test.Fail(label + " 暴露了可修改的已发布事实。");
            list[0] = first;
        }
        catch (NotSupportedException) { }
    }

    private void TestPaidCastInterruptedByRealSpellReaction(SkillDefinition fireball)
    {
        SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
            "archer_disrupting_arrow", "fireball_paid_interruption");
        CombatSpellReactionDefinition reaction = readiness.CombatProfile.SpellReaction;
        SkillDefinition arrow = TestSkillDefinitionProjection.LoadSkillDefinition(
            reaction.ReactionSkillId.ToString(), "fireball_paid_interruption");
        using Fixture fixture = new(fireball, extraSkills: new[] { readiness, arrow });
        fixture.Caster.SetCurrentHp(1);
        fixture.Target.AddKnownActiveSkill(readiness.SkillId);
        fixture.Target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
        fixture.Target.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "fireball_interrupt_bow",
            weapon_profile_type_id = "fireball_interrupt_bow", weapon_family = "bow",
            weapon_range_type = "ranged", weapon_current_grip = "two_handed",
            weapon_attack_range = 5, weapon_uses_two_hands = true,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
            weapon_physical_damage_tag = "physical_pierce",
        });
        fixture.Target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = reaction.ReadinessStatusId, source_unit_id = fixture.Target.unit_id,
            source_skill_id = readiness.SkillId, source_skill_level = 3, stacks = 1, power = 1,
        });
        _test.False(fixture.Runtime.GetHitResolver().BuildSkillDefinitionAttackCheck(
            fixture.Target, fixture.Caster, arrow, 0, 0).Invalid,
            "扰咒箭使用属性完整的正式攻击检查，不依赖缺属性错误分支。");
        _test.True(fixture.Runtime.PreviewCommand(fixture.Command()).allowed,
            "反应前火球具备正式施放资格。");
        int mpBefore = fixture.Caster.GetCurrentMp(), apBefore = fixture.Caster.GetCurrentAp();
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.Command());
        _test.False(fixture.Target.HasStatusEffect(reaction.ReadinessStatusId), "正式扰咒反应确实触发并消耗待机。");
        _test.False(fixture.Caster.IsAlive(), "确定命中的真实扰咒箭击倒 1 HP 施术者。");
        _test.True(fixture.Caster.GetCurrentMp() < mpBefore && fixture.Caster.GetCurrentAp() < apBefore,
            "中断发生在火球正式费用支付之后。");
        BattleGroundImpactPresentation fact = batch.Presentations<BattleGroundImpactPresentation>().Single();
        _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted, "事实发布实际已扣费中断阶段。");
        _test.Eq(fact.SourceBefore.Hp, 1, "聚火起点仍保存中断发生前的施术者。");
        _test.False(fact.SourceAfter.IsAlive, "中断清理快照保留反应后的真实死亡。");
        _test.Eq(fact.RawCells.Count, 0, "未释放不伪造爆炸范围。");
        _test.Eq(fact.Targets.Count, 0, "未释放不伪造受击结果。");
        _test.Eq(fixture.Target.GetCurrentHp(), Fixture.InitialHp, "施术者被击倒后火球没有伤害目标。");
        _test.False(fixture.Target.HasStatusEffect("burning"), "中断的火球不会施加灼烧。");
    }

    private static bool ExecuteAutomatic(BattleRuntimeModule runtime, AutoCastRequest request, BattleEventBatch batch)
        => FireballPresentationReactionFixture.ExecuteAutoCastInReactionRoot(runtime, request, batch);

    private sealed class Fixture : IDisposable
    {
        internal const int InitialHp = 300;
        private readonly BattleTestFixture _fixture;
        internal BattleRuntimeModule Runtime => _fixture.Runtime;
        internal BattleState State => _fixture.State;
        internal BattleUnitState Caster { get; }
        internal BattleUnitState Reactor { get; }
        internal BattleUnitState Target { get; }
        internal BattleUnitState LaterTarget { get; }
        internal BattleUnitState ReactionOnlyTarget { get; }
        internal Vector2I Aim { get; } = new(3, 3);

        internal Fixture(SkillDefinition skill, int saveRoll = 1, int spellRoll = 10, bool largeTarget = false,
            IEnumerable<SkillDefinition> extraSkills = null)
        {
            Caster = Unit("facts_caster", "player", new(0, 3));
            Caster.AddKnownActiveSkill(SkillId);
            Caster.SetKnownSkillLevelTyped(SkillId, 3);
            Caster.control_mode = "manual";
            Reactor = Unit("facts_reactor", "player", new(1, 2));
            Target = Unit("facts_primary", "enemy", Aim);
            LaterTarget = Unit("facts_later", "enemy", Aim + Vector2I.Up);
            ReactionOnlyTarget = Unit("facts_reaction_only", "enemy", Aim + new Vector2I(1, -1));
            if (largeTarget) Target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _fixture = BattleTestFixture.CreateFlatBattle("fireball_presentation_facts", new(8, 7),
                new[] { Caster, Reactor }, new[] { Target, LaterTarget, ReactionOnlyTarget });
            foreach (BattleCellState cell in State.Cells()) cell.SetBaseHeight(4);
            if (largeTarget) State.GetCell(Aim + Vector2I.One).SetBaseHeight(5);
            State.RebuildCellColumns(); State.MarkRuntimeEdgesDirty();
            var definitions = new Dictionary<StringName, SkillDefinition> { [SkillId] = skill };
            foreach (SkillDefinition extra in extraSkills ?? Array.Empty<SkillDefinition>()) definitions[extra.SkillId] = extra;
            Runtime.setup(null, definitions);
            Runtime.SetupStateForTests(State);
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FireballSaveResolver(saveRoll));
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(spellRoll));
        }

        internal BattleCommand Command(Vector2I? aim = null) => new()
        {
            CommandKind = BattleCommandKind.Skill, unit_id = Caster.unit_id, skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = aim ?? Aim,
        };

        internal AutoCastRequest AutoRequest(BattleUnitState caster, Vector2I aim, int level)
            => FireballPresentationReactionFixture.CreateRequest(caster, aim, level);

        internal void AddBarrier()
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "facts_barrier", ProfileId = "facts_barrier", DisplayName = "火球屏障",
                SourceUnitId = "other_unit", AnchorCoord = Aim, RadiusCells = 2,
                AreaPattern = "diamond", RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "facts_layer", DisplayName = "火球屏障" } });
            State.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }

        private static BattleUnitState Unit(string id, string faction, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, InitialHp);
            unit.attribute_snapshot.SetValue("mp_max", 300);
            unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
            unit.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 0);
            unit.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 0);
            unit.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
            unit.attribute_snapshot.SetValue("intelligence", 16);
            unit.attribute_snapshot.SetValue("agility", 10);
            unit.attribute_snapshot.SetValue("constitution", 10);
            unit.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
            unit.attribute_snapshot.SetValue("faith_luck_bonus", 0);
            unit.UnlockCombatResource("mp");
            unit.SetCurrentMp(300);
            return unit;
        }

        public void Dispose() => _fixture.Dispose();
    }

    private sealed partial class FireballSaveResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal FireballSaveResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source,
            BattleUnitState target, IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
            => base.ResolveEffects(source, target, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { _roll }));
    }
}
