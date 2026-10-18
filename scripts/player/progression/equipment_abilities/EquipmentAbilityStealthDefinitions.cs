using System;
using Godot;

public enum EquipmentStealthOperationKind { None, Hide, Invisibility, Search, SuppressSound, ObscurePresence, Smoke }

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
            _ => EquipmentStealthOperationKind.None,
        };
        return value == "none" || kind != EquipmentStealthOperationKind.None;
    }
}

public sealed class EquipmentStealthProfileDefinition
{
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
