using Godot;
using System.Collections.Generic;

public enum BattleEquipmentRangedAugmentMode
{
    None = 0,
    Focus,
    Scatter,
    Burst,
}

public class BattleCommand
{
    public EquipmentHuntCaptureMode HuntCaptureMode { get; set; }
    public BattleHuntCaptureQuote HuntCaptureQuote { get; set; }
    internal BattleEquipmentResourceActionStamp BattleResourceStamp { get; set; }
    public StringName command_type = "";
    public StringName unit_id = "";
    public StringName skill_entry_id = "";
    public StringName skill_id = "";
    public StringName skill_variant_id = "";
    public StringName equipment_spell_modifier_id = "";
    public StringName equipment_prepared_spell_modifier_id = "";
    public StringName equipment_insight_target_id = "";
    public StringName equipment_ranged_augment_modifier_id = "";
    public BattleEquipmentRangedAugmentMode equipment_ranged_augment_mode =
        BattleEquipmentRangedAugmentMode.None;
    private readonly List<StringName> _equipmentRangedAugmentTargetUnitIds = new();
    public StringName equipment_discharge_pool_id = "";
    public StringName equipment_melee_burst_modifier_id = "";
    public int equipment_melee_burst_segments;
    public int windup_tier;
    public StringName target_unit_id = "";
    public BattlePredeterminedRollSelection PredeterminedRollSelection { get; set; }
    public Vector2I source_retreat_direction = Vector2I.Zero;
    public Vector2I forced_move_destination_coord = new(-1, -1);
    private readonly List<StringName> _targetUnitIds = new();
    public Vector2I target_coord = new(-1, -1);
    internal BattleFacing Facing { get; set; } = BattleFacing.East;
    private readonly List<Vector2I> _targetCoords = new();
    public StringName equipment_operation = "";
    public StringName equipment_slot_id = "";
    public StringName equipment_item_id = "";
    public StringName equipment_instance_id = "";
    public EquipmentInstanceState equipment_instance;
    private readonly List<StringName> _equipmentOccupiedSlotIds = new();

    public Vector2IList target_coords
    {
        get => new(_targetCoords);
        set => SetTargetCoords(value);
    }

    public StringNameList target_unit_ids
    {
        get => new(_targetUnitIds);
        set => SetTargetUnitIds(value);
    }

    public StringNameList equipment_ranged_augment_target_unit_ids
    {
        get => new(_equipmentRangedAugmentTargetUnitIds);
        set => SetEquipmentRangedAugmentTargetUnitIds(value);
    }

    public StringNameList equipment_occupied_slot_ids
    {
        get => new(_equipmentOccupiedSlotIds);
        set => SetEquipmentOccupiedSlotIds(value);
    }

    internal IReadOnlyList<StringName> EquipmentOccupiedSlotIdsTyped => _equipmentOccupiedSlotIds;
    internal IReadOnlyList<StringName> EquipmentRangedAugmentTargetUnitIdsTyped =>
        _equipmentRangedAugmentTargetUnitIds;
    internal IReadOnlyList<StringName> TargetUnitIdsTyped => _targetUnitIds;
    internal IReadOnlyList<Vector2I> TargetCoordsTyped => _targetCoords;
    internal BattleCommandKind CommandKind
    {
        get => BattleTypedNames.ToCommandKind(command_type);
        set => command_type = BattleTypedNames.ToStringName(value);
    }
    internal BattleEquipmentOperationKind EquipmentOperationKind
    {
        get => BattleTypedNames.ToEquipmentOperationKind(equipment_operation);
        set => equipment_operation = BattleTypedNames.ToStringName(value);
    }

    public bool IsMove() => CommandKind == BattleCommandKind.Move;

    public bool IsSkill() => CommandKind == BattleCommandKind.Skill;

    public bool IsWait() => CommandKind == BattleCommandKind.Wait;

    public bool IsInteract() => CommandKind == BattleCommandKind.Interact;

    public bool IsChangeEquipment() => CommandKind == BattleCommandKind.ChangeEquipment;

