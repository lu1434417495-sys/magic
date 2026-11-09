internal static class BattleChallengeRatingRules
{
    internal static bool IsLowerThanSourceLevel(
        BattleUnitState target,
        BattleUnitState source
    ) =>
        target?.ChallengeRating is double targetChallengeRating
        && double.IsFinite(targetChallengeRating)
        && targetChallengeRating >= 0
        && source?.CharacterLevel > 0
        && targetChallengeRating < source.CharacterLevel;
}
