using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class GameRuntimeCharacterInfoBuilder
{
    internal static IReadOnlyList<GameRuntimeCharacterInfoEntry> BuildBaseAttributeEntries(
        AttributeSnapshot snapshot
    )
    {
        var entries = new List<GameRuntimeCharacterInfoEntry>();
        if (snapshot == null)
            return new[] { GameRuntimeCharacterInfoEntry.TextEntry("暂无属性数据。") };
        foreach (StringName id in UnitBaseAttributes.GetBaseAttributeIdsTyped())
        {
            StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(id);
            string value = snapshot.HasValue(id) ? snapshot.GetValue(id).ToString() : "—";
            if (snapshot.HasValue(modifierId))
                value += $"（调整值 {snapshot.GetValue(modifierId):+0;-0;0}）";
            entries.Add(GameRuntimeCharacterInfoEntry.Pair(CharacterAttributeDisplayText.GetLabel(id), value));
        }
        return entries.AsReadOnly();
    }

    internal static IReadOnlyList<GameRuntimeCharacterInfoEntry> BuildCombatAttributeEntries(
        AttributeSnapshot snapshot
    )
    {
        var entries = new List<GameRuntimeCharacterInfoEntry>();
        var seen = new HashSet<StringName>();
        void Append(StringName id)
        {
            if (snapshot == null || !snapshot.HasValue(id) || !seen.Add(id))
                return;
            int value = snapshot.GetValue(id);
            string text = id == AttributeService.ARMOR_MAX_DEX_BONUS && value < 0
                ? "不限" : value.ToString();
            entries.Add(GameRuntimeCharacterInfoEntry.Pair(CharacterAttributeDisplayText.GetLabel(id), text));
        }

        Append(AttributeService.BASE_ATTACK_BONUS);
        Append(AttributeService.ATTACK_BONUS);
        Append(AttributeService.SPELL_PROFICIENCY_BONUS);
        Append(AttributeService.WEAPON_ATTACK_RANGE);
        foreach (StringName id in AttributeService.COMBAT_ATTRIBUTE_IDS)
            Append(id);
        foreach (StringName id in AttributeService.RESOURCE_ATTRIBUTE_IDS)
            Append(id);
        Append(AttributeService.MP_MAX_UNRESERVED);
        Append(AttributeService.RESERVED_MP_MAX);
        if (entries.Count == 0)
            entries.Add(GameRuntimeCharacterInfoEntry.TextEntry("暂无战斗属性数据。"));
        return entries.AsReadOnly();
    }

    internal static IReadOnlyList<GameRuntimeCharacterInfoEntry> BuildCombatAttributeEntries(
        BattleUnitState unit
    )
    {
        var entries = new List<GameRuntimeCharacterInfoEntry>(
            BuildCombatAttributeEntries(unit?.attribute_snapshot)
        );
        if (unit == null)
            return entries.AsReadOnly();
        string weaponSummary = FormatBattleUnitWeaponSummary(unit);
        if (!string.IsNullOrEmpty(weaponSummary))
        {
            if (entries.Count == 1 && entries[0].Text == "暂无战斗属性数据。")
                entries.Clear();
            entries.Add(GameRuntimeCharacterInfoEntry.Pair("武器", weaponSummary));
        }
        return entries.AsReadOnly();
    }

    internal static IReadOnlyList<GameRuntimeCharacterInfoEntry> BuildBattleSaveEntries(
        BattleUnitState unit
    )
    {
        var entries = new List<GameRuntimeCharacterInfoEntry>();
        if (unit?.attribute_snapshot == null)
            return entries.AsReadOnly();
        foreach (
            (UnitBaseAttributeKind kind, string label) in new[]
            {
                (UnitBaseAttributeKind.Strength, "力量豁免"),
                (UnitBaseAttributeKind.Agility, "敏捷豁免"),
                (UnitBaseAttributeKind.Constitution, "体质豁免"),
                (UnitBaseAttributeKind.Perception, "感知豁免"),
                (UnitBaseAttributeKind.Intelligence, "智力豁免"),
                (UnitBaseAttributeKind.Willpower, "意志豁免"),
            }
        )
        {
            StringName abilityId = UnitBaseAttributes.ToStringName(kind);
            StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(abilityId);
            if (
                !unit.attribute_snapshot.HasValue(abilityId)
                && !unit.attribute_snapshot.HasValue(modifierId)
                && unit.GetSaveBonusByAbilityTyped(abilityId, 0) == 0
            )
            {
                continue;
            }
            int saveMod = ComputeBattleUnitAbilitySaveModifier(unit, kind);
            string formatted = saveMod >= 0 ? $"+{saveMod}" : saveMod.ToString();
            entries.Add(GameRuntimeCharacterInfoEntry.Pair(label, formatted));
        }
        return entries.AsReadOnly();
    }

    internal static IReadOnlyList<GameRuntimeCharacterInfoEntry> BuildBattleCharacterResistanceEntries(
        BattleUnitState unit
    )
    {
        var entries = new List<GameRuntimeCharacterInfoEntry>();
        if (unit == null)
            return entries.AsReadOnly();

        var immuneDamage = new List<string>();
        var resistDamage = new List<string>();
        var vulnerableDamage = new List<string>();
        var seenImmune = new HashSet<string>(StringComparer.Ordinal);
        var seenResist = new HashSet<string>(StringComparer.Ordinal);
        var seenVulnerable = new HashSet<string>(StringComparer.Ordinal);

        void CollectDamageTier(StringName tag, StringName tier)
        {
            if (IsEmptyStringName(tag) || IsEmptyStringName(tier))
                return;
            string label = FormatBattleDamageTagLabel(tag);
            if (string.IsNullOrEmpty(label))
                return;
            switch (DamageTagContentRules.ToMitigationTierKind(tier))
            {
                case DamageMitigationTierKind.Immune:
                    if (seenImmune.Add(label))
                        immuneDamage.Add(label);
                    break;
                case DamageMitigationTierKind.Half:
                    if (!seenImmune.Contains(label) && seenResist.Add(label))
                        resistDamage.Add(label);
                    break;
                case DamageMitigationTierKind.Double:
                    if (!seenImmune.Contains(label) && seenVulnerable.Add(label))
                        vulnerableDamage.Add(label);
                    break;
            }
        }

        BattleUnitDamageResistanceReadView resistanceView = unit.GetDamageResistancesReadViewTyped();
        if (resistanceView.OwnerPresent && resistanceView.Resistances.Count > 0)
        {
            var enumerator = resistanceView.Resistances.GetEnumerator();
            while (enumerator.MoveNext())
                CollectDamageTier(enumerator.Current.Key, enumerator.Current.Value);
        }

        var saveImmune = new List<string>();
        var saveAdvantage = new List<string>();
        var saveDisadvantage = new List<string>();
        var seenSaveImmune = new HashSet<string>(StringComparer.Ordinal);
        var seenSaveAdv = new HashSet<string>(StringComparer.Ordinal);
        var seenSaveDisadv = new HashSet<string>(StringComparer.Ordinal);

        void CollectTag(
            StringName tag,
            List<string> destination,
            HashSet<string> seen
        )
        {
            string label = FormatBattleSaveTagLabel(tag);
            if (!string.IsNullOrEmpty(label) && seen.Add(label))
                destination.Add(label);
        }

        BattleUnitSaveModifierReadView saveView = unit.GetSaveModifiersReadViewTyped();
        if (saveView.OwnerPresent)
        {
            foreach (StringName tag in saveView.ImmunityTags)
                CollectTag(tag, saveImmune, seenSaveImmune);
            foreach (StringName tag in saveView.AdvantageTags)
                CollectTag(tag, saveAdvantage, seenSaveAdv);
            foreach (StringName tag in saveView.DisadvantageTags)
                CollectTag(tag, saveDisadvantage, seenSaveDisadv);
        }

        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (status == null || status.IsEmpty())
                continue;
            if (!IsEmptyStringName(status.mitigation_tier))
            {
                if (!IsEmptyStringName(status.damage_tag))
                    CollectDamageTier(status.damage_tag, status.mitigation_tier);
                foreach (StringName tag in status.damage_tags ?? (IList<StringName>)Array.Empty<StringName>())
                    CollectDamageTier(tag, status.mitigation_tier);
            }
            foreach (StringName tag in status.save_immunity_tags ?? (IList<StringName>)Array.Empty<StringName>())
                CollectTag(tag, saveImmune, seenSaveImmune);
            foreach (StringName tag in status.save_advantage_tags ?? (IList<StringName>)Array.Empty<StringName>())
                CollectTag(tag, saveAdvantage, seenSaveAdv);
            foreach (StringName tag in status.save_disadvantage_tags ?? (IList<StringName>)Array.Empty<StringName>())
                CollectTag(tag, saveDisadvantage, seenSaveDisadv);
            if (status.forced_move_immune)
                CollectTag(new StringName("forced_move"), saveImmune, seenSaveImmune);
        }

        if (immuneDamage.Count > 0)
            entries.Add(GameRuntimeCharacterInfoEntry.Pair("伤害免疫", string.Join("、", immuneDamage)));
        if (resistDamage.Count > 0)
            entries.Add(GameRuntimeCharacterInfoEntry.Pair("伤害抗性", string.Join("、", resistDamage)));
        if (vulnerableDamage.Count > 0)
            entries.Add(GameRuntimeCharacterInfoEntry.Pair("伤害弱点", string.Join("、", vulnerableDamage)));
        if (saveImmune.Count > 0)
            entries.Add(GameRuntimeCharacterInfoEntry.Pair("豁免免疫", string.Join("、", saveImmune)));
        if (saveAdvantage.Count > 0)
            entries.Add(GameRuntimeCharacterInfoEntry.Pair("豁免优势", string.Join("、", saveAdvantage)));
        if (saveDisadvantage.Count > 0)
            entries.Add(GameRuntimeCharacterInfoEntry.Pair("豁免劣势", string.Join("、", saveDisadvantage)));

        return entries.AsReadOnly();
    }

    private static bool IsEmptyStringName(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());

    private static (int Current, int Max, int RemainingTu) ReadBattleUnitActiveShield(
        BattleUnitState unit
    )
    {
        if (unit == null)
            return (0, 0, -1);
        BattleUnitShieldSnapshot shield = unit.GetShieldStateTyped();
        if (shield.CurrentHp <= 0 || shield.MaxHp <= 0 || shield.Duration <= 0)
            return (0, 0, -1);
        return (shield.CurrentHp, Math.Max(shield.MaxHp, shield.CurrentHp), shield.Duration);
    }

    private static int ComputeBattleUnitAbilitySaveModifier(
        BattleUnitState unit,
        UnitBaseAttributeKind kind
    )
    {
        if (unit?.attribute_snapshot == null)
            return 0;
        StringName abilityId = UnitBaseAttributes.ToStringName(kind);
        StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(abilityId);
        int baseMod = unit.attribute_snapshot.HasValue(modifierId)
            ? unit.attribute_snapshot.GetValue(modifierId)
            : AttributeSnapshot.CalculateScoreModifier(unit.attribute_snapshot.GetValue(abilityId));
        return baseMod + unit.GetSaveBonusByAbilityTyped(abilityId, 0);
    }

    private static string FormatBattleUnitWeaponSummary(BattleUnitState unit)
    {
        if (unit == null)
            return "";
        BattleWeaponProjectionValues weapon = unit.GetWeaponProjectionReadViewTyped().Values;
        int range = weapon.AttackRange > 0
            ? weapon.AttackRange
            : BattleRangeService.GetWeaponAttackRange(unit);
        BattleWeaponDiceValues dice = weapon.ActiveDice;
        if (range <= 0 && !dice.HasUsableDice)
            return "";
        var parts = new List<string>();
        if (range > 0)
            parts.Add($"射程{range}格");
        if (dice.HasUsableDice)
        {
            string diceText = dice.FlatBonus > 0
                ? $"{dice.DiceCount}d{dice.DiceSides}+{dice.FlatBonus}"
                : dice.FlatBonus < 0
                    ? $"{dice.DiceCount}d{dice.DiceSides}{dice.FlatBonus}"
                    : $"{dice.DiceCount}d{dice.DiceSides}";
            string tagLabel = !IsEmptyStringName(weapon.PhysicalDamageTag)
                ? FormatBattleDamageTagLabel(weapon.PhysicalDamageTag)
                : "";
            parts.Add(string.IsNullOrEmpty(tagLabel) ? diceText : $"{diceText} {tagLabel}");
        }
        return string.Join(" ", parts);
    }

    private static string FormatBattleDamageTagLabel(StringName damageTag)
    {
        if (IsEmptyStringName(damageTag))
            return "";
        return DamageTagContentRules.ToDamageTagKind(damageTag) switch
        {
            DamageTagKind.PhysicalSlash => "挥砍",
            DamageTagKind.PhysicalPierce => "穿刺",
            DamageTagKind.PhysicalBlunt => "钝击",
            DamageTagKind.Fire => "火焰",
            DamageTagKind.Freeze => "寒冷",
            DamageTagKind.Lightning => "闪电",
            DamageTagKind.NegativeEnergy => "负能量",
            DamageTagKind.Force => "力场",
            DamageTagKind.Psychic => "心灵",
            DamageTagKind.Radiant => "光耀",
            DamageTagKind.Thunder => "雷鸣",
            DamageTagKind.Magic => "魔法",
            DamageTagKind.Acid => "强酸",
            DamageTagKind.Poison => "毒素",
            _ => damageTag.ToString().ToLowerInvariant() switch
            {
                "cold" or "frost" or "ice" => "寒冷",
                "necrotic" => "负能量",
                "arcane" => "奥术",
                "slashing" or "slash" => "挥砍",
                "piercing" or "pierce" => "穿刺",
                "bludgeoning" or "blunt" => "钝击",
                "shadow" or "dark" => "暗影",
                "holy" => "神圣",
                "physical" => "物理",
                "non_magical_physical" => "非魔法物理",
                "true" => "真实",
                _ => damageTag.ToString(),
            },
        };
    }

    private static string FormatBattleDamageMitigationTierLabel(StringName tier)
    {
        if (IsEmptyStringName(tier))
            return "";
        return DamageTagContentRules.ToMitigationTierKind(tier) switch
        {
            DamageMitigationTierKind.Immune => "免疫",
            DamageMitigationTierKind.Half => "抗性（减半）",
            DamageMitigationTierKind.Double => "弱点（双倍）",
            _ => tier.ToString().ToLowerInvariant() switch
            {
                "immune" => "免疫",
                "half" or "resist" or "resistance" => "抗性（减半）",
                "double" or "vulnerable" or "weakness" => "弱点（双倍）",
                "quarter" => "强抗性",
                "normal" => "普通",
                _ => tier.ToString(),
            },
        };
    }

    private static string FormatBattleSaveTagLabel(StringName saveTag)
    {
        if (IsEmptyStringName(saveTag))
            return "";
        return BattleSaveContentRules.ToSaveTagKind(saveTag) switch
        {
            BattleSaveTagKind.ForcedMove => "强制位移",
            BattleSaveTagKind.Sleep => "睡眠",
            BattleSaveTagKind.FacingLock => "锁向",
            BattleSaveTagKind.Paralysis => "麻痹",
            BattleSaveTagKind.Charm => "魅惑",
            BattleSaveTagKind.Poison => "毒素",
            BattleSaveTagKind.DragonBreath => "龙息",
            BattleSaveTagKind.Fireball => "火球",
            BattleSaveTagKind.ChainLightning => "连锁闪电",
            BattleSaveTagKind.EquipmentDisjunction => "装备解离",
            BattleSaveTagKind.Magic => "法术",
            BattleSaveTagKind.Illusion => "幻术",
            BattleSaveTagKind.Frightened => "恐惧",
            BattleSaveTagKind.DragonFrightfulPresence => "龙威",
            BattleSaveTagKind.Execute => "即死",
            BattleSaveTagKind.Temporal => "时间",
            BattleSaveTagKind.Petrification => "石化",
            BattleSaveTagKind.Antidote => "解毒",
            BattleSaveTagKind.Strength => "力量",
            BattleSaveTagKind.Agility => "敏捷",
            BattleSaveTagKind.Constitution => "体质",
            BattleSaveTagKind.Perception => "感知",
            BattleSaveTagKind.Intelligence => "智力",
            BattleSaveTagKind.Willpower => "意志",
            _ => saveTag.ToString().ToLowerInvariant() switch
            {
                "fear" or "frightened" => "恐惧",
                "disease" => "疾病",
                "stun" or "stunned" => "眩晕",
                "paralyzed" => "麻痹",
                "mental" => "精神",
                "control" => "控制",
                "death" => "即死",
                "prone" => "倒地",
                "blind" or "blinded" => "致盲",
                "silence" or "silenced" => "沉默",
                "curse" or "cursed" => "诅咒",
                "bleed" or "bleeding" => "流血",
                "burn" or "burning" => "燃烧",
                "frost" or "cold" => "寒冷",
                _ => saveTag.ToString(),
            },
        };
    }

    internal IReadOnlyList<GameRuntimeCharacterInfoEntry> BuildBattleCharacterTraitEntries(
        BattleUnitState unit)
    {
        if (unit == null)
            return Array.Empty<GameRuntimeCharacterInfoEntry>();
        IGameRuntimeCharacterInfoQuery query = _query;
        return CharacterTraitDisplayText.BuildEntries(
            unit.GetEffectiveTraitsReadViewTyped().Instances, unit.GetEquipmentView(),
            query?.GetIdentityCatalog(),
            id => query != null && query.TryGetTraitDefinition(id, out var trait) ? trait : null,
            id => query != null && query.TryGetSkillDefinition(id, out var skill) ? skill : null,
            id => query != null && query.TryGetItemDefinition(id, out var item) ? item : null,
            unit.ProfessionFeatures);
    }
}
