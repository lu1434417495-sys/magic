using System;
using System.Collections.Generic;
using Godot;

public static class BattleDamagePreviewRangeService
{
    private static readonly StringName DamageEffectType = "damage";

    private readonly record struct PreviewWeaponDice(int DiceCount, int DiceSides, int FlatBonus)
    {
        public static PreviewWeaponDice Empty => new(0, 0, 0);
    }

    public static BattleSkillDamagePreview BuildSkillDamagePreview(
        BattleUnitState sourceUnit,
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        return BuildSkillDamagePreview(effectDefinitions, effectDefinition =>
            BuildDamageEffectRange(sourceUnit, effectDefinition, 0),
            sourceUnit?.EquipmentSpellCast
        );
    }

    internal static BattleSkillDamagePreview BuildSkillDamagePreview(
        BattleUnitReadView sourceUnit,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleUnitReadView targetUnit = default
    )
    {
        var resolvedEffects = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effectDefinition
            in effectDefinitions ?? Array.Empty<CombatEffectDefinition>()
        )
            resolvedEffects.Add(effectDefinition);
        BattleSkillDamagePreview damagePreview = BuildSkillDamagePreview(
            resolvedEffects,
            effectDefinition =>
        {
            // The range describes raw, non-critical dice. Include the selected target's
            // conditional weapon dice without duplicating the weapon's flat bonus.
            if (targetUnit.IsValid && effectDefinition.BonusWeaponDiceMultiplier > 0
                && BattleDamageBonusConditionRules.IsMet(effectDefinition,
                    sourceUnit.UnsafeUnitForReadOnlyRules, targetUnit.UnsafeUnitForReadOnlyRules))
                effectDefinition = effectDefinition.WithWeaponDiceMultiplier(
                    (int)Math.Min((long)effectDefinition.WeaponDiceMultiplier
                        + effectDefinition.BonusWeaponDiceMultiplier, int.MaxValue));
            return BuildDamageEffectRange(sourceUnit, effectDefinition, 0);
        }, targetUnit.IsValid && sourceUnit.UnitId == targetUnit.UnitId
            ? null : sourceUnit.UnsafeUnitForReadOnlyRules?.EquipmentSpellCast);
        return ApplyResourceSiphonMpPreview(
            damagePreview,
            sourceUnit,
            targetUnit,
            resolvedEffects
        );
    }

    private static BattleSkillDamagePreview ApplyResourceSiphonMpPreview(
        BattleSkillDamagePreview preview,
        BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        BattleUnitState target = targetUnit.UnsafeUnitForReadOnlyRules;
        int targetMaxMp = Math.Max(
            target?.attribute_snapshot?.GetValue(AttributeService.MP_MAX) ?? 0,
            0
        );
        if (target == null || targetMaxMp <= 0)
            return preview;

        var retainedRanges = new List<BattleDamageEffectRange>();
        int siphonMinimum = 0;
        int siphonMaximum = 0;
        foreach (
            BattleDamageEffectRange range
            in preview.DamageRanges ?? Array.Empty<BattleDamageEffectRange>()
        )
        {
            CombatEffectDefinition effect =
                range.EffectIndex >= 0 && range.EffectIndex < effects.Count
                    ? effects[range.EffectIndex]
                    : null;
            if (effect?.ResourceSiphon?.Kind == ResourceSiphonKind.MpOrLife)
            {
                siphonMinimum = SaturatingAdd(siphonMinimum, range.MinDamage);
                siphonMaximum = SaturatingAdd(siphonMaximum, range.MaxDamage);
            }
            else
            {
                retainedRanges.Add(range);
            }
        }
        if (siphonMinimum == 0 && siphonMaximum == 0)
        {
            bool hasSiphon = false;
            foreach (CombatEffectDefinition effect in effects)
                hasSiphon |= effect?.ResourceSiphon?.Kind == ResourceSiphonKind.MpOrLife;
            if (!hasSiphon)
                return preview;
        }

        int targetCurrentMp = Math.Max(target.GetCurrentMp(), 0);
        int drainedMinimum = Math.Min(targetCurrentMp, Math.Max(siphonMinimum, 0));
        int drainedMaximum = Math.Min(targetCurrentMp, Math.Max(siphonMaximum, 0));
        BattleUnitState source = sourceUnit.UnsafeUnitForReadOnlyRules;
        int sourceCurrentMp = Math.Max(source?.GetCurrentMp() ?? 0, 0);
        int sourceMaxMp = Math.Max(
            source?.attribute_snapshot?.HasValue(AttributeService.MP_MAX_UNRESERVED) == true
                ? source.attribute_snapshot.GetValue(AttributeService.MP_MAX_UNRESERVED)
                : source?.attribute_snapshot?.GetValue(AttributeService.MP_MAX) ?? 0,
            sourceCurrentMp
        );
        int sourceMissingMp = Math.Max(sourceMaxMp - sourceCurrentMp, 0);
        int restoredMinimum = Math.Min(drainedMinimum, sourceMissingMp);
        int restoredMaximum = Math.Min(drainedMaximum, sourceMissingMp);
        int retainedMinimum = Math.Max(preview.MinDamage - siphonMinimum, 0);
        int retainedMaximum = Math.Max(preview.MaxDamage - siphonMaximum, 0);
        return new BattleSkillDamagePreview(
            retainedRanges.Count > 0,
            retainedMinimum,
            retainedMaximum,
            retainedRanges,
            "mp",
            drainedMinimum,
            drainedMaximum,
            restoredMinimum,
            restoredMaximum
        );
    }

    private static int SaturatingAdd(int left, int right) =>
        (int)Math.Min((long)Math.Max(left, 0) + Math.Max(right, 0), int.MaxValue);

    private static BattleSkillDamagePreview BuildSkillDamagePreview(
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        Func<CombatEffectDefinition, BattleDamageEffectRange> rangeBuilder,
        BattleEquipmentSpellCast spellCast = null
    )
    {
        var damageRanges = new List<BattleDamageEffectRange>();
        int minDamage = 0;
        int maxDamage = 0;
        bool onceBonusUsed = false;

        if (effectDefinitions != null)
        {
            int effectIndex = 0;
            foreach (CombatEffectDefinition effectDefinition in effectDefinitions)
            {
                if (
                    effectDefinition == null
                    || effectDefinition.EffectKind != BattleEffectKind.Damage
                )
                {
                    effectIndex++;
                    continue;
                }
                BattleDamageEffectRange effectRange = rangeBuilder(effectDefinition) with
                {
                    EffectIndex = effectIndex,
                };
                effectRange = ApplyEquipmentSpellRange(effectRange, effectDefinition, spellCast, ref onceBonusUsed);
                damageRanges.Add(effectRange);
                minDamage += effectRange.MinDamage;
                maxDamage += effectRange.MaxDamage;
                effectIndex++;
            }
        }

        return new BattleSkillDamagePreview(
            damageRanges.Count > 0,
            minDamage,
            maxDamage,
            damageRanges
        );
    }

    private static BattleDamageEffectRange ApplyEquipmentSpellRange(BattleDamageEffectRange range,
        CombatEffectDefinition effect, BattleEquipmentSpellCast cast, ref bool onceBonusUsed)
    {
        if (cast?.IsSpell != true) return range;
        int minimum = 0, maximum = 0;
        bool consumesOnce = false;
        foreach (var source in cast.Sources)
        {
            var modifier = source.Modifier;
            if (!cast.Applies(modifier, effect.DamageTag)) continue;
            minimum += modifier.MainDamageFlatBonus + modifier.MainDamageDiceCount;
            maximum += modifier.MainDamageFlatBonus + modifier.MainDamageDiceCount * modifier.MainDamageDiceSides;
            if (onceBonusUsed) continue;
            if (cast.ReadySources.Contains(source.StateKey("followup")) && modifier.FollowupDamageDiceCount > 0)
            {
                minimum += modifier.FollowupDamageDiceCount;
                maximum += modifier.FollowupDamageDiceCount * modifier.FollowupDamageDiceSides;
                consumesOnce = true;
            }
            if (cast.OptionalModifierId == modifier.ModifierId && modifier.OptionalDamageDiceCount > 0)
            {
                minimum += modifier.OptionalDamageDiceCount;
                maximum += modifier.OptionalDamageDiceCount * modifier.OptionalDamageDiceSides;
                consumesOnce = true;
            }
        }
        onceBonusUsed |= consumesOnce;
        double multiplier = effect.PreResistanceDamageMultiplier * (1 + cast.DamageBonus(effect.DamageTag) / 100.0);
        return range with
        {
            MinDamage = ApplyPreResistanceMultiplier(range.Power + range.SkillDiceRange.MinDamage + range.WeaponDiceRange.MinDamage + minimum, multiplier),
            MaxDamage = ApplyPreResistanceMultiplier(range.Power + range.SkillDiceRange.MaxDamage + range.WeaponDiceRange.MaxDamage + maximum, multiplier),
        };
    }

    public static string FormatDamageRangeText(BattleSkillDamagePreview preview) =>
        preview.SummaryText;

    private static BattleDamageEffectRange BuildDamageEffectRange(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition,
        int effectIndex
    )
    {
        int power = Mathf.Max(effectDefinition?.Power ?? 0, 0);
        BattleDamageDiceRange skillDiceRange = BuildSkillDiceRange(effectDefinition);
        bool addWeaponDice = ShouldAddWeaponDice(effectDefinition);
        BattleDamageDiceRange weaponDiceRange = addWeaponDice
            ? BuildWeaponDiceRange(sourceUnit, effectDefinition.WeaponDiceMultiplier)
            : BattleDamageDiceRange.Empty;
        int effectMinDamage = ApplyPreResistanceMultiplier(
            power + skillDiceRange.MinDamage + weaponDiceRange.MinDamage,
            effectDefinition.PreResistanceDamageMultiplier
        );
        int effectMaxDamage = ApplyPreResistanceMultiplier(
            power + skillDiceRange.MaxDamage + weaponDiceRange.MaxDamage,
            effectDefinition.PreResistanceDamageMultiplier
        );

        return new BattleDamageEffectRange(
            effectIndex,
            power,
            addWeaponDice,
            effectMinDamage,
            effectMaxDamage,
            skillDiceRange,
            weaponDiceRange
        );
    }

    private static BattleDamageEffectRange BuildDamageEffectRange(
        BattleUnitReadView sourceUnit,
        CombatEffectDefinition effectDefinition,
        int effectIndex
    )
    {
        int power = Mathf.Max(effectDefinition?.Power ?? 0, 0);
        BattleDamageDiceRange skillDiceRange = BuildSkillDiceRange(effectDefinition);
        bool addWeaponDice = ShouldAddWeaponDice(effectDefinition);
        BattleDamageDiceRange weaponDiceRange = addWeaponDice
            ? BuildWeaponDiceRange(sourceUnit, effectDefinition.WeaponDiceMultiplier)
            : BattleDamageDiceRange.Empty;
        int effectMinDamage = ApplyPreResistanceMultiplier(
            power + skillDiceRange.MinDamage + weaponDiceRange.MinDamage,
            effectDefinition.PreResistanceDamageMultiplier
        );
        int effectMaxDamage = ApplyPreResistanceMultiplier(
            power + skillDiceRange.MaxDamage + weaponDiceRange.MaxDamage,
            effectDefinition.PreResistanceDamageMultiplier
        );

        return new BattleDamageEffectRange(
            effectIndex,
            power,
            addWeaponDice,
            effectMinDamage,
            effectMaxDamage,
            skillDiceRange,
            weaponDiceRange
        );
    }

    private static BattleDamageDiceRange BuildSkillDiceRange(CombatEffectDefinition effectDefinition)
    {
        if (effectDefinition == null)
        {
            return BattleDamageDiceRange.Empty;
        }
        int diceCount = Mathf.Max(effectDefinition.DiceCount, 0);
        int diceSides = Mathf.Max(effectDefinition.DiceSides, 0);
        int diceBonus = effectDefinition.DiceBonus;
        return BuildDiceRange(diceCount, diceSides, diceBonus);
    }

    private static BattleDamageDiceRange BuildWeaponDiceRange(
        BattleUnitState sourceUnit,
        int weaponDiceMultiplier
    )
    {
        PreviewWeaponDice dice = GetCurrentWeaponDamageDice(sourceUnit);
        if (dice == PreviewWeaponDice.Empty)
        {
            return BattleDamageDiceRange.Empty;
        }
        return BuildDiceRange(
            SaturatingMultiply(dice.DiceCount, weaponDiceMultiplier),
            dice.DiceSides,
            dice.FlatBonus
        );
    }

    private static BattleDamageDiceRange BuildWeaponDiceRange(
        BattleUnitReadView sourceUnit,
        int weaponDiceMultiplier
    )
    {
        PreviewWeaponDice dice = GetCurrentWeaponDamageDice(sourceUnit);
        if (dice == PreviewWeaponDice.Empty)
        {
            return BattleDamageDiceRange.Empty;
        }
        return BuildDiceRange(
            SaturatingMultiply(dice.DiceCount, weaponDiceMultiplier),
            dice.DiceSides,
            dice.FlatBonus
        );
    }

    private static int SaturatingMultiply(int value, int multiplier) =>
        (int)Math.Min(
            (long)Math.Max(value, 0) * Math.Max(multiplier, 1),
            int.MaxValue
        );

    private static int ApplyPreResistanceMultiplier(int value, double multiplier) =>
        Math.Max(
            (int)Math.Clamp(
                Math.Round(
                    Math.Max(value, 0) * Math.Max(multiplier, 0.0),
                    MidpointRounding.AwayFromZero
                ),
                0.0,
                int.MaxValue
            ),
            0
        );

    private static BattleDamageDiceRange BuildDiceRange(int diceCount, int diceSides, int diceBonus)
    {
        if (diceCount <= 0 || diceSides <= 0)
        {
            return BattleDamageDiceRange.Empty;
        }
        return new BattleDamageDiceRange(
            diceCount,
            diceSides,
            diceBonus,
            diceCount + diceBonus,
            diceCount * diceSides + diceBonus
        );
    }

    private static bool ShouldAddWeaponDice(CombatEffectDefinition effectDefinition)
    {
        return effectDefinition?.AddWeaponDice ?? false;
    }

    private static PreviewWeaponDice GetCurrentWeaponDamageDice(BattleUnitState unitState)
    {
        if (unitState == null)
        {
            return PreviewWeaponDice.Empty;
        }
        BattleWeaponProjectionValues weaponProjection =
            unitState.GetWeaponProjectionReadViewTyped().Values;
        BattleWeaponDiceValues dice = weaponProjection.ActiveDice;
        if (!dice.HasUsableDice)
        {
            return PreviewWeaponDice.Empty;
        }
        return new PreviewWeaponDice(
            Mathf.Max(dice.DiceCount, 0),
            Mathf.Max(dice.DiceSides, 0),
            dice.FlatBonus
        );
    }

    private static PreviewWeaponDice GetCurrentWeaponDamageDice(BattleUnitReadView unitView)
    {
        if (!unitView.IsValid)
        {
            return PreviewWeaponDice.Empty;
        }
        return new PreviewWeaponDice(
            Mathf.Max(unitView.CurrentWeaponDamageDiceCount, 0),
            Mathf.Max(unitView.CurrentWeaponDamageDiceSides, 0),
            unitView.CurrentWeaponDamageFlatBonus
        );
    }
}