    public bool IsCancelCast() => CommandKind == BattleCommandKind.CancelCast;

    internal BattleCommand Clone()
    {
        var result = new BattleCommand
        {
            command_type = command_type,
            HuntCaptureMode = HuntCaptureMode,
            HuntCaptureQuote = HuntCaptureQuote,
            BattleResourceStamp = BattleResourceStamp,
            unit_id = unit_id,
            skill_entry_id = skill_entry_id,
            skill_id = skill_id,
            skill_variant_id = skill_variant_id,
            equipment_spell_modifier_id = equipment_spell_modifier_id,
            equipment_prepared_spell_modifier_id = equipment_prepared_spell_modifier_id,
            equipment_insight_target_id = equipment_insight_target_id,
            equipment_ranged_augment_modifier_id = equipment_ranged_augment_modifier_id,
            equipment_ranged_augment_mode = equipment_ranged_augment_mode,
            equipment_discharge_pool_id = equipment_discharge_pool_id,
            equipment_melee_burst_modifier_id = equipment_melee_burst_modifier_id,
            equipment_melee_burst_segments = equipment_melee_burst_segments,
            windup_tier = windup_tier,
            target_unit_id = target_unit_id,
            PredeterminedRollSelection = PredeterminedRollSelection,
            source_retreat_direction = source_retreat_direction,
            forced_move_destination_coord = forced_move_destination_coord,
            target_coord = target_coord,
            Facing = Facing,
            equipment_operation = equipment_operation,
            equipment_slot_id = equipment_slot_id,
            equipment_item_id = equipment_item_id,
            equipment_instance_id = equipment_instance_id,
            equipment_instance = equipment_instance?.DuplicateState(),
        };
        result.SetTargetUnitIds(_targetUnitIds);
        result.SetEquipmentRangedAugmentTargetUnitIds(
            _equipmentRangedAugmentTargetUnitIds
        );
        result.SetTargetCoords(_targetCoords);
        result.SetEquipmentOccupiedSlotIds(_equipmentOccupiedSlotIds);
        return result;
    }

    internal void SetEquipmentOccupiedSlotIds(IEnumerable<StringName> values)
    {
        _equipmentOccupiedSlotIds.Clear();
        if (values == null)
        {
            return;
        }
        foreach (StringName value in values)
        {
            _equipmentOccupiedSlotIds.Add(ProgressionDataUtils.to_string_name(value));
        }
    }

    internal void SetTargetUnitIds(IEnumerable<StringName> values)
    {
        _targetUnitIds.Clear();
        if (values == null)
        {
            return;
        }
        foreach (StringName value in values)
        {
            _targetUnitIds.Add(ProgressionDataUtils.to_string_name(value));
        }
    }

    internal void SetEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> values)
    {
        _equipmentRangedAugmentTargetUnitIds.Clear();
        if (values == null)
        {
            return;
        }
        foreach (StringName value in values)
        {
            _equipmentRangedAugmentTargetUnitIds.Add(
                ProgressionDataUtils.to_string_name(value)
            );
        }
    }

    internal void ClearEquipmentRangedAugmentTargetUnitIds()
    {
        _equipmentRangedAugmentTargetUnitIds.Clear();
    }

    internal void AddEquipmentRangedAugmentTargetUnitId(StringName value)
    {
        _equipmentRangedAugmentTargetUnitIds.Add(
            ProgressionDataUtils.to_string_name(value)
        );
    }

    internal void ClearTargetUnitIds()
    {
        _targetUnitIds.Clear();
    }

    internal void AddTargetUnitId(StringName value)
    {
        _targetUnitIds.Add(ProgressionDataUtils.to_string_name(value));
    }

    internal void SetTargetCoords(IEnumerable<Vector2I> values)
    {
        _targetCoords.Clear();
        if (values == null)
        {
            return;
        }
        foreach (Vector2I value in values)
        {
            _targetCoords.Add(value);
        }
    }

    internal void ClearTargetCoords()
    {
        _targetCoords.Clear();
    }

    internal void AddTargetCoord(Vector2I value)
    {
        _targetCoords.Add(value);
    }
}
