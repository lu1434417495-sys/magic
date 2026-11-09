using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_incoming_conversion_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestIntegerBudgetsAndSaves();
            TestPostSaveParentBudget();
            TestBenefitAndPriority();
            TestConditionalPreviewAndContinuation();
            TestRandomDefenseSnapshot();
            TestSpentDailyPreviewKeepsRandomDefenseDetached();
            TestInitiallyUnavailableSourceKeepsRandomDefenseDetached();
            TestGuardIgnoreIsOneParentBudget();
            TestTimelineOrigin();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Equipment incoming conversion regression"));
    }

    private void TestIntegerBudgetsAndSaves()
    {
        foreach (var sample in new[] { (40, "half", 30), (41, "half", 31), (40, "immune", 20), (1, "immune", 1) })
        {
            using var resolver = new FixedHitMaxDamageResolver();
            var port = Port();
            resolver.SetEquipmentAbilityPorts(port, null);
            var target = Unit("target", sample.Item2);
            var result = resolver.ResolveEffects(Unit("source"), target,
                new[] { Effect(sample.Item1) }, Context());
            _test.Eq(result.Damage, sample.Item3, "转换整数分配与独立抗性");
            _test.Eq(result.DamageEvents.Length, 1, "拆类型仍只有一个父受伤事件");
            _test.Eq(port.Commits, sample.Item1 < 2 ? 0 : 1, "小于2不触发不提交");
        }
        using var shared = new FixedHitMaxDamageResolver();
        var sharedPort = Port();
        sharedPort.SharedReduction = 5;
        shared.SetEquipmentAbilityPorts(sharedPort, null);
        var source = Unit("source");
        var reduced = shared.ResolveEffects(source, Unit("reduced", "half"),
            new[] { Effect(40) }, Context());
        _test.Eq(reduced.Damage, 25, "通用固定减伤只扣父预算一次");
        var saved = shared.ResolveEffects(source, Unit("saved", "half"),
            new[] { Effect(40, save: true) }, Context().WithSaveRollOverrides(new[] { 20 }));
        _test.Eq(saved.Damage, 12, "父段25成功豁免一次向下取整12");
        sharedPort.PrimaryReduction = 3;
        sharedPort.ConvertedReduction = 4;
        var typed = shared.ResolveEffects(source, Unit("typed", "half"),
            new[] { Effect(40) }, Context());
        _test.Eq(typed.Damage, 18, "独立火与冰固定来源分别保留预算");
        var shielded = Unit("shielded", "half");
        shielded.ReplaceShieldStateTyped(15, 15, 100, "test_shield", source.unit_id, "test_skill");
        var shield = shared.ResolveEffects(source, shielded, new[] { Effect(40) }, Context());
        _test.Eq(shield.ShieldAbsorbed, 15, "护盾消费同一父包");
        _test.Eq(shield.Damage, 3, "护盾后一次HP提交");
        sharedPort.SharedReduction = sharedPort.PrimaryReduction = sharedPort.ConvertedReduction = 0;
        var vulnerable = Unit("vulnerable");
        vulnerable.SetDamageResistanceTyped("fire", "double");
        var rounded = shared.ResolveEffects(source, vulnerable, new[] { Effect(6, save: true) },
            Context().WithSaveRollOverrides(new[] { 20 }));
        _test.Eq(rounded.Damage, 5, "3火3冰豁免后余量火优先为2火1冰，再施火弱点得5");
    }

    private void TestPostSaveParentBudget()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = Port();
        port.SharedReduction = 5;
        port.SharedPostSave = true;
        resolver.SetEquipmentAbilityPorts(port, null);
        var source = Unit("source");
        var target = Unit("target", "half");
        var result = resolver.ResolveEffects(source, target, new[] { Effect(40, save: true) },
            Context().WithSaveRollOverrides(new[] { 20 }));
        _test.Eq(result.Damage, 10, "Converted 20 fire + 10 cold is saved to 15, then one shared DR5 applies.");
        _test.Eq(port.Commits, 1, "A beneficial conversion is committed once.");
        var zero = Unit("immune", "immune");
        zero.SetDamageResistanceTyped("fire", "immune");
        _test.Eq(resolver.ResolveEffects(source, zero, new[] { Effect(40) }, Context()).Damage, 0,
            "Post-save floor never raises immunity damage from zero.");
        var preview = resolver.PreviewDamageEffectTyped(source, Unit("preview", "half"), Effect(40), Context());
        _test.Eq(preview.HpDamage, 25, "Preview shares a single DR5 after converted resistance.");
    }

    private void TestBenefitAndPriority()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = Port();
        resolver.SetEquipmentAbilityPorts(port, null);
        var source = Unit("source");
        foreach (var tiers in new[] { ("half", "half", 20), ("immune", "half", 0), ("normal", "normal", 40) })
        {
            var target = Unit("target", tiers.Item2);
            target.SetDamageResistanceTyped("fire", tiers.Item1);
            var result = resolver.ResolveEffects(source, target, new[] { Effect(40) }, Context());
            _test.Eq(result.Damage, tiers.Item3, "无严格收益保留原伤害");
        }
        _test.Eq(port.Commits, 0, "无收益不掷骰不扣次数");
        var saveTie = resolver.ResolveEffects(source, Unit("save_tie", "half"), new[] { Effect(3, save: true) },
            Context().WithSaveRollOverrides(new[] { 20 }));
        _test.Eq(saveTie.Damage, 1, "收益判断必须包含父豁免向下取整");
        _test.Eq(port.Commits, 0, "豁免后收益消失时不提交来源");
        port.Candidates.Add(Candidate("ring", 200, 10000, daily: true));
        port.Candidates.Add(Candidate("set", 300, 10000, mainOnly: true));
        var high = resolver.ResolveEffects(source, Unit("high", "immune"), new[] { Effect(40) }, Context());
        _test.Eq(high.Damage, 20, "七件寒冷免疫时40火转20");
        _test.Eq(port.LastCommitted, "set", "最高优先级覆盖低来源");
        _test.Eq(port.Commits, 1, "只提交一个来源");
        port.Candidates.Clear();
        port.Candidates.Add(Candidate("chest", 100, 5000));
        port.ConversionRollSuccess = false;
        var failed = resolver.ResolveEffects(source, Unit("failed", "half"), new[] { Effect(40) }, Context());
        _test.Eq(failed.Damage, 40, "转换掷骰失败保留原段");
    }

    private void TestConditionalPreviewAndContinuation()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = Port(chance: 5000);
        resolver.SetEquipmentAbilityPorts(port, null);
        var source = Unit("source");
        var target = Unit("target", "half");
        var healthyPreview = resolver.PreviewDamageEffectTyped(source, target, Effect(40), Context());
        _test.Eq(healthyPreview.HpDamage, 35, "生命充足时50%转换期望HP伤害35");
        target.SetCurrentHp(35);
        var preview = resolver.PreviewDamageEffectTyped(source, target, Effect(40), Context());
        _test.Eq(preview.IncomingBudgetDamage, 35, "50%转换入伤预算期望35，不受现有HP上限截断");
        _test.Eq(preview.HpDamage, 32, "35HP目标两分支实际损失30和35，32.5按正式期望取整为32");
        _test.Eq(preview.LethalProbabilityBasisPoints, 5000, "30与40分支不能把期望35当必死");
        _test.Eq(target.GetCurrentHp(), 35, "预览不改变正式HP");
        _test.Eq(port.Commits, 0, "预览不调用真实commit/RNG");
        port.Candidates.Clear();
        port.Candidates.Add(Candidate("ring", 200, 10000, daily: true));
        target = Unit("daily", "immune");
        var working = BattleDamagePreviewWorkingSet.CreateDetached(source, target);
        var first = resolver.PreviewDamageScoreOnWorkingSetTyped(working, Effect(40), Context());
        var second = resolver.PreviewDamageScoreOnWorkingSetTyped(working, Effect(40), Context());
        _test.Eq(first.HpDamage, 20, "首段预览扣分支日次数");
        _test.Eq(second.HpDamage, 40, "同预览后续段不能重复用日次数");
        _test.True(!target.HasStatusEffect("test_conversion_used_ring"), "正式次数不被预览消耗");
    }

    private void TestRandomDefenseSnapshot()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = Port();
        port.SharedReduction = 5;
        port.RandomReduction = true;
        resolver.SetEquipmentAbilityPorts(port, null);
        var source = Unit("source");
        var preview = resolver.PreviewDamageEffectTyped(source, Unit("preview", "half"), Effect(40), Context());
        _test.Eq(preview.HpDamage, 28, "随机DR同一父骰：25与30各半，期望27.5取整28");
        _test.Eq(port.DefenseRolls, 0, "随机防御预览枚举而不推进正式RNG");
        var actual = resolver.ResolveEffects(source, Unit("actual", "half"), new[] { Effect(40) }, Context());
        _test.Eq(actual.Damage, 25, "固定成功防御gate被两个类型共享");
        _test.Eq(port.DefenseRolls, 1, "原方案及转换共用一次防御gate");
    }

    private void TestTimelineOrigin()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = Port();
        port.Candidates.Add(Candidate("set", 300, 10000, mainOnly: true));
        resolver.SetEquipmentAbilityPorts(port, null);
        int actual = resolver.ApplyTaggedDirectDamageToTargetTyped(Unit("terrain", "half"), 40, "fire",
            Unit("source"), damageOriginKind: BattleDamageOriginKind.Terrain);
        _test.Eq(actual, 30, "地形火焰可用通用来源转换");
        _test.Eq(port.LastCommitted, "chest", "地形不能冒充主直接伤害领取高优先来源");
    }

    private void TestSpentDailyPreviewKeepsRandomDefenseDetached()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = new ConversionPort { SharedReduction = 5, RandomReduction = true };
        port.Candidates.Add(Candidate("ring", 200, 10000, daily: true));
        resolver.SetEquipmentAbilityPorts(port, null);
        var source = Unit("source");
        var target = Unit("daily_random", "immune");
        var working = BattleDamagePreviewWorkingSet.CreateDetached(source, target);
        var first = resolver.PreviewDamageScoreOnWorkingSetTyped(working, Effect(40), Context());
        var second = resolver.PreviewDamageScoreOnWorkingSetTyped(working, Effect(40), Context());
        _test.Eq(first.HpDamage, 18, "日转换首段15/20两种随机DR分支");
        _test.Eq(second.HpDamage, 38, "日转换耗尽后仍枚举35/40防御分支");
        _test.Eq(port.DefenseRolls, 0, "日转换耗尽后的后续预览不得调用正式防御RNG");
        _test.Eq(port.Commits, 0, "日转换整个预览不调用真实commit");
        _test.Eq(target.GetCurrentHp(), 100, "连续日转换预览不改变正式HP");
        _test.True(!target.HasStatusEffect("test_conversion_used_ring"), "连续预览不改变正式日次数");
    }

    private void TestGuardIgnoreIsOneParentBudget()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = Port();
        resolver.SetEquipmentAbilityPorts(port, null);
        var source = Unit("source");
        var target = Unit("guarded", "half");
        target.SetStatusEffect(new BattleStatusEffectState
        { status_id = "fire_guard", duration = 100, stacks = 1, power = 1, damage_tag = "fire", guard_block = 3 });
        target.SetStatusEffect(new BattleStatusEffectState
        { status_id = "freeze_guard", duration = 100, stacks = 1, power = 1, damage_tag = "freeze", guard_block = 3 });
        target.SetStatusEffect(new BattleStatusEffectState
        { status_id = "black_star_brand_elite_guard_window", duration = 100, stacks = 1, power = 1 });
        var preview = resolver.PreviewDamageEffectTyped(source, target, Effect(40), Context());
        _test.Eq(preview.HpDamage, 28, "转换预览只忽略父段6点格挡中的4点，保留2点");
        _test.True(target.HasStatusEffect("black_star_brand_elite_guard_window"), "预览不消耗正式忽略格挡来源");
        var actual = resolver.ResolveEffects(source, target, new[] { Effect(40) }, Context());
        _test.Eq(actual.Damage, 28, "火冰独立格挡3+3共享一次忽略4预算");
        _test.Eq(actual.DamageEvents.Length, 1, "忽略格挡与转换仍只有一次父受伤事件");
        _test.True(!target.HasStatusEffect("black_star_brand_elite_guard_window"), "执行只消费一次忽略格挡来源");
    }

    private void TestInitiallyUnavailableSourceKeepsRandomDefenseDetached()
    {
        using var resolver = new FixedHitMaxDamageResolver();
        var port = new ConversionPort { SharedReduction = 5, RandomReduction = true };
        port.Candidates.Add(Candidate("ring", 200, 10000, daily: true));
        resolver.SetEquipmentAbilityPorts(port, null);
        var source = Unit("source");
        var target = Unit("already_used", "immune");
        target.SetStatusEffect(new BattleStatusEffectState
        { status_id = "test_conversion_used_ring", duration = 100, stacks = 1, power = 1 });
        var preview = resolver.PreviewDamageEffectTyped(source, target, Effect(40), Context());
        _test.Eq(preview.HpDamage, 38, "预览开始前日次数已耗尽仍枚举35/40随机DR分支");
        _test.Eq(port.DefenseRolls, 0, "真实日次数已耗尽不能让预览推进正式防御RNG");
        _test.Eq(port.Commits, 0, "已耗尽来源不调用真实转换commit");
        _test.Eq(target.GetCurrentHp(), 100, "已耗尽来源预览不改变正式HP");
        _test.True(target.HasStatusEffect("test_conversion_used_ring"), "预览保留正式已用次数");

        port.Candidates.Clear();
        port.Candidates.Add(Candidate("set", 300, 10000, mainOnly: true));
        var plain = Unit("different_tag_or_origin");
        var cold = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "freeze", power: 40);
        var tagMismatch = resolver.PreviewDamageEffectTyped(source, plain, cold, Context());
        var originMismatch = resolver.PreviewDamageEffectTyped(source, plain, Effect(40),
            Context().WithDamageOriginKind(BattleDamageOriginKind.Terrain));
        _test.Eq(tagMismatch.HpDamage, 38, "当前类型不匹配仍只读枚举拥有者随机防御");
        _test.Eq(originMismatch.HpDamage, 38, "当前来源不匹配仍只读枚举拥有者随机防御");
        _test.Eq(port.DefenseRolls, 0, "类型/来源不匹配不推进正式防御RNG");
    }

    private static DamageResolutionContext Context() => DamageResolutionContext.Empty()
        .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
    private static CombatEffectDefinition Effect(int damage, bool save = false) =>
        TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: damage,
            saveDc: save ? 11 : 0, saveAbility: save ? "constitution" : "",
            saveTag: save ? "magic" : "", savePartialOnSuccess: save);
    private static BattleUnitState Unit(string id, string coldTier = "normal")
    {
        var unit = BattleTestFixture.BuildUnit(id, "enemy", new Vector2I(1, 1), currentHp: 100);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.SetDamageResistanceTyped("freeze", coldTier);
        return unit;
    }
    private static ConversionPort Port(int chance = 10000)
    {
        var port = new ConversionPort();
        port.Candidates.Add(Candidate("chest", 100, chance));
        return port;
    }
    private static BattleIncomingDamageConversionCandidate Candidate(string id, int priority, int chance,
        bool daily = false, bool mainOnly = false) => new()
    {
        SourceKey = id, BindingId = id, EquipmentInstanceId = id,
        Definition = new EquipmentIncomingDamageConversionDefinition
        {
            ConversionId = id, FromDamageTag = "fire", ToDamageTag = "freeze",
            ConvertedPercentBasisPoints = 5000, Priority = priority, ChanceBasisPoints = chance,
            MainDirectOnly = mainOnly, MaxUsesPerPeriod = daily ? 1 : 0,
        },
    };

    // Rule-level port fixture. The production runtime's instance/day persistence
    // is verified separately; markers here travel with detached unit clones.
    private sealed class ConversionPort : IBattleEquipmentDamageQuery,
        IBattleEquipmentIncomingDamageConversionQuery, IBattleEquipmentIncomingDamageConversionSink
    {
        public readonly List<BattleIncomingDamageConversionCandidate> Candidates = new();
        public int SharedReduction, PrimaryReduction, ConvertedReduction, Commits, DefenseRolls;
        public bool ConversionRollSuccess = true, RandomReduction, SharedPostSave;
        public string LastCommitted = "";
        public bool HasIncomingDamageConversionSource(BattleUnitState targetUnit) =>
            targetUnit != null && Candidates.Count > 0;
        public IReadOnlyList<BattleIncomingDamageConversionCandidate> CollectIncomingDamageConversions(BattleIncomingDamageConversionContext context)
            => Candidates.FindAll(candidate => candidate.Definition.FromDamageTag == context.DamageTag
                && (!candidate.Definition.MainDirectOnly || context.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect)
                && !context.TargetUnit.HasStatusEffect(new StringName("test_conversion_used_" + candidate.SourceKey)));
        public bool TryCommitIncomingDamageConversion(BattleIncomingDamageConversionContext context, BattleIncomingDamageConversionCandidate candidate)
        {
            Commits++;
            LastCommitted = candidate.SourceKey;
            if (!ConversionRollSuccess) return false;
            return Consume(context, candidate);
        }
        public bool TryPrepareIncomingDamageConversion(
            BattleIncomingDamageConversionContext context,
            BattleIncomingDamageConversionCandidate candidate
        ) => ConversionRollSuccess
            && CollectIncomingDamageConversions(context).Any(current =>
                current.SourceKey == candidate.SourceKey
            );
        public bool CommitPreparedIncomingDamageConversion(
            BattleIncomingDamageConversionContext context,
            BattleIncomingDamageConversionCandidate candidate
        ) => CollectIncomingDamageConversions(context).Any(current =>
                current.SourceKey == candidate.SourceKey
            )
            && Consume(context, candidate);
        public bool ApplyIncomingDamageConversionPreviewUsage(BattleIncomingDamageConversionContext context, BattleIncomingDamageConversionCandidate candidate)
            => Consume(context, candidate);
        private static bool Consume(BattleIncomingDamageConversionContext context, BattleIncomingDamageConversionCandidate candidate)
        {
            if (candidate.Definition.MaxUsesPerPeriod > 0)
                context.TargetUnit.SetStatusEffect(new BattleStatusEffectState
                { status_id = new StringName("test_conversion_used_" + candidate.SourceKey), duration = 100, stacks = 1, power = 1 });
            return true;
        }
        public IReadOnlyList<BattleEquipmentAbilityDamageReductionResult> CollectDamageReductions(BattleEquipmentAbilityDamageReductionContext context)
        {
            var reductions = new List<BattleEquipmentAbilityDamageReductionResult>();
            bool gate = true;
            if (RandomReduction)
            {
                bool Roll() { DefenseRolls++; return true; }
                gate = context.IncomingConversionRollSnapshot == null ? Roll()
                    : context.IsPreview
                        ? context.IncomingConversionRollSnapshot.GetOrEvaluatePreview("shared-defense", 5000)
                        : context.IncomingConversionRollSnapshot.GetOrEvaluate("shared-defense", Roll);
            }
            if (gate && SharedReduction > 0)
                reductions.Add(new() { BindingId = "shared", SourceKey = "shared", Amount = SharedReduction, PreservePositiveDamage = SharedPostSave });
            int typed = context.DamageTag == "fire" ? PrimaryReduction : ConvertedReduction;
            if (typed > 0)
                reductions.Add(new() { BindingId = context.DamageTag, SourceKey = context.DamageTag.ToString(), Amount = typed });
            return reductions;
        }
        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceOnHit(BattleEquipmentAbilityBonusDamageDiceContext context) => Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>();
        public StringName ResolveDamageRollModeOverride(BattleEquipmentAbilityDamageRollModeContext context) => context.CurrentRollMode;
        public IReadOnlyList<BattleEquipmentAbilityMitigationAuraResult> CollectMitigationAuras(BattleEquipmentAbilityMitigationAuraContext context) => Array.Empty<BattleEquipmentAbilityMitigationAuraResult>();
        public IReadOnlyList<BattleEquipmentAbilityMitigationTierResult> CollectMitigationTiers(BattleEquipmentAbilityMitigationTierContext context) => Array.Empty<BattleEquipmentAbilityMitigationTierResult>();
        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceForEffect(BattleEquipmentAbilityDirectDamageContext context) => Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>();
    }
}
