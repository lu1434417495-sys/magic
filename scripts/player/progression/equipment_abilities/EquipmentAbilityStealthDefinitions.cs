using System;
using Godot;

public enum EquipmentStealthOperationKind { None, Hide, Invisibility, Search, SuppressSound, ObscurePresence, Smoke, SeeInvisible, SmokeHide, BonusStep }

internal static class EquipmentStealthOperationKinds
{
    internal static bool TryParse(string value, out EquipmentStealthOperationKind kind)
    {
        kind = value switch
        {
            "hide" => EquipmentStealthOperationKind.Hide,
            "invisibility" => EquipmentStealthOperationKind.Invisibility,
            "search" => EquipmentStealthOperationKind.Search,
            "suppress_sound" => EquipmentStealthOperationKind.SuppressSound,
            "obscure_presence" => EquipmentStealthOperationKind.ObscurePresence,
            "smoke" => EquipmentStealthOperationKind.Smoke,
            "see_invisible" => EquipmentStealthOperationKind.SeeInvisible,
            "smoke_hide" => EquipmentStealthOperationKind.SmokeHide,
            "bonus_step" => EquipmentStealthOperationKind.BonusStep,
            _ => EquipmentStealthOperationKind.None,
        };
        return value == "none" || kind != EquipmentStealthOperationKind.None;
    }
}

public sealed class EquipmentBonusStepDefinition
{
    public int MaxDistance { get; init; }
    public int CooldownTu { get; init; }
    public int SmokeRadius { get; init; }
    public int SmokeDurationTu { get; init; }
    public StringName SmokeGroupId { get; init; } = "";
    public StringName SmokeSubgroupId { get; init; } = "";
}

public sealed class EquipmentStealthProfileDefinition
{
    public int SmokeDurationTu { get; init; } = 0;
    public StringName SmokeGroupId { get; init; } = "";
    public StringName SmokeSubgroupId { get; init; } = "";
    public StringName IgnoreOwnSmokeGroupId { get; init; } = "";
    public EquipmentBonusStepDefinition BonusStep { get; init; }
    public StringName ProfileId { get; init; } = "";
    public StringName SkillId { get; init; } = "";
    public StringName RequiredStatusId { get; init; } = "";
    public EquipmentStealthOperationKind Operation { get; init; }
    public int DurationTu { get; init; } = 0;
    public int Radius { get; init; } = 0;
    public StringName EffectGroupId { get; init; } = "";
    public int PerceptionPenalty { get; init; } = 0;
    public bool EndsAfterNextAction { get; init; } = false;
    public bool PreserveConcealment { get; init; } = false;
    public bool OncePerAcceptedAction { get; init; } = false;
    public StringName UsageGroupId { get; init; } = "";
    public bool BlockWhileEffectActive { get; init; } = false;
    public int ApCostOverride { get; init; } = -1;
    public bool IgnoreUnitObstacles { get; init; } = false;
    public bool OpportunityAttackImmunity { get; init; } = false;
    public int RearAttackBonus { get; init; } = 0;
    public bool RequireUnawareTarget { get; init; } = false;
    public int TargetHpPercentExclusive { get; init; } = 0;
    public bool OrdinaryExecution { get; init; } = false;
    public bool RequireObservedLanding { get; init; } = false;
}
