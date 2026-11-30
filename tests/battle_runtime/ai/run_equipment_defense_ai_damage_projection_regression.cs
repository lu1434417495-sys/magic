using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using Godot;

public partial class run_equipment_defense_ai_damage_projection_regression
    : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestGroupGuardUsesOneFrozenCommandTargetPlan();
            TestRedirectedDamageIsValuedOnProtector();
            TestLowHpRecoveryUsesNetHpLoss();
            TestRandomChainKeepsExpectedValueFallback();
            TestSaveBranchesDoNotInventCertainLethal();
            TestRedirectRetainsSaveLethalBranches();
            TestSequentialSavesShareOneReroll();
            TestSequentialSavesConsumeFiniteAdvantage();
            TestIndependentTargetsHaveBoundedBranchCost();
            TestCoverCancelsDamageAndAttachedControl();
            TestFortressAuraRefreshKeepsTargetSemantics();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(
            _test.Finish("Equipment defense AI damage projection regression")
        );
    }

    private void TestCoverCancelsDamageAndAttachedControl()
    {
        var actor = BuildUnit("cover_control_actor", "hostile", new(1, 1));
        var target = BuildUnit("cover_control_target", "player", new(3, 1));
        var protector = BuildUnit("cover_control_protector", "player", new(3, 2));
        protector.EquipmentDefenseState.Sources = new[] { new BattleEquipmentDefenseSource("cover", "cover",
            new EquipmentCoverInterceptionDefenseDefinition { ProfileId = "cover", ReplacementGroupId = "cover",
                ActivationSkillId = "cover", TargetRadius = 1, CancelDirectHit = true }) };
        using var fixture = BuildFixture("cover_control", actor, target, protector);
        var damage = TestSkillDefinitionProjection.BuildEffect("damage", power: 10, damageTag: "physical_blunt",
            resolveAsWeaponAttack: true);
        var prone = TestSkillDefinitionProjection.BuildEffect("status", statusId: "prone", durationTu: 60,
            healMultiplierPercent: 100);
        _test.True(prone.EffectKind == BattleEffectKind.Status, "倒地fixture必须使用正式status效果。");
        var skill = TestSkillDefinitionProjection.BuildSkill("cover_control_skill", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("cover_control_skill", effects: new[] { damage, prone },
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 6));
        var baseline = Score(fixture, actor, skill, target);
        _test.True(baseline.estimated_control_target_ids.Contains(target.unit_id), "无掩护时命中附带倒地应有控制收益。");
        protector.EquipmentDefenseState.Preparations["cover"] = new("cover", target.unit_id);
        var covered = Score(fixture, actor, skill, target);
        _test.Eq(covered.estimated_damage, 0, "掩护应取消整次命中的伤害。");
        _test.False(covered.estimated_control_target_ids.Contains(target.unit_id), "掩护取消命中后不得保留附带倒地控制收益。");
        _test.Eq(protector.EquipmentDefenseState.Preparations.Count, 1, "AI不得消费正式掩护准备。");
    }

    private void TestFortressAuraRefreshKeepsTargetSemantics()
    {
        BattleUnitState enemy = BuildUnit("fortress_refresh_enemy", "hostile", new(4, 2));
        BattleUnitState protector = BuildUnit("fortress_refresh_source", "player", new(1, 2));
        BattleUnitState nearbyAlly = BuildUnit("fortress_refresh_near", "player", new(2, 2));
        BattleUnitState distantAlly = BuildUnit("fortress_refresh_far", "player", new(6, 2));
        var form = new EquipmentFortressFormDefenseDefinition
        {
            ProfileId = "fortress_refresh_form",
            ReplacementGroupId = "fortress_refresh",
            ActivationSkillId = "fortress_refresh_skill",
            AuraReplacementGroupId = "fortress_refresh_aura",
            DurationTu = 300,
            AuraRadius = 2,
            ForcedMoveImmune = true,
            ProneImmune = true,
        };
        var source = new BattleEquipmentDefenseSource(
            "fortress_refresh_source",
            "fortress_refresh_binding",
            form
        );
        protector.EquipmentDefenseState.Sources = new[] { source };
        protector.EquipmentDefenseState.FormExpiresAtTu[source.Key] = 300;
        using var fixture = BuildFixture(
            "fortress_aura_refresh",
            enemy,
            protector,
            nearbyAlly,
            distantAlly
        );

        BattleEquipmentDefenseRules.RefreshAuraImmunities(fixture.State, fixture.Grid);
        _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(nearbyAlly),
            "活跃堡垒来源应为范围内友方刷新强制位移免疫。");
        _test.True(BattleEquipmentDefenseRules.ProneImmune(nearbyAlly),
            "活跃堡垒来源应为范围内友方刷新倒地免疫。");
        _test.False(BattleEquipmentDefenseRules.ForcedMoveImmune(distantAlly),
            "堡垒刷新不得把范围外友方纳入光环。");
        _test.False(BattleEquipmentDefenseRules.ProneImmune(enemy),
            "堡垒刷新不得把敌方纳入友方光环。");

        BattleDetachedPreviewState deadSourcePreview = null;
        BattleDetachedPreviewState expiredSourcePreview = null;
        try
        {
            deadSourcePreview = BattleDetachedPreviewState.Create(fixture.State);
            deadSourcePreview.State.GetUnitForWrite(protector.unit_id).MarkDead();
            BattleEquipmentDefenseRules.RefreshAuraImmunities(deadSourcePreview.State, fixture.Grid);
            deadSourcePreview.State.TryResolveUnitReadOnly(nearbyAlly.unit_id, out BattleUnitState deadSourceAlly);
            _test.True(deadSourceAlly != null, "detached来源死亡分支必须保留范围内友方。");
            _test.False(BattleEquipmentDefenseRules.ForcedMoveImmune(deadSourceAlly),
                "detached堡垒来源死亡后应在同一刷新边界清除强制位移免疫。");
            _test.False(BattleEquipmentDefenseRules.ProneImmune(deadSourceAlly),
                "detached堡垒来源死亡后应在同一刷新边界清除倒地免疫。");

            expiredSourcePreview = BattleDetachedPreviewState.Create(fixture.State);
            expiredSourcePreview.State.timeline.current_tu = 300;
            BattleEquipmentDefenseRules.RefreshAuraImmunities(expiredSourcePreview.State, fixture.Grid);
            expiredSourcePreview.State.TryResolveUnitReadOnly(nearbyAlly.unit_id, out BattleUnitState expiredSourceAlly);
            _test.True(expiredSourceAlly != null, "detached来源到期分支必须保留范围内友方。");
            _test.False(BattleEquipmentDefenseRules.ForcedMoveImmune(expiredSourceAlly),
                "detached堡垒来源到期后应清除强制位移免疫。");
            _test.False(BattleEquipmentDefenseRules.ProneImmune(expiredSourceAlly),
                "detached堡垒来源到期后应清除倒地免疫。");

            _test.True(protector.IsAlive(), "detached来源失效不得杀死原盘堡垒来源。");
            _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(nearbyAlly),
                "detached来源失效不得清除原盘友方的强制位移免疫。");
            _test.True(BattleEquipmentDefenseRules.ProneImmune(nearbyAlly),
                "detached来源失效不得清除原盘友方的倒地免疫。");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(expiredSourcePreview?.State);
            BattleTestFixture.DisposeBattleState(deadSourcePreview?.State);
        }
    }

    private void TestSaveBranchesDoNotInventCertainLethal()
    {
        var actor = BuildUnit("save_actor", "hostile", new(1, 1));
        var target = BuildUnit("save_target", "player", new(3, 1));
        target.SetCurrentHp(15);
        InstallGuard(target);
        using var fixture = BuildFixture("save_guard_expected", actor, target);
        var score = Score(fixture, actor, BuildDamageSkill("save_guard", 1, 40, withSave: true), target);
        var damage = score.damage_estimates_by_target_id[target.unit_id].Single();
        _test.False(damage.StableLethal, "40伤害经50%守护和50%半伤豁免后，15HP不能视为必杀。");
        _test.Eq(damage.LethalProbabilityBasisPoints, 5000, "只有豁免失败分支致死，概率应为50%。");
        _test.Eq(target.GetCurrentHp(), 15, "AI分支不得写回正式HP。");
        _test.Eq(target.EquipmentDefenseState.Preparations.Count, 1, "AI分支不得消耗正式守护。");
        _test.Eq(target.EquipmentDefenseState.CooldownUntilTu.Count, 0, "AI分支不得写正式防守冷却。");
    }

    private void TestRedirectRetainsSaveLethalBranches()
    {
        var actor = BuildUnit("redirect_save_actor", "hostile", new(1, 1));
        var target = BuildUnit("redirect_save_target", "player", new(3, 1));
        var protector = BuildUnit("redirect_save_protector", "player", new(3, 2));
        protector.SetCurrentHp(15);
        protector.EquipmentDefenseState.Sources = new[] { new BattleEquipmentDefenseSource("redirect_save", "redirect_binding",
            new EquipmentDamageRedirectDefenseDefinition { ProfileId = "redirect", ReplacementGroupId = "redirect",
                ActivationSkillId = "redirect", TargetRadius = 1 }) };
        protector.EquipmentDefenseState.Preparations["redirect_save"] = new("redirect", target.unit_id);
        using var fixture = BuildFixture("redirect_save_expected", actor, target, protector);
        var score = Score(fixture, actor, BuildDamageSkill("redirect_save_skill", 1, 20, withSave: true), target);
        var damage = score.damage_estimates_by_target_id[protector.unit_id].Single();
        _test.Eq(SumDamage(score, target.unit_id), 0, "两个豁免分支均应转移原目标伤害。");
        _test.Eq(damage.LethalProbabilityBasisPoints, 5000, "保护者只有承担完整20伤害的分支倒下。");
        _test.False(damage.StableLethal, "代伤保护者的50%倒下风险不得变为必杀。");
        _test.Eq(protector.GetCurrentHp(), 15, "代伤预览不得修改保护者HP。");
        _test.Eq(protector.EquipmentDefenseState.Preparations.Count, 1, "代伤预览不得消费正式准备。");
    }

    private void TestSequentialSavesShareOneReroll()
    {
        var actor = BuildUnit("reroll_actor", "hostile", new(1, 1));
        var target = BuildUnit("reroll_target", "player", new(3, 1));
        target.SetCurrentHp(1);
        InstallGuard(target);
        using var fixture = BuildFixture("defense_save_reroll", actor, target);
        fixture.Resolver.SetEquipmentSaveModifierPorts(new StateRerollQuery(), null);
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 20, damageTag: "physical_blunt",
            saveDc: 11, saveAbility: "agility", saveTag: "defense_save", savePartialOnSuccess: false);
        var skill = TestSkillDefinitionProjection.BuildSkill("two_saves", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("two_saves", effects: new[] { effect, effect },
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 6));
        var score = Score(fixture, actor, skill, target);
        var damage = score.damage_estimates_by_target_id[target.unit_id].Single();
        _test.Eq(damage.LethalProbabilityBasisPoints, 5000,
            "两次独立50%豁免共享一次失败重掷时，至少一次失败概率为50%，不能每次免费重掷。");
        _test.Eq(fixture.State.GetEquipmentPeriodUses("reroll_instance", "once_reroll"), 0,
            "重掷的branch本地usage不能写回正式battle ledger。");
        _test.Eq(target.GetCurrentHp(), 1, "连续豁免AI预览不得写回生命。");
        target.AddSaveAdvantageTagTyped("defense_save");
        var advantaged = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(fixture.State, actor, skill,
            skill.CombatProfile.EffectDefinitions, new[] { target.unit_id }, fixture.Resolver, fixture.Grid, 1, false);
        _test.True(Math.Abs(advantaged.Units[target.unit_id].LethalProbabilityBasisPoints - 1563) <= 1,
            "优势加一次共享失败重掷的两次检定应保留约15.625%的倒下概率。");
        try
        {
            TrueRandomSeedService.ConfigureDeterministicForTests(19371);
            long expectedNextSeed = TrueRandomSeedService.GenerateSeed();
            TrueRandomSeedService.ConfigureDeterministicForTests(19371);
            for (int index = 0; index < 3; index++)
            {
                BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(fixture.State, actor, skill,
                    skill.CombatProfile.EffectDefinitions, new[] { target.unit_id }, fixture.Resolver, fixture.Grid,
                    BattleDamagePreviewRollMode.Maximum, 1, 1, false);
                BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(fixture.State, actor, skill,
                    skill.CombatProfile.EffectDefinitions, new[] { target.unit_id }, fixture.Resolver, fixture.Grid,
                    BattleDamagePreviewRollMode.Minimum, 20, 1, false);
            }
            _test.Eq(TrueRandomSeedService.GenerateSeed(), expectedNextSeed,
                "上下界预览必须覆盖优势加重掷所需四个骰槽，不能消耗正式随机源。");
        }
        finally { TrueRandomSeedService.ClearDeterministicForTests(); }
    }

    private void TestSequentialSavesConsumeFiniteAdvantage()
    {
        var actor = BuildUnit("advantage_actor", "hostile", new(1, 1));
        var target = BuildUnit("advantage_target", "player", new(3, 1));
        target.SetCurrentHp(1);
        InstallGuard(target);
        using var fixture = BuildFixture("defense_finite_advantage", actor, target);
        fixture.Resolver.SetEquipmentSaveModifierPorts(new StateRerollQuery(grantAdvantage: true), null);
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 20, damageTag: "lightning",
            saveDc: 11, saveAbility: "agility", savePartialOnSuccess: false);
        var skill = TestSkillDefinitionProjection.BuildSkill("two_advantage_saves", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("two_advantage_saves", effects: new[] { effect, effect },
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 6));
        var score = Score(fixture, actor, skill, target);
        _test.Eq(score.damage_estimates_by_target_id[target.unit_id].Single().LethalProbabilityBasisPoints, 6250,
            "一次有限优势只让首检定为75%，后续回到50%；存活概率应为37.5%。");
        _test.Eq(fixture.State.GetEquipmentPeriodUses("reroll_instance", "once_reroll"), 0,
            "有限优势预览必须只写detached ledger。");
    }

    private void TestIndependentTargetsHaveBoundedBranchCost()
    {
        var actor = BuildUnit("many_save_actor", "hostile", new(1, 1));
        var targets = Enumerable.Range(0, 8).Select(i => BuildUnit($"many_save_{i}", "player", new(3 + i % 4, 1 + i / 4))).ToArray();
        foreach (var target in targets) InstallGuard(target);
        using var fixture = BuildFixture("many_independent_saves", actor, targets);
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 10, damageTag: "physical_blunt",
            saveDc: 11, saveAbility: "agility", savePartialOnSuccess: true);
        var effects = new[] { effect, effect };
        var skill = TestSkillDefinitionProjection.BuildSkill("many_saves", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("many_saves", effects: effects, targetMode: "unit",
                targetTeamFilter: "enemy", rangeValue: 6, targetSelectionMode: "multi_unit", minTargetCount: 1, maxTargetCount: 8));
        var timer = Stopwatch.StartNew();
        var result = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(fixture.State, actor, skill, effects,
            targets.Select(t => t.unit_id).ToArray(), fixture.Resolver, fixture.Grid, 1, false);
        timer.Stop();
        GD.Print($"Defense save diagnostic: targets=8 effects=2 peak_branches={result.PeakBranchCount} packet_resolutions={result.PacketResolutionCount} elapsed_ms={timer.ElapsedMilliseconds}");
        _test.True(result.PeakBranchCount <= 4, "无跨单位依赖的八目标不得形成独立豁免的笛卡尔积。");
        _test.Eq(result.Units[targets[0].unit_id].DirectHpDamage, 8, "两段10点伤害各经守护和半伤豁免，平均总损失为8。");
        _test.True(targets.All(t => t.GetCurrentHp() == 100 && t.EquipmentDefenseState.Preparations.Count == 1),
            "多目标preview必须保持全部正式HP与准备不变。");
    }

    private static void InstallGuard(BattleUnitState target)
    {
        target.EquipmentDefenseState.Sources = new[] { new BattleEquipmentDefenseSource("save_guard", "guard_binding",
            new EquipmentPreparedGuardDefenseDefinition { ProfileId = "save_guard", ReplacementGroupId = "guard",
                ActivationSkillId = "guard", SelfReductionBasisPoints = 5000, OpportunityGroupId = "guard", CooldownTu = 60 }) };
        target.EquipmentDefenseState.Preparations["save_guard"] = new("guard", target.unit_id);
    }

    private sealed class StateRerollQuery : IBattleEquipmentSaveModifierQuery
    {
        private readonly BattleEquipmentSaveModifierCandidate _candidate;
        internal StateRerollQuery(bool grantAdvantage = false) => _candidate = new()
        {
            SourceKey = "reroll_source", BindingId = "reroll_binding", EquipmentInstanceId = "reroll_instance",
            Definition = new EquipmentSaveModifierDefinition { ModifierId = "once_reroll", SourceTeamFilter = "any",
                RerollOnFailure = !grantAdvantage, GrantAdvantage = grantAdvantage,
                UsagePeriod = EquipmentAbilityUsagePeriodKind.PerBattle, MaxUses = 1 },
        };
        public IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(BattleEquipmentSaveModifierContext context) =>
            context.BattleState.GetEquipmentPeriodUses("reroll_instance", "once_reroll") > 0
                ? Array.Empty<BattleEquipmentSaveModifierCandidate>() : new[] { _candidate };
    }

    private void TestGroupGuardUsesOneFrozenCommandTargetPlan()
    {
        BattleUnitState attacker = BuildUnit("group_guard_attacker", "hostile", new(1, 1));
        BattleUnitState protector = BuildUnit("group_guard_protector", "player", new(3, 1));
        BattleUnitState protectedAlly = BuildUnit("group_guard_ally", "player", new(3, 2));
        const string sourceKey = "group_guard_source";
        protector.EquipmentDefenseState.Sources = new[]
        {
            new BattleEquipmentDefenseSource(
                sourceKey,
                "group_guard_binding",
                new EquipmentPreparedGuardDefenseDefinition
                {
                    ProfileId = "group_guard_profile",
                    ReplacementGroupId = "group_guard",
                    ReplacementPriority = 100,
                    ActivationSkillId = "prepare_group_guard",
                    SelfReductionBasisPoints = 5000,
                    AllyReductionBasisPoints = 5000,
                    AllyRadius = 1,
                    MaxAllies = 1,
                    FrontOnly = false,
                    MeleeOnly = false,
                    OpportunityGroupId = "group_guard_opportunity",
                    CooldownTu = 60,
                }
            ),
        };
        protector.EquipmentDefenseState.Preparations[sourceKey] =
            new BattleEquipmentDefensePreparation("prepare_group_guard", protector.unit_id);

        using var fixture = BuildFixture(
            "equipment_defense_ai_group_guard",
            attacker,
            protector,
            protectedAlly
        );
        SkillDefinition skill = BuildDamageSkill("ai_group_guard_attack", maxTargets: 2);
        BattleAiScoreInput score = Score(
            fixture,
            attacker,
            skill,
            protector,
            protectedAlly
        );

        _test.True(score != null, "AI应为群体攻击生成评分输入。");
        if (score == null)
            return;
        _test.Eq(score.target_count, 2, "命令级防守预览不得丢失群体攻击目标。");
        _test.Eq(
            score.estimated_enemy_damage,
            10,
            "一次准备守护应在同一冻结命令中同时保护守护者与一个邻近友军。"
        );
        _test.Eq(
            SumDamage(score, protector.unit_id),
            5,
            "守护者直伤应采用命令级50%减伤结果。"
        );
        _test.Eq(
            SumDamage(score, protectedAlly.unit_id),
            5,
            "邻近友军直伤应采用同一命令冻结的群体守护结果。"
        );
    }

    private void TestRedirectedDamageIsValuedOnProtector()
    {
        BattleUnitState attacker = BuildUnit("redirect_attacker", "hostile", new(1, 1));
        BattleUnitState originalTarget = BuildUnit("redirect_target", "player", new(3, 1));
        BattleUnitState protector = BuildUnit("redirect_protector", "player", new(3, 2));
        const string sourceKey = "redirect_source";
        protector.EquipmentDefenseState.Sources = new[]
        {
            new BattleEquipmentDefenseSource(
                sourceKey,
                "redirect_binding",
                new EquipmentDamageRedirectDefenseDefinition
                {
                    ProfileId = "redirect_profile",
                    ReplacementGroupId = "redirect_group",
                    ActivationSkillId = "prepare_redirect",
                    TargetRadius = 1,
                    AttackBonusOnHpLoss = 2,
                }
            ),
        };
        protector.EquipmentDefenseState.Preparations[sourceKey] =
            new BattleEquipmentDefensePreparation("prepare_redirect", originalTarget.unit_id);

        using var fixture = BuildFixture(
            "equipment_defense_ai_redirect",
            attacker,
            originalTarget,
            protector
        );
        SkillDefinition skill = BuildDamageSkill("ai_redirect_attack", maxTargets: 1);
        BattleAiScoreInput score = Score(fixture, attacker, skill, originalTarget);

        _test.True(score != null, "AI应为代伤目标生成评分输入。");
        if (score == null)
            return;
        _test.Eq(
            SumDamage(score, originalTarget.unit_id),
            0,
            "原目标被完整代伤时不得保留虚假的直伤收益。"
        );
        _test.Eq(
            SumDamage(score, protector.unit_id),
            10,
            "AI应把实际损血记录在未列为技能目标的牺牲保护者上。"
        );
        _test.Eq(
            score.estimated_enemy_damage,
            10,
            "代伤不得让整条命令的敌方伤害收益消失。"
        );
        _test.Eq(
            score.target_count,
            1,
            "牺牲保护者参与伤害结算，但不应伪装成技能的合法选择目标。"
        );
    }

    private void TestLowHpRecoveryUsesNetHpLoss()
    {
        BattleUnitState attacker = BuildUnit("recovery_attacker", "hostile", new(1, 1));
        BattleUnitState target = BuildUnit("recovery_target", "player", new(3, 1));
        target.SetCurrentHp(20);
        const string instanceId = "recovery_necklace_instance";
        var equipment = new EquipmentState();
        equipment.SetEquippedEntry(
            "necklace",
            "recovery_necklace",
            new[] { new StringName("necklace") },
            EquipmentInstanceState.CreateInstance("recovery_necklace", instanceId)
        );
        target.SetEquipmentView(equipment);
        target.EquipmentDefenseState.Sources = new[]
        {
            new BattleEquipmentDefenseSource(
                "recovery_source",
                "recovery_binding",
                new EquipmentLowHpRecoveryDefenseDefinition
                {
                    ProfileId = "recovery_profile",
                    ReplacementGroupId = "recovery_group",
                    ThresholdPercent = 20,
                    RecoveryDice = new DiceExpressionDefinition
                    {
                        Terms = new[]
                        {
                            new DiceExpressionTermDefinition { DiceCount = 2, DiceSides = 10 },
                        },
                    },
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKinds.PerWorldDay,
                    MaxUsesPerPeriod = 1,
                    UsageKey = "recovery_daily",
                    ExternalPositiveDamageOnly = true,
                    RequireSurviving = true,
                },
                instanceId
            ),
        };

        using var fixture = BuildFixture("equipment_defense_ai_recovery", attacker, target);
        fixture.State.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 0 }
            )
        );
        BattleAiScoreInput score = Score(
            fixture,
            attacker,
            BuildDamageSkill("ai_recovery_attack", maxTargets: 1, power: 15),
            target
        );

        _test.True(score != null, "AI应为低血恢复场景生成评分输入。");
        if (score == null)
            return;
        _test.Eq(
            SumDamage(score, target.unit_id),
            4,
            "15点实际伤害触发平均11点恢复后，AI应只计4点净生命损失。"
        );
        _test.Eq(score.estimated_enemy_damage, 4, "低血恢复必须进入正式攻击收益评分。");
        target.SetCurrentHp(30);
        BattleAiScoreInput saveScore = Score(fixture, attacker,
            BuildDamageSkill("ai_save_recovery", maxTargets: 1, power: 30, withSave: true), target);
        var saveDamage = saveScore.damage_estimates_by_target_id[target.unit_id].Single();
        _test.Eq(saveDamage.LethalProbabilityBasisPoints, 5000, "完整30伤害分支倒下，15伤害分支存活并触发恢复。");
        _test.False(saveDamage.StableLethal, "有恢复的存活豁免分支不得被平均骰固定失败替代。");
        _test.Eq(target.GetCurrentHp(), 30, "恢复分支预览不得写正式HP。");
    }

    private void TestRandomChainKeepsExpectedValueFallback()
    {
        SkillDefinition skill = BuildDamageSkill(
            "ai_random_chain_defense_fallback",
            maxTargets: 1,
            targetSelectionMode: "random_chain"
        );
        int baselineDamage;
        using (var baseline = BuildFixture(
            "equipment_defense_ai_random_chain_baseline",
            BuildUnit("chain_baseline_attacker", "hostile", new(1, 1)),
            BuildUnit("chain_baseline_target", "player", new(3, 1))))
        {
            BattleUnitState actor = baseline.State.GetUnit("chain_baseline_attacker");
            BattleUnitState target = baseline.State.GetUnit("chain_baseline_target");
            baselineDamage = ScoreRandomChain(baseline, actor, target, skill).estimated_enemy_damage;
        }

        BattleUnitState defendedActor = BuildUnit("chain_defended_attacker", "hostile", new(1, 1));
        BattleUnitState defendedTarget = BuildUnit("chain_defended_target", "player", new(3, 1));
        defendedTarget.EquipmentDefenseState.Sources = new[]
        {
            new BattleEquipmentDefenseSource(
                "chain_guard_source",
                "chain_guard_binding",
                new EquipmentPreparedGuardDefenseDefinition
                {
                    ProfileId = "chain_guard_profile",
                    ReplacementGroupId = "chain_guard",
                    ReplacementPriority = 100,
                    ActivationSkillId = "chain_guard_prepare",
                    SelfReductionBasisPoints = 5000,
                    OpportunityGroupId = "chain_guard_opportunity",
                    CooldownTu = 60,
                }
            ),
        };
        defendedTarget.EquipmentDefenseState.Preparations["chain_guard_source"] =
            new BattleEquipmentDefensePreparation("chain_guard_prepare", defendedTarget.unit_id);
        using var defended = BuildFixture(
            "equipment_defense_ai_random_chain_defended",
            defendedActor,
            defendedTarget
        );
        BattleAiScoreInput defendedScore = ScoreRandomChain(
            defended,
            defendedActor,
            defendedTarget,
            skill
        );
        _test.True(baselineDamage > 0, "随机链期望值基线应保留正伤害收益。");
        _test.Eq(defendedScore.target_count, 0, "随机链候选池不得伪装为确定目标序列。");
        _test.Eq(
            defendedScore.estimated_enemy_damage,
            baselineDamage,
            "随机链应保留既有候选期望评分，不得把候选池作为群体防守命令投影。"
        );
    }

    private static Fixture BuildFixture(
        string battleId,
        BattleUnitState attacker,
        params BattleUnitState[] defenders
    )
    {
        BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(8, 5));
        BattleTestFixture.InstallUnits(state, defenders, new[] { attacker });
        state.active_unit_id = attacker.unit_id;
        return new Fixture(state);
    }

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(
            unitId,
            factionId,
            coord,
            currentHp: 100
        );
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("agility", 10);
        return unit;
    }

    private static SkillDefinition BuildDamageSkill(
        StringName skillId,
        int maxTargets,
        int power = 10,
        StringName targetSelectionMode = default,
        bool withSave = false
    )
    {
        CombatEffectDefinition damage = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            power: power,
            damageTag: "physical_blunt",
            saveDc: withSave ? 11 : 0, saveAbility: "agility", savePartialOnSuccess: withSave
        );
        CombatSkillDefinition combat = TestSkillDefinitionProjection.BuildCombatProfile(
            skillId,
            effects: new[] { damage },
            targetMode: "unit",
            targetTeamFilter: "enemy",
            rangeValue: 6,
            targetSelectionMode: targetSelectionMode == default
                ? maxTargets > 1 ? "multi_unit" : "single_unit"
                : targetSelectionMode,
            minTargetCount: 1,
            maxTargetCount: maxTargets
        );
        return TestSkillDefinitionProjection.BuildSkill(
            skillId,
            displayName: skillId.ToString(),
            combatProfile: combat
        );
    }

    private static BattleAiScoreInput Score(
        Fixture fixture,
        BattleUnitState attacker,
        SkillDefinition skill,
        params BattleUnitState[] targets
    )
    {
        attacker.AddKnownActiveSkill(skill.SkillId);
        attacker.SetKnownSkillLevelTyped(skill.SkillId, 1);
        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = attacker,
            grid_service = fixture.Grid,
        };
        context.SetSkillDefinitions(
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = attacker.unit_id,
            skill_id = skill.SkillId,
            target_unit_id = targets[0].unit_id,
            target_coord = targets[0].GetAnchorCoord(),
        };
        var preview = new BattlePreview { allowed = true,
            hit_preview = skill.CombatProfile.EffectDefinitions.Any(e => e.ResolveAsWeaponAttack)
                ? new AttackPreviewData { HitRatePercent = 100, SuccessRatePercent = 100 } : null };
        foreach (BattleUnitState target in targets)
        {
            command.AddTargetUnitId(target.unit_id);
            preview.AddTargetUnitId(target.unit_id);
        }
        fixture.Commands.Add(command);
        return fixture.ScoreService.BuildSkillScoreInput(
            context,
            skill,
            command,
            preview,
            skill.CombatProfile.EffectDefinitions
        );
    }

    private static BattleAiScoreInput ScoreRandomChain(
        Fixture fixture,
        BattleUnitState attacker,
        BattleUnitState candidate,
        SkillDefinition skill
    )
    {
        attacker.AddKnownActiveSkill(skill.SkillId);
        attacker.SetKnownSkillLevelTyped(skill.SkillId, 1);
        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = attacker,
            grid_service = fixture.Grid,
        };
        context.SetSkillDefinitions(
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = attacker.unit_id,
            skill_id = skill.SkillId,
        };
        var preview = new BattlePreview { allowed = true };
        preview.AddRandomChainCandidateUnitId(candidate.unit_id);
        fixture.Commands.Add(command);
        return fixture.ScoreService.BuildSkillScoreInput(
            context,
            skill,
            command,
            preview,
            skill.CombatProfile.EffectDefinitions
        );
    }

    private static int SumDamage(BattleAiScoreInput score, StringName unitId)
    {
        if (
            score?.damage_estimates_by_target_id == null
            || !score.damage_estimates_by_target_id.TryGetValue(
                unitId,
                out List<BattleAiScoreService.DamageEstimateBreakdown> estimates
            )
        )
        {
            return 0;
        }
        int total = 0;
        foreach (BattleAiScoreService.DamageEstimateBreakdown estimate in estimates)
        {
            total += Math.Max(estimate?.HpDamage ?? 0, 0);
        }
        return total;
    }

    private sealed class Fixture : IDisposable
    {
        internal BattleState State { get; }
        internal BattleGridService Grid { get; } = new();
        internal BattleAiScoreService ScoreService { get; } = new();
        internal List<BattleCommand> Commands { get; } = new();
        private readonly BattleDamageResolver _damageResolver = new();
        internal BattleDamageResolver Resolver => _damageResolver;

        internal Fixture(BattleState state)
        {
            State = state;
            ScoreService.Setup(_damageResolver);
        }

        public void Dispose()
        {
            foreach (BattleCommand command in Commands)
            {
                BattleTestFixture.DisposeBattleCommand(command);
            }
            ScoreService.Dispose();
            _damageResolver.Dispose();
            Grid.Dispose();
        }
    }
}
