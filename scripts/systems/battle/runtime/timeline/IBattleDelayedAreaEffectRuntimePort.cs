using Godot;

internal interface IBattleDelayedAreaEffectRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleTerrainEffectSystem GetTerrainEffectSystem();
    int IncrementTerrainEffectNonce();
    void AppendChangedCoord(BattleEventBatch batch, Vector2I coord);
}
