using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Plain C# IDisposable presenter owning all 6 cast-modifier control groups inside
/// BattleMapPanel (spell option, prepared spell, melee discharge/burst &amp; status,
/// ranged augment, hunt capture, insight target) plus CastModifierStrip visibility.
/// </summary>
internal sealed class BattleCastModifierStripPresenter : IDisposable
{
    internal sealed class HostCallbacks
    {
        internal Action<bool> OnSpellOptionToggled { get; init; }
        internal Action<bool> OnPreparedSpellOptionToggled { get; init; }
        internal Action<bool> OnDischargeToggled { get; init; }
        internal Action<int> OnMeleeBurstSegmentsSelected { get; init; }
        internal Action<BattleEquipmentRangedAugmentMode> OnRangedAugmentModeSelected { get; init; }
        internal Action OnRangedScatterConfirmed { get; init; }
        internal Action<int> OnHuntCaptureModeSelected { get; init; }
        internal Action<StringName> OnInsightTargetSelected { get; init; }
        internal Action OnSkillHeaderVisibilityChanged { get; init; }
        internal Action OnHudLayoutNeeded { get; init; }
    }

    private readonly HostCallbacks _callbacks;

    private HFlowContainer _castModifierStrip;
    private Control _spellOptionsContainer;
    private CheckButton _spellOptionToggle;
    private CheckButton _preparedSpellOptionToggle;

    private VBoxContainer _meleeOptionRow;
    private Label _meleeStatusLabel;
    private CheckButton _dischargeToggle;
    private Label _meleeBurstLabel;
    private OptionButton _meleeBurstSelector;

    private VBoxContainer _rangedAugmentRow;
    private Label _rangedAugmentSummary;
    private Button _rangedAugmentOffButton;
    private Button _rangedAugmentFocusButton;
    private Button _rangedAugmentScatterButton;
    private Button _rangedAugmentConfirmButton;

    private VBoxContainer _huntCaptureRow;
    private Label _huntCaptureSummary;
    private OptionButton _huntCaptureSelector;

    private OptionButton _insightTargetSelector;

    private bool _applyingMeleeSelection;
    private bool _applyingHuntCapture;
    private bool _rangedAugmentIsBurst;
    private IReadOnlyList<BattleEquipmentInsightTargetOption> _insightTargets =
        Array.Empty<BattleEquipmentInsightTargetOption>();

    internal bool ShowSpellOption { get; private set; }
    internal bool ShowPreparedSpellOption { get; private set; }
    internal bool ShowRangedAugment { get; private set; }

    internal BattleCastModifierStripPresenter(HostCallbacks callbacks)
    {
        _callbacks = callbacks ?? new HostCallbacks();
    }

