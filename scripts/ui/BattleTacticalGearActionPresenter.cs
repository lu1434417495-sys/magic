using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Plain C# IDisposable presenter owning the tactical gear-action controls in
/// BattleMapPanel: Search, BonusStep, PreparedMovement, and PredeterminedRolls
/// (button + popup dialog). All Godot signal subscriptions use named handlers and
/// are explicitly unbound in Dispose().
/// </summary>
internal sealed class BattleTacticalGearActionPresenter : IDisposable
{
    private static readonly Vector2I PredeterminedRollPopupSize = new(620, 390);

    internal sealed class HostAdapter
    {
        internal Func<string, string, Button> CreateDockButton { get; init; }
        internal Action<Button> ApplyTacticalButtonSkin { get; init; }
        internal Func<Color, Color, int, int, Color, StyleBoxFlat> BuildPanelStyle { get; init; }
        internal Func<WorldMapRuntimeProxy> GetRuntimeProxy { get; init; }
        internal Func<bool> IsBusy { get; init; }
        internal Func<bool> IsPresentationBusy { get; init; }
        internal Func<BattleBoard2D> GetBattleBoard { get; init; }
        internal Func<Label> GetHintLabel { get; init; }
        internal Func<Button> GetResolveButton { get; init; }
        internal Func<PanelContainer> GetSkillPanel { get; init; }
        internal Action EmitClearSkillPressed { get; init; }
        internal Action RequestMapViewportUpdate { get; init; }
        internal Action SyncTacticalActionStripVisibility { get; init; }
        internal Action<BattleState> RefreshCurrentHover { get; init; }
    }

    private sealed class PredeterminedRollLocalDialogState
    {
        private IReadOnlyList<BattlePredeterminedRollOption> _options =
            Array.Empty<BattlePredeterminedRollOption>();
        private readonly List<StringName> _targetIds = new();
        private BattleState _stateOverride;
        private Func<BattleCommand, BattlePreview> _previewOverride;

        internal void SetOptions(IReadOnlyList<BattlePredeterminedRollOption> options) =>
            _options = options ?? Array.Empty<BattlePredeterminedRollOption>();

        internal IReadOnlyList<BattlePredeterminedRollOption> GetCachedOptions() => _options;

        internal void SetDialogOverrides(
            IReadOnlyList<BattlePredeterminedRollOption> options,
            BattleState stateOverride,
            Func<BattleCommand, BattlePreview> previewOverride
        )
        {
            _options = options ?? Array.Empty<BattlePredeterminedRollOption>();
            _stateOverride = stateOverride;
            _previewOverride = previewOverride;
        }

        internal void ClearDialogOverrides()
        {
            _stateOverride = null;
            _previewOverride = null;
        }

        internal void ClearAll()
        {
            _options = Array.Empty<BattlePredeterminedRollOption>();
            _targetIds.Clear();
            _stateOverride = null;
            _previewOverride = null;
        }

        internal IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildOptionItems(
            out int firstAvailableItemIndex
        ) => BattlePredeterminedRollStageHandler.BuildOptionItems(_options, out firstAvailableItemIndex);

        internal IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildTargetItems(
            int optionIndex,
            PredeterminedCheckKind kind,
            StringName previousTarget,
            BattleState fallbackState,
            out int selectedIndex
        ) => BattlePredeterminedRollStageHandler.BuildTargetItems(
            _stateOverride ?? fallbackState,
            null,
            GetOptionAt(optionIndex),
            kind,
            previousTarget,
            _targetIds,
            out selectedIndex
        );

        internal BattlePredeterminedRollOption GetOptionAt(int optionIndex) =>
            optionIndex >= 0 && optionIndex < _options.Count ? _options[optionIndex] : null;

        internal StringName GetTargetIdAt(int targetItemIndex) =>
            targetItemIndex >= 0 && targetItemIndex < _targetIds.Count
                ? _targetIds[targetItemIndex]
                : new StringName("");

        internal int FindTargetIndex(StringName targetUnitId) => _targetIds.IndexOf(targetUnitId);

        internal BattleCommand BuildCommand(
            int optionIndex,
            PredeterminedCheckKind checkKind,
            int targetItemIndex,
            BattleState fallbackState
        ) => BattlePredeterminedRollStageHandler.BuildCommand(
            _stateOverride ?? fallbackState,
            GetOptionAt(optionIndex),
            checkKind,
            GetTargetIdAt(targetItemIndex)
        );

        internal BattlePreview Preview(
            int optionIndex,
            PredeterminedCheckKind checkKind,
            int targetItemIndex,
            BattleState fallbackState
        )
        {
            BattleCommand command = BuildCommand(optionIndex, checkKind, targetItemIndex, fallbackState);
            return command != null ? _previewOverride?.Invoke(command) : null;
        }
    }

    private readonly HostAdapter _host;

    private Button _searchButton;

    private MenuButton _bonusStepButton;
    private PopupMenu _bonusStepPopup;
    private Button _skipBonusStepButton;
    private readonly Dictionary<long, Vector2I> _bonusStepMenuDestinations = new();
    private BattleHudBonusStepSnapshot _bonusStepDock = BattleHudBonusStepSnapshot.Empty;

    private Button _preparedMovementButton;
    private BattlePreparedMovementView _preparedMovementDock = BattlePreparedMovementView.Empty;
    private bool _fallbackChoosingPreparedMovement;
    private StringName _fallbackPreparedMovementActorId = "";

