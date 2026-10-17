using System.Collections.Generic;
using Godot;

/// <summary>
/// Identity filter shared by stage-advancement admission and effective-stage resolution.
/// The four filters combine with AND; an empty filter does not restrict.
/// </summary>
public static class StageAdvancementApplicabilityRules
{
    public static bool AppliesToMember(
        StageAdvancementDefinition modifier,
        PartyMemberState memberState
    )
    {
        if (modifier == null || memberState == null)
            return false;
        return MatchesFilter(modifier.AppliesToRaceIds, memberState.race_id)
            && MatchesFilter(modifier.AppliesToSubraceIds, memberState.subrace_id)
            && MatchesFilter(modifier.AppliesToBloodlineIds, memberState.bloodline_id)
            && MatchesFilter(modifier.AppliesToAscensionIds, memberState.ascension_id);
    }

    private static bool MatchesFilter(IReadOnlyList<StringName> allowedIds, StringName actualId)
    {
        if (allowedIds.Count == 0)
            return true;
        foreach (StringName allowedId in allowedIds)
            if (allowedId == actualId)
                return true;
        return false;
    }
}
