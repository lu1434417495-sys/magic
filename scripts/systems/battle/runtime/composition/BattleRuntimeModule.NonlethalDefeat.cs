public sealed partial class BattleRuntimeModule
{
    private static BattleDefeatHandlingOptions NormalizeNonlethalDefeatOptions(
        BattleUnitState defeatedUnit,
        BattleDefeatHandlingOptions options
    )
    {
        if (!BattleNonlethalDefeatRules.IsNonlethalDefeated(defeatedUnit))
            return options;
        return new BattleDefeatHandlingOptions(
            collectLoot: options.CollectLoot,
            recordEnemyDefeatedAchievement: options.RecordEnemyDefeatedAchievement,
            killProvenance: BattleKillProvenance.None
        );
    }

    internal static bool ShouldSuppressKillRewards(BattleUnitState defeatedUnit) =>
        BattleNonlethalDefeatRules.IsNonlethalDefeated(defeatedUnit);
}
