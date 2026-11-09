using System;
using System.Collections.Generic;
using Godot;

public enum EquipmentTemporarySkillActionKind { Copy, Study, Review }

public sealed class EquipmentTemporarySkillActionDefinition
{
    public StringName GrantedActionId { get; init; } = "";
    public EquipmentTemporarySkillActionKind Kind { get; init; }
    public StringName SkillId { get; init; } = "";
    public int Level { get; init; }
    public int MaxUses { get; init; }
    public int DurationTu { get; init; }
    public StringName UpgradeRequiredTraitId { get; init; } = "";
    public int UpgradedLevel { get; init; }
    public int UpgradedMaxUses { get; init; }
    public int UpgradedDurationTu { get; init; }
}

public sealed class EquipmentTemporarySkillProfileDefinition
{
    public StringName ProfileId { get; init; } = "";
    public int ObservationRadius { get; init; }
    public int ObservationCapacity { get; init; }
    public StringName ModeGearSetId { get; init; } = "";
    public StringName ModeRequiredTraitId { get; init; } = "";
    public StringName ModeUsageId { get; init; } = "";
    public int ModeMaxPages { get; init; }
    public IReadOnlyList<StringName> AllowedSkillIds { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<EquipmentTemporarySkillActionDefinition> Actions { get; init; } = Array.Empty<EquipmentTemporarySkillActionDefinition>();
}
