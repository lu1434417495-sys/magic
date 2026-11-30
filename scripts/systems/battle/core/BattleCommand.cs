using Godot;
using System;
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
    private static readonly StringName EmptyStringName = new("");

    public StringName command_type = EmptyStringName;
    public StringName unit_id = EmptyStringName;
    public StringName skill_entry_id = EmptyStringName;
    public StringName skill_id = EmptyStringName;
    public StringName skill_variant_id = EmptyStringName;
    public int windup_tier;
    public StringName target_unit_id = EmptyStringName;
    public Vector2I source_retreat_direction = Vector2I.Zero;
    public Vector2I forced_move_destination_coord = new(-1, -1);
    private readonly List<StringName> _targetUnitIds = new();
    public Vector2I target_coord = new(-1, -1);
    internal BattleFacing Facing { get; set; } = BattleFacing.East;
    private readonly List<Vector2I> _targetCoords = new();
    public StringName equipment_operation = EmptyStringName;
    public StringName equipment_slot_id = EmptyStringName;
    public StringName equipment_item_id = EmptyStringName;
    public StringName equipment_instance_id = EmptyStringName;
    public EquipmentInstanceState equipment_instance;
    private readonly List<StringName> _equipmentOccupiedSlotIds = new();
    private readonly List<IBattleCommandAugment> _augments = new();

    public IReadOnlyList<IBattleCommandAugment> Augments => _augments;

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

    public StringNameList equipment_occupied_slot_ids
    {
        get => new(_equipmentOccupiedSlotIds);
        set => SetEquipmentOccupiedSlotIds(value);
    }

    internal IReadOnlyList<StringName> EquipmentOccupiedSlotIdsTyped => _equipmentOccupiedSlotIds;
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

    public TAugment GetAugment<TAugment>()
        where TAugment : class, IBattleCommandAugment
    {
        for (int index = 0; index < _augments.Count; index++)
        {
            if (_augments[index] is TAugment matched)
            {
                return matched;
            }
        }
        return null;
    }

    public bool TryGetAugment<TAugment>(out TAugment augment)
        where TAugment : class, IBattleCommandAugment
    {
        augment = GetAugment<TAugment>();
        return augment != null;
    }

    public bool HasAugment<TAugment>()
        where TAugment : class, IBattleCommandAugment => GetAugment<TAugment>() != null;

    public void SetAugment<TAugment>(TAugment augment)
        where TAugment : class, IBattleCommandAugment
    {
        if (augment == null)
        {
            RemoveAugment<TAugment>();
            return;
        }
        Type augmentType = augment.GetType();
        for (int index = 0; index < _augments.Count; index++)
        {
            if (_augments[index]?.GetType() == augmentType)
            {
                _augments[index] = augment;
                return;
            }
        }
        _augments.Add(augment);
    }

    public bool RemoveAugment<TAugment>()
        where TAugment : class, IBattleCommandAugment
    {
        for (int index = _augments.Count - 1; index >= 0; index--)
        {
            if (_augments[index] is TAugment)
            {
                _augments.RemoveAt(index);
                return true;
            }
        }
        return false;
    }

    public void ClearAugments()
    {
        _augments.Clear();
    }

    internal BattleCommand Clone()
    {
        var result = new BattleCommand
        {
            command_type = command_type,
            unit_id = unit_id,
            skill_entry_id = skill_entry_id,
            skill_id = skill_id,
            skill_variant_id = skill_variant_id,
            windup_tier = windup_tier,
            target_unit_id = target_unit_id,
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
        result.SetTargetCoords(_targetCoords);
        result.SetEquipmentOccupiedSlotIds(_equipmentOccupiedSlotIds);
        for (int index = 0; index < _augments.Count; index++)
        {
            IBattleCommandAugment clonedAugment = _augments[index]?.CloneAugment();
            if (clonedAugment != null)
            {
                result._augments.Add(clonedAugment);
            }
        }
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
            _equipmentOccupiedSlotIds.Add(value ?? EmptyStringName);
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
            _targetUnitIds.Add(value ?? EmptyStringName);
        }
    }

    internal void ClearTargetUnitIds()
    {
        _targetUnitIds.Clear();
    }

    internal void AddTargetUnitId(StringName value)
    {
        _targetUnitIds.Add(value ?? EmptyStringName);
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
