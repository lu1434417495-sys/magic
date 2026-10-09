using System;
using System.Linq;
using System.Collections.Generic;
using Godot;

// Synchronous capture only. Reserve before reactions so nested actions retain their order.
internal sealed class BattleChainPresentationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleEventBatch _batch;
    private readonly string _animationProfileId;
    private readonly BattleActionUnitSnapshot _sourceBefore;
    private readonly List<BattleChainPresentationHop> _hops = new();
    private readonly List<BattleUnitState> _units = new();
    private readonly BattlePresentationParticipantCapture _participants;
    private bool _protectedFumble;
    private bool _backlash;
    private bool _disposed;

    internal static bool IsLightningChain(IReadOnlyList<CombatEffectDefinition> effects)
    {
        bool chain = false;
        bool lightning = false;
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
        {
            if (effect?.EffectKind == BattleEffectKind.ChainDamage && effect.ChainDamage != null)
                chain = true;
            if (effect?.EffectKind == BattleEffectKind.Damage && effect.DamageTag == (StringName)"lightning")
                lightning = true;
        }
        return chain && lightning;
    }

    internal BattleChainPresentationCapture(BattleState state, BattleUnitState source,
        BattleEventBatch batch, BattleActionUnitSnapshot sourceBefore = null, string animationProfileId = "")
    {
        _state = state;
        _source = source;
        _batch = batch;
        _animationProfileId = animationProfileId;
        _sourceBefore = sourceBefore ?? BattleActionUnitSnapshotCapture.Snapshot(state, source);
        _units.Add(source);
        _participants = new BattlePresentationParticipantCapture(state, batch, source);
    }

    internal void BeginHop()
    {
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Checkpoint(BattlePresentationCheckpointKind.BeforeContact, _hops.Count);
    }

    internal void SetSpellControl(BattleSpellControlResult control)
    {
        _protectedFumble = control.FumbleProtected;
        _backlash = control.BacklashTriggered;
    }

    internal BattleActionUnitSnapshot Snapshot(BattleUnitState unit)
    {
        var snapshot = BattleActionUnitSnapshotCapture.Snapshot(_state, unit);
        return snapshot != null && _state.GetUnit(snapshot.UnitId) == null
            ? snapshot with { IsAlive = false } : snapshot;
    }

    internal BattleActionUnitSnapshot SnapshotOrigin(StringName unitId)
    {
        // A defeat reaction may remove the previous target from the state index.
        // Keep the actual unit observed at contact until this synchronous action ends.
        foreach (BattleUnitState unit in _units)
            if (unit.unit_id == unitId) return Snapshot(unit);
        return Snapshot(_state.GetUnit(unitId));
    }

    internal void RecordHop(BattleActionUnitSnapshot origin, BattleActionUnitSnapshot before,
        BattleUnitState target, Vector2I originCoord, Vector2I targetCoord,
        bool conductive, BattleBarrierInteractionResult barrier, AttackEffectResolutionResult result = default)
    {
        if (!_units.Contains(target)) _units.Add(target);
        bool saved = false;
        foreach (DamageEventResult damageEvent in result.DamageEvents ?? Array.Empty<DamageEventResult>())
            saved |= damageEvent.SaveSuccess;
        bool shocked = false;
        if (result.StatusEffectIds != null)
            foreach (StringName statusId in result.StatusEffectIds)
                shocked |= statusId == (StringName)"shocked";
        _hops.Add(new BattleChainPresentationHop(origin, before, Snapshot(target),
            originCoord, targetCoord, conductive, barrier.Blocked, barrier.BlockedCoord,
            result.HpDamage, result.ShieldAbsorbed, saved, shocked, barrier.Contact)
            { DamagePresentation = BattleDamagePresentation.From(result) });
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact, _hops.Count - 1);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var after = new List<BattleActionUnitSnapshot>(_units.Count);
        foreach (BattleUnitState unit in _units) after.Add(Snapshot(unit));
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Complete(new BattleChainPresentation(BattleChainPresentationStyle.Lightning,
            _sourceBefore, Snapshot(_source), Array.AsReadOnly(_hops.ToArray()), after.AsReadOnly(),
            _protectedFumble, _backlash) { AnimationProfileId = _animationProfileId,
                BarrierInteractions = BattleBarrierPresentation.Freeze(_hops.Select(hop => hop.BarrierContact)) });
    }
}
