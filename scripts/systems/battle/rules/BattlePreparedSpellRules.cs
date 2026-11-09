using System;
using Godot;

internal static class BattlePreparedSpellRules
{
    internal static BattleEquipmentUsageOwnerKey Owner(BattleUnitState unit, BattleEquipmentSpellSource source) =>
        BattleEquipmentUsageOwnerKey.GearSetBattle(unit?.unit_id ?? new StringName(""), source.GearSetId ?? new StringName(""));

    internal static BattlePreparedSpellOptionSnapshot Query(BattleState state, BattleUnitState unit,
        BattleEquipmentSpellCast cast, int normalMpCost)
    {
        if (state == null || unit?.IsAlive() != true || cast?.IsSpell != true || cast.IsEquipmentTriggered)
            return BattlePreparedSpellOptionSnapshot.None;
        foreach (var source in cast.Sources)
        {
            var modifier = source.Modifier;
            if (modifier.PreparedMpCostReductionPercent <= 0 || !Owner(unit, source).IsValid) continue;
            int left = Math.Max(0, modifier.PreparedMaxUsesPerBattle
                - state.GetEquipmentPeriodUses(Owner(unit, source), modifier.PreparedUsageKey));
            return new(modifier.ModifierId, modifier.PreparedMpCostReductionPercent, left,
                left > 0 && normalMpCost > 0);
        }
        return BattlePreparedSpellOptionSnapshot.None;
    }

    internal static bool Available(BattleState state, BattleUnitState unit, BattleEquipmentSpellCast cast)
    {
        if (cast == null || cast.PreparedModifierId == "") return true;
        if (cast.PreparedBaseMpCost <= 0) return false;
        var option = Query(state, unit, cast, cast.NormalMpCost(cast.PreparedBaseMpCost));
        return option.Available && option.ModifierId == cast.PreparedModifierId;
    }

    // The caller preflights all page/optional-damage/resource costs before this commit.
    // This ledger lives on BattleState so refreshing the wearer's projection cannot refill it.
    internal static bool Commit(BattleState state, BattleUnitState unit, BattleEquipmentSpellCast cast)
    {
        if (cast == null || cast.PreparedModifierId == "") return true;
        if (!Available(state, unit, cast)) return false;
        foreach (var source in cast.Sources)
            if (source.Modifier.ModifierId == cast.PreparedModifierId)
                return state.TryCommitEquipmentPeriodUse(Owner(unit, source), source.Modifier.PreparedUsageKey,
                    source.Modifier.PreparedMaxUsesPerBattle, state.timeline?.current_tu ?? 0, 0);
        return false;
    }
}
