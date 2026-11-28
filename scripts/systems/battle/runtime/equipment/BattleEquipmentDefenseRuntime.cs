using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentDefenseRuntime
{
    // This narrow expiry pass may run before timeline status ticks. It must not
    // reconcile equipment-bound statuses, whose final tick still belongs to that TU.
    internal static void ExpireTimedGrants(BattleState state, BattleEventBatch batch = null)
    {
        if (state == null) return;
        int now = state.timeline?.current_tu ?? 0;
        foreach (var unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            var defense = unit.EquipmentDefenseState;
            defense.EvaluatedAtTu = now;
            bool changed = false;
            foreach (string key in defense.TimedGrants.Keys.ToArray())
                if (!unit.IsAlive() || defense.TimedGrants[key].ExpiresAtTu <= now)
                {
                    defense.TimedGrants.Remove(key);
                    changed = true;
                }
            if (!changed) continue;
            BattleEquipmentDefenseRules.RefreshTimedGrantCapacity(unit, now);
            batch?.AddChangedUnitId(unit.unit_id);
        }
    }

    internal static void Reconcile(BattleState state, BattleEquipmentAbilityRuntimeService equipment,
        BattleGridService grid, BattleEventBatch batch = null)
    {
        if (state == null || equipment == null) return;
        ExpireTimedGrants(state, batch);
        int now = state.timeline?.current_tu ?? 0;
        var activeGrantSources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            var defense = unit.EquipmentDefenseState;
            var sources = new List<BattleEquipmentDefenseSource>();
            if (unit.IsAlive()) foreach (var binding in equipment.CollectActiveBindings(unit))
                foreach (var profile in binding.Binding.GetProfiles<EquipmentDefenseProfileDefinition>())
                    sources.Add(new(BattleEquipmentDefenseActivationRules.SourceKey(binding.Source, binding.Binding.BindingId, profile.ProfileId), binding.Binding.BindingId, profile, binding.Source.SourceEquipmentInstanceId));
            defense.Sources = sources.AsReadOnly();
            foreach (var source in sources) activeGrantSources.Add($"{unit.unit_id}\u001f{source.Key}");
            var available = sources.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
            foreach (string key in defense.Preparations.Keys.ToArray())
                if (!available.Contains(key)) defense.Preparations.Remove(key);
            foreach (string key in defense.FormExpiresAtTu.Keys.ToArray())
                if (!available.Contains(key) || defense.FormExpiresAtTu[key] <= now) defense.FormExpiresAtTu.Remove(key);
        }
        foreach (var unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            bool changed = false;
            foreach (string key in unit.EquipmentDefenseState.TimedGrants.Keys.ToArray())
            {
                var grant = unit.EquipmentDefenseState.TimedGrants[key];
                // A hidden source omitted from a detached observation is not a confirmed loss.
                // Formal removals explicitly revoke their source's grants before detaching it.
                if (grant.SourceBound && state.TryGetUnitTyped(grant.SourceUnitId, out _)
                    && !activeGrantSources.Contains(key))
                {
                    unit.EquipmentDefenseState.TimedGrants.Remove(key);
                    changed = true;
                }
            }
            if (!changed) continue;
            BattleEquipmentDefenseRules.RefreshTimedGrantCapacity(unit, now);
            batch?.AddChangedUnitId(unit.unit_id);
        }
        BattleEquipmentDefenseRules.RefreshAuraImmunities(state, grid, batch);
    }

    internal static void OnGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context, BattleGridService grid)
    {
        var unit = context?.SourceUnit;
        var state = context?.BattleState;
        if (unit?.IsAlive() != true || state == null || (context.IsPreview && !context.IsDetachedPreview)
            || !state.TryGetUnitTyped(unit.unit_id, out var ownedSource) || !ReferenceEquals(unit, ownedSource)) return;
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
                    foreach (var candidate in BattleEquipmentDefenseRules.TemporaryDefenseTargets(state, grid, unit, context.TargetUnit, aura))
                    {
                        var target = state.GetUnitForWrite(candidate.unit_id);
                        // Use the same protected-entry selection as canonical cleanse_harmful.
                        if (aura.ClearStatusIds.Count > 0)
                            foreach (StringName statusId in BattleHealingRules.SelectCleanseStatuses(target, aura.ClearStatusIds))
                                target.EraseStatusEffect(statusId);
                        if (aura.DurationTu > 0)
                            target.EquipmentDefenseState.TimedGrants[$"{unit.unit_id}\u001f{source.Key}"] =
                                new(BattleEquipmentDefenseRules.BudgetKey(source), checked(now + aura.DurationTu),
                                    aura.ArmorClassBonus, 0, 0, aura.ForcedMoveImmune, aura.ProneImmune, aura.ShoveOnly, aura.StatusId)
                                {
                                    SourceBound = aura.SourceBound,
                                    SourceUnitId = unit.unit_id,
                                    MovementCapacityBonus = aura.MovementCapacityBonus,
                                    OpportunityAttackImmunity = aura.OpportunityAttackImmunity,
                                    StatusImmunityIds = aura.StatusImmunityIds,
                                };
                        BattleEquipmentDefenseRules.RefreshTimedGrantCapacity(target, now);
                        context.Batch?.AddChangedUnitId(target.unit_id);
                    }
                    break;
                case EquipmentTemporaryAllyRallyDefinition rally:
                    Grant(rally.StatusId, rally.Radius, rally.DurationTu, 0, rally.AttackBonus, rally.SaveBonus, false, false, false);
                    break;
            }
            context.Batch?.AddChangedUnitId(unit.unit_id);
            void Grant(StringName statusId, int radius, int duration, int ac, int attack, int save, bool move, bool prone, bool shove)
            {
                foreach (var candidate in state.EnumerateUnitsReadOnly())
                {
                    if (candidate.unit_id == unit.unit_id || !BattleTargetTeamRules.IsUnitValidForFilter(unit, candidate, "ally")
                        || !BattleEquipmentDefenseRules.InReach(state, grid, unit, candidate, radius)) continue;
                    var target = state.GetUnitForWrite(candidate.unit_id);
                    target.EquipmentDefenseState.TimedGrants[$"{unit.unit_id}\u001f{source.Key}"] =
                        new(BattleEquipmentDefenseRules.BudgetKey(source), checked(now + duration), ac, attack, save, move, prone, shove, statusId)
                        { SourceUnitId = unit.unit_id };
                    context.Batch?.AddChangedUnitId(target.unit_id);
                }
            }
        }
    }
}