    private Button _predeterminedRollButton;
    private PopupPanel _predeterminedRollPopup;
    private Label _predeterminedRollTitleLabel;
    private Label _predeterminedRollSubtitleLabel;
    private OptionButton _predeterminedRollOptionPicker;
    private OptionButton _predeterminedRollKindPicker;
    private OptionButton _predeterminedRollTargetPicker;
    private Label _predeterminedRollPreviewLabel;
    private Button _predeterminedRollCancelButton;
    private Button _predeterminedRollConfirmButton;
    private PredeterminedRollLocalDialogState _localPredeterminedRollFallback;
    private string _predeterminedRollLabel = "预置检定";

    internal BattleTacticalGearActionPresenter(HostAdapter host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    internal BattleHudBonusStepSnapshot BonusStepDock
    {
        get => _bonusStepDock;
        set => _bonusStepDock = value ?? BattleHudBonusStepSnapshot.Empty;
    }

    internal BattlePreparedMovementView PreparedMovementDock
    {
        get => _preparedMovementDock;
        set => _preparedMovementDock = value ?? BattlePreparedMovementView.Empty;
    }

    internal void CreateControls(Container tacticalHost, Control popupParent)
    {
        if (tacticalHost == null)
            return;

        _searchButton = _host.CreateDockButton("SearchButton", "搜索 · 1 AP");
        _searchButton.TooltipText = "搜索 6 格内有视线的隐藏目标；成功后定位 60 TU。";
        _host.ApplyTacticalButtonSkin(_searchButton);
        _searchButton.Pressed += OnSearchPressed;
        tacticalHost.AddChild(_searchButton);

        CreatePredeterminedRollControls(tacticalHost, popupParent);
        CreateBonusStepControls(tacticalHost);
        CreatePreparedMovementControls(tacticalHost);
    }

    internal void SetSearchButtonVisible(bool visible)
    {
        if (_searchButton != null)
            _searchButton.Visible = visible;
    }

    internal void RefreshSearchButton()
    {
        if (_searchButton == null)
            return;
        BattleState state = _host.GetRuntimeProxy()?.GetBattleState();
        _searchButton.Disabled = _host.IsBusy() || state == null
            || state.PhaseKind != BattlePhaseKind.UnitActing
            || !state.TryGetUnitTyped(state.active_unit_id, out BattleUnitState actor)
            || actor.ControlModeKind != BattleUnitControlMode.Manual || actor.GetCurrentAp() < 1
            || actor.IsTurnCastingExhaustedTyped()
            || BattleStatusSemanticTable.HasSkipTurnControl(actor);
    }

    internal void ApplyTacticalActions(BattleHudGearSetTacticalActionsSnapshot tacticalActions)
    {
        if (tacticalActions == null)
            return;
        _bonusStepDock = tacticalActions.BonusStep ?? BattleHudBonusStepSnapshot.Empty;
        _preparedMovementDock = tacticalActions.PreparedMovement ?? BattlePreparedMovementView.Empty;
        ApplyPredeterminedRollOptions(
            tacticalActions.PredeterminedRolls,
            tacticalActions.PredeterminedRollButtonLabel,
            tacticalActions.PredeterminedRollTitle,
            tacticalActions.PredeterminedRollSubtitle,
            tacticalActions.PredeterminedRollSummaryTooltip
        );
    }

    internal void RefreshBonusStepControls()
    {
        if (_bonusStepButton == null)
            return;
        bool visible = _bonusStepDock.Visible;
        bool enabled = visible && !_host.IsBusy() && _bonusStepDock.Enabled;
        bool hasAllowedChoice = false;
        foreach (BattleHudBonusStepChoice choice in _bonusStepDock.Choices)
        {
            if (choice.Allowed)
            {
                hasAllowedChoice = true;
                break;
            }
        }
        string actionButtonLabel = !string.IsNullOrEmpty(_bonusStepDock.ActionLabel)
            ? _bonusStepDock.ActionLabel
            : _bonusStepDock.CooldownRemainingTu > 0 && !_bonusStepDock.HasOpportunity
                ? $"追加位移 · {_bonusStepDock.CooldownRemainingTu} TU"
                : "追加位移 · 0 AP";
        string skipLabel = !string.IsNullOrEmpty(_bonusStepDock.SkipLabel)
            ? _bonusStepDock.SkipLabel
            : "跳过位移";
        string tooltipText = !string.IsNullOrEmpty(_bonusStepDock.TooltipText)
            ? _bonusStepDock.TooltipText
            : !string.IsNullOrEmpty(_bonusStepDock.DisabledReason)
                ? _bonusStepDock.DisabledReason
                : "选择远离命中目标的位移落点（也可直接点击棋盘高亮落点）";

        _bonusStepButton.Visible = visible;
        _bonusStepButton.Text = actionButtonLabel;
        _bonusStepButton.TooltipText = tooltipText;
        _skipBonusStepButton.Text = skipLabel;
        _skipBonusStepButton.Visible = visible && (_bonusStepDock.HasOpportunity || _bonusStepDock.Choosing);
        _bonusStepButton.Disabled = !enabled || !hasAllowedChoice;
        _skipBonusStepButton.Disabled = !enabled;
        if (_searchButton != null)
            _searchButton.Visible = !_bonusStepDock.Choosing;
        if (_bonusStepDock.Choosing)
        {
            Button resolveButton = _host.GetResolveButton();
            if (resolveButton != null)
            {
                resolveButton.Text = $"{skipLabel} ⏎";
                resolveButton.Disabled = !enabled;
            }
            PanelContainer skillPanel = _host.GetSkillPanel();
            if (skillPanel != null)
                skillPanel.Visible = false;
            Label hintLabel = _host.GetHintLabel();
            if (hintLabel != null)
            {
                hintLabel.Text = hasAllowedChoice
                    ? !string.IsNullOrEmpty(_bonusStepDock.ChoosingHintText)
                        ? _bonusStepDock.ChoosingHintText
                        : "追加位移：点击棋盘高亮落点或右侧菜单；Enter / Esc 跳过。"
                    : !string.IsNullOrEmpty(_bonusStepDock.ChoosingEmptyHintText)
                        ? _bonusStepDock.ChoosingEmptyHintText
                        : $"当前没有合法落点；Enter / Esc 或点击“{skipLabel}”继续。";
                hintLabel.Visible = true;
            }
        }
        _host.SyncTacticalActionStripVisibility?.Invoke();
    }

    internal bool IsChoosingPreparedMovement()
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.IsChoosingPreparedMovement()
            : _fallbackChoosingPreparedMovement;
    }

