using System.Collections.Generic;
using Godot;

internal interface IBattleSelectionStageHandler
{
    bool CanHandle(GameRuntimeBattleSelectionStage stage);
    BattleRefreshMode HandleClick(BattleUnitState activeUnit, Vector2I targetCoord);
    BattleCommand BuildPreviewCommand(BattleUnitState activeUnit, Vector2I coord);
    List<Vector2I> CollectValidTargetCoords(BattleUnitState activeUnit);
    bool TryCancelStage();
}
