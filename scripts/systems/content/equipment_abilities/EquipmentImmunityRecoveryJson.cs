#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentImmunityRecoveryJsonDto
{
    [JsonPropertyName("recovery_id")]
    public string RecoveryId { get; init; } = "";
    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; init; } = "";
    [JsonPropertyName("required_status_id")]
    public string RequiredStatusId { get; init; } = "";
    [JsonPropertyName("immunity_binding_ids")]
    public IReadOnlyList<string> ImmunityBindingIds { get; init; } = Array.Empty<string>();
    [JsonPropertyName("multiplier_percent")]
    public int MultiplierPercent { get; init; }
    [JsonPropertyName("cap_kind")]
    public string CapKind { get; init; } = "fixed_amount";
    [JsonPropertyName("max_amount")]
    public int MaxAmount { get; init; }
    [JsonPropertyName("max_hp_percent_basis_points")]
    public int MaxHpPercentBasisPoints { get; init; }
    [JsonPropertyName("minimum_cap")]
    public int MinimumCap { get; init; }
}
internal sealed class EquipmentImmunityRecoveryImportModel
{
    internal string recovery_id { get; init; } = "";
    internal string damage_tag { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal IReadOnlyList<string> immunity_binding_ids { get; init; } = Array.Empty<string>();
    internal int multiplier_percent { get; init; }
    internal string cap_kind { get; init; } = "fixed_amount";
    internal int max_amount { get; init; }
    internal int max_hp_percent_basis_points { get; init; }
    internal int minimum_cap { get; init; }
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentImmunityRecoveryImportModel FromDto(EquipmentImmunityRecoveryJsonDto v) => new()
    {
        recovery_id = v.RecoveryId,
        damage_tag = v.DamageTag,
        required_status_id = v.RequiredStatusId ?? "",
        immunity_binding_ids = v.ImmunityBindingIds ?? Array.Empty<string>(),
        multiplier_percent = v.MultiplierPercent,
        cap_kind = v.CapKind ?? "fixed_amount",
        max_amount = v.MaxAmount,
        max_hp_percent_basis_points = v.MaxHpPercentBasisPoints,
        minimum_cap = v.MinimumCap,
    };
    private static EquipmentImmunityRecoveryJsonDto ToDto(EquipmentImmunityRecoveryImportModel v) => new()
    {
        RecoveryId = v.recovery_id,
        DamageTag = v.damage_tag,
        RequiredStatusId = v.required_status_id,
        ImmunityBindingIds = v.immunity_binding_ids,
        MultiplierPercent = v.multiplier_percent,
        CapKind = v.cap_kind,
        MaxAmount = v.max_amount,
        MaxHpPercentBasisPoints = v.max_hp_percent_basis_points,
        MinimumCap = v.minimum_cap,
    };
}
