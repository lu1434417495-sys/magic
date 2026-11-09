using System;
using System.Collections.Generic;
using Godot;

public enum EquipmentBattleResourceActionKind
{
    Gain,
    TemporaryHitPoints,
    MovementPreparation,
    Damage,
    Overdrive,
}

public sealed class EquipmentBattleResourceActionDefinition
{
    public StringName GrantedActionId { get; init; } = "";
    public EquipmentBattleResourceActionKind Kind { get; init; }
    public StringName RequiredTraitId { get; init; } = "";
    public int ResourceCost { get; init; }
    public int GainAmount { get; init; }
    public int CooldownTu { get; init; }
    public StringName UpgradeRequiredTraitId { get; init; } = "";
    public int Amount { get; init; }
    public int UpgradeAmount { get; init; }
    public int DurationTu { get; init; }
    public int Range { get; init; }
    public int UpgradeRange { get; init; }
    public int MoveBonus { get; init; }
}

public sealed class EquipmentBattleResourceProfileDefinition
{
    public StringName ProfileId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public StringName GearSetId { get; init; } = "";
    public StringName PoolId { get; init; } = "";
    public int Capacity { get; init; }
    public int InitialAmount { get; init; }
    public int GainAmount { get; init; }
    public int GainCooldownTu { get; init; }
    public StringName FormRequiredTraitId { get; init; } = "";
    public StringName FormStatusId { get; init; } = "";
    public int FormDurationTu { get; init; }
    public int CoolingDurationTu { get; init; }
    public int FormCostReduction { get; init; }
    public int MinimumCost { get; init; }
    public int FormTempHp { get; init; }
    public int FormArmorClassBonus { get; init; }
    public int FormAttackBonus { get; init; }
    public StringName FormStatusImmunityId { get; init; } = "";
    public IReadOnlyList<EquipmentBattleResourceActionDefinition> Actions { get; init; } = Array.Empty<EquipmentBattleResourceActionDefinition>();
}

public sealed class EquipmentNormalWeaponHitBonusDefinition
{
    public StringName ProfileId { get; init; } = "";
    public int Priority { get; init; }
    public int DiceCount { get; init; }
    public int DiceSides { get; init; }
    public StringName DamageTag { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public StringName RequiredTraitId { get; init; } = "";
    public bool RangedOnly { get; init; } = false;
    // Profiles opt in to fixed-arrow hits; existing weapon-hit profiles keep requiring W.
    public bool RequireWeaponDice { get; init; } = true;
    public StringName ReplacementGroupId { get; init; } = "";
    public int MinimumHeightAdvantage { get; init; } = 0;
    // Complete high-ground dice count, replacing DiceCount rather than adding to it.
    public int HighGroundDiceCount { get; init; } = 0;
    public StringName MarkLogicalGroupId { get; init; } = "";
    public int MarkedBonusDiceCount { get; init; } = 0;
}
