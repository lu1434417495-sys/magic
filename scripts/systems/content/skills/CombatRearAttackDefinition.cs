public sealed class CombatRearAttackDefinition
{
    public CombatRearAttackDefinition(int maximumHeightDelta,
        BattleBlinkStrikePresentationStyle presentationStyle = BattleBlinkStrikePresentationStyle.None)
    {
        MaximumHeightDelta = maximumHeightDelta;
        PresentationStyle = presentationStyle;
    }

    public int MaximumHeightDelta { get; }
    public BattleBlinkStrikePresentationStyle PresentationStyle { get; }
}
