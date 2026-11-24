using System;
using System.Linq;
using Godot;

internal static class BattleEquipmentInsightRuntime
{
    internal static void Complete(BattleEquipmentAbilityRuntimeService runtime, BattleUnitState owner,
        BattleEquipmentSpellCast cast, int now)
    {
        if (cast == null || !cast.Committed || !cast.ResolutionCompleted || !owner.IsAlive()) return;
        bool active = runtime.CollectActiveBindings(owner).Any(b => b.Binding.GetProfiles<EquipmentSpellModifierDefinition>().Any(m => m.InsightDurationTu > 0));
        if (!active) return;
        if (cast.InsightConsumed)
            runtime.GetEquipmentRitualRuntime()?.OnInsightConsumed(owner, now);
        else if (cast.IsSpell && cast.InsightProfile != null)
            foreach (StringName id in cast.InsightAffectedTargets)
                if (runtime.GetBattleState().TryGetUnitTyped(id, out var target) && target.IsAlive())
                    owner.EquipmentInsightState.Marks[id] = checked(now + cast.InsightProfile.InsightDurationTu);
    }

    internal static void OnUnitDefeated(BattleState state, BattleUnitState defeated)
    {
        if (defeated == null) return;
        defeated.EquipmentInsightState.Marks.Clear();
        if (state == null) return;
        foreach (var owner in state.GetUnitsTyped())
            owner?.EquipmentInsightState.Marks.Remove(defeated.unit_id);
    }

    internal static void Prune(BattleEquipmentAbilityRuntimeService runtime, BattleUnitState owner)
    {
        if (owner == null) return;
        if (!owner.IsAlive() || !runtime.CollectActiveBindings(owner).Any(b => b.Binding.GetProfiles<EquipmentSpellModifierDefinition>().Any(m => m.InsightDurationTu > 0)))
        { owner.EquipmentInsightState.Marks.Clear(); return; }
        var state = runtime.GetBattleState();
        int now = state?.timeline?.current_tu ?? 0;
        foreach (var pair in owner.EquipmentInsightState.Marks.ToArray())
            if (pair.Value <= now || state == null || !state.TryGetUnitTyped(pair.Key, out var target) || !target.IsAlive())
                owner.EquipmentInsightState.Marks.Remove(pair.Key);
    }
}