    internal void RefreshPreparedMovementControls()
    {
        if (_preparedMovementButton == null)
            return;
        bool busy = _host.IsBusy();
        SyncPreparedMovementDockSelection(_preparedMovementDock.ActorId, _preparedMovementDock.Enabled, busy);
        bool enabled = _preparedMovementDock.Enabled && !busy;
        bool choosing = IsChoosingPreparedMovement();
        string actionLabel = !string.IsNullOrEmpty(_preparedMovementDock.ActionLabel)
            ? _preparedMovementDock.ActionLabel
            : "预备移动 · 0 AP";
        string cancelLabel = !string.IsNullOrEmpty(_preparedMovementDock.CancelLabel)
            ? _preparedMovementDock.CancelLabel
            : "取消选点";
        string tooltipHeader = !string.IsNullOrEmpty(_preparedMovementDock.TooltipHeader)
            ? _preparedMovementDock.TooltipHeader
            : $"向 {_preparedMovementDock.TargetDisplayName} 推进 · 剩余 {_preparedMovementDock.RemainingTu} TU";
        string hintText = !string.IsNullOrEmpty(_preparedMovementDock.HintText)
            ? _preparedMovementDock.HintText
            : "预备移动：选择高亮落点；右键或点击取消可保留准备。";

        _preparedMovementButton.Visible = _preparedMovementDock.Visible;
        _preparedMovementButton.Disabled = !enabled;
        _preparedMovementButton.Text = choosing ? cancelLabel : actionLabel;
        _preparedMovementButton.TooltipText = $"{tooltipHeader}\n{_preparedMovementDock.Reason}";
        Label hintLabel = _host.GetHintLabel();
        if (choosing && hintLabel != null)
        {
            hintLabel.Text = hintText;
            hintLabel.Visible = true;
        }
        _host.SyncTacticalActionStripVisibility?.Invoke();
    }

    internal void ApplyPreparedMovementSelection()
    {
        BattleBoard2D board = _host.GetBattleBoard();
        if (!IsChoosingPreparedMovement() || board == null)
            return;
        string badgePrefix = !string.IsNullOrEmpty(_preparedMovementDock.ChoiceBadgePrefix)
            ? _preparedMovementDock.ChoiceBadgePrefix
            : "移动";
        Vector2I[] coords = _preparedMovementDock.Choices
            .Where(choice => choice.Enabled)
            .Select(choice => choice.Coord)
            .ToArray();
        Dictionary<Vector2I, string> badges = _preparedMovementDock.Choices
            .Where(choice => choice.Enabled)
            .ToDictionary(choice => choice.Coord, choice => $"{badgePrefix} {choice.Distance} 格");
        board.UpdateSelection(
            new Vector2I(-1, -1),
            valid_target_coords: coords,
            target_selection_mode: "movement",
            target_hit_badges: badges
        );
        _host.RequestMapViewportUpdate?.Invoke();
    }

    internal bool HandlePreparedMovementClick(Vector2I coord)
    {
        if (!IsChoosingPreparedMovement())
            return false;
        if (_host.IsPresentationBusy() || !_preparedMovementDock.Enabled)
            return true;
        BattlePreparedMovementChoice choice = _preparedMovementDock.Choices.FirstOrDefault(
            candidate => candidate.Coord == coord && candidate.Enabled
        );
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (choice == null || proxy == null)
            return true;
        BattlePreparedMovementHoverPreview validation = PreviewPreparedMovementHover(
            _preparedMovementDock.ActorId,
            coord,
            choice.Distance
        );
        if (validation?.Preview?.allowed != true)
            return true;
        CancelPreparedMovementSelectionState();
        proxy.CommandBattlePreparedMoveTo(coord);
        RefreshPreparedMovementControls();
        return true;
    }

    internal bool CancelPreparedMovementSelection()
    {
        if (!CancelPreparedMovementSelectionState())
            return false;
        _host.EmitClearSkillPressed?.Invoke();
        RefreshPreparedMovementControls();
        return true;
    }

