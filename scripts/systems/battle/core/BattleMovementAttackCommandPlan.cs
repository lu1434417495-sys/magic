using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleMovementAttackCandidate(BattleMovementAttackSource Source,
    int CharacterLevel, int AgilityModifier, int DiceCount, int FlatBonus, int StraightSteps, long NormalActionSerial);
internal sealed record BattleMovementAttackHit(BattleMovementAttackCandidate Candidate,
    StringName TargetUnitId, long AttackActionId, int EffectOrdinal, bool QualifiedHpDamage);

// A frozen command package. Reservations belong to the root, never the shared definition.
internal sealed class BattleMovementAttackCommandPlan
{
    internal IReadOnlyList<BattleMovementAttackCandidate> Candidates { get; }
    private readonly Dictionary<StringName, BattleMovementAttackHit> _hits = new();
    private bool _completed;
    internal BattleMovementAttackCommandPlan(IReadOnlyList<BattleMovementAttackCandidate> candidates) => Candidates = candidates;
    internal bool IsReserved(StringName group) => _hits.ContainsKey(group);
    internal bool TryReserve(BattleUnitState actor, StringName target, long action, int ordinal,
        BattleMovementAttackCandidate candidate)
    {
        var group = candidate.Source.Profile.GroupId;
        if (_hits.ContainsKey(group)) return false;
        if (actor.MovementAttackState.NormalActionSerial == candidate.NormalActionSerial
            && !actor.MovementAttackState.TryConsume(group)) return false;
        _hits.Add(group, new(candidate, target, action, ordinal, false));
        return true;
    }
    internal void ObserveHpDamage(StringName target, long action, int ordinal, int hpDamage, string sourceKey, StringName damageSourceGroup)
    {
        if (hpDamage <= 0 || string.IsNullOrEmpty(sourceKey)) return;
        foreach (var pair in _hits.ToArray())
            if (pair.Value.TargetUnitId == target && pair.Value.AttackActionId == action
                && pair.Value.EffectOrdinal == ordinal && pair.Value.Candidate.Source.SourceKey == sourceKey
                && pair.Value.Candidate.Source.Profile.GroupId == damageSourceGroup)
                _hits[pair.Key] = pair.Value with { QualifiedHpDamage = true };
    }
    internal IReadOnlyList<BattleMovementAttackHit> Hits => _hits.Values.ToArray();
    internal IReadOnlyList<BattleMovementAttackHit> TakeCompletions()
    {
        if (_completed) return Array.Empty<BattleMovementAttackHit>();
        _completed = true;
        return Hits;
    }
    internal BattleMovementAttackCommandPlan Clone()
    {
        var copy = new BattleMovementAttackCommandPlan(Candidates) { _completed = _completed };
        foreach (var pair in _hits) copy._hits.Add(pair.Key, pair.Value);
        return copy;
    }
    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    { ["state"] = CaptureReservations().OrderBy(s => s, StringComparer.Ordinal).ToArray() };
    internal IEnumerable<string> CaptureReservations()
    {
        yield return $"movement_attack_completed:{_completed}";
        foreach (var c in Candidates)
            yield return $"movement_attack_candidate:{c.Source.SourceKey}:{c.Source.Profile.ProfileId}:{c.CharacterLevel}:{c.AgilityModifier}:{c.DiceCount}:{c.FlatBonus}:{c.StraightSteps}:{c.NormalActionSerial}";
        foreach (var h in _hits.Values)
            yield return $"movement_attack_hit:{h.TargetUnitId}:{h.AttackActionId}:{h.EffectOrdinal}:{h.QualifiedHpDamage}";
    }
}
