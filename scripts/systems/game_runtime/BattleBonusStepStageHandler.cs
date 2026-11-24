using Godot;

internal sealed class BattleBonusStepStageHandler
{
    private readonly GameRuntimeBattleSelection _selection;

    internal BattleBonusStepStageHandler(GameRuntimeBattleSelection selection)
    {
        _selection = selection;
    }

    internal bool TryHandlePhaseClick(
        BattleState battleState,
        Vector2I targetCoord,
        out BattleRefreshMode refreshMode
    )
    {
        if (battleState?.PhaseKind == BattlePhaseKind.ChoosingBonusStep)
        {
            refreshMode = _selection.IssueBattleCommand(
                new BattleCommand
                {
                    CommandKind = BattleCommandKind.BonusStep,
                    unit_id = battleState.active_unit_id,
                    target_coord = targetCoord,
                }
            );
            return true;
        }

        if (battleState?.PhaseKind == BattlePhaseKind.ChoosingFacing)
        {
            BattleUnitState unit = battleState.GetUnit(battleState.active_unit_id);
            if (unit == null)
            {
                refreshMode = BattleRefreshMode.Overlay;
                return true;
            }
            refreshMode = _selection.IssueBattleCommand(
                new BattleCommand
                {
                    CommandKind = BattleCommandKind.ConfirmFacing,
                    unit_id = unit.unit_id,
                    Facing = BattleFacingRules.FaceVector(
                        targetCoord * 2 - BattleFacingRules.CenterTwice(unit),
                        unit.Facing
                    ),
                }
            );
            return true;
        }

        refreshMode = BattleRefreshMode.None;
        return false;
    }
}
