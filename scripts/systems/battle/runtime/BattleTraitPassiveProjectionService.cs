using System;
using System.Collections.Generic;
using Godot;

internal static class BattleTraitPassiveProjectionService
{
    private static readonly StringName TraitPassiveStatusLayer = "trait_passive_status";
    private static readonly HashSet<StringName> TraitMovementTagIds = new()
    {
        "climb", "water_walk", "water_pressure_adapted", "swim",
    };

    internal static void ProjectEffectiveTraitPassives(
        BattleUnitState unitState,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs
    )
    {
        if (unitState == null)
            return;

        ClearTraitPassiveStatuses(unitState);
        ResetTraitMovementTags(unitState);
        BattleUnitEffectiveTraitReadView effectiveTraits =
            unitState.GetEffectiveTraitsReadViewTyped();
        if (
            !effectiveTraits.OwnerPresent
            || !effectiveTraits.Instances.IsPresent
            || traitDefs == null
            || traitDefs.Count == 0
        )
        {
            return;
        }

        var saveTagAddBonuses = new Dictionary<StringName, int>();
        var saveTagHighestBonuses = new Dictionary<StringName, int>();
        int forcedMoveDistanceReduction = 0;
        int jumpDistanceBonus = 0;
        int jumpArcHeightBonus = 0;
        int fallDamageLayerReduction = 0;
        int knockbackDistanceBonus = 0;
        int nearbyAllyMeleeAttackBonus = 0;
        int directionalAcPenaltyReduction = 0;
        bool ambushQualificationImmunity = false;
        var grantedMovementTags = new HashSet<StringName>();
        foreach (
            BattleEffectiveTraitInstanceReadView instance
            in effectiveTraits.Instances
        )
        {
            StringName traitId = ProgressionDataUtils.to_string_name(
                instance.IsPresent ? instance.TraitId : ""
            );
            if (traitId == "" || !traitDefs.TryGetValue(traitId, out TraitDefinition traitDef) || traitDef == null)
                continue;

            ProjectSaveTags(unitState, traitDef);
            ProjectDamageResistances(unitState, traitDef);
            ProjectSaveBonuses(unitState, traitDef);
            forcedMoveDistanceReduction = Math.Max(
                forcedMoveDistanceReduction,
                traitDef.ForcedMoveDistanceReduction
            );
            jumpDistanceBonus = Math.Max(jumpDistanceBonus, traitDef.JumpDistanceBonus);
            jumpArcHeightBonus = Math.Max(jumpArcHeightBonus, traitDef.JumpArcHeightBonus);
            fallDamageLayerReduction = Math.Max(fallDamageLayerReduction, traitDef.FallDamageLayerReduction);
            knockbackDistanceBonus = Math.Max(knockbackDistanceBonus, traitDef.KnockbackDistanceBonus);
            nearbyAllyMeleeAttackBonus = Math.Max(nearbyAllyMeleeAttackBonus, traitDef.NearbyAllyMeleeAttackBonus);
            directionalAcPenaltyReduction = Math.Max(directionalAcPenaltyReduction, traitDef.DirectionalAcPenaltyReduction);
            ambushQualificationImmunity |= traitDef.AmbushQualificationImmunity;
            foreach (StringName movementTag in traitDef.GrantedMovementTags)
                if (movementTag != "") grantedMovementTags.Add(movementTag);
            CollectSaveTagBonuses(
                traitDef,
                saveTagAddBonuses,
                saveTagHighestBonuses
            );
            ProjectPassiveStatuses(unitState, traitDef);
        }
        ApplySaveTagBonuses(
            unitState,
            saveTagAddBonuses,
            saveTagHighestBonuses
        );
        ProjectForcedMoveDistanceReduction(
            unitState,
            forcedMoveDistanceReduction
        );
        ProjectInnateModifier(unitState, BattleInnateTraitRules.JumpDistanceStatusId,
            jumpDistanceBonus, $"跳跃距离＋{jumpDistanceBonus}格");
        ProjectInnateModifier(unitState, BattleInnateTraitRules.JumpArcHeightStatusId,
            jumpArcHeightBonus, $"跳跃弧高＋{jumpArcHeightBonus}");
        ProjectInnateModifier(unitState, BattleInnateTraitRules.FallDamageLayerStatusId,
            fallDamageLayerReduction, $"坠落计伤层数－{fallDamageLayerReduction}");
        ProjectInnateModifier(unitState, BattleInnateTraitRules.KnockbackDistanceStatusId,
            knockbackDistanceBonus, $"击退请求距离＋{knockbackDistanceBonus}格");
        ProjectInnateModifier(unitState, BattleInnateTraitRules.NearbyAllyMeleeAttackStatusId,
            nearbyAllyMeleeAttackBonus, $"邻近协同：近战攻击检定＋{nearbyAllyMeleeAttackBonus}");
        ProjectInnateModifier(unitState, BattleInnateTraitRules.DirectionalAcPenaltyStatusId,
            directionalAcPenaltyReduction, $"侧背方位AC减罚抵消{directionalAcPenaltyReduction}点");
        ProjectInnateModifier(unitState, BattleInnateTraitRules.AmbushQualificationImmunityStatusId,
            ambushQualificationImmunity ? 1 : 0, "免疫突袭资格");
        foreach (StringName movementTag in grantedMovementTags)
            unitState.AddMovementTagTyped(movementTag);
    }

