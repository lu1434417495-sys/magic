using System;
using System.Collections.Generic;
using Godot;

public partial class BattleMapPanel
{
    private void RefreshPredeterminedRollButton() =>
        _tacticalGearActionPresenter?.RefreshPredeterminedRollButtonFromProxy();

    internal void ShowPredeterminedRollDialogForTest(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState state,
        Func<BattleCommand, BattlePreview> preview
    ) => _tacticalGearActionPresenter?.ShowPredeterminedRollDialogForTest(options, state, preview);

    internal BattleCommand SelectPredeterminedRollForTest(
        string optionId,
        PredeterminedCheckKind checkKind,
        StringName targetUnitId
    ) => _tacticalGearActionPresenter?.SelectPredeterminedRollForTest(
        optionId,
        checkKind,
        targetUnitId
    );
}
