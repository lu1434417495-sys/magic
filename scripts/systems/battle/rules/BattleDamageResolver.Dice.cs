using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

// BattleDamageResolver 的 partial：伤害/加成/武器骰池的掷骰与骰面事件聚合。按阶段拆出，不改逻辑。
public partial class BattleDamageResolver
{






    private DicePoolRollResult RollDicePool(
        int diceCount,
        int diceSides,
        int diceBonus,
        string fieldPrefix,
        StringName rollMode = default
    )
    {
        if (string.IsNullOrEmpty(fieldPrefix))
        {
            return DicePoolRollResult.Empty;
        }
        DicePoolRollResult rollResult = RollDicePoolValues(
            diceCount,
            diceSides,
            diceBonus,
            rollMode
        );
        if (!rollResult.HasDice)
        {
            return DicePoolRollResult.Empty;
        }
        return rollResult;
    }

    private DicePoolRollResult RollDicePoolValues(
        int diceCount,
        int diceSides,
        int diceBonus,
        StringName rollMode = default
    )
    {
        if (diceCount <= 0 || diceSides <= 0)
        {
            return DicePoolRollResult.Empty;
        }
        StringName resolvedRollMode = IsEmpty(rollMode) ? DamagePreviewRollModeRandom : rollMode;
        var rolls = new List<int>();
        int diceTotal = BuildDicePoolTotal(diceCount, diceSides, resolvedRollMode);
        if (resolvedRollMode == DamagePreviewRollModeRandom)
        {
            diceTotal = 0;
            for (int i = 0; i < diceCount; i++)
            {
                int roll = RollDamageDieVirtual(diceSides);
                rolls.Add(roll);
                diceTotal += roll;
            }
        }
        else
        {
            rolls = BuildPreviewDiceRolls(diceCount, diceSides, diceTotal);
        }
        int maxTotal = diceCount * diceSides;
        return new DicePoolRollResult(
            diceCount,
            diceSides,
            rolls.ToArray(),
            diceTotal,
            diceBonus,
            maxTotal,
            diceTotal == maxTotal
        );
    }

    private IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> RollEquipmentAbilityBonusDamageDiceByTag(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageResolutionContext damageContext,
        StringName fallbackDamageTag,
        bool resultIncludesWeaponDamage,
        StringName rollMode = default
    )
    {
        if (
            _equipment_ability_damage_query == null
            || sourceUnit == null
            || targetUnit == null
            || damageContext?.AttackSuccess != true
        )
        {
            return Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>();
        }

        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults =
            _equipment_ability_damage_query.CollectBonusDamageDiceOnHit(
                new BattleEquipmentAbilityBonusDamageDiceContext
                {
                    AttackAction = damageContext.AttackAction,
                    SourceUnit = sourceUnit,
                    TargetUnit = targetUnit,
                    BattleState = damageContext?.BattleState,
                    AttackSucceeded = true,
                    CriticalHit = damageContext.CriticalHit,
                    IncludesWeaponDamage = resultIncludesWeaponDamage,
                }
            );
        return AggregateEquipmentAbilityBonusDiceResults(
            diceResults,
            fallbackDamageTag,
            rollMode, HasSequentialEquipmentSource(sourceUnit) || diceResults is List<BattleEquipmentAbilityBonusDamageDiceResult> ambushResults && ambushResults.Exists(d => d.AmbushCandidate != null)
        );
    }

