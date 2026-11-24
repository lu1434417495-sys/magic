using System;
using System.Collections.Generic;
using System.Text;
using Godot;

[GlobalClass]
public partial class BattleHoverPreviewOverlay : PanelContainer
{
    private const int HitStageSegmentWidth = 50;
    private const int HitStageSegmentHeight = 16;
    private const int HitStageSegmentSeparation = 6;
    private const int HpBarHeight = 16;
    private const int HpBarMinWidth = 280;
    private const int PortraitFrameSize = 40;

    // 本地放大字号(仅此 hover 预览浮层,不动全局 BattleUiTheme),目标是一眼看清
    private const int PreviewFontLabel = 18;
    private const int PreviewFontCaption = 15;
    private const int PreviewFontDetail = 13;
    private static readonly Color ShieldTextColor = new(0.38f, 0.88f, 1.0f, 1.0f);

    private VBoxContainer _layout;
    private HBoxContainer _targetHeader;
    private PanelContainer _targetPortraitFrame;
    private Control _targetPortraitClip;
    private TextureRect _targetPortraitTexture;
    private Label _targetPortraitGlyph;
    private Label _targetNameLabel;
    private Label _targetFactionLabel;
    private Control _targetHpStack;
    private ProgressBar _targetHpLossBar;
    private ProgressBar _targetHpBar;
    private Label _targetHpLabel;
    private Label _targetShieldLabel;
    private GridContainer _targetResourceGrid;
    private Label _targetAttributesLabel;
    private Label _targetCombatStatsLabel;
    private Label _targetResistancesLabel;
    private Label _targetThreatHintLabel;
    private Label _statusHeading;
    private ScrollContainer _statusScroll;
    private VBoxContainer _targetStatusRow;

    private StyleBoxFlat _panelStyle;
    private StyleBoxFlat _hpBgStyle;
    private StyleBoxFlat _hpFillStyle;
    private StyleBoxFlat _hpLossDamageStyle;
    private StyleBoxFlat _hpLossHealStyle;
    private StyleBoxEmpty _hpBarEmptyBgStyle;
    private StyleBoxFlat _portraitFrameStyle;
    private readonly Dictionary<StringName, StyleBoxFlat> _fateBadgeStyles = new();
    private readonly Dictionary<StringName, Texture2D> _portraitTextureCache = new();
    private bool _hasScrollableStatuses;
    private bool _scrollInteractionArmed = true;
    private string _lastContentSignature = "";

    internal StringName DisplayedUnitId { get; private set; } = "";
    internal ulong ContentRevision { get; private set; }
    internal bool HasScrollableStatuses => _hasScrollableStatuses;

    internal void SetScrollInteractionArmed(bool armed)
    {
        if (_scrollInteractionArmed == armed)
            return;
        _scrollInteractionArmed = armed;
        _sync_status_scroll_mouse_filter();
    }

    internal bool HasPointerInside()
    {
        Control hovered = GetViewport()?.GuiGetHoveredControl();
        return hovered != null && (hovered == this || IsAncestorOf(hovered));
    }
    private HBoxContainer _hitStageRow;
    private Label _hitSummaryLabel;
    private HFlowContainer _fateBadgeRow;
    private Label _damageLabel;
    private Label _hitBreakdownLabel;
    private Label _healingLabel;
    private Label _invalidLabel;
    private Label _terrainLabel;
    private Label _movePreviewLabel;

    public override void _Ready()
    {
        if (_layout != null)
            return;
        // Keep the overlay body click-through so sweeping across the board never blocks
        // adjacent-tile clicks; only the scrollable status list opts into pointer capture
        // once armed and actually scrollable.
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        CustomMinimumSize = new Vector2(380, 0);
        _panelStyle = _build_panel_style();
        AddThemeStyleboxOverride("panel", _panelStyle);
        _build_layout();
    }

    public override void _ExitTree()
    {
        if (_targetPortraitTexture != null && GodotObject.IsInstanceValid(_targetPortraitTexture))
            _targetPortraitTexture.Texture = null;
        _portraitTextureCache.Clear();
        _fateBadgeStyles.Clear();
        _panelStyle = null;
        _hpBgStyle = null;
        _hpFillStyle = null;
        _hpLossDamageStyle = null;
        _hpLossHealStyle = null;
        _hpBarEmptyBgStyle = null;
        _portraitFrameStyle = null;
        base._ExitTree();
    }

    public void Clear()
    {
        Visible = false;
        DisplayedUnitId = "";
        _lastContentSignature = "";
        _hasScrollableStatuses = false;
        if (_targetPortraitTexture != null && GodotObject.IsInstanceValid(_targetPortraitTexture))
            _targetPortraitTexture.Texture = null;
        _sync_status_scroll_mouse_filter();
    }

