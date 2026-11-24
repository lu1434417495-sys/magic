internal static class BattleAiPeriodicHealingDenialRules
{
    internal static int Estimate(
        BattleState state,
        BattleUnitState actor,
        BattleUnitState before,
        BattleUnitState after
    ) => BattlePeriodicHealingDenialRules.Estimate(state, actor, before, after);
}