    internal bool HandlePreparedMovementHover(Vector2I coord)
    {
        if (!IsChoosingPreparedMovement())
            return false;
        BattlePreparedMovementChoice choice = _preparedMovementDock.Choices.FirstOrDefault(
            candidate => candidate.Coord == coord && candidate.Enabled
        );
        BattlePreparedMovementHoverPreview hover = choice == null
            ? null
            : PreviewPreparedMovementHover(_preparedMovementDock.ActorId, coord, choice.Distance);
        BattlePreview preview = hover?.Preview;
        _host.GetBattleBoard()?.SetEffectPreviewCoords(
            preview?.allowed == true ? preview.SourceRetreatPathTyped : null
        );
        Label hintLabel = _host.GetHintLabel();
        if (hintLabel != null && preview?.allowed == true && !string.IsNullOrEmpty(hover.HintText))
            hintLabel.Text = hover.HintText;
        else
            RefreshPreparedMovementControls();
        _host.RequestMapViewportUpdate?.Invoke();
        return true;
    }

    internal void RefreshPredeterminedRollButtonFromProxy()
    {
        IReadOnlyList<BattlePredeterminedRollOption> options =
            _host.GetRuntimeProxy()?.GetPredeterminedRollOptions()
            ?? Array.Empty<BattlePredeterminedRollOption>();
        ApplyPredeterminedRollOptions(options);
    }

    internal void ApplyPredeterminedRollOptions(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        string projectedButtonLabel = "",
        string projectedTitle = "",
        string projectedSubtitle = "",
        string projectedSummaryTooltip = ""
    )
    {
        options ??= Array.Empty<BattlePredeterminedRollOption>();
        SetPredeterminedRollOptionsState(options);
        bool hasOptions = options.Count > 0;
        bool hasAvailable = options.Any(option => option?.IsAvailable == true);
        string label = !string.IsNullOrWhiteSpace(projectedTitle)
            ? projectedTitle.Trim()
            : BattleHudGearSetProjector.ResolvePredeterminedRollDisplayName(options);
        _predeterminedRollLabel = label;

        UpdatePredeterminedRollDialogChrome(label, projectedSubtitle);

        if (_predeterminedRollButton == null)
            return;
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        _predeterminedRollButton.Visible = hasOptions;
        _predeterminedRollButton.Disabled = !hasAvailable
            || proxy?.IsBattlePresentationBusy == true
            || _host.IsBusy();
        _predeterminedRollButton.Text = !string.IsNullOrEmpty(projectedButtonLabel)
            ? projectedButtonLabel
            : hasAvailable
                ? $"{label} · 0 AP"
                : $"{label} · 暂不可用";
        _predeterminedRollButton.TooltipText = !string.IsNullOrEmpty(projectedSummaryTooltip)
            ? projectedSummaryTooltip
            : BattleHudGearSetProjector.BuildPredeterminedRollSummary(options, label);
        _host.SyncTacticalActionStripVisibility?.Invoke();
    }

    internal void ShowPredeterminedRollDialogForTest(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState state,
        Func<BattleCommand, BattlePreview> preview
    )
    {
        PopulatePredeterminedRollDialog(options, state, preview);
        _predeterminedRollPopup?.PopupCentered(PredeterminedRollPopupSize);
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
            if (GetPredeterminedRollOptionAtState(optionIndex)?.OptionId == optionId)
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
        int targetItemIndex = FindPredeterminedRollTargetIndexState(targetUnitId);
        if (targetItemIndex >= 0)
            _predeterminedRollTargetPicker.Select(targetItemIndex);
        RefreshPredeterminedRollPreview();
        return BuildPredeterminedRollCommandState(
            SelectedPredeterminedRollOptionIndex(),
            SelectedPredeterminedRollKind(),
            _predeterminedRollTargetPicker?.Selected ?? -1,
            _host.GetRuntimeProxy()?.GetBattleState()
        );
    }

    public void Dispose()
    {
        if (_searchButton != null && GodotObject.IsInstanceValid(_searchButton))
            _searchButton.Pressed -= OnSearchPressed;

        if (_bonusStepButton != null && GodotObject.IsInstanceValid(_bonusStepButton))
            _bonusStepButton.AboutToPopup -= RebuildBonusStepMenu;
        if (_bonusStepPopup != null && GodotObject.IsInstanceValid(_bonusStepPopup))
            _bonusStepPopup.IdPressed -= OnBonusStepPopupIdPressed;
        if (_skipBonusStepButton != null && GodotObject.IsInstanceValid(_skipBonusStepButton))
            _skipBonusStepButton.Pressed -= SubmitSkipBonusStep;
        _bonusStepMenuDestinations.Clear();
        _bonusStepDock = BattleHudBonusStepSnapshot.Empty;

        if (_preparedMovementButton != null && GodotObject.IsInstanceValid(_preparedMovementButton))
            _preparedMovementButton.Pressed -= OnPreparedMovementPressed;
        _preparedMovementDock = BattlePreparedMovementView.Empty;
        _fallbackChoosingPreparedMovement = false;
        _fallbackPreparedMovementActorId = "";

        if (_predeterminedRollButton != null && GodotObject.IsInstanceValid(_predeterminedRollButton))
            _predeterminedRollButton.Pressed -= OpenPredeterminedRollPopup;
        if (_predeterminedRollPopup != null && GodotObject.IsInstanceValid(_predeterminedRollPopup))
            _predeterminedRollPopup.PopupHide -= ClearPredeterminedRollDialogOverridesState;
        if (_predeterminedRollOptionPicker != null && GodotObject.IsInstanceValid(_predeterminedRollOptionPicker))
            _predeterminedRollOptionPicker.ItemSelected -= OnPredeterminedRollOptionSelected;
        if (_predeterminedRollKindPicker != null && GodotObject.IsInstanceValid(_predeterminedRollKindPicker))
            _predeterminedRollKindPicker.ItemSelected -= OnPredeterminedRollKindSelected;
        if (_predeterminedRollTargetPicker != null && GodotObject.IsInstanceValid(_predeterminedRollTargetPicker))
            _predeterminedRollTargetPicker.ItemSelected -= OnPredeterminedRollTargetSelected;
        if (_predeterminedRollCancelButton != null && GodotObject.IsInstanceValid(_predeterminedRollCancelButton))
            _predeterminedRollCancelButton.Pressed -= OnPredeterminedRollCancelPressed;
        if (_predeterminedRollConfirmButton != null && GodotObject.IsInstanceValid(_predeterminedRollConfirmButton))
            _predeterminedRollConfirmButton.Pressed -= SubmitPredeterminedRoll;

        _localPredeterminedRollFallback?.ClearAll();
        _localPredeterminedRollFallback = null;

        _searchButton = null;
        _bonusStepButton = null;
        _bonusStepPopup = null;
        _skipBonusStepButton = null;
        _preparedMovementButton = null;
        _predeterminedRollButton = null;
        _predeterminedRollPopup = null;
        _predeterminedRollTitleLabel = null;
        _predeterminedRollSubtitleLabel = null;
        _predeterminedRollOptionPicker = null;
        _predeterminedRollKindPicker = null;
        _predeterminedRollTargetPicker = null;
        _predeterminedRollPreviewLabel = null;
        _predeterminedRollCancelButton = null;
        _predeterminedRollConfirmButton = null;
    }