    internal void Bind(
        Control root,
        Control spellOptionsContainer,
        Action<Button> applyTacticalButtonSkin
    )
    {
        _spellOptionsContainer = spellOptionsContainer;
        _castModifierStrip = root.GetNodeOrNull<HFlowContainer>("%CastModifierStrip");

        _spellOptionToggle = root.GetNode<CheckButton>("%EquipmentSpellOptionToggle");
        _spellOptionToggle.Visible = false;
        if (_spellOptionsContainer != null)
            _spellOptionsContainer.Visible = false;
        _spellOptionToggle.Toggled += OnSpellToggleChanged;

        _preparedSpellOptionToggle = root.GetNode<CheckButton>("%PreparedSpellOptionToggle");
        _preparedSpellOptionToggle.Toggled += OnPreparedSpellToggleChanged;

        _insightTargetSelector = root.GetNode<OptionButton>("%EquipmentInsightTarget");
        _insightTargetSelector.ItemSelected += OnInsightItemSelected;

        _huntCaptureRow = root.GetNode<VBoxContainer>("%HuntCaptureRow");
        _huntCaptureSummary = root.GetNode<Label>("%HuntCaptureSummary");
        _huntCaptureSelector = root.GetNode<OptionButton>("%HuntCaptureSelector");
        _huntCaptureSelector.ItemSelected += OnHuntCaptureItemSelected;

        _meleeOptionRow = root.GetNode<VBoxContainer>("%EquipmentMeleeOptionRow");
        _meleeStatusLabel = root.GetNode<Label>("%EquipmentMeleeStatusLabel");
        _dischargeToggle = root.GetNode<CheckButton>("%EquipmentDischargeToggle");
        _meleeBurstLabel = root.GetNode<Label>("%EquipmentMeleeBurstLabel");
        _meleeBurstLabel.Text = "追加段数";
        _meleeBurstSelector = root.GetNode<OptionButton>("%EquipmentMeleeBurstSelector");
        _dischargeToggle.Toggled += OnDischargeToggleChanged;
        _meleeBurstSelector.Clear();
        _meleeBurstSelector.AddItem("不发动", 0);
        _meleeBurstSelector.ItemSelected += OnMeleeBurstItemSelected;

        _rangedAugmentRow = root.GetNode<VBoxContainer>("%EquipmentRangedAugmentRow");
        _rangedAugmentSummary = root.GetNode<Label>("%EquipmentRangedAugmentSummary");
        _rangedAugmentOffButton = root.GetNode<Button>("%EquipmentRangedAugmentOffButton");
        _rangedAugmentFocusButton = root.GetNode<Button>("%EquipmentRangedAugmentFocusButton");
        _rangedAugmentScatterButton = root.GetNode<Button>("%EquipmentRangedAugmentScatterButton");
        _rangedAugmentConfirmButton = root.GetNode<Button>("%EquipmentRangedAugmentConfirmButton");
        _rangedAugmentOffButton.Pressed += OnRangedOffPressed;
        _rangedAugmentFocusButton.Pressed += OnRangedFocusPressed;
        _rangedAugmentScatterButton.Pressed += OnRangedScatterPressed;
        _rangedAugmentConfirmButton.Pressed += OnRangedConfirmPressed;
        if (applyTacticalButtonSkin != null)
        {
            foreach (
                Button augmentButton in new[]
                {
                    _rangedAugmentOffButton,
                    _rangedAugmentFocusButton,
                    _rangedAugmentScatterButton,
                    _rangedAugmentConfirmButton,
                }
            )
            {
                Vector2 preservedMinSize = augmentButton.CustomMinimumSize;
                applyTacticalButtonSkin(augmentButton);
                augmentButton.CustomMinimumSize = new Vector2(
                    Mathf.Max(preservedMinSize.X, augmentButton.CustomMinimumSize.X),
                    Mathf.Max(preservedMinSize.Y, augmentButton.CustomMinimumSize.Y)
                );
            }
        }

        BindStripVisibility();
    }

    internal void ResetPlaceholderState()
    {
        ShowSpellOption = false;
        ShowPreparedSpellOption = false;
        ShowRangedAugment = false;
        if (_rangedAugmentRow != null)
            _rangedAugmentRow.Visible = false;
        ApplySpellOption(BattleEquipmentSpellOptionSnapshot.None);
        ApplyMeleeSelection(
            BattleEquipmentMeleeSelectionSnapshot.Empty,
            BattleHudEquipmentMeleeStatusSnapshot.Hidden
        );
        ApplyHuntCaptureSelection(BattleHuntCaptureSelectionSnapshot.Empty);
        ApplyInsightSelection(BattleEquipmentInsightSelection.Empty);
    }

    internal void ApplyAll(
        BattleHudGearSetCastModifiersSnapshot modifiers,
        BattleHudEquipmentMeleeStatusSnapshot meleeStatus
    )
    {
        modifiers ??= BattleHudGearSetCastModifiersSnapshot.Empty;
        ApplyInsightSelection(modifiers.Insight);
        ApplyHuntCaptureSelection(modifiers.HuntCapture);
        ApplySpellOption(modifiers.SpellOption);
        ApplyMeleeSelection(modifiers.MeleeSelection, meleeStatus);
        ApplyRangedAugmentSelection(modifiers.RangedAugment);
    }

