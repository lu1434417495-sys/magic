#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

internal enum CombatAccuracyModifierStackModeImportKind
{
    Add,
    Exclusive,
    Max,
    Min,
}

internal enum CombatAccuracyModifierCoverageModeImportKind
{
    Endpoint,
    AttackRay,
}

internal enum CombatAccuracyModifierDeliveryFilterImportKind
{
    Any,
    RangedAttack,
}

internal enum CombatAccuracyModifierApplyTargetImportKind
{
    AttackRoll,
    AttackAdvantage,
    AttackDisadvantage,
}

internal enum CombatAccuracyModifierTargetTeamFilterImportKind
{
    Self,
    Ally,
    Enemy,
    Any,
}

internal sealed record CombatAccuracyModifierImportModel(
    CombatAccuracyModifierCoverageModeImportKind CoverageMode,
    CombatAccuracyModifierDeliveryFilterImportKind AttackDeliveryFilter,
    CombatAccuracyModifierApplyTargetImportKind AppliesTo,
    SkillImportStringName StackKey,
    CombatAccuracyModifierStackModeImportKind StackMode,
    CombatAccuracyModifierTargetTeamFilterImportKind TargetTeamFilter,
    string Label
);

internal static class SkillAccuracyModifierImportValueRules
{
    internal static bool TryStackMode(string? value, out CombatAccuracyModifierStackModeImportKind result) =>
        value switch
        {
            "add" => Set(CombatAccuracyModifierStackModeImportKind.Add, out result),
            "exclusive" => Set(CombatAccuracyModifierStackModeImportKind.Exclusive, out result),
            "max" => Set(CombatAccuracyModifierStackModeImportKind.Max, out result),
            "min" => Set(CombatAccuracyModifierStackModeImportKind.Min, out result),
            _ => Fail(out result),
        };

    internal static bool TryCoverageMode(string? value, out CombatAccuracyModifierCoverageModeImportKind result) =>
        value switch
        {
            "endpoint" => Set(CombatAccuracyModifierCoverageModeImportKind.Endpoint, out result),
            "attack_ray" => Set(CombatAccuracyModifierCoverageModeImportKind.AttackRay, out result),
            _ => Fail(out result),
        };

    internal static bool TryDeliveryFilter(string? value, out CombatAccuracyModifierDeliveryFilterImportKind result) =>
        value switch
        {
            "any" => Set(CombatAccuracyModifierDeliveryFilterImportKind.Any, out result),
            "ranged_attack" => Set(CombatAccuracyModifierDeliveryFilterImportKind.RangedAttack, out result),
            _ => Fail(out result),
        };

    internal static bool TryApplyTarget(string? value, out CombatAccuracyModifierApplyTargetImportKind result) =>
        value switch
        {
            "attack_roll" => Set(CombatAccuracyModifierApplyTargetImportKind.AttackRoll, out result),
            "attack_advantage" => Set(CombatAccuracyModifierApplyTargetImportKind.AttackAdvantage, out result),
            "attack_disadvantage" => Set(CombatAccuracyModifierApplyTargetImportKind.AttackDisadvantage, out result),
            _ => Fail(out result),
        };

    internal static bool TryTargetTeamFilter(string? value, out CombatAccuracyModifierTargetTeamFilterImportKind result) =>
        value switch
        {
            "self" => Set(CombatAccuracyModifierTargetTeamFilterImportKind.Self, out result),
            "ally" => Set(CombatAccuracyModifierTargetTeamFilterImportKind.Ally, out result),
            "enemy" => Set(CombatAccuracyModifierTargetTeamFilterImportKind.Enemy, out result),
            "any" => Set(CombatAccuracyModifierTargetTeamFilterImportKind.Any, out result),
            _ => Fail(out result),
        };

    internal static string GetWireValue(CombatAccuracyModifierStackModeImportKind value) => value switch
    {
        CombatAccuracyModifierStackModeImportKind.Add => "add",
        CombatAccuracyModifierStackModeImportKind.Exclusive => "exclusive",
        CombatAccuracyModifierStackModeImportKind.Max => "max",
        CombatAccuracyModifierStackModeImportKind.Min => "min",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatAccuracyModifierCoverageModeImportKind value) => value switch
    {
        CombatAccuracyModifierCoverageModeImportKind.Endpoint => "endpoint",
        CombatAccuracyModifierCoverageModeImportKind.AttackRay => "attack_ray",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatAccuracyModifierDeliveryFilterImportKind value) => value switch
    {
        CombatAccuracyModifierDeliveryFilterImportKind.Any => "any",
        CombatAccuracyModifierDeliveryFilterImportKind.RangedAttack => "ranged_attack",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatAccuracyModifierApplyTargetImportKind value) => value switch
    {
        CombatAccuracyModifierApplyTargetImportKind.AttackRoll => "attack_roll",
        CombatAccuracyModifierApplyTargetImportKind.AttackAdvantage => "attack_advantage",
        CombatAccuracyModifierApplyTargetImportKind.AttackDisadvantage => "attack_disadvantage",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatAccuracyModifierTargetTeamFilterImportKind value) => value switch
    {
        CombatAccuracyModifierTargetTeamFilterImportKind.Self => "self",
        CombatAccuracyModifierTargetTeamFilterImportKind.Ally => "ally",
        CombatAccuracyModifierTargetTeamFilterImportKind.Enemy => "enemy",
        CombatAccuracyModifierTargetTeamFilterImportKind.Any => "any",
        _ => throw Unknown(value),
    };

