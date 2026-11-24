using System;
using System.Collections.Generic;
using Godot;

public sealed record BattlePredeterminedRollOptionItemView(
    int OptionIndex,
    BattlePredeterminedRollOption Option,
    string Label,
    bool Disabled,
    string Tooltip
);

public sealed record BattlePredeterminedRollTargetItemView(
    StringName UnitId,
    string Label,
    bool Disabled
);

public sealed partial class GameRuntimeBattleSelection
{
    internal void SetPredeterminedRollOptions(IReadOnlyList<BattlePredeterminedRollOption> options) =>
        _predeterminedRollHandler.SetOptions(options);

    internal IReadOnlyList<BattlePredeterminedRollOption> GetCachedPredeterminedRollOptions() =>
        _predeterminedRollHandler.GetCachedOptions();

    internal void SetPredeterminedRollDialogOverrides(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState stateOverride,
        Func<BattleCommand, BattlePreview> previewOverride = null
    ) => _predeterminedRollHandler.SetDialogOverrides(options, stateOverride, previewOverride);

    internal void ClearPredeterminedRollDialogOverrides() =>
        _predeterminedRollHandler.ClearDialogOverrides();

    internal IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildPredeterminedRollOptionItems(
        out int firstAvailableItemIndex
    ) => _predeterminedRollHandler.BuildOptionItems(out firstAvailableItemIndex);

    internal IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildPredeterminedRollTargetItems(
        int optionIndex,
        PredeterminedCheckKind kind,
        StringName previousTarget,
        BattleState fallbackState,
        out int selectedIndex
    ) => _predeterminedRollHandler.BuildTargetItems(
        optionIndex,
        kind,
        previousTarget,
        fallbackState,
        out selectedIndex
    );

    internal BattlePredeterminedRollOption GetPredeterminedRollOptionAt(int optionIndex) =>
        _predeterminedRollHandler.GetOptionAt(optionIndex);

    internal StringName GetPredeterminedRollTargetIdAt(int targetItemIndex) =>
        _predeterminedRollHandler.GetTargetIdAt(targetItemIndex);

    internal int FindPredeterminedRollTargetIndex(StringName targetUnitId) =>
        _predeterminedRollHandler.FindTargetIndex(targetUnitId);

    internal BattleCommand BuildPredeterminedRollCommand(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null
    ) => _predeterminedRollHandler.BuildCommand(
        optionIndex,
        checkKind,
        targetItemIndex,
        fallbackState
    );

    internal BattlePreview PreviewPredeterminedRoll(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    ) => _predeterminedRollHandler.Preview(
        optionIndex,
        checkKind,
        targetItemIndex,
        fallbackState,
        fallbackPreview
    );

    void IBattleSelectionSessionSurface.SetPredeterminedRollOptions(
        IReadOnlyList<BattlePredeterminedRollOption> options
    ) => SetPredeterminedRollOptions(options);

    IReadOnlyList<BattlePredeterminedRollOption>
        IBattleSelectionSessionSurface.GetCachedPredeterminedRollOptions() =>
            GetCachedPredeterminedRollOptions();

    void IBattleSelectionSessionSurface.SetPredeterminedRollDialogOverrides(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState stateOverride,
        Func<BattleCommand, BattlePreview> previewOverride
    ) => SetPredeterminedRollDialogOverrides(options, stateOverride, previewOverride);

    void IBattleSelectionSessionSurface.ClearPredeterminedRollDialogOverrides() =>
        ClearPredeterminedRollDialogOverrides();

    IReadOnlyList<BattlePredeterminedRollOptionItemView>
        IBattleSelectionSessionSurface.BuildPredeterminedRollOptionItems(
            out int firstAvailableItemIndex
        ) => BuildPredeterminedRollOptionItems(out firstAvailableItemIndex);

    IReadOnlyList<BattlePredeterminedRollTargetItemView>
        IBattleSelectionSessionSurface.BuildPredeterminedRollTargetItems(
            int optionIndex,
            PredeterminedCheckKind kind,
            StringName previousTarget,
            BattleState fallbackState,
            out int selectedIndex
        ) => BuildPredeterminedRollTargetItems(
            optionIndex,
            kind,
            previousTarget,
            fallbackState,
            out selectedIndex
        );

    BattlePredeterminedRollOption IBattleSelectionSessionSurface.GetPredeterminedRollOptionAt(
        int optionIndex
    ) => GetPredeterminedRollOptionAt(optionIndex);

    StringName IBattleSelectionSessionSurface.GetPredeterminedRollTargetIdAt(
        int targetItemIndex
    ) => GetPredeterminedRollTargetIdAt(targetItemIndex);

    int IBattleSelectionSessionSurface.FindPredeterminedRollTargetIndex(
        StringName targetUnitId
    ) => FindPredeterminedRollTargetIndex(targetUnitId);

    BattleCommand IBattleSelectionSessionSurface.BuildPredeterminedRollCommand(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState
    ) => BuildPredeterminedRollCommand(optionIndex, checkKind, targetItemIndex, fallbackState);

    BattlePreview IBattleSelectionSessionSurface.PreviewPredeterminedRoll(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState,
        Func<BattleCommand, BattlePreview> fallbackPreview
    ) => PreviewPredeterminedRoll(
        optionIndex,
        checkKind,
        targetItemIndex,
        fallbackState,
        fallbackPreview
    );
}
