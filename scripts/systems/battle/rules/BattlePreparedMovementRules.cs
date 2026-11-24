using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattlePreparedMovementPlan(bool Allowed, IReadOnlyList<Vector2I> Path, string Message)
{
    internal Vector2I FinalCoord => Path.Count > 0 ? Path[^1] : new(-1, -1);
    internal int Distance => Math.Max(Path.Count - 1, 0);
    internal static BattlePreparedMovementPlan Denied(string reason) => new(false, Array.Empty<Vector2I>(), reason);
}

internal static class BattlePreparedMovementRules
{
    internal static bool IsSourceActive(BattleState state, BattlePreparedMovementPreparation preparation)
    {
        var issuer = state?.GetUnit(preparation.IssuerUnitId);
        var beneficiary = state?.GetUnit(preparation.BeneficiaryUnitId);
        return issuer?.IsAlive() == true && beneficiary?.IsAlive() == true
            && issuer.faction_id != "" && issuer.faction_id == beneficiary.faction_id
            && issuer.HasEffectiveTrait(preparation.RequiredSourceTraitId)
            && issuer.GetEquipmentAbilitySourcesReadViewTyped().Any(s => s.SourceKind == EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold
                && s.GearSetId == preparation.GearSetId);
    }

    internal static bool IsCurrent(BattleState state, BattleUnitState actor, BattlePreparedMovementPreparation preparation)
    {
        if (state == null || actor?.IsAlive() != true || preparation == null
            || preparation.BeneficiaryUnitId != actor.unit_id || (state.timeline?.current_tu ?? 0) >= preparation.ExpiresAtTu
            || !IsSourceActive(state, preparation) || state.GetUnit(preparation.TargetUnitId)?.IsAlive() != true)
            return false;
        var target = state.GetUnit(preparation.TargetUnitId);
        if (target.faction_id == "" || target.faction_id == actor.faction_id) return false;
        long serial = actor.EquipmentTemporalState.NormalActionSerial;
        if (preparation.EligibleActivationSequence is long eligible
            && (serial != eligible || actor.EquipmentTemporalState.EndedNormalActionSerial >= eligible)) return false;
        return true;
    }

