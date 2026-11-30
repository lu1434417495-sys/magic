using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentSpatialRuntime
{
    internal static void Reconcile(BattleState state, BattleEquipmentAbilityRuntimeService equipment, BattleGridService grid)
    {
        if (state == null || equipment == null) return;
        int now = BattleObservationRules.Now(state);
        var bindingBuffer = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>();
        foreach (var unit in state.GetUnitsTyped())
        {
            var spatial = unit.EquipmentSpatialState;
            spatial.EvaluatedAtTu = now;
            var sources = new List<BattleEquipmentSpatialSource>();
            if (unit.IsAlive())
                foreach (var binding in equipment.CollectActiveBindings(unit, bindingBuffer))
                foreach (var p in binding.Binding.GetProfiles<EquipmentSpatialProfileDefinition>())
                {
                    string key = BattleEquipmentDefenseActivationRules.SourceKey(binding.Source, binding.Binding.BindingId, p.ProfileId);
                    string budget = p.Kind == EquipmentSpatialProfileKind.TeleportAura ? key : p.GroupId.ToString();
                    sources.Add(new(key, budget, binding.Binding.BindingId, p, binding.Source.SourceEquipmentInstanceId));
                }
            spatial.Sources = sources.AsReadOnly();
            var available = sources.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var pair in spatial.Permissions.ToArray())
                if (!available.Contains(pair.Value.SourceKey) || pair.Value.ExpiresAtTu <= now)
                { spatial.Permissions.Remove(pair.Key); state.MarkOccupancyChanged(); }
            if (!available.Contains(spatial.SpellEmpowermentSourceKey) || spatial.SpellEmpowermentExpiresAtTu <= now)
            { spatial.SpellEmpowermentExpiresAtTu = spatial.SpellEmpowermentPercent = 0; spatial.SpellEmpowermentSourceKey = ""; }
        }
        foreach (var unit in state.GetUnitsTyped()) foreach (var pair in unit.EquipmentSpatialState.AuraGrants.ToArray())
        {
            var source = state.GetUnit(pair.Value.SourceUnitId);
            if (!unit.IsAlive() || pair.Value.ExpiresAtTu <= now || source?.IsAlive() != true
                || !source.EquipmentSpatialState.Sources.Any(s => s.Key == pair.Value.SourceKey)) unit.EquipmentSpatialState.AuraGrants.Remove(pair.Key);
        }
    }

    internal static void OnSuccessfulTeleport(BattleState state, BattleGridService grid, BattleSuccessfulTeleportFact fact, BattleEventBatch batch)
    {
        var unit = state?.GetUnit(fact.UnitId);
        if (unit == null || !fact.PositionCommitted || !unit.EquipmentSpatialState.PublishedTeleports.Add(fact.DisplacementId)
            || !BattleEquipmentSpatialRules.IsQualifiedTeleport(fact) || unit.GetAnchorCoord() != fact.CommittedLanding || !unit.IsAlive()) return;
        int now = BattleObservationRules.Now(state);
        var spatial = unit.EquipmentSpatialState;
        foreach (var source in spatial.Sources)
        {
            var p = source.Profile;
            string cooldown = source.BudgetKey + ":" + p.Kind;
            if (p.Kind != EquipmentSpatialProfileKind.TeleportAura && spatial.Cooldowns.GetValueOrDefault(cooldown) > now) continue;
            if (p.Kind == EquipmentSpatialProfileKind.Phase)
            {
                if (BattleEquipmentSpatialRules.HasActiveFormGroup(unit, p.GroupId, now)) continue;
                spatial.Permissions[source.BudgetKey] = new(source.Key, checked(now + p.DurationTu), false, now, 1, 0);
                state.MarkOccupancyChanged();
            }
            else if (p.Kind == EquipmentSpatialProfileKind.TeleportAura)
            {
                // This cooldown follows the physical item across wearers for this battle.
                // The shared battle ledger is copied independently into detached previews.
                if (string.IsNullOrWhiteSpace(source.EquipmentInstanceId?.ToString())) continue;
                var owner = BattleEquipmentUsageOwnerKey.EquipmentInstance(source.EquipmentInstanceId);
                StringName usageId = $"spatial_teleport_aura:{source.BindingId}:{p.ProfileId}";
                if (state.GetEquipmentPeriodCooldownUntilTu(owner, usageId) > now
                    || !state.TryCommitEquipmentPeriodUse(owner, usageId, int.MaxValue, now, p.CooldownTu)) continue;
                foreach (var target in state.GetUnitsTyped())
                    if (target.IsAlive() && BattleTargetTeamRules.IsUnitValidForFilter(unit, target, "ally")
                        && grid.GetDistanceBetweenUnits(unit, target) <= p.Radius
                        && (target == unit || BattleObservationRules.CanTarget(state, grid, unit, target)
                            && BattleObservationRules.HasObservablePath(state, grid, unit, target)))
                    {
                        target.EquipmentSpatialState.AuraGrants[unit.unit_id + ":" + source.Key] = new(unit.unit_id, source.Key, checked(now + p.DurationTu), p.StatusId);
                        batch?.AddChangedUnitId(target.unit_id);
                    }
            }
            else if (p.Kind == EquipmentSpatialProfileKind.SpellEmpowerment)
            {
                spatial.SpellEmpowermentExpiresAtTu = checked(now + p.DurationTu);
                spatial.SpellEmpowermentPercent = p.DamagePercent;
                spatial.SpellEmpowermentSourceKey = source.Key;
            }
            else continue;
            if (p.Kind != EquipmentSpatialProfileKind.TeleportAura && p.CooldownTu > 0)
                spatial.Cooldowns[cooldown] = checked(now + p.CooldownTu);
            batch?.AddChangedUnitId(unit.unit_id);
        }
    }

    internal static void OnGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        var unit = context?.SourceUnit;
        if (unit == null || context.IsPreview && !context.IsDetachedPreview) return;
        int now = BattleObservationRules.Now(context.BattleState);
        foreach (var s in unit.EquipmentSpatialState.Sources)
        {
            if (s.BindingId != context.BindingId) continue;
            if (s.Profile.Kind == EquipmentSpatialProfileKind.ReactionBlink && s.Profile.ActivationSkillId == context.SkillId)
            {
                bool normal = context.BattleState?.PhaseKind == BattlePhaseKind.UnitActing && context.BattleState.active_unit_id == unit.unit_id;
                if (BattleEquipmentSpatialRules.TrySetReactionEnabled(unit, s.BudgetKey,
                    !unit.EquipmentSpatialState.ReactionEnabled.GetValueOrDefault(s.BudgetKey, true), normal)) context.Batch?.AddChangedUnitId(unit.unit_id);
                continue;
            }
            if (s.Profile.Kind != EquipmentSpatialProfileKind.Form) continue;
            if (s.Profile.EndSkillId == context.SkillId)
            { unit.EquipmentSpatialState.Permissions.Remove(s.BudgetKey); context.BattleState?.MarkOccupancyChanged(); context.Batch?.AddChangedUnitId(unit.unit_id); }
            else if (s.Profile.ActivationSkillId == context.SkillId)
            {
                unit.EquipmentSpatialState.Permissions[s.BudgetKey] = new(s.Key, checked(now + s.Profile.DurationTu), true, now, 1, 0);
                context.BattleState?.MarkOccupancyChanged();
                context.Batch?.AddChangedUnitId(unit.unit_id);
            }
        }
    }

    // The callbacks use the canonical Will save and status owners. Check consumption precedes callbacks to make reentrancy safe.
    internal static void AdvanceTime(BattleState state, Func<BattleUnitState, int, bool> passesWillSave,
        Action<BattleUnitState, StringName, int> applyStatus)
    {
        if (state == null) return;
        int now = BattleObservationRules.Now(state);
        foreach (var unit in state.GetUnitsTyped())
        {
            unit.EquipmentSpatialState.EvaluatedAtTu = now;
            foreach (var entry in unit.EquipmentSpatialState.Permissions.ToArray())
            {
                var p = entry.Value;
                if (!unit.IsAlive() || p.ExpiresAtTu <= now) { unit.EquipmentSpatialState.Permissions.Remove(entry.Key); continue; }
                if (!p.Form) continue;
                var source = unit.EquipmentSpatialState.Sources.FirstOrDefault(s => s.Key == p.SourceKey);
                if (source == null) { unit.EquipmentSpatialState.Permissions.Remove(entry.Key); continue; }
                int interval = source.Profile.CheckIntervalTu;
                if (interval <= 0) continue;
                int due = Math.Min((now - p.StartedAtTu) / interval, (p.ExpiresAtTu - p.StartedAtTu - 1) / interval);
                while (p.ChecksProcessed < due)
                {
                    p = p with { ChecksProcessed = p.ChecksProcessed + 1 };
                    unit.EquipmentSpatialState.Permissions[entry.Key] = p;
                    if (!passesWillSave(unit, source.Profile.SaveDc)) applyStatus(unit, source.Profile.StatusId, source.Profile.CheckStatusDurationTu);
                    if (!unit.IsAlive() || !unit.EquipmentSpatialState.Permissions.ContainsKey(entry.Key)) break;
                }
            }
        }
    }

    internal static bool TryReactionBlink(BattleState state, BattleGridService grid, BattleUnitState target,
        BattleUnitState attacker, long rootActionId, BattleEventBatch batch, Func<Vector2I, bool> incomingAttackLegalAt,
        Func<Vector2I, Action, BattleSuccessfulTeleportFact> commitTeleport)
    {
        if (state == null || grid == null || target?.IsAlive() != true || attacker?.IsAlive() != true || rootActionId <= 0
            || !BattleObservationRules.CanTarget(state, grid, target, attacker) || !BattleEquipmentSpatialRules.AllowsTeleport(target, BattleTeleportReason.ReactionVoluntary)) return false;
        var spatial = target.EquipmentSpatialState;
        var source = spatial.Sources.FirstOrDefault(s => s.Profile.Kind == EquipmentSpatialProfileKind.ReactionBlink
            && spatial.ReactionEnabled.GetValueOrDefault(s.BudgetKey, true) && spatial.Uses.GetValueOrDefault(s.BudgetKey) < s.Profile.UsesPerBattle);
        if (source == null || !spatial.AttemptedRootActions.Add(rootActionId)) return false;
        var observed = BattleObservationRules.CreateObservedPreviewState(state, grid, target);
        var projected = observed.GetUnit(target.unit_id);
        var knownEnemies = observed.State.GetUnitsTyped().Where(u => u.IsAlive() && u.faction_id != target.faction_id).ToArray();
        int Adjacent(Vector2I coord) => knownEnemies.Count(u => grid.GetUnitTargetCoords(projected, coord).Any(a => u.GetOccupiedCoordsTyped().Any(b => grid.GetDistance(a, b) <= 1)));
        int oldAdjacent = Adjacent(target.GetAnchorCoord());
        var candidates = new List<(Vector2I Cell, bool Invalid, int Adjacent, int AttackerDistance, int MoveDistance)>();
        foreach (var cell in state.Cells())
        {
            var c = cell.coord;
            int distance = BattleObservationRules.GetLandingFootprintDistance(grid, target, c);
            if (distance <= 0 || distance > source.Profile.Radius || BattleObservationRules.GetObservedLandingBlockReason(state, grid, target, c, source.Profile.Radius) != "") continue;
            bool invalid = !incomingAttackLegalAt(c);
            int adjacent = Adjacent(c);
            if (!BattleEquipmentSpatialRules.IsSafetyImprovement(invalid, adjacent, oldAdjacent)) continue;
            candidates.Add((c, invalid, adjacent, BattleGridDistanceService.GetDistanceFromUnitToFootprintAtAnchor(attacker, c, target.GetFootprintSize()), distance));
        }
        if (candidates.Count == 0) return false;
        var selected = candidates.OrderByDescending(x => x.Invalid).ThenBy(x => x.Adjacent).ThenByDescending(x => x.AttackerDistance)
            .ThenBy(x => x.MoveDistance).ThenBy(x => x.Cell.Y).ThenBy(x => x.Cell.X).First();
        BattleSuccessfulTeleportFact fact = commitTeleport(selected.Cell,
            () => spatial.Uses[source.BudgetKey] = spatial.Uses.GetValueOrDefault(source.BudgetKey) + 1);
        if (!fact.PositionCommitted) return false;
        OnSuccessfulTeleport(state, grid, fact, batch);
        batch?.AddChangedUnitId(target.unit_id);
        return true;
    }
}
