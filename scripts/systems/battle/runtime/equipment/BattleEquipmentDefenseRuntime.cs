using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentDefenseRuntime
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName FilterAlly = "ally";

    // This narrow expiry pass may run before timeline status ticks. It must not
    // reconcile equipment-bound statuses, whose final tick still belongs to that TU.
    internal static void ExpireTimedGrants(BattleState state, BattleEventBatch batch = null)
    {
        if (state == null) return;
        ExpireTimedGrants(state.GetUnitsTyped(), state.timeline?.current_tu ?? 0, batch);
    }

    private static void ExpireTimedGrants(List<BattleUnitState> units, int now, BattleEventBatch batch)
    {
        List<string> expiredKeys = null;
        foreach (var unit in units)
        {
            if (unit == null) continue;
            var defense = unit.EquipmentDefenseState;
            defense.EvaluatedAtTu = now;
            if (defense.TimedGrants.Count == 0) continue;
            bool alive = unit.IsAlive();
            expiredKeys?.Clear();
            foreach (var entry in defense.TimedGrants)
                if (!alive || entry.Value.ExpiresAtTu <= now)
                    (expiredKeys ??= new List<string>()).Add(entry.Key);
            if (expiredKeys == null || expiredKeys.Count == 0) continue;
            foreach (string key in expiredKeys)
                defense.TimedGrants.Remove(key);
            BattleEquipmentDefenseRules.RefreshTimedGrantCapacity(unit, now);
            batch?.AddChangedUnitId(unit.unit_id);
        }
    }

    internal static void Reconcile(BattleState state, BattleEquipmentAbilityRuntimeService equipment,
        BattleGridService grid, BattleEventBatch batch = null)
    {
        if (state == null || equipment == null) return;
        int now = state.timeline?.current_tu ?? 0;
        List<BattleUnitState> units = state.GetUnitsTyped();
        ExpireTimedGrants(units, now, batch);
        bool anySourceBoundGrants = false;
        foreach (var unit in units)
        {
            if (unit == null || unit.EquipmentDefenseState.TimedGrants.Count == 0) continue;
            foreach (var grant in unit.EquipmentDefenseState.TimedGrants.Values)
                if (grant.SourceBound) { anySourceBoundGrants = true; break; }
            if (anySourceBoundGrants) break;
        }
        HashSet<string> activeGrantSources = anySourceBoundGrants
            ? new HashSet<string>(StringComparer.Ordinal)
            : null;
        var bindingBuffer = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>(8);
        HashSet<string> available = null;
        List<string> keysToRemove = null;
        foreach (var unit in units)
        {
            if (unit == null) continue;
            var defense = unit.EquipmentDefenseState;
            List<BattleEquipmentDefenseSource> sources = null;
            if (unit.IsAlive())
            {
                equipment.CollectActiveBindings(unit, bindingBuffer, BattleEquipmentAbilityRuntimeService.BindingCapability.None);
                foreach (var binding in bindingBuffer)
                    foreach (var profile in binding.Binding.GetProfiles<EquipmentDefenseProfileDefinition>())
                        (sources ??= new List<BattleEquipmentDefenseSource>()).Add(new(
                            equipment.GetOrCreateDefenseSourceKey(binding.Source, binding.Binding.BindingId, profile.ProfileId),
                            binding.Binding.BindingId,
                            profile,
                            binding.Source.SourceEquipmentInstanceId));
            }
            defense.Sources = sources != null
                ? sources.AsReadOnly()
                : Array.Empty<BattleEquipmentDefenseSource>();
            if (activeGrantSources != null && sources != null)
            {
                string unitIdText = unit.unit_id.ToString();
                foreach (var source in sources) activeGrantSources.Add($"{unitIdText}\u001f{source.Key}");
            }
            bool hasPreparations = defense.Preparations.Count > 0;
            bool hasFormExpiries = defense.FormExpiresAtTu.Count > 0;
            if (!hasPreparations && !hasFormExpiries) continue;
            if (sources == null)
            {
                if (hasPreparations) defense.Preparations.Clear();
                if (hasFormExpiries) defense.FormExpiresAtTu.Clear();
                continue;
            }
            if (available == null) available = new HashSet<string>(StringComparer.Ordinal);
            else available.Clear();
            foreach (var source in sources) available.Add(source.Key);
            if (hasPreparations)
            {
                keysToRemove?.Clear();
                foreach (string key in defense.Preparations.Keys)
                    if (!available.Contains(key)) (keysToRemove ??= new List<string>()).Add(key);
                if (keysToRemove != null)
                    foreach (string key in keysToRemove) defense.Preparations.Remove(key);
            }
            if (hasFormExpiries)
            {
                keysToRemove?.Clear();
                foreach (var entry in defense.FormExpiresAtTu)
                    if (!available.Contains(entry.Key) || entry.Value <= now) (keysToRemove ??= new List<string>()).Add(entry.Key);
                if (keysToRemove != null)
                    foreach (string key in keysToRemove) defense.FormExpiresAtTu.Remove(key);
            }
        }
        if (activeGrantSources != null)
        {
            foreach (var unit in units)
            {
                if (unit == null) continue;
                var timedGrants = unit.EquipmentDefenseState.TimedGrants;
                if (timedGrants.Count == 0) continue;
                keysToRemove?.Clear();
                foreach (var entry in timedGrants)
                {
                    var grant = entry.Value;
                    // A hidden source omitted from a detached observation is not a confirmed loss.
                    // Formal removals explicitly revoke their source's grants before detaching it.
                    if (grant.SourceBound && state.TryGetUnitTyped(grant.SourceUnitId, out _)
                        && !activeGrantSources.Contains(entry.Key))
                        (keysToRemove ??= new List<string>()).Add(entry.Key);
                }
                if (keysToRemove == null || keysToRemove.Count == 0) continue;
                foreach (string key in keysToRemove) timedGrants.Remove(key);
                BattleEquipmentDefenseRules.RefreshTimedGrantCapacity(unit, now);
                batch?.AddChangedUnitId(unit.unit_id);
            }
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
                    unit.EquipmentDefenseState.Preparations[source.Key] = new(context.SkillId, context.TargetUnit?.unit_id ?? EmptyStringName);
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
                    if (candidate.unit_id == unit.unit_id || !BattleTargetTeamRules.IsUnitValidForFilter(unit, candidate, FilterAlly)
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
