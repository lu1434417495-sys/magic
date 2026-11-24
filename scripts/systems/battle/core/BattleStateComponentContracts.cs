public interface IBattleStateComponent
{
    string ComponentKey { get; }
    void CloneForPreview(BattleState targetState);
    void ClearForBattleReset();
    object CaptureMutationStableValue();
}

public interface IBattleUnitStateComponent
{
    string ComponentKey { get; }
    bool ClearOnDeath => false;
    void CloneForPreview(BattleUnitState targetUnit);
    void ClearForBattleReset();
    object CaptureMutationStableValue();
}
