using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

public readonly record struct WorldUniqueEquipmentAcquisitionGateResult(
    bool Satisfied,
    int RequiredHighestProfessionRank,
    int ActualHighestProfessionRank,
    int RequiredQuestDangerStars = 0,
    int HighestCompletedQuestDangerStars = 0,
    bool UnlockedByHighDifficultyQuest = false
);

public static class WorldUniqueEquipmentAcquisitionRules
{
    public const int StandardHighDifficultyQuestDangerStars = 4;
    public const int PinnacleHighDifficultyQuestDangerStars = 5;

    public static bool AllowsRandomAcquisition(
        StringName itemId,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions
    )
    {
        if (gearSetDefinitions == null)
            return false;
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (normalizedItemId == "")
            return true;
        foreach (GearSetDefinition set in gearSetDefinitions.Values)
        {
            if (
                set != null
                && ContainsMember(set.MemberItemIds, normalizedItemId)
                && !set.AllowRandomAcquisition
            )
            {
                return false;
            }
        }
        return true;
    }

    public static int ResolveRequiredQuestDangerStarsForRank(int requiredHighestProfessionRank) =>
        requiredHighestProfessionRank switch
        {
            <= 0 => 0,
            <= 12 => StandardHighDifficultyQuestDangerStars,
            _ => PinnacleHighDifficultyQuestDangerStars,
        };

    internal static int GetHighestCompletedQuestDangerStars(
        PartyState partyState,
        IReadOnlyDictionary<StringName, QuestDefinition> questDefinitions,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates
    )
    {
        if (partyState == null || questDefinitions == null || questDefinitions.Count == 0)
            return 0;
        List<StringName> completedQuestIds = partyState.GetCompletedQuestIdsTyped();
        if (completedQuestIds == null || completedQuestIds.Count == 0)
            return 0;

        int highestStars = 0;
        foreach (StringName questId in completedQuestIds)
        {
            if (
                questId == ""
                || !questDefinitions.TryGetValue(questId, out QuestDefinition questDefinition)
                || questDefinition == null
            )
            {
                continue;
            }
            QuestDangerRatingResult rating = QuestDangerRatingResolver.Resolve(
                questDefinition,
                enemyTemplates
            );
            if (rating != null && rating.IsRated && rating.Stars > highestStars)
                highestStars = rating.Stars;
        }
        return highestStars;
    }

    internal static WorldUniqueEquipmentAcquisitionGateResult Evaluate(
        StringName itemId,
        PartyState partyState,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions,
        IReadOnlyDictionary<StringName, QuestDefinition> questDefinitions = null,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates = null
    )
    {
        int actualRank = GetMainCharacterHighestProfessionRank(partyState);
        int completedStars = GetHighestCompletedQuestDangerStars(
            partyState,
            questDefinitions,
            enemyTemplates
        );
        if (gearSetDefinitions == null)
        {
            return new WorldUniqueEquipmentAcquisitionGateResult(
                false,
                0,
                actualRank,
                0,
                completedStars,
                false
            );
        }
        int requiredRank = ResolveRequiredRank(itemId, gearSetDefinitions);
        int requiredStars = ResolveRequiredQuestDangerStarsForRank(requiredRank);
        bool rankSatisfied = requiredRank <= 0 || actualRank >= requiredRank;
        bool questSatisfied = requiredStars > 0 && completedStars >= requiredStars;
        return new WorldUniqueEquipmentAcquisitionGateResult(
            rankSatisfied || questSatisfied,
            requiredRank,
            actualRank,
            requiredStars,
            completedStars,
            !rankSatisfied && questSatisfied
        );
    }

