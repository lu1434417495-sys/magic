#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

internal sealed partial class CombatEffectJsonDto
{
    [JsonPropertyName("damage_nature")] public string DamageNature { get; init; } = "";
    [JsonPropertyName("command_lock_category")] public string CommandLockCategory { get; init; } = "";
    [JsonPropertyName("resource_siphon")] public ResourceSiphonJsonDto? ResourceSiphon { get; init; }
    [JsonPropertyName("spatial_form_upgrade")] public SpatialFormUpgradeJsonDto? SpatialFormUpgrade { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ResourceSiphonJsonDto
{
    [JsonPropertyName("kind"), JsonRequired] public string Kind { get; init; } = "";
    [JsonPropertyName("heal_percent")] public int HealPercent { get; init; }
    [JsonPropertyName("max_heal")] public int MaxHeal { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class SpatialFormUpgradeJsonDto
{
    [JsonPropertyName("group_id"), JsonRequired] public string GroupId { get; init; } = "";
    [JsonPropertyName("dice_count")] public int DiceCount { get; init; }
    [JsonPropertyName("save_dc")] public int SaveDc { get; init; }
    [JsonPropertyName("status_duration_tu")] public int StatusDurationTu { get; init; }
}
internal sealed record ResourceSiphonImportModel(ResourceSiphonKind Kind, int HealPercent, int MaxHeal);
internal sealed record SpatialFormUpgradeImportModel(SkillImportStringName GroupId, int DiceCount, int SaveDc, int StatusDurationTu);

internal static partial class SkillJsonImportParser
{
    private static ResourceSiphonImportModel? NormalizeResourceSiphon(ResourceSiphonJsonDto? dto,
        JsonContentEntryContext context, string pointer, List<ContentJsonDiagnostic> diagnostics)
    {
        if (dto == null) return null;
        if (dto.Kind != "mp_or_life" || dto.HealPercent < 0 || dto.HealPercent > 100 || dto.MaxHeal <= 0)
            diagnostics.Add(Diagnostic(SkillJsonImportRules.UnknownEffectKind,
                "resource_siphon requires mp_or_life, heal_percent 0..100 and positive max_heal.", context, pointer));
        return new(ResourceSiphonKind.MpOrLife, dto.HealPercent, dto.MaxHeal);
    }
    private static SpatialFormUpgradeImportModel? NormalizeSpatialFormUpgrade(SpatialFormUpgradeJsonDto? dto,
        JsonContentEntryContext context, string pointer, List<ContentJsonDiagnostic> diagnostics)
    {
        if (dto == null) return null;
        if (string.IsNullOrWhiteSpace(dto.GroupId) || dto.DiceCount <= 0 || dto.SaveDc <= 0
            || dto.StatusDurationTu <= 0 || dto.StatusDurationTu % 5 != 0)
            diagnostics.Add(Diagnostic(SkillJsonImportRules.UnknownEffectKind,
                "spatial_form_upgrade requires a group and positive dice, DC and TU duration.", context, pointer));
        return new(Name(dto.GroupId, context, pointer + "/group_id", diagnostics), dto.DiceCount, dto.SaveDc, dto.StatusDurationTu);
    }
    private static BattleCommandCategory NormalizeCommandLockCategory(string? text, JsonContentEntryContext context,
        string pointer, List<ContentJsonDiagnostic> diagnostics)
    {
        if (!BattleCommandCategoryContentRules.TryParse(text ?? "", out var value))
            diagnostics.Add(Diagnostic(SkillJsonImportRules.UnknownEffectKind, "Unknown command_lock_category.", context, pointer));
        return value;
    }
    private static DamageNatureKind NormalizeDamageNature(string? text, JsonContentEntryContext context,
        string pointer, List<ContentJsonDiagnostic> diagnostics)
    {
        if (!DamageNatureContentRules.TryParse(text ?? "", out var value))
            diagnostics.Add(Diagnostic(SkillJsonImportRules.UnknownEffectKind, "Unknown damage_nature.", context, pointer));
        return value;
    }
}
