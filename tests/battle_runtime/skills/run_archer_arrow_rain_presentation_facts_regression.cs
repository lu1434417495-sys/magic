using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Runtime facts only. Native playback and capture are covered by the scene runner.
public partial class run_archer_arrow_rain_presentation_facts_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "archer_arrow_rain";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(
                SkillId.ToString(), "arrow_rain_presentation_facts");
            _test.Eq(skill.CombatProfile.GroundPresentationStyle, BattleGroundPresentationStyle.ArrowRain,
                "正式箭雨内容显式选择箭雨表现。");
            _test.Eq(skill.CombatProfile.AnimationProfileId, new StringName("arrow_rain"),
                "正式箭雨内容引用箭雨动画预设。");
            TestLowLevelVariantsFreezeTheirFourRealCells(skill);
            TestHighLevelVariantFreezesTheCompleteArea(skill);
            TestAttackBranchesComeFromResolvedResults(skill);
            TestBarrierClippingAndHeightsAreDetached(skill);
        }
        catch (Exception exception) { _test.Fail($"Arrow rain presentation facts: {exception}"); }
        RequestTestExit(_test.Finish("Archer arrow rain presentation facts regression"));
    }

    private void TestLowLevelVariantsFreezeTheirFourRealCells(SkillDefinition skill)
    {
        Vector2I aim = Fixture.Aim;
        var cases = new Dictionary<StringName, Vector2I[]>
        {
            ["arrow_rain_tl"] = new[] { aim, aim + Vector2I.Right, aim + Vector2I.Down, aim + Vector2I.One },
            ["arrow_rain_tr"] = new[] { aim + Vector2I.Left, aim, aim + new Vector2I(-1, 1), aim + Vector2I.Down },
            ["arrow_rain_bl"] = new[] { aim + Vector2I.Up, aim + new Vector2I(1, -1), aim, aim + Vector2I.Right },
            ["arrow_rain_br"] = new[] { aim - Vector2I.One, aim + Vector2I.Up, aim + Vector2I.Left, aim },
        };
        foreach ((StringName variant, Vector2I[] expected) in cases)
        {
            using Fixture fixture = new(skill, level: 1, targetCoord: expected[0]);
            BattleGroundImpactPresentation fact = fixture.Issue(variant);
            _test.Eq(fact.Style, BattleGroundPresentationStyle.ArrowRain, variant + " 发布箭雨样式。");
            _test.Eq(fact.SkillLevel, 1, variant + " 冻结实际技能等级。");
            _test.Eq(fact.AnimationProfileId, "arrow_rain", variant + " 冻结动画预设。");
            _test.True(fact.RawCells.Select(cell => cell.Coord).SequenceEqual(Sorted(expected)),
                variant + " 只冻结正式 square2_corner 的四个格子。");
            _test.True(fact.AllowedCells.Select(cell => cell.Coord).SequenceEqual(Sorted(expected)),
                variant + " 无屏障时四格全部可见。");
            _test.Eq(fact.Targets.Count, 1, variant + " 只记录真实位于作用格内的目标。");
            _test.True(fact.Targets[0].HasAttackRoll && fact.Targets[0].Hit,
                variant + " 目标结果来自正式武器攻击检定。");
            AssertFrozenCollection(fact.RawCells, variant + " 原始格");
            AssertFrozenCollection(fact.Targets, variant + " 目标结果");
        }
    }

    private void TestHighLevelVariantFreezesTheCompleteArea(SkillDefinition skill)
    {
        using Fixture fixture = new(skill, level: 6, targetCoord: Fixture.Aim + Vector2I.One);
        BattleGroundImpactPresentation fact = fixture.Issue("arrow_rain_full");
        Vector2I[] expected = Enumerable.Range(-1, 3)
            .SelectMany(y => Enumerable.Range(-1, 3).Select(x => Fixture.Aim + new Vector2I(x, y)))
            .ToArray();
        _test.Eq(fact.SkillLevel, 6, "完整范围冻结解锁该变体的实际等级。");
        _test.True(fact.RawCells.Select(cell => cell.Coord).SequenceEqual(Sorted(expected)),
            "高级完整范围使用正式 radius=1 的九格 Chebyshev 区域。");
        _test.Eq(fact.RawCells.Count, 9, "完整范围不是低级四格样例。");
        _test.True(fact.Targets.Single().TargetBefore.Anchor == Fixture.Aim + Vector2I.One,
            "九格范围只记录实际占格内的目标。");
    }

    private void TestAttackBranchesComeFromResolvedResults(SkillDefinition skill)
    {
        foreach (string branch in new[] { "hit", "miss", "critical", "shield", "death" })
        {
            using Fixture fixture = new(skill, level: 1, branch: branch);
            BattleGroundImpactPresentation fact = fixture.Issue("arrow_rain_tl");
            BattleGroundImpactTarget target = fact.Targets.Single();
            _test.True(target.HasAttackRoll, branch + " 保留正式武器攻击检定。");
            _test.Eq(target.Hit, branch != "miss", branch + " 命中标记来自真实结算。");
            _test.Eq(target.Critical, branch == "critical", branch + " 暴击标记来自真实结算。");
            if (branch == "miss")
            {
                _test.Eq(target.Damage, 0, "落空不伪造生命伤害。");
                _test.Eq(target.TargetBefore.Hp, target.TargetAtImpact.Hp, "落空接触保持生命。");
            }
            if (branch == "shield")
            {
                _test.True(target.ShieldAbsorbed > 0, "护盾分支保留实际吸收量。");
                _test.Eq(target.Damage, 0, "完全吸收不冒充生命伤害。");
            }
            if (branch == "death") _test.False(target.TargetAtImpact.IsAlive, "致死分支冻结实际死亡状态。");
            _test.Eq(target.TargetAtImpact.Hp, fixture.Target.GetCurrentHp(),
                branch + " 接触快照与命令完成态一致。");
        }
    }

    private void TestBarrierClippingAndHeightsAreDetached(SkillDefinition skill)
    {
        // The caster stands west of Aim. A target east of the center is legitimately
        // behind this barrier, so use the north side to prove partial clipping.
        Vector2I visibleHighCell = Fixture.Aim + Vector2I.Up;
        using Fixture fixture = new(skill, level: 6, targetCoord: visibleHighCell);
        fixture.State.GetCell(visibleHighCell).SetBaseHeight(7);
        fixture.State.RebuildCellColumns();
        fixture.State.MarkRuntimeEdgesDirty();
        fixture.AddBarrier(Fixture.Aim);
        BattleGroundImpactPresentation fact = fixture.Issue("arrow_rain_full");
        _test.True(fact.BlockedCells.Any(cell => cell.Coord == Fixture.Aim), "箭雨保存真实屏障裁剪格。");
        _test.True(fact.BarrierContacts.Count > 0 && fact.BarrierContacts.All(contact =>
            contact.BarrierId == "arrow_rain_barrier" && contact.LayerId == "active"),
            "屏障交点保留实际屏障和层。");
        _test.True(fact.AllowedCells.Any(cell => cell.Coord == visibleHighCell && cell.Height == 7),
            "可见箭落格保存实际高差。");
        _test.True(fact.Targets.Any(target => target.TargetBefore.UnitId == fixture.Target.unit_id),
            "屏障只裁剪命中的格子，不取消其他允许格的真实受击。");
        fixture.State.GetCell(visibleHighCell).SetBaseHeight(2);
        _test.Eq(fact.AllowedCells.Single(cell => cell.Coord == visibleHighCell).Height, 7,
            "后续地形修改不改写已发布高差事实。");
        AssertFrozenCollection(fact.BlockedCells, "箭雨阻挡格");
        AssertFrozenCollection(fact.BarrierContacts, "箭雨屏障交点");
    }

    private static IReadOnlyList<Vector2I> Sorted(IEnumerable<Vector2I> coords) => coords
        .OrderBy(coord => coord.Y).ThenBy(coord => coord.X).ToArray();

    private void AssertFrozenCollection<T>(IReadOnlyList<T> values, string label)
    {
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

    private sealed class Fixture : IDisposable
    {
        internal static readonly Vector2I Aim = new(4, 4);
        private readonly BattleTestFixture _fixture;
        internal BattleRuntimeModule Runtime => _fixture.Runtime;
        internal BattleState State => _fixture.State;
        internal BattleUnitState Caster { get; }
        internal BattleUnitState Target { get; }

        internal Fixture(SkillDefinition skill, int level, string branch = "hit", Vector2I? targetCoord = null)
        {
            Caster = Unit("arrow_rain_caster", "player", new(1, 4), 100);
            Caster.control_mode = "manual";
            Caster.AddKnownActiveSkill(SkillId);
            Caster.SetKnownSkillLevelTyped(SkillId, level);
            Caster.attribute_snapshot.SetValue("stamina_max", 200);
            Caster.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 20);
            Caster.attribute_snapshot.SetValue("agility", 16);
            Caster.attribute_snapshot.SetValue("perception", 16);
            Caster.attribute_snapshot.SetValue("proficiency_bonus", 2);
            Caster.UnlockCombatResource("stamina");
            Caster.SetCurrentStamina(200);
            Caster.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "arrow_rain_test_bow",
                weapon_profile_type_id = "shortbow", weapon_family = "bow",
                weapon_range_type = "ranged", weapon_attack_range = 8,
                weapon_current_grip = "two_handed", weapon_uses_two_hands = true,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_physical_damage_tag = "physical_pierce",
            });
            Target = Unit("arrow_rain_target", "enemy", targetCoord ?? Aim, branch == "death" ? 1 : 100);
            _fixture = BattleTestFixture.CreateFlatBattle("arrow_rain_presentation_facts", new(9, 9),
                new[] { Caster }, new[] { Target });
            foreach (BattleCellState cell in State.Cells()) cell.SetBaseHeight(4);
            State.RebuildCellColumns(); State.MarkRuntimeEdgesDirty();
            Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
            Runtime.SetupStateForTests(State);
            BattleDamageResolver damage = branch switch
            {
                "miss" => new FixedMissOneDamageResolver(),
                "critical" => new FixedCriticalOneDamageResolver(),
                _ => new FixedHitMaxDamageResolver(),
            };
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, damage);
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, branch switch
            {
                "miss" => new FixedMissResolver(),
                "critical" => new FixedCriticalHitResolver(),
                _ => new FixedHitResolver(),
            });
            if (branch == "shield") Target.ReplaceShieldStateTyped(100, 100, 100, "arrow_rain_shield", Target.unit_id, "test");
        }

        internal BattleGroundImpactPresentation Issue(StringName variant)
        {
            BattleCommand command = new()
            {
                CommandKind = BattleCommandKind.Skill, unit_id = Caster.unit_id,
                skill_id = SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
                skill_variant_id = variant, target_coord = Aim,
            };
            command.AddTargetCoord(Aim);
            BattlePreview preview = Runtime.PreviewCommand(command);
            if (!preview.allowed) throw new InvalidOperationException(
                "Arrow rain preview rejected: " + string.Join(" | ", preview.log_lines));
            using BattleEventBatch batch = Runtime.IssueCommand(command);
            return batch.Presentations<BattleGroundImpactPresentation>().Single();
        }

        internal void AddBarrier(Vector2I coord)
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "arrow_rain_barrier", ProfileId = "arrow_rain_barrier",
                DisplayName = "箭雨屏障", SourceUnitId = "other", AnchorCoord = coord,
                RadiusCells = 0, AreaPattern = "diamond", RemainingTu = 100,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active", DisplayName = "屏障" } });
            State.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }

        private static BattleUnitState Unit(string id, string faction, Vector2I coord, int hp)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, hp);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
            unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
            return unit;
        }

        public void Dispose() => _fixture.Dispose();
    }
}
