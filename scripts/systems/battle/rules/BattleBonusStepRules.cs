using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleBonusStepRules
{
    internal static BattleSourceRetreatPlan BuildPlan(BattleState state, BattleGridService grid,
        BattleUnitState actor, Vector2I destination, bool movementBlocked)
    {
        var opportunity = state?.BonusStep;
        if (actor?.IsAlive() != true || grid == null || opportunity?.ActorId != actor.unit_id
            || state.active_unit_id != actor.unit_id
            || state.PhaseKind is not (BattlePhaseKind.UnitActing or BattlePhaseKind.ChoosingBonusStep))
            return BattleSourceRetreatPlan.Denied("当前没有可用撤步机会。");
        if (!actor.GetEquipmentAbilitySourcesReadViewTyped().Any(source => source != null
            && source.SourceEquipmentInstanceId == opportunity.AnchorInstanceId && source.AbilityIds != null
            && source.AbilityIds.Any(binding => $"{source.EffectiveInstanceKey}::{binding}" == opportunity.SourceKey))
            || !BattleEquipmentStealthRules.ActiveSources(actor).Any(source => source.OwnerKey == opportunity.SourceKey
                && source.Profile.Operation == EquipmentStealthOperationKind.BonusStep
                && source.Profile.UsageGroupId == opportunity.UsageGroupId))
            return BattleSourceRetreatPlan.Denied("撤步来源已经失效。");
        if (movementBlocked || BattleStatusSemanticTable.HasSkipTurnControl(actor))
            return BattleSourceRetreatPlan.Denied("当前状态无法撤步。");
        Vector2I start = actor.GetAnchorCoord();
        if (!BattleSourceRetreatRules.TryResolveSelectionDirection(start, destination, out var direction))
            return BattleSourceRetreatPlan.Denied("撤步必须沿同一正交方向。");
        int distance = Math.Abs(destination.X - start.X) + Math.Abs(destination.Y - start.Y);
        if (distance < 1 || distance > opportunity.Definition.MaxDistance)
            return BattleSourceRetreatPlan.Denied("撤步距离超出可用范围。");
        var path = new List<Vector2I> { start };
        bool stopped = false;
        for (int i = 1; i <= distance; i++)
        {
            Vector2I from = start + direction * (i - 1), to = start + direction * i;
            if (Distance(grid.GetUnitTargetCoords(actor, to), opportunity.FrozenTargetCoords)
                    <= Distance(grid.GetUnitTargetCoords(actor, from), opportunity.FrozenTargetCoords))
                return BattleSourceRetreatPlan.Denied("每一步必须远离命中时的目标占格。");
            if (!grid.CanUnitStepBetweenAnchors(state, actor, from, to)
                || BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(state, grid, actor, from, to))
            {
                if (path.Count == 1) return BattleSourceRetreatPlan.Denied("撤步路径被阻挡。");
                stopped = true;
                break;
            }
            path.Add(to);
        }
        return new(true, distance, path, "", stopped);
    }

    internal static int Distance(IEnumerable<Vector2I> left, IEnumerable<Vector2I> right) =>
        left.SelectMany(a => right.Select(b => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y)))
            .DefaultIfEmpty(int.MaxValue).Min();

    internal static IEnumerable<BattleCommand> Candidates(BattleState state, BattleUnitState actor)
    {
        if (state?.BonusStep?.ActorId != actor?.unit_id) yield break;
        foreach (var direction in BattleSourceRetreatRules.CardinalDirections)
            for (int distance = 1; distance <= state.BonusStep.Definition.MaxDistance; distance++)
                yield return new BattleCommand { CommandKind = BattleCommandKind.BonusStep,
                    unit_id = actor.unit_id, target_coord = actor.GetAnchorCoord() + direction * distance };
    }
}
