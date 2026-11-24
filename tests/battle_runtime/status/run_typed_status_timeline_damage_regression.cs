using System;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_typed_status_timeline_damage_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDueTickUsesCanonicalMitigationAndShield();
            TestDamageRollOnlyAfterDueFailedEscape();
            TestExistingSelfSaveDoesNotBecomeTimelineEscape();
            TestAppliedBypassIsFrozenAndSurvivesPreviewAndCodec();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { TrueRandomSeedService.ClearDeterministicForTests(); }
        RequestTestExit(_test.Finish("Typed status timeline damage regression"));
    }

    private void TestDueTickUsesCanonicalMitigationAndShield()
    {
        foreach (string tier in new[] { "half", "immune" })
        {
            using BattleTestFixture fixture = BuildFixture();
            BattleUnitState target = fixture.Enemies[0];
            target.SetDamageResistanceTyped("poison", tier);
            target.ReplaceShieldStateTyped(3, 3, 120, "test", "source", "");
            target.SetStatusEffect(Status());
            Tick(fixture, 60, 60);
            _test.Eq(target.GetCurrentHp(), tier == "half" ? 97 : 100,
                $"{tier}: 2D6毒伤应先按毒抗结算，再由护盾吸收，剩余才扣生命。");
            _test.Eq(target.GetShieldStateTyped().CurrentHp, tier == "half" ? 0 : 3,
                $"{tier}: 免疫伤害不得消耗护盾，半抗伤害应消耗护盾。");
        }
    }

    private void TestDamageRollOnlyAfterDueFailedEscape()
    {
        using BattleTestFixture fixture = BuildFixture();
        var resolver = (CountingDamageResolver)fixture.Runtime.GetDamageResolver();
        BattleUnitState target = fixture.Enemies[0];
        target.SetStatusEffect(Status());
        TrueRandomSeedService.ConfigureDeterministicForTests(771);
        long expectedSeed = TrueRandomSeedService.GenerateSeed();
        TrueRandomSeedService.ConfigureDeterministicForTests(771);
        Tick(fixture, 5, 5);
        _test.Eq(resolver.DamageRollCount, 0, "未到60TU不得提前掷持续伤害骰。");
        _test.Eq(TrueRandomSeedService.GenerateSeed(), expectedSeed, "非结算时点不得推进正式随机源。");
        _test.Eq(target.GetCurrentHp(), 100, "非结算时点不得造成伤害。");

        BattleStatusEffectState status = target.GetStatusEffect("restrained");
        status.self_save_roll_override = 20;
        target.SetStatusEffect(status);
        Tick(fixture, 60, 55);
        _test.False(target.HasStatusEffect("restrained"), "结算前挣脱成功应移除束缚。");
        _test.Eq(resolver.DamageRollCount, 0, "挣脱成功不得消耗已取消的毒伤骰。");
        _test.Eq(target.GetCurrentHp(), 100, "成功挣脱的时点不得结算毒伤。");

        target.SetStatusEffect(Status());
        Tick(fixture, 120, 60);
        _test.Eq(resolver.DamageRollCount, 2, "到期且挣脱失败仅掷一次2D6。");
        _test.Eq(target.GetCurrentHp(), 88, "挣脱失败应完整结算一次毒伤。");
    }

    private void TestExistingSelfSaveDoesNotBecomeTimelineEscape()
    {
        using BattleTestFixture fixture = BuildFixture();
        BattleStatusEffectState status = Status();
        status.self_save_before_timeline_tick = false;
        status.self_save_roll_override = 20;
        fixture.Enemies[0].SetStatusEffect(status);
        Tick(fixture, 60, 60);
        _test.True(fixture.Enemies[0].HasStatusEffect("restrained"),
            "未声明tick前自救的状态应保留原有自救时机，不能因有DC就提前移除。");
        _test.Eq(fixture.Enemies[0].GetCurrentHp(), 88, "未声明tick前自救的持续伤害应正常结算。");
    }

    private void TestAppliedBypassIsFrozenAndSurvivesPreviewAndCodec()
    {
        using BattleTestFixture fixture = BuildFixture();
        BattleUnitState source = fixture.Allies[0];
        BattleUnitState target = fixture.Enemies[0];
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition("equipment_viper_snake_bind");
        CombatEffectDefinition effect = skill.CombatProfile.EffectDefinitions.Single(value => value.SelfSaveBeforeTimelineTick);
        source.ReplaceEffectiveTraitsTyped(TraitTestData.EffectiveTraits(TraitTestData.EffectiveTrait(
            effect.MitigationBypassRequiredTraitId, "test:timeline_bypass", "passive", "none", "none")));
        source.EquipmentSpellCast = new BattleEquipmentSpellCast { SkillId = skill.SkillId, IsEquipmentTriggered = true };
        fixture.Runtime.GetDamageResolver().ResolveEffects(source, target, new[] { effect },
            DamageResolutionContext.ForSkill(skill.SkillId).WithBattleState(fixture.State)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithSaveRollOverrides(new[] { 1 }));
        BattleStatusEffectState applied = target.GetStatusEffect("restrained");
        _test.True(applied != null, "正式束缚定义应施加状态。");
        if (applied == null) return;
        _test.True(applied.self_save_before_timeline_tick, "正式施加应冻结tick前自救标记。");
        _test.True(applied.timeline_ignore_half_resistance, "正式施加应冻结来源满足的半抗穿透。");
        _test.True(applied.timeline_equipment_generated, "正式施加应冻结装备生成来源。");
        applied.self_save_roll_override = 1;
        target.SetStatusEffect(applied);
        source.ReplaceEffectiveTraitsTyped(Array.Empty<BattleEffectiveTraitInstanceState>());
        source.EquipmentSpellCast = null;

        TrueRandomSeedService.ConfigureDeterministicForTests(772);
        long expectedSeed = TrueRandomSeedService.GenerateSeed();
        TrueRandomSeedService.ConfigureDeterministicForTests(772);
        BattleDetachedPreviewState preview = BattleDetachedPreviewState.Create(fixture.State);
        BattleStatusEffectState previewStatus = preview.GetUnit(target.unit_id).GetStatusEffect("restrained");
        _test.True(previewStatus.timeline_ignore_half_resistance && previewStatus.self_save_before_timeline_tick,
            "正式detached preview应保留冻结穿透与自救时机。");
        _test.True(previewStatus.timeline_equipment_generated, "detached preview应保留装备生成来源。");
        previewStatus.timeline_ignore_half_resistance = false;
        _test.True(target.GetStatusEffect("restrained").timeline_ignore_half_resistance,
            "preview状态不得与正式状态共享可变字段。");
        _test.Eq(TrueRandomSeedService.GenerateSeed(), expectedSeed, "建立状态preview不得消耗正式RNG。");
        using GodotProjectionLease<GDictionary> lease = applied.ToDictionaryLease();
        BattleStatusEffectState restored = BattleStatusEffectState.FromDictionary(lease.Value);
        _test.True(restored.timeline_ignore_half_resistance && restored.self_save_before_timeline_tick,
            "严格状态投影读回应保留冻结字段。");
        _test.True(restored.timeline_equipment_generated, "严格状态投影读回应保留装备生成来源。");

        target.SetDamageResistanceTyped("poison", "half");
        Tick(fixture, 60, 60);
        _test.Eq(target.GetCurrentHp(), 88, "来源失去套装后既有状态仍使用施加时冻结的半抗穿透。");
        target.EraseStatusEffect("restrained");
        fixture.Runtime.GetDamageResolver().ResolveEffects(source, target, new[] { effect },
            DamageResolutionContext.ForSkill(skill.SkillId).WithBattleState(fixture.State)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithSaveRollOverrides(new[] { 1 }));
        _test.False(target.GetStatusEffect("restrained")?.timeline_ignore_half_resistance ?? true,
            "失去来源特质后新施加状态不得继承旧穿透。");
    }

    private static BattleTestFixture BuildFixture()
    {
        BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle("typed_status_timeline", new Vector2I(5, 3),
            new[] { BattleTestFixture.BuildUnit("source", "player", new Vector2I(1, 1), currentHp: 100) },
            new[] { BattleTestFixture.BuildUnit("target", "enemy", new Vector2I(2, 1), currentHp: 100) });
        fixture.Runtime.ConfigureDamageResolverForTests(new CountingDamageResolver());
        return fixture;
    }

    private static BattleStatusEffectState Status() => new()
    {
        status_id = "restrained", source_unit_id = "source", stacks = 1, power = 1,
        duration = 120, tick_interval_tu = 60, next_tick_at_tu = 60, damage_tag = "poison",
        timeline_damage_dice_count = 2, timeline_damage_dice_sides = 6,
        self_save_before_timeline_tick = true, self_save_dc = 15,
        self_save_ability = "strength", self_save_tag = "strength", self_save_roll_override = 1,
    };

    private static void Tick(BattleTestFixture fixture, int currentTu, int elapsedTu)
    {
        fixture.State.timeline.current_tu = currentTu;
        var turns = new BattleRuntimeSkillTurnResolver();
        turns.Setup(fixture.Runtime._moduleBorrowers.SkillTurnBridge);
        using var batch = new BattleEventBatch();
        turns.ApplyUnitStatusPeriodicTicksResult(fixture.Enemies[0], elapsedTu, batch);
    }

    private partial class CountingDamageResolver : BattleDamageResolver
    {
        public int DamageRollCount { get; private set; }
        public override int _roll_damage_die(int sides)
        {
            DamageRollCount++;
            return Math.Max(sides, 1);
        }
    }
}
