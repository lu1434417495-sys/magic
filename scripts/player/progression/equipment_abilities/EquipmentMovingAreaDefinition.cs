using Godot;

/// <summary>
/// Immutable content projection for a battle-local area that follows its equipment holder.
/// The activation freezes every combat value into BattleEquipmentMovingAreaActivationState.
/// </summary>
public sealed class EquipmentMovingAreaDefinition
{
    public StringName AreaId { get; init; } = "";
    public StringName ActivationSkillId { get; init; } = "";
    public StringName RequiredTraitId { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public StringName ActivatedSourceStatusId { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
    public int Priority { get; init; }
    public int Radius { get; init; }
    public int DurationTu { get; init; }
    public int ContactIntervalTu { get; init; }
    public StringName TargetTeamFilter { get; init; } = "enemy";
    public int DamageDiceCount { get; init; }
    public int DamageDiceSides { get; init; }
    public StringName DamageTag { get; init; } = "";
    public bool RequiresSave { get; init; }
    public StringName SaveAbility { get; init; } = "";
    public StringName SaveTag { get; init; } = "";
    public StringName SaveDcMode { get; init; } = "";
    public StringName SaveDcSourceAbility { get; init; } = "";
    public int SaveDcBonus { get; init; }
    public bool HalfDamageOnSaveSuccess { get; init; }
    public bool IgnoreHalfResistance { get; init; }
    public StringName SaveFailureStatusId { get; init; } = "";
    public int SaveFailureStatusDurationTu { get; init; }
    public int MovementCapacityDelta { get; init; }
    public int SourceArmorClassBonus { get; init; }
}
