using System;
using System.Collections.Generic;
using Godot;

public enum EquipmentDefenseProfileKind
{
    AdjacentArmorClass,
    RangedWeaponArmorClass,
    StationaryDefense,
    ControlImmunity,
    ControlSaveBonus,
    CriticalDowngrade,
    PreparedGuard,
    FortressForm,
    CoverInterception,
    DamageRedirect,
    TemporaryAllyDefense,
    TemporaryAllyRally,
    LowHpRecovery,
}

public enum EquipmentDefenseTeamFilterKind
{
    Ally,
    Enemy,
}

public abstract record EquipmentDefenseProfileDefinition
{
    public StringName ProfileId { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
    public int ReplacementPriority { get; init; }
    public abstract EquipmentDefenseProfileKind Kind { get; }
}

public sealed record EquipmentAdjacentArmorClassDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.AdjacentArmorClass;
    public EquipmentDefenseTeamFilterKind TeamFilter { get; init; }
    public int Radius { get; init; }
    public int MinUnitCount { get; init; }
    public int MaxUnitCount { get; init; }
    public int BonusPerUnit { get; init; }
    public int MaximumBonus { get; init; }
}

public sealed record EquipmentRangedWeaponArmorClassDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.RangedWeaponArmorClass;
    public int ArmorClassBonus { get; init; }
}

public sealed record EquipmentStationaryDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.StationaryDefense;
    public int ArmorClassBonus { get; init; }
    public bool ForcedMoveImmune { get; init; }
    public bool ProneImmune { get; init; }
}

public sealed record EquipmentControlImmunityDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.ControlImmunity;
    public bool ForcedMoveImmune { get; init; }
    public bool ProneImmune { get; init; }
    public bool ShoveOnly { get; init; }
}

public sealed record EquipmentControlSaveBonusDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.ControlSaveBonus;
    public int Bonus { get; init; }
    public bool ForcedMove { get; init; }
    public bool Prone { get; init; }
}

public sealed record EquipmentCriticalDowngradeDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.CriticalDowngrade;
    public int ChanceBasisPoints { get; init; }
}

public sealed record EquipmentPreparedGuardDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.PreparedGuard;
    public StringName ActivationSkillId { get; init; } = "";
    public int SelfReductionBasisPoints { get; init; }
    public int AllyReductionBasisPoints { get; init; }
    public int AllyRadius { get; init; }
    public int MaxAllies { get; init; }
    public bool FrontOnly { get; init; }
    public bool MeleeOnly { get; init; }
    public StringName OpportunityGroupId { get; init; } = "";
    public int CooldownTu { get; init; }
}

public sealed record EquipmentFortressFormDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.FortressForm;
    public StringName ActivationSkillId { get; init; } = "";
    public StringName AuraReplacementGroupId { get; init; } = "";
    public int DurationTu { get; init; }
    public int AuraRadius { get; init; }
    public int AllyArmorClassBonus { get; init; }
    public bool ForcedMoveImmune { get; init; }
    public bool ProneImmune { get; init; }
    public int AutoGuardIntervalTu { get; init; }
    public int SelfReductionBasisPoints { get; init; }
    public int AllyReductionBasisPoints { get; init; }
    public int MaxAllies { get; init; }
    public bool FrontOnly { get; init; }
    public int CriticalDowngradeChanceBasisPoints { get; init; }
}

public sealed record EquipmentCoverInterceptionDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.CoverInterception;
    public StringName ActivationSkillId { get; init; } = "";
    public int TargetRadius { get; init; }
    public bool CancelDirectHit { get; init; }
}

public sealed record EquipmentDamageRedirectDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.DamageRedirect;
    public StringName ActivationSkillId { get; init; } = "";
    public int TargetRadius { get; init; }
    public int AttackBonusOnHpLoss { get; init; }
}

public sealed record EquipmentTemporaryAllyDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.TemporaryAllyDefense;
    public StringName ActivationSkillId { get; init; } = "";
    public StringName StatusId { get; init; } = "";
    public int Radius { get; init; }
    public int DurationTu { get; init; }
    public int ArmorClassBonus { get; init; }
    public bool ForcedMoveImmune { get; init; }
    public bool ProneImmune { get; init; }
    public bool ShoveOnly { get; init; }
    public bool IncludeSource { get; init; }
    public bool SingleTarget { get; init; }
    public bool SourceBound { get; init; }
    public IReadOnlyList<StringName> ClearStatusIds { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<StringName> StatusImmunityIds { get; init; } = Array.Empty<StringName>();
    public int MovementCapacityBonus { get; init; }
    public bool OpportunityAttackImmunity { get; init; }
}

public sealed record EquipmentTemporaryAllyRallyDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.TemporaryAllyRally;
    public StringName ActivationSkillId { get; init; } = "";
    public StringName StatusId { get; init; } = "";
    public int Radius { get; init; }
    public int DurationTu { get; init; }
    public int AttackBonus { get; init; }
    public int SaveBonus { get; init; }
}

public sealed record EquipmentLowHpRecoveryDefenseDefinition : EquipmentDefenseProfileDefinition
{
    public override EquipmentDefenseProfileKind Kind => EquipmentDefenseProfileKind.LowHpRecovery;
    public int ThresholdPercent { get; init; }
    public DiceExpressionDefinition RecoveryDice { get; init; }
    public StringName UsagePeriodKind { get; init; } = "";
    public int MaxUsesPerPeriod { get; init; }
    public StringName UsageKey { get; init; } = "";
    public bool ExternalPositiveDamageOnly { get; init; }
    public bool RequireSurviving { get; init; }
}

internal static class EquipmentDefenseProfileRules
{
    internal static bool TryParseTeamFilter(string value, out EquipmentDefenseTeamFilterKind kind)
    {
        switch (value)
        {
            case "ally":
                kind = EquipmentDefenseTeamFilterKind.Ally;
                return true;
            case "enemy":
                kind = EquipmentDefenseTeamFilterKind.Enemy;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
