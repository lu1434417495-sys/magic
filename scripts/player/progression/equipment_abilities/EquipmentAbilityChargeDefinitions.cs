using System;
using System.Collections.Generic;
using Godot;

public sealed class EquipmentChargeProfileDefinition
{
    public StringName ProfileId { get; init; } = "";
    public StringName PoolId { get; init; } = "";
    public int Capacity { get; init; }
    public int InitialTokens { get; init; }
    public int MoveMinDistance { get; init; }
    public int MoveCooldownTu { get; init; }
    public StringName IncomingDamageTag { get; init; } = "";
    public bool GainOnHpDamage { get; init; }
    public int AbsorbChanceBasisPoints { get; init; }
    public bool AllowsDischarge { get; init; }
    public int DischargeDiceCount { get; init; }
    public int DischargeDiceSides { get; init; }
    public StringName DischargeDamageTag { get; init; } = "";
}

public sealed class EquipmentMeleeBurstDefinition
{
    public StringName ModifierId { get; init; } = "";
    public StringName DamageTag { get; init; } = "";
    public int DiceCount { get; init; }
    public int DiceSides { get; init; }
    public StringName UsageKey { get; init; } = "";
    public EquipmentAbilityUsagePeriodKind UsagePeriod { get; init; }
    public int MaxUses { get; init; }
}

public sealed class EquipmentDamageResonanceDefinition
{
    public StringName ModifierId { get; init; } = "";
    public StringName ParentDamageTag { get; init; } = "";
    public StringName DamageTag { get; init; } = "";
    public int DiceCount { get; init; }
    public int DiceSides { get; init; }
    public StringName EnvironmentTag { get; init; } = "";
}

public sealed class EquipmentTemporalProfileDefinition
{
    public StringName ProfileId { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public int InitialActionProgress { get; init; }
    public StringName RefillChargePoolId { get; init; } = "";
    public StringName RefillOnSkillId { get; init; } = "";
    public StringName PreparedMoveSkillId { get; init; } = "";
    public int PreparedMoveBonus { get; init; }
    public int MovementCapacityBonus { get; init; }
    public StringName EnvironmentTag { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
    public int DamageAuraRadius { get; init; }
    public int DamageAuraDiceCount { get; init; }
    public int DamageAuraDiceSides { get; init; }
    public StringName DamageAuraTag { get; init; } = "";
    public int DamageAuraIntervalTu { get; init; }
}

public sealed class EquipmentExplorationModifierDefinition
{
    public StringName RequiredTargetCreatureTag { get; init; } = "";
    public StringName ModifierId { get; init; } = "";
    public StringName Kind { get; init; } = "";
    public StringName CheckKind { get; init; } = "";
    public int Bonus { get; init; }
    public StringName EnvironmentTag { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
}

public sealed class EquipmentSaveModifierDefinition
{
    public StringName ModifierId { get; init; } = "";
    public IReadOnlyList<StringName> RequiredDamageTags { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<StringName> RequiredSaveTags { get; init; } = Array.Empty<StringName>();
    public StringName SourceTeamFilter { get; init; } = "";
    public bool GrantAdvantage { get; init; }
    public bool RerollOnFailure { get; init; }
    public int Priority { get; init; }
    public EquipmentAbilityUsagePeriodKind UsagePeriod { get; init; }
    public int MaxUses { get; init; }
}
