using System;
using System.Collections.Generic;
using Godot;

internal static class BattleHudFormatting
{
    internal static IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions(IBattleHudContext context) =>
        context?.GetSkillDefinitions() ?? new Dictionary<StringName, SkillDefinition>();

    internal static IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions(IBattleHudContext context) =>
        context?.GetItemDefinitions() ?? new Dictionary<StringName, ItemDefinition>();

    internal static PartyMemberState GetPartyMemberState(IBattleHudContext context, StringName memberId) =>
        IsEmpty(memberId) ? null : context?.GetPartyMemberState(memberId);

    internal static bool IsManualUnitActing(BattleState battleState, BattleUnitState activeUnit) =>
        battleState != null
        && activeUnit != null
        && battleState.active_unit_id == activeUnit.unit_id
        && battleState.PhaseKind == BattlePhaseKind.UnitActing
        && IsEmpty(battleState.modal_state)
        && activeUnit.ControlModeKind == BattleUnitControlMode.Manual;

    internal static bool IsLivingUnit(BattleState battleState, StringName unitId)
    {
        if (battleState == null || IsEmpty(unitId))
            return false;
        BattleUnitState unitState = GetUnit(battleState, unitId);
        return unitState != null && unitState.IsAlive();
    }

    internal static int GetSnapshotValue(BattleUnitState unitState, StringName attributeId, int fallback)
    {
        if (unitState?.attribute_snapshot == null)
            return fallback;
        return unitState.attribute_snapshot.GetValue(attributeId);
    }

    internal static float GetRatio(int currentValue, int maxValue) =>
        Mathf.Clamp(currentValue / (float)Mathf.Max(maxValue, 1), 0.0f, 1.0f);

    internal static BattleUnitState GetUnitAtCoord(BattleState battleState, Vector2I coord)
    {
        if (battleState == null)
            return null;
        foreach (BattleUnitState unitState in battleState.Units())
        {
            if (
                unitState != null
                && unitState.IsAlive()
                && unitState.OccupiesCoord(coord)
                && BattleObservationRules.IsKnownToPlayer(battleState, unitState)
            )
                return unitState;
        }
        return null;
    }

    internal static string FormatPhase(StringName phase)
    {
        string phaseText = phase.ToString();
        if (string.IsNullOrEmpty(phaseText))
            return "无";
        return phaseText switch
        {
            "unit_acting" => "单位行动",
            "timeline_running" => "时间推进",
            "choosing_facing" => "选择面向",
            "choosing_bonus_step" => "命中撤步",
            "battle_ended" => "战斗结束",
            _ => "进行中",
        };
    }

    internal static string FormatControlMode(StringName controlMode)
    {
        if (controlMode == new StringName("manual"))
            return "手动";
        if (controlMode == new StringName("ai") || controlMode == new StringName("auto"))
            return "自动";
        return "手动";
    }

    internal static string FormatCoord(Vector2I coord) => $"({coord.X}, {coord.Y})";

    internal static string FormatUnitName(BattleUnitState unitState, string fallbackText)
    {
        if (unitState == null)
            return fallbackText;
        if (!string.IsNullOrEmpty(unitState.display_name))
            return unitState.display_name;
        return unitState.unit_id.ToString();
    }

    internal static string FormatTerrainName(BattleCellState cell) =>
        cell == null ? "无" : BattleTerrainRules.GetDisplayName(cell.base_terrain);

    internal static BattleUnitState GetUnit(BattleState battleState, StringName unitId) =>
        battleState == null || IsEmpty(unitId) ? null : battleState.GetUnit(unitId);

    internal static BattleCellState GetCell(BattleState battleState, Vector2I coord) =>
        battleState?.GetCell(coord);

    internal static SkillDefinition GetSkillDefinition(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        StringName skillId
    )
    {
        if (skillDefinitions == null || IsEmpty(skillId))
            return null;
        return skillDefinitions.TryGetValue(skillId, out SkillDefinition skillDefinition)
            ? skillDefinition
            : null;
    }

    internal static ItemDefinition GetItemDefinition(
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        StringName itemId
    )
    {
        if (itemDefinitions == null || IsEmpty(itemId))
            return null;
        return itemDefinitions.TryGetValue(itemId, out ItemDefinition itemDefinition)
            ? itemDefinition
            : null;
    }

    internal static List<Vector2I> CloneVector2IList(IEnumerable<Vector2I> source)
    {
        var result = new List<Vector2I>();
        if (source != null)
            result.AddRange(source);
        return result;
    }

