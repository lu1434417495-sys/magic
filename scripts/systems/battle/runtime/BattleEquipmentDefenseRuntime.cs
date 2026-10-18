using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentDefenseRuntime
{
    internal static void Reconcile(BattleState state, BattleEquipmentAbilityRuntimeService equipment, BattleGridService grid)
    {
        if (state == null || equipment == null) return;
        int now = state.timeline?.current_tu ?? 0;
        foreach (var unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            var defense = unit.EquipmentDefenseState;
            var sources = new List<BattleEquipmentDefenseSource>();
            if (unit.IsAlive()) foreach (var binding in equipment.CollectActiveBindings(unit))
                foreach (var profile in binding.Binding.DefenseProfiles)
                    sources.Add(new(BattleEquipmentDefenseActivationRules.SourceKey(binding.Source, binding.Binding.BindingId, profile.ProfileId), binding.Binding.BindingId, profile, binding.Source.SourceEquipmentInstanceId));
            defense.Sources = sources.AsReadOnly();
            var available = sources.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
            foreach (string key in defense.Preparations.Keys.ToArray())
                if (!available.Contains(key)) defense.Preparations.Remove(key);
            foreach (string key in defense.FormExpiresAtTu.Keys.ToArray())
                if (!available.Contains(key) || defense.FormExpiresAtTu[key] <= now) defense.FormExpiresAtTu.Remove(key);
            foreach (string key in defense.TimedGrants.Keys.ToArray())
                if (defense.TimedGrants[key].ExpiresAtTu <= now) defense.TimedGrants.Remove(key);
            defense.AuraForcedMoveImmune = defense.AuraProneImmune = false;
        }
        BattleEquipmentDefenseRules.RefreshAuraImmunities(state, grid);
    }

    internal static void OnGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context, BattleGridService grid)
    {
        var unit = context?.SourceUnit;
        var state = context?.BattleState;
        if (unit == null || state == null) return;
        int now = state.timeline?.current_tu ?? 0;
        foreach (var source in unit.EquipmentDefenseState.Sources)
        {
            if (source.BindingId != context.BindingId || BattleEquipmentDefenseActivationRules.ActivationSkill(source.Profile) != context.SkillId) continue;
            switch (source.Profile)
            {
                case EquipmentPreparedGuardDefenseDefinition guard:
                    foreach (var other in unit.EquipmentDefenseState.Sources)
                        if (other.Profile is EquipmentPreparedGuardDefenseDefinition previous
                            && previous.OpportunityGroupId == guard.OpportunityGroupId)
                            unit.EquipmentDefenseState.Preparations.Remove(other.Key);
                    unit.EquipmentDefenseState.Preparations[source.Key] = new(context.SkillId, unit.unit_id);
                    break;
                case EquipmentFortressFormDefenseDefinition form:
                    unit.EquipmentDefenseState.FormExpiresAtTu[source.Key] = checked(now + form.DurationTu);
                    break;
                case EquipmentCoverInterceptionDefenseDefinition:
                case EquipmentDamageRedirectDefenseDefinition:
                    unit.EquipmentDefenseState.Preparations[source.Key] = new(context.SkillId, context.TargetUnit?.unit_id ?? new StringName(""));
                    break;
                case EquipmentTemporaryAllyDefenseDefinition aura:
                    Grant(aura.StatusId, aura.Radius, aura.DurationTu, aura.ArmorClassBonus, 0, 0, aura.ForcedMoveImmune, aura.ProneImmune, aura.ShoveOnly);
                    break;
                case EquipmentTemporaryAllyRallyDefinition rally:
                    Grant(rally.StatusId, rally.Radius, rally.DurationTu, 0, rally.AttackBonus, rally.SaveBonus, false, false, false);
                    break;
            }
            context.Batch?.AddChangedUnitId(unit.unit_id);
            void Grant(StringName statusId, int radius, int duration, int ac, int attack, int save, bool move, bool prone, bool shove)
            {
                foreach (var target in state.GetUnitsTyped())
                {
                    if (target?.unit_id == unit.unit_id || !BattleTargetTeamRules.IsUnitValidForFilter(unit, target, "ally")
                        || !BattleEquipmentDefenseRules.InReach(state, grid, unit, target, radius)) continue;
                    target.EquipmentDefenseState.TimedGrants[$"{unit.unit_id}\u001f{source.Key}"] =
                        new(BattleEquipmentDefenseRules.BudgetKey(source), checked(now + duration), ac, attack, save, move, prone, shove, statusId);
                    context.Batch?.AddChangedUnitId(target.unit_id);
                }
            }
        }
    }
}
