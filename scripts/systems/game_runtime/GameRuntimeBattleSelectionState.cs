using System.Collections.Generic;
using Godot;

public enum GameRuntimeBattleSelectionStage
{
    Target = 0,
    SourceRetreatDirection,
    ForcedMoveDestination,
    EquipmentRangedAugmentAnchor,
    EquipmentRangedScatterTargets,
}

public sealed class GameRuntimeBattleSelectionState
{
    public Vector2I battle_selected_coord { get; set; } = new Vector2I(-1, -1);

    public StringName selected_skill_entry_id { get; set; } = "";

    public StringName selected_skill_id { get; set; } = "";

    public StringName selected_skill_variant_id { get; set; } = "";

    public StringName selected_equipment_spell_modifier_id { get; set; } = "";
    public StringName selected_equipment_prepared_spell_modifier_id { get; set; } = "";
    public StringName selected_equipment_insight_target_id { get; set; } = "";

    public StringName selected_equipment_discharge_pool_id { get; set; } = "";

    public StringName selected_equipment_melee_burst_modifier_id { get; set; } = "";

    public int selected_equipment_melee_burst_segments { get; set; }

    public StringName selected_equipment_ranged_augment_modifier_id { get; set; } = "";

    public BattleEquipmentRangedAugmentMode selected_equipment_ranged_augment_mode { get; set; } =
        BattleEquipmentRangedAugmentMode.None;

    public StringName selected_equipment_ranged_augment_anchor_unit_id { get; set; } = "";

    public List<StringName> selected_equipment_ranged_augment_target_unit_ids { get; } = new();

    public Vector2I queued_source_retreat_direction { get; set; } = Vector2I.Zero;

    public Vector2I queued_forced_move_destination_coord { get; set; } = new(-1, -1);

    public int selected_windup_tier { get; set; } = 1;

    public GameRuntimeBattleSelectionStage selection_stage { get; set; } =
        GameRuntimeBattleSelectionStage.Target;

    public List<Vector2I> queued_target_coords { get; } = new();

    public List<StringName> queued_target_unit_ids { get; } = new();

    public StringName last_manual_unit_id { get; set; } = "";

    public BattleHuntCaptureQuote selected_hunt_capture_quote { get; set; }

    public StringName hunt_capture_owner_id { get; set; } = "";

    public StringName hunt_capture_skill_entry_id { get; set; } = "";

    public StringName hunt_capture_variant_id { get; set; } = "";

    public void SetTargetCoords(IEnumerable<Vector2I> targetCoords)
    {
        queued_target_coords.Clear();
        if (targetCoords == null)
        {
            return;
        }
        foreach (Vector2I targetCoord in targetCoords)
        {
            queued_target_coords.Add(targetCoord);
        }
    }

    public void SetTargetUnitIds(IEnumerable<StringName> targetUnitIds)
    {
        queued_target_unit_ids.Clear();
        if (targetUnitIds == null)
        {
            return;
        }
        foreach (StringName targetUnitId in targetUnitIds)
        {
            queued_target_unit_ids.Add(targetUnitId);
        }
    }

    public void SetEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> targetUnitIds)
    {
        selected_equipment_ranged_augment_target_unit_ids.Clear();
        if (targetUnitIds == null)
        {
            return;
        }
        foreach (StringName targetUnitId in targetUnitIds)
        {
            selected_equipment_ranged_augment_target_unit_ids.Add(targetUnitId);
        }
    }

    public void ClearEquipmentRangedAugmentSelection()
    {
        selected_equipment_ranged_augment_modifier_id = "";
        selected_equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.None;
        selected_equipment_ranged_augment_anchor_unit_id = "";
        selected_equipment_ranged_augment_target_unit_ids.Clear();
        if (
            selection_stage == GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor
            || selection_stage == GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets
        )
        {
            selection_stage = GameRuntimeBattleSelectionStage.Target;
        }
    }

    public void ClearEquipmentMeleeSelection()
    {
        selected_equipment_discharge_pool_id = "";
        selected_equipment_melee_burst_modifier_id = "";
        selected_equipment_melee_burst_segments = 0;
    }

    public void ClearHuntCaptureSelection()
    {
        selected_hunt_capture_quote = null;
        hunt_capture_owner_id = "";
        hunt_capture_skill_entry_id = "";
        hunt_capture_variant_id = "";
    }

    public void ClearTargets()
    {
        queued_target_coords.Clear();

        queued_target_unit_ids.Clear();

        selected_equipment_ranged_augment_anchor_unit_id = "";

        selected_equipment_ranged_augment_target_unit_ids.Clear();

        queued_source_retreat_direction = Vector2I.Zero;

        queued_forced_move_destination_coord = new Vector2I(-1, -1);

        ClearHuntCaptureSelection();

        selection_stage = GameRuntimeBattleSelectionStage.Target;
    }

    public void ClearSkillSelection(bool reset_last_manual = false)
    {
        selected_skill_entry_id = "";

        selected_skill_id = "";

        selected_skill_variant_id = "";

        selected_equipment_spell_modifier_id = "";
        selected_equipment_prepared_spell_modifier_id = "";
        selected_equipment_insight_target_id = "";

        ClearEquipmentMeleeSelection();

        ClearEquipmentRangedAugmentSelection();

        selected_windup_tier = 1;

        selection_stage = GameRuntimeBattleSelectionStage.Target;

        ClearTargets();
        if (reset_last_manual)
        {
            last_manual_unit_id = "";
        }
    }

    public void ResetForBattleEnd()
    {
        battle_selected_coord = new Vector2I(-1, -1);

        ClearSkillSelection(true);
    }
}
