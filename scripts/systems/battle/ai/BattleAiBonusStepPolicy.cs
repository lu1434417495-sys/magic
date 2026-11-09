using System;
using System.Linq;

internal static class BattleAiBonusStepPolicy
{
    internal static BattleCommand Choose(BattleState state, BattleUnitState actor,
        Func<BattleCommand, BattlePreview> preview)
    {
        if (state?.BonusStep == null || actor == null) return null;
        BattleCommand best = null;
        int bestDistance = BattleBonusStepRules.Distance(new[] { actor.GetAnchorCoord() }, state.BonusStep.FrozenTargetCoords) * 10000;
        foreach (var command in BattleBonusStepRules.Candidates(state, actor))
        {
            var result = preview(command);
            if (result?.allowed != true) continue;
            if (result.BonusStepPath?.ExpectedContactDamage >= actor.GetCurrentHp()) continue;
            int distance = result.BonusStepPath?.ExpectedDistanceBasisPoints(state.BonusStep.FrozenTargetCoords)
                ?? BattleBonusStepRules.Distance(new[] { result.resolved_anchor_coord }, state.BonusStep.FrozenTargetCoords) * 10000;
            distance -= (result.BonusStepPath?.ExpectedContactDamage ?? 0) * 1000;
            if (distance <= bestDistance) continue;
            best = command; bestDistance = distance;
        }
        return best ?? new BattleCommand { CommandKind = BattleCommandKind.SkipBonusStep, unit_id = actor.unit_id };
    }
}