    public static IReadOnlyDictionary<StringName, int> ComputeOwnedSetPieceCounts(
        PartyState partyState,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions
    )
    {
        var counts = new Dictionary<StringName, int>();
        if (partyState == null || gearSetDefinitions == null)
            return new ReadOnlyDictionary<StringName, int>(counts);

        var ownedItemIds = new HashSet<StringName>();
        if (partyState.warehouse_state != null)
        {
            foreach (
                EquipmentInstanceState instance in partyState.warehouse_state.GetNonEmptyEquipmentInstancesTyped()
            )
            {
                StringName itemId = ProgressionDataUtils.to_string_name(instance?.item_id);
                if (itemId != "")
                    ownedItemIds.Add(itemId);
            }
        }

        List<PartyMemberState> members = partyState.GetMemberStates();
        if (members != null)
        {
            foreach (PartyMemberState member in members)
            {
                EquipmentState equipmentState = member?.equipment_state;
                if (equipmentState == null)
                    continue;
                foreach (StringName entrySlotId in equipmentState.GetEntrySlotIdsTyped())
                {
                    StringName equippedItemId = ProgressionDataUtils.to_string_name(
                        equipmentState.GetEquippedItemId(entrySlotId)
                    );
                    if (equippedItemId != "")
                        ownedItemIds.Add(equippedItemId);
                }
            }
        }

        if (ownedItemIds.Count == 0)
            return new ReadOnlyDictionary<StringName, int>(counts);

        foreach (GearSetDefinition gearSet in gearSetDefinitions.Values)
        {
            if (gearSet == null || gearSet.GearSetId == "")
                continue;
            var countedInSet = new HashSet<StringName>();
            foreach (StringName memberItemId in gearSet.MemberItemIds)
            {
                StringName normalizedMemberId = ProgressionDataUtils.to_string_name(memberItemId);
                if (normalizedMemberId != "" && ownedItemIds.Contains(normalizedMemberId))
                    countedInSet.Add(normalizedMemberId);
            }
            if (countedInSet.Count > 0)
                counts[gearSet.GearSetId] = countedInSet.Count;
        }
        return new ReadOnlyDictionary<StringName, int>(counts);
    }

    public static int ComputeSelectionWeight(
        StringName itemId,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions,
        IReadOnlyDictionary<StringName, int> ownedSetPieceCounts
    )
    {
        if (gearSetDefinitions == null || ownedSetPieceCounts == null)
            return 1;
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (normalizedItemId == "")
            return 1;

        GearSetDefinition owningSet = null;
        foreach (GearSetDefinition set in gearSetDefinitions.Values)
        {
            if (set != null && ContainsMember(set.MemberItemIds, normalizedItemId))
            {
                owningSet = set;
                break;
            }
        }
        if (
            owningSet == null
            || owningSet.GearSetId == ""
            || !ownedSetPieceCounts.TryGetValue(owningSet.GearSetId, out int owned)
            || owned <= 0
        )
        {
            return 1;
        }

        int totalMembers = Math.Max(owningSet.MemberItemIds.Count, 1);
        int progressPercent = Math.Clamp((owned * 100) / totalMembers, 1, 99);
        return 1 + (progressPercent * progressPercent) / 25;
    }

    internal static int ResolveBattleRandomDropChancePercent(
        PartyState partyState,
        IReadOnlyDictionary<StringName, QuestDefinition> questDefinitions = null,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates = null
    )
    {
        int actualRank = GetMainCharacterHighestProfessionRank(partyState);
        int completedStars = GetHighestCompletedQuestDangerStars(
            partyState,
            questDefinitions,
            enemyTemplates
        );
        if (actualRank >= 15 || completedStars >= PinnacleHighDifficultyQuestDangerStars)
            return 12;
        if (actualRank >= 12 || completedStars >= StandardHighDifficultyQuestDangerStars)
            return 10;
        if (actualRank >= 10 || completedStars >= 3)
            return 8;
        return 5;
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
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (normalizedItemId == "")
            return 0;

        int requiredRank = 0;
        foreach (GearSetDefinition gearSet in gearSetDefinitions.Values)
        {
            if (
                gearSet == null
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
