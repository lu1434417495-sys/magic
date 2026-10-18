using System;
using Godot;

internal readonly record struct BattleTemporaryHitPointSourceIdentity(
    StringName SourceUnitId,
    StringName SourceInstanceId,
    StringName SourceAbilityId
)
{
    internal static BattleTemporaryHitPointSourceIdentity None =>
        new(default, default, default);
}

internal readonly record struct BattleUnitTemporaryHitPointSnapshot(
    int Remaining,
    int ExpiresTu,
    BattleTemporaryHitPointSourceIdentity SourceIdentity
)
{
    internal static BattleUnitTemporaryHitPointSnapshot Empty =>
        new(0, -1, BattleTemporaryHitPointSourceIdentity.None);
}

internal readonly record struct BattleTemporaryHitPointDrainResult(
    int Absorbed,
    bool Depleted
);

internal sealed class BattleUnitTemporaryHitPointState
{
    private int _remaining;
    private int _expiresTu = -1;
    private BattleTemporaryHitPointSourceIdentity _sourceIdentity;

    internal BattleUnitTemporaryHitPointSnapshot CaptureRaw() =>
        new(_remaining, _expiresTu, _sourceIdentity);

    internal BattleUnitTemporaryHitPointSnapshot CaptureAt(int currentTu)
    {
        return IsActiveAt(currentTu)
            ? CaptureRaw()
            : BattleUnitTemporaryHitPointSnapshot.Empty;
    }

    internal bool CanImprove(int amount, int expiresTu, int currentTu)
    {
        if (amount <= 0 || expiresTu <= currentTu)
            return false;
        if (!IsActiveAt(currentTu))
            return true;
        return amount > _remaining
            || (amount == _remaining && expiresTu > _expiresTu);
    }

    internal bool Grant(
        int amount,
        int expiresTu,
        BattleTemporaryHitPointSourceIdentity sourceIdentity,
        int currentTu
    )
    {
        if (!CanImprove(amount, expiresTu, currentTu))
            return false;
        _remaining = amount;
        _expiresTu = expiresTu;
        _sourceIdentity = sourceIdentity;
        return true;
    }

    internal BattleTemporaryHitPointDrainResult Drain(int requestedDamage, int currentTu)
    {
        ExpireAt(currentTu);
        int absorbed = Math.Min(Math.Max(requestedDamage, 0), _remaining);
        _remaining -= absorbed;
        bool depleted = absorbed > 0 && _remaining <= 0;
        if (depleted)
            Clear();
        return new BattleTemporaryHitPointDrainResult(absorbed, depleted);
    }

    internal bool ExpireAt(int currentTu)
    {
        if (_remaining <= 0 || _expiresTu <= currentTu)
        {
            bool changed = _remaining > 0 || _expiresTu >= 0;
            Clear();
            return changed;
        }
        return false;
    }

    private bool IsActiveAt(int currentTu) =>
        _remaining > 0 && _expiresTu > currentTu;

    internal void Clear()
    {
        _remaining = 0;
        _expiresTu = -1;
        _sourceIdentity = BattleTemporaryHitPointSourceIdentity.None;
    }

    internal BattleUnitTemporaryHitPointState DuplicateState()
    {
        var result = new BattleUnitTemporaryHitPointState();
        result.RestoreRaw(CaptureRaw());
        return result;
    }

    internal void RestoreRaw(BattleUnitTemporaryHitPointSnapshot snapshot)
    {
        _remaining = snapshot.Remaining;
        _expiresTu = snapshot.ExpiresTu;
        _sourceIdentity = snapshot.SourceIdentity;
    }
}
