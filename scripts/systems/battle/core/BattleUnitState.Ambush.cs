using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleUnitState
{
    internal BattleAmbushUsageState AmbushUsage { get; set; } = new();
}

internal sealed class BattleAmbushUsageState : IBattleUnitStateComponent
{
    private readonly HashSet<StringName> _consumedGroups = new();
    string IBattleUnitStateComponent.ComponentKey => "ambush_consumed_groups";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.AmbushUsage = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        AcceptedActionSerial = 0;
        _consumedGroups.Clear();
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => CaptureSnapshotTokens();
    internal long AcceptedActionSerial { get; private set; }
    internal bool IsConsumed(StringName group) => _consumedGroups.Contains(group);
    internal bool TryConsume(StringName group) => group != "" && _consumedGroups.Add(group);
    internal void BeginAcceptedAction() { AcceptedActionSerial = checked(AcceptedActionSerial + 1); _consumedGroups.Clear(); }
    internal BattleAmbushUsageState Clone()
    {
        var clone = new BattleAmbushUsageState { AcceptedActionSerial = AcceptedActionSerial };
        foreach (var group in _consumedGroups) clone._consumedGroups.Add(group);
        return clone;
    }
    internal IReadOnlyList<string> CaptureConsumedGroups() => _consumedGroups.Select(g => g.ToString()).OrderBy(g => g, System.StringComparer.Ordinal).ToArray();
    internal IReadOnlyList<string> CaptureSnapshotTokens() => new[] { $"action_serial:{AcceptedActionSerial}" }.Concat(CaptureConsumedGroups()).ToArray();

    internal void AppendPreviewSignature(BattlePreviewSignatureWriter writer)
    {
        writer.Append(AcceptedActionSerial);
        writer.BeginSequence();
        if (_consumedGroups.Count > 0)
            foreach (string group in CaptureConsumedGroups()) writer.Append(group);
        writer.EndSequence();
    }
}
