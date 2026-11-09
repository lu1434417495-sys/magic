using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleMapPanel
{
    private static readonly Vector2I PredeterminedRollPopupSize = new(620, 390);
    private Button _predeterminedRollButton;
    private PopupPanel _predeterminedRollPopup;
    private OptionButton _predeterminedRollOptionPicker;
    private OptionButton _predeterminedRollKindPicker;
    private OptionButton _predeterminedRollTargetPicker;
    private Label _predeterminedRollPreviewLabel;
    private Button _predeterminedRollConfirmButton;
    private IReadOnlyList<BattlePredeterminedRollOption> _predeterminedRollOptions =
        Array.Empty<BattlePredeterminedRollOption>();
    private readonly List<StringName> _predeterminedRollTargetIds = new();
    private BattleState _predeterminedRollStateOverride;
    private Func<BattleCommand, BattlePreview> _predeterminedRollPreviewOverride;

    private void CreatePredeterminedRollControls(HBoxContainer topBarRightCell)
    {
        _predeterminedRollButton = _create_dock_button(
            "PredeterminedRollButton",
            "预兆 · 0 AP"
        );
        _predeterminedRollButton.TooltipText =
            "为目标的下一次攻击或豁免准备固定自然骰；每次自身正常行动限一次。";
        _predeterminedRollButton.Visible = false;
        _predeterminedRollButton.Pressed += OpenPredeterminedRollPopup;
        topBarRightCell.AddChild(_predeterminedRollButton);

        _predeterminedRollPopup = new PopupPanel
        {
            Name = "PredeterminedRollPopup",
            Title = "准备预兆",
            Exclusive = true,
            WrapControls = false,
            Unresizable = true,
            MinSize = PredeterminedRollPopupSize,
            MaxSize = PredeterminedRollPopupSize,
            Size = PredeterminedRollPopupSize,
        };
        Color popupBackground = BattleUiTheme.PANEL_BG_DEEP();
        popupBackground.A = 0.995f;
        _predeterminedRollPopup.AddThemeStyleboxOverride(
            "panel",
            _build_panel_style(
                popupBackground,
                BattleUiTheme.PANEL_EDGE(),
                BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                BattleUiTheme.PANEL_BORDER(),
                BattleUiTheme.PANEL_SHADOW()
            )
        );
        _predeterminedRollPopup.PopupHide += ClearPredeterminedRollDialogOverrides;
        AddChild(_predeterminedRollPopup);

        var margin = new MarginContainer { Name = "PredeterminedRollMargin" };
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 16);
        _predeterminedRollPopup.AddChild(margin);

        var layout = new VBoxContainer { Name = "PredeterminedRollLayout" };
        layout.AddThemeConstantOverride("separation", 10);
        margin.AddChild(layout);

        Label title = PredeterminedRollLabel("PredeterminedRollTitle", 22);
        title.Text = "星图预兆";
        title.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_ACCENT());
        layout.AddChild(title);

        Label subtitle = PredeterminedRollLabel("PredeterminedRollSubtitle", 15);
        subtitle.Text = "选择独立预兆槽、检定类别和目标 · 0 AP / 0 MP";
        subtitle.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_SECONDARY());
        layout.AddChild(subtitle);

        _predeterminedRollOptionPicker = new OptionButton
        {
            Name = "PredeterminedRollOptionPicker",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _predeterminedRollOptionPicker.ItemSelected += _ =>
        {
            RefreshPredeterminedRollTargets();
            RefreshPredeterminedRollPreview();
        };
        layout.AddChild(_predeterminedRollOptionPicker);

        var selectionRow = new HBoxContainer { Name = "PredeterminedRollSelectionRow" };
        selectionRow.AddThemeConstantOverride("separation", 10);
        layout.AddChild(selectionRow);

        _predeterminedRollKindPicker = new OptionButton
        {
            Name = "PredeterminedRollKindPicker",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _predeterminedRollKindPicker.AddItem("攻击检定", (int)PredeterminedCheckKind.Attack);
        _predeterminedRollKindPicker.AddItem(
            "豁免",
            (int)PredeterminedCheckKind.SavingThrow
        );
        _predeterminedRollKindPicker.ItemSelected += _ =>
        {
            RefreshPredeterminedRollTargets();
            RefreshPredeterminedRollPreview();
        };
        selectionRow.AddChild(_predeterminedRollKindPicker);

        _predeterminedRollTargetPicker = new OptionButton
        {
            Name = "PredeterminedRollTargetPicker",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _predeterminedRollTargetPicker.ItemSelected += _ =>
            RefreshPredeterminedRollPreview();
        selectionRow.AddChild(_predeterminedRollTargetPicker);

        _predeterminedRollPreviewLabel = PredeterminedRollLabel(
            "PredeterminedRollPreviewLabel",
            16
        );
        _predeterminedRollPreviewLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _predeterminedRollPreviewLabel.CustomMinimumSize = new Vector2(0, 86);
        layout.AddChild(_predeterminedRollPreviewLabel);

        var actionRow = new HBoxContainer
        {
            Name = "PredeterminedRollActionRow",
            Alignment = BoxContainer.AlignmentMode.End,
        };
        actionRow.AddThemeConstantOverride("separation", 8);
        layout.AddChild(actionRow);

        Button cancel = new()
        {
            Name = "PredeterminedRollCancelButton",
            Text = "取消",
            FocusMode = FocusModeEnum.None,
        };
        cancel.Pressed += () => _predeterminedRollPopup.Hide();
        actionRow.AddChild(cancel);

        _predeterminedRollConfirmButton = new Button
        {
            Name = "PredeterminedRollConfirmButton",
            Text = "免费准备",
            FocusMode = FocusModeEnum.None,
            Disabled = true,
        };
        _predeterminedRollConfirmButton.Pressed += SubmitPredeterminedRoll;
        actionRow.AddChild(_predeterminedRollConfirmButton);
    }

    private void RefreshPredeterminedRollButton()
    {
        _predeterminedRollOptions = _runtime_proxy?.GetPredeterminedRollOptions()
            ?? Array.Empty<BattlePredeterminedRollOption>();
        bool hasOptions = _predeterminedRollOptions.Count > 0;
        bool hasAvailable = _predeterminedRollOptions.Any(option => option?.IsAvailable == true);
        if (_predeterminedRollButton == null)
            return;
        _predeterminedRollButton.Visible = hasOptions;
        _predeterminedRollButton.Disabled = !hasAvailable
            || _runtime_proxy?.IsBattlePresentationBusy == true
            || IsPresentationBusy
            || IsLoadingBattle();
        _predeterminedRollButton.Text = hasAvailable ? "预兆 · 0 AP" : "预兆 · 暂不可用";
        _predeterminedRollButton.TooltipText = BuildPredeterminedRollSummary(
            _predeterminedRollOptions
        );
    }

    private void OpenPredeterminedRollPopup()
    {
        RefreshPredeterminedRollButton();
        if (_predeterminedRollButton?.Disabled != false)
            return;
        PopulatePredeterminedRollDialog(
            _predeterminedRollOptions,
            _runtime_proxy?.GetBattleState()
        );
        _predeterminedRollPopup.PopupCentered(PredeterminedRollPopupSize);
    }

    private void PopulatePredeterminedRollDialog(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState state
    )
    {
        _predeterminedRollOptions = options ?? Array.Empty<BattlePredeterminedRollOption>();
        _predeterminedRollStateOverride = state;
        _predeterminedRollOptionPicker.Clear();
        var duplicateCounts = _predeterminedRollOptions
            .Where(option => option != null)
            .GroupBy(option => option.NaturalRoll)
            .ToDictionary(group => group.Key, group => group.Count());
        var duplicateIndexes = new Dictionary<int, int>();
        int firstAvailable = -1;
        for (int index = 0; index < _predeterminedRollOptions.Count; index++)
        {
            BattlePredeterminedRollOption option = _predeterminedRollOptions[index];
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
            _predeterminedRollOptionPicker.AddItem(
                $"自然骰 {option.NaturalRoll} · {option.DisplayName}{duplicateLabel}{remainingLabel}",
                index
            );
            int itemIndex = _predeterminedRollOptionPicker.ItemCount - 1;
            _predeterminedRollOptionPicker.SetItemDisabled(itemIndex, !option.IsAvailable);
            _predeterminedRollOptionPicker.SetItemTooltip(
                itemIndex,
                option.IsAvailable
                    ? $"作用距离 {option.Range} 格 · 持续 {option.DurationTu} TU"
                    : option.UnavailableReason
            );
            if (firstAvailable < 0 && option.IsAvailable)
                firstAvailable = itemIndex;
        }
        if (firstAvailable >= 0)
            _predeterminedRollOptionPicker.Select(firstAvailable);
        RefreshPredeterminedRollTargets();
        RefreshPredeterminedRollPreview();
    }

    private void RefreshPredeterminedRollTargets()
    {
        StringName previousTarget = SelectedPredeterminedRollTargetId();
        _predeterminedRollTargetIds.Clear();
        _predeterminedRollTargetPicker.Clear();
        BattleState state = PredeterminedRollState();
        BattleUnitState actor = state?.GetUnit(state.active_unit_id);
        BattlePredeterminedRollOption option = SelectedPredeterminedRollOption();
        PredeterminedCheckKind kind = SelectedPredeterminedRollKind();
        if (actor == null || option == null)
            return;

        using var observationGrid = new BattleGridService();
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
        int selectedIndex = -1;
        foreach (BattleUnitState target in targets)
        {
            bool ally = target.faction_id == actor.faction_id;
            bool allowedTeam = ally
                || kind == PredeterminedCheckKind.SavingThrow && option.AllowEnemySave;
            _predeterminedRollTargetPicker.AddItem(
                $"{(ally ? "我方" : "敌方")} · {DisplayUnitName(target)}"
            );
            int itemIndex = _predeterminedRollTargetPicker.ItemCount - 1;
            _predeterminedRollTargetIds.Add(target.unit_id);
            _predeterminedRollTargetPicker.SetItemDisabled(itemIndex, !allowedTeam);
            if (allowedTeam && target.unit_id == previousTarget)
                selectedIndex = itemIndex;
            else if (allowedTeam && selectedIndex < 0)
                selectedIndex = itemIndex;
        }
        if (selectedIndex >= 0)
            _predeterminedRollTargetPicker.Select(selectedIndex);
    }

    private void RefreshPredeterminedRollPreview()
    {
        BattleCommand command = BuildSelectedPredeterminedRollCommand();
        BattlePreview preview = command == null
            ? null
            : _predeterminedRollPreviewOverride?.Invoke(command)
                ?? _runtime_proxy?.PreviewBattleCommand(command);
        bool busy = _runtime_proxy?.IsBattlePresentationBusy == true
            || IsPresentationBusy
            || IsLoadingBattle();
        bool allowed = !busy && preview?.allowed == true;
        _predeterminedRollConfirmButton.Disabled = !allowed;
        BattlePredeterminedRollOption option = SelectedPredeterminedRollOption();
        if (busy)
        {
            _predeterminedRollPreviewLabel.Text = "战斗表现尚未完成，请稍候。";
            return;
        }
        if (command == null || option == null)
        {
            _predeterminedRollPreviewLabel.Text = "请选择可用预兆槽和目标。";
            return;
        }
        string previewText = FirstPreviewLine(preview);
        _predeterminedRollPreviewLabel.Text = allowed
            ? $"自然骰 {option.NaturalRoll} · 0 AP · 0 MP · 不推进 TU · 持续 {option.DurationTu} TU\n{previewText}"
            : string.IsNullOrEmpty(previewText)
                ? "当前选择不可用。"
                : previewText;
    }

    private void SubmitPredeterminedRoll()
    {
        RefreshPredeterminedRollPreview();
        if (_predeterminedRollConfirmButton.Disabled)
            return;
        BattleCommand command = BuildSelectedPredeterminedRollCommand();
        RuntimeCommandResult result = _runtime_proxy?.IssueBattleCommand(command)
            ?? RuntimeCommandResult.Failure(
                "运行时尚未初始化。",
                RuntimeCommandCode.RuntimeUnavailable
            );
        if (!result.Ok)
        {
            _predeterminedRollPreviewLabel.Text = result.Message ?? "预兆准备失败。";
            return;
        }
        _predeterminedRollPopup.Hide();
        RefreshPredeterminedRollButton();
        RefreshCurrentHover(_runtime_proxy?.GetBattleState());
    }

    private void ClearPredeterminedRollDialogOverrides()
    {
        _predeterminedRollStateOverride = null;
        _predeterminedRollPreviewOverride = null;
    }

    private BattleCommand BuildSelectedPredeterminedRollCommand()
    {
        BattleState state = PredeterminedRollState();
        BattlePredeterminedRollOption option = SelectedPredeterminedRollOption();
        StringName targetId = SelectedPredeterminedRollTargetId();
        if (state == null || option == null || targetId == "")
            return null;
        return new BattleCommand
        {
            CommandKind = BattleCommandKind.PrepareRoll,
            unit_id = state.active_unit_id,
            target_unit_id = targetId,
            PredeterminedRollSelection = new BattlePredeterminedRollSelection(
                option.OptionId,
                SelectedPredeterminedRollKind()
            ),
        };
    }

    private BattlePredeterminedRollOption SelectedPredeterminedRollOption()
    {
        int selected = _predeterminedRollOptionPicker?.Selected ?? -1;
        if (selected < 0 || selected >= _predeterminedRollOptionPicker.ItemCount)
            return null;
        int optionIndex = _predeterminedRollOptionPicker.GetItemId(selected);
        return optionIndex >= 0 && optionIndex < _predeterminedRollOptions.Count
            ? _predeterminedRollOptions[optionIndex]
            : null;
    }

    private PredeterminedCheckKind SelectedPredeterminedRollKind()
    {
        int selected = _predeterminedRollKindPicker?.Selected ?? 0;
        int id = selected >= 0 && selected < _predeterminedRollKindPicker.ItemCount
            ? _predeterminedRollKindPicker.GetItemId(selected)
            : (int)PredeterminedCheckKind.Attack;
        return Enum.IsDefined(typeof(PredeterminedCheckKind), id)
            ? (PredeterminedCheckKind)id
            : PredeterminedCheckKind.Attack;
    }

    private StringName SelectedPredeterminedRollTargetId()
    {
        int selected = _predeterminedRollTargetPicker?.Selected ?? -1;
        return selected >= 0 && selected < _predeterminedRollTargetIds.Count
            ? _predeterminedRollTargetIds[selected]
            : new StringName("");
    }

    private BattleState PredeterminedRollState() =>
        _predeterminedRollStateOverride ?? _runtime_proxy?.GetBattleState();

    private static string BuildPredeterminedRollSummary(
        IReadOnlyList<BattlePredeterminedRollOption> options
    )
    {
        if (options == null || options.Count == 0)
            return "当前没有预兆槽。";
        var lines = new List<string>
        {
            "免费准备 · 每次自身正常行动限一次 · 不推进 TU",
        };
        foreach (BattlePredeterminedRollOption option in options)
        {
            if (option == null)
                continue;
            lines.Add(
                $"自然骰 {option.NaturalRoll} · {option.DisplayName} · "
                + (option.IsAvailable ? "可用" : option.UnavailableReason)
            );
        }
        return string.Join("\n", lines);
    }

    private static string FirstPreviewLine(BattlePreview preview) =>
        preview?.LogLinesTyped?.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))
        ?? "";

    private static Label PredeterminedRollLabel(string name, int fontSize)
    {
        var label = new Label
        {
            Name = name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    private static string DisplayUnitName(BattleUnitState unit) =>
        string.IsNullOrWhiteSpace(unit?.display_name)
            ? unit?.unit_id.ToString() ?? "单位"
            : unit.display_name;

    internal void ShowPredeterminedRollDialogForTest(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState state,
        Func<BattleCommand, BattlePreview> preview
    )
    {
        _predeterminedRollPreviewOverride = preview;
        PopulatePredeterminedRollDialog(options, state);
        _predeterminedRollPopup.PopupCentered(PredeterminedRollPopupSize);
    }

    internal BattleCommand SelectPredeterminedRollForTest(
        string optionId,
        PredeterminedCheckKind checkKind,
        StringName targetUnitId
    )
    {
        for (int itemIndex = 0; itemIndex < _predeterminedRollOptionPicker.ItemCount; itemIndex++)
        {
            int optionIndex = _predeterminedRollOptionPicker.GetItemId(itemIndex);
            if (
                optionIndex >= 0
                && optionIndex < _predeterminedRollOptions.Count
                && _predeterminedRollOptions[optionIndex]?.OptionId == optionId
            )
            {
                _predeterminedRollOptionPicker.Select(itemIndex);
                break;
            }
        }
        for (int itemIndex = 0; itemIndex < _predeterminedRollKindPicker.ItemCount; itemIndex++)
        {
            if (_predeterminedRollKindPicker.GetItemId(itemIndex) == (int)checkKind)
            {
                _predeterminedRollKindPicker.Select(itemIndex);
                break;
            }
        }
        RefreshPredeterminedRollTargets();
        for (int itemIndex = 0; itemIndex < _predeterminedRollTargetIds.Count; itemIndex++)
        {
            if (_predeterminedRollTargetIds[itemIndex] == targetUnitId)
            {
                _predeterminedRollTargetPicker.Select(itemIndex);
                break;
            }
        }
        RefreshPredeterminedRollPreview();
        return BuildSelectedPredeterminedRollCommand();
    }
}
