using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

public partial class BattleMapPanel
{
    private const string BATTLE_EQUIPMENT_EMPTY_TEXT = "随身背包中没有可更换的装备。";
    private const string BATTLE_EQUIPMENT_SOURCE_HINT =
        "战斗中可使用队伍随身携带的装备；仓库物品需在据点取出。";
    private const string BATTLE_EQUIPMENT_COMMAND_UNAVAILABLE_TEXT = "战斗换装入口尚未连接运行时。";
    private const string BATTLE_EQUIPMENT_PRESENTATION_BUSY_TEXT = "动作演出进行中，暂不可换装。";
    private const string BATTLE_EQUIPMENT_LOADING_TEXT = "战斗场景加载中，暂不可换装。";
    private const string BATTLE_EQUIPMENT_EMPTY_SLOTS_TEXT = "当前行动单位暂无可显示的装备栏位。";
    private static readonly Vector2I BATTLE_EQUIPMENT_LIST_ICON_SIZE = new(28, 28);
    private static readonly Vector2 BATTLE_EQUIPMENT_SLOT_ICON_SIZE = new(28.0f, 28.0f);
    private static readonly Vector2 BATTLE_EQUIPMENT_COMPARE_ICON_SIZE = new(32.0f, 32.0f);

    private enum BattleEquipmentPendingActionKind
    {
        None = 0,
        Equip,
        Unequip,
    }

    private readonly record struct BattleEquipmentPendingAction(
        BattleEquipmentPendingActionKind Kind,
        StringName SlotId,
        StringName ItemId,
        StringName InstanceId
    )
    {
        public static readonly BattleEquipmentPendingAction None = new(
            BattleEquipmentPendingActionKind.None,
            new StringName(""),
            new StringName(""),
            new StringName("")
        );

        public bool IsActive => Kind != BattleEquipmentPendingActionKind.None;
    }

    private readonly Dictionary<string, Texture2D> _battle_equipment_icon_cache =
        new(StringComparer.Ordinal);
    private readonly List<TextureRect> _battle_equipment_slot_icon_nodes = new();
    private BattleEquipmentPendingAction _pending_battle_equipment_action =
        BattleEquipmentPendingAction.None;
    private string _last_battle_equipment_snapshot_signature = "";
    private CanvasLayer _battle_equipment_modal_canvas;
    private ColorRect _battle_equipment_shade;
    private PanelContainer _battle_equipment_compare_panel;
    private TextureRect _battle_equipment_compare_current_icon;
    private Label _battle_equipment_compare_current_label;
    private TextureRect _battle_equipment_compare_candidate_icon;
    private Label _battle_equipment_compare_candidate_label;
    private bool _battle_equipment_signals_bound;

    public bool IsBattleEquipmentPanelOpen =>
        _battle_equipment_overlay != null && _battle_equipment_overlay.Visible;

    public bool TryCloseBattleEquipmentPanel()
    {
        if (!IsBattleEquipmentPanelOpen)
            return false;
        _close_battle_equipment_panel();
        return true;
    }

