internal sealed class EquipmentStealthProfileImportModel
{
    internal int smoke_duration_tu { get; init; } = 0;
    internal string smoke_group_id { get; init; } = "";
    internal string smoke_subgroup_id { get; init; } = "";
    internal string ignore_own_smoke_group_id { get; init; } = "";
    internal EquipmentBonusStepImportModel bonus_step { get; init; }
    internal string profile_id { get; init; } = "";
    internal string skill_id { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal string operation { get; init; } = "none";
    internal int duration_tu { get; init; } = 0;
    internal int radius { get; init; } = 0;
    internal string effect_group_id { get; init; } = "";
    internal int perception_penalty { get; init; } = 0;
    internal bool ends_after_next_action { get; init; } = false;
    internal bool preserve_concealment { get; init; } = false;
    internal bool once_per_accepted_action { get; init; } = false;
    internal string usage_group_id { get; init; } = "";
    internal bool block_while_effect_active { get; init; } = false;
    internal int ap_cost_override { get; init; } = -1;
    internal bool ignore_unit_obstacles { get; init; } = false;
    internal bool opportunity_attack_immunity { get; init; } = false;
    internal int rear_attack_bonus { get; init; } = 0;
    internal bool require_unaware_target { get; init; } = false;
    internal int target_hp_percent_exclusive { get; init; } = 0;
    internal bool ordinary_execution { get; init; } = false;
    internal bool require_observed_landing { get; init; } = false;
}

internal sealed class EquipmentBonusStepImportModel
{
    internal int max_distance { get; init; } = 0;
    internal int cooldown_tu { get; init; } = 0;
    internal int smoke_radius { get; init; } = 0;
    internal int smoke_duration_tu { get; init; } = 0;
    internal string smoke_group_id { get; init; } = "";
    internal string smoke_subgroup_id { get; init; } = "";
}
