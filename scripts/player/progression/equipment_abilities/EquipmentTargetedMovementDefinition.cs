using Godot;

public sealed class PrepareTargetedMovementActionPayloadDefinition : EquipmentAbilityActionPayloadDefinition
{
    public StringName ReplacementGroupId { get; init; } = "";
    public int DurationTu { get; init; }
    public int ActorRadius { get; init; }
    public int MaxOtherAllies { get; init; }
    public bool IncludeSource { get; init; }
    public bool RequireRecipient { get; init; }
    public int MaxDistance { get; init; }
    public int EnhancedMaxDistance { get; init; }
    public StringName EnhancementStatusId { get; init; } = "";
    public StringName RequiredSourceTraitId { get; init; } = "";
}
