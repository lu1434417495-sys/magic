#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentMindReadProfileJsonDto
{
    [JsonPropertyName("activation_skill_id"), JsonRequired] public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("save_dc_source_ability"), JsonRequired] public string SaveDcSourceAbility { get; init; } = "";
    [JsonPropertyName("save_dc_bonus"), JsonRequired] public int SaveDcBonus { get; init; }
    [JsonPropertyName("range"), JsonRequired] public int Range { get; init; }
}
internal sealed class EquipmentMindReadProfileImportModel
{
    internal string activation_skill_id { get; init; } = "";
    internal string save_dc_source_ability { get; init; } = "";
    internal int save_dc_bonus { get; init; }
    internal int range { get; init; }
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentMindReadProfileImportModel FromMindReadProfileDto(EquipmentMindReadProfileJsonDto value) => new()
    { activation_skill_id = value.ActivationSkillId, save_dc_source_ability = value.SaveDcSourceAbility, save_dc_bonus = value.SaveDcBonus, range = value.Range };
    internal static EquipmentMindReadProfileJsonDto ToMindReadProfileDto(EquipmentMindReadProfileImportModel value) => new()
    { ActivationSkillId = value.activation_skill_id, SaveDcSourceAbility = value.save_dc_source_ability, SaveDcBonus = value.save_dc_bonus, Range = value.range };
}
#if !CONTENT_JSON_OFFLINE
internal sealed partial class EquipmentAbilityBindingValidator
{
    internal static void ValidateMindReadProfiles(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in binding.mind_read_profiles ?? Array.Empty<EquipmentMindReadProfileImportModel>())
            if (profile == null || !ids.Add(profile.activation_skill_id) || string.IsNullOrWhiteSpace(profile.activation_skill_id)
                || !context.KnownSkillDefinitions.ContainsKey(profile.activation_skill_id)
                || !binding.granted_actions.Any(grant => grant.skill_id == profile.activation_skill_id
                    && grant.usage_owner_kind == "equipment_instance" && grant.usage_period_kind == "per_world_day" && grant.max_uses_per_period > 0)
                || !BattleSaveContentRules.IsValidSaveAbility(profile.save_dc_source_ability) || profile.save_dc_bonus < 0 || profile.range <= 0)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_MIND_READ_PROFILE_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".mind_read_profiles", "Mind read requires a declared granted skill, caster ability and positive range.");
    }
}

#endif
