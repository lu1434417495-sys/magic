using System;
using System.Linq;

internal static partial class BattleAiBonusStepPolicy
{
    internal static BattleCommand Choose(SanitizedBattleView view, BattleUnitState actor,
        Func<BattleCommand, BattlePreview> preview)
    {
        BattleBonusStepOpportunity bonusStep = view.IsValid ? view.BonusStep : null;
        if (bonusStep == null || actor == null) return null;
        BattleCommand best = null;
        int bestDistance = BattleBonusStepRules.Distance(new[] { actor.GetAnchorCoord() }, bonusStep.FrozenTargetCoords) * 10000;
        foreach (var command in BattleAiSanitizedEvalBridge.GetBonusStepCandidates(view, actor))
        {
            var result = preview(command);
            if (result?.allowed != true) continue;
            if (result.BonusStepPath?.ExpectedContactDamage >= actor.GetCurrentHp()) continue;
            int distance = result.BonusStepPath?.ExpectedDistanceBasisPoints(bonusStep.FrozenTargetCoords)
                ?? BattleBonusStepRules.Distance(new[] { result.resolved_anchor_coord }, bonusStep.FrozenTargetCoords) * 10000;
            distance -= (result.BonusStepPath?.ExpectedContactDamage ?? 0) * 1000;
            if (distance <= bestDistance) continue;
            best = command; bestDistance = distance;
        }
        return best ?? new BattleCommand { CommandKind = BattleCommandKind.SkipBonusStep, unit_id = actor.unit_id };
    }
}
