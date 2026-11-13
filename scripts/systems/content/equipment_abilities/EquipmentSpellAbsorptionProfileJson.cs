#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentSpellAbsorptionProfileJsonDto
{
    [JsonPropertyName("passive_damage_tag")] public string PassiveDamageTag { get; init; } = "";
    [JsonPropertyName("passive_energy_until_battle_end")] public bool PassiveEnergyUntilBattleEnd { get; init; }
    [JsonPropertyName("profile_id"), JsonRequired] public string ProfileId { get; init; } = "";
    [JsonPropertyName("prepare_skill_id"), JsonRequired] public string PrepareSkillId { get; init; } = "";
    [JsonPropertyName("release_skill_id"), JsonRequired] public string ReleaseSkillId { get; init; } = "";
    [JsonPropertyName("capacity"), JsonRequired] public int Capacity { get; init; }
    [JsonPropertyName("prepare_duration_tu"), JsonRequired] public int PrepareDurationTu { get; init; }
    [JsonPropertyName("energy_duration_tu"), JsonRequired] public int EnergyDurationTu { get; init; }
    [JsonPropertyName("release_damage_tag"), JsonRequired] public string ReleaseDamageTag { get; init; } = "";
    [JsonPropertyName("release_range"), JsonRequired] public int ReleaseRange { get; init; }
    [JsonPropertyName("release_save_ability"), JsonRequired] public string ReleaseSaveAbility { get; init; } = "";
    [JsonPropertyName("release_save_dc"), JsonRequired] public int ReleaseSaveDc { get; init; }
    [JsonPropertyName("usage_key"), JsonRequired] public string UsageKey { get; init; } = "";
    [JsonPropertyName("usage_period"), JsonRequired] public string UsagePeriod { get; init; } = "";
    [JsonPropertyName("max_uses"), JsonRequired] public int MaxUses { get; init; }
}

internal sealed class EquipmentSpellAbsorptionProfileImportModel
{
    internal string passive_damage_tag { get; init; } = "";
    internal bool passive_energy_until_battle_end { get; init; }
    internal string profile_id { get; init; } = "";
    internal string prepare_skill_id { get; init; } = "";
    internal string release_skill_id { get; init; } = "";
    internal int capacity { get; init; }
    internal int prepare_duration_tu { get; init; }
    internal int energy_duration_tu { get; init; }
    internal string release_damage_tag { get; init; } = "";
    internal int release_range { get; init; }
    internal string release_save_ability { get; init; } = "";
    internal int release_save_dc { get; init; }
    internal string usage_key { get; init; } = "";
    internal string usage_period { get; init; } = "";
    internal int max_uses { get; init; }
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentSpellAbsorptionProfileImportModel FromSpellAbsorptionProfileDto(
        EquipmentSpellAbsorptionProfileJsonDto value
    ) => new()
    {
        passive_damage_tag = value.PassiveDamageTag ?? "",
        passive_energy_until_battle_end = value.PassiveEnergyUntilBattleEnd,
        profile_id = value.ProfileId ?? "",
        prepare_skill_id = value.PrepareSkillId ?? "",
        release_skill_id = value.ReleaseSkillId ?? "",
        capacity = value.Capacity,
        prepare_duration_tu = value.PrepareDurationTu,
        energy_duration_tu = value.EnergyDurationTu,
        release_damage_tag = value.ReleaseDamageTag ?? "",
        release_range = value.ReleaseRange,
        release_save_ability = value.ReleaseSaveAbility ?? "",
        release_save_dc = value.ReleaseSaveDc,
        usage_key = value.UsageKey ?? "",
        usage_period = value.UsagePeriod ?? "",
        max_uses = value.MaxUses,
    };

    internal static EquipmentSpellAbsorptionProfileJsonDto ToSpellAbsorptionProfileDto(
        EquipmentSpellAbsorptionProfileImportModel value
    ) => new()
    {
        PassiveDamageTag = value.passive_damage_tag,
        PassiveEnergyUntilBattleEnd = value.passive_energy_until_battle_end,
        ProfileId = value.profile_id,
        PrepareSkillId = value.prepare_skill_id,
        ReleaseSkillId = value.release_skill_id,
        Capacity = value.capacity,
        PrepareDurationTu = value.prepare_duration_tu,
        EnergyDurationTu = value.energy_duration_tu,
        ReleaseDamageTag = value.release_damage_tag,
        ReleaseRange = value.release_range,
        ReleaseSaveAbility = value.release_save_ability,
        ReleaseSaveDc = value.release_save_dc,
        UsageKey = value.usage_key,
        UsagePeriod = value.usage_period,
        MaxUses = value.max_uses,
    };
}

#if !CONTENT_JSON_OFFLINE
internal static class EquipmentSpellAbsorptionProfileRules
{
    internal static void ValidateSpellAbsorptionProfiles(
        IReadOnlyList<EquipmentSpellAbsorptionProfileImportModel> values,
        string path,
        List<string> errors
    )
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (
            EquipmentSpellAbsorptionProfileImportModel value in
                values ?? Array.Empty<EquipmentSpellAbsorptionProfileImportModel>()
        )
        {
            string profilePath = $"{path}[{value?.profile_id}]";
            bool usagePeriodValid = value != null
                && EquipmentAbilityUsagePeriodKinds.TryParse(
                    value.usage_period,
                    out EquipmentAbilityUsagePeriodKind period
                )
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(period);
            bool passive = value != null && !string.IsNullOrEmpty(value.passive_damage_tag);
            bool invalid = value == null
                || string.IsNullOrWhiteSpace(value.profile_id)
                || !ids.Add(value.profile_id)
                || (!passive && string.IsNullOrWhiteSpace(value.prepare_skill_id))
                || (passive && (value.prepare_skill_id != "" || !value.passive_energy_until_battle_end
                    || value.capacity != 1 || value.prepare_duration_tu != 0 || value.energy_duration_tu != 0
                    || value.release_save_dc != 0
                    || DamageTagContentRules.ToDamageTagKind(value.passive_damage_tag) == DamageTagKind.Unknown))
                || (!passive && value.passive_energy_until_battle_end)
                || string.IsNullOrWhiteSpace(value.release_skill_id)
                || value.prepare_skill_id == value.release_skill_id
                || value.capacity <= 0
                || (!passive && value.prepare_duration_tu <= 0)
                || value.prepare_duration_tu % 5 != 0
                || (!passive && value.energy_duration_tu <= 0)
                || value.energy_duration_tu % 5 != 0
                || DamageTagContentRules.ToDamageTagKind(value.release_damage_tag)
                    == DamageTagKind.Unknown
                || value.release_range <= 0
                || !BattleSaveContentRules.IsValidSaveAbility(value.release_save_ability)
                || (!passive && value.release_save_dc <= 0)
                || string.IsNullOrWhiteSpace(value.usage_key)
                || !usagePeriodValid
                || value.max_uses <= 0;
            if (invalid)
                EquipmentAbilityContentRegistry.AddError(
                    errors,
                    "EQA_SPELL_ABSORPTION_PROFILE_INVALID",
                    profilePath,
                    "Invalid typed spell absorption profile."
                );
        }
    }
}
#endif
