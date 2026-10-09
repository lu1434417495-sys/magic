using System;
using System.Linq;
using Godot;

// Production definitions -> effective level rules, independent status saves and practice grants.
public partial class run_ten_skill_normalization_regression : LifecycleTestSceneTree
{
    private sealed record SkillSpec(
        string Id,
        int BaseDice,
        StringName DamageTag,
        StringName DamageSave,
        StringName SaveTag,
        StringName StatusId,
        StringName StatusSave,
        int BaseRange,
        int UpgradedRange,
        int BaseArea,
        int ApCost,
        int MpCost,
        int AuraCost,
        int BaseCooldown,
        int UpgradedCooldown,
        int BaseAttackBonus,
        int PromotedAttackBonus,
        BattleGroundPresentationStyle PresentationStyle,
        string AnimationProfileId,
        string DamageText,
        string SaveText,
        string StatusText,
        string[] UnsupportedText);

    private static readonly SkillSpec[] Specs =
    {
        new("mage_apocalypse_word", 6, "negative_energy", "constitution", "magic", "marked", "willpower",
            5, 6, 2, 3, 120, 1, 20, 15, -2, -1, BattleGroundPresentationStyle.ApocalypseWord,
            "apocalypse_word", "负能量", "体质魔法", "标记", new[] { "斩杀", "低生命" }),
        new("mage_hallucinatory_field", 4, "psychic", "willpower", "illusion", "marked", "willpower",
            4, 5, 2, 3, 80, 0, 15, 10, 0, 0, BattleGroundPresentationStyle.HallucinatoryField,
            "hallucinatory_field", "心灵", "意志幻术", "标记", new[] { "命中-15%", "移动成本", "AI路径" }),
        new("mage_living_meteor", 5, "fire", "agility", "magic", "marked", "willpower",
            4, 5, 1, 3, 100, 0, 20, 15, 0, 0, BattleGroundPresentationStyle.LivingMeteor,
            "living_meteor", "火焰", "敏捷魔法", "标记", new[] { "缓慢滚动", "沿途", "火土混合" }),
        new("mage_quicksand", 2, "physical_blunt", "agility", "magic", "marked", "willpower",
            4, 5, 1, 2, 60, 0, 10, 5, 0, 0, BattleGroundPresentationStyle.Quicksand,
            "quicksand", "钝击", "敏捷魔法", "标记", new[] { "首次进入", "立即停止", "寒蚀", "浸湿" }),
        new("mage_silence_orb", 3, "psychic", "willpower", "illusion", "marked", "willpower",
            4, 5, 1, 2, 80, 0, 15, 10, 0, 0, BattleGroundPresentationStyle.SilenceOrb,
            "silence_orb", "心灵", "意志幻术", "标记", new[] { "施法类技能", "高阶连锁", "命中 -20%" }),
        new("mage_skybreaker", 5, "lightning", "agility", "magic", "shocked", "constitution",
            6, 7, 2, 3, 100, 1, 20, 15, -2, -1, BattleGroundPresentationStyle.Skybreaker,
            "skybreaker", "闪电", "敏捷魔法", "感电", new[] { "若区域内", "浸湿目标", "全体额外" }),
        new("mage_starfall_gate", 6, "fire", "agility", "magic", "marked", "willpower",
            5, 6, 1, 3, 120, 0, 15, 10, 0, 0, BattleGroundPresentationStyle.StarfallGate,
            "starfall_gate", "火焰", "敏捷魔法", "标记", new[] { "返还", "奥脆" }),
        new("mage_static_field", 3, "lightning", "agility", "magic", "shocked", "constitution",
            4, 5, 1, 2, 60, 0, 20, 15, 0, 0, BattleGroundPresentationStyle.StaticField,
            "static_field", "闪电", "敏捷魔法", "感电", new[] { "形成短时电场", "区域内敌人获得" }),
        new("mage_storm_nexus", 5, "lightning", "agility", "magic", "shocked", "constitution",
            5, 6, 2, 3, 100, 1, 20, 15, 0, 0, BattleGroundPresentationStyle.StormNexus,
            "storm_nexus", "闪电", "敏捷魔法", "感电", new[] { "持续 120", "每 60", "最近的 2" }),
        new("mage_wither_field", 4, "negative_energy", "constitution", "magic", "hex_of_frailty", "willpower",
            4, 5, 2, 3, 80, 0, 15, 10, 0, 0, BattleGroundPresentationStyle.WitherField,
            "wither_field", "负能量", "体质魔法", "虚弱诅咒", new[] { "生命回复", "防御" }),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (SkillSpec spec in Specs)
            {
                SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(spec.Id);
                CheckEffectiveContent(skill, spec);
                CheckStatusSaves(skill, spec);
                CheckPractice(skill);
            }
            CheckIllusionSaveImmunity();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Ten skill normalization regression")); }
    }

