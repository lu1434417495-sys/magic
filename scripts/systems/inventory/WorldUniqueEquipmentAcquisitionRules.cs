using System.Collections.Generic;
using Godot;

public readonly record struct WorldUniqueEquipmentAcquisitionGateResult(
    bool Satisfied,
    int RequiredHighestProfessionRank,
    int ActualHighestProfessionRank
);

public static class WorldUniqueEquipmentAcquisitionRules
{
    public static WorldUniqueEquipmentAcquisitionGateResult Evaluate(
        StringName itemId,
        PartyState partyState,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions,
        IReadOnlyList<StringName> registeredWorldUniqueSetIds
    )
    {
        int actualRank = GetMainCharacterHighestProfessionRank(partyState);
        if (gearSetDefinitions == null || registeredWorldUniqueSetIds == null)
        {
            return new WorldUniqueEquipmentAcquisitionGateResult(
                false,
                0,
                actualRank
            );
        }
        int requiredRank = ResolveRequiredRank(
            itemId,
            gearSetDefinitions,
            registeredWorldUniqueSetIds
        );
        return new WorldUniqueEquipmentAcquisitionGateResult(
            requiredRank <= 0 || actualRank >= requiredRank,
            requiredRank,
            actualRank
        );
    }

    public static int GetMainCharacterHighestProfessionRank(PartyState partyState)
    {
        if (partyState == null)
            return 0;
        StringName mainCharacterId = partyState.GetResolvedMainCharacterMemberId();
        PartyMemberState mainCharacter = partyState.GetMemberState(mainCharacterId);
        if (mainCharacter?.progression == null)
            return 0;

        int highestRank = 0;
        foreach (UnitProfessionProgress profession in mainCharacter.progression.ProfessionsTyped.Values)
        {
            if (profession != null && profession.rank > highestRank)
                highestRank = profession.rank;
        }
        return highestRank;
    }

    private static int ResolveRequiredRank(
        StringName itemId,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions,
        IReadOnlyList<StringName> registeredWorldUniqueSetIds
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (
            normalizedItemId == ""
        )
        {
            return 0;
        }

        int requiredRank = 0;
        foreach (StringName setId in registeredWorldUniqueSetIds)
        {
            if (
                !gearSetDefinitions.TryGetValue(setId, out GearSetDefinition gearSet)
                || gearSet == null
                || !ContainsMember(gearSet.MemberItemIds, normalizedItemId)
            )
            {
                continue;
            }
            int memberRequiredRank =
                gearSet.GetMinimumMainCharacterHighestProfessionRankForMember(normalizedItemId);
            if (memberRequiredRank > requiredRank)
                requiredRank = memberRequiredRank;
        }
        return requiredRank;
    }

    private static bool ContainsMember(
        IReadOnlyList<StringName> memberItemIds,
        StringName itemId
    )
    {
        if (memberItemIds == null)
            return false;
        foreach (StringName memberItemId in memberItemIds)
        {
            if (memberItemId == itemId)
                return true;
        }
        return false;
    }
}