    internal void ApplySpellOption(BattleEquipmentSpellOptionSnapshot option)
    {
        if (_spellOptionToggle == null)
            return;
        option ??= BattleEquipmentSpellOptionSnapshot.None;
        _spellOptionToggle.SetPressedNoSignal(option.Selected && option.Available);
        _spellOptionToggle.Text = option.IsValid ? option.Label : "";
        _spellOptionToggle.TooltipText = option.TooltipText;
        ShowSpellOption = option.IsValid && option.Available;
        _spellOptionToggle.Visible = ShowSpellOption;
        _spellOptionToggle.Disabled = !option.Available;
        ApplyPreparedSpellOption(option.Prepared);
        _callbacks.OnSkillHeaderVisibilityChanged?.Invoke();
        _callbacks.OnHudLayoutNeeded?.Invoke();
    }

    internal void ApplyPreparedSpellOption(BattlePreparedSpellOptionSnapshot option)
    {
        if (_preparedSpellOptionToggle == null)
            return;
        option ??= BattlePreparedSpellOptionSnapshot.None;
        _preparedSpellOptionToggle.SetPressedNoSignal(option.Selected && option.Available);
        _preparedSpellOptionToggle.Text = option.IsValid ? option.Label : "法术减耗";
        _preparedSpellOptionToggle.TooltipText = option.TooltipText;
        // An exhausted allowance stays visible to explain why this battle's option is disabled.
        ShowPreparedSpellOption = option.IsValid;
        _preparedSpellOptionToggle.Visible = ShowPreparedSpellOption;
        _preparedSpellOptionToggle.Disabled = !option.Available;
    }

