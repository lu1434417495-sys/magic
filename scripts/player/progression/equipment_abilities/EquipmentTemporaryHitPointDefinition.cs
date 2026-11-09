using System;
using System.Collections.Generic;
using Godot;

public enum EquipmentTemporaryHitPointTriggerKind { DamageThreshold, GrantedAction, FatalIntercept }

public sealed class EquipmentTemporaryHitPointDefinition
{
    public StringName ProfileId { get; init; } = "";
    public EquipmentTemporaryHitPointTriggerKind Trigger { get; init; }
    public int Radius { get; init; }
    public int MaxTargets { get; init; }
    public bool IncludeSourceFirst { get; init; }
    public bool SourceBound { get; init; }
    public int ThresholdPercent { get; init; }
    public bool TriggerSelfOnly { get; init; }
    public int TargetMaxHpPercent { get; init; }
    public StringName AttributeModifierId { get; init; } = "";
    public int AttributeMultiplier { get; init; }
    public int AttributeMaximum { get; init; }
    public int Minimum { get; init; }
    public int Maximum { get; init; }
    public int DurationTu { get; init; }
    public StringName ReplacementGroupId { get; init; } = "";
    public int Priority { get; init; }
    public StringName GrantedActionId { get; init; } = "";
    public bool GrantedSelectedTarget { get; init; }
    public StringName FatalInterceptId { get; init; } = "";
    public StringName UsageKey { get; init; } = "";
    public EquipmentAbilityUsagePeriodKind UsagePeriod { get; init; }
    public int MaxUses { get; init; }
    public StringName PerBattleScopeId { get; init; } = "";
}
