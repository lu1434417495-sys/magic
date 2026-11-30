using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleEquipmentTemporalRuntimeService : IDisposable
{
    private IBattleEquipmentAbilityRuntimePort _runtime;
    private BattleEquipmentAbilityRuntimeService _equipment;
    private BattleEquipmentMovingAreaRuntimeService _movingAreas;
    private bool _processingAuras;
    private bool _pendingAuraScan;

    internal BattleEquipmentTemporalRuntimeService(IBattleEquipmentAbilityRuntimePort runtime, BattleEquipmentAbilityRuntimeService equipment)
    {
        _runtime = runtime;
        _equipment = equipment;
        _movingAreas = new BattleEquipmentMovingAreaRuntimeService(runtime, equipment);
    }

    internal void Initialize(BattleState state)
    {
        if (state == null) return;
        var bindingBuffer = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>();
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            if (unit == null || unit.EquipmentTemporalState.InitialEvaluated) continue;
            unit.EquipmentTemporalState.InitialEvaluated = true;
            foreach (var entry in Profiles(unit, state, requireStatus: true, bindingBuffer))
                if (entry.Profile.InitialActionProgress > 0)
                    unit.SetActionProgressTyped(checked(unit.GetActionProgressTyped() + entry.Profile.InitialActionProgress));
        }
        Reconcile(state);
    }

    internal void Reconcile(BattleState state)
    {
        if (state == null || _equipment == null) return;
        _movingAreas?.Reconcile(state);
        var bindingBuffer = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>();
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            BattleEquipmentTemporalState temporal = unit.EquipmentTemporalState;
            var availableKeys = new HashSet<string>(StringComparer.Ordinal);
            var activeAuraKeys = new HashSet<string>(StringComparer.Ordinal);
            var activeStatusKeys = new HashSet<string>(StringComparer.Ordinal);
            var groups = new Dictionary<StringName, int>();
            int capacity = 0;
            if (unit.IsAlive())
            {
                foreach (var entry in Profiles(unit, state, requireStatus: false, bindingBuffer))
                {
                    availableKeys.Add(entry.Key);
                    var profile = entry.Profile;
                    if (profile.RequiredStatusId != "" && !HasOwnedStatus(unit, entry)) continue;
                    if (temporal.BoundStatuses.TryGetValue(entry.Key, out var previousBound)
                        && state.timeline.current_tu >= previousBound.ExpiresAtTu)
                    {
                        RemoveOwnedStatus(unit, previousBound);
                        unit.EquipmentChargeState.RemoveSource(previousBound.ChargeSourceKey);
                        temporal.BoundStatuses.Remove(entry.Key);
                        continue;
                    }
                    if (profile.RequiredStatusId != "")
                    {
                        activeStatusKeys.Add(entry.Key);
                        if (!temporal.BoundStatuses.ContainsKey(entry.Key)) temporal.BoundStatuses[entry.Key] = BuildBoundStatus(unit, entry, state.timeline.current_tu);
                    }
                    int bonus = Math.Max(profile.MovementCapacityBonus, 0);
                    if (profile.ReplacementGroupId == "") capacity += bonus;
                    else groups[profile.ReplacementGroupId] = Math.Max(groups.GetValueOrDefault(profile.ReplacementGroupId), bonus);
                    if (profile.DamageAuraDiceCount > 0 && profile.DamageAuraIntervalTu > 0)
                    {
                        activeAuraKeys.Add(entry.Key);
                        if (!temporal.Auras.ContainsKey(entry.Key)) temporal.Auras.Add(entry.Key, new());
                    }
                }
            }
            foreach (string key in new List<string>(temporal.BoundStatuses.Keys))
            {
                if (availableKeys.Contains(key) && activeStatusKeys.Contains(key)) continue;
                EquipmentBoundStatus bound = temporal.BoundStatuses[key];
                RemoveOwnedStatus(unit, bound);
                unit.EquipmentChargeState.RemoveSource(bound.ChargeSourceKey);
                temporal.BoundStatuses.Remove(key);
            }
            foreach (string key in new List<string>(temporal.Moves.Keys))
                if (!availableKeys.Contains(key)) temporal.Moves.Remove(key);
            foreach (string key in new List<string>(temporal.Auras.Keys))
                if (!activeAuraKeys.Contains(key)) temporal.Auras.Remove(key);
            foreach (int value in groups.Values) capacity += value;
            foreach (PreparedEquipmentMove move in temporal.Moves.Values)
                if (move.Active) capacity += move.Bonus;
            temporal.SetCapacityBonuses(checked(capacity + temporal.MovingAreaCapacityDelta),
                BattleEquipmentDefenseRules.MovementCapacityBonus(unit, state.timeline?.current_tu ?? 0));
            bool hasGrantedOverCapacityMovement =
                unit.GetCurrentMovePoints() > unit.GetMovePointCapacity()
                && unit.CanUseLockedMovePointsThisTurnTyped();
            if (!hasGrantedOverCapacityMovement)
                unit.ClampCurrentMovePointsToCapacity();
        }
    }

    internal void BindGrantedStatusLifetimes(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (context?.SourceUnit == null || (context.IsPreview && !context.IsDetachedPreview)) return;
        foreach (var entry in Profiles(context.SourceUnit, context.BattleState, requireStatus: false))
            if (entry.Binding.BindingId == context.BindingId && entry.Profile.RequiredStatusId != ""
                && HasOwnedStatus(context.SourceUnit, entry))
                context.SourceUnit.EquipmentTemporalState.BoundStatuses[entry.Key] =
                    BuildBoundStatus(context.SourceUnit, entry, context.BattleState.timeline.current_tu);
    }

    internal void OnGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (
            context?.SourceUnit == null
            || (context.IsPreview && !context.IsDetachedPreview)
        ) return;
        foreach (var entry in Profiles(context.SourceUnit, context.BattleState, requireStatus: false))
        {
            bool resourceMove = context.BattleState.EquipmentResourceBindings?.TryGetValue(context.BindingId, out var resourceBinding) == true
                && BattleEquipmentResourceRules.ResolveAction(context.BattleState, context.SourceUnit, resourceBinding, context.GrantedActionId)
                    ?.Action.Kind == EquipmentBattleResourceActionKind.MovementPreparation
                && entry.Profile.PreparedMoveSkillId == context.SkillId;
            if (entry.Binding.BindingId != context.BindingId && !resourceMove) continue;
            if (entry.Profile.RequiredStatusId != "" && HasOwnedStatus(context.SourceUnit, entry))
                context.SourceUnit.EquipmentTemporalState.BoundStatuses[entry.Key] = BuildBoundStatus(context.SourceUnit, entry, context.BattleState.timeline.current_tu);
            if (entry.Profile.PreparedMoveSkillId == context.SkillId && entry.Profile.PreparedMoveBonus > 0)
                context.SourceUnit.EquipmentTemporalState.Moves.TryAdd(entry.Key, new(context.SkillId, entry.Profile.PreparedMoveBonus, false));
            if (entry.Profile.RefillOnSkillId == context.SkillId && entry.Profile.RefillChargePoolId != ""
                && (entry.Profile.RequiredStatusId == "" || HasOwnedStatus(context.SourceUnit, entry)))
                _equipment.RefillCharges(context.SourceUnit, entry.Profile.RefillChargePoolId, entry.ChargeSourceKey);
        }
        Reconcile(context.BattleState);
        _movingAreas?.OnGrantedSkill(context);
        Reconcile(context.BattleState);
        if (context.IsPreview) PreviewGrantedAuras(context);
        else ProcessAuras(context.BattleState, context.Batch);
    }

    private void PreviewGrantedAuras(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        BattleState state = context.BattleState;
        BattleUnitState source = context.SourceUnit;
        if (state == null || context.PreviewActionSink == null) return;
        foreach (var entry in Profiles(source, state, requireStatus: true).ToArray())
        {
            if (entry.Binding.BindingId != context.BindingId || !source.EquipmentTemporalState.Auras.TryGetValue(entry.Key, out var clock)) continue;
            var previews = new List<BattleDamagePreviewResult>();
            foreach (StringName targetId in state.GetUnitIdsTyped(sorted: true))
            {
                BattleUnitState target = state.GetUnit(targetId);
                if (target?.IsAlive() != true || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy")) continue;
                if (clock.NextTargetTu.TryGetValue(targetId.ToString(), out int due) && state.timeline.current_tu < due) continue;
                if (BattleGridDistanceService.GetDistanceBetweenUnits(source, target) > entry.Profile.DamageAuraRadius) continue;
                if (!HasClearAuraLine(state, source, target)) continue;
                var working = BattleDamagePreviewWorkingSet.FromDetachedState(source, target, state);
                var result = _runtime.GetDamageResolver().PreviewEquipmentAuraDamagePackageTyped(working,
                    entry.Profile.DamageAuraTag, entry.Profile.DamageAuraDiceCount, entry.Profile.DamageAuraDiceSides);
                if (result != null) previews.Add(result);
            }
            context.PreviewActionSink(new BattleEquipmentAbilityActionPreviewResult
            {
                BindingId = entry.Binding.BindingId, ActionId = entry.Profile.ProfileId,
                ActionKind = "damage_aura", TriggerSkillId = context.SkillId,
                TriggerProbabilityBasisPoints = 10000, Guaranteed = true, Applied = previews.Count > 0,
                DamagePreviews = previews.AsReadOnly(),
            });
        }
    }

    internal void OnActivationStarted(BattleState state, BattleUnitState unit)
    {
        Reconcile(state);
        if (unit == null) return;
        foreach (string key in new List<string>(unit.EquipmentTemporalState.Moves.Keys))
        {
            PreparedEquipmentMove move = unit.EquipmentTemporalState.Moves[key];
            if (move.Active) unit.EquipmentTemporalState.Moves.Remove(key);
            else unit.EquipmentTemporalState.Moves[key] = move with { Active = true };
        }
        Reconcile(state);
    }

    internal void OnActivationEnded(BattleState state, BattleUnitState unit)
    {
        if (unit == null) return;
        foreach (string key in new List<string>(unit.EquipmentTemporalState.Moves.Keys))
            if (unit.EquipmentTemporalState.Moves[key].Active) unit.EquipmentTemporalState.Moves.Remove(key);
        Reconcile(state);
    }

    internal void OnUnitDefeated(BattleState state, BattleUnitState unit)
    {
        if (unit == null) return;
        foreach (EquipmentBoundStatus bound in unit.EquipmentTemporalState.BoundStatuses.Values) RemoveOwnedStatus(unit, bound);
        unit.EquipmentTemporalState.ClearTransient();
        Reconcile(state);
    }

    internal bool HasActiveAuras(BattleState state)
    {
        if (state == null) return false;
        if (_movingAreas?.HasActiveAreas(state) == true)
            return true;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
            if (unit?.EquipmentTemporalState.Auras.Count > 0) return true;
        return false;
    }

    internal void ProcessAuras(BattleState state, BattleEventBatch batch)
    {
        if (state == null || batch == null || _runtime == null) return;
        _movingAreas?.ProcessContacts(state, batch);
        if (_processingAuras)
        {
            _pendingAuraScan = true;
            return;
        }
        _processingAuras = true;
        try
        {
            do
            {
                _pendingAuraScan = false;
                ProcessAuraPass(state, batch);
                // A rescue can move into an aura already visited in this pass.
                // Every submitted source/target pair claims a future TU first,
                // so draining those moves cannot repeat a pulse at this TU.
            } while (_pendingAuraScan);
        }
        finally { _processingAuras = false; }
    }

    private void ProcessAuraPass(BattleState state, BattleEventBatch batch)
    {
        Reconcile(state);
        int now = state.timeline.current_tu;
        foreach (StringName sourceId in state.GetUnitIdsTyped(sorted: true))
        {
            BattleUnitState source = state.GetUnit(sourceId);
            if (source?.IsAlive() != true) continue;
            foreach (var entry in Profiles(source, state, requireStatus: true).ToArray())
            {
                var profile = entry.Profile;
                if (!source.EquipmentTemporalState.Auras.TryGetValue(entry.Key, out var clock)) continue;
                foreach (StringName targetId in state.GetUnitIdsTyped(sorted: true))
                {
                    BattleUnitState target = state.GetUnit(targetId);
                    if (!source.IsAlive() || (profile.RequiredStatusId != "" && !HasOwnedStatus(source, entry))
                        || !Profiles(source, state, requireStatus: true).Any(p => p.Key == entry.Key)) break;
                    if (target?.IsAlive() != true || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy")) continue;
                    if (clock.NextTargetTu.TryGetValue(targetId.ToString(), out int due) && now < due) continue;
                    if (BattleGridDistanceService.GetDistanceBetweenUnits(source, target) > profile.DamageAuraRadius) continue;
                    if (!HasClearAuraLine(state, source, target)) continue;
                    // Claim before canonical damage so recursive position notifications cannot double pulse.
                    clock.NextTargetTu[targetId.ToString()] = checked(now + profile.DamageAuraIntervalTu);
                    var result = _runtime.GetDamageResolver().ResolveEquipmentAuraDamagePackage(
                        source, target, profile.DamageAuraTag, profile.DamageAuraDiceCount,
                        profile.DamageAuraDiceSides, state, batch);
                    batch.AddChangedUnitId(targetId);
                    _runtime.AppendDamageResultLogLines(batch, "装备光环", target.display_name, result);
                    if (!target.IsAlive()) _runtime.HandleUnitDefeatedByRuntimeEffect(target, source, batch, $"{target.display_name} 被装备光环击倒。", new BattleDefeatHandlingOptions(recordEnemyDefeatedAchievement: true));
                }
            }
        }
    }

    private bool HasClearAuraLine(BattleState state, BattleUnitState source, BattleUnitState target)
    {
        BattleGridService grid = _runtime.GetGridService();
        foreach (var ray in BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid,
            new BattleUnitReadView(source), new BattleUnitReadView(target)))
            if (!BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(state, grid, ray.SourceCell, ray.TargetCell,
                Array.Empty<StringName>())) return true;
        return false;
    }

    private IEnumerable<TemporalEntry> Profiles(
        BattleUnitState unit,
        BattleState state,
        bool requireStatus,
        List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding> bindingBuffer = null
    )
    {
        if (unit == null || _equipment == null || state == null) yield break;
        foreach (var active in _equipment.CollectActiveBindings(unit, bindingBuffer))
        foreach (var profile in active.Binding.GetProfiles<EquipmentTemporalProfileDefinition>())
        {
            if (profile.EnvironmentTag != "" && !state.GetEnvironmentSnapshot().HasGlobalTag(profile.EnvironmentTag)) continue;
            var entry = new TemporalEntry($"{active.Source.EffectiveInstanceKey}\u001f{active.Binding.BindingId}\u001f{profile.ProfileId}", active.Binding, profile, BattleEquipmentAbilityRuntimeService.ChargeSourceKey(active), active.Source.EffectiveInstanceKey, active.Source.SourceKind);
            if (requireStatus && profile.RequiredStatusId != "" && !HasOwnedStatus(unit, entry)) continue;
            yield return entry;
        }
    }

    private static bool HasOwnedStatus(BattleUnitState unit, TemporalEntry entry) =>
        MatchesStatusSource(unit, unit.GetStatusEffect(entry.Profile.RequiredStatusId), entry.Binding.BindingId,
            entry.EffectiveKey, entry.SourceKind);

    private static bool MatchesStatusSource(BattleUnitState unit, BattleStatusEffectState status,
        StringName bindingId, string effectiveKey, EquipmentAbilitySourceKind sourceKind) =>
        status != null && status.stacks > 0 && status.source_provenance_unit_id == unit.unit_id
        && status.source_provenance_binding_id == bindingId
        && status.source_provenance_effective_key == effectiveKey
        && BattleEquipmentAbilitySourceState.ToSourceKind(status.source_provenance_source_kind) == sourceKind;

    private static EquipmentBoundStatus BuildBoundStatus(BattleUnitState unit, TemporalEntry entry, int now)
    {
        int duration = unit.GetStatusEffect(entry.Profile.RequiredStatusId)?.duration ?? -1;
        return new(entry.Binding.BindingId, entry.Profile.RequiredStatusId, entry.ChargeSourceKey,
            entry.EffectiveKey, entry.SourceKind, duration >= 0 ? checked(now + duration) : int.MaxValue);
    }

    private static void RemoveOwnedStatus(BattleUnitState unit, EquipmentBoundStatus bound)
    {
        BattleStatusEffectState status = unit.GetStatusEffect(bound.StatusId);
        if (!MatchesStatusSource(unit, status, bound.BindingId, bound.EffectiveKey, bound.SourceKind)) return;
        if (!status.HasSourceContributionsTyped())
        {
            unit.EraseStatusEffect(bound.StatusId);
            return;
        }
        if (!status.RemoveSourceContributionTyped(BattleStatusSourceIdentity.EquipmentAbility(unit.unit_id, bound.BindingId))) return;
        if (!status.HasSourceContributionsTyped()) unit.EraseStatusEffect(bound.StatusId);
        else status.RebuildSourceContributionAggregateTyped();
    }

    public void Dispose()
    {
        _movingAreas?.Dispose();
        _movingAreas = null;
        _runtime = null;
        _equipment = null;
    }
    private sealed record TemporalEntry(string Key, EquipmentAbilityBindingDefinition Binding, EquipmentTemporalProfileDefinition Profile, string ChargeSourceKey, string EffectiveKey, EquipmentAbilitySourceKind SourceKind);
}
