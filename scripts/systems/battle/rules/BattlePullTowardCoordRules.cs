using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattlePullTowardCoordRules
{
    internal static BattleForcedMovePreviewData BuildPreview(BattleState state, BattleGridService grid,
        BattleUnitState source, IReadOnlyList<StringName> targetIds, Vector2I center,
        IReadOnlyList<CombatEffectDefinition> effects, BattleSaveContext saveContext)
    {
        var effect = effects?.FirstOrDefault(e => e.EffectKind == BattleEffectKind.ForcedMove
            && e.ForcedMoveModeKind == BattleForcedMoveMode.PullTowardCoord);
        if (effect == null || state == null || grid == null || source == null) return null;
        var saveEffect = effect.TriggerEventKind == CombatEffectTriggerEvent.DamageSaveFailed
            ? effects.FirstOrDefault(e => e.EffectKind == BattleEffectKind.Damage) : effect;
        var detached = BattleDetachedPreviewState.Create(state);
        var targets = new List<BattleForcedMoveTargetPreviewData>();
        bool crossesBarrier = false;
        foreach (var id in (targetIds ?? Array.Empty<StringName>()).OrderBy(id => id.ToString(), StringComparer.Ordinal))
        {
            var target = detached.GetUnit(id);
            if (target == null || !target.IsAlive()) continue;
            var origin = target.GetAnchorCoord();
            var save = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(source, target, saveEffect, saveContext);
            int maximum = BattleForcedMoveResistanceRules.ResolveDistance(target, BattleForcedMoveMode.PullTowardCoord, effect.ForcedMoveDistance);
            string reason = "";
            if (BattleTemporalStatusService.HasTimeStasis(target)
                || BattleEquipmentDefenseRules.ForcedMoveImmune(target, false)
                || target.GetStatusEffectsTyped().Any(s => s.forced_move_immune)) reason = "目标免疫强制位移。";
            if (effect.ForcedMoveMaxTargetBodySize > 0 && target.GetBodySize() > effect.ForcedMoveMaxTargetBodySize)
                reason = "目标体型超过牵引上限。";
            if (save.HasSave && save.FailureProbabilityBasisPoints == 0)
                reason = save.Immune ? "目标免疫本次豁免效果。" : "本次豁免不会失败。";
            int moved = 0;
            if (reason.Length == 0)
                for (int i = 0; i < maximum; i++)
                {
                    var next = PickNextCoord(detached.State, grid, target, center);
                    if (next.X < 0) break;
                    crossesBarrier |= BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(detached.State, grid, target, target.GetAnchorCoord(), next);
                    if (!grid.MoveUnit(detached.State, target, next)) break;
                    moved++;
                }
            if (reason.Length == 0 && moved == 0) reason = "牵引距离被抵消或路径受阻。";
            targets.Add(new BattleForcedMoveTargetPreviewData
            {
                TargetUnitId = id, TargetDisplayName = target.display_name, SourceCoord = origin,
                DestinationCoord = target.GetAnchorCoord(), Distance = moved, MaximumDistance = maximum,
                TargetBodySize = target.GetBodySize(), MaximumTargetBodySize = effect.ForcedMoveMaxTargetBodySize,
                SaveDc = save.Dc, SaveAbility = save.Ability, SaveTag = save.SaveTag,
                SaveSuccessProbabilityBasisPoints = save.HasSave ? save.SuccessProbabilityBasisPoints : 0,
                SaveFailureProbabilityBasisPoints = save.HasSave ? save.FailureProbabilityBasisPoints : 10000,
                CanMoveOnFailedSave = moved > 0, BlockReason = reason,
            });
        }
        return new BattleForcedMovePreviewData
        {
            Mode = BattleTypedNames.ToStringName(BattleForcedMoveMode.PullTowardCoord),
            DestinationCoord = center, MaximumDistance = effect.ForcedMoveDistance,
            Targets = targets, AppliesContactPerEnteredCell = true, AppliesLandingContact = true,
            SummaryText = $"同一次豁免失败且存活时，向选定地格拉近最多 {effect.ForcedMoveDistance} 格。落点展示所有目标均失败且存活的分支，按目标顺序结算并避免重叠。"
                + (crossesBarrier ? "路径经过屏障边界，接触反应可能使位移提前停止。" : ""),
        };
    }

    internal static Vector2I PickNextCoord(BattleState state, BattleGridService grid,
        BattleUnitState target, Vector2I center)
    {
        if (state == null || grid == null || target == null) return new(-1, -1);
        int distance = BattleGridDistanceService.GetDistanceFromUnitToCoord(target, center);
        if (distance <= 0) return new(-1, -1);
        var best = new Vector2I(-1, -1);
        foreach (var delta in new[] { Vector2I.Up, Vector2I.Left, Vector2I.Right, Vector2I.Down })
        {
            var candidate = target.GetAnchorCoord() + delta;
            int nextDistance = int.MaxValue;
            var size = target.GetFootprintSize();
            for (int y = 0; y < size.Y; y++)
                for (int x = 0; x < size.X; x++)
                    nextDistance = Math.Min(nextDistance, BattleGridDistanceService.GetDistance(candidate + new Vector2I(x, y), center));
            if (nextDistance >= distance || !grid.CanTraverse(state, target.GetAnchorCoord(), candidate, target)) continue;
            if (best.X < 0 || candidate.Y < best.Y || candidate.Y == best.Y && candidate.X < best.X) best = candidate;
        }
        return best;
    }
}
