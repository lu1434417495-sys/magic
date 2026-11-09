using System;
using Godot;

public static class BattlePredeterminedRollRules
{
    public static BattlePredeterminedRollPreparation Peek(BattleState state, BattleUnitState unit, PredeterminedCheckKind kind)
    {
        if (unit == null || !unit.IsAlive()) return null;
        var preparation = unit.PredeterminedRolls.Get(kind);
        return preparation != null && preparation.ExpiresAtTu > (state?.timeline?.current_tu ?? 0) ? preparation : null;
    }
    public static bool TryAssign(BattleState state, BattleUnitState source, BattleUnitState target,
        BattlePredeterminedRollSelection selection, long expectedActivation, BattlePredeterminedRollOption option,
        StringName gearSetId, StringName poolId, StringName slotId, int mpRecovery,
        Func<bool> commitExternalUsage, out string reason)
    {
        reason = "predetermined_invalid_selection";
        if (state == null || source == null || target == null || !source.IsAlive() || !target.IsAlive()
            || selection == null || option == null || selection.OptionId != option.OptionId || !option.IsAvailable
            || !Enum.IsDefined(selection.CheckKind) || option.NaturalRoll is < 1 or > 20 || option.DurationTu <= 0) return false;
        if (state.PredeterminedRolls.GetNormalActivation(source.unit_id) != expectedActivation
            || !state.PredeterminedRolls.HasPreparationAvailable(source.unit_id))
        { reason = "predetermined_preparation_spent"; return false; }
        if (Peek(state, target, selection.CheckKind) != null)
        { reason = "predetermined_target_occupied"; return false; }
        if (poolId != "" && (!state.PredeterminedRolls.TryGetAssignableSlot(source.unit_id, gearSetId, poolId, slotId, option.NaturalRoll)
            || option.OptionId != BattlePredeterminedRollState.PoolOptionId(source.unit_id, gearSetId, poolId, slotId)))
        { reason = "predetermined_slot_unavailable"; return false; }
        // External usage commits after all fallible validation. No callbacks occur between
        // the local ledger and target grant commits; failed validation spends nothing.
        if (commitExternalUsage != null && !commitExternalUsage())
        { reason = "predetermined_usage_unavailable"; return false; }
        long id = state.PredeterminedRolls.CommitAssignment(source.unit_id, gearSetId, poolId, slotId, expectedActivation);
        int expires = (int)Math.Min((long)(state.timeline?.current_tu ?? 0) + option.DurationTu, int.MaxValue);
        target.PredeterminedRolls.Set(new(id, selection.CheckKind, option.NaturalRoll,
            source.unit_id, target.unit_id, option.OptionId, expires, poolId == "" ? 0 : Math.Max(mpRecovery, 0)));
        reason = "";
        return true;
    }
    public static bool TryConsume(BattleState state, BattleUnitState unit, PredeterminedCheckKind kind,
        out BattlePredeterminedRollPreparation preparation)
    {
        preparation = Peek(state, unit, kind);
        if (preparation == null || state == null || !state.PredeterminedRolls.TryConsume(preparation.GrantId))
        { preparation = null; return false; }
        unit.PredeterminedRolls.Remove(kind);
        return true;
    }
    public static int Complete(BattleState state, BattlePredeterminedRollPreparation preparation)
    {
        if (state == null || preparation == null || !state.PredeterminedRolls.TryRedeem(preparation.GrantId)) return 0;
        BattleUnitState source = state.GetAliveUnit(preparation.SourceUnitId);
        if (source == null || preparation.MpRecovery <= 0) return 0;
        int before = source.GetCurrentMp();
        int maxMp = Math.Max(source.attribute_snapshot?.GetValue(new StringName("mp_max")) ?? 0, 0);
        source.SetCurrentMp((int)Math.Min((long)before + preparation.MpRecovery, Math.Max(before, maxMp)));
        int recovered = source.GetCurrentMp() - before;
        if (recovered > 0) state.PredeterminedRolls.MarkChangedUnit(source.unit_id);
        return recovered;
    }
    public static void CleanupExpired(BattleState state)
    {
        if (state == null) return;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
            foreach (PredeterminedCheckKind kind in Enum.GetValues<PredeterminedCheckKind>())
                if (unit.PredeterminedRolls.Get(kind) != null && Peek(state, unit, kind) == null)
                    unit.PredeterminedRolls.Remove(kind);
    }
}