    internal void ApplyMeleeSelection(
        BattleEquipmentMeleeSelectionSnapshot selection,
        BattleHudEquipmentMeleeStatusSnapshot status
    )
    {
        if (_meleeOptionRow == null)
            return;
        selection ??= BattleEquipmentMeleeSelectionSnapshot.Empty;
        status ??= BattleHudEquipmentMeleeStatusSnapshot.Hidden;
        _meleeOptionRow.Visible = selection.IsVisible || status.Visible;
        if (!_meleeOptionRow.Visible)
            return;

        string fallbackChargeStatus = !string.IsNullOrEmpty(selection.ChargeStatusText)
            ? selection.ChargeStatusText
            : $"充能 {selection.AvailableCharges} 可用 · {selection.PendingCharges} 待成熟";
        _meleeStatusLabel.Text = status.Visible ? status.SummaryText : fallbackChargeStatus;

        string chargeTooltip = !string.IsNullOrEmpty(selection.ChargeTooltipText)
            ? selection.ChargeTooltipText
            : $"当前可释放 {Math.Max(selection.AvailableCharges, status.AvailableCharges)} 次；"
                + $"{Math.Max(selection.PendingCharges, status.PendingCharges)} 层将在下一次自身行动开始时成熟。"
                + (status.PreparedMoveBonus > 0
                    ? $" 装备移动加成 +{status.PreparedMoveBonus} 将在下一次自身行动开始时生效。"
                    : "")
                + (status.ActiveMoveBonus > 0
                    ? $" 当前装备移动加成 +{status.ActiveMoveBonus} 已生效。"
                    : "");
        bool hasChargeDetails =
            selection.HasDischarge || status.AvailableCharges > 0 || status.PendingCharges > 0;
        _meleeStatusLabel.TooltipText =
            status.Visible && !string.IsNullOrEmpty(status.SummaryText)
                ? status.SummaryText + (hasChargeDetails ? "\n" + chargeTooltip : "")
                : chargeTooltip;

        _dischargeToggle.Visible = selection.HasDischarge;
        _dischargeToggle.SetPressedNoSignal(selection.DischargeSelected);
        _dischargeToggle.Disabled = selection.AvailableCharges <= 0;
        _dischargeToggle.Text = !string.IsNullOrEmpty(selection.DischargeButtonText)
            ? selection.DischargeButtonText
            : selection.DischargeSelected
                ? "[已选] 本次攻击充能释放"
                : "本次攻击充能释放";
        _dischargeToggle.TooltipText = !string.IsNullOrEmpty(selection.DischargeTooltipText)
            ? selection.DischargeTooltipText
            : selection.AvailableCharges > 0
                ? $"仅当首个实际主段造成 HP 伤害且目标在结算后仍存活时消耗 1 次充能。当前 {selection.AvailableCharges}，待成熟 {selection.PendingCharges}。"
                : $"当前没有已成熟充能；待成熟 {selection.PendingCharges}。";

        _meleeBurstLabel.Visible = selection.HasBurst;
        _meleeBurstSelector.Visible = selection.HasBurst;
        if (selection.HasBurst)
        {
            string burstLabel = !string.IsNullOrEmpty(selection.BurstLabel)
                ? selection.BurstLabel
                : "追加段数";
            _meleeBurstLabel.Text = burstLabel;

            int remaining = Math.Max(selection.BurstRemaining, 0);
            int limit = selection.MaxBurstSegments > 0
                ? Math.Min(selection.MaxBurstSegments, remaining)
                : remaining;
            int optionCount = Math.Max(selection.MaxBurstSegments, limit);

            _applyingMeleeSelection = true;
            RebuildMeleeBurstOptions(optionCount, limit);
            _meleeBurstSelector.Disabled = limit <= 0;
            _meleeBurstSelector.TooltipText = !string.IsNullOrEmpty(selection.BurstTooltipText)
                ? selection.BurstTooltipText
                : $"选择本次近战武器攻击追加的{burstLabel}；剩余 {selection.BurstRemaining} 段。";
            int clampedSelection = Math.Clamp(selection.BurstSegments, 0, limit);
            int selectedItemIndex = _meleeBurstSelector.GetItemIndex(clampedSelection);
            _meleeBurstSelector.Select(selectedItemIndex >= 0 ? selectedItemIndex : 0);
            _applyingMeleeSelection = false;
        }
        _callbacks.OnHudLayoutNeeded?.Invoke();
    }

