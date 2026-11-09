using System.Collections.Generic;
using System.Linq;

internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static IReadOnlyList<EquipmentMindReadProfileDefinition>
        ProjectMindReadProfiles(
            IReadOnlyList<EquipmentMindReadProfileImportModel> values
        ) =>
            values
                .Select(value => new EquipmentMindReadProfileDefinition
                {
                    ActivationSkillId = value.activation_skill_id,
                    SaveDcSourceAbility = value.save_dc_source_ability,
                    SaveDcBonus = value.save_dc_bonus,
                    Range = value.range,
                })
                .ToArray();
}