    internal void ApplyPreview(BattleHoverSnapshot preview)
    {
        if (preview == null || preview.HoverCoord.X < 0 || preview.HoverCoord.Y < 0)
        {
            Clear();
            return;
        }

        BattleHoverTargetUnitSnapshot targetUnit = preview.TargetUnit;
        bool hasTargetUnit = targetUnit != null;
        bool hasSkill = preview.HasSelectedSkill;
        bool isValidTarget = preview.HoverIsValidTarget;
        bool hasInvalidReason =
            hasSkill && !isValidTarget && !string.IsNullOrWhiteSpace(preview.InvalidTargetReason);
        string effectiveTileText = !string.IsNullOrWhiteSpace(preview.TileDetailText)
            ? preview.TileDetailText
            : preview.TerrainText;
        bool hasTileInfo = !string.IsNullOrWhiteSpace(effectiveTileText);
        bool hasMovePreview = preview.MovementPathCost >= 0;

        if (
            !hasTargetUnit
            && (!hasSkill || !isValidTarget)
            && !hasInvalidReason
            && !hasTileInfo
            && !hasMovePreview
        )
        {
            Clear();
            return;
        }

        string signature = _build_content_signature(preview, effectiveTileText);
        if (Visible && signature == _lastContentSignature)
            return;
        _lastContentSignature = signature;

        StringName nextUnitId = targetUnit?.UnitId ?? "";
        if (nextUnitId != DisplayedUnitId) _statusScroll.ScrollVertical = 0;
        DisplayedUnitId = nextUnitId;

        _refresh_target_unit(
            targetUnit,
            preview.DamageMin,
            preview.DamageMax,
            isValidTarget && preview.DamageMax > 0
                && (string.IsNullOrEmpty(preview.HealingText) || targetUnit?.IsEnemy == true),
            preview.HealingMin,
            preview.HealingMax,
            isValidTarget && (preview.HealingMax > 0 || preview.Revives),
            preview.Revives,
            preview.ReviveRecoveryDelayTu,
            hasTileInfo
        );
        _refresh_hit_stages(preview.HitStageRates);
        _refresh_fate_badges(preview.FateBadges);
        _refresh_damage_label(
            preview.DamageMin,
            preview.DamageMax,
            preview.DamageText
        );
        _refresh_hit_breakdown(preview.HitBreakdownText);
        _healingLabel.Text = preview.HealingText;
        _healingLabel.Visible = !string.IsNullOrEmpty(preview.HealingText);
        string saveBranchText = preview.SaveBranchPreviewText;
        _refresh_hit_summary(
            !string.IsNullOrEmpty(saveBranchText)
                ? saveBranchText
                : preview.HitBadgeText
        );
        _refresh_invalid_label(hasSkill && !isValidTarget, preview.InvalidTargetReason);
        _refresh_tile_and_move_preview(
            effectiveTileText,
            hasTargetUnit,
            preview.MovementPathCost,
            preview.ActiveUnitMoveRemaining
        );

        Visible = true;
        ContentRevision += 1;
    }