    internal void ApplyRangedAugmentSelection(
        BattleEquipmentRangedAugmentSelectionSnapshot selection
    )
    {
        if (_rangedAugmentRow == null)
            return;
        selection ??= BattleEquipmentRangedAugmentSelectionSnapshot.Empty;
        BattleEquipmentRangedAugmentOptionSnapshot option = selection.Option;
        ShowRangedAugment = selection.IsValid && option != null;
        _rangedAugmentRow.Visible = ShowRangedAugment;
        if (!ShowRangedAugment)
        {
            _callbacks.OnSkillHeaderVisibilityChanged?.Invoke();
            _callbacks.OnHudLayoutNeeded?.Invoke();
            return;
        }

        _rangedAugmentIsBurst = option.IsBurst;
        if (option.IsBurst)
        {
            string bonusDice = BattleHudGearSetProjector.FormatDice(option.BurstBonusDice);
            string fallbackDesc =
                $"额外{option.BurstWeaponDiceCopies}份主武器骰+{bonusDice}附加 · 剩余 {option.RemainingUses}/战";
            string description = !string.IsNullOrEmpty(option.SummaryText)
                ? option.SummaryText
                : fallbackDesc;
            _rangedAugmentSummary.Text = description;
            _rangedAugmentSummary.TooltipText = !string.IsNullOrEmpty(option.TooltipText)
                ? option.TooltipText
                : description
                    + (string.IsNullOrEmpty(option.UnavailableReason)
                        ? ""
                        : $"\n{option.UnavailableReason}");
            _rangedAugmentOffButton.Text = !string.IsNullOrEmpty(option.OffButtonLabel)
                ? option.OffButtonLabel
                : selection.SelectedMode == BattleEquipmentRangedAugmentMode.None
                    ? "[当前] 不发动"
                    : "不发动";
            string burstName = !string.IsNullOrEmpty(option.DisplayName)
                ? option.DisplayName
                : "远程爆发";
            _rangedAugmentFocusButton.Text = !string.IsNullOrEmpty(option.BurstButtonLabel)
                ? option.BurstButtonLabel
                : (selection.SelectedMode == BattleEquipmentRangedAugmentMode.Burst ? "[当前] " : "")
                    + burstName;
            _rangedAugmentFocusButton.Disabled = !option.Available;
            _rangedAugmentScatterButton.Visible = false;
            _rangedAugmentConfirmButton.Visible = false;
            _callbacks.OnSkillHeaderVisibilityChanged?.Invoke();
            _callbacks.OnHudLayoutNeeded?.Invoke();
            return;
        }

        _rangedAugmentScatterButton.Visible = true;
        string firstHitDice = BattleHudGearSetProjector.FormatDice(option.FirstHitBonusDice);
        string focusDice = BattleHudGearSetProjector.FormatDice(option.CurrentFocusDice);
        string scatterDice = BattleHudGearSetProjector.FormatDice(option.CurrentScatterDice);
        int bonusPercent = Math.Max(option.MainDirectDamageMultiplierPercent - 100, 0);
        int additionalTargetLimit = Math.Min(Math.Max(option.AdditionalTargetLimit, 0), 2);
        string displayName = !string.IsNullOrEmpty(option.DisplayName)
            ? option.DisplayName
            : "远程强化";
        string markLabel = !string.IsNullOrEmpty(option.MarkDisplayLabel)
            ? option.MarkDisplayLabel
            : "首击附伤";
        string damageLabel = !BattleHudFormatting.IsEmpty(option.BonusDamageTag)
            ? BattleHudFormatting.FormatDamageTag(option.BonusDamageTag)
            : "附加";

        _rangedAugmentSummary.Text = !string.IsNullOrEmpty(option.SummaryText)
            ? option.SummaryText
            : $"+{bonusPercent}% · {markLabel} {firstHitDice} · 剩余 {option.RemainingUses}/战 · {(option.Enhanced ? "强化" : "常规")}";
        _rangedAugmentSummary.TooltipText = !string.IsNullOrEmpty(option.TooltipText)
            ? option.TooltipText
            : $"{displayName}：远程直伤 +{bonusPercent}%，{markLabel} {firstHitDice}，剩余 {option.RemainingUses}/战。\n"
                + $"集火：{focusDice} {damageLabel}；散射：锚点与至多 {additionalTargetLimit} 名次目标各 {scatterDice} {damageLabel}（半径 {option.ScatterRadius} 格）。"
                + (option.Enhanced ? "当前强化档位已生效。" : "当前使用常规档位。")
                + (string.IsNullOrEmpty(option.UnavailableReason)
                    ? ""
                    : $"\n{option.UnavailableReason}");

        bool available = option.Available;
        _rangedAugmentOffButton.Text = !string.IsNullOrEmpty(option.OffButtonLabel)
            ? option.OffButtonLabel
            : selection.SelectedMode == BattleEquipmentRangedAugmentMode.None
                ? "[当前] 不发动"
                : "不发动";
        _rangedAugmentFocusButton.Text = !string.IsNullOrEmpty(option.FocusButtonLabel)
            ? option.FocusButtonLabel
            : (selection.SelectedMode == BattleEquipmentRangedAugmentMode.Focus ? "[当前] " : "")
                + $"集火 {focusDice}";
        _rangedAugmentScatterButton.Text = !string.IsNullOrEmpty(option.ScatterButtonLabel)
            ? option.ScatterButtonLabel
            : (selection.SelectedMode == BattleEquipmentRangedAugmentMode.Scatter ? "[当前] " : "")
                + $"散射 {scatterDice}/目标";
        _rangedAugmentFocusButton.Disabled = !available;
        _rangedAugmentScatterButton.Disabled = !available;
        _rangedAugmentConfirmButton.Visible =
            selection.SelectedMode == BattleEquipmentRangedAugmentMode.Scatter
            && selection.AnchorUnitId != "";
        _rangedAugmentConfirmButton.Disabled = !selection.CanConfirmScatter;
        _rangedAugmentConfirmButton.Text = !string.IsNullOrEmpty(option.ConfirmButtonLabel)
            ? option.ConfirmButtonLabel
            : $"确认散射 ({selection.AdditionalTargetUnitIds.Count}/{additionalTargetLimit})";
        _callbacks.OnSkillHeaderVisibilityChanged?.Invoke();
        _callbacks.OnHudLayoutNeeded?.Invoke();
    }