    private void CreateBonusStepControls(Container parent)
    {
        _bonusStepButton = new MenuButton
        {
            Name = "BonusStepButton",
            Text = "追加位移 · 0 AP",
            Visible = false,
            FocusMode = Control.FocusModeEnum.None,
        };
        _host.ApplyTacticalButtonSkin(_bonusStepButton);
        _skipBonusStepButton = _host.CreateDockButton("SkipBonusStepButton", "跳过位移");
        _skipBonusStepButton.Visible = false;
        _host.ApplyTacticalButtonSkin(_skipBonusStepButton);
        _bonusStepButton.AboutToPopup += RebuildBonusStepMenu;
        _bonusStepPopup = _bonusStepButton.GetPopup();
        _bonusStepPopup.IdPressed += OnBonusStepPopupIdPressed;
        _skipBonusStepButton.Pressed += SubmitSkipBonusStep;
        parent.AddChild(_bonusStepButton);
        parent.AddChild(_skipBonusStepButton);
    }

    private void CreatePreparedMovementControls(Container parent)
    {
        _preparedMovementButton = _host.CreateDockButton("PreparedMovementButton", "预备移动 · 0 AP");
        _preparedMovementButton.Visible = false;
        _host.ApplyTacticalButtonSkin(_preparedMovementButton);
        _preparedMovementButton.Pressed += OnPreparedMovementPressed;
        parent.AddChild(_preparedMovementButton);
    }

    private void CreatePredeterminedRollControls(Container parent, Control popupParent)
    {
        _predeterminedRollButton = _host.CreateDockButton(
            "PredeterminedRollButton",
            "预置检定 · 0 AP"
        );
        _predeterminedRollButton.TooltipText =
            "为目标的下一次攻击或豁免准备固定自然骰；每次自身正常行动限一次。";
        _predeterminedRollButton.Visible = false;
        _host.ApplyTacticalButtonSkin(_predeterminedRollButton);
        _predeterminedRollButton.Pressed += OpenPredeterminedRollPopup;
        parent.AddChild(_predeterminedRollButton);

        _predeterminedRollPopup = new PopupPanel
        {
            Name = "PredeterminedRollPopup",
            Title = "准备预置检定",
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
            _host.BuildPanelStyle(
                popupBackground,
                BattleUiTheme.PANEL_EDGE(),
                BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                BattleUiTheme.PANEL_BORDER(),
                BattleUiTheme.PANEL_SHADOW()
            )
        );
        _predeterminedRollPopup.PopupHide += ClearPredeterminedRollDialogOverridesState;
        popupParent.AddChild(_predeterminedRollPopup);

        var margin = new MarginContainer { Name = "PredeterminedRollMargin" };
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 16);
        _predeterminedRollPopup.AddChild(margin);

        var layout = new VBoxContainer { Name = "PredeterminedRollLayout" };
        layout.AddThemeConstantOverride("separation", 10);
        margin.AddChild(layout);

