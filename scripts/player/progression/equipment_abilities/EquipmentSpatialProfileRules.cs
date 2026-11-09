using System;
using System.Collections.Generic;
using System.Linq;

internal static class EquipmentSpatialProfileRules
{
    internal static EquipmentSpatialProfileKind Parse(string kind) => kind switch
    {
        "reaction_blink" => EquipmentSpatialProfileKind.ReactionBlink,
        "phase" => EquipmentSpatialProfileKind.Phase,
        "form" => EquipmentSpatialProfileKind.Form,
        "teleport_aura" => EquipmentSpatialProfileKind.TeleportAura,
        "spell_empowerment" => EquipmentSpatialProfileKind.SpellEmpowerment,
        "forced_teleport_immunity" => EquipmentSpatialProfileKind.ForcedTeleportImmunity,
        _ => EquipmentSpatialProfileKind.Unknown,
    };
    internal static void ValidateSpatialProfiles(IReadOnlyList<EquipmentSpatialProfileImportModel> values, string path, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        int index = 0;
        foreach (var x in values ?? Array.Empty<EquipmentSpatialProfileImportModel>())
        {
            string profilePath = $"{path}[{index++}]";
            if (x == null)
            {
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_SPATIAL_PROFILE_INVALID", profilePath, "Spatial profile must not be null.");
                continue;
            }
            var kind = Parse(x.kind);
            bool invalid = string.IsNullOrWhiteSpace(x.profile_id) || !ids.Add(x.profile_id) || string.IsNullOrWhiteSpace(x.group_id) || kind == EquipmentSpatialProfileKind.Unknown
                || x.activation_skill_id != "" && string.IsNullOrWhiteSpace(x.activation_skill_id)
                || x.end_skill_id != "" && string.IsNullOrWhiteSpace(x.end_skill_id)
                || x.status_id != "" && string.IsNullOrWhiteSpace(x.status_id)
                || x.duration_tu < 0 || x.cooldown_tu < 0 || x.radius < 0 || x.uses_per_battle < 0
                || x.check_interval_tu < 0 || x.save_dc < 0 || x.check_status_duration_tu < 0 || x.damage_percent < 0
                || x.duration_tu % 5 != 0 || x.cooldown_tu % 5 != 0 || x.check_interval_tu % 5 != 0 || x.check_status_duration_tu % 5 != 0;
            invalid |= kind switch
            {
                EquipmentSpatialProfileKind.ReactionBlink => x.radius <= 0 || x.uses_per_battle <= 0 || string.IsNullOrWhiteSpace(x.activation_skill_id),
                EquipmentSpatialProfileKind.Phase => x.duration_tu <= 0 || x.cooldown_tu <= 0,
                EquipmentSpatialProfileKind.Form => x.duration_tu <= 0 || x.radius <= 0 || x.check_interval_tu <= 0 || x.save_dc <= 0 || x.check_status_duration_tu <= 0
                    || string.IsNullOrWhiteSpace(x.activation_skill_id) || string.IsNullOrWhiteSpace(x.end_skill_id) || string.IsNullOrWhiteSpace(x.status_id),
                EquipmentSpatialProfileKind.TeleportAura => x.duration_tu <= 0 || x.cooldown_tu <= 0 || string.IsNullOrWhiteSpace(x.status_id),
                EquipmentSpatialProfileKind.SpellEmpowerment => x.duration_tu <= 0 || x.damage_percent <= 0,
                _ => false,
            };
            if (invalid) EquipmentAbilityContentRegistry.AddError(errors, "EQA_SPATIAL_PROFILE_INVALID", profilePath,
                "Spatial profiles require nonempty identifiers for their kind, nonnegative numeric fields, and TU fields in multiples of 5: " + x.profile_id);
        }
    }
}
