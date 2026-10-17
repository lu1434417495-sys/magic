using System.Collections.Generic;
using Godot;

public sealed class RacialGrowthStageDefinition
{
    public RacialGrowthStageDefinition(
        StringName stageId,
        string displayName,
        int minimumPoints,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers,
        int? racialHitDieCount = null
    )
    {
        StageId = stageId;
        DisplayName = IdentityDefinitionProjection.CopyString(
            displayName,
            "RacialGrowthStageDefinition.DisplayName"
        );
        MinimumPoints = minimumPoints;
        RacialHitDieCount = racialHitDieCount;
        AttributeModifiers = IdentityDefinitionProjection.FreezeList(
            attributeModifiers,
            "RacialGrowthStageDefinition.AttributeModifiers"
        );
    }

    public StringName StageId { get; }
    public string DisplayName { get; }
    public int MinimumPoints { get; }
    public int? RacialHitDieCount { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
}
