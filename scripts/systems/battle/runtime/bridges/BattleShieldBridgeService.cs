internal sealed class BattleShieldBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleShieldRuntimePort
{
    bool IBattleShieldRuntimePort.HasActiveBattleState() => _runtime?._state != null;
}
