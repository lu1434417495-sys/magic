#nullable enable
using System;
using Godot;

internal static class BattlePracticeAffixRules
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName TagSpell = "spell";

    internal static readonly StringName AuraActivationSkillId = "aura_activation";

    internal const int WaterlineHighPercent = 50;
    internal const int WaterlineLowPercent = 25;
    internal const int ManaSafetyFloorPercent = 15;
    internal const int StaminaSafetyFloorPercent = 25;

    internal const int AuraUpkeepIntervalTu = 100;
    internal const int ManualCloseCooldownTu = 100;
    internal const int BrokenAuraCooldownTu = 150;
    internal const int SwiftOpenRecoveryReductionTu = 20;

    internal static bool IsAuraActivationSkill(SkillDefinition? skill) =>
        skill?.RuntimeBehaviorKind == SkillRuntimeBehaviorKind.PracticeAuraActivation;

    /// <summary>开启斗气激发成本：常规 1 AP（顺发引气首开 0 AP）+ max(8, round(8% AuraMax)) 斗气；主动关闭 0 AP 0 斗气。</summary>
    internal static CombatSkillResourceCosts ResolveAuraActivationCosts(BattleUnitReadView unit)
    {
        if (!unit.IsValid) return CombatSkillResourceCosts.Zero;
        BattleUnitPracticeReadView practice = unit.Practice;
        if (practice.Values.AuraActive)
        {
            // 已处于激发态：再次施放为主动关闭收功（0 AP，0 斗气，进入 100 TU 调息冷却）
            return new CombatSkillResourceCosts(0, 0, 0, 0, ManualCloseCooldownTu);
        }

        int auraMax = Math.Max(unit.GetAttributeValue(AttributeService.ToStringName(AttributeIdKind.AuraMax)), 0);
        int openAura = Math.Max(8, (int)(((long)auraMax * 8 + 50) / 100));
        bool freeFirstOpen = !practice.Values.AuraOpenedOnce && practice.HasAffix(PracticeAffixKind.SwiftOpen);
        int apCost = freeFirstOpen ? 0 : 1;
        return new CombatSkillResourceCosts(apCost, 0, 0, openAura, 0);
    }

    internal static int GetAuraActivationCooldown(BattleUnitReadView unit, int currentTu) =>
        Math.Max(0, unit.Practice.Values.AuraCooldownUntilTu - Math.Max(0, currentTu));

    internal static int GetAuraMax(BattleUnitReadView unit) =>
        Math.Max(0, unit.GetAttributeValue(AttributeService.ToStringName(AttributeIdKind.AuraMax)));

    internal static int ResolveBaseAuraUpkeepCost(BattleUnitState unit)
    {
        int auraMax = GetAuraMax(unit);
        return Math.Max(5, (int)(((long)auraMax * 5 + 50) / 100));
    }

    /// <summary>
    /// 计算修炼词条对既有法术/武技资源消耗的修正（空明背水、寂灭归墟、炼精续脉、吐纳生灵、阴阳流转）。
    /// </summary>
    internal static CombatSkillResourceCosts ApplyPracticeCostModifiers(
        BattleUnitReadView unit,
        SkillDefinition skill,
        CombatSkillResourceCosts baseCosts
    )
    {
        if (!unit.IsValid || skill?.CombatProfile == null || IsAuraActivationSkill(skill))
            return baseCosts;

        BattleUnitPracticeReadView practice = unit.Practice;
        if (!practice.OwnerPresent)
            return baseCosts;

        int mp = baseCosts.MpCost;
        int stamina = baseCosts.StaminaCost;
        int aura = baseCosts.AuraCost;
        bool voidCataclysm = practice.HasAffix(PracticeAffixKind.VoidCataclysm);

        // 法术耗蓝修正（寂灭归墟禁用一切小法术减费节流）
        if (mp > 0 && !voidCataclysm)
        {
            // af_void_desperation: 低水位 (<=25%) 非终极法术降耗 40%
            if (practice.Values.ManaLowDesperation
                && practice.HasAffix(PracticeAffixKind.VoidDesperation)
                && skill.PracticeTierKind != SkillPracticeTierKind.Ultimate)
            {
                mp = Math.Max(1, (mp * 60 + 50) / 100);
            }
        }

        // 武技体力与斗气修正
        if (stamina > 0 && practice.HasAffix(PracticeAffixKind.StaminaSustain))
            stamina = Math.Max(0, (stamina * 90 + 50) / 100); // 炼精续脉常驻体力损耗 -10%

        if (practice.Values.DualFountainNextMartialDiscount && IsMartial(skill))
        {
            if (stamina > 0) stamina = Math.Max(0, stamina - Math.Min(15, (stamina * 20 + 50) / 100));
            if (aura > 0) aura = Math.Max(0, aura - Math.Min(15, (aura * 20 + 50) / 100));
        }

        if (stamina > 0 && practice.Values.HarmonySpellEdgeReady && IsMartial(skill))
            stamina = Math.Max(0, (stamina * 80 + 50) / 100); // 心气相通三重【法相锋芒】体力 -20%

        return baseCosts with { MpCost = mp, StaminaCost = stamina, AuraCost = aura };
    }

    /// <summary>计算静默蓄咏、刹那万象与阴阳流转对施法读条 TU 和行动恢复 TU 的压缩比例。</summary>
    internal static (int CastingTu, int RecoveryTu) ApplyTimelineTempoModifiers(
        BattleUnitReadView unit,
        SkillDefinition skill,
        int baseCastingTu,
        int baseRecoveryTu
    )
    {
        BattleUnitPracticeReadView p = unit.Practice;
        if (!p.OwnerPresent || skill == null) return (baseCastingTu, baseRecoveryTu);

        int casting = baseCastingTu;
        int recovery = baseRecoveryTu;
        bool isSpell = IsSpell(skill);
        bool isMartial = IsMartial(skill);

        // af_silent_chant: 本轮未移动原地施法，前摇 -35%，恢复 -15%
        if (isSpell && !p.Values.MovedThisTurn && p.HasAffix(PracticeAffixKind.SilentChant))
        {
            casting = Math.Max(0, casting * 65 / 100);
            recovery = Math.Max(0, recovery * 85 / 100);
        }

        // af_spellblade_weave: 魔武交替施放第二式前摇与恢复 -25%
        if (p.HasAffix(PracticeAffixKind.SpellbladeWeave))
        {
            bool alternating = (isSpell && p.Values.LastCommittedTrack == CombatResourceKind.Aura)
                || (isMartial && p.Values.LastCommittedTrack == CombatResourceKind.Mp);
            if (alternating)
            {
                casting = Math.Max(0, casting * 75 / 100);
                recovery = Math.Max(0, recovery * 75 / 100);
            }
        }

        // 心气相通第三重【武意灵韵】：武技命中后下一记法术恢复 TU -15%
        if (isSpell && p.Values.HarmonyMartialSpiritReady)
            recovery = Math.Max(0, recovery * 85 / 100);

        return (casting, recovery);
    }

    /// <summary>同步单位当前可用 MP 水位（严格基于扣除 RESERVED_MP_MAX 后的有效 MP_MAX）。</summary>
    internal static void RefreshManaWaterline(BattleUnitState unit)
    {
        int effectiveMpMax = Math.Max(unit.attribute_snapshot?.GetValue(AttributeService.ToStringName(AttributeIdKind.MpMax)) ?? 0, 0);
        int currentMp = Math.Max(unit.GetCurrentMp(), 0);
        ref BattlePracticeMutableValues v = ref unit.PracticeState.Values;
        if (effectiveMpMax <= 0)
        {
            v.ManaAboveWaterline = false;
            v.ManaLowDesperation = false;
            return;
        }
        v.ManaAboveWaterline = (long)currentMp * 100 >= (long)effectiveMpMax * WaterlineHighPercent;
        v.ManaLowDesperation = (long)currentMp * 100 <= (long)effectiveMpMax * WaterlineLowPercent;
    }

    internal static string AuraActivationTargetBlock(
        BattleUnitReadView unit,
        BattleCommand command
    )
    {
        if (!unit.IsValid || !unit.IsAlive || command == null)
            return "技能或目标无效。";
        if (BattleStatusSemanticTable.IsHardControlled(unit))
            return "硬控期间无法切换斗气激发。";
        if (command.skill_variant_id is not null && !command.skill_variant_id.IsEmpty)
            return "斗气激发没有可选施放方式。";
        if (command.target_unit_id is not null && !command.target_unit_id.IsEmpty && command.target_unit_id != unit.UnitId)
            return "斗气激发只能以自身为目标。";
        foreach (StringName targetId in command.target_unit_ids)
        {
            if (targetId != unit.UnitId)
                return "斗气激发只能以自身为目标。";
        }
        return "";
    }

    internal static void ToggleAura(BattleUnitState unit, int nowTu)
    {
        ref BattlePracticeMutableValues values = ref unit.PracticeState.Values;
        if (values.AuraActive)
        {
            CloseAura(unit);
            values.AuraCooldownUntilTu = SaturatingAdd(nowTu, ManualCloseCooldownTu);
            return;
        }

        if (!values.AuraOpenedOnce && unit.PracticeState.HasAffix(PracticeAffixKind.SwiftOpen))
            AdvanceActionProgress(unit, SwiftOpenRecoveryReductionTu);
        values.AuraActive = true;
        values.AuraOpenedOnce = true;
        values.NextAuraUpkeepAtTu = SaturatingAdd(nowTu, AuraUpkeepIntervalTu);
    }

    internal static void CloseAura(BattleUnitState unit)
    {
        ref BattlePracticeMutableValues values = ref unit.PracticeState.Values;
        values.AuraActive = false;
        values.AuraSuppressedByControl = false;
        values.AuraSuppressedAtTu = 0;
        values.NextAuraUpkeepAtTu = 0;
        values.AuraUpkeepCredit = 0;
        values.FurnaceHeatStacks = 0;
    }

    private static void AdvanceActionProgress(BattleUnitState unit, int tu) =>
        unit.SetActionProgressTyped(SaturatingAdd(unit.GetActionProgressTyped(), tu));

    internal static void OnSkillResourcesPaid(
        BattleUnitState unit,
        SkillDefinition skill,
        CombatSkillResourceCosts paid
    )
    {
        if (!unit.PracticeState.IsInitialized)
            return;
        ref BattlePracticeMutableValues values = ref unit.PracticeState.Values;
        values.RealAuraSpent = SaturatingAdd(values.RealAuraSpent, paid.AuraCost);
        if (IsAuraActivationSkill(skill))
            return;

        bool isSpell = IsSpell(skill);
        bool isMartial = IsMartial(skill);
        int recoveryTu = Math.Max(unit.GetActionThresholdTyped() - unit.GetActionProgressTyped(), 0);
        int recoveryAfterPractice = ApplyTimelineTempoModifiers(unit, skill, 0, recoveryTu).RecoveryTu;
        AdvanceActionProgress(unit, recoveryTu - recoveryAfterPractice);
        RefreshManaWaterline(unit);
        if (isSpell && paid.MpCost > 0)
        {
            if (unit.PracticeState.HasAffix(PracticeAffixKind.DualFountain))
                values.DualFountainNextMartialDiscount = true;
            if (unit.PracticeState.Header.HarmonyResonanceTier >= 3)
            {
                values.HarmonyMartialSpiritReady = false;
                values.HarmonySpellEdgeReady = true;
            }
            if (unit.PracticeState.Header.PrimalAspect == PrimalAspectKind.AdamantBastion
                && values.ManaAboveWaterline && values.StaggeredDamagePool > 0)
            {
                values.StaggeredDamagePool -= Math.Max(1, values.StaggeredDamagePool / 4);
            }
            ObserveDecreeSpell(unit, skill);
            values.LastCommittedTrack = CombatResourceKind.Mp;
        }
        else if (isMartial)
        {
            values.DualFountainNextMartialDiscount = false;
            values.HarmonySpellEdgeReady = false;
            if (paid.AuraCost > 0 && unit.PracticeState.HasAffix(PracticeAffixKind.DualFountain)
                && !unit.PracticeState.HasAffix(PracticeAffixKind.VoidCataclysm))
            {
                int restore = Math.Min(15, Math.Max(1, paid.AuraCost / 4));
                int max = ((BattleUnitReadView)unit).GetAttributeValue(AttributeService.ToStringName(AttributeIdKind.MpMax));
                unit.SetCurrentMp(Math.Min(max, SaturatingAdd(unit.GetCurrentMp(), restore)));
                RefreshManaWaterline(unit);
            }
            values.LastCommittedTrack = CombatResourceKind.Aura;
        }
    }

    internal static bool IsSpell(SkillDefinition skill) =>
        skill != null && (skill.HasTag(TagSpell) || (skill.CombatProfile?.MpCost ?? 0) > 0);

    internal static bool IsMartial(SkillDefinition skill) =>
        skill != null && !IsSpell(skill) && !IsAuraActivationSkill(skill)
        && ((skill.CombatProfile?.AuraCost ?? 0) > 0 || (skill.CombatProfile?.StaminaCost ?? 0) > 0);

    private static void ObserveDecreeSpell(BattleUnitState unit, SkillDefinition skill)
    {
        if (!unit.PracticeState.HasAffix(PracticeAffixKind.DecreeLock))
            return;
        ref BattlePracticeMutableValues values = ref unit.PracticeState.Values;
        if (values.DecreeReady)
        {
            values.DecreeReady = false;
            values.DecreeSpellTagMask = 0;
            return;
        }
        foreach (CombatEffectDefinition effect in skill.CombatProfile.EffectDefinitions)
        {
            DamageTagKind tag = DamageTagContentRules.ToDamageTagKind(effect.DamageTag ?? EmptyStringName);
            if (tag == DamageTagKind.Unknown)
                continue;
            values.DecreeSpellTagMask |= 1U << (int)tag;
            break;
        }
        values.DecreeReady = System.Numerics.BitOperations.PopCount(values.DecreeSpellTagMask) >= 3;
    }

    internal static int SaturatingAdd(int a, int b) =>
        b > 0 && a > int.MaxValue - b ? int.MaxValue : a + b;
}
