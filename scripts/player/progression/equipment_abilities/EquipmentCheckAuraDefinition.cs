using System;
using System.Collections.Generic;
using Godot;

/// <summary>Dynamic grouped check, defense and main-direct-damage benefits queried at the beneficiary's position.</summary>
public sealed class EquipmentCheckAuraDefinition
{
    public StringName AuraId { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
    public int Radius { get; init; }
    public bool SelfOnly { get; init; }
    public bool ExcludeSourceUnit { get; init; }
    public int AttackBonus { get; init; }
    public int SaveBonus { get; init; }
    public int ArmorClassBonus { get; init; }
    public int DamageReduction { get; init; }
    public bool RequireLineOfSight { get; init; }
    public bool RequireStationary { get; init; }
    public bool AttackTargetLowerCr { get; init; }
    public int HostileArmorClassPenalty { get; init; }
    public int HostileAttackPenalty { get; init; }
    public bool HostileTargetLowerCr { get; init; }
    public StringName EnvironmentTag { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public IReadOnlyList<StringName> AttackTargetCreatureTags { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<StringName> HostileCreatureTags { get; init; } = Array.Empty<StringName>();
    /// <summary>Empty matches every main direct damage tag; non-main origins never benefit.</summary>
    public IReadOnlyList<StringName> DamageTags { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<StringName> SaveTags { get; init; } = Array.Empty<StringName>();
}