    private static void ResetTraitMovementTags(BattleUnitState unitState)
    {
        var retained = new List<StringName>();
        foreach (StringName movementTag in unitState.GetMovementTagsReadViewTyped().Tags)
            if (!TraitMovementTagIds.Contains(movementTag)) retained.Add(movementTag);
        unitState.ReplaceMovementTagsTyped(retained);
    }

    private static void ProjectInnateModifier(
        BattleUnitState unitState,
        StringName statusId,
        int value,
        string displayLabel
    )
    {
        if (value <= 0)
            return;
        unitState.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = statusId,
            source_unit_id = unitState.unit_id,
            source_layer_id = TraitPassiveStatusLayer,
            power = value,
            stacks = 1,
            duration = -1,
            display_label = displayLabel,
            undispellable = true,
            counts_as_debuff_override = true,
            counts_as_debuff = false,
        });
    }

    private static void ProjectForcedMoveDistanceReduction(
        BattleUnitState unitState,
        int reduction
    )
    {
        if (unitState == null || reduction <= 0)
            return;
        unitState.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = BattleForcedMoveResistanceRules.TraitDerivedStatusId,
                display_label = $"推拉抵抗：距离减少 {reduction} 格",
                source_unit_id = unitState.unit_id,
                source_layer_id = TraitPassiveStatusLayer,
                power = reduction,
                stacks = 1,
                duration = -1,
                undispellable = true,
            }
        );
    }

    private static void CollectSaveTagBonuses(
        TraitDefinition traitDef,
        Dictionary<StringName, int> addBonuses,
        Dictionary<StringName, int> highestBonuses
    )
    {
        if (traitDef == null || addBonuses == null || highestBonuses == null)
            return;

        foreach (TraitSaveTagBonusEntryDefinition entry in traitDef.SaveTagBonusEntries)
        {
            StringName saveTag = ProgressionDataUtils.to_string_name(entry?.SaveTag ?? "");
            int bonus = entry?.Bonus ?? 0;
            if (saveTag == "" || bonus == 0)
                continue;

            switch (entry.StackModeKind)
            {
                case TraitSaveTagBonusStackModeKind.Add:
                    addBonuses.TryGetValue(saveTag, out int addTotal);
                    addBonuses[saveTag] = checked(addTotal + bonus);
                    break;
                case TraitSaveTagBonusStackModeKind.Highest:
                    highestBonuses.TryGetValue(saveTag, out int highestTotal);
                    highestBonuses[saveTag] = Math.Max(highestTotal, bonus);
                    break;
            }
        }
    }

    private static void ApplySaveTagBonuses(
        BattleUnitState unitState,
        Dictionary<StringName, int> addBonuses,
        Dictionary<StringName, int> highestBonuses
    )
    {
        if (unitState == null)
            return;

        var aggregated = new Dictionary<StringName, int>();
        if (addBonuses != null)
        {
            foreach ((StringName saveTag, int bonus) in addBonuses)
                aggregated[saveTag] = bonus;
        }
        if (highestBonuses != null)
        {
            foreach ((StringName saveTag, int bonus) in highestBonuses)
            {
                aggregated.TryGetValue(saveTag, out int addTotal);
                aggregated[saveTag] = checked(addTotal + bonus);
            }
        }
        unitState.ReplaceSaveTagBonusesTyped(aggregated);
    }

    private static void ClearTraitPassiveStatuses(BattleUnitState unitState)
    {
        List<StringName> toRemove = new();
        foreach (StringName statusId in unitState.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = unitState.GetStatusEffect(statusId);
            if (status != null && status.source_layer_id == TraitPassiveStatusLayer)
                toRemove.Add(statusId);
        }
        foreach (StringName statusId in toRemove)
            unitState.EraseStatusEffect(statusId);
    }

    private static void ProjectPassiveStatuses(BattleUnitState unitState, TraitDefinition traitDef)
    {
        if (unitState == null || traitDef == null)
            return;

        foreach (TraitPassiveStatusEffectDefinition entry in traitDef.PassiveStatusEffects)
        {
            StringName statusId = ProgressionDataUtils.to_string_name(entry?.StatusId ?? "");
            if (statusId == "")
                continue;
            BattleStatusEffectState status = new()
            {
                status_id = statusId,
                source_unit_id = unitState.unit_id,
                source_profile_id = traitDef.TraitId,
                source_layer_id = TraitPassiveStatusLayer,
                power = Mathf.Max(entry.Power, 1),
                stacks = Mathf.Max(entry.Stacks, 1),
                duration = -1,
                display_label = entry.DisplayLabel ?? "",
                undispellable = entry.Undispellable,
                counts_as_debuff_override = entry.CountsAsDebuffOverride,
                counts_as_debuff = entry.CountsAsDebuff,
                save_immunity_tags = BuildStringNameList(entry.SaveImmunityTags),
            };
            unitState.SetStatusEffect(status);
        }
    }

    private static void ProjectSaveBonuses(BattleUnitState unitState, TraitDefinition traitDef)
    {
        if (unitState == null || traitDef == null)
            return;

        foreach (TraitSaveBonusEntryDefinition entry in traitDef.SaveBonusEntries)
        {
            StringName saveAbility = ProgressionDataUtils.to_string_name(entry?.SaveAbility ?? "");
            int bonus = entry?.Bonus ?? 0;
            if (saveAbility == "" || bonus == 0)
                continue;
            unitState.AddSaveBonusByAbilityTyped(saveAbility, bonus);
        }
    }

    private static void ProjectSaveTags(BattleUnitState unitState, TraitDefinition traitDef)
    {
        if (unitState == null || traitDef == null)
            return;

        unitState.AppendSaveTagsTyped(
            traitDef.SaveAdvantageTags,
            traitDef.SaveDisadvantageTags,
            traitDef.SaveImmunityTags
        );
    }

    private static void ProjectDamageResistances(BattleUnitState unitState, TraitDefinition traitDef)
    {
        if (unitState == null || traitDef == null)
        {
            return;
        }

        foreach (TraitDamageResistanceEntryDefinition entry in traitDef.DamageResistanceEntries)
        {
            StringName damageTag = ProgressionDataUtils.to_string_name(entry?.DamageTag ?? "");
            StringName mitigationTier = ProgressionDataUtils.to_string_name(entry?.MitigationTier ?? "");
            if (damageTag == "" || mitigationTier == "")
                continue;

            if (
                !unitState.TryGetDamageResistanceTyped(
                    damageTag,
                    out StringName existingTier
                )
                || IsStrongerMitigation(mitigationTier, existingTier)
            )
            {
                unitState.SetDamageResistanceTyped(
                    damageTag,
                    mitigationTier
                );
            }
        }
    }

    private static bool IsStrongerMitigation(StringName candidate, StringName existing) =>
        MitigationRank(candidate) > MitigationRank(existing);

    private static int MitigationRank(StringName tier)
    {
        return DamageTagContentRules.ToMitigationTierKind(
            ProgressionDataUtils.to_string_name(tier)
        ) switch
        {
            DamageMitigationTierKind.Immune => 30,
            DamageMitigationTierKind.Half => 20,
            DamageMitigationTierKind.Normal => 10,
            DamageMitigationTierKind.Double => 0,
            _ => -1,
        };
    }

    private static List<StringName> BuildStringNameList(IEnumerable<StringName> values)
    {
        List<StringName> result = new();
        if (values == null)
            return result;
        foreach (StringName value in values)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(value);
            if (normalized == "" || result.Contains(normalized))
                continue;
            result.Add(normalized);
        }
        return result;
    }
}
