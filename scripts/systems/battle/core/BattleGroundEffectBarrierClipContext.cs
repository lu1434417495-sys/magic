using System.Collections.Generic;
using Godot;

internal readonly record struct BattleGroundEffectBarrierClipContext(
    IReadOnlyList<CombatEffectDefinition> UnitEffectDefinitions,
    IReadOnlyList<CombatEffectDefinition> TerrainEffectDefinitions,
    IReadOnlyList<Vector2I> RawEffectCoords,
    IReadOnlyList<Vector2I> UnitEffectCoords,
    IReadOnlyList<Vector2I> TerrainEffectCoords,
    IReadOnlyList<Vector2I> VisibleEffectCoords,
    bool BarrierApplied,
    IReadOnlyList<Vector2I> UnitBlockedCoords = null,
    IReadOnlyList<Vector2I> TerrainBlockedCoords = null,
    IReadOnlyList<BattleGroundBarrierContact> BarrierContacts = null
)
{
}


internal readonly record struct BattleBarrierCoordClipResult(
    IReadOnlyList<Vector2I> AllowedCoords,
    IReadOnlyList<Vector2I> BlockedCoords
)
{
}

internal readonly record struct BattleGroundEffectBarrierClipResult(
    BattleBarrierCoordClipResult UnitEffects,
    BattleBarrierCoordClipResult TerrainEffects,
    IReadOnlyList<Vector2I> VisibleCoords,
    bool Applied,
    IReadOnlyList<BattleGroundBarrierContact> BarrierContacts = null
)
{
}
