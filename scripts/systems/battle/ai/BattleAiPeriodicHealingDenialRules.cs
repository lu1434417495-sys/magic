internal static partial class BattleAiPeriodicHealingDenialRules
{
    internal static int Estimate(
        SanitizedBattleView view,
        BattleUnitState actor,
        BattleUnitState before,
        BattleUnitState after
    ) => BattleAiSanitizedScoreBridge.EstimatePeriodicHealingDenial(view, actor, before, after);
}
