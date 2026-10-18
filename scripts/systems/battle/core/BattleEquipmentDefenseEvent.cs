using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct DefenseEventId(long RootBoundaryId, long AttackActionId, int Occurrence);
internal readonly record struct DamagePacketId(long RootBoundaryId, long AttackActionId, long Occurrence, StringName TargetUnitId);

// A plan belongs to exactly one hit/stage/hop/wave, never to the unit snapshot.
internal sealed class BattleEquipmentDefenseEvent : IDisposable
{
    private readonly BattleAttackActionContext _action;
    private readonly BattleEquipmentDefenseEvent _previous;
    internal DefenseEventId Id { get; }
    internal BattleState State { get; }
    internal BattleUnitState Attacker { get; }
    internal IReadOnlyList<BattleUnitState> Targets { get; }
    internal List<BattleEquipmentGuardCandidate> Candidates { get; } = new();
    internal List<BattleEquipmentGuardCandidate> CommittedCandidates { get; } = new();
    internal BattleEquipmentGuardCandidate CommittedCandidate => CommittedCandidates.Count > 0 ? CommittedCandidates[0] : null;
    internal HashSet<StringName> CancelledTargetIds { get; } = new();
    internal bool Disposed { get; private set; }

    internal BattleEquipmentDefenseEvent(BattleAttackActionContext action, DefenseEventId id,
        BattleState state, BattleUnitState attacker, IReadOnlyList<BattleUnitState> targets)
    {
        _action = action; _previous = action.DefenseEvent; Id = id;
        State = state; Attacker = attacker; Targets = targets;
        action.DefenseEvent = this;
    }

    public void Dispose()
    {
        if (Disposed)
        {
            if (ReferenceEquals(_action.DefenseEvent, this)) _action.DefenseEvent = _previous;
            return;
        }
        Disposed = true;
        Candidates.Clear(); CommittedCandidates.Clear(); CancelledTargetIds.Clear();
        if (ReferenceEquals(_action.DefenseEvent, this)) _action.DefenseEvent = _previous;
    }
}

internal sealed class BattleEquipmentGuardCandidate
{
    internal BattleUnitState Protector { get; init; }
    internal BattleEquipmentDefenseSource Source { get; init; }
    internal IReadOnlyDictionary<StringName, int> ReductionBasisPoints { get; init; }
    internal string BudgetKey { get; init; } = "";
    internal string OpportunityGroup { get; init; } = "";
    internal int CooldownTu { get; init; }
    internal bool Automatic { get; init; }
}
