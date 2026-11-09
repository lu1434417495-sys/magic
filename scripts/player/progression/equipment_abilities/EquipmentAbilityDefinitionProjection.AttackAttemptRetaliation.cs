using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentAttackAttemptRetaliationDefinition>
        ProjectAttackAttemptRetaliations(
            IReadOnlyList<EquipmentAttackAttemptRetaliationImportModel> values
        )
    {
        var result = new List<EquipmentAttackAttemptRetaliationDefinition>();
        foreach (
            EquipmentAttackAttemptRetaliationImportModel value in
            values ?? Array.Empty<EquipmentAttackAttemptRetaliationImportModel>()
        )
        {
            if (value == null)
                continue;
            result.Add(new EquipmentAttackAttemptRetaliationDefinition
            {
                ReactionId = value.reaction_id,
                Priority = value.priority,
                Radius = value.radius,
                TargetTeamFilter = value.target_team_filter,
                ChanceBasisPoints = value.chance_basis_points,
                TargetCooldownTu = value.target_cooldown_tu,
                SaveDc = value.save_dc,
                SaveDcMode = value.save_dc_mode,
                SaveDcSourceAbility = value.save_dc_source_ability,
                SaveDcBonus = value.save_dc_bonus,
                SaveAbility = value.save_ability,
                SaveTag = value.save_tag,
                DamageDiceCount = value.damage_dice_count,
                DamageDiceSides = value.damage_dice_sides,
                DamageTag = value.damage_tag,
                HalfDamageOnSaveSuccess = value.half_damage_on_save_success,
            });
        }
        return result.AsReadOnly();
    }
}