    // §8.4 per-main-direct-effect 加骰：canonical resolver 每次准备结算一个主 Damage
    // effect 时调用一次。origin 必须是显式标注的 main_direct_effect；HasAttackCheck &&
    // !AttackSucceeded 不触发；豁免型主直接伤害（无攻击检定）仍触发；fixed repeat、
    // repeat-until-fail、random chain 每段重新进入 resolver 自然逐段查询，不按
    // cast/event batch/skill id/SourceEffectOrdinal/目标去重。extra_damage_segments、
    // equipment bonus 与 conditional bonus weapon damage 走各自独立 outcome，不进入本方法。
    private IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> RollEquipmentAbilityDirectEffectBonusDamageDiceByTag(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext,
        StringName primaryDamageTag,
        bool resultIncludesWeaponDamage,
        int sourceEffectOrdinal,
        StringName rollMode = default
    )
    {
        IBattleEquipmentDamageQuery equipmentAbilityDamageQuery =
            _equipment_ability_damage_query;
        if (
            equipmentAbilityDamageQuery == null
            || sourceUnit == null
            || targetUnit == null
            || damageContext == null
            || (
                damageContext.DamageOriginKind
                    != BattleDamageOriginKind.MainDirectEffect
                && damageContext.DamageOriginKind
                    != BattleDamageOriginKind.EquipmentTriggeredSkill
            )
            || (damageContext.HasAttackCheck && !damageContext.AttackSuccess)
        )
        {
            return Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>();
        }

        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults =
            equipmentAbilityDamageQuery.CollectBonusDamageDiceForEffect(
                new BattleEquipmentAbilityDirectDamageContext
                {
                    HuntPlan = damageContext.SourceFacts.HuntPlan,
                    DamageCommandState = damageContext.DamageCommandState,
                    IsPreview = damageContext.IsPreview,
                    SourceUnit = sourceUnit,
                    TargetUnit = targetUnit,
                    BattleState = damageContext.BattleState,
                    SkillId = damageContext.SkillId,
                    SaveTag = effectDefinition?.SaveTag ?? new StringName(""),
                    EffectCategories = ResolveEquipmentQueryEffectCategories(
                        damageContext,
                        effectDefinition
                    ),
                    PrimaryDamageTag = primaryDamageTag,
                    DamageOriginKind = damageContext.DamageOriginKind,
                    SourceEffectOrdinal = sourceEffectOrdinal,
                    IsMainDirectEffect = true,
                    IncludesWeaponDamage = resultIncludesWeaponDamage,
                    HasAttackCheck = damageContext.HasAttackCheck,
                    AttackSucceeded = damageContext.AttackSuccess,
                    CriticalHit = damageContext.CriticalHit,
                    AttackAction = damageContext.AttackAction,
                    DeliveryKind = damageContext.AttackAction?.DeliveryKind
                        ?? BattleAttackDeliveryKind.Unknown,
                    ChargeOpportunitySourceKey =
                        damageContext.AttackAction?.GetChargeOpportunitySourceKey(
                            targetUnit.unit_id
                        ) ?? "",
                }
            );
        // Reserve on the first qualifying hit, including fully mitigated damage.
        var reservedAmbushResults = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
        foreach (var dice in diceResults)
        {
            if (dice.AmbushCandidate == null || damageContext.AttackAction?.RootDamageState.GetAmbushPlan(sourceUnit.unit_id)?.TryReserve(
                sourceUnit, targetUnit.unit_id, damageContext.AttackAction.ActionId.Value, sourceEffectOrdinal, dice.AmbushCandidate) == true)
                reservedAmbushResults.Add(dice);
        }
        diceResults = reservedAmbushResults;
        diceResults = ReserveCommandTargetBonusBundles(
            diceResults,
            targetUnit,
            damageContext.DamageCommandState
        );
        BattleEquipmentHuntRules.ReserveHuntDamage(sourceUnit, targetUnit, damageContext.AttackAction, diceResults);
        return AggregateEquipmentAbilityBonusDiceResults(
            diceResults,
            primaryDamageTag,
            rollMode, HasSequentialEquipmentSource(sourceUnit) || diceResults is List<BattleEquipmentAbilityBonusDamageDiceResult> ambushResults && ambushResults.Exists(d => d.AmbushCandidate != null)
        );
    }

    private static IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult>
        ReserveCommandTargetBonusBundles(
            IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults,
            BattleUnitState targetUnit,
            BattleRootDamageCommandState commandState
        )
    {
        if (diceResults == null || diceResults.Count == 0)
            return Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>();
        var result = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
        var acceptedGroups = new HashSet<StringName>();
        var rejectedGroups = new HashSet<StringName>();
        foreach (BattleEquipmentAbilityBonusDamageDiceResult dice in diceResults)
        {
            if (dice == null || !dice.OncePerCommandTarget)
            {
                if (dice != null)
                    result.Add(dice);
                continue;
            }
            StringName group = ProgressionDataUtils.to_string_name(dice.ReplacementGroupId);
            if (group == "" || rejectedGroups.Contains(group))
                continue;
            if (!acceptedGroups.Contains(group))
            {
                if (commandState == null || !commandState.TryReserve(targetUnit?.unit_id ?? "", group))
                {
                    rejectedGroups.Add(group);
                    continue;
                }
                acceptedGroups.Add(group);
            }
            result.Add(dice);
        }
        return result.Count == 0
            ? Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>()
            : result;
    }