    private static ArgumentOutOfRangeException Unknown<T>(T value) where T : struct =>
        new(nameof(value), value, "Unregistered accuracy-modifier import enum value.");

    private static bool Set<T>(T value, out T result) where T : struct
    {
        result = value;
        return true;
    }

    private static bool Fail<T>(out T result) where T : struct
    {
        result = default;
        return false;
    }
}

internal sealed class CombatAccuracyModifierStackModeSchemaValues : CombatEffectSchemaValues
{
    internal CombatAccuracyModifierStackModeSchemaValues() : base("add", "exclusive", "max", "min") { }
}

internal sealed class CombatAccuracyModifierCoverageModeSchemaValues : CombatEffectSchemaValues
{
    internal CombatAccuracyModifierCoverageModeSchemaValues() : base("endpoint", "attack_ray") { }
}

internal sealed class CombatAccuracyModifierDeliveryFilterSchemaValues : CombatEffectSchemaValues
{
    internal CombatAccuracyModifierDeliveryFilterSchemaValues() : base("any", "ranged_attack") { }
}

internal sealed class CombatAccuracyModifierApplyTargetSchemaValues : CombatEffectSchemaValues
{
    internal CombatAccuracyModifierApplyTargetSchemaValues() : base("attack_roll", "attack_advantage", "attack_disadvantage") { }
}

internal sealed class CombatAccuracyModifierTargetTeamFilterSchemaValues : CombatEffectSchemaValues
{
    internal CombatAccuracyModifierTargetTeamFilterSchemaValues() : base("self", "ally", "enemy", "any") { }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class CombatAccuracyModifierJsonDto
{
    private string? _coverageMode;
    private string? _attackDeliveryFilter;
    private string? _appliesTo;
    private string? _stackKey;
    private string? _stackMode;
    private string? _targetTeamFilter;
    private string? _label;

    [ContentJsonSchemaStableStringValues(typeof(CombatAccuracyModifierCoverageModeSchemaValues))]
    [JsonPropertyName("coverage_mode")]
    public string CoverageMode
    { get => _coverageMode ?? "endpoint"; init => _coverageMode = value; }

    [ContentJsonSchemaStableStringValues(typeof(CombatAccuracyModifierDeliveryFilterSchemaValues))]
    [JsonPropertyName("attack_delivery_filter")]
    public string AttackDeliveryFilter
    { get => _attackDeliveryFilter ?? "any"; init => _attackDeliveryFilter = value; }

    [ContentJsonSchemaStableStringValues(typeof(CombatAccuracyModifierApplyTargetSchemaValues))]
    [JsonPropertyName("applies_to")]
    public string AppliesTo
    { get => _appliesTo ?? "attack_roll"; init => _appliesTo = value; }

    [JsonPropertyName("stack_key")]
    public string StackKey { get => _stackKey ?? ""; init => _stackKey = value; }

    [ContentJsonSchemaStableStringValues(typeof(CombatAccuracyModifierStackModeSchemaValues))]
    [JsonPropertyName("stack_mode")]
    public string StackMode { get => _stackMode ?? "add"; init => _stackMode = value; }

    [ContentJsonSchemaStableStringValues(typeof(CombatAccuracyModifierTargetTeamFilterSchemaValues))]
    [JsonPropertyName("target_team_filter")]
    public string TargetTeamFilter
    { get => _targetTeamFilter ?? "any"; init => _targetTeamFilter = value; }

    [JsonPropertyName("label")]
    public string Label { get => _label ?? ""; init => _label = value; }
}

internal sealed partial class CombatEffectJsonDto
{
    [JsonPropertyName("accuracy_modifier")]
    public CombatAccuracyModifierJsonDto? AccuracyModifier { get; init; }
}

internal sealed partial class CombatEffectImportModel
{
    internal CombatAccuracyModifierImportModel? AccuracyModifier { get; init; }
}

internal static partial class SkillJsonImportParser
{
    private static CombatAccuracyModifierImportModel? NormalizeAccuracyModifier(
        CombatAccuracyModifierJsonDto? value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        if (value == null)
            return null;

        return new CombatAccuracyModifierImportModel(
            Closed<CombatAccuracyModifierCoverageModeImportKind>(value.CoverageMode, SkillAccuracyModifierImportValueRules.TryCoverageMode, context, $"{pointer}/coverage_mode", diagnostics),
            Closed<CombatAccuracyModifierDeliveryFilterImportKind>(value.AttackDeliveryFilter, SkillAccuracyModifierImportValueRules.TryDeliveryFilter, context, $"{pointer}/attack_delivery_filter", diagnostics),
            Closed<CombatAccuracyModifierApplyTargetImportKind>(value.AppliesTo, SkillAccuracyModifierImportValueRules.TryApplyTarget, context, $"{pointer}/applies_to", diagnostics),
            Name(value.StackKey, context, $"{pointer}/stack_key", diagnostics),
            Closed<CombatAccuracyModifierStackModeImportKind>(value.StackMode, SkillAccuracyModifierImportValueRules.TryStackMode, context, $"{pointer}/stack_mode", diagnostics),
            Closed<CombatAccuracyModifierTargetTeamFilterImportKind>(value.TargetTeamFilter, SkillAccuracyModifierImportValueRules.TryTargetTeamFilter, context, $"{pointer}/target_team_filter", diagnostics),
            value.Label ?? ""
        );
    }
}
