using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly record struct BattleTemporarySkillObservationFact(StringName ObserverId, StringName SkillId, int Level, int ObservedAtTu);

internal static class BattleTemporarySkillObservationRules
{
    internal static IReadOnlyList<BattleTemporarySkillObservationFact> Capture(BattleState state, BattleGridService grid,
        BattleUnitState caster, SkillDefinition skill, int level,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        var facts = new List<BattleTemporarySkillObservationFact>();
        if (state == null || grid == null || caster == null || skill == null) return facts.AsReadOnly();
        int now = state.timeline?.current_tu ?? 0;
        foreach (var observer in state.AliveUnits())
        {
            if (observer.unit_id == caster.unit_id) continue;
            var profiles = BattleTemporarySkillRules.GetProfiles(observer, bindings)
                .Where(p => p.AllowedSkillIds.Contains(skill.SkillId) && p.ObservationCapacity > 0).ToArray();
            int radius = profiles.Select(p => p.ObservationRadius).DefaultIfEmpty(0).Max();
            if (radius <= 0 || grid.GetDistanceBetweenUnits(observer, caster) > radius
                || !CanPersonallyObserve(state, grid, observer, caster)) continue;
            facts.Add(new(observer.unit_id, skill.SkillId, level, now));
        }
        return facts.AsReadOnly();
    }

    internal static bool CanPersonallyObserve(BattleState state, BattleGridService grid, BattleUnitState observer, BattleUnitState target)
    {
        if (observer?.IsAlive() != true || target == null || observer.HasStatusEffect("blind")
            || BattleConcealmentRules.CaptureQualification(target, observer.faction_id).HiddenUndetected) return false;
        bool clear = false;
        foreach (var ray in BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, observer, target))
        {
            if (BattleObservationRules.IsCellObscuredForObserver(state, grid, observer, target, ray.TargetCell)) continue;
            if (ray.SupercoverCells.Any(cell => BattleObservationRules.IsSmokeCell(state, cell))) continue;
            clear = true; break;
        }
        if (!clear) return false;
        return !BattleConcealmentRules.IsInvisible(target)
            || BattleEquipmentSpatialRules.HasTrueSight(observer, state.timeline?.current_tu ?? 0, grid.GetDistanceBetweenUnits(observer, target))
            || BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, observer, target);
    }

    internal static void Settle(BattleState state, BattleEquipmentSpellCast cast,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        if (state == null || cast == null) return;
        foreach (var fact in cast.TemporarySkillObservations)
        {
            var observer = state.GetUnit(fact.ObserverId);
            if (observer?.IsAlive() != true) continue;
            int capacity = BattleTemporarySkillRules.GetProfiles(observer, bindings)
                .Where(p => p.AllowedSkillIds.Contains(fact.SkillId)).Select(p => p.ObservationCapacity).DefaultIfEmpty(0).Max();
            observer.TemporarySkills.Observe(fact.SkillId, fact.Level, fact.ObservedAtTu, capacity);
        }
    }
}
