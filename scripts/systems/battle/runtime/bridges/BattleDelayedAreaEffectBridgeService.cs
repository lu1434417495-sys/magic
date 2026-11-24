using Godot;

internal sealed class BattleDelayedAreaEffectBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleDelayedAreaEffectRuntimePort
{
    BattleState IBattleDelayedAreaEffectRuntimePort.GetState() => _runtime?.GetState();

    BattleGridService IBattleDelayedAreaEffectRuntimePort.GetGridService() =>
        _runtime?.GetGridService();

    BattleTerrainEffectSystem IBattleDelayedAreaEffectRuntimePort.GetTerrainEffectSystem() =>
        _runtime?._terrain_effect_system;

    int IBattleDelayedAreaEffectRuntimePort.IncrementTerrainEffectNonce() =>
        _runtime?.IncrementTerrainEffectNonce() ?? 0;

    void IBattleDelayedAreaEffectRuntimePort.AppendChangedCoord(
        BattleEventBatch batch,
        Vector2I coord
    ) => _runtime?.AppendChangedCoord(batch, coord);
}
