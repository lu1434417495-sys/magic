using System.Collections.Generic;
using Godot;

/// <summary>Gameplay identity, command target and lifetime of an admitted summon.</summary>
public sealed class BattleSummonState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "summon_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.SummonState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() { }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => Clone();

    public bool IsSummoned { get; set; }
    public bool IsTemporary { get; set; }
    public StringName SourceUnitId { get; set; } = "";
    public StringName SourceEquipmentInstanceId { get; set; } = "";
    public StringName BindingId { get; set; } = "";
    public StringName StateKey { get; set; } = "";
    public StringName CommandTargetUnitId { get; set; } = "";
    public int ExpiresAtTu { get; set; } = -1;

    public BattleSummonState Clone() => (BattleSummonState)MemberwiseClone();

    internal Dictionary<string, object> ToPlainSnapshot() => new()
    {
        ["is_summoned"] = IsSummoned,
        ["is_temporary"] = IsTemporary,
        ["source_unit_id"] = SourceUnitId.ToString(),
        ["source_equipment_instance_id"] = SourceEquipmentInstanceId.ToString(),
        ["binding_id"] = BindingId.ToString(),
        ["state_key"] = StateKey.ToString(),
        ["command_target_unit_id"] = CommandTargetUnitId.ToString(),
        ["expires_at_tu"] = ExpiresAtTu,
    };
}
