public partial class BattleState
{
    public BattlePredeterminedRollState PredeterminedRolls { get; private set; } = new();
    internal void CopyPredeterminedRollsFrom(BattleState source) =>
        PredeterminedRolls = source?.PredeterminedRolls.Clone() ?? new();
    internal void CopyPredeterminedRollsFrom(BattlePredeterminedRollState source) =>
        PredeterminedRolls = source?.Clone() ?? new();
}
