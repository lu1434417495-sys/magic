using System.Collections.Generic;

internal interface IBattleSelectionReadView
{
    BattleEquipmentSpellOptionSnapshot GetSelectedEquipmentSpellOption();
    BattleEquipmentMeleeSelectionSnapshot GetSelectedEquipmentMeleeSelection();
    BattleEquipmentRangedAugmentSelectionSnapshot GetSelectedEquipmentRangedAugmentSelection();
    BattleHuntCaptureSelectionSnapshot GetHuntCaptureSelection();
    BattleEquipmentInsightSelection GetEquipmentInsightSelection();
    IReadOnlyList<BattlePredeterminedRollOption> GetPredeterminedRollOptions();
}

public sealed partial class GameRuntimeBattleSelection : IBattleSelectionReadView
{
    BattleEquipmentSpellOptionSnapshot IBattleSelectionReadView.GetSelectedEquipmentSpellOption() =>
        GetSelectedEquipmentSpellOption();

    BattleEquipmentMeleeSelectionSnapshot IBattleSelectionReadView.GetSelectedEquipmentMeleeSelection() =>
        GetSelectedEquipmentMeleeSelection();

    BattleEquipmentRangedAugmentSelectionSnapshot IBattleSelectionReadView.GetSelectedEquipmentRangedAugmentSelection() =>
        GetSelectedEquipmentRangedAugmentSelection();

    BattleHuntCaptureSelectionSnapshot IBattleSelectionReadView.GetHuntCaptureSelection() =>
        GetHuntCaptureSelection();

    BattleEquipmentInsightSelection IBattleSelectionReadView.GetEquipmentInsightSelection() =>
        GetEquipmentInsightSelection();

    IReadOnlyList<BattlePredeterminedRollOption> IBattleSelectionReadView.GetPredeterminedRollOptions() =>
        GetCachedPredeterminedRollOptions();
}
