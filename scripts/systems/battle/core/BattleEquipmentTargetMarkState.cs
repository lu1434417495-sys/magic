using Godot;

internal sealed class BattleEquipmentTargetMarkState
{
    // Logical marks belong to the wearer/group, not a replaceable equipment anchor.
    public string LogicalGroupId { get; init; } = "";
    public int ExpiresAtTu { get; init; } = -1;
    public StringName SourceUnitId { get; init; } = "";
    public StringName TargetUnitId { get; init; } = "";
    public StringName SourceEquipmentInstanceId { get; init; } = "";
    public StringName BindingId { get; init; } = "";
    public StringName StateKey { get; init; } = "";
    public int Stacks { get; init; }
    public int RemainingDurationTu { get; init; } = -1;
    public bool RemoveOnSourceMissing { get; init; }

    public bool IsValid =>
        SourceUnitId != ""
        && TargetUnitId != ""
        && BindingId != ""
        && StateKey != "";

    public bool IsSameSource(BattleEquipmentTargetMarkState other) =>
        other != null
        && SourceUnitId == other.SourceUnitId
        && (LogicalGroupId != "" ? LogicalGroupId == other.LogicalGroupId
            : SourceEquipmentInstanceId == other.SourceEquipmentInstanceId)
        && BindingId == other.BindingId
        && StateKey == other.StateKey;

    public BattleEquipmentTargetMarkState DuplicateState() =>
        new()
        {
            LogicalGroupId = LogicalGroupId,
            ExpiresAtTu = ExpiresAtTu,
            SourceUnitId = SourceUnitId,
            TargetUnitId = TargetUnitId,
            SourceEquipmentInstanceId = SourceEquipmentInstanceId,
            BindingId = BindingId,
            StateKey = StateKey,
            Stacks = Stacks,
            RemainingDurationTu = RemainingDurationTu,
            RemoveOnSourceMissing = RemoveOnSourceMissing,
        };

    public BattleEquipmentTargetMarkState WithRemainingDurationTu(int remainingDurationTu) =>
        new()
        {
            LogicalGroupId = LogicalGroupId,
            ExpiresAtTu = ExpiresAtTu,
            SourceUnitId = SourceUnitId,
            TargetUnitId = TargetUnitId,
            SourceEquipmentInstanceId = SourceEquipmentInstanceId,
            BindingId = BindingId,
            StateKey = StateKey,
            Stacks = Stacks,
            RemainingDurationTu = remainingDurationTu,
            RemoveOnSourceMissing = RemoveOnSourceMissing,
        };

    public BattleEquipmentTargetMarkState WithExpiresAtTu(int expiresAtTu) => new()
    {
        LogicalGroupId = LogicalGroupId, ExpiresAtTu = expiresAtTu,
        SourceUnitId = SourceUnitId, TargetUnitId = TargetUnitId,
        SourceEquipmentInstanceId = SourceEquipmentInstanceId, BindingId = BindingId,
        StateKey = StateKey, Stacks = Stacks, RemainingDurationTu = RemainingDurationTu,
        RemoveOnSourceMissing = RemoveOnSourceMissing,
    };
}
