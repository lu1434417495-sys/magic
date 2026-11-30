using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Battle-local clocks. Keys combine the effective equipment source, binding and profile;
// source reconciliation removes them before any later tick after unequipping.
internal static class BattleEquipmentHealingRuntime
{
    private static string Key(BattleEquipmentAbilitySourceReadView source, StringName binding, StringName profile) =>
        $"{source.EffectiveInstanceKey}\u001f{binding}\u001f{profile}";

    internal static void OnGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context,
        BattleEquipmentAbilityRuntimeService equipment, BattleGridService grid)
    {
        if (context?.SourceUnit?.IsAlive() != true || equipment == null || context.BattleState == null) return;
        int now = context.BattleState?.timeline?.current_tu ?? 0;
        foreach (var active in equipment.CollectActiveBindings(context.SourceUnit))
        {
            if (active.Binding.BindingId != context.BindingId) continue;
            foreach (var profile in active.Binding.GetProfiles<EquipmentHealingAreaDefinition>())
            {
                if (profile.ActivationSkillId != context.SkillId) continue;
                if (profile.RequiredSummonStateKey != "" && !context.BattleState.GetUnitsTyped().Any(unit =>
                    unit?.IsAlive() == true && unit.SummonState.IsSummoned
                    && unit.SummonState.SourceUnitId == context.SourceUnit.unit_id
                    && unit.SummonState.SourceEquipmentInstanceId == active.Source.SourceEquipmentInstanceId
                    && unit.SummonState.BindingId == active.Binding.BindingId
                    && unit.SummonState.StateKey == profile.RequiredSummonStateKey)) continue;
                if (context.IsPreview)
                {
                    PreviewArea(context, profile, grid, now);
                    continue;
                }
                string key = Key(active.Source, active.Binding.BindingId, profile.ProfileId);
                context.SourceUnit.EquipmentTemporalState.HealingAreas[key] = new(
                    context.SourceUnit.GetAnchorCoord(), checked(now + profile.TickIntervalTu),
                    checked(now + profile.DurationTu), profile.Radius, profile.TickIntervalTu,
                    profile.HealMaxHpPercent, profile.MaxTargets);
                var center = context.SourceUnit.GetAnchorCoord();
                context.Batch?.AddLogLine($"{context.SourceUnit.display_name} 在中心({center.X},{center.Y})建立固定治疗区，半径{profile.Radius}格，持续{profile.DurationTu} TU；每{profile.TickIntervalTu} TU治疗一次，首跳延迟生效。");
            }
        }
    }

    private static void PreviewArea(BattleEquipmentAbilityGrantedSkillUsedContext context,
        EquipmentHealingAreaDefinition profile, BattleGridService grid, int now)
    {
        if (grid == null || context.PreviewActionSink == null) return;
        Vector2I center = context.SourceUnit.GetAnchorCoord();
        int tick = checked(now + profile.TickIntervalTu);
        var potential = SelectTargets(context.BattleState, grid, context.SourceUnit, center, profile.Radius, profile.MaxTargets)
            .Select(target => {
                int raw = BattleCombatEffectTargetRules.ResolveHealMaxHpPercentAmount(target, profile.HealMaxHpPercent);
                int adjusted = BattleStatusModifierRules.ApplyHealMultiplier(target, raw, BattleHealingOriginKind.HealOverTimeTick, tick);
                int missing = Math.Max((target.attribute_snapshot?.GetValue("hp_max") ?? 0) - target.GetCurrentHp(), 0);
                int amount = Math.Min(adjusted, missing);
                return new BattleEquipmentHealingGrantPreview(target.unit_id, amount, amount);
            }).ToArray();
        context.PreviewActionSink(new BattleEquipmentAbilityActionPreviewResult {
            BindingId = context.BindingId, ActionId = profile.ProfileId, ActionKind = "healing_area",
            TriggerSkillId = context.SkillId, TriggerProbabilityBasisPoints = 10000,
            Guaranteed = true, Applied = true,
            HealingArea = new BattleEquipmentHealingAreaPreview(center, profile.Radius, profile.DurationTu, tick, potential),
        });
    }

    private static BattleUnitState[] SelectTargets(BattleState state, BattleGridService grid,
        BattleUnitState source, Vector2I center, int radius, int maxTargets) =>
        state.GetUnitsTyped().Where(target => target?.IsAlive() == true
            && !BattleTemporalStatusService.HasTimeStasis(target)
            && target.faction_id == source.faction_id
            && BattleGridDistanceService.GetDistanceFromUnitToCoord(target, center) <= radius
            && target.GetOccupiedCoordsTyped().Any(cell => BattleObservationRules.HasClearCellPath(state, grid, center, cell, blockBarriers: true)))
            .OrderBy(target => BattleCombatEffectTargetRules.GetHpPercentBasisPoints(target))
            .ThenBy(target => target.unit_id.ToString(), StringComparer.Ordinal)
            .Take(maxTargets).ToArray();

    internal static void Reconcile(BattleState state, BattleEquipmentAbilityRuntimeService equipment)
    {
        if (state == null || equipment == null) return;
        int now = state.timeline?.current_tu ?? 0;
        var bindingBuffer = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>();
        foreach (var unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            var temporal = unit.EquipmentTemporalState;
            var areaKeys = new HashSet<string>(StringComparer.Ordinal);
            var stationaryKeys = new HashSet<string>(StringComparer.Ordinal);
            if (unit.IsAlive())
                foreach (var active in equipment.CollectActiveBindings(unit, bindingBuffer))
                {
                    foreach (var p in active.Binding.GetProfiles<EquipmentHealingAreaDefinition>())
                        areaKeys.Add(Key(active.Source, active.Binding.BindingId, p.ProfileId));
                    foreach (var p in active.Binding.GetProfiles<EquipmentStationaryHealingDefinition>())
                    {
                        string key = Key(active.Source, active.Binding.BindingId, p.ProfileId);
                        stationaryKeys.Add(key);
                        Vector2I pos = unit.GetAnchorCoord();
                        if (!temporal.StationaryHealing.TryGetValue(key, out var clock) || clock.Position != pos || clock.MovementEpoch != unit.EquipmentDefenseState.MovementEpoch)
                            temporal.StationaryHealing[key] = new(pos, unit.EquipmentDefenseState.MovementEpoch, checked(now + p.TickIntervalTu), p.TickIntervalTu, p.HealAmount);
                    }
                }
            foreach (string key in temporal.HealingAreas.Keys.ToArray())
                if (!areaKeys.Contains(key)) temporal.HealingAreas.Remove(key);
            foreach (string key in temporal.StationaryHealing.Keys.ToArray())
                if (!stationaryKeys.Contains(key)) temporal.StationaryHealing.Remove(key);
        }
    }

    // Stationary regeneration runs on personal time. Shift its absolute next
    // deadline for every timeline step that began in time stasis; area clocks
    // remain on the battlefield timeline.
    internal static bool AdvanceFrozenStationaryTimers(BattleUnitState unit, int elapsedTu)
    {
        if (unit == null || elapsedTu <= 0) return false;
        var clocks = unit.EquipmentTemporalState.StationaryHealing;
        foreach (string key in clocks.Keys.ToArray())
            clocks[key] = clocks[key] with { NextTu = checked(clocks[key].NextTu + elapsedTu) };
        return clocks.Count > 0;
    }

    internal static bool HasClocks(BattleState state) => state?.GetUnitsTyped().Any(unit => unit != null
        && (unit.EquipmentTemporalState.HealingAreas.Count > 0 || unit.EquipmentTemporalState.StationaryHealing.Count > 0)) == true;

    internal static void Process(BattleState state, BattleGridService grid, BattleEventBatch batch)
    {
        if (state == null || grid == null || batch == null) return;
        int now = state.timeline?.current_tu ?? 0;
        foreach (var source in state.GetUnitsTyped().ToArray())
        {
            if (source?.IsAlive() != true) continue;
            var temporal = source.EquipmentTemporalState;
            if (!BattleTemporalStatusService.HasTimeStasis(source))
            {
                foreach (string key in temporal.StationaryHealing.Keys.ToArray())
                {
                    var clock = temporal.StationaryHealing[key];
                    while (clock.NextTu <= now)
                    {
                        Heal(source, clock.HealAmount, clock.NextTu, batch);
                        clock = clock with { NextTu = checked(clock.NextTu + clock.IntervalTu) };
                    }
                    temporal.StationaryHealing[key] = clock;
                }
            }
            foreach (string key in temporal.HealingAreas.Keys.ToArray())
            {
                var clock = temporal.HealingAreas[key];
                while (clock.NextTu <= now && clock.NextTu <= clock.ExpiresTu)
                {
                    var candidates = SelectTargets(state, grid, source, clock.Center, clock.Radius, clock.MaxTargets);
                    foreach (var target in candidates)
                        Heal(target, BattleCombatEffectTargetRules.ResolveHealMaxHpPercentAmount(target, clock.HealPercent), clock.NextTu, batch);
                    clock = clock with { NextTu = checked(clock.NextTu + clock.IntervalTu) };
                }
                if (now >= clock.ExpiresTu) temporal.HealingAreas.Remove(key);
                else temporal.HealingAreas[key] = clock;
            }
        }
    }

    private static void Heal(BattleUnitState target, int amount, int now, BattleEventBatch batch)
    {
        int adjusted = BattleStatusModifierRules.ApplyHealMultiplier(target, amount, BattleHealingOriginKind.HealOverTimeTick, now);
        int restored = target.ApplyHealing(adjusted, target.attribute_snapshot?.GetValue("hp_max") ?? 0);
        if (restored > 0) batch.AddChangedUnitId(target.unit_id);
    }
}
