#nullable enable

using System;
using System.Collections.Generic;

internal sealed class EquipmentPredeterminedRollProfileImportModel
{
    internal string kind { get; init; } = "";
    internal string profile_id { get; init; } = "";
    internal string pool_id { get; init; } = "";
    internal string display_name { get; init; } = "";
    internal int priority { get; init; }
    internal int range { get; init; }
    internal int duration_tu { get; init; }
    internal IReadOnlyList<EquipmentPredeterminedRollSlotImportModel> slots { get; init; } =
        Array.Empty<EquipmentPredeterminedRollSlotImportModel>();
    internal int natural_roll { get; init; }
    internal int mp_recovery { get; init; }
    internal bool allow_enemy_save { get; init; }
    internal string usage_group_id { get; init; } = "";
    internal string usage_period_kind { get; init; } = "";
    internal int max_uses_per_period { get; init; }
}

internal sealed class EquipmentPredeterminedRollSlotImportModel
{
    internal string slot_id { get; init; } = "";
    internal int natural_roll { get; init; }
}