    internal static List<StringName> CloneStringNameList(IEnumerable<StringName> source)
    {
        var result = new List<StringName>();
        if (source == null)
            return result;
        foreach (StringName id in source)
        {
            if (!IsEmpty(id))
                result.Add(id);
        }
        return result;
    }

    internal static StringName NormalizeStringName(StringName value) =>
        value ?? new StringName("");

    internal static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());

    internal static string FormatResourceName(CombatResourceIdKind kind) =>
        kind switch
        {
            CombatResourceIdKind.Hp => "生命",
            CombatResourceIdKind.Mp => "MP",
            CombatResourceIdKind.Stamina => "体力",
            CombatResourceIdKind.Aura => "斗气",
            _ => "",
        };

    internal static string FormatResourceName(StringName resourceId)
    {
        if (IsEmpty(resourceId))
            return "";
        if (resourceId == new StringName("ap"))
            return "AP";
        CombatResourceIdKind kind = CombatResourceIds.ToResourceKind(resourceId);
        return kind != CombatResourceIdKind.Unknown
            ? FormatResourceName(kind)
            : resourceId.ToString();
    }

    internal static List<string> FormatSkillCostParts(CombatSkillResourceCosts costs)
    {
        var parts = new List<string>(4);
        if (costs.ApCost > 0)
            parts.Add($"{costs.ApCost} AP");
        if (costs.MpCost > 0)
            parts.Add($"{costs.MpCost} MP");
        if (costs.StaminaCost > 0)
            parts.Add($"{costs.StaminaCost} 体力");
        if (costs.AuraCost > 0)
            parts.Add($"{costs.AuraCost} 斗气");
        return parts;
    }

    internal static string FormatSkillTooltipCosts(CombatSkillResourceCosts costs)
    {
        List<string> parts = FormatSkillCostParts(costs);
        if (parts.Count > 2)
        {
            return string.Join(" · ", parts.GetRange(0, 2))
                + "\n"
                + string.Join(" · ", parts.GetRange(2, parts.Count - 2));
        }
        return parts.Count > 0 ? string.Join(" · ", parts) : "无消耗";
    }

    internal static string FormatCompactSkillCost(
        CombatSkillResourceCosts costs,
        BattleEquipmentResourceActionView battleResource = null
    )
    {
        var parts = new List<string>(4);
        if (costs.ApCost > 0)
            parts.Add($"{costs.ApCost}AP");
        if (costs.MpCost > 0)
            parts.Add($"{costs.MpCost}MP");
        if (costs.StaminaCost > 0)
            parts.Add($"{costs.StaminaCost}体");
        if (costs.AuraCost > 0)
            parts.Add($"{costs.AuraCost}斗");
        if (battleResource != null && battleResource.EffectiveCost > 0)
        {
            string label = string.IsNullOrWhiteSpace(battleResource.Profile?.DisplayName)
                ? "源"
                : battleResource.Profile.DisplayName.Trim();
            string compactLabel = label.Length > 1 ? label.Substring(0, 1) : label;
            parts.Add($"{battleResource.EffectiveCost}{compactLabel}");
        }
        return parts.Count > 0 ? string.Join(" ", parts) : "免费";
    }

    internal static string FormatDamageTag(StringName damageTag)
    {
        if (IsEmpty(damageTag))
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

    internal static string FormatDamageMitigationTier(StringName tier)
    {
        if (IsEmpty(tier))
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

    internal static string FormatSaveAbility(StringName saveAbility)
    {
        if (IsEmpty(saveAbility))
            return "";
        return BattleSaveContentRules.ToSaveAbilityKind(saveAbility) switch
        {
            BattleSaveAbilityKind.Strength => "力量",
            BattleSaveAbilityKind.Agility => "敏捷",
            BattleSaveAbilityKind.Constitution => "体质",
            BattleSaveAbilityKind.Perception => "感知",
            BattleSaveAbilityKind.Intelligence => "智力",
            BattleSaveAbilityKind.Willpower => "意志",
            _ => saveAbility.ToString().ToLowerInvariant() switch
            {
                "str" or "strength" => "力量",
                "agi" or "dex" or "agility" or "dexterity" => "敏捷",
                "con" or "constitution" => "体质",
                "per" or "perception" => "感知",
                "int" or "intelligence" => "智力",
                "wil" or "wis" or "willpower" or "wisdom" => "意志",
                "cha" or "charisma" => "魅力",
                _ => saveAbility.ToString(),
            },
        };
    }

    internal static string FormatSaveTag(StringName saveTag)
    {
        if (IsEmpty(saveTag))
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

    internal static string FormatAreaPattern(StringName areaPattern, int areaValue)
    {
        BattleAreaPattern pattern = BattleTypedNames.ToAreaPattern(areaPattern);
        return pattern switch
        {
            BattleAreaPattern.Single => "单体",
            BattleAreaPattern.Self => "自身",
            BattleAreaPattern.Diamond => areaValue > 0 ? $"菱形半径 {areaValue} 格" : "菱形范围",
            BattleAreaPattern.Square => areaValue > 0 ? $"方形半径 {areaValue} 格" : "方形范围",
            BattleAreaPattern.Radius => areaValue > 0 ? $"半径 {areaValue} 格" : "圆形范围",
            BattleAreaPattern.Cross => areaValue > 0 ? $"十字 {areaValue} 格" : "十字范围",
            BattleAreaPattern.Line => areaValue > 0 ? $"直线 {areaValue} 格" : "直线",
            BattleAreaPattern.Cone => areaValue > 0 ? $"锥形 {areaValue} 格" : "锥形",
            BattleAreaPattern.NarrowCone => areaValue > 0 ? $"窄锥 {areaValue} 格" : "窄锥",
            BattleAreaPattern.FrontArc => areaValue > 0 ? $"前方扇形 {areaValue} 格" : "前方扇形",
            _ => "",
        };
    }

    internal static string FormatTargetFilter(BattleTargetFilter filter) =>
        filter switch
        {
            BattleTargetFilter.Self => "自身",
            BattleTargetFilter.Ally => "友方",
            BattleTargetFilter.Enemy => "敌方",
            BattleTargetFilter.Any => "任意单位",
            _ => "",
        };

    internal static string FormatForcedMoveMode(BattleForcedMoveMode mode) =>
        mode switch
        {
            BattleForcedMoveMode.Jump => "跳跃",
            BattleForcedMoveMode.Blink => "瞬移",
            BattleForcedMoveMode.WindPush => "击退",
            BattleForcedMoveMode.Knockback => "击退",
            BattleForcedMoveMode.Evasive => "后撤",
            BattleForcedMoveMode.Retreat => "后撤",
            BattleForcedMoveMode.Reposition => "换位",
            BattleForcedMoveMode.GrappleAscent => "抓取腾跃",
            BattleForcedMoveMode.AirbornePull => "拉近",
            BattleForcedMoveMode.PullTowardSource => "拉向自身",
            BattleForcedMoveMode.PullTowardCoord => "拉向目标格",
            _ => "位移",
        };

    internal static string FormatWeaponFamily(StringName family)
    {
        if (IsEmpty(family))
            return "";
        return family.ToString().ToLowerInvariant() switch
        {
            "sword" => "剑",
            "greatsword" => "巨剑",
            "longsword" => "长剑",
            "shortsword" => "短剑",
            "rapier" => "细剑",
            "katana" => "太刀",
            "axe" => "斧",
            "spear" => "枪",
            "halberd" => "戟",
            "glaive" => "长刀",
            "polearm" => "长柄武器",
            "mace" => "锤",
            "hammer" => "战锤",
            "dagger" => "匕首",
            "bow" => "弓",
            "crossbow" => "弩",
            "staff" => "法杖",
            "wand" => "魔杖",
            "shield" => "盾牌",
            "thrown" => "投掷武器",
            "flail" => "连枷",
            "whip" => "鞭",
            "fist" => "拳套",
            "unarmed" => "徒手",
            _ => family.ToString(),
        };
    }

    internal static string FormatStatusDisplayName(
        StringName statusId,
        string explicitDisplayName = ""
    )
    {
        if (!string.IsNullOrWhiteSpace(explicitDisplayName))
            return explicitDisplayName.Trim();
        if (IsEmpty(statusId))
            return "";
        string label = BattleStatusSemanticTable.GetDisplayLabel(statusId);
        if (!string.IsNullOrWhiteSpace(label) && label != statusId.ToString())
            return label;
        return statusId.ToString() switch
        {
            "prone" => "倒地",
            "armor_break" => "破甲",
            "tendon_cut" => "断筋",
            "pinned" => "钉刺",
            "taunted" => "嘲讽",
            "guarding" => "格挡",
            "attack_up" => "攻击提升",
            "attack_roll_bonus_up" => "命中提升",
            "damage_reduction_up" => "减伤提升",
            "dodge_bonus_up" => "闪避提升",
            "time_stasis" => "时间静滞",
            "time_slow" => "时间迟缓",
            "time_reverberation" => "时间回响",
            _ => label,
        };
    }
}
