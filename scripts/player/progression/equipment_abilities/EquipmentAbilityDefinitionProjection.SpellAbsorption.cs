using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static IReadOnlyList<EquipmentSpellAbsorptionProfileDefinition>
        ProjectSpellAbsorptionProfiles(
            IReadOnlyList<EquipmentSpellAbsorptionProfileImportModel> values
        ) => (values ?? Array.Empty<EquipmentSpellAbsorptionProfileImportModel>())
            .Select(value => new EquipmentSpellAbsorptionProfileDefinition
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
            })
            .ToArray();
}