    private void CheckEffectiveContent(SkillDefinition skill, SkillSpec spec)
    {
        CombatSkillDefinition combat = skill.CombatProfile;
        _test.Eq(skill.NonCoreMaxLevel, 5, $"{spec.Id} ordinary cap remains five");
        _test.Eq(skill.MaxLevel, 7, $"{spec.Id} promoted cap remains seven");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, $"{spec.Id} promotion budget remains 180");
        _test.Eq(skill.MasteryCurve.Take(5).Sum(), 800, $"{spec.Id} ordinary practice curve totals 800");
        _test.Eq(skill.MasteryCurve.Sum(), 1680, $"{spec.Id} promoted practice curve totals 1680");
        _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord,
            $"{spec.Id} uses one explicit ground coordinate");
        _test.Eq(combat.AreaOriginModeKind, CombatAreaOriginMode.Target,
            $"{spec.Id} radius is centered on the selected coordinate");
        _test.Eq(combat.TargetTeamFilter, new StringName("enemy"), $"{spec.Id} target filter is enemy");
        _test.Eq(combat.MasteryTriggerModeKind, CombatSkillMasteryTriggerMode.DamageDealt,
            $"{spec.Id} practice requires actual damage");
        _test.Eq(combat.MasteryAmountModeKind, CombatSkillMasteryAmountMode.PerTargetRank,
            $"{spec.Id} practice scales by target rank");
        _test.Eq(combat.MasteryBaseAmount, 1, $"{spec.Id} practice base is one");
        _test.Eq(combat.GroundPresentationStyle, spec.PresentationStyle, $"{spec.Id} presentation style");
        _test.Eq(combat.AnimationProfileId, new StringName(spec.AnimationProfileId), $"{spec.Id} animation profile");

        for (int level = 0; level <= 7; level++)
        {
            CombatEffectDefinition[] active = combat.EffectDefinitions
                .Where(effect => effect.IsUnlockedAtSkillLevel(level))
                .ToArray();
            CombatEffectDefinition damage = active.Single(effect => effect.EffectKind == BattleEffectKind.Damage);
            int expectedDice = spec.BaseDice + (level + 1) / 2;
            int expectedRange = level >= 3 ? spec.UpgradedRange : spec.BaseRange;
            int expectedArea = spec.BaseArea + (level == 7 ? 1 : 0);
            int expectedCooldown = level >= 5 ? spec.UpgradedCooldown : spec.BaseCooldown;
            int expectedAttackBonus = level == 7 ? spec.PromotedAttackBonus : spec.BaseAttackBonus;
            CombatSkillResourceCosts costs = combat.GetEffectiveResourceCostValues(level);

            _test.Eq(active.Length, level < 3 ? 1 : 2, $"{spec.Id} L{level} status unlock window");
            _test.Eq(damage.DiceCount, expectedDice, $"{spec.Id} L{level} damage dice");
            _test.Eq(damage.DiceSides, 6, $"{spec.Id} L{level} damage die size");
            _test.Eq(damage.DamageTag, spec.DamageTag, $"{spec.Id} L{level} damage type");
            _test.Eq(damage.SaveAbility, spec.DamageSave, $"{spec.Id} L{level} damage save ability");
            _test.Eq(damage.SaveTag, spec.SaveTag, $"{spec.Id} L{level} damage save tag");
            _test.True(damage.SavePartialOnSuccess, $"{spec.Id} L{level} damage save halves damage");
            _test.True(active.All(effect => effect.EffectTargetTeamFilter == "enemy"),
                $"{spec.Id} L{level} every active effect excludes allies");
            _test.Eq(combat.GetEffectiveAttackResolutionMode(level), CombatSkillAttackResolutionMode.DirectEffect,
                $"{spec.Id} L{level} resolves typed effects without an attack roll");
            _test.Eq(combat.GetEffectiveRangeValue(level), expectedRange, $"{spec.Id} L{level} range");
            _test.Eq(combat.GetEffectiveAreaValue(level), expectedArea, $"{spec.Id} L{level} radius");
            _test.Eq(combat.GetEffectiveAttackRollBonus(level), expectedAttackBonus,
                $"{spec.Id} L{level} preserves the authored inactive attack bonus field");
            _test.Eq(costs.ApCost, spec.ApCost, $"{spec.Id} L{level} AP cost");
            _test.Eq(costs.MpCost, spec.MpCost, $"{spec.Id} L{level} MP cost");
            _test.Eq(costs.AuraCost, spec.AuraCost, $"{spec.Id} L{level} aura cost");
            _test.Eq(costs.CooldownTu, expectedCooldown, $"{spec.Id} L{level} cooldown");

            if (level >= 3)
            {
                CombatEffectDefinition status = active.Single(effect => effect.EffectKind == BattleEffectKind.Status);
                _test.Eq(status.StatusId, spec.StatusId, $"{spec.Id} L{level} status id");
                _test.Eq(status.SaveAbility, spec.StatusSave, $"{spec.Id} L{level} independent status save");
                _test.Eq(status.SaveTag, spec.SaveTag, $"{spec.Id} L{level} status save tag");
                _test.Eq(status.Power, level == 7 ? 3 : 2, $"{spec.Id} L{level} status power");
                _test.Eq(status.DurationTu, level < 5 ? 80 : level < 7 ? 100 : 120,
                    $"{spec.Id} L{level} status duration");
            }

            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(
                skill, level, new Godot.Collections.Dictionary());
            _test.False(text.Contains('{'), $"{spec.Id} L{level} resolves every text placeholder");
            _test.True(text.Contains($"射程{expectedRange}") && text.Contains($"半径{expectedArea}格")
                && text.Contains($"{expectedDice}D6{spec.DamageText}伤害"),
                $"{spec.Id} L{level} text exposes effective range, radius and damage");
            _test.True(text.Contains($"{spec.SaveText}豁免成功减半"),
                $"{spec.Id} L{level} text exposes the damage save");
            _test.True(text.Contains(level < 3 ? "尚未解锁" : spec.StatusText),
                $"{spec.Id} L{level} text exposes the actual status window");
            _test.True(spec.UnsupportedText.All(token => !text.Contains(token) && !skill.Description.Contains(token)),
                $"{spec.Id} L{level} omits unsupported legacy promises");
        }
    }

    private void CheckStatusSaves(SkillDefinition skill, SkillSpec spec)
    {
        foreach (int level in new[] { 3, 5, 7 })
        {
            CombatEffectDefinition status = skill.CombatProfile.EffectDefinitions.Single(effect =>
                effect.IsUnlockedAtSkillLevel(level) && effect.EffectKind == BattleEffectKind.Status);
            BattleUnitState source = Unit($"{spec.Id}_status_source", "player");
            BattleUnitState target = Unit($"{spec.Id}_status_target", "enemy");
            using var resolver = new BattleDamageResolver();
            AttackEffectResolutionResult failed = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
            _test.True(failed.StatusEffectIds.Contains(spec.StatusId), $"{spec.Id} L{level} failed save applies status");
            _test.Eq(target.GetStatusEffect(spec.StatusId).duration, status.DurationTu,
                $"{spec.Id} L{level} runtime receives authored duration");
            target.EraseStatusEffect(spec.StatusId);
            AttackEffectResolutionResult saved = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 20 }));
            _test.False(saved.StatusEffectIds.Contains(spec.StatusId), $"{spec.Id} L{level} successful save blocks status");
        }
    }

    private void CheckIllusionSaveImmunity()
    {
        foreach (string id in new[] { "mage_hallucinatory_field", "mage_silence_orb" })
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(id);
            CombatEffectDefinition status = skill.CombatProfile.EffectDefinitions
                .First(effect => effect.EffectKind == BattleEffectKind.Status);
            BattleUnitState source = Unit($"{id}_illusion_source", "player");
            BattleUnitState target = Unit($"{id}_illusion_immune", "enemy");
            target.AddSaveImmunityTagTyped("illusion");
            using var resolver = new BattleDamageResolver();
            AttackEffectResolutionResult result = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
            _test.False(result.StatusEffectIds.Contains(status.StatusId),
                $"{id} illusion save immunity blocks the independent status");
        }
    }

    private void CheckPractice(SkillDefinition skill)
    {
        using var mastery = new BattleSkillMasteryService();
        BattleUnitState source = Unit("practice_source", "player");
        source.source_member_id = "practice_member";
        BattleUnitState target = Unit("practice_target", "enemy");
        foreach (int rank in new[] { 0, 1, 2 })
        {
            mastery.Clear();
            target.attribute_snapshot.SetValue("fortune_mark_target", rank);
            mastery.RecordTargetResult(source, target, skill,
                new AttackEffectResolutionResult { Applied = true, Damage = 1 });
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), rank + 1,
                $"{skill.SkillId} rank {rank} real damage grants per-target practice");
        }
        mastery.Clear();
        target.attribute_snapshot.SetValue("fortune_mark_target", 0);
        mastery.RecordTargetResult(source, target, skill,
            new AttackEffectResolutionResult { Applied = true, ShieldAbsorbed = 1 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 1,
            $"{skill.SkillId} shield absorption grants practice");
        mastery.Clear();
        mastery.RecordTargetResult(source, target, skill,
            new AttackEffectResolutionResult { Applied = true }, additionalEffectApplied: true);
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0,
            $"{skill.SkillId} status-only result grants no damage practice");
        target.faction_id = "player";
        mastery.RecordTargetResult(source, target, skill,
            new AttackEffectResolutionResult { Applied = true, Damage = 10 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0,
            $"{skill.SkillId} ally damage grants no practice");
    }

    private static BattleUnitState Unit(StringName id, StringName faction)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, Vector2I.Zero, 1, 500);
        unit.attribute_snapshot.SetValue("intelligence", 18);
        unit.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("willpower", 10);
        return unit;
    }
}