    private IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> AggregateEquipmentAbilityBonusDiceResults(
        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> diceResults,
        StringName fallbackDamageTag,
        StringName rollMode = default,
        bool preserveSources = false
    )
    {
        var aggregateByTag = new List<EquipmentAbilityTaggedBonusDamageRoll>();
        foreach (BattleEquipmentAbilityBonusDamageDiceResult dice in diceResults)
        {
            if (
                dice == null
                || ((dice.DiceCount <= 0 || dice.DiceSides <= 0) && dice.FlatBonus <= 0)
            )
                continue;
            StringName damageTag = ResolveEquipmentAbilityBonusDamageTag(
                dice,
                fallbackDamageTag
            );
            if (damageTag == "")
                continue;
            DicePoolRollResult roll =
                dice.DiceCount > 0 && dice.DiceSides > 0
                    ? RollDicePool(
                        dice.DiceCount,
                        dice.DiceSides,
                        dice.FlatBonus,
                        "equipment_ability_bonus_damage_dice",
                        rollMode
                    )
                    : new DicePoolRollResult(
                        0,
                        0,
                        Array.Empty<int>(),
                        0,
                        dice.FlatBonus,
                        dice.FlatBonus,
                        true
                    );
            AddEquipmentAbilityBonusDamageRoll(
                aggregateByTag,
                damageTag,
                roll,
                dice.Subtract,
                dice.MitigationBypassDamageTags,
                dice.MitigationBypassTiers,
                preserveSources ? dice.SourceKey : "",
                dice.DamageSourceGroup
            );
        }
        return aggregateByTag.Count == 0
            ? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>()
            : aggregateByTag;
    }

    private static void AddEquipmentAbilityBonusDamageRoll(
        List<EquipmentAbilityTaggedBonusDamageRoll> result,
        StringName damageTag,
        DicePoolRollResult roll,
        bool subtract,
        IReadOnlyList<StringName> mitigationBypassDamageTags = null,
        IReadOnlyList<StringName> mitigationBypassTiers = null,
        string sourceKey = "",
        StringName damageSourceGroup = default
    )
    {
        if (result == null || damageTag == "" || (!roll.HasDice && roll.Bonus <= 0))
            return;
        for (int index = 0; index < result.Count; index++)
        {
            EquipmentAbilityTaggedBonusDamageRoll existing = result[index];
            if (existing.DamageTag != damageTag || existing.Subtract != subtract || existing.SourceKey != sourceKey
                || existing.DamageSourceGroup != damageSourceGroup)
                continue;
            result[index] = new EquipmentAbilityTaggedBonusDamageRoll(
                damageTag,
                CombineDicePoolRolls(existing.Roll, roll),
                subtract,
                MergeStringNameLists(
                    existing.MitigationBypassDamageTags,
                    mitigationBypassDamageTags
                ),
                MergeStringNameLists(existing.MitigationBypassTiers, mitigationBypassTiers), sourceKey, damageSourceGroup
            );
            return;
        }
        result.Add(
            new EquipmentAbilityTaggedBonusDamageRoll(
                damageTag,
                roll,
                subtract,
                CopyStringNameList(mitigationBypassDamageTags),
                CopyStringNameList(mitigationBypassTiers), sourceKey, damageSourceGroup
            )
        );
    }

    private static IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> MergeEquipmentAbilityTaggedBonusRolls(
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> baseRolls,
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> additionalRolls
    )
    {
        if (additionalRolls == null || additionalRolls.Count == 0)
        {
            return baseRolls ?? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>();
        }
        var merged = new List<EquipmentAbilityTaggedBonusDamageRoll>(
            baseRolls ?? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>()
        );
        foreach (EquipmentAbilityTaggedBonusDamageRoll roll in additionalRolls)
        {
            AddEquipmentAbilityBonusDamageRoll(
                merged,
                roll.DamageTag,
                roll.Roll,
                roll.Subtract,
                roll.MitigationBypassDamageTags,
                roll.MitigationBypassTiers, roll.SourceKey, roll.DamageSourceGroup
            );
        }
        return merged.Count == 0
            ? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>()
            : merged;
    }

    private static IReadOnlyList<StringName> MergeStringNameLists(
        IReadOnlyList<StringName> left,
        IReadOnlyList<StringName> right
    )
    {
        if ((left == null || left.Count == 0) && (right == null || right.Count == 0))
            return Array.Empty<StringName>();
        var result = new List<StringName>();
        AppendDistinctStringNames(result, left);
        AppendDistinctStringNames(result, right);
        return result.Count == 0 ? Array.Empty<StringName>() : result.ToArray();
    }

    private static IReadOnlyList<StringName> CopyStringNameList(IReadOnlyList<StringName> values)
    {
        if (values == null || values.Count == 0)
            return Array.Empty<StringName>();
        var result = new List<StringName>();
        AppendDistinctStringNames(result, values);
        return result.Count == 0 ? Array.Empty<StringName>() : result.ToArray();
    }

