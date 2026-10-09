using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController
{
    private readonly Dictionary<StringName, BattleWindupIndicator> _windupVisuals = new();
    // Tokens are rebuilt on every unit refresh; this keeps an in-flight fill / heat blend continuous.
    private readonly Dictionary<StringName, BattleWindupCellsMemory> _windupMemory = new();
    internal int ActiveWindupVisualCount => _windupVisuals.Count;

    private void AttachWindupVisual(Node2D token, BattleBoardUnitSnapshot unit)
    {
        if (unit?.Windup?.Style != BattleWindupPresentationStyle.HeavyWeapon || !unit.IsAlive) return;
        ClearWindupVisual(unit.UnitId);
        var indicator = new BattleWindupIndicator { Name = "WindupIndicator", ZIndex = 1 };
        token.AddChild(indicator);
        _windupMemory.TryGetValue(unit.UnitId, out BattleWindupCellsMemory memory);
        indicator.Configure(token, unit.Windup, unit.Facing, PresentationTileWidth,
            PresentationGroundBias, UNIT_OVERLAY_ABSOLUTE_Z, memory);
        _windupVisuals[unit.UnitId] = indicator;
    }

    internal void ClearWindupVisual(StringName unitId)
    {
        if (!_windupVisuals.Remove(unitId, out var indicator) || !GodotObject.IsInstanceValid(indicator)) return;
        _windupMemory[unitId] = indicator.Memory;
        indicator.RestorePose();
        indicator.GetParent()?.RemoveChild(indicator);
        indicator.Free();
    }

    internal void ClearWindupVisuals()
    {
        foreach (var unitId in new List<StringName>(_windupVisuals.Keys)) ClearWindupVisual(unitId);
    }

    internal BattleWindupHoldPose? GetWindupHoldPose(StringName unitId) =>
        _windupVisuals.TryGetValue(unitId, out var indicator) && GodotObject.IsInstanceValid(indicator)
            ? indicator.HoldPose : null;

    internal void SuspendWindupVisual(StringName unitId)
    {
        if (_windupVisuals.TryGetValue(unitId, out var indicator)) indicator.Suspend();
    }

    internal void CompleteWindupVisual(StringName unitId, ulong castSequence)
    {
        if (_windupVisuals.TryGetValue(unitId, out var indicator)) indicator.Complete(castSequence);
    }

    private void ResumeWindupVisuals()
    {
        foreach (var indicator in _windupVisuals.Values)
            if (GodotObject.IsInstanceValid(indicator)) indicator.Resume();
    }

    internal bool AdvanceWindupVisuals()
    {
        foreach (var indicator in _windupVisuals.Values)
            if (GodotObject.IsInstanceValid(indicator)) indicator.Advance();
        return _windupVisuals.Count > 0;
    }
}
