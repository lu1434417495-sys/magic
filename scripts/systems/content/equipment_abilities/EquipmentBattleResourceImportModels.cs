using System;
using System.Collections.Generic;

internal sealed class EquipmentBattleResourceProfileImportModel
{
    internal string profile_id { get; init; } = "";
    internal string display_name { get; init; } = "";
    internal string gear_set_id { get; init; } = "";
    internal string pool_id { get; init; } = "";
    internal int capacity { get; init; }
    internal int initial_amount { get; init; }
    internal int gain_amount { get; init; }
    internal int gain_cooldown_tu { get; init; }
    internal string form_required_trait_id { get; init; } = "";
    internal string form_status_id { get; init; } = "";
    internal int form_duration_tu { get; init; }
    internal int cooling_duration_tu { get; init; }
    internal int form_cost_reduction { get; init; }
    internal int minimum_cost { get; init; }
    internal int form_temp_hp { get; init; }
    internal int form_armor_class_bonus { get; init; }
    internal int form_attack_bonus { get; init; }
    internal string form_status_immunity_id { get; init; } = "";
    internal IReadOnlyList<EquipmentBattleResourceActionImportModel> actions { get; init; } = Array.Empty<EquipmentBattleResourceActionImportModel>();
}

internal sealed class EquipmentBattleResourceActionImportModel
{
    internal string granted_action_id { get; init; } = "";
    internal string kind { get; init; } = "";
    internal string required_trait_id { get; init; } = "";
    internal int resource_cost { get; init; }
    internal int gain_amount { get; init; }
    internal int cooldown_tu { get; init; }
    internal string upgrade_required_trait_id { get; init; } = "";
    internal int amount { get; init; }
    internal int upgrade_amount { get; init; }
    internal int duration_tu { get; init; }
    internal int range { get; init; }
    internal int upgrade_range { get; init; }
    internal int move_bonus { get; init; }
}

internal sealed class EquipmentNormalWeaponHitBonusImportModel
{
    internal string profile_id { get; init; } = "";
    internal int priority { get; init; }
    internal int dice_count { get; init; }
    internal int dice_sides { get; init; }
    internal string damage_tag { get; init; } = "";
    internal string required_status_id { get; init; } = "";
    internal string required_trait_id { get; init; } = "";
    internal bool ranged_only { get; init; } = false;
    internal bool require_weapon_dice { get; init; } = true;
    internal string replacement_group_id { get; init; } = "";
    internal int minimum_height_advantage { get; init; } = 0;
    internal int high_ground_dice_count { get; init; } = 0;
    internal string mark_logical_group_id { get; init; } = "";
    internal int marked_bonus_dice_count { get; init; } = 0;
}
