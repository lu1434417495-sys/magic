using System;
using System.Collections.Generic;
using Godot;

/// <summary>Read-only light derived from the current source projection and status gates.</summary>
internal static class BattleEquipmentIlluminationRules
{
    internal static void ProjectBindings(BattleUnitState unit,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> index)
    {
        if (unit == null) return;
        var bindings = new List<EquipmentAbilityBindingDefinition>();
        if (index != null)
            foreach (var binding in index.Values)
                if (binding?.GetProfiles<EquipmentIlluminationAuraDefinition>().Count > 0) bindings.Add(binding);
        unit.ConcealmentState.IlluminationBindings = bindings.AsReadOnly();
    }

    internal static BattleEquipmentIlluminationResult ResolveCell(BattleState state, BattleGridService grid, Vector2I cell)
    {
        bool bright = false, suppress = false;
        if (state == null || grid == null || state.GetCell(cell) == null) return default;
        int now = BattleObservationRules.Now(state);
        foreach (var owner in state.EnumerateUnitsReadOnly())
        {
            // Anonymous detached cells survive roster masking without exposing the emitter.
            if (owner.ConcealmentState.FrozenIlluminationCells.Count > 0
                && owner.ConcealmentState.FrozenIlluminationCells.TryGetValue(cell, out var frozen))
            {
                bright |= frozen.IsBright && frozen.BrightExpiresAtTu > now;
                suppress |= frozen.SuppressesMagicalDarkness && frozen.SuppressionExpiresAtTu > now;
            }
            var result = ResolveOwnerCell(state, grid, owner, cell);
            bright |= result.IsBright;
            suppress |= result.SuppressesMagicalDarkness;
        }
        return new(bright, suppress);
    }

    internal static BattleEquipmentIlluminationResult ResolveOwnerCell(BattleState state,
        BattleGridService grid, BattleUnitState owner, Vector2I cell)
    {
        if (owner?.IsAlive() != true
            || owner.ConcealmentState.IlluminationBindings.Count == 0
            || owner.GetEquipmentAbilitySourcesReadViewTyped().Count == 0)
            return default;
        bool bright = false, suppress = false;
        int brightUntil = 0, suppressionUntil = 0;
        int? targetStackLayer = state.GetCell(cell)?.stack_layer;
        foreach (var binding in owner.ConcealmentState.IlluminationBindings)
        {
            if (!IsBindingActive(state, owner, binding, out int expiresAt)) continue;
            foreach (var aura in binding.GetProfiles<EquipmentIlluminationAuraDefinition>())
                foreach (var origin in owner.GetOccupiedCoordsTyped())
                {
                    if (BattleGridDistanceService.GetDistance(origin, cell) > aura.Radius
                        || state.GetCell(origin)?.stack_layer != targetStackLayer
                        || !BattleLocalIlluminationRules.HasClearLightLine(state, grid, origin, cell, requireSameLayer: true)) continue;
                    bright = true;
                    suppress |= aura.SuppressMagicalDarkness;
                    brightUntil = Math.Max(brightUntil, expiresAt);
                    if (aura.SuppressMagicalDarkness) suppressionUntil = Math.Max(suppressionUntil, expiresAt);
                    break;
                }
        }
        return new(bright, suppress, brightUntil, suppressionUntil);
    }

    private static bool IsBindingActive(BattleState state, BattleUnitState owner, EquipmentAbilityBindingDefinition binding,
        out int expiresAt)
    {
        expiresAt = int.MaxValue;
        foreach (var required in binding.RequiredEffectiveTraitIds)
            if (!owner.HasEffectiveTrait(required)) return false;
        foreach (var excluded in binding.ExcludedEffectiveTraitIds)
            if (owner.HasEffectiveTrait(excluded)) return false;
        if (binding.ActivationStatusId is not null && !binding.ActivationStatusId.IsEmpty)
        {
            expiresAt = GetActiveOwnedStatusExpiry(state, owner, binding.ActivationStatusId);
            return expiresAt > BattleObservationRules.Now(state);
        }
        foreach (var source in owner.GetEquipmentAbilitySourcesReadViewTyped())
            if (source?.AbilityIds != null)
                foreach (var id in source.AbilityIds)
                    if (id == binding.BindingId) return true;
        return false;
    }

    private static int GetActiveOwnedStatusExpiry(BattleState state, BattleUnitState owner, StringName statusId)
    {
        var status = owner.GetStatusEffect(statusId);
        if (status == null || status.stacks <= 0 || status.duration == 0
            || status.source_provenance_unit_id != owner.unit_id) return 0;
        var boundStatuses = owner.EquipmentTemporalState.BoundStatuses;
        if (boundStatuses.Count == 0) return 0;
        var kind = BattleEquipmentAbilitySourceState.ToSourceKind(status.source_provenance_source_kind);
        int now = BattleObservationRules.Now(state);
        StringName statusEffectiveKey = status.source_provenance_effective_key;
        string statusEffectiveKeyText = null;
        foreach (var source in owner.GetEquipmentAbilitySourcesReadViewTyped())
        {
            if (source == null || source.EffectiveInstanceKey != statusEffectiveKey
                || source.SourceKind != kind || source.AbilityIds == null) continue;
            bool bindingPresent = false;
            foreach (var id in source.AbilityIds)
                if (id == status.source_provenance_binding_id) { bindingPresent = true; break; }
            if (!bindingPresent) continue;
            foreach (var bound in boundStatuses.Values)
            {
                if (bound.StatusId != statusId
                    || bound.BindingId != status.source_provenance_binding_id
                    || bound.SourceKind != kind
                    || bound.ExpiresAtTu <= now) continue;
                string boundEffectiveKey = bound.EffectiveKey;
                if (boundEffectiveKey == null) continue;
                bool keyMatches = boundEffectiveKey.Length == 0
                    ? (statusEffectiveKey is not null && statusEffectiveKey.IsEmpty)
                    : (statusEffectiveKey is not null && !statusEffectiveKey.IsEmpty
                        && (statusEffectiveKeyText ??= statusEffectiveKey.ToString()) == boundEffectiveKey);
                if (keyMatches) return bound.ExpiresAtTu;
            }
        }
        return 0;
    }
}