    private static void AppendDistinctStringNames(
        List<StringName> result,
        IReadOnlyList<StringName> values
    )
    {
        if (result == null || values == null)
            return;
        foreach (StringName rawValue in values)
        {
            StringName value = ProgressionDataUtils.to_string_name(rawValue);
            if (value == "")
                continue;
            bool exists = false;
            foreach (StringName existing in result)
            {
                if (existing == value)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
                result.Add(value);
        }
    }

    private static StringName ResolveEquipmentAbilityBonusDamageTag(
        BattleEquipmentAbilityBonusDamageDiceResult dice,
        StringName fallbackDamageTag
    )
    {
        foreach (StringName damageTag in dice?.DamageTags ?? Array.Empty<StringName>())
        {
            StringName normalized = ProgressionDataUtils.to_string_name(damageTag);
            if (DamageTagContentRules.ToDamageTagKind(normalized) != DamageTagKind.Unknown)
                return normalized;
        }

        StringName damageType = ProgressionDataUtils.to_string_name(dice?.DamageType ?? new StringName(""));
        if (DamageTagContentRules.ToDamageTagKind(damageType) != DamageTagKind.Unknown)
            return damageType;

        StringName fallback = ProgressionDataUtils.to_string_name(fallbackDamageTag);
        return DamageTagContentRules.ToDamageTagKind(fallback) != DamageTagKind.Unknown
            ? fallback
            : new StringName("");
    }

    private static DicePoolRollResult CombineDicePoolRolls(
        DicePoolRollResult left,
        DicePoolRollResult right
    )
    {
        if (DicePoolRollIsEmpty(left))
            return right;
        if (DicePoolRollIsEmpty(right))
            return left;

        int[] leftRolls = left.Rolls ?? Array.Empty<int>();
        int[] rightRolls = right.Rolls ?? Array.Empty<int>();
        int[] rolls = new int[leftRolls.Length + rightRolls.Length];
        Array.Copy(leftRolls, rolls, leftRolls.Length);
        Array.Copy(rightRolls, 0, rolls, leftRolls.Length, rightRolls.Length);
        int sides = left.Sides == right.Sides ? left.Sides : 0;
        int maxTotal = Math.Max(left.MaxTotal, 0) + Math.Max(right.MaxTotal, 0);
        int total = Math.Max(left.Total, 0) + Math.Max(right.Total, 0);
        return new DicePoolRollResult(
            Math.Max(left.Count, 0) + Math.Max(right.Count, 0),
            sides,
            rolls,
            total,
            left.Bonus + right.Bonus,
            maxTotal,
            maxTotal > 0 && total == maxTotal
        );
    }

    private static bool DicePoolRollIsEmpty(DicePoolRollResult value)
    {
        return Math.Max(value.Count, 0) <= 0
            && Math.Max(value.Total, 0) <= 0
            && Math.Max(value.Bonus, 0) <= 0
            && (value.Rolls == null || value.Rolls.Length == 0);
    }

    private int RollDamageDieVirtual(int diceSides)
    {
        return _roll_damage_die(diceSides);
    }

    private static int BuildDicePoolTotal(int diceCount, int diceSides, StringName rollMode)
    {
        if (rollMode == DamagePreviewRollModeMinimum)
        {
            return diceCount;
        }
        if (rollMode == DamagePreviewRollModeAverage)
        {
            return RoundToInt((double)diceCount * (diceSides + 1) / 2.0);
        }
        if (rollMode == DamagePreviewRollModeMaximum)
        {
            return diceCount * diceSides;
        }
        return 0;
    }

    private static List<int> BuildPreviewDiceRolls(int diceCount, int diceSides, int diceTotal)
    {
        var rolls = new List<int>();
        if (diceCount <= 0)
        {
            return rolls;
        }
        int remainingTotal = Math.Clamp(diceTotal, diceCount, diceCount * diceSides);
        for (int index = 0; index < diceCount; index++)
        {
            int remainingDice = diceCount - index;
            int roll = Math.Clamp(RoundToInt((double)remainingTotal / remainingDice), 1, diceSides);
            rolls.Add(roll);
            remainingTotal -= roll;
        }
        return rolls;
    }

    private static DamageDiceEventFlags BuildDamageDiceEventFlags(
        bool criticalHit,
        DicePoolRollResult skillRoll,
        DicePoolRollResult weaponRoll,
        DicePoolRollResult bonusSkillRoll = default
    )
    {
        int skillDiceCount = skillRoll.Count;
        int skillDiceSides = skillRoll.Sides;
        int skillDiceTotal = skillRoll.Total;
        int skillDiceMaxTotal = skillRoll.MaxTotal;
        int bonusSkillDiceCount = bonusSkillRoll.Count;
        int bonusSkillDiceSides = bonusSkillRoll.Sides;
        int bonusSkillDiceTotal = bonusSkillRoll.Total;
        int bonusSkillDiceMaxTotal = bonusSkillRoll.MaxTotal;
        bool hasSkillDice =
            (skillDiceCount > 0 && skillDiceSides > 0 && skillDiceMaxTotal > 0)
            || (bonusSkillDiceCount > 0 && bonusSkillDiceSides > 0 && bonusSkillDiceMaxTotal > 0);
        skillDiceTotal += bonusSkillDiceTotal;
        skillDiceMaxTotal += bonusSkillDiceMaxTotal;

        int weaponDiceCount = weaponRoll.Count;
        int weaponDiceSides = weaponRoll.Sides;
        int weaponDiceTotal = weaponRoll.Total;
        int weaponDiceMaxTotal = weaponRoll.MaxTotal;
        bool hasWeaponDice = weaponDiceCount > 0 && weaponDiceSides > 0 && weaponDiceMaxTotal > 0;
        bool hasAnyRegularDice = hasSkillDice || hasWeaponDice;
        int regularDiceTotal = skillDiceTotal + weaponDiceTotal;
        int regularDiceMaxTotal = skillDiceMaxTotal + weaponDiceMaxTotal;

        bool damageDiceHighTotalRoll = false;
        bool skillDamageDiceIsMax = false;
        bool weaponDamageDiceIsMax = false;
        StringName damageDiceHighTotalRollReason = "";
        DamageDiceMaxReasonKind skillDamageDiceIsMaxReason = DamageDiceMaxReasonKind.None;
        DamageDiceMaxReasonKind weaponDamageDiceIsMaxReason = DamageDiceMaxReasonKind.None;
        if (criticalHit && hasAnyRegularDice)
        {
            damageDiceHighTotalRoll = true;
            damageDiceHighTotalRollReason = DiceEventReasonCriticalHit;
        }
        else if (
            hasAnyRegularDice
            && regularDiceTotal * DamageDiceHighTotalThresholdDenominator
                >= regularDiceMaxTotal * DamageDiceHighTotalThresholdNumerator
        )
        {
            damageDiceHighTotalRoll = true;
            damageDiceHighTotalRollReason = DiceEventReasonDiceThreshold;
        }
        if (criticalHit && hasSkillDice)
        {
            skillDamageDiceIsMax = true;
            skillDamageDiceIsMaxReason = DamageDiceMaxReasonKind.CriticalHit;
        }
        else if (hasSkillDice && skillDiceTotal == skillDiceMaxTotal)
        {
            skillDamageDiceIsMax = true;
            skillDamageDiceIsMaxReason = DamageDiceMaxReasonKind.SkillDiceMax;
        }
        if (criticalHit && hasWeaponDice)
        {
            weaponDamageDiceIsMax = true;
            weaponDamageDiceIsMaxReason = DamageDiceMaxReasonKind.CriticalHit;
        }
        else if (hasWeaponDice && weaponDiceTotal == weaponDiceMaxTotal)
        {
            weaponDamageDiceIsMax = true;
            weaponDamageDiceIsMaxReason = DamageDiceMaxReasonKind.WeaponDiceMax;
        }
        return new DamageDiceEventFlags(
            new DamageDiceEventSnapshot(
                damageDiceHighTotalRoll,
                damageDiceHighTotalRollReason,
                skillDamageDiceIsMax,
                skillDamageDiceIsMaxReason,
                weaponDamageDiceIsMax,
                weaponDamageDiceIsMaxReason
            )
        );
    }

    private static GDictionary EnsureDamageDiceEventDefaults(GDictionary @event)
    {
        @event ??= new GDictionary();
        if (!HasKey(@event, "damage_dice_high_total_roll"))
            @event["damage_dice_high_total_roll"] = false;
        if (!HasKey(@event, "damage_dice_high_total_roll_reason"))
            @event["damage_dice_high_total_roll_reason"] = new StringName("");
        if (!HasKey(@event, "skill_damage_dice_is_max"))
            @event["skill_damage_dice_is_max"] = false;
        if (!HasKey(@event, "skill_damage_dice_is_max_reason"))
            @event["skill_damage_dice_is_max_reason"] = new StringName("");
        if (!HasKey(@event, "weapon_damage_dice_is_max"))
            @event["weapon_damage_dice_is_max"] = false;
        if (!HasKey(@event, "weapon_damage_dice_is_max_reason"))
            @event["weapon_damage_dice_is_max_reason"] = new StringName("");
        return @event;
    }

}
