#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Godot;

internal sealed record RecruitmentEquipmentDefinition(
    StringName SlotId,
    StringName ItemId
);

internal sealed class RecruitmentCandidateDefinition
{
    internal RecruitmentCandidateDefinition(
        StringName candidateId,
        StringName memberId,
        string displayName,
        string summaryText,
        string detailsText,
        int costGold,
        IReadOnlyList<StringName> availableWorldGenerationIds,
        StringName factionId,
        StringName portraitId,
        StringName controlMode,
        StringName raceId,
        StringName subraceId,
        StringName originId,
        StringName versatilityPick,
        int ageYears,
        StringName ageProfileId,
        StringName naturalAgeStageId,
        StringName effectiveAgeStageId,
        StringName bodySizeCategory,
        int currentMp,
        int storageSpace,
        IReadOnlyDictionary<StringName, int> baseAttributes,
        IReadOnlyList<StringName> skillIds,
        IReadOnlyList<RecruitmentEquipmentDefinition> equipment
    )
    {
        CandidateId = candidateId;
        MemberId = memberId;
        DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
        SummaryText = summaryText ?? throw new ArgumentNullException(nameof(summaryText));
        DetailsText = detailsText ?? throw new ArgumentNullException(nameof(detailsText));
        CostGold = costGold;
        AvailableWorldGenerationIds = Freeze(availableWorldGenerationIds);
        FactionId = factionId;
        PortraitId = portraitId;
        ControlMode = controlMode;
        RaceId = raceId;
        SubraceId = subraceId;
        OriginId = originId;
        VersatilityPick = versatilityPick;
        AgeYears = ageYears;
        AgeProfileId = ageProfileId;
        NaturalAgeStageId = naturalAgeStageId;
        EffectiveAgeStageId = effectiveAgeStageId;
        BodySizeCategory = bodySizeCategory;
        CurrentMp = currentMp;
        StorageSpace = storageSpace;
        BaseAttributes = new ReadOnlyDictionary<StringName, int>(
            new Dictionary<StringName, int>(
                baseAttributes ?? new Dictionary<StringName, int>()
            )
        );
        SkillIds = Freeze(skillIds);
        Equipment = Freeze(equipment);
    }

    internal StringName CandidateId { get; }
    internal StringName MemberId { get; }
    internal string DisplayName { get; }
    internal string SummaryText { get; }
    internal string DetailsText { get; }
    internal int CostGold { get; }
    internal IReadOnlyList<StringName> AvailableWorldGenerationIds { get; }
    internal StringName FactionId { get; }
    internal StringName PortraitId { get; }
    internal StringName ControlMode { get; }
    internal StringName RaceId { get; }
    internal StringName SubraceId { get; }
    internal StringName OriginId { get; }
    internal StringName VersatilityPick { get; }
    internal int AgeYears { get; }
    internal StringName AgeProfileId { get; }
    internal StringName NaturalAgeStageId { get; }
    internal StringName EffectiveAgeStageId { get; }
    internal StringName BodySizeCategory { get; }
    internal int CurrentMp { get; }
    internal int StorageSpace { get; }
    internal IReadOnlyDictionary<StringName, int> BaseAttributes { get; }
    internal IReadOnlyList<StringName> SkillIds { get; }
    internal IReadOnlyList<RecruitmentEquipmentDefinition> Equipment { get; }

    internal bool IsAvailableInWorld(StringName worldGenerationId) =>
        worldGenerationId != (StringName)""
        && AvailableWorldGenerationIds.Contains(worldGenerationId);

    private static IReadOnlyList<T> Freeze<T>(IReadOnlyList<T>? values) =>
        Array.AsReadOnly((values ?? Array.Empty<T>()).ToArray());
}
