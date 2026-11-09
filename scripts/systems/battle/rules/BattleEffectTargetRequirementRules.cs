using System.Collections.Generic;
using Godot;

internal static class BattleEffectTargetRequirementRules
{
    internal static bool AllowsDeadUnitTarget(SkillDefinition skill)
    {
        if (skill?.CombatProfile == null) return false;
        if (AllowsDeadUnitTarget(skill.CombatProfile.EffectDefinitions)) return true;
        foreach (var variant in skill.CombatProfile.CastVariants)
            if (AllowsDeadUnitTarget(variant.EffectDefinitions)) return true;
        return false;
    }

    internal static bool AllowsDeadUnitTarget(CombatEffectDefinition effectDefinition) =>
        effectDefinition?.EffectKind == BattleEffectKind.HealFatal;

    internal static bool AllowsDeadUnitTarget(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        foreach (CombatEffectDefinition effectDefinition in
            effectDefinitions ?? System.Array.Empty<CombatEffectDefinition>())
        {
            if (AllowsDeadUnitTarget(effectDefinition))
                return true;
        }
        return false;
    }

    internal static bool IsSatisfied(
        CombatEffectDefinition effectDefinition,
        BattleUnitState targetUnit
    )
    {
        if (effectDefinition?.HealFatalDeadOnly == true && targetUnit?.IsAlive() != false) return false;
        if (effectDefinition?.RequiredTargetCreatureTypeTags.Count > 0)
        {
            bool matches = false;
            foreach (StringName tag in effectDefinition.RequiredTargetCreatureTypeTags)
                matches |= targetUnit.HasCreatureTypeTag(tag);
            if (!matches) return false;
        }
        StringName requiredTag =
            effectDefinition?.RequiredTargetCreatureTypeTag ?? new StringName("");
        if (
            requiredTag != ""
            && targetUnit?.HasCreatureTypeTag(requiredTag) != true
        )
        {
            return false;
        }
        BattleCognitionKind minimum =
            effectDefinition?.RequiredTargetMinCognition
            ?? BattleCognitionKind.Unknown;
        return !BattleCognitionContentRules.IsKnown(minimum)
            || BattleCognitionRules.MeetsMinimum(
                targetUnit,
                minimum
            );
    }

    internal static bool IsSatisfied(
        CombatEffectDefinition effectDefinition,
        BattleUnitReadView targetUnit
    )
    {
        if (effectDefinition?.HealFatalDeadOnly == true && (!targetUnit.IsValid || targetUnit.IsAlive)) return false;
        if (effectDefinition?.RequiredTargetCreatureTypeTags.Count > 0)
        {
            bool matches = false;
            foreach (StringName tag in effectDefinition.RequiredTargetCreatureTypeTags)
                matches |= targetUnit.HasCreatureTypeTag(tag);
            if (!matches) return false;
        }
        StringName requiredTag =
            effectDefinition?.RequiredTargetCreatureTypeTag ?? new StringName("");
        if (
            requiredTag != ""
            && !targetUnit.HasCreatureTypeTag(requiredTag)
        )
        {
            return false;
        }
        BattleCognitionKind minimum =
            effectDefinition?.RequiredTargetMinCognition
            ?? BattleCognitionKind.Unknown;
        return !BattleCognitionContentRules.IsKnown(minimum)
            || BattleCognitionRules.MeetsMinimum(
                targetUnit,
                minimum
            );
    }
}
