using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentAreaVisualSnapshot(StringName SourceUnitId, StringName DamageTag,
    int RemainingTu, IReadOnlyList<Vector2I> Cells);

internal static class BattleEquipmentAreaVisualSnapshotCapture
{
    internal static IReadOnlyList<BattleEquipmentAreaVisualSnapshot> Capture(BattleState state,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings = null)
    {
        var result = new List<BattleEquipmentAreaVisualSnapshot>();
        if (state == null) return result.AsReadOnly();
        using var grid = new BattleGridService();
        int now = state.timeline?.current_tu ?? 0;
        foreach (var area in state.EquipmentMovingAreaState.Activations.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value))
        {
            var source = state.GetUnit(area.SourceUnitId);
            if (source?.IsAlive() != true || area.ExpiresAtTu <= now) continue;
            if (!BattleObservationRules.ResolveForFaction(state, grid,
                    BattleObservationRules.GetPlayerFaction(state), source).CanTarget) continue;
            var cells = new List<Vector2I>();
            foreach (var cell in state.Cells())
                if (BattleEquipmentMovingAreaRules.CoversCell(state, grid, source, cell.coord, area.Radius))
                    cells.Add(cell.coord);
            result.Add(new(source.unit_id, area.DamageTag, area.ExpiresAtTu - now, cells.AsReadOnly()));
        }
        if (bindings != null)
        foreach (BattleUnitState source in state.GetUnitsTyped())
        {
            if (source?.IsAlive() != true || !BattleObservationRules.ResolveForFaction(state, grid,
                BattleObservationRules.GetPlayerFaction(state), source).CanTarget) continue;
            foreach (BattleEquipmentAbilitySourceReadView equipmentSource in source.GetEquipmentAbilitySourcesReadViewTyped())
            {
                if (equipmentSource?.AbilityIds == null) continue;
                foreach (StringName bindingId in equipmentSource.AbilityIds)
                {
                    if (!bindings.TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding)
                        || binding == null || binding.ActivationStatusId != "") continue;
                    foreach (EquipmentCheckAuraDefinition aura in binding.GetProfiles<EquipmentCheckAuraDefinition>())
                    {
                        // Only temporary activated fields need a persistent range overlay.
                        if (aura.RequiredStatusId == "" || aura.SelfOnly || aura.Radius <= 0
                            || aura.EnvironmentTag != "" && state.GetEnvironmentSnapshot()?.HasGlobalTag(aura.EnvironmentTag) != true)
                            continue;
                        int remaining = BattleEquipmentCheckAuraRules.RequiredOwnedStatusRemainingTu(
                            state, source, equipmentSource, binding, aura.RequiredStatusId);
                        if (remaining <= 0) continue;
                        var cells = state.Cells().Where(cell => BattleEquipmentCheckAuraRules.CoversCell(state, grid, source, cell.coord, aura))
                            .Select(cell => cell.coord).ToArray();
                        result.Add(new(source.unit_id, "", remaining, Array.AsReadOnly(cells)));
                    }
                }
            }
        }
        return result.AsReadOnly();
    }
}
