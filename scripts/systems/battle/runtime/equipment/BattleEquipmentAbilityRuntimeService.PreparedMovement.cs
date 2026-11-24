using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    private IReadOnlyList<BattleUnitState> CollectPreparedMovementRecipients(BattleState state,
        BattleUnitState issuer, BattleUnitState target, ActiveEquipmentAbilityBinding source,
        PrepareTargetedMovementActionPayloadDefinition payload)
    {
        if (state == null || issuer?.IsAlive() != true || target?.IsAlive() != true
            || issuer.faction_id == "" || issuer.faction_id == target.faction_id
            || source.Source == null || source.Source.GearSetId == "" || !issuer.HasEffectiveTrait(payload.RequiredSourceTraitId))
            return Array.Empty<BattleUnitState>();
        var grid = _runtime.GetGridService();
        var result = new List<BattleUnitState>();
        bool CanReceive(BattleUnitState actor)
        {
            if (actor?.IsAlive() != true || actor.faction_id != issuer.faction_id
                || !BattleObservationRules.CanTarget(state, grid, issuer, actor)
                || !BattleSkillLineOfSightRules.HasClearTargetLine(state, grid, issuer, actor)) return false;
            var preparation = NewPreparation(state, issuer, actor, target, source, payload, 0);
            foreach (var direction in BattleSourceRetreatRules.CardinalDirections)
                if (BattlePreparedMovementRules.BuildPath(state, grid, actor, preparation,
                    actor.GetAnchorCoord() + direction, observed: true).Allowed) return true;
            return false;
        }
        if (payload.IncludeSource && CanReceive(issuer)) result.Add(issuer);
        result.AddRange(state.GetUnitsTyped().Where(actor => actor != issuer
                && BattleGridDistanceService.GetDistanceBetweenUnits(issuer, actor) <= payload.ActorRadius
                && CanReceive(actor))
            .OrderBy(actor => BattleGridDistanceService.GetDistanceBetweenUnits(issuer, actor))
            .ThenBy(actor => actor.unit_id.ToString(), StringComparer.Ordinal).Take(payload.MaxOtherAllies));
        return result;
    }

    private static BattlePreparedMovementPreparation NewPreparation(BattleState state,
        BattleUnitState issuer, BattleUnitState actor, BattleUnitState target, ActiveEquipmentAbilityBinding source,
        PrepareTargetedMovementActionPayloadDefinition payload, long grantId) => new(grantId,
            issuer.unit_id, source.Source.GearSetId, payload.ReplacementGroupId, actor.unit_id, target.unit_id,
            payload.RequiredSourceTraitId, payload.EnhancementStatusId, payload.MaxDistance, payload.EnhancedMaxDistance,
            checked((state.timeline?.current_tu ?? 0) + payload.DurationTu),
            state.active_unit_id == actor.unit_id && state.PhaseKind == BattlePhaseKind.UnitActing
                ? actor.EquipmentTemporalState.NormalActionSerial : null);

    internal bool CanExecutePreparedMovementGrantedSkill(BattleUnitState issuer, BattleUnitState target,
        StringName bindingId, StringName actionId, StringName skillId, BattleState state = null)
    {
        BattleState resolvedState = state ?? _runtime?.GetState();
        foreach (var active in CollectActiveBindings(issuer))
        {
            if (active.Binding.BindingId != bindingId || !BindingHasGrantedAction(active.Binding, actionId, skillId)) continue;
            foreach (var reaction in active.Binding.Reactions)
                foreach (var action in reaction.Actions)
                    if (action.PayloadDefinition is PrepareTargetedMovementActionPayloadDefinition payload && payload.RequireRecipient
                        && CollectPreparedMovementRecipients(resolvedState, issuer, target, active, payload).Count == 0) return false;
        }
        return true;
    }

    private bool ResolvePrepareTargetedMovementAction(ActiveEquipmentAbilityBinding source,
        EquipmentAbilityBindingDefinition binding, EquipmentAbilityActionDefinition action,
        PrepareTargetedMovementActionPayloadDefinition payload, BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        BattleState state = context.BattleState ?? _runtime?.GetState();
        _runtime?.BindGrantedEquipmentStatusLifetimes(context);
        var issuer = context.SourceUnit;
        var target = context.TargetUnit;
        var recipients = CollectPreparedMovementRecipients(state, issuer, target, source, payload);
        var previews = new List<BattlePreparedMovementPreview>();
        long grantId = issuer?.EquipmentTemporalState.PreparedMovementGrantSequence + 1 ?? 0;
        foreach (var actor in recipients)
        {
            var preparation = NewPreparation(state, issuer, actor, target, source, payload, grantId);
            actor.EquipmentTemporalState.PreparedMovements.TryGetValue(payload.ReplacementGroupId.ToString(), out var old);
            if (!BattlePreparedMovementRules.IsCurrent(state, actor, old)) old = null;
            int maxDistance = BattlePreparedMovementRules.ResolveMaxDistance(state, preparation);
            int oldDistance = old == null ? 0 : BattlePreparedMovementRules.ResolveMaxDistance(state, old);
            if (old != null && (oldDistance > maxDistance || oldDistance == maxDistance
                && (old.ExpiresAtTu > preparation.ExpiresAtTu || old.ExpiresAtTu == preparation.ExpiresAtTu
                    && string.CompareOrdinal(old.IssuerUnitId.ToString(), issuer.unit_id.ToString()) <= 0))) continue;
            previews.Add(new(actor.unit_id, preparation.ExpiresAtTu, old?.ExpiresAtTu ?? 0,
                maxDistance, payload.ReplacementGroupId, oldDistance));
            if (!context.IsPreview)
            {
                actor.EquipmentTemporalState.PreparedMovements[payload.ReplacementGroupId.ToString()] = preparation;
                context.Batch?.AddChangedUnitId(actor.unit_id);
                context.Batch?.AddLogLine($"{actor.display_name} 获得移动准备，最多 {maxDistance} 格，至 {preparation.ExpiresAtTu} TU。");
            }
        }
        if (!context.IsPreview && previews.Count > 0) issuer.EquipmentTemporalState.PreparedMovementGrantSequence = grantId;
        if (context.IsPreview) context.PreviewActionSink?.Invoke(new BattleEquipmentAbilityActionPreviewResult
        {
            BindingId = binding.BindingId, ActionId = action.ActionId,
            ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind), TriggerProbabilityBasisPoints = 10000,
            Guaranteed = true, Applied = previews.Count > 0, Supported = true, PreparedMovements = previews.AsReadOnly(),
            BlocksCommand = payload.RequireRecipient && recipients.Count == 0,
            LegalityReason = payload.RequireRecipient && recipients.Count == 0 ? "没有可领取移动准备的友军。" : "",
        });
        return previews.Count > 0;
    }
}
