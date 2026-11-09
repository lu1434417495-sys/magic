#nullable enable
using System;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentGrantedResourceRecoveryJsonDto
{
    [JsonPropertyName("granted_action_id"), JsonRequired] public string GrantedActionId { get; init; } = "";
    [JsonPropertyName("mp_amount"), JsonRequired] public int MpAmount { get; init; }
    [JsonPropertyName("hp_max_percent")] public int HpMaxPercent { get; init; }
    [JsonPropertyName("mp_max_percent")] public int MpMaxPercent { get; init; }
}
internal sealed class EquipmentGrantedResourceRecoveryImportModel
{
    internal string granted_action_id { get; init; } = "";
    internal int mp_amount { get; init; }
    internal int hp_max_percent { get; init; }
    internal int mp_max_percent { get; init; }
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentGrantedResourceRecoveryImportModel FromGrantedResourceRecoveryDto(EquipmentGrantedResourceRecoveryJsonDto v) => new()
    { granted_action_id = v.GrantedActionId, mp_amount = v.MpAmount, hp_max_percent = v.HpMaxPercent, mp_max_percent = v.MpMaxPercent };
    internal static EquipmentGrantedResourceRecoveryJsonDto ToGrantedResourceRecoveryDto(EquipmentGrantedResourceRecoveryImportModel v) => new()
    { GrantedActionId = v.granted_action_id, MpAmount = v.mp_amount, HpMaxPercent = v.hp_max_percent, MpMaxPercent = v.mp_max_percent };
}
