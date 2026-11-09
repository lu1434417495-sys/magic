#nullable enable

using System;

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentPredeterminedRollProfileImportModel FromDto(
        EquipmentPredeterminedRollProfileJsonDto value
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentPredeterminedRollProfileImportModel
        {
            kind = value.Kind ?? "",
            profile_id = value.ProfileId ?? "",
            pool_id = value.PoolId ?? "",
            display_name = value.DisplayName ?? "",
            priority = value.Priority,
            range = value.Range,
            duration_tu = value.DurationTu,
            slots = Map(value.Slots, static (item, _) => FromDto(item)),
            natural_roll = value.NaturalRoll,
            mp_recovery = value.MpRecovery,
            allow_enemy_save = value.AllowEnemySave,
            usage_group_id = value.UsageGroupId ?? "",
            usage_period_kind = value.UsagePeriodKind ?? "",
            max_uses_per_period = value.MaxUsesPerPeriod,
        };
    }

    private static EquipmentPredeterminedRollSlotImportModel FromDto(
        EquipmentPredeterminedRollSlotJsonDto value
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentPredeterminedRollSlotImportModel
        {
            slot_id = value.SlotId ?? "",
            natural_roll = value.NaturalRoll,
        };
    }

    private static EquipmentPredeterminedRollProfileJsonDto ToDto(
        EquipmentPredeterminedRollProfileImportModel value
    ) => new()
    {
        Kind = value.kind,
        ProfileId = value.profile_id,
        PoolId = value.pool_id,
        DisplayName = value.display_name,
        Priority = value.priority,
        Range = value.range,
        DurationTu = value.duration_tu,
        Slots = Map(value.slots, static (item, _) => ToDto(item)),
        NaturalRoll = value.natural_roll,
        MpRecovery = value.mp_recovery,
        AllowEnemySave = value.allow_enemy_save,
        UsageGroupId = value.usage_group_id,
        UsagePeriodKind = value.usage_period_kind,
        MaxUsesPerPeriod = value.max_uses_per_period,
    };

    private static EquipmentPredeterminedRollSlotJsonDto ToDto(
        EquipmentPredeterminedRollSlotImportModel value
    ) => new()
    {
        SlotId = value.slot_id,
        NaturalRoll = value.natural_roll,
    };
}
