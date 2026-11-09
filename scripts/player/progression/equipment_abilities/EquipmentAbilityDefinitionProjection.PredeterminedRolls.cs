using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentPredeterminedRollProfileDefinition>
        ProjectPredeterminedRollProfiles(
            IReadOnlyList<EquipmentPredeterminedRollProfileImportModel> values
        )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentPredeterminedRollProfileDefinition>();

        var result = new List<EquipmentPredeterminedRollProfileDefinition>(values.Count);
        foreach (EquipmentPredeterminedRollProfileImportModel value in values)
        {
            if (value == null)
                continue;
            EquipmentPredeterminedRollProfileKinds.TryParse(value.kind, out var kind);
            EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period_kind, out var usagePeriod);
            var slots = new List<EquipmentPredeterminedRollSlotDefinition>(value.slots.Count);
            foreach (EquipmentPredeterminedRollSlotImportModel slot in value.slots)
            {
                if (slot == null)
                    continue;
                slots.Add(new EquipmentPredeterminedRollSlotDefinition
                {
                    SlotId = slot.slot_id,
                    NaturalRoll = slot.natural_roll,
                });
            }
            result.Add(new EquipmentPredeterminedRollProfileDefinition
            {
                Kind = kind,
                ProfileId = value.profile_id,
                PoolId = value.pool_id,
                DisplayName = value.display_name ?? "",
                Priority = value.priority,
                Range = value.range,
                DurationTu = value.duration_tu,
                Slots = new ReadOnlyCollection<EquipmentPredeterminedRollSlotDefinition>(slots),
                NaturalRoll = value.natural_roll,
                MpRecovery = value.mp_recovery,
                AllowEnemySave = value.allow_enemy_save,
                UsageGroupId = value.usage_group_id,
                UsagePeriodKind = usagePeriod,
                MaxUsesPerPeriod = value.max_uses_per_period,
            });
        }
        return new ReadOnlyCollection<EquipmentPredeterminedRollProfileDefinition>(result);
    }
}