    internal void ApplyHuntCaptureSelection(BattleHuntCaptureSelectionSnapshot selection)
    {
        if (_huntCaptureRow == null)
            return;
        selection ??= BattleHuntCaptureSelectionSnapshot.Empty;
        _huntCaptureRow.Visible = selection.Visible;
        _huntCaptureSummary.Text = selection.Summary;
        _huntCaptureSummary.TooltipText = selection.Summary;
        _applyingHuntCapture = true;
        _huntCaptureSelector.Clear();
        string noneLabel = !string.IsNullOrEmpty(selection.NoneOptionLabel)
            ? selection.NoneOptionLabel
            : "不发动 · 保留当前进度";
        _huntCaptureSelector.AddItem(noneLabel, (int)EquipmentHuntCaptureMode.None);
        foreach (BattleHuntCaptureQuote quote in selection.Options)
        {
            _huntCaptureSelector.AddItem(
                BattleHuntCaptureSelectionSnapshot.Describe(quote),
                (int)quote.Mode
            );
        }
        int selected = _huntCaptureSelector.GetItemIndex((int)selection.SelectedMode);
        if (selected < 0 && selection.SelectedMode != EquipmentHuntCaptureMode.None)
        {
            string staleLabel = !string.IsNullOrEmpty(selection.StaleOptionLabel)
                ? selection.StaleOptionLabel
                : "已选报价过期 · 请重选";
            _huntCaptureSelector.AddItem(staleLabel, (int)selection.SelectedMode);
            selected = _huntCaptureSelector.ItemCount - 1;
        }
        _huntCaptureSelector.Select(Math.Max(selected, 0));
        _huntCaptureSelector.TooltipText = !string.IsNullOrEmpty(selection.TooltipText)
            ? selection.TooltipText
            : string.Join("\n", selection.Options.Select(BattleHuntCaptureSelectionSnapshot.Describe));
        _applyingHuntCapture = false;
        _callbacks.OnHudLayoutNeeded?.Invoke();
    }

    internal void ApplyInsightSelection(BattleEquipmentInsightSelection selection)
    {
        if (_insightTargetSelector == null)
            return;
        selection ??= BattleEquipmentInsightSelection.Empty;
        _insightTargets = selection.Targets ?? Array.Empty<BattleEquipmentInsightTargetOption>();
        _insightTargetSelector.Clear();
        string prefix = !string.IsNullOrEmpty(selection.LabelPrefix)
            ? selection.LabelPrefix
            : "目标洞察";
        string autoLabel = !string.IsNullOrEmpty(selection.AutoOptionLabel)
            ? selection.AutoOptionLabel
            : $"{prefix}：自动选择本次目标";
        _insightTargetSelector.AddItem(autoLabel);
        int selected = 0;
        for (int index = 0; index < _insightTargets.Count; index++)
        {
            BattleEquipmentInsightTargetOption target = _insightTargets[index];
            _insightTargetSelector.AddItem($"{prefix}：{target.Label} · 剩余 {target.RemainingTu} TU");
            if (target.UnitId == selection.SelectedTargetId)
                selected = index + 1;
        }
        _insightTargetSelector.Select(selected);
        _insightTargetSelector.Visible = _insightTargets.Count > 0;
    }