    private void _ensure_battle_equipment_ui()
    {
        if (_battle_equipment_overlay != null)
            return;
        _battle_equipment_signals_bound = true;

        if (_battle_equipment_button == null && equipment_button_slot != null)
            _battle_equipment_button = equipment_button_slot.GetNodeOrNull<Button>(
                "BattleEquipmentButton"
            );
        if (_battle_equipment_button != null)
        {
            _battle_equipment_button.TooltipText =
                "打开队伍随身背包，更换当前成员的装备。";
            _battle_equipment_button.MouseDefaultCursorShape = CursorShape.PointingHand;
            _apply_button_skin(_battle_equipment_button, true, true);
            _battle_equipment_button.Pressed += _open_battle_equipment_panel;
        }

        var hudRoot = GetNodeOrNull<Control>("HudRoot") ?? this;
        _battle_equipment_overlay = new Control
        {
            Name = "BattleEquipmentOverlay",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            ZIndex = 1024,
            Theme = GD.Load<Theme>("res://scenes/ui/styles/chronicle_theme.tres"),
        };
        _set_control_full_rect(_battle_equipment_overlay);
        _battle_equipment_overlay.TreeExiting += _on_battle_equipment_overlay_tree_exiting;
        hudRoot.AddChild(_battle_equipment_overlay);

        // ZIndex affects drawing only; a later sibling such as the log dock can still
        // consume clicks. Put this modal's visual and input surface on the same canvas.
        _battle_equipment_modal_canvas = new CanvasLayer { Name = "ModalCanvas", Layer = 20, Visible = false };
        _battle_equipment_overlay.AddChild(_battle_equipment_modal_canvas);
        _battle_equipment_overlay.VisibilityChanged += _on_battle_equipment_overlay_visibility_changed;

        _battle_equipment_shade = new ColorRect
        {
            Name = "BattleEquipmentShade",
            Color = new Color(0.018f, 0.023f, 0.03f, 0.48f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _set_control_full_rect(_battle_equipment_shade);
        _battle_equipment_shade.GuiInput += _on_battle_equipment_shade_gui_input;
        _battle_equipment_modal_canvas.AddChild(_battle_equipment_shade);

        var center = new CenterContainer
        {
            Name = "BattleEquipmentCenter",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _set_control_full_rect(center);
        _battle_equipment_modal_canvas.AddChild(center);

        var panel = new PanelContainer
        {
            Name = "BattleEquipmentPanel",
            CustomMinimumSize = new Vector2(1060, 640),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
            Theme = _battle_equipment_overlay.Theme,
        };
        var panelStyle = (StyleBox)GD.Load<StyleBox>("res://scenes/ui/styles/chronicle_panel.tres").Duplicate();
        panelStyle.ContentMarginLeft = panelStyle.ContentMarginRight = 26;
        panelStyle.ContentMarginTop = panelStyle.ContentMarginBottom = 24;
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        center.AddChild(panel);
        ChronicleWindowDecoration.Attach(panel, GD.Load<Texture2D>("res://assets/ui/windows/travel_kit_vignette.png"));

        var content = new VBoxContainer { Name = "BattleEquipmentContent" };
        content.AddThemeConstantOverride("separation", 10);
        panel.AddChild(content);

        var header = new HBoxContainer { Name = "BattleEquipmentHeader", CustomMinimumSize = new Vector2(0, 72) };
        header.AddThemeConstantOverride("separation", 12);
        content.AddChild(header);

        var titleStack = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleStack.AddThemeConstantOverride("separation", 3);
        header.AddChild(titleStack);

        _battle_equipment_title_label = new Label { Name = "BattleEquipmentTitleLabel" };
        _battle_equipment_title_label.ThemeTypeVariation = "ChronicleTitle";
        titleStack.AddChild(_battle_equipment_title_label);

        _battle_equipment_meta_label = new Label
        {
            Name = "BattleEquipmentMetaLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _style_header_label(_battle_equipment_meta_label, 12, BattleUiTheme.TEXT_SECONDARY());
        titleStack.AddChild(_battle_equipment_meta_label);

        _battle_equipment_close_button = new Button
        {
            Name = "BattleEquipmentCloseButton",
            Text = "关闭",
            CustomMinimumSize = new Vector2(82, 30),
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        _battle_equipment_close_button.ThemeTypeVariation = "ChronicleQuiet";
        _battle_equipment_close_button.Pressed += _close_battle_equipment_panel;
        header.AddChild(_battle_equipment_close_button);

        _battle_equipment_summary_label = new Label
        {
            Name = "BattleEquipmentSummaryLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _style_header_label(_battle_equipment_summary_label, 13, BattleUiTheme.TEXT_SECONDARY());
        content.AddChild(_battle_equipment_summary_label);

        var body = new HBoxContainer
        {
            Name = "BattleEquipmentBody",
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        body.AddThemeConstantOverride("separation", 12);
        content.AddChild(body);

        var slotsPanel = _create_equipment_section_panel("BattleEquipmentSlotsPanel");
        slotsPanel.CustomMinimumSize = new Vector2(360, 0);
        body.AddChild(slotsPanel);
        VBoxContainer slotsLayout = _create_equipment_section_layout(slotsPanel);
        slotsLayout.AddChild(_create_equipment_section_title("当前行动单位装备"));
        var slotsScroll = new ScrollContainer
        {
            Name = "BattleEquipmentSlotsScroll",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        slotsLayout.AddChild(slotsScroll);
        _battle_equipment_slot_list = new VBoxContainer
        {
            Name = "BattleEquipmentSlotList",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _battle_equipment_slot_list.AddThemeConstantOverride("separation", 6);
        slotsScroll.AddChild(_battle_equipment_slot_list);

        var backpackPanel = _create_equipment_section_panel("BattleEquipmentBackpackPanel");
        backpackPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.AddChild(backpackPanel);
        VBoxContainer backpackLayout = _create_equipment_section_layout(backpackPanel);
        backpackLayout.AddChild(_create_equipment_section_title("队伍随身背包"));

        _battle_equipment_backpack_list = new ItemList
        {
            Name = "BattleEquipmentBackpackList",
            CustomMinimumSize = new Vector2(440, 160),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            AllowReselect = true,
            FixedIconSize = BATTLE_EQUIPMENT_LIST_ICON_SIZE,
        };
        UiListTheme.Apply(_battle_equipment_backpack_list);
        _battle_equipment_backpack_list.ItemSelected += _on_battle_equipment_backpack_item_selected;
        backpackLayout.AddChild(_battle_equipment_backpack_list);

        _battle_equipment_compare_panel = _create_battle_equipment_compare_panel();
        backpackLayout.AddChild(_battle_equipment_compare_panel);

        _battle_equipment_details_label = new Label
        {
            Name = "BattleEquipmentDetailsLabel",
            CustomMinimumSize = new Vector2(0, 68),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _battle_equipment_details_label.AddThemeFontSizeOverride("font_size", 12);
        _battle_equipment_details_label.AddThemeColorOverride(
            "font_color",
            BattleUiTheme.TEXT_SECONDARY()
        );
        backpackLayout.AddChild(_battle_equipment_details_label);

        var commandRow = new HBoxContainer { Name = "BattleEquipmentCommandRow" };
        commandRow.AddThemeConstantOverride("separation", 8);
        backpackLayout.AddChild(commandRow);

        _battle_equipment_slot_selector = new OptionButton
        {
            Name = "BattleEquipmentSlotSelector",
            CustomMinimumSize = new Vector2(150, 30),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _battle_equipment_slot_selector.ItemSelected += _on_battle_equipment_slot_item_selected;
        commandRow.AddChild(_battle_equipment_slot_selector);

        _battle_equipment_equip_button = new Button
        {
            Name = "BattleEquipmentEquipButton",
            Text = _format_equip_button_label(false),
            CustomMinimumSize = new Vector2(148, 30),
        };
        _battle_equipment_equip_button.ThemeTypeVariation = "ChroniclePrimary";
        _battle_equipment_equip_button.Pressed += _on_battle_equipment_equip_pressed;
        commandRow.AddChild(_battle_equipment_equip_button);

        _battle_equipment_status_label = new Label
        {
            Name = "BattleEquipmentStatusLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _style_header_label(_battle_equipment_status_label, 12, BattleUiTheme.TEXT_SECONDARY());
        content.AddChild(_battle_equipment_status_label);
    }

    private PanelContainer _create_battle_equipment_compare_panel()
    {
        var panel = new PanelContainer
        {
            Name = "BattleEquipmentComparePanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        panel.AddThemeStyleboxOverride(
            "panel",
            new StyleBoxFlat
            {
                BgColor = new Color(0.018f, 0.023f, 0.03f, 0.55f),
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
                BorderColor = new Color(0.56f, 0.46f, 0.31f, 0.35f),
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4,
                ContentMarginLeft = 10,
                ContentMarginRight = 10,
                ContentMarginTop = 8,
                ContentMarginBottom = 8,
            }
        );

        var row = new HBoxContainer
        {
            Name = "BattleEquipmentCompareRow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        row.AddThemeConstantOverride("separation", 10);
        panel.AddChild(row);

        row.AddChild(
            _create_battle_equipment_compare_column(
                "CurrentSlotCompareColumn",
                "当前槽位对比",
                out _battle_equipment_compare_current_icon,
                out _battle_equipment_compare_current_label
            )
        );
        row.AddChild(
            new VSeparator
            {
                Name = "BattleEquipmentCompareSeparator",
                SizeFlagsVertical = SizeFlags.ExpandFill,
            }
        );
        row.AddChild(
            _create_battle_equipment_compare_column(
                "CandidateCompareColumn",
                "拟换上装备",
                out _battle_equipment_compare_candidate_icon,
                out _battle_equipment_compare_candidate_label
            )
        );
        return panel;
    }

    private static Control _create_battle_equipment_compare_column(
        string name,
        string headingText,
        out TextureRect iconRect,
        out Label bodyLabel
    )
    {
        var column = new VBoxContainer
        {
            Name = name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        column.AddThemeConstantOverride("separation", 4);

        var heading = new Label { Text = headingText };
        heading.AddThemeFontSizeOverride("font_size", 11);
        heading.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_ACCENT());
        column.AddChild(heading);

        var contentRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        contentRow.AddThemeConstantOverride("separation", 8);
        column.AddChild(contentRow);

        iconRect = new TextureRect
        {
            Name = $"{name}Icon",
            CustomMinimumSize = BATTLE_EQUIPMENT_COMPARE_ICON_SIZE,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        contentRow.AddChild(iconRect);

        bodyLabel = new Label
        {
            Name = $"{name}Label",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        bodyLabel.AddThemeFontSizeOverride("font_size", 12);
        bodyLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        contentRow.AddChild(bodyLabel);
        return column;
    }

    private void _on_battle_equipment_shade_gui_input(InputEvent @event)
    {
        if (!IsBattleEquipmentPanelOpen)
            return;
        if (
            @event is InputEventMouseButton
            {
                Pressed: true,
                ButtonIndex: MouseButton.Left
            }
        )
        {
            _battle_equipment_shade?.AcceptEvent();
            _close_battle_equipment_panel();
        }
    }

    private void _on_battle_equipment_overlay_visibility_changed()
    {
        if (_battle_equipment_modal_canvas != null
            && GodotObject.IsInstanceValid(_battle_equipment_modal_canvas)
            && _battle_equipment_overlay != null
            && GodotObject.IsInstanceValid(_battle_equipment_overlay))
        {
            _battle_equipment_modal_canvas.Visible = _battle_equipment_overlay.IsVisibleInTree();
        }
    }

    private void _on_battle_equipment_backpack_item_selected(long index) =>
        _on_battle_equipment_backpack_selected((int)index);

    private void _on_battle_equipment_slot_item_selected(long index) =>
        _on_battle_equipment_slot_selected((int)index);

    private void UnbindBattleEquipmentControls()
    {
        if (_battle_equipment_signals_bound)
        {
            _battle_equipment_signals_bound = false;
            if (_battle_equipment_button != null && GodotObject.IsInstanceValid(_battle_equipment_button))
                _battle_equipment_button.Pressed -= _open_battle_equipment_panel;
            if (_battle_equipment_overlay != null && GodotObject.IsInstanceValid(_battle_equipment_overlay))
            {
                _battle_equipment_overlay.TreeExiting -= _on_battle_equipment_overlay_tree_exiting;
                _battle_equipment_overlay.VisibilityChanged -= _on_battle_equipment_overlay_visibility_changed;
            }
            if (_battle_equipment_shade != null && GodotObject.IsInstanceValid(_battle_equipment_shade))
                _battle_equipment_shade.GuiInput -= _on_battle_equipment_shade_gui_input;
            if (_battle_equipment_close_button != null && GodotObject.IsInstanceValid(_battle_equipment_close_button))
                _battle_equipment_close_button.Pressed -= _close_battle_equipment_panel;
            if (_battle_equipment_equip_button != null && GodotObject.IsInstanceValid(_battle_equipment_equip_button))
                _battle_equipment_equip_button.Pressed -= _on_battle_equipment_equip_pressed;
            if (_battle_equipment_backpack_list != null && GodotObject.IsInstanceValid(_battle_equipment_backpack_list))
                _battle_equipment_backpack_list.ItemSelected -= _on_battle_equipment_backpack_item_selected;
            if (_battle_equipment_slot_selector != null && GodotObject.IsInstanceValid(_battle_equipment_slot_selector))
                _battle_equipment_slot_selector.ItemSelected -= _on_battle_equipment_slot_item_selected;
        }
        _clear_pending_battle_equipment_action();
        _clear_battle_equipment_borrowed_icons();
        _battle_equipment_modal_canvas = null;
        _battle_equipment_shade = null;
        _battle_equipment_compare_panel = null;
        _battle_equipment_compare_current_icon = null;
        _battle_equipment_compare_current_label = null;
        _battle_equipment_compare_candidate_icon = null;
        _battle_equipment_compare_candidate_label = null;
    }

    private void _on_battle_equipment_overlay_tree_exiting()
    {
        UnbindBattleEquipmentControls();
    }

    private static void _set_control_full_rect(Control control)
    {
        control.LayoutMode = 1;
        control.SetAnchorsPreset(LayoutPreset.FullRect);
        control.OffsetLeft = 0.0f;
        control.OffsetTop = 0.0f;
        control.OffsetRight = 0.0f;
        control.OffsetBottom = 0.0f;
        control.GrowHorizontal = GrowDirection.Both;
        control.GrowVertical = GrowDirection.Both;
    }

    private PanelContainer _create_equipment_section_panel(string section_name)
    {
        var panel = new PanelContainer
        {
            Name = section_name,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.024f, 0.03f, 0.037f, 0.35f),
            BorderWidthTop = 1,
            BorderColor = new Color(0.56f, 0.46f, 0.31f, 0.3f),
            ContentMarginLeft = 12, ContentMarginRight = 12,
            ContentMarginTop = 14, ContentMarginBottom = 10,
        });
        return panel;
    }

    private VBoxContainer _create_equipment_section_layout(PanelContainer panel)
    {
        var layout = new VBoxContainer
        {
            Name = $"{panel.Name}Layout",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        layout.AddThemeConstantOverride("separation", 7);
        panel.AddChild(layout);
        return layout;
    }

    private Label _create_equipment_section_title(string title)
    {
        var label = new Label { Text = title };
        label.ThemeTypeVariation = "ChronicleSection";
        return label;
    }

    public void _open_battle_equipment_panel()
    {
        if (_battle_equipment_overlay == null)
            return;
        if (_battleEquipmentSnapshot == null)
            return;
        string presentationBlock = _get_battle_equipment_presentation_block_reason();
        if (!string.IsNullOrEmpty(presentationBlock))
        {
            _clear_pending_battle_equipment_action();
            _refresh_battle_equipment_open_button();
            return;
        }
        _clear_pending_battle_equipment_action();
        _battle_equipment_feedback_text = "";
        _battle_equipment_overlay.Visible = true;
        _refresh_battle_equipment_ui();
    }

    public void _close_battle_equipment_panel()
    {
        _clear_pending_battle_equipment_action();
        _battle_equipment_feedback_text = "";
        _clear_battle_equipment_borrowed_icons();
        if (_battle_equipment_slot_list != null && GodotObject.IsInstanceValid(_battle_equipment_slot_list))
            _clear_container(_battle_equipment_slot_list);
        if (_battle_equipment_overlay == null)
            return;
        _battle_equipment_overlay.Visible = false;
    }

    private void _refresh_battle_equipment_open_button()
    {
        if (_battle_equipment_button == null)
            return;
        string presentationBlock = _get_battle_equipment_presentation_block_reason();
        bool hasSnapshot = _battleEquipmentSnapshot != null;
        bool canOpen = hasSnapshot && string.IsNullOrEmpty(presentationBlock);
        _battle_equipment_button.Disabled = !canOpen;
        if (!hasSnapshot)
            _battle_equipment_button.TooltipText = "等待战斗数据。";
        else if (!string.IsNullOrEmpty(presentationBlock))
            _battle_equipment_button.TooltipText = presentationBlock;
        else
            _battle_equipment_button.TooltipText = "打开队伍随身背包，更换当前成员的装备。";
    }

    private void _refresh_battle_equipment_ui()
    {
        _refresh_battle_equipment_open_button();
        string snapshotSignature = _build_battle_equipment_snapshot_signature(_battleEquipmentSnapshot);
        if (snapshotSignature != _last_battle_equipment_snapshot_signature)
        {
            _last_battle_equipment_snapshot_signature = snapshotSignature;
            _clear_pending_battle_equipment_action();
        }
        string disabledReason = _get_battle_equipment_panel_disabled_reason();
        if (!string.IsNullOrEmpty(disabledReason))
            _clear_pending_battle_equipment_action();
        if (_battle_equipment_overlay == null || !_battle_equipment_overlay.Visible)
            return;

        BattleHudEquipmentPanelSnapshot battleEquipmentSnapshot = _battleEquipmentSnapshot;
        _battle_equipment_title_label.Text =
            !string.IsNullOrEmpty(battleEquipmentSnapshot?.Title)
                ? battleEquipmentSnapshot.Title
                : "队伍随身背包";
        _battle_equipment_meta_label.Text =
            !string.IsNullOrEmpty(battleEquipmentSnapshot?.Meta)
                ? battleEquipmentSnapshot.Meta
                : "战中不展示或访问据点共享仓库入口。";
        _battle_equipment_summary_label.Text = battleEquipmentSnapshot?.SummaryText ?? "";
        _refresh_battle_equipment_status_label(disabledReason);
        _rebuild_battle_equipment_slot_rows();
        _rebuild_battle_equipment_backpack_list();
        _refresh_battle_equipment_backpack_details();
    }

    private void _refresh_battle_equipment_status_label(string disabledReason = null)
    {
        if (_battle_equipment_status_label == null)
            return;
        string effectiveDisabledReason = disabledReason ?? _get_battle_equipment_panel_disabled_reason();
        if (!string.IsNullOrEmpty(_battle_equipment_feedback_text))
            _battle_equipment_status_label.Text = _battle_equipment_feedback_text;
        else if (!string.IsNullOrEmpty(effectiveDisabledReason))
            _battle_equipment_status_label.Text = effectiveDisabledReason;
        else
            _battle_equipment_status_label.Text =
                $"选择队伍随身背包中的装备，装备到当前行动单位（换装消耗 {_get_battle_equipment_ap_cost()} AP，需二次点击确认）。";
    }

    private string _get_battle_equipment_presentation_block_reason()
    {
        if (IsLoadingBattle())
            return BATTLE_EQUIPMENT_LOADING_TEXT;
        if (IsPresentationBusy)
            return BATTLE_EQUIPMENT_PRESENTATION_BUSY_TEXT;
        return "";
    }

    private string _get_battle_equipment_panel_disabled_reason()
    {
        string presentationBlock = _get_battle_equipment_presentation_block_reason();
        if (!string.IsNullOrEmpty(presentationBlock))
            return presentationBlock;
        if (_battleEquipmentSnapshot == null)
            return "战斗装备数据尚未就绪。";
        if (_battleEquipmentSnapshot.CanChangeEquipment)
            return "";
        return !string.IsNullOrEmpty(_battleEquipmentSnapshot.DisabledReason)
            ? _battleEquipmentSnapshot.DisabledReason
            : "当前不能换装。";
    }

    private int _get_battle_equipment_ap_cost() =>
        _battleEquipmentSnapshot != null && _battleEquipmentSnapshot.ApCost > 0
            ? _battleEquipmentSnapshot.ApCost
            : BattleHudEquipmentPanelProjector.ChangeEquipmentApCost;

    private string _format_equip_button_label(bool isConfirming)
    {
        int apCost = _get_battle_equipment_ap_cost();
        return isConfirming ? $"确认装备 (-{apCost} AP)" : $"装备 (-{apCost} AP)";
    }

    private string _format_unequip_button_label(bool isConfirming)
    {
        int apCost = _get_battle_equipment_ap_cost();
        return isConfirming ? $"确认卸下 (-{apCost} AP)" : $"卸下 (-{apCost} AP)";
    }

    private void _clear_pending_battle_equipment_action() =>
        _pending_battle_equipment_action = BattleEquipmentPendingAction.None;

    private bool _is_pending_equip_action(BattleHudBackpackEntrySnapshot entry, StringName slotId)
    {
        if (
            entry == null
            || _pending_battle_equipment_action.Kind != BattleEquipmentPendingActionKind.Equip
        )
            return false;
        return _pending_battle_equipment_action.SlotId == NormalizeStringName(slotId)
            && _pending_battle_equipment_action.ItemId == new StringName(entry.ItemId)
            && _pending_battle_equipment_action.InstanceId == new StringName(entry.InstanceId);
    }

    private bool _is_pending_unequip_action(StringName slotId, StringName instanceId)
    {
        if (_pending_battle_equipment_action.Kind != BattleEquipmentPendingActionKind.Unequip)
            return false;
        return _pending_battle_equipment_action.SlotId == NormalizeStringName(slotId)
            && _pending_battle_equipment_action.InstanceId == NormalizeStringName(instanceId);
    }

    private void _rebuild_battle_equipment_slot_rows()
    {
        if (_battle_equipment_slot_list == null)
            return;
        _clear_battle_equipment_slot_icon_bindings();
        _clear_container(_battle_equipment_slot_list);
        IReadOnlyList<BattleHudEquipmentSlotSnapshot> slots =
            _battleEquipmentSnapshot?.Slots ?? Array.Empty<BattleHudEquipmentSlotSnapshot>();
        if (slots.Count == 0)
        {
            var emptyLabel = new Label
            {
                Text = BATTLE_EQUIPMENT_EMPTY_SLOTS_TEXT,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            emptyLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_MUTED());
            _battle_equipment_slot_list.AddChild(emptyLabel);
            return;
        }
        foreach (BattleHudEquipmentSlotSnapshot slot in slots)
        {
            _battle_equipment_slot_list.AddChild(_create_battle_equipment_slot_row(slot));
        }
    }

    private Control _create_battle_equipment_slot_row(BattleHudEquipmentSlotSnapshot slot)
    {
        var row = new PanelContainer
        {
            Name = "BattleEquipmentSlotRow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        row.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0, 0, 0, 0),
            BorderWidthBottom = 1,
            BorderColor = new Color(0.56f, 0.46f, 0.31f, 0.22f),
        });

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_top", 6);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        row.AddChild(margin);

        var layout = new HBoxContainer();
        layout.AddThemeConstantOverride("separation", 8);
        margin.AddChild(layout);

        Texture2D slotIcon = slot?.IsFilled == true
            ? _resolve_battle_equipment_icon(slot.Icon)
            : null;
        if (slotIcon != null)
        {
            var iconRect = new TextureRect
            {
                Name = "SlotItemIcon",
                Texture = slotIcon,
                CustomMinimumSize = BATTLE_EQUIPMENT_SLOT_ICON_SIZE,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _battle_equipment_slot_icon_nodes.Add(iconRect);
            layout.AddChild(iconRect);
        }

        var textStack = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        textStack.AddThemeConstantOverride("separation", 2);
        layout.AddChild(textStack);

        var title = new Label
        {
            Text =
                $"{(!string.IsNullOrEmpty(slot?.SlotLabel) ? slot.SlotLabel : "槽位")}：{(!string.IsNullOrEmpty(slot?.ItemDisplayName) ? slot.ItemDisplayName : "空")}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        title.AddThemeFontSizeOverride("font_size", 12);
        title.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        textStack.AddChild(title);

        var detail = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        var detailLines = new List<string>();
        string instanceId = slot?.InstanceId ?? "";
        if (string.IsNullOrEmpty(instanceId))
            detailLines.Add("未装备");
        else
            detailLines.Add("已装备");
        IReadOnlyList<string> occupiedLabels =
            slot?.OccupiedSlotLabels ?? Array.Empty<string>();
        if (occupiedLabels.Count > 0)
            detailLines.Add($"占用 {string.Join("、", occupiedLabels)}");
        string disabledReason = slot?.DisabledReason ?? "";
        if (!string.IsNullOrEmpty(disabledReason))
            detailLines.Add(disabledReason);
        detail.Text = string.Join("  |  ", detailLines);
        detail.AddThemeFontSizeOverride("font_size", 11);
        detail.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_MUTED());
        textStack.AddChild(detail);

        StringName entrySlotId = new(slot?.EntrySlotId ?? "");
        StringName slotInstanceId = new(instanceId);
        string panelDisabledReason = _get_battle_equipment_panel_disabled_reason();
        bool canUnequip =
            string.IsNullOrEmpty(panelDisabledReason)
            && slot?.CanUnequip == true
            && !string.IsNullOrEmpty(instanceId);
        bool isConfirmingUnequip =
            canUnequip && _is_pending_unequip_action(entrySlotId, slotInstanceId);
        var button = new Button
        {
            Name = "BattleEquipmentUnequipButton",
            Text = _format_unequip_button_label(isConfirmingUnequip),
            CustomMinimumSize = new Vector2(118, 28),
        };
        button.ThemeTypeVariation = isConfirmingUnequip ? "ChroniclePrimary" : "ChronicleQuiet";
        button.Disabled = !canUnequip;
        int apCost = _get_battle_equipment_ap_cost();
        button.TooltipText = canUnequip
            ? (
                isConfirmingUnequip
                    ? $"再次点击确认卸下该装备（消耗 {apCost} AP）。"
                    : $"卸下该装备将消耗 {apCost} AP（需二次点击确认）。"
            )
            : _resolve_unequip_disabled_reason(slot, panelDisabledReason);
        button.Pressed += () => _on_battle_equipment_unequip_pressed(entrySlotId, slotInstanceId);
        layout.AddChild(button);
        return row;
    }

    private string _resolve_unequip_disabled_reason(
        BattleHudEquipmentSlotSnapshot slot,
        string panel_disabled_reason
    )
    {
        if (!string.IsNullOrEmpty(panel_disabled_reason))
            return panel_disabled_reason;
        string disabledReason = slot?.DisabledReason ?? "";
        if (!string.IsNullOrEmpty(disabledReason))
            return disabledReason;
        if (string.IsNullOrEmpty(slot?.InstanceId))
            return "该槽位没有可卸下的装备。";
        return "只能从装备入口槽卸下。";
    }

    private void _rebuild_battle_equipment_backpack_list()
    {
        if (_battle_equipment_backpack_list == null)
            return;
        StringName previousSelection = _selected_backpack_instance_id;
        _battle_equipment_backpack_list.Clear();
        _battleEquipmentBackpackEntriesByIndex.Clear();
        IReadOnlyList<BattleHudBackpackEntrySnapshot> entries =
            _battleEquipmentSnapshot?.BackpackEntries
            ?? Array.Empty<BattleHudBackpackEntrySnapshot>();
        if (entries.Count == 0)
        {
            _battle_equipment_backpack_list.AddItem(BATTLE_EQUIPMENT_EMPTY_TEXT);
            _battle_equipment_backpack_list.SetItemDisabled(0, true);
            _selected_backpack_instance_id = "";
            _selected_backpack_slot_id = "";
            return;
        }
        int selectedIndex = -1;
        int firstIndex = -1;
        foreach (BattleHudBackpackEntrySnapshot entry in entries)
        {
            string itemStatus = entry.CanEquip ? "可装备" : "不可用";
            Texture2D icon = _resolve_battle_equipment_icon(entry.Icon);
            int itemIndex = _battle_equipment_backpack_list.AddItem(
                $"{entry.DisplayName}  ·  {itemStatus}",
                icon
            );
            _battleEquipmentBackpackEntriesByIndex.Add(entry);
            _battle_equipment_backpack_list.SetItemTooltipEnabled(itemIndex, true);
            _battle_equipment_backpack_list.SetItemTooltip(
                itemIndex,
                _build_backpack_entry_tooltip(entry)
            );
            if (firstIndex < 0)
                firstIndex = itemIndex;
            if (new StringName(entry.InstanceId) == previousSelection)
                selectedIndex = itemIndex;
        }
        if (selectedIndex < 0)
            selectedIndex = firstIndex;
        if (selectedIndex >= 0)
        {
            _battle_equipment_backpack_list.Select(selectedIndex);
            BattleHudBackpackEntrySnapshot selectedEntry =
                _get_backpack_entry_at_index(selectedIndex);
            _selected_backpack_instance_id = new StringName(selectedEntry?.InstanceId ?? "");
            _sync_selected_backpack_slot(selectedEntry);
        }
    }

    private string _build_backpack_entry_tooltip(BattleHudBackpackEntrySnapshot entry)
    {
        var lines = new List<string>
        {
            entry?.DisplayName ?? "",
        };
        if (!string.IsNullOrEmpty(entry?.ItemSummary))
            lines.Add(entry.ItemSummary);
        lines.Add(BATTLE_EQUIPMENT_SOURCE_HINT);
        IReadOnlyList<string> allowedLabels =
            entry?.AllowedSlotLabels ?? Array.Empty<string>();
        if (allowedLabels.Count > 0)
            lines.Add($"可装备槽位：{string.Join("、", allowedLabels)}");
        if (entry != null && entry.SlotLegalities.Count > 1)
        {
            for (int index = 0; index < entry.AllowedSlotIds.Count; index++)
            {
                string slotId = entry.AllowedSlotIds[index];
                string slotLabel = index < allowedLabels.Count ? allowedLabels[index] : slotId;
                if (!entry.CanEquipInSlot(slotId))
                    lines.Add($"{slotLabel}不可用：{entry.GetDisabledReasonForSlot(slotId)}");
            }
        }
        else
        {
            string disabledReason = entry?.DisabledReason ?? "";
            if (!string.IsNullOrEmpty(disabledReason))
                lines.Add($"不可用：{disabledReason}");
        }
        return string.Join("\n", lines);
    }

    public void _on_battle_equipment_backpack_selected(int index)
    {
        bool hadPendingUnequip =
            _pending_battle_equipment_action.Kind == BattleEquipmentPendingActionKind.Unequip;
        _clear_pending_battle_equipment_action();
        _battle_equipment_feedback_text = "";
        BattleHudBackpackEntrySnapshot entry = _get_backpack_entry_at_index(index);
        if (entry == null)
        {
            _selected_backpack_instance_id = "";
            _selected_backpack_slot_id = "";
        }
        else
        {
            _selected_backpack_instance_id = new StringName(entry.InstanceId);
            _sync_selected_backpack_slot(entry);
        }
        if (hadPendingUnequip)
            _rebuild_battle_equipment_slot_rows();
        _refresh_battle_equipment_backpack_details();
        _refresh_battle_equipment_status_label();
    }

    public void _on_battle_equipment_slot_selected(int index)
    {
        if (
            _battle_equipment_slot_selector == null
            || index < 0
            || index >= _battle_equipment_slot_ids_by_index.Count
        )
            return;
        bool hadPendingUnequip =
            _pending_battle_equipment_action.Kind == BattleEquipmentPendingActionKind.Unequip;
        _clear_pending_battle_equipment_action();
        _battle_equipment_feedback_text = "";
        _selected_backpack_slot_id = _battle_equipment_slot_ids_by_index[index];
        if (hadPendingUnequip)
            _rebuild_battle_equipment_slot_rows();
        _refresh_battle_equipment_backpack_details();
        _refresh_battle_equipment_status_label();
    }

    private void _refresh_battle_equipment_backpack_details()
    {
        if (
            _battle_equipment_details_label == null
            || _battle_equipment_slot_selector == null
            || _battle_equipment_equip_button == null
        )
            return;
        BattleHudBackpackEntrySnapshot entry = _get_selected_backpack_entry();
        _battle_equipment_slot_selector.Clear();
        _battle_equipment_slot_ids_by_index.Clear();
        if (entry == null)
        {
            _clear_battle_equipment_compare_icons();
            if (_battle_equipment_compare_current_label != null)
                _battle_equipment_compare_current_label.Text = "当前槽位：无";
            if (_battle_equipment_compare_candidate_label != null)
                _battle_equipment_compare_candidate_label.Text = BATTLE_EQUIPMENT_EMPTY_TEXT;
            _battle_equipment_details_label.Text =
                BATTLE_EQUIPMENT_EMPTY_TEXT + "\n" + BATTLE_EQUIPMENT_SOURCE_HINT;
            _battle_equipment_slot_selector.Disabled = true;
            _battle_equipment_equip_button.Text = _format_equip_button_label(false);
            _battle_equipment_equip_button.Disabled = true;
            _battle_equipment_equip_button.TooltipText = "请选择队伍随身背包中的装备。";
            return;
        }

        _sync_selected_backpack_slot(entry);
        IReadOnlyList<string> allowedSlotIds = entry.AllowedSlotIds;
        IReadOnlyList<string> allowedSlotLabels = entry.AllowedSlotLabels;
        int selectedIndex = -1;
        for (int index = 0; index < allowedSlotIds.Count; index++)
        {
            string slotId = allowedSlotIds[index];
            string slotLabel = index < allowedSlotLabels.Count ? allowedSlotLabels[index] : slotId;
            bool slotAllowed = entry.CanEquipInSlot(slotId);
            string selectorLabel = slotAllowed ? slotLabel : $"{slotLabel}（不可用）";
            _battle_equipment_slot_selector.AddItem(selectorLabel);
            _battle_equipment_slot_ids_by_index.Add(new StringName(slotId));
            if (new StringName(slotId) == _selected_backpack_slot_id)
                selectedIndex = index;
        }
        if (selectedIndex >= 0)
            _battle_equipment_slot_selector.Select(selectedIndex);
        _battle_equipment_slot_selector.Disabled = allowedSlotIds.Count == 0;

        string disabledReason = _get_equip_disabled_reason(entry);
        bool canEquipNow = string.IsNullOrEmpty(disabledReason);
        bool isConfirmingEquip =
            canEquipNow && _is_pending_equip_action(entry, _selected_backpack_slot_id);
        int apCost = _get_battle_equipment_ap_cost();
        string selectedSlotLabel = _resolve_slot_display_label(_selected_backpack_slot_id, entry);

        _refresh_battle_equipment_compare_panel(entry, selectedSlotLabel, isConfirmingEquip);

        var detailLines = new List<string>
        {
            $"{entry.DisplayName}  |  可装备槽位：{(allowedSlotLabels.Count > 0 ? string.Join("、", allowedSlotLabels) : "无")}",
            !string.IsNullOrEmpty(entry.Description) ? entry.Description : "暂无说明。",
        };
        if (!canEquipNow)
            detailLines.Add($"当前槽位【{selectedSlotLabel}】不可用：{disabledReason}");
        else if (isConfirmingEquip)
            detailLines.Add($"待确认：再次点击“{_format_equip_button_label(true)}”将替换【{selectedSlotLabel}】并消耗 {apCost} AP。");
        else
            detailLines.Add(BATTLE_EQUIPMENT_SOURCE_HINT);

        _battle_equipment_details_label.Text = string.Join("\n", detailLines);
        _battle_equipment_equip_button.Text = _format_equip_button_label(isConfirmingEquip);
        _battle_equipment_equip_button.Disabled = !canEquipNow;
        _battle_equipment_equip_button.TooltipText = canEquipNow
            ? (
                isConfirmingEquip
                    ? $"再次点击确认将 {entry.DisplayName} 装备至【{selectedSlotLabel}】（消耗 {apCost} AP）。"
                    : $"将 {entry.DisplayName} 装备至【{selectedSlotLabel}】将消耗 {apCost} AP（需二次点击确认）。"
            )
            : disabledReason;
    }

    private void _refresh_battle_equipment_compare_panel(
        BattleHudBackpackEntrySnapshot entry,
        string selectedSlotLabel,
        bool isConfirmingEquip
    )
    {
        if (
            _battle_equipment_compare_current_label == null
            || _battle_equipment_compare_candidate_label == null
        )
            return;

        string selectedSlotId = _selected_backpack_slot_id.ToString();
        BattleHudEquipmentSlotSnapshot currentSlot = _find_equipment_slot_snapshot(selectedSlotId);
        Texture2D currentIcon = currentSlot?.IsFilled == true
            ? _resolve_battle_equipment_icon(currentSlot.Icon)
            : null;
        _set_compare_icon(_battle_equipment_compare_current_icon, currentIcon);

        var currentLines = new List<string>();
        if (currentSlot == null || !currentSlot.IsFilled)
        {
            currentLines.Add($"当前槽位【{selectedSlotLabel}】：空");
        }
        else
        {
            string entryQualifier =
                !currentSlot.IsEntrySlot && !string.IsNullOrEmpty(currentSlot.EntrySlotId)
                    ? $"（由{_resolve_slot_display_label(new StringName(currentSlot.EntrySlotId), null)}占用）"
                    : "";
            currentLines.Add(
                $"当前槽位【{selectedSlotLabel}】{entryQualifier}：{currentSlot.ItemDisplayName}"
            );
            currentLines.Add(
                !string.IsNullOrEmpty(currentSlot.ItemSummary)
                    ? currentSlot.ItemSummary
                    : "已装备"
            );
        }

        IReadOnlyList<string> candidateOccupiedSlots = _get_candidate_occupied_slot_ids(
            entry,
            selectedSlotId
        );
        var extraReplacedSlots = new List<string>();
        foreach (string occupiedSlotId in candidateOccupiedSlots)
        {
            if (string.Equals(occupiedSlotId, selectedSlotId, StringComparison.Ordinal))
                continue;
            BattleHudEquipmentSlotSnapshot extraSlot = _find_equipment_slot_snapshot(occupiedSlotId);
            if (
                extraSlot?.IsFilled == true
                && !string.Equals(extraSlot.InstanceId, currentSlot?.InstanceId, StringComparison.Ordinal)
            )
            {
                extraReplacedSlots.Add($"【{extraSlot.SlotLabel}】{extraSlot.ItemDisplayName}");
            }
        }
        if (extraReplacedSlots.Count > 0)
            currentLines.Add($"同时替换：{string.Join("、", extraReplacedSlots)}");
        _battle_equipment_compare_current_label.Text = string.Join("\n", currentLines);

        Texture2D candidateIcon = _resolve_battle_equipment_icon(entry.Icon);
        _set_compare_icon(_battle_equipment_compare_candidate_icon, candidateIcon);

        var candidateLines = new List<string>
        {
            $"{entry.DisplayName} → 【{selectedSlotLabel}】",
            !string.IsNullOrEmpty(entry.ItemSummary)
                ? entry.ItemSummary
                : (!string.IsNullOrEmpty(entry.Description) ? entry.Description : "暂无说明。"),
        };
        if (candidateOccupiedSlots.Count > 1)
        {
            var occupiedLabels = candidateOccupiedSlots
                .Select(slotId => _resolve_slot_display_label(new StringName(slotId), entry))
                .ToArray();
            candidateLines.Add($"占用槽位：{string.Join("、", occupiedLabels)}");
        }
        if (isConfirmingEquip)
            candidateLines.Add($"请再次点击确认装备（-{_get_battle_equipment_ap_cost()} AP）。");
        _battle_equipment_compare_candidate_label.Text = string.Join("\n", candidateLines);
    }

    private static IReadOnlyList<string> _get_candidate_occupied_slot_ids(
        BattleHudBackpackEntrySnapshot entry,
        string selectedSlotId
    )
    {
        if (entry == null)
            return Array.Empty<string>();
        if (
            entry.TryGetSlotLegality(selectedSlotId, out BattleHudBackpackSlotLegalitySnapshot legality)
            && legality.OccupiedSlotIds.Count > 0
        )
            return legality.OccupiedSlotIds;
        if (
            string.Equals(entry.DefaultSlotId, selectedSlotId, StringComparison.Ordinal)
            && entry.OccupiedSlotIdsByDefault.Count > 0
        )
            return entry.OccupiedSlotIdsByDefault;
        return string.IsNullOrEmpty(selectedSlotId)
            ? Array.Empty<string>()
            : new[] { selectedSlotId };
    }

    private BattleHudEquipmentSlotSnapshot _find_equipment_slot_snapshot(string slotId)
    {
        if (string.IsNullOrEmpty(slotId) || _battleEquipmentSnapshot?.Slots == null)
            return null;
        foreach (BattleHudEquipmentSlotSnapshot slot in _battleEquipmentSnapshot.Slots)
        {
            if (slot != null && string.Equals(slot.SlotId, slotId, StringComparison.Ordinal))
                return slot;
        }
        return null;
    }

    private string _resolve_slot_display_label(
        StringName slotId,
        BattleHudBackpackEntrySnapshot entry
    )
    {
        string slotIdText = slotId.ToString();
        if (string.IsNullOrEmpty(slotIdText))
            return "未选槽位";
        BattleHudEquipmentSlotSnapshot slotSnapshot = _find_equipment_slot_snapshot(slotIdText);
        if (slotSnapshot != null && !string.IsNullOrEmpty(slotSnapshot.SlotLabel))
            return slotSnapshot.SlotLabel;
        if (entry != null)
        {
            for (int index = 0; index < entry.AllowedSlotIds.Count; index++)
            {
                if (
                    string.Equals(entry.AllowedSlotIds[index], slotIdText, StringComparison.Ordinal)
                    && index < entry.AllowedSlotLabels.Count
                    && !string.IsNullOrEmpty(entry.AllowedSlotLabels[index])
                )
                    return entry.AllowedSlotLabels[index];
            }
        }
        string label = EquipmentRules.GetSlotLabel(slotId);
        return !string.IsNullOrEmpty(label) ? label : slotIdText;
    }

    private void _sync_selected_backpack_slot(BattleHudBackpackEntrySnapshot entry)
    {
        IReadOnlyList<string> allowedSlotIds =
            entry?.AllowedSlotIds ?? Array.Empty<string>();
        if (allowedSlotIds.Count == 0)
        {
            _selected_backpack_slot_id = "";
            return;
        }
        if (
            !StringNameIsEmpty(_selected_backpack_slot_id)
            && allowedSlotIds.Contains(_selected_backpack_slot_id.ToString())
        )
            return;
        string defaultSlot = entry?.DefaultSlotId ?? "";
        _selected_backpack_slot_id = new StringName(
            allowedSlotIds.Contains(defaultSlot) ? defaultSlot : allowedSlotIds[0]
        );
    }

    private string _get_equip_disabled_reason(BattleHudBackpackEntrySnapshot entry)
    {
        string panelDisabledReason = _get_battle_equipment_panel_disabled_reason();
        if (!string.IsNullOrEmpty(panelDisabledReason))
            return panelDisabledReason;
        if (entry == null)
            return "请选择队伍随身背包中的装备。";
        if (StringNameIsEmpty(_selected_backpack_slot_id))
            return "请选择装备槽位。";
        string selectedSlotId = _selected_backpack_slot_id.ToString();
        if (entry.TryGetSlotLegality(selectedSlotId, out BattleHudBackpackSlotLegalitySnapshot slotLegality))
        {
            if (slotLegality.CanEquip)
                return "";
            return !string.IsNullOrEmpty(slotLegality.DisabledReason)
                ? slotLegality.DisabledReason
                : BattleHudEquipmentPanelProjector.DefaultFailureMessage;
        }
        string entryDisabledReason = entry.DisabledReason ?? "";
        if (!string.IsNullOrEmpty(entryDisabledReason))
            return entryDisabledReason;
        if (!entry.CanEquip)
            return "这件装备当前无法使用。";
        return "";
    }

    private BattleHudBackpackEntrySnapshot _get_selected_backpack_entry()
    {
        if (_battle_equipment_backpack_list == null)
            return null;
        int[] selectedItems = _battle_equipment_backpack_list.GetSelectedItems();
        if (selectedItems.Length == 0)
            return null;
        return _get_backpack_entry_at_index(selectedItems[0]);
    }

    private BattleHudBackpackEntrySnapshot _get_backpack_entry_at_index(int index)
    {
        if (
            _battle_equipment_backpack_list == null
            || index < 0
            || index >= _battle_equipment_backpack_list.ItemCount
            || index >= _battleEquipmentBackpackEntriesByIndex.Count
        )
            return null;
        return _battleEquipmentBackpackEntriesByIndex[index];
    }

    public void _on_battle_equipment_equip_pressed()
    {
        string presentationBlock = _get_battle_equipment_presentation_block_reason();
        if (!string.IsNullOrEmpty(presentationBlock))
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback(presentationBlock);
            return;
        }
        BattleHudBackpackEntrySnapshot entry = _get_selected_backpack_entry();
        if (entry == null)
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback("请选择队伍随身背包中的装备。");
            return;
        }
        string disabledReason = _get_equip_disabled_reason(entry);
        if (!string.IsNullOrEmpty(disabledReason))
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback(disabledReason);
            return;
        }
        StringName activeUnitId = new(_battleEquipmentSnapshot?.ActiveUnitId ?? "");
        if (StringNameIsEmpty(activeUnitId))
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback("当前没有可换装单位。");
            return;
        }
        StringName targetSlotId = NormalizeStringName(_selected_backpack_slot_id);
        StringName itemId = new(entry.ItemId);
        StringName instanceId = new(entry.InstanceId);
        var requestedAction = new BattleEquipmentPendingAction(
            BattleEquipmentPendingActionKind.Equip,
            targetSlotId,
            itemId,
            instanceId
        );
        if (_pending_battle_equipment_action != requestedAction)
        {
            _pending_battle_equipment_action = requestedAction;
            string slotLabel = _resolve_slot_display_label(targetSlotId, entry);
            int apCost = _get_battle_equipment_ap_cost();
            _set_battle_equipment_feedback(
                $"请再次点击“{_format_equip_button_label(true)}”将 {entry.DisplayName} 装备至【{slotLabel}】（将消耗 {apCost} AP）。"
            );
            return;
        }

        _clear_pending_battle_equipment_action();
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.ChangeEquipment,
            unit_id = activeUnitId,
            target_unit_id = activeUnitId,
            EquipmentOperationKind = BattleEquipmentOperationKind.Equip,
            equipment_slot_id = targetSlotId,
            equipment_item_id = itemId,
            equipment_instance_id = instanceId,
        };
        EmitSignal(
            SignalName.battle_equipment_equip_requested,
            targetSlotId,
            itemId,
            instanceId
        );
        _submit_battle_equipment_command(command);
    }

    public void _on_battle_equipment_unequip_pressed(StringName slot_id, StringName instance_id)
    {
        string presentationBlock = _get_battle_equipment_presentation_block_reason();
        if (!string.IsNullOrEmpty(presentationBlock))
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback(presentationBlock);
            return;
        }
        string panelDisabledReason = _get_battle_equipment_panel_disabled_reason();
        if (!string.IsNullOrEmpty(panelDisabledReason))
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback(panelDisabledReason);
            return;
        }
        StringName activeUnitId = new(_battleEquipmentSnapshot?.ActiveUnitId ?? "");
        if (StringNameIsEmpty(activeUnitId))
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback("当前没有可换装单位。");
            return;
        }
        StringName normalizedSlotId = NormalizeStringName(slot_id);
        StringName normalizedInstanceId = NormalizeStringName(instance_id);
        if (StringNameIsEmpty(normalizedSlotId) || StringNameIsEmpty(normalizedInstanceId))
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback("该槽位没有可卸下的装备。");
            return;
        }
        BattleHudEquipmentSlotSnapshot slotSnapshot = _find_equipment_slot_snapshot(
            normalizedSlotId.ToString()
        );
        if (slotSnapshot != null && !slotSnapshot.CanUnequip)
        {
            _clear_pending_battle_equipment_action();
            _set_battle_equipment_feedback(
                _resolve_unequip_disabled_reason(slotSnapshot, panelDisabledReason)
            );
            return;
        }

        var requestedAction = new BattleEquipmentPendingAction(
            BattleEquipmentPendingActionKind.Unequip,
            normalizedSlotId,
            new StringName(""),
            normalizedInstanceId
        );
        if (_pending_battle_equipment_action != requestedAction)
        {
            _pending_battle_equipment_action = requestedAction;
            string slotLabel = _resolve_slot_display_label(normalizedSlotId, null);
            string itemName = !string.IsNullOrEmpty(slotSnapshot?.ItemDisplayName)
                ? slotSnapshot.ItemDisplayName
                : "该装备";
            int apCost = _get_battle_equipment_ap_cost();
            _set_battle_equipment_feedback(
                $"请再次点击“{_format_unequip_button_label(true)}”以卸下【{slotLabel}】的 {itemName}（将消耗 {apCost} AP）。"
            );
            return;
        }

        _clear_pending_battle_equipment_action();
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.ChangeEquipment,
            unit_id = activeUnitId,
            target_unit_id = activeUnitId,
            EquipmentOperationKind = BattleEquipmentOperationKind.Unequip,
            equipment_slot_id = normalizedSlotId,
            equipment_instance_id = normalizedInstanceId,
        };
        EmitSignal(SignalName.battle_equipment_unequip_requested, normalizedSlotId, normalizedInstanceId);
        _submit_battle_equipment_command(command);
    }

    private void _submit_battle_equipment_command(BattleCommand command)
    {
        if (_runtime_proxy == null)
        {
            _set_battle_equipment_feedback(BATTLE_EQUIPMENT_COMMAND_UNAVAILABLE_TEXT);
            return;
        }
        RuntimeCommandResult result = _runtime_proxy.IssueBattleCommand(command);
        string statusText = result.Message ?? "";
        if (string.IsNullOrEmpty(statusText))
            statusText = result.Ok
                ? "换装命令已提交。"
                : BATTLE_EQUIPMENT_COMMAND_UNAVAILABLE_TEXT;
        _battle_equipment_feedback_text = statusText;
        _refresh_battle_equipment_ui();
    }

    private Texture2D _resolve_battle_equipment_icon(string iconAssetId)
    {
        if (string.IsNullOrEmpty(iconAssetId))
            return null;
        if (_battle_equipment_icon_cache.TryGetValue(iconAssetId, out Texture2D cached))
            return cached;
        Texture2D texture = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
            this,
            new StringName(iconAssetId),
            optional: true
        );
        _battle_equipment_icon_cache[iconAssetId] = texture;
        return texture;
    }

    private static void _set_compare_icon(TextureRect iconRect, Texture2D texture)
    {
        if (iconRect == null || !GodotObject.IsInstanceValid(iconRect))
            return;
        iconRect.Texture = texture;
        iconRect.Visible = texture != null;
    }

    private void _clear_battle_equipment_slot_icon_bindings()
    {
        foreach (TextureRect icon in _battle_equipment_slot_icon_nodes)
        {
            if (GodotObject.IsInstanceValid(icon))
                icon.Texture = null;
        }
        _battle_equipment_slot_icon_nodes.Clear();
    }

    private void _clear_battle_equipment_compare_icons()
    {
        _set_compare_icon(_battle_equipment_compare_current_icon, null);
        _set_compare_icon(_battle_equipment_compare_candidate_icon, null);
    }

    private void _clear_battle_equipment_borrowed_icons()
    {
        _clear_battle_equipment_slot_icon_bindings();
        _clear_battle_equipment_compare_icons();
        if (
            _battle_equipment_backpack_list != null
            && GodotObject.IsInstanceValid(_battle_equipment_backpack_list)
        )
            _battle_equipment_backpack_list.Clear();
        _battleEquipmentBackpackEntriesByIndex.Clear();
        _battle_equipment_slot_ids_by_index.Clear();
        _battle_equipment_icon_cache.Clear();
    }

    private static string _build_battle_equipment_snapshot_signature(
        BattleHudEquipmentPanelSnapshot snapshot
    )
    {
        if (snapshot == null)
            return "";
        var builder = new StringBuilder();
        builder
            .Append(snapshot.ActiveUnitId).Append('|')
            .Append(snapshot.ApCost).Append('|')
            .Append(snapshot.CanChangeEquipment ? '1' : '0').Append('|')
            .Append(snapshot.DisabledReason).Append(';');
        foreach (BattleHudEquipmentSlotSnapshot slot in snapshot.Slots)
        {
            builder
                .Append(slot.SlotId).Append(':')
                .Append(slot.ItemId).Append(':')
                .Append(slot.InstanceId).Append(':')
                .Append(slot.CanUnequip ? '1' : '0').Append(':')
                .Append(slot.DisabledReason).Append(',');
        }
        builder.Append(';');
        foreach (BattleHudBackpackEntrySnapshot entry in snapshot.BackpackEntries)
        {
            builder
                .Append(entry.InstanceId).Append(':')
                .Append(entry.ItemId).Append(':')
                .Append(entry.CanEquip ? '1' : '0').Append(':')
                .Append(entry.DisabledReason).Append('[');
            foreach (BattleHudBackpackSlotLegalitySnapshot legality in entry.SlotLegalities)
            {
                builder
                    .Append(legality.SlotId).Append('=')
                    .Append(legality.CanEquip ? '1' : '0').Append(':')
                    .Append(legality.DisabledReason).Append(',');
            }
            builder.Append("],");
        }
        return builder.ToString();
    }

    private string _resolve_encounter_display_name() =>
        _runtime_proxy?.GetActiveBattleEncounterName() ?? "";

    private void _set_battle_equipment_feedback(string message)
    {
        _battle_equipment_feedback_text = message ?? "";
        _refresh_battle_equipment_ui();
    }
}
