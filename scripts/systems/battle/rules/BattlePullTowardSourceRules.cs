using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattlePullTowardSourceRules
{
    internal static Vector2I PickNextCoord(BattleState state, BattleGridService grid,
        BattleUnitState source, BattleUnitState target)
    {
        if (state == null || grid == null || source == null || target == null)
            return new(-1, -1);
        int distance = BattleGridDistanceService.GetDistanceBetweenUnits(source, target);
        var best = new Vector2I(-1, -1);
        foreach (var delta in new[] { Vector2I.Up, Vector2I.Left, Vector2I.Right, Vector2I.Down })
        {
            var candidate = target.GetAnchorCoord() + delta;
            int nextDistance = BattleGridDistanceService.GetDistanceFromUnitToFootprintAtAnchor(
                source, candidate, target.GetFootprintSize());
            if (nextDistance >= distance || !grid.CanTraverse(state, target.GetAnchorCoord(), candidate, target))
                continue;
            if (best.X < 0 || candidate.Y < best.Y || candidate.Y == best.Y && candidate.X < best.X)
                best = candidate;
        }
        return best;
    }

    internal static BattleForcedMovePreviewData BuildPreview(BattleState state, BattleGridService grid,
        BattleUnitState source, BattleUnitState target, IReadOnlyList<CombatEffectDefinition> effects,
        BattleSaveContext saveContext)
    {
        var effect = effects.FirstOrDefault(e => e.EffectKind == BattleEffectKind.ForcedMove
            && e.ForcedMoveModeKind == BattleForcedMoveMode.PullTowardSource);
        if (effect == null || source == null || target == null) return null;
        var saveEffect = effect.TriggerEventKind == CombatEffectTriggerEvent.DamageSaveFailed
            ? effects.FirstOrDefault(e => e.EffectKind == BattleEffectKind.Damage) : effect;
        var save = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(source, target, saveEffect, saveContext);
        int maximum = BattleForcedMoveResistanceRules.ResolveDistance(target,
            BattleForcedMoveMode.PullTowardSource, effect.ForcedMoveDistance);
        string reason = "";
        if (BattleTemporalStatusService.HasTimeStasis(target)
            || BattleEquipmentDefenseRules.ForcedMoveImmune(target, false)
            || target.GetStatusEffectsTyped().Any(s => s.forced_move_immune))
            reason = "目标免疫强制位移。";
        if (effect.ForcedMoveMaxTargetBodySize > 0 && target.GetBodySize() > effect.ForcedMoveMaxTargetBodySize)
            reason = "目标体型超过牵引上限。";
        if (save.HasSave && save.FailureProbabilityBasisPoints == 0)
            reason = save.Immune ? "目标免疫本次豁免效果。" : "本次豁免不会失败。";
        var detached = BattleDetachedPreviewState.Create(state);
        var detachedSource = detached.GetUnit(source.unit_id);
        var detachedTarget = detached.GetUnit(target.unit_id);
        int moved = 0;
        bool crossesBarrier = false;
        if (reason.Length == 0 && detachedTarget != null)
            for (int i = 0; i < maximum; i++)
            {
                var next = PickNextCoord(detached.State, grid, detachedSource, detachedTarget);
                if (next.X < 0) break;
                crossesBarrier |= BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(
                    detached.State, grid, detachedTarget, detachedTarget.GetAnchorCoord(), next);
                if (!grid.MoveUnit(detached.State, detachedTarget, next)) break;
                moved++;
            }
        if (reason.Length == 0 && moved == 0) reason = "牵引距离被抵消或路径受阻。";
        var targetPreview = new BattleForcedMoveTargetPreviewData
        {
            TargetUnitId = target.unit_id, TargetDisplayName = target.display_name,
            SourceCoord = target.GetAnchorCoord(),
            DestinationCoord = detachedTarget?.GetAnchorCoord() ?? target.GetAnchorCoord(),
            Distance = moved, MaximumDistance = maximum,
            TargetBodySize = target.GetBodySize(), MaximumTargetBodySize = effect.ForcedMoveMaxTargetBodySize,
            SaveDc = save.Dc, SaveAbility = save.Ability, SaveTag = save.SaveTag,
            SaveSuccessProbabilityBasisPoints = save.HasSave ? save.SuccessProbabilityBasisPoints : 0,
            SaveFailureProbabilityBasisPoints = save.HasSave ? save.FailureProbabilityBasisPoints : 10000,
            CanMoveOnFailedSave = moved > 0, BlockReason = reason,
        };
        return new BattleForcedMovePreviewData
        {
            Mode = BattleTypedNames.ForcedMovePullTowardSource,
            TargetUnitId = target.unit_id, SourceCoord = targetPreview.SourceCoord,
            DestinationCoord = targetPreview.DestinationCoord, Distance = moved, MaximumDistance = maximum,
            TargetBodySize = target.GetBodySize(), MaximumTargetBodySize = effect.ForcedMoveMaxTargetBodySize,
            AppliesContactPerEnteredCell = moved > 0, AppliesLandingContact = moved > 0,
            Targets = new[] { targetPreview },
            SummaryText = moved > 0
                ? $"同一次豁免失败且存活时，向施术者拉近最多 {moved} 格；受路径阻挡并逐格结算地形。"
                    + (crossesBarrier ? "路径经过屏障边界，需逐层结算穿越效果；若被阻停或倒下，将在此前停止。" : "")
                : reason,
        };
    }
}
