using Godot;

internal static class QuestListingScopeRules
{
    internal static bool IsListed(
        QuestDefinition questDefinition,
        StringName activeWorldGenerationId,
        StringName settlementTemplateId
    )
    {
        if (questDefinition == null)
            return false;
        return IsScopeMatch(questDefinition.ListingWorldIds, activeWorldGenerationId)
            && IsScopeMatch(questDefinition.ListingSettlementIds, settlementTemplateId);
    }

    internal static bool IsScopeMatch(
        System.Collections.Generic.IReadOnlyList<StringName> allowedIds,
        StringName actualId
    )
    {
        if (allowedIds == null || allowedIds.Count == 0)
            return true;
        if (actualId == "")
            return false;
        foreach (StringName allowedId in allowedIds)
        {
            if (allowedId == actualId)
                return true;
        }
        return false;
    }
}
