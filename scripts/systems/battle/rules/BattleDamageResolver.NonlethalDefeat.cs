public partial class BattleDamageResolver
{
    private static bool TryMarkNonlethalDefeatAfterFatalInterception(
        BattleUnitState targetUnit
    ) => BattleNonlethalDefeatRules.TryMarkAfterFatalInterception(targetUnit);
}
