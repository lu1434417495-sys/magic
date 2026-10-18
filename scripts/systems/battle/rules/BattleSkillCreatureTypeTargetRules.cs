using Godot;

internal static class BattleSkillCreatureTypeTargetRules
{
    internal static bool Allows(
        CombatSkillDefinition combatProfile,
        BattleUnitState targetUnit
    )
    {
        if (targetUnit == null)
            return false;
        bool matchesRequired = (combatProfile?.RequiredTargetCreatureTypeTags.Count ?? 0) == 0;
        foreach (StringName tag in combatProfile?.RequiredTargetCreatureTypeTags ?? System.Array.Empty<StringName>())
            matchesRequired |= targetUnit.HasCreatureTypeTag(tag);
        if (!matchesRequired) return false;
        foreach (
            StringName excludedTag
            in combatProfile?.ExcludedTargetCreatureTypeTags
                ?? System.Array.Empty<StringName>()
        )
        {
            if (excludedTag != "" && targetUnit.HasCreatureTypeTag(excludedTag))
                return false;
        }
        return true;
    }

    internal static bool Allows(
        CombatSkillDefinition combatProfile,
        BattleUnitReadView targetUnit
    )
    {
        if (!targetUnit.IsValid)
            return false;
        bool matchesRequired = (combatProfile?.RequiredTargetCreatureTypeTags.Count ?? 0) == 0;
        foreach (StringName tag in combatProfile?.RequiredTargetCreatureTypeTags ?? System.Array.Empty<StringName>())
            matchesRequired |= targetUnit.HasCreatureTypeTag(tag);
        if (!matchesRequired) return false;
        foreach (
            StringName excludedTag
            in combatProfile?.ExcludedTargetCreatureTypeTags
                ?? System.Array.Empty<StringName>()
        )
        {
            if (excludedTag != "" && targetUnit.HasCreatureTypeTag(excludedTag))
                return false;
        }
        return true;
    }
}