    internal void SyncSpellOptionsVisibility()
    {
        bool showAny = ShowSpellOption || ShowPreparedSpellOption;
        if (_spellOptionToggle != null)
            _spellOptionToggle.Visible = ShowSpellOption;
        if (_preparedSpellOptionToggle != null)
            _preparedSpellOptionToggle.Visible = ShowPreparedSpellOption;
        if (_spellOptionsContainer != null)
            _spellOptionsContainer.Visible = showAny;
    }

    internal bool IsStripVisible => _castModifierStrip?.Visible == true;

    internal bool SyncStripVisibilityWithoutLayout()
    {
        if (_castModifierStrip == null || !GodotObject.IsInstanceValid(_castModifierStrip))
            return false;
        bool anyVisible = false;
        foreach (Node child in _castModifierStrip.GetChildren())
        {
            if (child is Control control && control.Visible)
            {
                anyVisible = true;
                break;
            }
        }
        if (_castModifierStrip.Visible == anyVisible)
            return false;
        _castModifierStrip.Visible = anyVisible;
        return true;
    }

    public void Dispose()
    {
        UnbindStripVisibility();
        if (_spellOptionToggle != null && GodotObject.IsInstanceValid(_spellOptionToggle))
            _spellOptionToggle.Toggled -= OnSpellToggleChanged;
        if (_preparedSpellOptionToggle != null && GodotObject.IsInstanceValid(_preparedSpellOptionToggle))
            _preparedSpellOptionToggle.Toggled -= OnPreparedSpellToggleChanged;
        if (_dischargeToggle != null && GodotObject.IsInstanceValid(_dischargeToggle))
            _dischargeToggle.Toggled -= OnDischargeToggleChanged;
        if (_meleeBurstSelector != null && GodotObject.IsInstanceValid(_meleeBurstSelector))
            _meleeBurstSelector.ItemSelected -= OnMeleeBurstItemSelected;
        if (_rangedAugmentOffButton != null && GodotObject.IsInstanceValid(_rangedAugmentOffButton))
            _rangedAugmentOffButton.Pressed -= OnRangedOffPressed;
        if (_rangedAugmentFocusButton != null && GodotObject.IsInstanceValid(_rangedAugmentFocusButton))
            _rangedAugmentFocusButton.Pressed -= OnRangedFocusPressed;
        if (_rangedAugmentScatterButton != null && GodotObject.IsInstanceValid(_rangedAugmentScatterButton))
            _rangedAugmentScatterButton.Pressed -= OnRangedScatterPressed;
        if (_rangedAugmentConfirmButton != null && GodotObject.IsInstanceValid(_rangedAugmentConfirmButton))
            _rangedAugmentConfirmButton.Pressed -= OnRangedConfirmPressed;
        if (_huntCaptureSelector != null && GodotObject.IsInstanceValid(_huntCaptureSelector))
            _huntCaptureSelector.ItemSelected -= OnHuntCaptureItemSelected;
        if (_insightTargetSelector != null && GodotObject.IsInstanceValid(_insightTargetSelector))
            _insightTargetSelector.ItemSelected -= OnInsightItemSelected;

        _insightTargets = Array.Empty<BattleEquipmentInsightTargetOption>();
        _castModifierStrip = null;
        _spellOptionsContainer = null;
        _spellOptionToggle = null;
        _preparedSpellOptionToggle = null;
        _meleeOptionRow = null;
        _meleeStatusLabel = null;
        _dischargeToggle = null;
        _meleeBurstLabel = null;
        _meleeBurstSelector = null;
        _rangedAugmentRow = null;
        _rangedAugmentSummary = null;
        _rangedAugmentOffButton = null;
        _rangedAugmentFocusButton = null;
        _rangedAugmentScatterButton = null;
        _rangedAugmentConfirmButton = null;
        _huntCaptureRow = null;
        _huntCaptureSummary = null;
        _huntCaptureSelector = null;
        _insightTargetSelector = null;
    }

