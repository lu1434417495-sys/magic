public partial class BattleUnitState
{
    public AuthoredMindReadFactsDefinition MindReadFacts { get; set; }
    // Total character/creature level, projected by the roster owner. Zero means
    // the input did not declare a level; level-scaled abilities must fail closed.
    public int CharacterLevel { get; set; }
    public int HighestProfessionRank { get; set; }
    public int PersistentHpMaxPenalty { get; set; }

    // A template fact, independent of character level. Null is undeclared;
    // fractional CR and explicit zero must survive clone and wire projection.
    public double? ChallengeRating { get; set; }
}