    private void _build_layout()
    {
        _layout = new VBoxContainer { Name = "HoverLayout" };
        _layout.AddThemeConstantOverride("separation", 4);
        AddChild(_layout);

        _terrainLabel = DetailLabel("TerrainFieldLabel", PreviewFontCaption, BattleUiTheme.TEXT_PRIMARY());
        _terrainLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _layout.AddChild(_terrainLabel);

        _movePreviewLabel = DetailLabel("MovePreviewLabel", PreviewFontCaption, BattleUiTheme.FATE_MERCY());
        _movePreviewLabel.Visible = false;
        _layout.AddChild(_movePreviewLabel);

        _targetHeader = new HBoxContainer { Name = "TargetHeader" };
        _targetHeader.AddThemeConstantOverride("separation", 10);
        _layout.AddChild(_targetHeader);

        _targetPortraitFrame = new PanelContainer
        {
            Name = "TargetPortraitFrame",
            CustomMinimumSize = new Vector2(PortraitFrameSize, PortraitFrameSize),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _portraitFrameStyle = _build_portrait_frame_style(
            BattleUiTheme.PANEL_BG_ALT(),
            BattleUiTheme.PANEL_EDGE()
        );
        _targetPortraitFrame.AddThemeStyleboxOverride("panel", _portraitFrameStyle);
        _targetHeader.AddChild(_targetPortraitFrame);

        _targetPortraitClip = new Control
        {
            Name = "TargetPortraitClip",
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _targetPortraitFrame.AddChild(_targetPortraitClip);

        _targetPortraitTexture = new TextureRect
        {
            Name = "TargetPortraitTexture",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 1.0f,
        };
        _targetPortraitClip.AddChild(_targetPortraitTexture);

        _targetPortraitGlyph = new Label
        {
            Name = "TargetPortraitGlyph",
            Text = "?",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _targetPortraitGlyph.AddThemeFontSizeOverride("font_size", PreviewFontLabel);
        _targetPortraitGlyph.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        _targetPortraitFrame.AddChild(_targetPortraitGlyph);

        _targetNameLabel = new Label
        {
            Name = "TargetNameLabel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        _targetNameLabel.AddThemeFontSizeOverride("font_size", PreviewFontLabel);
        _targetNameLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        _targetHeader.AddChild(_targetNameLabel);

        _targetFactionLabel = new Label
        {
            Name = "TargetFactionLabel",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _targetFactionLabel.AddThemeFontSizeOverride("font_size", PreviewFontCaption);
        _targetFactionLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_SECONDARY());
        _targetHeader.AddChild(_targetFactionLabel);

        // HP 条为双层叠放：下层按当前 HP 填充预扣色，上层按"受击后剩余 HP"填充常规
        // HP 色；两层之间露出的色带即本次技能的预计伤害段（C3 伤害预扣段）。
        _targetHpStack = new Control
        {
            Name = "TargetHpStack",
            CustomMinimumSize = new Vector2(HpBarMinWidth, HpBarHeight),
        };
        _layout.AddChild(_targetHpStack);

        _hpBgStyle = _build_progress_background_style();
        _hpFillStyle = _build_progress_fill_style(BattleUiTheme.RESOURCE_HP());
        _hpLossDamageStyle = _build_progress_fill_style(BattleUiTheme.FATE_WARNING());
        _hpLossHealStyle = _build_progress_fill_style(BattleUiTheme.FATE_CALM());
        _hpBarEmptyBgStyle = new StyleBoxEmpty();

        _targetHpLossBar = new ProgressBar
        {
            Name = "TargetHpLossBar",
            ShowPercentage = false,
        };
        _targetHpLossBar.SetAnchorsPreset(LayoutPreset.FullRect);
        _targetHpLossBar.AddThemeStyleboxOverride("background", _hpBgStyle);
        _targetHpLossBar.AddThemeStyleboxOverride("fill", _hpLossDamageStyle);
        _targetHpStack.AddChild(_targetHpLossBar);

        _targetHpBar = new ProgressBar
        {
            Name = "TargetHpBar",
            ShowPercentage = false,
        };
        _targetHpBar.SetAnchorsPreset(LayoutPreset.FullRect);
        _targetHpBar.AddThemeStyleboxOverride("background", _hpBarEmptyBgStyle);
        _targetHpBar.AddThemeStyleboxOverride("fill", _hpFillStyle);
        _targetHpStack.AddChild(_targetHpBar);

        _targetHpLabel = new Label
        {
            Name = "TargetHpLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _targetHpLabel.AddThemeFontSizeOverride("font_size", PreviewFontCaption);
        _targetHpLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_SECONDARY());
        _layout.AddChild(_targetHpLabel);

        _targetShieldLabel = DetailLabel("TargetShieldLabel", 15, ShieldTextColor);
        _targetShieldLabel.Visible = false;
        _layout.AddChild(_targetShieldLabel);

        _targetResourceGrid = new GridContainer { Name = "TargetResourceGrid", Columns = 2 };
        _targetResourceGrid.AddThemeConstantOverride("h_separation", 18);
        _targetResourceGrid.AddThemeConstantOverride("v_separation", 4);
        _layout.AddChild(_targetResourceGrid);
        _targetAttributesLabel = DetailLabel("TargetAttributesLabel", 15, BattleUiTheme.TEXT_SECONDARY());
        _layout.AddChild(_targetAttributesLabel);
        _targetCombatStatsLabel = DetailLabel("TargetCombatStatsLabel", PreviewFontDetail, BattleUiTheme.TEXT_PRIMARY());
        _targetCombatStatsLabel.Visible = false;
        _layout.AddChild(_targetCombatStatsLabel);
        _targetResistancesLabel = DetailLabel("TargetResistancesLabel", PreviewFontDetail, BattleUiTheme.FATE_GATE());
        _targetResistancesLabel.Visible = false;
        _layout.AddChild(_targetResistancesLabel);
        _targetThreatHintLabel = DetailLabel("TargetThreatHintLabel", PreviewFontDetail, BattleUiTheme.FATE_WARNING());
        _targetThreatHintLabel.Visible = false;
        _layout.AddChild(_targetThreatHintLabel);
        _statusHeading = DetailLabel("StatusHeading", 16, BattleUiTheme.TEXT_PRIMARY());
        _layout.AddChild(_statusHeading);
        _statusScroll = new ScrollContainer
        {
            Name = "StatusScroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto, MouseFilter = MouseFilterEnum.Stop,
        };
        _layout.AddChild(_statusScroll);
        _targetStatusRow = new VBoxContainer { Name = "TargetStatusRow", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _targetStatusRow.AddThemeConstantOverride("separation", 6);
        _statusScroll.AddChild(_targetStatusRow);

        _hitStageRow = new HBoxContainer { Name = "HitStageRow" };
        _hitStageRow.AddThemeConstantOverride("separation", HitStageSegmentSeparation);
        _layout.AddChild(_hitStageRow);

        _hitSummaryLabel = new Label { Name = "HitSummaryLabel" };
        _hitSummaryLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hitSummaryLabel.AddThemeFontSizeOverride("font_size", PreviewFontLabel);
        _hitSummaryLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        _layout.AddChild(_hitSummaryLabel);

        _fateBadgeRow = new HFlowContainer { Name = "FateBadgeRow" };
        _fateBadgeRow.AddThemeConstantOverride("h_separation", 6);
        _fateBadgeRow.AddThemeConstantOverride("v_separation", 4);
        _layout.AddChild(_fateBadgeRow);

        _damageLabel = new Label { Name = "DamageRangeLabel" };
        _damageLabel.AddThemeFontSizeOverride("font_size", PreviewFontLabel);
        _damageLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        _layout.AddChild(_damageLabel);

        _hitBreakdownLabel = DetailLabel("HitBreakdownLabel", PreviewFontDetail, BattleUiTheme.TEXT_SECONDARY());
        _hitBreakdownLabel.Visible = false;
        _layout.AddChild(_hitBreakdownLabel);

        _healingLabel = DetailLabel("HealingPreviewLabel", PreviewFontCaption, BattleUiTheme.FATE_CALM());
        _layout.AddChild(_healingLabel);

        _invalidLabel = new Label
        {
            Name = "InvalidTargetLabel",
            Text = "无法选为目标",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false,
        };
        _invalidLabel.AddThemeFontSizeOverride("font_size", PreviewFontCaption);
        _invalidLabel.AddThemeColorOverride("font_color", BattleUiTheme.FATE_DANGER());
        _layout.AddChild(_invalidLabel);
        IgnoreLayoutMouse(_layout);
        _sync_status_scroll_mouse_filter();
    }

    private void _refresh_target_unit(
        BattleHoverTargetUnitSnapshot targetUnit,
        int damageMin,
        int damageMax,
        bool showDamagePredict,
        int healingMin,
        int healingMax,
        bool showHealingPredict,
        bool revives,
        int reviveRecoveryDelayTu,
        bool hasTileInfo
    )
    {
        if (targetUnit == null)
        {
            if (_targetPortraitTexture != null && GodotObject.IsInstanceValid(_targetPortraitTexture))
                _targetPortraitTexture.Texture = null;
            _targetHeader.Visible = false;
            _targetHpStack.Visible = false;
            _targetHpLabel.Visible = false;
            _targetShieldLabel.Visible = false;
            _targetResourceGrid.Visible = false;
            _targetAttributesLabel.Visible = false;
            _targetCombatStatsLabel.Visible = false;
            _targetResistancesLabel.Visible = false;
            _targetThreatHintLabel.Visible = false;
            _statusHeading.Visible = false;
            _refresh_target_statuses(null, compact: false);
            return;
        }

        _targetHeader.Visible = true;
        _targetHpStack.Visible = true;
        _targetHpLabel.Visible = true;
        _refresh_target_portrait(targetUnit);
        bool hasExtraDetail = _refresh_target_resources(targetUnit) || hasTileInfo;
        _refresh_target_statuses(targetUnit.StatusEffects, compact: hasExtraDetail);
        _targetNameLabel.Text = string.IsNullOrEmpty(targetUnit.Name) ? "单位" : targetUnit.Name;
        _targetFactionLabel.Text = (targetUnit.IsEnemy ? "敌方" : "我方")
            + (targetUnit.IsSelf ? " · 行动中" : "");
        _targetFactionLabel.AddThemeColorOverride(
            "font_color",
            targetUnit.IsEnemy ? BattleUiTheme.TIMELINE_ENEMY_RING() : BattleUiTheme.TIMELINE_ALLY_RING()
        );

        int hpMax = Mathf.Max(targetUnit.HpMax, 1);
        int hpCurrent = Mathf.Clamp(targetUnit.HpCurrent, 0, hpMax);
        int remainingWorst = Mathf.Clamp(hpCurrent - Mathf.Max(damageMax, 0), 0, hpMax);
        int remainingBest = Mathf.Clamp(hpCurrent - Mathf.Max(damageMin, 0), 0, hpMax);
        _targetHpLossBar.MinValue = 0;
        _targetHpLossBar.MaxValue = hpMax;
        _targetHpLossBar.AddThemeStyleboxOverride(
            "fill",
            showHealingPredict ? _hpLossHealStyle : _hpLossDamageStyle
        );
        _targetHpLossBar.Value = showHealingPredict ? Mathf.Clamp(hpCurrent + healingMax, 0, hpMax) : hpCurrent;
        _targetHpBar.MinValue = 0;
        _targetHpBar.MaxValue = hpMax;
        _targetHpBar.Value = showDamagePredict ? remainingWorst : hpCurrent;
        string temporaryHpText = targetUnit.TemporaryHpCurrent > 0
            ? $" · 临时生命 {targetUnit.TemporaryHpCurrent}（剩余 {Mathf.Max(targetUnit.TemporaryHpRemainingTu, 0)} TU）"
            : "";
        if (showHealingPredict)
        {
            int afterMin = Mathf.Clamp(hpCurrent + Mathf.Max(healingMin, 0), 0, hpMax);
            int afterMax = Mathf.Clamp(hpCurrent + Mathf.Max(healingMax, 0), 0, hpMax);
            string afterText = afterMin == afterMax ? afterMax.ToString() : $"{afterMin}~{afterMax}";
            string waitText = revives && reviveRecoveryDelayTu > 0 ? $" · 正常等待（行动阈值 {reviveRecoveryDelayTu} TU）" : "";
            _targetHpLabel.Text = $"HP {hpCurrent}/{hpMax}{temporaryHpText} → {(revives ? "复起后" : "治疗后")} {afterText}{waitText}";
            return;
        }
        if (!showDamagePredict)
        {
            _targetHpLabel.Text = $"HP {hpCurrent}/{hpMax}{temporaryHpText}";
            return;
        }
        string remainingText = remainingWorst == remainingBest
            ? remainingWorst.ToString()
            : $"{remainingWorst}~{remainingBest}";
        _targetHpLabel.Text = $"HP {hpCurrent}/{hpMax}{temporaryHpText} → 受击后 {remainingText}";
    }

    private void _refresh_target_statuses(
        IReadOnlyList<BattleHudStatusEffectSnapshot> statuses,
        bool compact
    )
    {
        ClearChildren(_targetStatusRow);
        int statusCount = statuses?.Count ?? 0;
        _targetStatusRow.Visible = statusCount > 0;
        _statusScroll.Visible = statusCount > 0;
        _hasScrollableStatuses = statusCount >= 3;
        int maxScrollHeight = compact ? 112 : 148;
        _statusScroll.CustomMinimumSize = new Vector2(0, Mathf.Min(maxScrollHeight, statusCount * 48));
        _statusHeading.Text = statusCount > 0 ? $"状态效果 · {statusCount}" : "无增益或减益";
        _sync_status_scroll_mouse_filter();
        if (statusCount == 0)
            return;
        foreach (BattleHudStatusEffectSnapshot status in statuses)
        {
            if (status == null)
                continue;
            var row = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 1);
            var title = DetailLabel(
                "StatusName",
                16,
                status.IsDebuff ? BattleUiTheme.FATE_WARNING() : BattleUiTheme.FATE_CALM()
            );
            string stacksPart = status.Stacks > 1 ? $"  ×{status.Stacks}" : "";
            string duration = status.RemainingTu >= 0 ? $"剩余 {status.RemainingTu} TU" : "持续生效";
            title.Text = $"{status.Label}{stacksPart}  ·  {duration}";
            row.AddChild(title);

            string bodyText = _deduplicate_status_body(status);
            if (!string.IsNullOrEmpty(bodyText))
            {
                var description = DetailLabel("StatusDetail", 14, BattleUiTheme.TEXT_SECONDARY());
                description.Text = bodyText;
                row.AddChild(description);
            }
            _targetStatusRow.AddChild(row);
        }
    }

    private void _sync_status_scroll_mouse_filter()
    {
        if (_statusScroll == null || !GodotObject.IsInstanceValid(_statusScroll))
            return;
        MouseFilterEnum filter =
            _statusScroll.Visible && _hasScrollableStatuses && _scrollInteractionArmed
                ? MouseFilterEnum.Stop
                : MouseFilterEnum.Ignore;
        _statusScroll.MouseFilter = filter;
        VScrollBar vBar = _statusScroll.GetVScrollBar();
        if (vBar != null && GodotObject.IsInstanceValid(vBar))
            vBar.MouseFilter = filter;
    }

    private static string _deduplicate_status_body(BattleHudStatusEffectSnapshot status)
    {
        string raw = status?.TooltipText?.Trim() ?? "";
        if (string.IsNullOrEmpty(raw))
            return "";
        string label = status.Label?.Trim() ?? "";
        string stacksSegment = status.Stacks > 1 ? $"层数 {status.Stacks}" : "";
        string stacksAltSegment = status.Stacks > 1 ? $"×{status.Stacks}" : "";
        string durationSegment = status.RemainingTu >= 0 ? $"剩余 {status.RemainingTu} TU" : "";

        if (raw.Contains(" · ", StringComparison.Ordinal))
        {
            string[] parts = raw.Split(" · ", StringSplitOptions.RemoveEmptyEntries);
            var kept = new List<string>(parts.Length);
            foreach (string rawPart in parts)
            {
                string part = rawPart.Trim();
                if (string.IsNullOrEmpty(part))
                    continue;
                if (!string.IsNullOrEmpty(label) && string.Equals(part, label, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrEmpty(stacksSegment) && string.Equals(part, stacksSegment, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrEmpty(stacksAltSegment) && string.Equals(part, stacksAltSegment, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrEmpty(durationSegment) && string.Equals(part, durationSegment, StringComparison.Ordinal))
                    continue;
                kept.Add(part);
            }
            return string.Join(" · ", kept);
        }

        string trimmed = raw;
        if (!string.IsNullOrEmpty(label))
        {
            if (trimmed.StartsWith(label + "：", StringComparison.Ordinal))
                trimmed = trimmed.Substring(label.Length + 1).Trim();
            else if (trimmed.StartsWith(label + ":", StringComparison.Ordinal))
                trimmed = trimmed.Substring(label.Length + 1).Trim();
        }
        if (!string.IsNullOrEmpty(durationSegment))
        {
            foreach (
                string suffix in new[]
                {
                    $"，{durationSegment}。",
                    $"，{durationSegment}",
                    $"。{durationSegment}。",
                    $"{durationSegment}。",
                    durationSegment,
                }
            )
            {
                if (trimmed.EndsWith(suffix, StringComparison.Ordinal))
                {
                    trimmed = trimmed.Substring(0, trimmed.Length - suffix.Length).Trim();
                    break;
                }
            }
        }
        return trimmed;
    }

    private void _refresh_target_portrait(BattleHoverTargetUnitSnapshot targetUnit)
    {
        if (_targetPortraitFrame == null)
            return;
        Color factionBorder = targetUnit.IsSelf
            ? BattleUiTheme.TIMELINE_ACTIVE_RING()
            : targetUnit.IsEnemy
                ? BattleUiTheme.TIMELINE_ENEMY_RING()
                : BattleUiTheme.PANEL_EDGE_GLOW();
        Color frameBg = targetUnit.PrimaryColor.A > 0.01f
            ? targetUnit.PrimaryColor.Darkened(0.45f)
            : BattleUiTheme.PANEL_BG_ALT();
        _portraitFrameStyle.BgColor = frameBg;
        _portraitFrameStyle.BorderColor = factionBorder;

        Texture2D texture = _resolve_portrait_texture(targetUnit.SpriteAssetId);
        if (texture != null)
        {
            _targetPortraitTexture.Texture = texture;
            Vector2 texSize = texture.GetSize();
            _targetPortraitTexture.LayoutMode = 1;
            _targetPortraitTexture.AnchorLeft = 0.0f;
            _targetPortraitTexture.AnchorRight = 1.0f;
            _targetPortraitTexture.AnchorTop = 0.0f;
            _targetPortraitTexture.AnchorBottom =
                texSize.X > 0.0f && texSize.Y > texSize.X * 1.15f ? 1.72f : 1.0f;
            _targetPortraitTexture.OffsetLeft = 0.0f;
            _targetPortraitTexture.OffsetTop = 0.0f;
            _targetPortraitTexture.OffsetRight = 0.0f;
            _targetPortraitTexture.OffsetBottom = 0.0f;
            _targetPortraitClip.Visible = true;
            _targetPortraitGlyph.Visible = false;
        }
        else
        {
            _targetPortraitTexture.Texture = null;
            _targetPortraitClip.Visible = false;
            _targetPortraitGlyph.Text = string.IsNullOrEmpty(targetUnit.Glyph) ? "?" : targetUnit.Glyph;
            _targetPortraitGlyph.Visible = true;
        }
    }

    private Texture2D _resolve_portrait_texture(StringName spriteAssetId)
    {
        if (spriteAssetId == null || string.IsNullOrWhiteSpace(spriteAssetId.ToString()))
            return null;
        if (_portraitTextureCache.TryGetValue(spriteAssetId, out Texture2D cached))
            return cached;
        StringName resolvedId = spriteAssetId;
        if (BattleUnitFacingArt.TryGetFrames(spriteAssetId, out StringName[] frames) && frames.Length > 0)
            resolvedId = frames[0];
        Texture2D texture = null;
        try
        {
            texture = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                this,
                resolvedId,
                optional: true
            );
        }
        catch (Exception)
        {
            texture = null;
        }
        _portraitTextureCache[spriteAssetId] = texture;
        return texture;
    }

    private bool _refresh_target_resources(BattleHoverTargetUnitSnapshot unit)
    {
        bool hasExtraDetail = false;
        if (unit.ShieldCurrent > 0)
        {
            int shieldMax = Mathf.Max(unit.ShieldMax, unit.ShieldCurrent);
            _targetShieldLabel.Text = unit.ShieldRemainingTu >= 0
                ? $"护盾 {unit.ShieldCurrent}/{shieldMax} (剩{unit.ShieldRemainingTu} TU)"
                : $"护盾 {unit.ShieldCurrent}/{shieldMax}";
            _targetShieldLabel.Visible = true;
            hasExtraDetail = true;
        }
        else
        {
            _targetShieldLabel.Text = "";
            _targetShieldLabel.Visible = false;
        }

        ClearChildren(_targetResourceGrid);
        _targetResourceGrid.Visible = true;
        AddResource("Stamina", "体力", unit.StaminaCurrent, unit.StaminaMax, BattleUiTheme.RESOURCE_STAMINA());
        AddResource("Ap", "行动点", unit.ApCurrent, unit.ApMax, BattleUiTheme.TEXT_PRIMARY());
        if (unit.MpVisible) AddResource("Mp", "MP", unit.MpCurrent, unit.MpMax, BattleUiTheme.RESOURCE_MP());
        if (unit.AuraVisible) AddResource("Aura", "斗气", unit.AuraCurrent, unit.AuraMax, BattleUiTheme.RESOURCE_AURA());
        if (unit.Resources?.Move != null)
            AddResource("Move", "移动点", unit.Resources.Move.Current, unit.Resources.Move.Max, BattleUiTheme.TEXT_SECONDARY());
        _targetAttributesLabel.Text = unit.AttributesText;
        _targetAttributesLabel.Visible = !string.IsNullOrWhiteSpace(unit.AttributesText);

        string combatStatsText = !string.IsNullOrWhiteSpace(unit.CombatStatsText)
            ? unit.CombatStatsText
            : unit.ArmorClass > 0
                ? $"AC {unit.ArmorClass}"
                : "";
        _targetCombatStatsLabel.Text = combatStatsText;
        _targetCombatStatsLabel.Visible = !string.IsNullOrWhiteSpace(combatStatsText);
        if (_targetCombatStatsLabel.Visible)
            hasExtraDetail = true;

        _targetResistancesLabel.Text = unit.ResistancesText ?? "";
        _targetResistancesLabel.Visible = !string.IsNullOrWhiteSpace(unit.ResistancesText);
        if (_targetResistancesLabel.Visible)
            hasExtraDetail = true;

        int threatCount = unit.IsEnemy ? unit.ThreatRangeCoords?.Count ?? 0 : 0;
        if (threatCount > 0)
        {
            _targetThreatHintLabel.Text = $"已标出敌方威胁范围（{threatCount} 格）";
            _targetThreatHintLabel.Visible = true;
            hasExtraDetail = true;
        }
        else
        {
            _targetThreatHintLabel.Text = "";
            _targetThreatHintLabel.Visible = false;
        }

        _statusHeading.Visible = true;
        return hasExtraDetail;
    }

    private void _refresh_hit_breakdown(string breakdownText)
    {
        if (string.IsNullOrWhiteSpace(breakdownText))
        {
            _hitBreakdownLabel.Visible = false;
            _hitBreakdownLabel.Text = "";
            return;
        }
        _hitBreakdownLabel.Visible = true;
        _hitBreakdownLabel.Text = breakdownText;
    }

    private void _refresh_tile_and_move_preview(
        string tileText,
        bool hasTargetUnit,
        int movementPathCost,
        int activeUnitMoveRemaining
    )
    {
        bool hasTileText = !string.IsNullOrWhiteSpace(tileText);
        _terrainLabel.Text = hasTileText ? tileText : "";
        _terrainLabel.Visible = hasTileText;
        if (hasTileText)
        {
            _terrainLabel.AddThemeFontSizeOverride(
                "font_size",
                hasTargetUnit ? PreviewFontDetail : PreviewFontCaption
            );
            _terrainLabel.AddThemeColorOverride(
                "font_color",
                hasTargetUnit ? BattleUiTheme.TEXT_SECONDARY() : BattleUiTheme.TEXT_PRIMARY()
            );
        }

        if (movementPathCost >= 0)
        {
            if (activeUnitMoveRemaining >= 0)
            {
                int afterMove = Mathf.Max(activeUnitMoveRemaining - movementPathCost, 0);
                _movePreviewLabel.Text =
                    $"移动消耗 {movementPathCost} / 剩 {activeUnitMoveRemaining}（移后 {afterMove}）";
            }
            else
            {
                _movePreviewLabel.Text = $"移动消耗 {movementPathCost}";
            }
            _movePreviewLabel.Visible = true;
        }
        else
        {
            _movePreviewLabel.Text = "";
            _movePreviewLabel.Visible = false;
        }
    }

    private void AddResource(string name, string label, int current, int max, Color color)
    {
        var text = DetailLabel(name, 16, color);
        text.Text = $"{label}  {current}/{max}";
        _targetResourceGrid.AddChild(text);
    }

    private static Label DetailLabel(string name, int fontSize, Color color)
    {
        var label = new Label { Name = name, MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static void IgnoreLayoutMouse(Node node)
    {
        if (node is Control control) control.MouseFilter = MouseFilterEnum.Ignore;
        foreach (Node child in node.GetChildren()) IgnoreLayoutMouse(child);
    }

    private void _refresh_hit_stages(IReadOnlyList<int> stageRates)
    {
        ClearChildren(_hitStageRow);
        if (stageRates.Count == 0)
        {
            _hitStageRow.Visible = false;
            return;
        }

        _hitStageRow.Visible = true;
        foreach (int rateValue in stageRates)
            _hitStageRow.AddChild(_build_hit_stage_segment(rateValue));
    }

    private void _refresh_hit_summary(string summaryText)
    {
        if (string.IsNullOrEmpty(summaryText))
        {
            _hitSummaryLabel.Visible = false;
            _hitSummaryLabel.Text = "";
            return;
        }
        _hitSummaryLabel.Visible = true;
        _hitSummaryLabel.Text = summaryText;
    }

    private void _refresh_fate_badges(IReadOnlyList<BattleHudFateBadgeSnapshot> badges)
    {
        ClearChildren(_fateBadgeRow);
        if (badges.Count == 0)
        {
            _fateBadgeRow.Visible = false;
            return;
        }

        _fateBadgeRow.Visible = true;
        foreach (BattleHudFateBadgeSnapshot badge in badges)
        {
            if (badge == null)
                continue;
            _fateBadgeRow.AddChild(_build_fate_badge(badge));
        }
    }

    private void _refresh_damage_label(int damageMin, int damageMax, string damageText)
    {
        if (damageMax <= 0 && string.IsNullOrEmpty(damageText))
        {
            _damageLabel.Visible = false;
            _damageLabel.Text = "";
            return;
        }

        _damageLabel.Visible = true;
        if (damageMax > 0)
            _damageLabel.Text =
                damageMin == damageMax ? $"伤害 {damageMax}" : $"伤害 {damageMin}-{damageMax}";
        else
            _damageLabel.Text = damageText;
    }

    private void _refresh_invalid_label(bool shouldShow, string invalidReason)
    {
        _invalidLabel.Visible = shouldShow;
        if (!shouldShow)
            return;
        string trimmed = invalidReason?.Trim() ?? "";
        _invalidLabel.Text = string.IsNullOrEmpty(trimmed) ? "无法选为目标" : trimmed;
    }

    private static Control _build_hit_stage_segment(int ratePercent)
    {
        int clamped = Mathf.Clamp(ratePercent, 0, 100);
        return new ColorRect
        {
            CustomMinimumSize = new Vector2(HitStageSegmentWidth, HitStageSegmentHeight),
            Color = _hit_stage_color(clamped),
            TooltipText = $"命中 {clamped}%",
        };
    }

    private Control _build_fate_badge(BattleHudFateBadgeSnapshot badge)
    {
        var container = new PanelContainer();
        container.AddThemeStyleboxOverride(
            "panel",
            _get_cached_fate_badge_style(badge.Tone ?? new StringName("calm"))
        );

        var label = new Label { Text = badge.Text ?? "" };
        label.AddThemeFontSizeOverride("font_size", PreviewFontCaption);
        label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        container.AddChild(label);

        string tooltipText = badge.TooltipText ?? "";
        if (!string.IsNullOrEmpty(tooltipText))
            container.TooltipText = tooltipText;
        return container;
    }

    private StyleBoxFlat _get_cached_fate_badge_style(StringName tone)
    {
        StringName key = tone ?? new StringName("calm");
        if (!_fateBadgeStyles.TryGetValue(key, out StyleBoxFlat style))
        {
            style = _build_fate_badge_style(key);
            _fateBadgeStyles[key] = style;
        }
        return style;
    }

    private static string _build_content_signature(
        BattleHoverSnapshot preview,
        string effectiveTileText
    )
    {
        var sb = new StringBuilder(256);
        sb.Append(preview.HoverCoord.X).Append(',').Append(preview.HoverCoord.Y).Append('|')
            .Append(preview.HasSelectedSkill ? '1' : '0')
            .Append(preview.HoverIsValidTarget ? '1' : '0').Append('|')
            .Append(preview.InvalidTargetReason ?? "").Append('|')
            .Append(effectiveTileText ?? "").Append('|')
            .Append(preview.MovementPathCost).Append('/').Append(preview.ActiveUnitMoveRemaining).Append('|')
            .Append(preview.DamageMin).Append('-').Append(preview.DamageMax).Append('|')
            .Append(preview.DamageText ?? "").Append('|')
            .Append(preview.HealingMin).Append('-').Append(preview.HealingMax).Append('|')
            .Append(preview.HealingText ?? "").Append('|')
            .Append(preview.Revives ? '1' : '0').Append(':').Append(preview.ReviveRecoveryDelayTu).Append('|')
            .Append(preview.SaveBranchPreviewText ?? "").Append('|')
            .Append(preview.HitBadgeText ?? "").Append('|')
            .Append(preview.HitBreakdownText ?? "").Append('|');
        foreach (int rate in preview.HitStageRates)
            sb.Append(rate).Append(',');
        sb.Append('|');
        foreach (BattleHudFateBadgeSnapshot badge in preview.FateBadges)
            sb.Append(badge?.Text).Append(':').Append(badge?.Tone).Append(';');
        sb.Append('|');
        BattleHoverTargetUnitSnapshot u = preview.TargetUnit;
        if (u != null)
        {
            sb.Append(u.UnitId).Append('|').Append(u.Name).Append('|').Append(u.SpriteAssetId).Append('|')
                .Append(u.HpCurrent).Append('/').Append(u.HpMax).Append('|')
                .Append(u.TemporaryHpCurrent).Append(':').Append(u.TemporaryHpRemainingTu).Append('|')
                .Append(u.ShieldCurrent).Append('/').Append(u.ShieldMax).Append(':').Append(u.ShieldRemainingTu).Append('|')
                .Append(u.MpCurrent).Append('/').Append(u.MpMax).Append(':').Append(u.MpVisible ? '1' : '0').Append('|')
                .Append(u.StaminaCurrent).Append('/').Append(u.StaminaMax).Append('|')
                .Append(u.AuraCurrent).Append('/').Append(u.AuraMax).Append(':').Append(u.AuraVisible ? '1' : '0').Append('|')
                .Append(u.ApCurrent).Append('/').Append(u.ApMax).Append('|')
                .Append(u.Resources?.Move?.Current ?? -1).Append('/').Append(u.Resources?.Move?.Max ?? -1).Append('|')
                .Append(u.IsEnemy ? 'E' : 'A').Append(u.IsSelf ? 'S' : 'N').Append('|')
                .Append(u.ArmorClass).Append('|').Append(u.CombatStatsText).Append('|')
                .Append(u.ResistancesText).Append('|').Append(u.AttributesText).Append('|')
                .Append(u.ThreatRangeCoords?.Count ?? 0).Append('|');
            if (u.StatusEffects != null)
            {
                foreach (BattleHudStatusEffectSnapshot st in u.StatusEffects)
                {
                    if (st == null)
                        continue;
                    sb.Append(st.StatusId).Append(':').Append(st.Label).Append(':')
                        .Append(st.Stacks).Append(':').Append(st.RemainingTu).Append(':')
                        .Append(st.IsDebuff ? 'D' : 'B').Append(':').Append(st.TooltipText).Append(';');
                }
            }
        }
        return sb.ToString();
    }

    private static StyleBoxFlat _build_portrait_frame_style(Color bgColor, Color borderColor)
    {
        return new StyleBoxFlat
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = BattleUiTheme.PANEL_RADIUS_TINY(),
            CornerRadiusTopRight = BattleUiTheme.PANEL_RADIUS_TINY(),
            CornerRadiusBottomLeft = BattleUiTheme.PANEL_RADIUS_TINY(),
            CornerRadiusBottomRight = BattleUiTheme.PANEL_RADIUS_TINY(),
            ContentMarginLeft = 1,
            ContentMarginRight = 1,
            ContentMarginTop = 1,
            ContentMarginBottom = 1,
        };
    }

    private static Color _hit_stage_color(int ratePercent)
    {
        int clamped = Mathf.Clamp(ratePercent, 0, 100);
        if (clamped >= 65)
            return BattleUiTheme.FATE_CALM();
        if (clamped >= 35)
            return BattleUiTheme.FATE_WARNING();
        return BattleUiTheme.FATE_DANGER();
    }

    private static StyleBoxFlat _build_panel_style()
    {
        return new StyleBoxFlat
        {
            BgColor = BattleUiTheme.PANEL_BG_DEEP(),
            BorderColor = BattleUiTheme.PANEL_EDGE(),
            BorderWidthLeft = BattleUiTheme.PANEL_BORDER(),
            BorderWidthRight = BattleUiTheme.PANEL_BORDER(),
            BorderWidthTop = BattleUiTheme.PANEL_BORDER(),
            BorderWidthBottom = BattleUiTheme.PANEL_BORDER(),
            CornerRadiusTopLeft = BattleUiTheme.PANEL_RADIUS_SMALL(),
            CornerRadiusTopRight = BattleUiTheme.PANEL_RADIUS_SMALL(),
            CornerRadiusBottomLeft = BattleUiTheme.PANEL_RADIUS_SMALL(),
            CornerRadiusBottomRight = BattleUiTheme.PANEL_RADIUS_SMALL(),
            ShadowColor = BattleUiTheme.PANEL_SHADOW(),
            ShadowSize = 14,
            ShadowOffset = new Vector2(0, 4),
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
    }

    private static StyleBoxFlat _build_progress_background_style()
    {
        return new StyleBoxFlat
        {
            BgColor = BattleUiTheme.PANEL_BG_ALT(),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
        };
    }

    private static StyleBoxFlat _build_progress_fill_style(Color fillColor)
    {
        return new StyleBoxFlat
        {
            BgColor = fillColor,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
        };
    }

    private static StyleBoxFlat _build_fate_badge_style(StringName tone)
    {
        return new StyleBoxFlat
        {
            BgColor = BattleUiTheme.PANEL_BG(),
            BorderColor = BattleUiTheme.FateColor(tone),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = BattleUiTheme.PANEL_RADIUS_TINY(),
            CornerRadiusTopRight = BattleUiTheme.PANEL_RADIUS_TINY(),
            CornerRadiusBottomLeft = BattleUiTheme.PANEL_RADIUS_TINY(),
            CornerRadiusBottomRight = BattleUiTheme.PANEL_RADIUS_TINY(),
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 2,
            ContentMarginBottom = 2,
        };
    }

    private static void ClearChildren(Container container)
    {
        foreach (Node child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }

}