    internal static bool TryGetPreparation(BattleState state, BattleUnitState actor, out BattlePreparedMovementPreparation preparation)
    {
        preparation = actor?.EquipmentTemporalState.PreparedMovements.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => p.Value).FirstOrDefault(p => IsCurrent(state, actor, p));
        return preparation != null;
    }

    internal static bool HasAvailableQuota(BattleUnitState actor, BattlePreparedMovementPreparation preparation) =>
        actor.EquipmentTemporalState.PreparedMovementLastConsumedAction.GetValueOrDefault(preparation.GroupId.ToString(), -1)
            != actor.EquipmentTemporalState.NormalActionSerial;

    internal static int ResolveMaxDistance(BattleState state, BattlePreparedMovementPreparation preparation)
    {
        var issuer = state?.GetUnit(preparation.IssuerUnitId);
        var status = issuer?.GetStatusEffect(preparation.EnhancementStatusId);
        bool enhanced = status != null && status.stacks > 0 && status.duration > 0
            && status.source_provenance_unit_id == issuer.unit_id && status.source_provenance_binding_id != ""
            && issuer.GetEquipmentAbilitySourcesReadViewTyped().Any(s => s.GearSetId == preparation.GearSetId
                && s.EffectiveInstanceKey == status.source_provenance_effective_key
                && s.AbilityIds.Contains(status.source_provenance_binding_id))
            && issuer.EquipmentTemporalState.BoundStatuses.Values.Any(b => b.StatusId == preparation.EnhancementStatusId
                && b.BindingId == status.source_provenance_binding_id && b.EffectiveKey == status.source_provenance_effective_key
                && (state.timeline?.current_tu ?? 0) < b.ExpiresAtTu);
        return enhanced ? preparation.EnhancedMaxDistance : preparation.MaxDistance;
    }

    internal static BattlePreparedMovementPlan BuildPlan(BattleState state, BattleGridService grid,
        BattleUnitState actor, Vector2I destination, bool observed = true)
    {
        if (state == null || actor == null || grid == null || state.active_unit_id != actor.unit_id
            || state.PhaseKind != BattlePhaseKind.UnitActing || !TryGetPreparation(state, actor, out var preparation))
            return BattlePreparedMovementPlan.Denied("当前没有可用的移动准备。");
        if (!HasAvailableQuota(actor, preparation)) return BattlePreparedMovementPlan.Denied("本次正常行动已经使用过预备移动。");
        return BuildPath(state, grid, actor, preparation, destination, observed);
    }

    internal static BattlePreparedMovementPlan BuildPath(BattleState state, BattleGridService grid,
        BattleUnitState actor, BattlePreparedMovementPreparation preparation, Vector2I destination, bool observed)
    {
        if (actor.HasPendingCast()) return BattlePreparedMovementPlan.Denied("读条或蓄力期间无法使用预备移动。");
        if (BattleMovementLegalityRules.IsMovementBlocked(actor) || BattleStatusSemanticTable.HasSkipTurnControl(actor))
            return BattlePreparedMovementPlan.Denied("当前状态无法执行预备移动。");
        var target = state.GetUnit(preparation.TargetUnitId);
        if (target?.IsAlive() != true || !BattleObservationRules.CanTarget(state, grid, actor, target))
            return BattlePreparedMovementPlan.Denied("无法观察到目标。");
        Vector2I start = actor.GetAnchorCoord();
        if (!BattleSourceRetreatRules.TryResolveSelectionDirection(start, destination, out var direction))
            return BattlePreparedMovementPlan.Denied("预备移动必须沿同一正交方向。");
        int distance = Math.Abs(destination.X - start.X) + Math.Abs(destination.Y - start.Y);
        if (distance < 1 || distance > ResolveMaxDistance(state, preparation))
            return BattlePreparedMovementPlan.Denied("移动距离超出准备上限。");
        BattleState planning = state;
        if (observed)
        {
            planning = BattleObservationRules.CreateObservedPreviewState(state, grid, actor).State;
            actor = planning.GetUnit(actor.unit_id);
            target = planning.GetUnit(target.unit_id);
        }
        var path = new List<Vector2I> { start };
        for (int i = 1; i <= distance; i++)
        {
            var from = start + direction * (i - 1);
            var to = start + direction * i;
            int oldDistance = BattleGridDistanceService.GetDistanceFromUnitToFootprintAtAnchor(target, from, actor.GetFootprintSize());
            int newDistance = BattleGridDistanceService.GetDistanceFromUnitToFootprintAtAnchor(target, to, actor.GetFootprintSize());
            if (newDistance >= oldDistance) return BattlePreparedMovementPlan.Denied("每一步必须接近当前可观察的目标。");
            if (!grid.CanUnitStepBetweenAnchors(planning, actor, from, to)
                || BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(planning, grid, actor, from, to))
                return BattlePreparedMovementPlan.Denied("预备移动路径被阻挡。");
            path.Add(to);
        }
        return new(true, path.AsReadOnly(), "");
    }

    internal static IEnumerable<BattleCommand> Candidates(BattleState state, BattleUnitState actor)
    {
        if (!TryGetPreparation(state, actor, out var preparation) || !HasAvailableQuota(actor, preparation)) yield break;
        using var grid = new BattleGridService();
        foreach (var direction in BattleSourceRetreatRules.CardinalDirections)
            for (int distance = 1; distance <= ResolveMaxDistance(state, preparation); distance++)
            {
                var coord = actor.GetAnchorCoord() + direction * distance;
                if (BuildPlan(state, grid, actor, coord).Allowed)
                    yield return new BattleCommand { CommandKind = BattleCommandKind.PreparedMove, unit_id = actor.unit_id, target_coord = coord };
            }
    }

    internal static void Reconcile(BattleState state)
    {
        if (state == null) return;
        foreach (var actor in state.GetUnitsTyped())
            foreach (var pair in actor.EquipmentTemporalState.PreparedMovements.ToArray())
                if (!IsCurrent(state, actor, pair.Value)) actor.EquipmentTemporalState.PreparedMovements.Remove(pair.Key);
    }

    internal static void OnActivationAccepted(BattleState state, BattleUnitState actor)
    {
        if (actor == null) return;
        foreach (var pair in actor.EquipmentTemporalState.PreparedMovements.ToArray())
            if (pair.Value.EligibleActivationSequence == null)
                actor.EquipmentTemporalState.PreparedMovements[pair.Key] = pair.Value with
                { EligibleActivationSequence = actor.EquipmentTemporalState.NormalActionSerial };
        Reconcile(state);
    }

    internal static void OnActivationEnded(BattleUnitState actor)
    {
        if (actor == null) return;
        foreach (var pair in actor.EquipmentTemporalState.PreparedMovements.ToArray())
            if (pair.Value.EligibleActivationSequence is long eligible
                && eligible <= actor.EquipmentTemporalState.NormalActionSerial)
                actor.EquipmentTemporalState.PreparedMovements.Remove(pair.Key);
    }
}
