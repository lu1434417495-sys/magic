using System.Collections.Generic;
using Godot;

public sealed class RacialGrowthStageDefinition
{
    public RacialGrowthStageDefinition(
        StringName stageId,
        string displayName,
        int minimumPoints,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers
    )
    {
        StageId = stageId;
        DisplayName = IdentityDefinitionProjection.CopyString(
            displayName,
            "RacialGrowthStageDefinition.DisplayName"
        );
        MinimumPoints = minimumPoints;
        AttributeModifiers = IdentityDefinitionProjection.FreezeList(
            attributeModifiers,
            "RacialGrowthStageDefinition.AttributeModifiers"
        );
    }

    public StringName StageId { get; }
    public string DisplayName { get; }
    public int MinimumPoints { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
}
