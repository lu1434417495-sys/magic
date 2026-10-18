using System;
using System.Collections.Generic;
using Godot;

/// <summary>A dynamic, grouped check bonus queried at the actual beneficiary's position.</summary>
public sealed class EquipmentCheckAuraDefinition
{
    public StringName AuraId { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
    public int Radius { get; init; }
    public bool SelfOnly { get; init; }
    public int AttackBonus { get; init; }
    public int SaveBonus { get; init; }
    public StringName EnvironmentTag { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public IReadOnlyList<StringName> AttackTargetCreatureTags { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<StringName> SaveTags { get; init; } = Array.Empty<StringName>();
}