    private void RebuildMeleeBurstOptions(int optionCount, int enabledLimit)
    {
        _meleeBurstSelector.Clear();
        _meleeBurstSelector.AddItem("不发动", 0);
        for (int segments = 1; segments <= optionCount; segments++)
        {
            _meleeBurstSelector.AddItem($"{segments} 段", segments);
            _meleeBurstSelector.SetItemDisabled(_meleeBurstSelector.ItemCount - 1, segments > enabledLimit);
        }
    }

    private void BindStripVisibility()
    {
        if (_castModifierStrip == null)
            return;
        foreach (Node child in _castModifierStrip.GetChildren())
        {
            if (child is Control control)
                control.VisibilityChanged += OnStripChildVisibilityChanged;
        }
    }

    private void UnbindStripVisibility()
    {
        if (_castModifierStrip == null || !GodotObject.IsInstanceValid(_castModifierStrip))
            return;
        foreach (Node child in _castModifierStrip.GetChildren())
        {
            if (child is Control control && GodotObject.IsInstanceValid(control))
                control.VisibilityChanged -= OnStripChildVisibilityChanged;
        }
    }

    private void OnStripChildVisibilityChanged()
    {
        if (SyncStripVisibilityWithoutLayout())
            _callbacks.OnHudLayoutNeeded?.Invoke();
    }

    private void OnSpellToggleChanged(bool enabled) =>
        _callbacks.OnSpellOptionToggled?.Invoke(enabled);

    private void OnPreparedSpellToggleChanged(bool enabled) =>
        _callbacks.OnPreparedSpellOptionToggled?.Invoke(enabled);

    private void OnDischargeToggleChanged(bool enabled) =>
        _callbacks.OnDischargeToggled?.Invoke(enabled);

    private void OnMeleeBurstItemSelected(long index)
    {
        if (_applyingMeleeSelection || _meleeBurstSelector == null)
            return;
        _callbacks.OnMeleeBurstSegmentsSelected?.Invoke(
            _meleeBurstSelector.GetItemId((int)index)
        );
    }

    private void OnRangedOffPressed() =>
        _callbacks.OnRangedAugmentModeSelected?.Invoke(BattleEquipmentRangedAugmentMode.None);

    private void OnRangedFocusPressed() =>
        _callbacks.OnRangedAugmentModeSelected?.Invoke(
            _rangedAugmentIsBurst
                ? BattleEquipmentRangedAugmentMode.Burst
                : BattleEquipmentRangedAugmentMode.Focus
        );

    private void OnRangedScatterPressed() =>
        _callbacks.OnRangedAugmentModeSelected?.Invoke(BattleEquipmentRangedAugmentMode.Scatter);

    private void OnRangedConfirmPressed() =>
        _callbacks.OnRangedScatterConfirmed?.Invoke();

    private void OnHuntCaptureItemSelected(long index)
    {
        if (_applyingHuntCapture || _huntCaptureSelector == null)
            return;
        _callbacks.OnHuntCaptureModeSelected?.Invoke(
            _huntCaptureSelector.GetItemId((int)index)
        );
    }

    private void OnInsightItemSelected(long index)
    {
        StringName target = index > 0 && index <= _insightTargets.Count
            ? _insightTargets[(int)index - 1].UnitId
            : new StringName("");
        _callbacks.OnInsightTargetSelected?.Invoke(target);
    }
}
