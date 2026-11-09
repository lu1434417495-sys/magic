#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentTemporaryHitPointJsonDto
{
    [JsonPropertyName("profile_id")]
    public string ProfileId { get; init; } = "";
    [JsonPropertyName("trigger")]
    public string Trigger { get; init; } = "";
    [JsonPropertyName("radius")]
    public int Radius { get; init; } = 0;
    [JsonPropertyName("max_targets")]
    public int MaxTargets { get; init; } = 0;
    [JsonPropertyName("include_source_first")]
    public bool IncludeSourceFirst { get; init; }
    [JsonPropertyName("source_bound")]
    public bool SourceBound { get; init; }
    [JsonPropertyName("threshold_percent")]
    public int ThresholdPercent { get; init; } = 0;
    [JsonPropertyName("trigger_self_only")]
    public bool TriggerSelfOnly { get; init; } = false;
    [JsonPropertyName("target_max_hp_percent")]
    public int TargetMaxHpPercent { get; init; } = 0;
    [JsonPropertyName("attribute_modifier_id")]
    public string AttributeModifierId { get; init; } = "";
    [JsonPropertyName("attribute_multiplier")]
    public int AttributeMultiplier { get; init; } = 0;
    [JsonPropertyName("attribute_maximum")]
    public int AttributeMaximum { get; init; } = 0;
    [JsonPropertyName("minimum")]
    public int Minimum { get; init; } = 0;
    [JsonPropertyName("maximum")]
    public int Maximum { get; init; } = 0;
    [JsonPropertyName("duration_tu")]
    public int DurationTu { get; init; } = 0;
    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; init; } = "";
    [JsonPropertyName("priority")]
    public int Priority { get; init; } = 0;
    [JsonPropertyName("granted_action_id")]
    public string GrantedActionId { get; init; } = "";
    [JsonPropertyName("granted_selected_target")]
    public bool GrantedSelectedTarget { get; init; }
    [JsonPropertyName("fatal_intercept_id")]
    public string FatalInterceptId { get; init; } = "";
    [JsonPropertyName("usage_key")]
    public string UsageKey { get; init; } = "";
    [JsonPropertyName("usage_period")]
    public string UsagePeriod { get; init; } = "";
    [JsonPropertyName("max_uses")]
    public int MaxUses { get; init; } = 0;
    [JsonPropertyName("per_battle_scope_id")]
    public string PerBattleScopeId { get; init; } = "";
}

internal sealed class EquipmentTemporaryHitPointImportModel
{
    internal string profile_id { get; init; } = "";
    internal string trigger { get; init; } = "";
    internal int radius { get; init; } = 0;
    internal int max_targets { get; init; } = 0;
    internal bool include_source_first { get; init; }
    internal bool source_bound { get; init; }
    internal int threshold_percent { get; init; } = 0;
    internal bool trigger_self_only { get; init; } = false;
    internal int target_max_hp_percent { get; init; } = 0;
    internal string attribute_modifier_id { get; init; } = "";
    internal int attribute_multiplier { get; init; } = 0;
    internal int attribute_maximum { get; init; } = 0;
    internal int minimum { get; init; } = 0;
    internal int maximum { get; init; } = 0;
    internal int duration_tu { get; init; } = 0;
    internal string replacement_group_id { get; init; } = "";
    internal int priority { get; init; } = 0;
    internal string granted_action_id { get; init; } = "";
    internal bool granted_selected_target { get; init; }
    internal string fatal_intercept_id { get; init; } = "";
    internal string usage_key { get; init; } = "";
    internal string usage_period { get; init; } = "";
    internal int max_uses { get; init; } = 0;
    internal string per_battle_scope_id { get; init; } = "";
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentTemporaryHitPointImportModel FromDto(EquipmentTemporaryHitPointJsonDto v) => new()
    {
        profile_id = v.ProfileId ?? "",
        trigger = v.Trigger ?? "",
        radius = v.Radius,
        max_targets = v.MaxTargets,
        include_source_first = v.IncludeSourceFirst,
        source_bound = v.SourceBound,
        threshold_percent = v.ThresholdPercent,
        trigger_self_only = v.TriggerSelfOnly,
        target_max_hp_percent = v.TargetMaxHpPercent,
        attribute_modifier_id = v.AttributeModifierId ?? "",
        attribute_multiplier = v.AttributeMultiplier,
        attribute_maximum = v.AttributeMaximum,
        minimum = v.Minimum,
        maximum = v.Maximum,
        duration_tu = v.DurationTu,
        replacement_group_id = v.ReplacementGroupId ?? "",
        priority = v.Priority,
        granted_action_id = v.GrantedActionId ?? "",
        granted_selected_target = v.GrantedSelectedTarget,
        fatal_intercept_id = v.FatalInterceptId ?? "",
        usage_key = v.UsageKey ?? "",
        usage_period = v.UsagePeriod ?? "",
        max_uses = v.MaxUses,
        per_battle_scope_id = v.PerBattleScopeId ?? "",
    };
    private static EquipmentTemporaryHitPointJsonDto ToDto(EquipmentTemporaryHitPointImportModel v) => new()
    {
        ProfileId = v.profile_id,
        Trigger = v.trigger,
        Radius = v.radius,
        MaxTargets = v.max_targets,
        IncludeSourceFirst = v.include_source_first,
        SourceBound = v.source_bound,
        ThresholdPercent = v.threshold_percent,
        TriggerSelfOnly = v.trigger_self_only,
        TargetMaxHpPercent = v.target_max_hp_percent,
        AttributeModifierId = v.attribute_modifier_id,
        AttributeMultiplier = v.attribute_multiplier,
        AttributeMaximum = v.attribute_maximum,
        Minimum = v.minimum,
        Maximum = v.maximum,
        DurationTu = v.duration_tu,
        ReplacementGroupId = v.replacement_group_id,
        Priority = v.priority,
        GrantedActionId = v.granted_action_id,
        GrantedSelectedTarget = v.granted_selected_target,
        FatalInterceptId = v.fatal_intercept_id,
        UsageKey = v.usage_key,
        UsagePeriod = v.usage_period,
        MaxUses = v.max_uses,
        PerBattleScopeId = v.per_battle_scope_id,
    };
}
