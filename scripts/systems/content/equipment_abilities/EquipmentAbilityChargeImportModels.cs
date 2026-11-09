using System;
using System.Collections.Generic;

internal sealed class EquipmentChargeProfileImportModel
{
    internal string profile_id { get; init; } = "";
    internal string pool_id { get; init; } = "";
    internal int capacity { get; init; }
    internal int initial_tokens { get; init; }
    internal int move_min_distance { get; init; }
    internal int move_cooldown_tu { get; init; }
    internal string incoming_damage_tag { get; init; } = "";
    internal bool gain_on_hp_damage { get; init; }
    internal int absorb_chance_basis_points { get; init; }
    internal bool allows_discharge { get; init; }
    internal int discharge_dice_count { get; init; }
    internal int discharge_dice_sides { get; init; }
    internal string discharge_damage_tag { get; init; } = "";
}

internal sealed class EquipmentMeleeBurstImportModel
{
    internal string modifier_id { get; init; } = "";
    internal string damage_tag { get; init; } = "";
    internal int dice_count { get; init; }
    internal int dice_sides { get; init; }
    internal string usage_key { get; init; } = "";
    internal string usage_period { get; init; } = "";
    internal int max_uses { get; init; }
}

internal sealed class EquipmentDamageResonanceImportModel
{
    internal string modifier_id { get; init; } = "";
    internal string parent_damage_tag { get; init; } = "";
    internal string damage_tag { get; init; } = "";
    internal int dice_count { get; init; }
    internal int dice_sides { get; init; }
    internal string environment_tag { get; init; } = "";
}

internal sealed class EquipmentTemporalProfileImportModel
{
    internal string profile_id { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal int initial_action_progress { get; init; }
    internal string refill_charge_pool_id { get; init; } = "";
    internal string refill_on_skill_id { get; init; } = "";
    internal string prepared_move_skill_id { get; init; } = "";
    internal int prepared_move_bonus { get; init; }
    internal int movement_capacity_bonus { get; init; }
    internal string environment_tag { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
    internal int damage_aura_radius { get; init; }
    internal int damage_aura_dice_count { get; init; }
    internal int damage_aura_dice_sides { get; init; }
    internal string damage_aura_tag { get; init; } = "";
    internal int damage_aura_interval_tu { get; init; }
}

internal sealed class EquipmentExplorationModifierImportModel
{
    internal string required_target_creature_tag { get; init; } = "";
    internal string modifier_id { get; init; } = "";
    internal string kind { get; init; } = "";
    internal string check_kind { get; init; } = "";
    internal int bonus { get; init; }
    internal string environment_tag { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
}

internal sealed class EquipmentSaveModifierImportModel
{
    internal string modifier_id { get; init; } = "";
    internal IReadOnlyList<string> required_damage_tags { get; init; } = Array.Empty<string>();
    internal IReadOnlyList<string> required_save_tags { get; init; } = Array.Empty<string>();
    internal string source_team_filter { get; init; } = "";
    internal bool grant_advantage { get; init; }
    internal bool reroll_on_failure { get; init; }
    internal int priority { get; init; }
    internal string usage_period { get; init; } = "";
    internal int max_uses { get; init; }
}
