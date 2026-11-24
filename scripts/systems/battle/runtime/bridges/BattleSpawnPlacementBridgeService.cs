internal sealed class BattleSpawnPlacementBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSpawnPlacementRuntimePort
{
    BattleState IBattleSpawnPlacementRuntimePort.GetState() => _runtime?.GetState();

    BattleGridService IBattleSpawnPlacementRuntimePort.GetGridService() => _runtime?._grid_service;
}
