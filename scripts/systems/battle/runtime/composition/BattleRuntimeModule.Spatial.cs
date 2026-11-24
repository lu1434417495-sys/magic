using System;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private SpatialIncomingReactionAdapter _spatialIncomingReaction;
    internal void BindSpatialRuntime()
    {
        _spatialIncomingReaction ??= new(this);
        _damage_resolver?.SetIncomingAttackSpatialReactionPort(_spatialIncomingReaction);
        _ground_effect_service?.SetVoluntaryTeleportHandlers(ResolveSpatialTeleportLanding, CompleteSpatialTeleport);
    }
    internal void DisposeSpatialRuntime()
    {
        _damage_resolver?.SetIncomingAttackSpatialReactionPort(null);
        _ground_effect_service?.SetVoluntaryTeleportHandlers(null, null);
        _spatialIncomingReaction = null;
    }
    internal void ReconcileSpatialRuntime() => BattleEquipmentSpatialRuntime.Reconcile(_state, _equipment_ability_runtime_service, _grid_service);
    internal bool HasSpatialTimedCheckpoints() => _state?.GetUnitsTyped().Any(unit =>
        BattleEquipmentSpatialRules.IsFormActive(unit, BattleObservationRules.Now(_state))) == true;
    internal void AdvanceSpatialRuntime(BattleEventBatch batch)
    {
        BattleEquipmentSpatialRuntime.AdvanceTime(_state, (unit, dc) =>
        {
            var save = BattleSaveResolver.ResolveSaveResult(unit, unit, BattleRuntimeEffectDefinitions.StaticSave(dc, "willpower", "willpower"),
                _damage_resolver.AttachEquipmentSaveModifierPorts(BattleSaveContext.Empty, _state, false));
            _report_formatter?.AppendSaveRerollLogLine(batch, unit.display_name, save);
            return save.Success;
        }, (unit, status, duration) =>
        {
            var effect = BattleRuntimeEffectDefinitions.Status(status, 1, duration, countsAsDebuffOverride: true, countsAsDebuff: true,
                dispellableMagic: true, dispellableHarmfulMagic: true);
            if (!BattleStatusApplicationRules.CanApply(unit, effect, status)) return;
            int dc = unit.EquipmentSpatialState.Sources.Where(s => s.Profile.Kind == EquipmentSpatialProfileKind.Form).Select(s => s.Profile.SaveDc).DefaultIfEmpty(0).Max();
            _set_runtime_status_effect(unit, status, duration, unit.unit_id, self_save_dc: dc, self_save_ability: "willpower", self_save_tag: "willpower",
                dispellable_magic: true, dispellable_harmful_magic: true, counts_as_debuff_override: true, counts_as_debuff: true);
            batch?.AddChangedUnitId(unit.unit_id);
        });
        ReconcileSpatialRuntime();
    }
    private void CompleteSpatialTeleport(BattleSuccessfulTeleportFact fact, BattleEventBatch batch)
    {
        ReconcileSpatialRuntime();
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(_state, _grid_service, fact, batch);
        Concealment?.RefreshObservations();
    }
    private void ResolveSpatialTeleportLanding(BattleUnitState unit, Vector2I origin, BattleEventBatch batch)
    {
        _equipment_ability_runtime_service?.ResolveUnitEnterRadius(unit, origin, batch);
        if (unit.IsAlive()) _terrain_effect_system?.ApplyContactEffectsForUnit(unit, BattleSaveContext.Empty, batch);
        if (unit.IsAlive()) _terrain_effect_system?.ResolveMovementContactForUnit(unit, BattleSaveContext.Empty, batch);
        DrainBeforeMovementContinues(batch);
        ReconcileSpatialRuntime();
    }
    internal bool TrySpatialReaction(BattleIncomingAttackSpatialReactionContext context)
    {
        var target = context?.Target;
        var state = context?.BattleState;
        bool detached = context?.IsDetachedPreview == true;
        if (target == null || state == null || context.IsPreview && !detached || !detached && !ReferenceEquals(state, _state)
            || detached && ReferenceEquals(state, _state) || BattleStatusSemanticTable.IsHardControlled(target)
            || _is_movement_blocked(target) || BattleCommandCategoryLockRules.MovementLocked(target) || _has_counterattack_lock_status(target)
            || context.IncomingAttackLegalInDetachedState == null) return false;
        if (!detached) ReconcileSpatialRuntime();
        bool LegalAt(Vector2I cell)
        {
            var projection = BattleDetachedPreviewState.Create(state, context.Attacker, target);
            var targetCopy = projection.GetUnit(target.unit_id);
            var attackerCopy = projection.GetUnit(context.Attacker.unit_id);
            if (!_grid_service.PlaceUnit(projection.State, targetCopy, cell, true, notifyPosition: false)) return true;
            return context.IncomingAttackLegalInDetachedState(projection.State, attackerCopy, targetCopy);
        }
        return BattleEquipmentSpatialRuntime.TryReactionBlink(state, _grid_service, target, context.Attacker, context.RootActionId,
            detached ? null : context.Batch, LegalAt, (landing, committed) =>
            {
                bool uncertain = detached && HasUnresolvedSpatialLandingContact(state, target, landing);
                var fact = BattleGroundRelocationService.ExecuteVoluntaryTeleport(
                    state, _grid_service, target, landing, BattleTeleportReason.ReactionVoluntary, detached ? null : context.Batch,
                    detached ? null : (unit, origin, destination, batch) => _layered_barrier_service?.ResolveUnitBoundaryCrossingResult(unit, origin, destination, batch).Blocked != true,
                    detached ? null : ResolveSpatialTeleportLanding, committed);
                if (uncertain && fact.PositionCommitted)
                {
                    context.PreviewLimitationSink?.Invoke("闪步落点存在接触反应；落点后的伤害、控制、再次位移及传送增益需实际结算。");
                    fact = fact with { SourceQualified = false };
                }
                return fact;
            });
    }
    private bool HasUnresolvedSpatialLandingContact(BattleState state, BattleUnitState target, Vector2I landing)
    {
        if (_grid_service.GetUnitTargetCoords(target, landing).Any(c => state.GetCell(c)?.timed_terrain_effects.Count > 0)) return true;
        foreach (var unit in state.GetUnitsTyped())
            foreach (var binding in _equipment_ability_runtime_service.CollectActiveBindings(unit))
                if (binding.Binding.Reactions.Any(r => r.Trigger == EquipmentAbilityTriggerKind.OnUnitEnterRadius)) return true;
        return false;
    }

    private sealed class SpatialIncomingReactionAdapter : IBattleIncomingAttackSpatialReactionPort
    {
        private readonly WeakReference<BattleRuntimeModule> _owner;
        internal SpatialIncomingReactionAdapter(BattleRuntimeModule owner) => _owner = new(owner);
        public bool TryReact(BattleIncomingAttackSpatialReactionContext context) => _owner.TryGetTarget(out var runtime) && runtime.TrySpatialReaction(context);
    }
}
