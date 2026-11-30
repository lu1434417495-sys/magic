using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleMovementAttackSource(string SourceKey, StringName BindingId,
    EquipmentMovementAttackProfileDefinition Profile);

internal sealed class BattleMovementAttackState
{
    internal IReadOnlyList<BattleMovementAttackSource> Sources { get; set; } = Array.Empty<BattleMovementAttackSource>();
    internal int Steps { get; private set; }
    internal int StraightSteps { get; private set; }
    internal Vector2I LastDirection { get; private set; }
    internal long NormalActionSerial { get; private set; } = -1;
    internal Dictionary<string, long> ConsumedActions { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, int> BleedReadyAtTu { get; } = new(StringComparer.Ordinal);
    private Vector2I? _expectedStep;
    private Vector2I _expectedDirection;

    internal bool HasPreviewSignatureState => Sources.Count != 0 || Steps != 0
        || StraightSteps != 0 || LastDirection != Vector2I.Zero
        || NormalActionSerial != -1 || _expectedStep.HasValue
        || _expectedDirection != Vector2I.Zero || ConsumedActions.Count != 0
        || BleedReadyAtTu.Count != 0;

    internal void BeginNormalAction(long serial)
    {
        if (NormalActionSerial == serial) return;
        NormalActionSerial = serial;
        ClearPreparation();
    }
    internal void ClearPreparation() { Steps = 0; StraightSteps = 0; LastDirection = Vector2I.Zero; _expectedStep = null; }
    internal void ExpectOrdinaryStep(Vector2I from, Vector2I to)
    { _expectedStep = to; _expectedDirection = to - from; }
    internal void CancelExpectedStep() => _expectedStep = null;
    internal void PositionCommitted(Vector2I actual)
    {
        if (_expectedStep != actual || Math.Abs(_expectedDirection.X) + Math.Abs(_expectedDirection.Y) != 1)
        { ClearPreparation(); return; }
        _expectedStep = null;
        Steps = Math.Min(Steps + 1, 3);
        StraightSteps = LastDirection == _expectedDirection ? Math.Min(StraightSteps + 1, 3) : 1;
        LastDirection = _expectedDirection;
    }
    internal bool IsConsumed(StringName group) => ConsumedActions.GetValueOrDefault(group.ToString(), -2) == NormalActionSerial;
    internal bool TryConsume(StringName group)
    {
        if (IsConsumed(group)) return false;
        ConsumedActions[group.ToString()] = NormalActionSerial;
        return true;
    }
    internal BattleMovementAttackState Clone()
    {
        var copy = new BattleMovementAttackState { Sources = Sources, Steps = Steps, StraightSteps = StraightSteps,
            LastDirection = LastDirection, NormalActionSerial = NormalActionSerial,
            _expectedStep = _expectedStep, _expectedDirection = _expectedDirection };
        foreach (var pair in ConsumedActions) copy.ConsumedActions.Add(pair.Key, pair.Value);
        foreach (var pair in BleedReadyAtTu) copy.BleedReadyAtTu.Add(pair.Key, pair.Value);
        return copy;
    }
    internal object Snapshot() => new Dictionary<string, object>
    {
        ["steps"] = Steps, ["straight"] = StraightSteps, ["direction"] = LastDirection,
        ["normal_action"] = NormalActionSerial, ["expected_step"] = _expectedStep,
        ["expected_direction"] = _expectedDirection,
        ["sources"] = Sources.Select(s => $"{s.SourceKey}:{s.BindingId}:{s.Profile.ProfileId}").ToArray(),
        ["consumed_actions"] = ConsumedActions.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => (object)p.Value, StringComparer.Ordinal),
        ["bleed_ready_at"] = BleedReadyAtTu.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => (object)p.Value, StringComparer.Ordinal),
    };
}

internal sealed partial class BattleEquipmentTemporalState
{
    internal BattleMovementAttackState MovementAttack { get; set; } = new();
}

public partial class BattleUnitState
{
    internal BattleMovementAttackState MovementAttackState => EquipmentTemporalState.MovementAttack;
}

internal readonly partial struct BattleUnitReadView
{
    internal bool HasMovementAttackLockedMovePermission
    {
        get
        {
            BattleUnitState unit = ResolveUnit(in this);
            return unit != null
                && BattleEquipmentMovementAttackRules.AllowsLockedMovement(unit);
        }
    }
}
