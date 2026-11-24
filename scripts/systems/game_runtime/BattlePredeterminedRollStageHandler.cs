using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattlePredeterminedRollStageHandler
{
    private readonly GameRuntimeBattleSelection _selection;
    private IReadOnlyList<BattlePredeterminedRollOption> _predeterminedRollOptions =
        Array.Empty<BattlePredeterminedRollOption>();
    private readonly List<StringName> _predeterminedRollTargetIds = new();
    private BattleState _predeterminedRollStateOverride;
    private Func<BattleCommand, BattlePreview> _predeterminedRollPreviewOverride;

    internal BattlePredeterminedRollStageHandler(GameRuntimeBattleSelection selection)
    {
        _selection = selection;
    }

    internal void SetOptions(IReadOnlyList<BattlePredeterminedRollOption> options) =>
        _predeterminedRollOptions = options ?? Array.Empty<BattlePredeterminedRollOption>();

    internal IReadOnlyList<BattlePredeterminedRollOption> GetCachedOptions() =>
        _predeterminedRollOptions;

    internal void SetDialogOverrides(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState stateOverride,
        Func<BattleCommand, BattlePreview> previewOverride = null
    )
    {
        _predeterminedRollOptions = options ?? Array.Empty<BattlePredeterminedRollOption>();
        _predeterminedRollStateOverride = stateOverride;
        _predeterminedRollPreviewOverride = previewOverride;
    }

    internal void ClearDialogOverrides()
    {
        _predeterminedRollStateOverride = null;
        _predeterminedRollPreviewOverride = null;
    }

    internal void Reset()
    {
        _predeterminedRollOptions = Array.Empty<BattlePredeterminedRollOption>();
        _predeterminedRollTargetIds.Clear();
        _predeterminedRollStateOverride = null;
        _predeterminedRollPreviewOverride = null;
    }

    internal IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildOptionItems(
        out int firstAvailableItemIndex
    ) => BuildOptionItems(_predeterminedRollOptions, out firstAvailableItemIndex);

    internal static IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildOptionItems(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        out int firstAvailableItemIndex
    )
    {
        firstAvailableItemIndex = -1;
        IReadOnlyList<BattlePredeterminedRollOption> safeOptions =
            options ?? Array.Empty<BattlePredeterminedRollOption>();
        var items = new List<BattlePredeterminedRollOptionItemView>();
        var duplicateCounts = safeOptions
            .Where(option => option != null)
            .GroupBy(option => option.NaturalRoll)
            .ToDictionary(group => group.Key, group => group.Count());
        var duplicateIndexes = new Dictionary<int, int>();
        for (int index = 0; index < safeOptions.Count; index++)
        {
            BattlePredeterminedRollOption option = safeOptions[index];
            if (option == null)
                continue;
            int key = option.NaturalRoll;
            duplicateIndexes.TryGetValue(key, out int duplicateIndex);
            duplicateIndex += 1;
            duplicateIndexes[key] = duplicateIndex;
            string duplicateLabel = duplicateCounts[key] > 1
                ? $" · 槽 {duplicateIndex}/{duplicateCounts[key]}"
                : "";
            string remainingLabel = option.RemainingUses > 0
                ? $" · 剩余 {option.RemainingUses}"
                : "";
            string label =
                $"自然骰 {option.NaturalRoll} · {option.DisplayName}{duplicateLabel}{remainingLabel}";
            string tooltip = option.IsAvailable
                ? $"作用距离 {option.Range} 格 · 持续 {option.DurationTu} TU"
                : option.UnavailableReason;
            int itemIndex = items.Count;
            items.Add(new BattlePredeterminedRollOptionItemView(
                index,
                option,
                label,
                !option.IsAvailable,
                tooltip
            ));
            if (firstAvailableItemIndex < 0 && option.IsAvailable)
                firstAvailableItemIndex = itemIndex;
        }
        return items;
    }

    internal IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildTargetItems(
        int optionIndex,
        PredeterminedCheckKind kind,
        StringName previousTarget,
        BattleState fallbackState,
        out int selectedIndex
    )
    {
        BattleState state = _predeterminedRollStateOverride
            ?? _selection.GetBattleState()
            ?? fallbackState;
        return BuildTargetItems(
            state,
            _selection.GetBattleGridService(),
            GetOptionAt(optionIndex),
            kind,
            previousTarget,
            _predeterminedRollTargetIds,
            out selectedIndex
        );
    }

    internal static IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildTargetItems(
        BattleState state,
        BattleGridService portGrid,
        BattlePredeterminedRollOption option,
        PredeterminedCheckKind kind,
        StringName previousTarget,
        List<StringName> targetIdsOut,
        out int selectedIndex
    )
    {
        selectedIndex = -1;
        targetIdsOut?.Clear();
        var items = new List<BattlePredeterminedRollTargetItemView>();
        BattleUnitState actor = state?.GetUnit(state.active_unit_id);
        if (actor == null || option == null)
            return items;

        using BattleGridService ownedGrid = portGrid == null ? new BattleGridService() : null;
        BattleGridService observationGrid = portGrid ?? ownedGrid;
        IEnumerable<BattleUnitState> targets = state.GetUnitsTyped()
            .Where(unit => unit?.IsAlive() == true)
            .Where(unit => unit.faction_id == actor.faction_id
                || BattleObservationRules.ResolveForFaction(
                    state,
                    observationGrid,
                    actor.faction_id,
                    unit
                ).IsVisible)
            .OrderBy(unit => unit.faction_id == actor.faction_id ? 0 : 1)
            .ThenBy(unit => unit.display_name ?? "", StringComparer.Ordinal)
            .ThenBy(unit => unit.unit_id.ToString(), StringComparer.Ordinal);
        foreach (BattleUnitState target in targets)
        {
            bool ally = target.faction_id == actor.faction_id;
            bool allowedTeam = ally
                || kind == PredeterminedCheckKind.SavingThrow && option.AllowEnemySave;
            int itemIndex = items.Count;
            targetIdsOut?.Add(target.unit_id);
            items.Add(new BattlePredeterminedRollTargetItemView(
                target.unit_id,
                $"{(ally ? "我方" : "敌方")} · {DisplayPredeterminedUnitName(target)}",
                !allowedTeam
            ));
            if (allowedTeam && target.unit_id == previousTarget)
                selectedIndex = itemIndex;
            else if (allowedTeam && selectedIndex < 0)
                selectedIndex = itemIndex;
        }
        return items;
    }

    internal BattlePredeterminedRollOption GetOptionAt(int optionIndex) =>
        optionIndex >= 0 && optionIndex < _predeterminedRollOptions.Count
            ? _predeterminedRollOptions[optionIndex]
            : null;

    internal StringName GetTargetIdAt(int targetItemIndex) =>
        targetItemIndex >= 0 && targetItemIndex < _predeterminedRollTargetIds.Count
            ? _predeterminedRollTargetIds[targetItemIndex]
            : new StringName("");

    internal int FindTargetIndex(StringName targetUnitId) =>
        _predeterminedRollTargetIds.IndexOf(targetUnitId);

    internal BattleCommand BuildCommand(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null
    )
    {
        BattleState state = _predeterminedRollStateOverride
            ?? _selection.GetBattleState()
            ?? fallbackState;
        return BuildCommand(state, GetOptionAt(optionIndex), checkKind, GetTargetIdAt(targetItemIndex));
    }

    internal static BattleCommand BuildCommand(
        BattleState state,
        BattlePredeterminedRollOption option,
        PredeterminedCheckKind checkKind,
        StringName targetId
    )
    {
        if (state == null || option == null || targetId == "")
            return null;
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.PrepareRoll,
            unit_id = state.active_unit_id,
            target_unit_id = targetId,
        };
        command.SetPredeterminedRollSelection(
            new BattlePredeterminedRollSelection(option.OptionId, checkKind)
        );
        return command;
    }

    internal BattlePreview Preview(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    )
    {
        BattleCommand command = BuildCommand(
            optionIndex,
            checkKind,
            targetItemIndex,
            fallbackState
        );
        if (command == null)
            return null;
        if (_predeterminedRollPreviewOverride != null)
            return _predeterminedRollPreviewOverride(command);
        if (_selection.HasPort)
            return _selection.PreviewBattleCommand(command);
        return fallbackPreview?.Invoke(command);
    }

    private static string DisplayPredeterminedUnitName(BattleUnitState unit) =>
        string.IsNullOrWhiteSpace(unit?.display_name)
            ? unit?.unit_id.ToString() ?? "单位"
            : unit.display_name;
}