        _predeterminedRollTitleLabel = PredeterminedRollLabel("PredeterminedRollTitle", 22);
        _predeterminedRollTitleLabel.Text = "预置检定";
        _predeterminedRollTitleLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_ACCENT());
        layout.AddChild(_predeterminedRollTitleLabel);

        _predeterminedRollSubtitleLabel = PredeterminedRollLabel("PredeterminedRollSubtitle", 15);
        _predeterminedRollSubtitleLabel.Text = "选择独立检定槽、检定类别和目标 · 0 AP / 0 MP";
        _predeterminedRollSubtitleLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_SECONDARY());
        layout.AddChild(_predeterminedRollSubtitleLabel);

        _predeterminedRollOptionPicker = new OptionButton
        {
            Name = "PredeterminedRollOptionPicker",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _predeterminedRollOptionPicker.ItemSelected += OnPredeterminedRollOptionSelected;
        layout.AddChild(_predeterminedRollOptionPicker);

        var selectionRow = new HBoxContainer { Name = "PredeterminedRollSelectionRow" };
        selectionRow.AddThemeConstantOverride("separation", 10);
        layout.AddChild(selectionRow);

        _predeterminedRollKindPicker = new OptionButton
        {
            Name = "PredeterminedRollKindPicker",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _predeterminedRollKindPicker.AddItem("攻击检定", (int)PredeterminedCheckKind.Attack);
        _predeterminedRollKindPicker.AddItem("豁免", (int)PredeterminedCheckKind.SavingThrow);
        _predeterminedRollKindPicker.ItemSelected += OnPredeterminedRollKindSelected;
        selectionRow.AddChild(_predeterminedRollKindPicker);

        _predeterminedRollTargetPicker = new OptionButton
        {
            Name = "PredeterminedRollTargetPicker",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _predeterminedRollTargetPicker.ItemSelected += OnPredeterminedRollTargetSelected;
        selectionRow.AddChild(_predeterminedRollTargetPicker);

        _predeterminedRollPreviewLabel = PredeterminedRollLabel("PredeterminedRollPreviewLabel", 16);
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

        _predeterminedRollCancelButton = new Button
        {
            Name = "PredeterminedRollCancelButton",
            Text = "取消",
            FocusMode = Control.FocusModeEnum.None,
        };
        _predeterminedRollCancelButton.Pressed += OnPredeterminedRollCancelPressed;
        actionRow.AddChild(_predeterminedRollCancelButton);

        _predeterminedRollConfirmButton = new Button
        {
            Name = "PredeterminedRollConfirmButton",
            Text = "免费准备",
            FocusMode = Control.FocusModeEnum.None,
            Disabled = true,
        };
        _predeterminedRollConfirmButton.Pressed += SubmitPredeterminedRoll;
        actionRow.AddChild(_predeterminedRollConfirmButton);
    }

    private void OnSearchPressed()
    {
        RefreshSearchButton();
        if (_searchButton?.Disabled != false)
            return;
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        BattleState state = proxy?.GetBattleState();
        if (state == null)
            return;
        RuntimeCommandResult result = proxy.IssueBattleCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Search,
            unit_id = state.active_unit_id,
        });
        Label hintLabel = _host.GetHintLabel();
        if (!result.Ok && hintLabel != null)
            hintLabel.Text = result.Message ?? "无法搜索。";
        RefreshSearchButton();
    }

    private void RebuildBonusStepMenu()
    {
        if (_bonusStepPopup == null)
            return;
        _bonusStepPopup.Clear();
        _bonusStepMenuDestinations.Clear();
        int id = 0;
        foreach (BattleHudBonusStepChoice choice in _bonusStepDock.Choices)
        {
            _bonusStepPopup.AddItem(choice.Label, id);
            _bonusStepPopup.SetItemDisabled(id, !choice.Allowed);
            _bonusStepMenuDestinations[id++] = choice.Destination;
        }
    }

    private void OnBonusStepPopupIdPressed(long id)
    {
        if (_bonusStepMenuDestinations.TryGetValue(id, out Vector2I destination))
            SubmitBonusStepDestination(destination);
    }

    private void SubmitBonusStepDestination(Vector2I destination)
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (_host.IsPresentationBusy() || proxy == null)
            return;
        proxy.CommandBattleBonusStepTo(destination);
        RefreshBonusStepControls();
    }

    private void SubmitSkipBonusStep()
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (_host.IsPresentationBusy() || proxy == null)
            return;
        proxy.CommandBattleSkipBonusStep();
        RefreshBonusStepControls();
    }

    private void OnPreparedMovementPressed()
    {
        TogglePreparedMovementSelectionState(
            _preparedMovementDock.ActorId,
            _preparedMovementDock.Enabled,
            _host.IsBusy()
        );
        _host.EmitClearSkillPressed?.Invoke();
        RefreshPreparedMovementControls();
        ApplyPreparedMovementSelection();
    }

    internal void SyncPreparedMovementDockSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (proxy != null)
        {
            proxy.SyncPreparedMovementDock(actorId, dockEnabled, presentationBusy);
            return;
        }
        if (_fallbackPreparedMovementActorId != actorId)
            _fallbackChoosingPreparedMovement = false;
        _fallbackPreparedMovementActorId = actorId;
        if (!dockEnabled || presentationBusy)
            _fallbackChoosingPreparedMovement = false;
    }

    private bool TogglePreparedMovementSelectionState(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (proxy != null)
            return proxy.TogglePreparedMovementSelection(actorId, dockEnabled, presentationBusy);
        _fallbackChoosingPreparedMovement =
            !_fallbackChoosingPreparedMovement && dockEnabled && !presentationBusy;
        _fallbackPreparedMovementActorId = actorId;
        return _fallbackChoosingPreparedMovement;
    }

    private bool CancelPreparedMovementSelectionState()
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (proxy != null)
            return proxy.CancelPreparedMovementSelection();
        if (!_fallbackChoosingPreparedMovement)
            return false;
        _fallbackChoosingPreparedMovement = false;
        return true;
    }

    private BattlePreparedMovementHoverPreview PreviewPreparedMovementHover(
        StringName actorId,
        Vector2I coord,
        int distance
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.PreviewPreparedMovementHover(actorId, coord, distance, proxy.PreviewBattleCommand)
            : null;
    }

    private PredeterminedRollLocalDialogState GetLocalPredeterminedRollFallback() =>
        _localPredeterminedRollFallback ??= new PredeterminedRollLocalDialogState();

    private void SetPredeterminedRollOptionsState(IReadOnlyList<BattlePredeterminedRollOption> options)
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (proxy != null)
            proxy.SetPredeterminedRollOptions(options);
        else
            GetLocalPredeterminedRollFallback().SetOptions(options);
    }

    private IReadOnlyList<BattlePredeterminedRollOption> GetCachedPredeterminedRollOptionsState()
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.GetCachedPredeterminedRollOptions()
            : GetLocalPredeterminedRollFallback().GetCachedOptions();
    }

    private void SetPredeterminedRollDialogOverridesState(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState stateOverride,
        Func<BattleCommand, BattlePreview> previewOverride = null
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        if (proxy != null)
            proxy.SetPredeterminedRollDialogOverrides(options, stateOverride, previewOverride);
        else
            GetLocalPredeterminedRollFallback().SetDialogOverrides(options, stateOverride, previewOverride);
    }

    private void ClearPredeterminedRollDialogOverridesState()
    {
        _host.GetRuntimeProxy()?.ClearPredeterminedRollDialogOverrides();
        _localPredeterminedRollFallback?.ClearDialogOverrides();
    }

    private IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildPredeterminedRollOptionItemsState(
        out int firstAvailableItemIndex
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.BuildPredeterminedRollOptionItems(out firstAvailableItemIndex)
            : GetLocalPredeterminedRollFallback().BuildOptionItems(out firstAvailableItemIndex);
    }

    private IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildPredeterminedRollTargetItemsState(
        int optionIndex,
        PredeterminedCheckKind kind,
        StringName previousTarget,
        BattleState fallbackState,
        out int selectedIndex
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.BuildPredeterminedRollTargetItems(
                optionIndex, kind, previousTarget, fallbackState, out selectedIndex)
            : GetLocalPredeterminedRollFallback().BuildTargetItems(
                optionIndex, kind, previousTarget, fallbackState, out selectedIndex);
    }

    private BattlePredeterminedRollOption GetPredeterminedRollOptionAtState(int optionIndex)
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.GetPredeterminedRollOptionAt(optionIndex)
            : GetLocalPredeterminedRollFallback().GetOptionAt(optionIndex);
    }

    private StringName GetPredeterminedRollTargetIdAtState(int targetItemIndex)
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.GetPredeterminedRollTargetIdAt(targetItemIndex)
            : GetLocalPredeterminedRollFallback().GetTargetIdAt(targetItemIndex);
    }

    private int FindPredeterminedRollTargetIndexState(StringName targetUnitId)
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.FindPredeterminedRollTargetIndex(targetUnitId)
            : GetLocalPredeterminedRollFallback().FindTargetIndex(targetUnitId);
    }

    private BattleCommand BuildPredeterminedRollCommandState(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.BuildPredeterminedRollCommand(optionIndex, checkKind, targetItemIndex, fallbackState)
            : GetLocalPredeterminedRollFallback().BuildCommand(
                optionIndex, checkKind, targetItemIndex, fallbackState);
    }

    private BattlePreview PreviewPredeterminedRollState(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null
    )
    {
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        return proxy != null
            ? proxy.PreviewPredeterminedRoll(
                optionIndex, checkKind, targetItemIndex, fallbackState, proxy.PreviewBattleCommand)
            : GetLocalPredeterminedRollFallback().Preview(
                optionIndex, checkKind, targetItemIndex, fallbackState);
    }

    private void UpdatePredeterminedRollDialogChrome(string label, string subtitle = "")
    {
        if (_predeterminedRollPopup != null)
            _predeterminedRollPopup.Title = $"准备{label}";
        if (_predeterminedRollTitleLabel != null)
            _predeterminedRollTitleLabel.Text = label;
        if (_predeterminedRollSubtitleLabel != null)
        {
            _predeterminedRollSubtitleLabel.Text = !string.IsNullOrEmpty(subtitle)
                ? subtitle
                : $"选择独立{label}槽、检定类别和目标 · 0 AP / 0 MP";
        }
    }

    private void OpenPredeterminedRollPopup()
    {
        RefreshPredeterminedRollButtonFromProxy();
        if (_predeterminedRollButton?.Disabled != false)
            return;
        PopulatePredeterminedRollDialog(
            GetCachedPredeterminedRollOptionsState(),
            _host.GetRuntimeProxy()?.GetBattleState()
        );
        _predeterminedRollPopup?.PopupCentered(PredeterminedRollPopupSize);
    }

    private void PopulatePredeterminedRollDialog(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState state,
        Func<BattleCommand, BattlePreview> previewOverride = null
    )
    {
        string label = BattleHudGearSetProjector.ResolvePredeterminedRollDisplayName(options);
        _predeterminedRollLabel = label;
        UpdatePredeterminedRollDialogChrome(label);
        SetPredeterminedRollDialogOverridesState(options, state, previewOverride);
        _predeterminedRollOptionPicker.Clear();
        IReadOnlyList<BattlePredeterminedRollOptionItemView> items =
            BuildPredeterminedRollOptionItemsState(out int firstAvailable);
        foreach (BattlePredeterminedRollOptionItemView item in items)
        {
            _predeterminedRollOptionPicker.AddItem(item.Label, item.OptionIndex);
            int itemIndex = _predeterminedRollOptionPicker.ItemCount - 1;
            _predeterminedRollOptionPicker.SetItemDisabled(itemIndex, item.Disabled);
            _predeterminedRollOptionPicker.SetItemTooltip(itemIndex, item.Tooltip);
        }
        if (firstAvailable >= 0)
            _predeterminedRollOptionPicker.Select(firstAvailable);
        RefreshPredeterminedRollTargets();
        RefreshPredeterminedRollPreview();
    }

    private void OnPredeterminedRollOptionSelected(long _)
    {
        RefreshPredeterminedRollTargets();
        RefreshPredeterminedRollPreview();
    }

    private void OnPredeterminedRollKindSelected(long _)
    {
        RefreshPredeterminedRollTargets();
        RefreshPredeterminedRollPreview();
    }

    private void OnPredeterminedRollTargetSelected(long _) => RefreshPredeterminedRollPreview();

    private void OnPredeterminedRollCancelPressed() => _predeterminedRollPopup?.Hide();

    private void RefreshPredeterminedRollTargets()
    {
        StringName previousTarget = SelectedPredeterminedRollTargetId();
        _predeterminedRollTargetPicker.Clear();
        IReadOnlyList<BattlePredeterminedRollTargetItemView> targets =
            BuildPredeterminedRollTargetItemsState(
                SelectedPredeterminedRollOptionIndex(),
                SelectedPredeterminedRollKind(),
                previousTarget,
                _host.GetRuntimeProxy()?.GetBattleState(),
                out int selectedIndex
            );
        foreach (BattlePredeterminedRollTargetItemView target in targets)
        {
            _predeterminedRollTargetPicker.AddItem(target.Label);
            int itemIndex = _predeterminedRollTargetPicker.ItemCount - 1;
            _predeterminedRollTargetPicker.SetItemDisabled(itemIndex, target.Disabled);
        }
        if (selectedIndex >= 0)
            _predeterminedRollTargetPicker.Select(selectedIndex);
    }

    private void RefreshPredeterminedRollPreview()
    {
        int optionIndex = SelectedPredeterminedRollOptionIndex();
        PredeterminedCheckKind kind = SelectedPredeterminedRollKind();
        int targetItemIndex = _predeterminedRollTargetPicker?.Selected ?? -1;
        BattleState state = _host.GetRuntimeProxy()?.GetBattleState();
        BattlePredeterminedRollOption option = GetPredeterminedRollOptionAtState(optionIndex);
        BattleCommand command = BuildPredeterminedRollCommandState(
            optionIndex, kind, targetItemIndex, state
        );
        BattlePreview preview = PreviewPredeterminedRollState(
            optionIndex, kind, targetItemIndex, state
        );
        bool busy = _host.GetRuntimeProxy()?.IsBattlePresentationBusy == true || _host.IsBusy();
        bool allowed = !busy && preview?.allowed == true;
        _predeterminedRollConfirmButton.Disabled = !allowed;
        if (busy)
        {
            _predeterminedRollPreviewLabel.Text = "战斗表现尚未完成，请稍候。";
            return;
        }
        if (command == null || option == null)
        {
            _predeterminedRollPreviewLabel.Text = $"请选择可用{_predeterminedRollLabel}槽和目标。";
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
        BattlePredeterminedRollOption option = SelectedPredeterminedRollOption();
        StringName targetId = SelectedPredeterminedRollTargetId();
        WorldMapRuntimeProxy proxy = _host.GetRuntimeProxy();
        RuntimeCommandResult result = option == null || targetId == ""
            ? RuntimeCommandResult.Failure(
                $"请选择可用{_predeterminedRollLabel}槽和目标。",
                RuntimeCommandCode.InvalidArgument
            )
            : proxy?.CommandBattlePrepareRoll(
                option.OptionId,
                SelectedPredeterminedRollKind(),
                targetId
            ) ?? RuntimeCommandResult.Failure(
                "运行时尚未初始化。",
                RuntimeCommandCode.RuntimeUnavailable
            );
        if (!result.Ok)
        {
            _predeterminedRollPreviewLabel.Text = result.Message ?? $"{_predeterminedRollLabel}准备失败。";
            return;
        }
        _predeterminedRollPopup?.Hide();
        RefreshPredeterminedRollButtonFromProxy();
        _host.RefreshCurrentHover?.Invoke(proxy?.GetBattleState());
    }

    private int SelectedPredeterminedRollOptionIndex()
    {
        int selected = _predeterminedRollOptionPicker?.Selected ?? -1;
        return selected >= 0 && selected < _predeterminedRollOptionPicker.ItemCount
            ? _predeterminedRollOptionPicker.GetItemId(selected)
            : -1;
    }

    private BattlePredeterminedRollOption SelectedPredeterminedRollOption() =>
        GetPredeterminedRollOptionAtState(SelectedPredeterminedRollOptionIndex());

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

    private StringName SelectedPredeterminedRollTargetId() =>
        GetPredeterminedRollTargetIdAtState(_predeterminedRollTargetPicker?.Selected ?? -1);

    private static string FirstPreviewLine(BattlePreview preview) =>
        preview?.LogLinesTyped?.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))
        ?? "";

    private static Label PredeterminedRollLabel(string name, int fontSize)
    {
        var label = new Label
        {
            Name = name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }
}
