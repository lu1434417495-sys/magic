using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

[GlobalClass]
public partial class BattleMapPanel : Control
{
    [Signal]
    public delegate void battle_cell_clickedEventHandler(Vector2I coord);

    [Signal]
    public delegate void battle_cell_right_clickedEventHandler(Vector2I coord);

    [Signal]
    public delegate void battle_cell_hoveredEventHandler(Vector2I coord);

    [Signal]
    public delegate void battle_skill_slot_selectedEventHandler(int index);

    [Signal]
    public delegate void battle_resolve_pressedEventHandler();

    [Signal]
    public delegate void battle_cycle_variant_pressedEventHandler(int step);

    [Signal]
    public delegate void battle_clear_skill_pressedEventHandler();

    [Signal]
    public delegate void battle_equipment_spell_option_toggledEventHandler(bool enabled);

    [Signal]
    public delegate void battle_prepared_spell_option_toggledEventHandler(bool enabled);

    [Signal]
    public delegate void battle_equipment_discharge_toggledEventHandler(bool enabled);

    [Signal]
    public delegate void battle_equipment_melee_burst_segments_selectedEventHandler(int segments);

    [Signal]
    public delegate void battle_equipment_ranged_augment_mode_selectedEventHandler(int mode);

    [Signal]
    public delegate void battle_equipment_ranged_scatter_confirmedEventHandler();

    [Signal]
    public delegate void battle_equipment_equip_requestedEventHandler(
        StringName slot_id,
        StringName item_id,
        StringName instance_id
    );

    [Signal]
    public delegate void battle_equipment_unequip_requestedEventHandler(
        StringName slot_id,
        StringName instance_id
    );

    [Signal]
    public delegate void battle_loading_state_changedEventHandler(
        bool is_loading,
        float progress_value
    );

    private const float HOVER_OVERLAY_ANCHOR_OFFSET_Y = 8.0f;
    private const float HOVER_OVERLAY_EDGE_MARGIN = 6.0f;
    private const double HOVER_SCROLL_SETTLE_SECONDS = 0.15;
    private const int HOVER_SCROLL_SETTLE_HEADLESS_FRAMES = 6;
    private const string PLACEHOLDER_SKILL_SUBTITLE = "等待战斗数据";
    private static readonly Vector2I InvalidHoverCoord = new(-1, -1);

    private const float LOADING_PROGRESS_PREPARE = 12.0f;
    private const float LOADING_PROGRESS_DRAW_REQUESTED = 48.0f;
    private const float LOADING_PROGRESS_FRAME_QUEUED = 82.0f;
    private const float LOADING_PROGRESS_READY = 100.0f;
    private const float MIN_BATTLE_LOADING_DURATION_SECONDS = 0.35f;
    private const int MAX_BATTLE_RENDER_READY_FRAMES = 12;
    private const string BATTLE_BOARD_SCENE_PATH =
        "res://scenes/ui/battle_board_2d.tscn";
    private ShaderMaterial _skill_icon_grayscale_material;
    private GodotProjectionLease<ShaderMaterial> _presentationLease;

    private readonly BattleHudAdapter _hud_adapter = new();
    private readonly BattleBoardSnapshotBuilder _board_snapshot_builder = new();
    private ISkillCatalog _board_skill_catalog;
    private readonly Dictionary<string, Texture2D> _skill_icon_cache = new();
    private readonly Dictionary<StringName, Texture2D> _unit_portrait_texture_cache = new();

    private StyleBoxFlat _cached_progress_bar_bg_style;
    private readonly Dictionary<Color, StyleBoxFlat> _cached_progress_bar_fill_styles = new();
    private StyleBoxFlat _cached_portrait_frame_style;
    private StyleBoxFlat _cached_reaction_badge_active_style;
    private StyleBoxFlat _cached_reaction_badge_empty_style;
    private readonly Dictionary<Color, StyleBoxFlat> _cached_chip_styles = new();
    private readonly Dictionary<Color, StyleBoxFlat> _cached_pip_dot_styles = new();
    private readonly Dictionary<StringName, StyleBoxFlat> _cached_fate_badge_styles = new();
    private readonly Dictionary<(Color Ring, int Border), (StyleBoxFlat Normal, StyleBoxFlat Hover, StyleBoxFlat Pressed)>
        _cached_timeline_button_styles = new();
    private StyleBoxFlat _cached_skill_slot_hover_style;
    private StyleBoxFlat _cached_skill_slot_pressed_style;

    private SubViewport _map_subviewport;
    private ColorRect _battle_background_rect;
    public BattleBoard2D _battle_board;
    private StringName _revealing_battle_id = "";
    private StringName _revealed_battle_id = "";
    private int _battle_reveal_ticket;
    private float _battle_loading_progress;
    private long _battle_reveal_started_at_msec;

    private bool _has_pending_show_battle_payload;
    private BattleBoardRenderSnapshot _pending_board_snapshot;
    private BattleHudSnapshot _pending_hud_snapshot;
    private Vector2I _pending_selected_coord = Vector2I.Zero;
    private StringName _pending_selected_skill_id = "";
    private List<Vector2I> _pending_selected_skill_target_coords = new();
    private List<Vector2I> _pending_selected_skill_valid_target_coords = new();
    private List<Vector2I> _pending_effect_preview_coords = new();

    private BattleHudEquipmentPanelSnapshot _battleEquipmentSnapshot;
    private string _battle_equipment_feedback_text = "";
    private StringName _selected_backpack_instance_id = "";
    private StringName _selected_backpack_slot_id = "";
    private readonly List<BattleHudBackpackEntrySnapshot> _battleEquipmentBackpackEntriesByIndex =
        new();
    private readonly List<StringName> _battle_equipment_slot_ids_by_index = new();
    private Button _battle_equipment_button;
    private Control _battle_equipment_overlay;
    private HFlowContainer _status_badge_row;
    private PanelContainer _zoom_chip;
    private Label _zoom_value_label;
    private Button _reset_view_button;
    public Label _battle_equipment_title_label;
    public Label _battle_equipment_meta_label;
    public Label _battle_equipment_summary_label;
    public Label _battle_equipment_status_label;
    public Label barrier_status_label;
    public VBoxContainer _battle_equipment_slot_list;
    public ItemList _battle_equipment_backpack_list;
    public Label _battle_equipment_details_label;
    public OptionButton _battle_equipment_slot_selector;
    public Button _battle_equipment_equip_button;
    public Button _battle_equipment_close_button;
    private WorldMapRuntimeProxy _runtime_proxy;

    public PanelContainer map_frame;
    public SubViewportContainer map_viewport_container;
    private Control _map_viewport_host;
    public PanelContainer top_bar;
    public PanelContainer bottom_panel;
    public Label header_title_label;
    public Label objective_status_label;
    public HBoxContainer timeline_row;
    public PanelContainer round_chip;
    public Label tu_label;
    public Label ready_label;
    public PanelContainer mode_chip;
    public Label mode_value_label;
    public PanelContainer unit_card;
    public PanelContainer portrait_frame;
    public Label portrait_glyph_label;
    public Label unit_name_label;
    public Label unit_role_label;
    public ProgressBar hp_bar;
    public Label hp_value_label;
    public ProgressBar stamina_bar;
    public Label stamina_value_label;
    public ProgressBar mp_bar;
    public Label mp_value_label;
    public ProgressBar aura_bar;
    public Label aura_value_label;
    public HBoxContainer ap_dot_container;
    public Label ap_value_label;
    public VBoxContainer equipment_button_slot;
    public PanelContainer skill_panel;
    public HBoxContainer skill_header;
    public Label skill_subtitle_label;
    private BattleCastModifierStripPresenter _castModifierStripPresenter;
    private BattleTacticalGearActionPresenter _tacticalGearActionPresenter;
    private BattleHudEquipmentMeleeStatusSnapshot _equipment_melee_status =
        BattleHudEquipmentMeleeStatusSnapshot.Hidden;
    private bool _show_skill_subtitle;
    private float _log_dock_right_inset;
    private bool _log_dock_expanded;
    private bool _deferred_hud_layout_queued;
    private bool _presentation_busy_visual_active;
    private int _presentation_buffered_skill_slot_index = -1;
    private string _buffered_action_hint = "";
    private string _last_snapshot_hint_text = "";
    private string _last_snapshot_mode_text = "手动";
    public HFlowContainer fate_badge_row;
    public GridContainer skill_grid;
    public BattleHoverPreviewOverlay hover_overlay;

    // Command dock (A2): rebuilt button band + info column, created in code so the
    // enable states / signals live next to each other. See _create_command_dock.
    public Button resolve_button;
    public Button clear_skill_button;
    public Button prev_variant_button;
    public Button next_variant_button;
    public Label variant_name_label;
    public Label command_summary_label;
    public Label hint_label;
    public Label log_label;

    private Vector2I _hover_preview_coord = InvalidHoverCoord;
    private Vector2 _hover_viewport_position;
    private Vector2 _hover_overlay_anchor;
    private Vector2 _hover_overlay_last_anchor;
    private ulong _hover_overlay_last_content_revision;
    private bool _hover_overlay_layout_dirty;
    private bool _hover_source_present;
    private double _hover_exit_elapsed;
    private double _hover_settle_elapsed;
    private int _hover_settle_frames;
    private List<Vector2I> _hover_preview_valid_coords = new();
    private StringName _hover_preview_selected_skill_id = "";
    private StringName _hover_preview_selected_skill_variant_id = "";
    private BattlePreview _selected_skill_preview_cache;
    private StringName _selected_skill_preview_cache_battle_id = "";
    private Vector2I _selected_skill_preview_cache_coord = InvalidHoverCoord;
    private StringName _selected_skill_preview_cache_skill_id = "";
    private StringName _selected_skill_preview_cache_variant_id = "";

    public static Vector2I INVALID_HOVER_COORD() => InvalidHoverCoord;

    public override void _Ready()
    {
        Visible = false;
        map_frame = GetNode<PanelContainer>("%MapFrame");
        map_viewport_container = GetNode<SubViewportContainer>("%MapViewportContainer");
        _map_viewport_host = GetNode<Control>("%MapViewportHost");
        _map_viewport_host.Resized += _resize_map_viewport;
        GetViewport().SizeChanged += _resize_map_viewport;
        top_bar = GetNode<PanelContainer>("%TopBar");
        bottom_panel = GetNode<PanelContainer>("%BottomPanel");
        bottom_panel.Resized += _update_hud_layout;
        top_bar.Resized += _update_hud_layout;
        header_title_label = GetNode<Label>("%HeaderTitleLabel");
        objective_status_label = GetNode<Label>("%ObjectiveStatusLabel");
        timeline_row = GetNode<HBoxContainer>("%TimelineRow");
        round_chip = GetNode<PanelContainer>("%RoundChip");
        tu_label = GetNode<Label>("%TuLabel");
        ready_label = GetNode<Label>("%ReadyLabel");
        mode_chip = GetNode<PanelContainer>("%ModeChip");
        mode_value_label = GetNode<Label>("%ModeValueLabel");
        unit_card = GetNode<PanelContainer>("%UnitCard");
        portrait_frame = GetNode<PanelContainer>("%PortraitFrame");
        portrait_glyph_label = GetNode<Label>("%PortraitGlyphLabel");
        unit_name_label = GetNode<Label>("%UnitNameLabel");
        unit_role_label = GetNode<Label>("%UnitRoleLabel");
        hp_bar = GetNode<ProgressBar>("%HpBar");
        hp_value_label = GetNode<Label>("%HpValueLabel");
        stamina_bar = GetNode<ProgressBar>("%StaminaBar");
        stamina_value_label = GetNode<Label>("%StaminaValueLabel");
        mp_bar = GetNode<ProgressBar>("%MpBar");
        mp_value_label = GetNode<Label>("%MpValueLabel");
        aura_bar = GetNode<ProgressBar>("%AuraBar");
        aura_value_label = GetNode<Label>("%AuraValueLabel");
        ap_dot_container = GetNode<HBoxContainer>("%ApDotContainer");
        ap_value_label = GetNode<Label>("%ApValueLabel");
        equipment_button_slot = GetNode<VBoxContainer>("%EquipmentButtonSlot");
        skill_panel = GetNode<PanelContainer>("%SkillPanel");
        skill_header = GetNode<HBoxContainer>("%SkillHeader");
        skill_subtitle_label = GetNode<Label>("%SkillSubtitleLabel");
        skill_subtitle_label.MouseFilter = MouseFilterEnum.Pass;
        skill_subtitle_label.AutowrapMode = TextServer.AutowrapMode.Off;
        skill_subtitle_label.ClipText = true;
        skill_subtitle_label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        skill_subtitle_label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        _castModifierStripPresenter = new BattleCastModifierStripPresenter(
            new BattleCastModifierStripPresenter.HostCallbacks
            {
                OnSpellOptionToggled = enabled =>
                    EmitSignal(SignalName.battle_equipment_spell_option_toggled, enabled),
                OnPreparedSpellOptionToggled = enabled =>
                    EmitSignal(SignalName.battle_prepared_spell_option_toggled, enabled),
                OnDischargeToggled = enabled =>
                    EmitSignal(SignalName.battle_equipment_discharge_toggled, enabled),
                OnMeleeBurstSegmentsSelected = segments =>
                    EmitSignal(SignalName.battle_equipment_melee_burst_segments_selected, segments),
                OnRangedAugmentModeSelected = mode =>
                    EmitSignal(SignalName.battle_equipment_ranged_augment_mode_selected, (int)mode),
                OnRangedScatterConfirmed = () =>
                    EmitSignal(SignalName.battle_equipment_ranged_scatter_confirmed),
                OnHuntCaptureModeSelected = mode =>
                    EmitSignal(SignalName.battle_hunt_capture_mode_selected, mode),
                OnInsightTargetSelected = target =>
                {
                    if (_runtime_proxy == null || _runtime_proxy.IsModalWindowOpen())
                        return;
                    _runtime_proxy.CommandBattleSetInsightTarget(target);
                },
                OnSkillHeaderVisibilityChanged = UpdateSkillHeaderVisibility,
                OnHudLayoutNeeded = _update_hud_layout,
            }
        );
        _castModifierStripPresenter.Bind(
            this,
            skill_header.GetNodeOrNull<Control>("EquipmentSpellOptions"),
            _apply_tactical_action_button_skin
        );
        fate_badge_row = GetNode<HFlowContainer>("%FateBadgeRow");
        skill_grid = GetNode<GridContainer>("%SkillGrid");
        skill_grid.Resized += _update_skill_grid_columns;
        GetNode<ScrollContainer>("%SkillScroll").Resized += _update_skill_grid_columns;
        hover_overlay = GetNode<BattleHoverPreviewOverlay>("%HoverPreviewOverlay");

        _create_command_dock();
        _create_status_badge_row();
        _create_viewport_controls();
        _ensure_battle_board();
        _update_zoom_chip();
        map_viewport_container.GuiInput += _on_map_viewport_container_gui_input;
        map_viewport_container.MouseExited += _on_map_hover_exited;
        _apply_static_skin();
        _ensure_battle_equipment_ui();
        _set_placeholder_state();
        _update_battle_loading_state(false, 0.0f);
        _resize_map_viewport();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged)
            OnPresentationVisibilityChanged();
        if (what == NotificationResized)
        {
            _update_hud_layout();
            _resize_map_viewport();
        }
    }

    public override void _ExitTree()
    {
        CancelPresentationPlayback(PresentationEndReason.Disposed);
        PresentationPlaybackFinished = null;
        PresentationSynchronizationRequested = null;
        var skillScroll = GetNodeOrNull<ScrollContainer>("%SkillScroll");
        if (skillScroll != null)
            skillScroll.Resized -= _update_skill_grid_columns;
        _invalidate_battle_reveal();
        _clear_pending_show_battle_payload();
        _clear_hover_preview_state();
        if (skill_grid != null)
            skill_grid.Resized -= _update_skill_grid_columns;
        if (bottom_panel != null)
            bottom_panel.Resized -= _update_hud_layout;
        if (top_bar != null)
            top_bar.Resized -= _update_hud_layout;
        if (map_viewport_container != null)
        {
            map_viewport_container.GuiInput -= _on_map_viewport_container_gui_input;
            map_viewport_container.MouseExited -= _on_map_hover_exited;
        }
        if (_map_viewport_host != null)
            _map_viewport_host.Resized -= _resize_map_viewport;
        Viewport viewport = GetViewport();
        if (viewport != null && GodotObject.IsInstanceValid(viewport))
            viewport.SizeChanged -= _resize_map_viewport;
        if (_battle_board != null)
        {
            _battle_board.battle_cell_clicked -= _on_battle_board_cell_clicked;
            _battle_board.battle_cell_right_clicked -= _on_battle_board_cell_right_clicked;
            _battle_board.battle_cell_hovered -= _on_battle_board_cell_hovered;
            _battle_board.CameraPositionChanged -= _on_battle_board_camera_position_changed;
        }
        _timeline_unit_ids_by_slot.Clear();
        _pending_timeline_unit_ids_by_slot.Clear();
        if (_reset_view_button != null)
            _reset_view_button.Pressed -= _on_reset_view_pressed;
        if (_mini_battle_feed_toggle_button != null)
            _mini_battle_feed_toggle_button.Pressed -= _on_mini_battle_feed_toggle_pressed;
        _castModifierStripPresenter?.Dispose();
        _castModifierStripPresenter = null;
        _tacticalGearActionPresenter?.Dispose();
        _tacticalGearActionPresenter = null;
        UnbindCommandDockControls();
        UnbindFacingControls();
        _unbind_focus_unit_inspect_inputs();
        UnbindBattleEquipmentControls();
        _battleEquipmentSnapshot = null;
        _equipment_melee_status = BattleHudEquipmentMeleeStatusSnapshot.Hidden;
        _runtime_proxy = null;
        _board_skill_catalog = null;
        _hud_adapter.SetupRuntimeContext(null);
        _hud_adapter.Dispose();
        ClearSelectedSkillPreviewCache();
        ClearSkillIconPresentationBindings();
        _clear_focus_portrait_binding();
        _clear_timeline_portrait_bindings();
        _clear_ally_overview_portrait_bindings();
        _skill_icon_cache.Clear();
        _unit_portrait_texture_cache.Clear();
        _clear_cached_styleboxes();
        _battleEquipmentBackpackEntriesByIndex.Clear();
        _battle_equipment_slot_ids_by_index.Clear();
        GodotProjectionLease<ShaderMaterial> presentationLease =
            _presentationLease;
        _presentationLease = null;
        if (_skill_icon_grayscale_material != null)
            _skill_icon_grayscale_material.Shader = null;
        _skill_icon_grayscale_material = null;
        presentationLease?.Dispose();
        CleanupSystemMenuAndSpeedControls();
        ClearDynamicNodeRefs();
    }

    private void ClearDynamicNodeRefs()
    {
        _map_subviewport = null;
        _battle_background_rect = null;
        _battle_board = null;
        _battle_equipment_button = null;
        _battle_equipment_overlay = null;
        _battle_equipment_title_label = null;
        _battle_equipment_meta_label = null;
        _battle_equipment_summary_label = null;
        _battle_equipment_status_label = null;
        _battle_equipment_slot_list = null;
        _battle_equipment_backpack_list = null;
        _battle_equipment_details_label = null;
        _battle_equipment_slot_selector = null;
        _battle_equipment_equip_button = null;
        _battle_equipment_close_button = null;
        _status_badge_row = null;
        _zoom_chip = null;
        _zoom_value_label = null;
        _reset_view_button = null;
        move_dot_row = null;
        move_dot_container = null;
        move_value_label = null;
        hp_shield_overlay = null;
        reaction_budget_badge = null;
        reaction_budget_label = null;
        gear_set_summary_badge = null;
        gear_set_summary_label = null;
        header_subtitle_label = null;
        right_action_dock = null;
        _action_dock_layout = null;
        _tactical_action_strip = null;
        _mini_battle_feed_panel = null;
        _mini_battle_feed_toggle_button = null;
        _barrier_status_pill = null;
        _portrait_image_clip = null;
        _portrait_texture_rect = null;
        ally_overview_strip = null;
        ally_overview_list = null;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsBattleSystemMenuOpen)
        {
            if (@event.IsActionPressed("ui_cancel"))
            {
                TryCloseBattleSystemMenu();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event is InputEventKey or InputEventMouseButton)
                GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ui_cancel") && CancelPreparedMovementSelection())
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_battle_equipment_overlay == null || !_battle_equipment_overlay.Visible)
            return;
        if (@event.IsActionPressed("ui_cancel"))
        {
            _close_battle_equipment_panel();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventKey or InputEventMouseButton)
            GetViewport().SetInputAsHandled();
    }

    public bool IsLoadingBattle() => !StringNameIsEmpty(_revealing_battle_id);

    public float GetLoadingProgress() => _battle_loading_progress;

    public bool IsBattleRenderContentReady() =>
        _battle_board != null && _battle_board.IsRenderContentReady();

    public bool PanBattleCamera(Vector2I direction)
    {
        if (_battle_board == null)
            return false;
        bool didPan = _battle_board.PanViewportDirection(direction);
        if (didPan)
            _request_map_viewport_update();
        return didPan;
    }

    public bool PanBattleCameraContinuous(Vector2 normalizedDelta)
    {
        if (_battle_board == null)
            return false;
        bool didPan = _battle_board.PanViewportByViewportRatio(normalizedDelta);
        if (didPan)
            _request_map_viewport_update();
        return didPan;
    }

    public float GetTopBarBottomY()
    {
        if (top_bar == null || !top_bar.Visible)
            return 0.0f;
        float height = Mathf.Max(top_bar.Size.Y, top_bar.GetCombinedMinimumSize().Y);
        float bottomY = top_bar.Position.Y + height;
        return Mathf.Max(bottomY, BattleUiTheme.TOPBAR_HEIGHT());
    }

    public float GetBottomHudReservedHeight()
    {
        if (bottom_panel == null || !bottom_panel.Visible)
            return 0.0f;
        float bottomMargin = Mathf.Max(-bottom_panel.OffsetBottom, 12.0f);
        float bottomHeight = Mathf.Max(
            bottom_panel.Size.Y,
            bottom_panel.GetCombinedMinimumSize().Y
        );
        float reserved = bottomHeight + bottomMargin;
        if (hint_label != null && hint_label.Visible)
        {
            float hintHeight = Mathf.Max(
                hint_label.Size.Y,
                hint_label.GetCombinedMinimumSize().Y
            );
            reserved += hintHeight + 8.0f;
        }
        return reserved;
    }

    public void SetLogDockRightInset(float rightInsetWidth, bool isExpanded)
    {
        float clampedInset = Mathf.Max(rightInsetWidth, 0.0f);
        bool changed =
            !Mathf.IsEqualApprox(_log_dock_right_inset, clampedInset)
            || _log_dock_expanded != isExpanded;
        _log_dock_right_inset = clampedInset;
        _log_dock_expanded = isExpanded;
        if (!changed)
            return;
        _refresh_mini_battle_feed_visibility();
        _update_hud_layout();
        if (hover_overlay?.Visible == true && _hover_preview_coord != InvalidHoverCoord)
        {
            _hover_overlay_layout_dirty = true;
            _position_hover_overlay(_hover_preview_coord);
        }
    }

    public void SetPresentationBusyVisualState(
        bool busy,
        int bufferedSkillSlotIndex = -1,
        string bufferedActionHint = ""
    )
    {
        _presentation_busy_visual_active = busy;
        _presentation_buffered_skill_slot_index = busy ? bufferedSkillSlotIndex : -1;
        _buffered_action_hint = busy ? (bufferedActionHint?.Trim() ?? "") : "";

        Color dockTint = busy ? new Color(0.84f, 0.87f, 0.92f, 0.68f) : Colors.White;
        if (resolve_button != null)
        {
            bool resolveBuffered =
                busy
                && _presentation_buffered_skill_slot_index < 0
                && !string.IsNullOrEmpty(_buffered_action_hint);
            resolve_button.Modulate = resolveBuffered
                ? new Color(1.0f, 0.94f, 0.78f, 0.92f)
                : dockTint;
        }
        if (_tactical_action_strip != null)
            _tactical_action_strip.Modulate = dockTint;

        SyncSkillGridBusyVisualState(busy, _presentation_buffered_skill_slot_index);

        bool hintVisibilityChanged = false;
        if (busy)
        {
            if (mode_value_label != null)
                mode_value_label.Text = !string.IsNullOrEmpty(_buffered_action_hint)
                    ? "演出·已预选"
                    : "演出中";
            if (mode_chip != null)
                _apply_chip_skin(
                    mode_chip,
                    !string.IsNullOrEmpty(_buffered_action_hint)
                        ? BattleUiTheme.TEXT_ACCENT()
                        : BattleUiTheme.FATE_GATE()
                );
            if (hint_label != null && !string.IsNullOrEmpty(_buffered_action_hint))
            {
                bool wasVisible = hint_label.Visible;
                hint_label.Text = _buffered_action_hint;
                hint_label.Visible = true;
                hintVisibilityChanged = wasVisible != hint_label.Visible;
            }
        }
        else
        {
            if (mode_value_label != null)
                mode_value_label.Text = string.IsNullOrEmpty(_last_snapshot_mode_text)
                    ? "手动"
                    : _last_snapshot_mode_text;
            if (mode_chip != null)
                _apply_chip_skin(mode_chip, BattleUiTheme.PANEL_EDGE_SOFT());
            if (hint_label != null)
            {
                bool wasVisible = hint_label.Visible;
                hint_label.Text = _last_snapshot_hint_text;
                hint_label.Visible = !string.IsNullOrEmpty(_last_snapshot_hint_text);
                hintVisibilityChanged = wasVisible != hint_label.Visible;
            }
        }
        if (hintVisibilityChanged)
            _update_hud_layout();
    }

    private bool _sync_cast_modifier_strip_visibility_without_layout() =>
        _castModifierStripPresenter?.SyncStripVisibilityWithoutLayout() == true;

    public bool CenterBattleCameraOnCoord(Vector2I coord, bool preserveZoom = true, bool instant = false)
    {
        if (_battle_board == null)
            return false;
        bool centered = _battle_board.CenterOnCoord(coord, preserveZoom, instant);
        if (centered)
            _request_map_viewport_update();
        return centered;
    }

    public bool CenterBattleCameraOnActiveUnit(bool preserveZoom = true, bool instant = false)
    {
        BattleBoardRenderSnapshot snapshot = _battle_board?._pending_snapshot;
        if (snapshot == null || StringNameIsEmpty(snapshot.ActiveUnitId))
            return false;
        BattleBoardUnitSnapshot activeUnit = snapshot.GetUnit(snapshot.ActiveUnitId);
        if (activeUnit == null || !activeUnit.IsAlive || !snapshot.ContainsCell(activeUnit.AnchorCoord))
            return false;
        return CenterBattleCameraOnCoord(activeUnit.AnchorCoord, preserveZoom, instant);
    }

    internal void SetupRuntimeContext(
        WorldMapRuntimeProxy runtimeProxy,
        GameRuntimeFacade runtime
    )
    {
        _runtime_proxy = runtimeProxy;
        _board_skill_catalog = runtime?.GetSkillCatalogTyped();
        SetupHudContext(runtime);
    }

    internal void SetupHudContext(IBattleHudContext context)
    {
        _hud_adapter.SetupRuntimeContext(context);
        _board_snapshot_builder.EquipmentAbilityBindings = context?.GetEquipmentAbilityBindings();
    }

    private SkillDefinition ResolveBoardSkillDefinition(StringName skillId) =>
        _board_skill_catalog?.TryGetSkillDefinition(skillId, out SkillDefinition definition) == true
            ? definition : null;

    public void ShowBattle(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        IEnumerable<Vector2I> selected_skill_valid_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id
    )
    {
        StringName battleId = _resolve_battle_id(battle_state);
        _store_pending_show_battle_payload(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_name,
            selected_skill_variant_name,
            selected_skill_target_coords,
            selected_skill_valid_target_coords,
            selected_skill_required_coord_count,
            selected_skill_target_unit_ids,
            selected_skill_variant_id
        );
        int revealTicket = _begin_battle_reveal_if_needed(battleId);
        Visible = true;
        if (revealTicket > 0)
        {
            _begin_battle_first_presented_frame(revealTicket, battleId);
            return;
        }
        if (_revealing_battle_id == battleId)
        {
            if (StringNameIsEmpty(battleId))
                _clear_pending_show_battle_payload();
            else
                _apply_pending_show_battle_payload();
            return;
        }
        _apply_pending_show_battle_payload();
    }

    private void _store_pending_show_battle_payload(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        IEnumerable<Vector2I> selected_skill_valid_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id
    )
    {
        List<Vector2I> targetCoords = CloneVector2IList(selected_skill_target_coords);
        List<Vector2I> validTargetCoords = CloneVector2IList(
            selected_skill_valid_target_coords
        );
        List<StringName> targetUnitIds = CloneStringNameList(
            selected_skill_target_unit_ids
        );
        selected_skill_id = NormalizeStringName(selected_skill_id);
        selected_skill_variant_id = NormalizeStringName(selected_skill_variant_id);
        BattlePreview selectedSkillPreview = !StringNameIsEmpty(selected_skill_id)
            ? _runtime_proxy?.PreviewSelectedBattleSkillAtCoord(selected_coord)
            : null;
        CacheSelectedSkillPreview(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_variant_id,
            selectedSkillPreview
        );
        _has_pending_show_battle_payload = true;
        _pending_timeline_unit_ids_by_slot = CaptureTimelineUnitIds(battle_state);
        _pending_board_snapshot = _board_snapshot_builder.Build(battle_state, ResolveBoardSkillDefinition);
        _pending_hud_snapshot = _hud_adapter.BuildSnapshot(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_name ?? "",
            selected_skill_variant_name ?? "",
            targetCoords,
            selected_skill_required_coord_count,
            targetUnitIds,
            selected_skill_variant_id,
            _resolve_encounter_display_name(),
            selectedSkillPreview
        );
        _pending_selected_coord = selected_coord;
        _pending_selected_skill_id = selected_skill_id;
        _pending_selected_skill_target_coords = targetCoords;
        _pending_selected_skill_valid_target_coords = validTargetCoords;
        _pending_effect_preview_coords = EffectPreviewCoords(_pending_hud_snapshot, selectedSkillPreview);
    }

    private void _clear_pending_show_battle_payload()
    {
        _has_pending_show_battle_payload = false;
        _pending_timeline_unit_ids_by_slot.Clear();
        _pending_board_snapshot = null;
        _pending_hud_snapshot = null;
        _pending_selected_coord = Vector2I.Zero;
        _pending_selected_skill_id = "";
        _pending_selected_skill_target_coords = new List<Vector2I>();
        _pending_selected_skill_valid_target_coords = new List<Vector2I>();
        _pending_effect_preview_coords = new List<Vector2I>();
    }

    public void RefreshOverlay(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        IEnumerable<Vector2I> selected_skill_valid_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id
    )
    {
        _refresh_internal(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_name,
            selected_skill_variant_name,
            selected_skill_target_coords,
            selected_skill_valid_target_coords,
            selected_skill_required_coord_count,
            selected_skill_target_unit_ids,
            selected_skill_variant_id,
            false
        );
    }

    internal void RefreshOverlayWithPreview(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        IEnumerable<Vector2I> selected_skill_valid_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id,
        BattlePreview selected_skill_preview
    )
    {
        _refresh_internal(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_name,
            selected_skill_variant_name,
            selected_skill_target_coords,
            selected_skill_valid_target_coords,
            selected_skill_required_coord_count,
            selected_skill_target_unit_ids,
            selected_skill_variant_id,
            false,
            selected_skill_preview,
            true
        );
    }

    internal bool RefreshOverlayWithCachedPreview(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        IEnumerable<Vector2I> selected_skill_valid_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id
    )
    {
        if (
            !HasCachedSelectedSkillPreview(
                battle_state,
                selected_coord,
                selected_skill_id,
                selected_skill_variant_id
            )
        )
        {
            return false;
        }
        RefreshOverlayWithPreview(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_name,
            selected_skill_variant_name,
            selected_skill_target_coords,
            selected_skill_valid_target_coords,
            selected_skill_required_coord_count,
            selected_skill_target_unit_ids,
            selected_skill_variant_id,
            _selected_skill_preview_cache
        );
        return true;
    }

    public void RefreshUnits(
        BattleState battle_state,
        IEnumerable<StringName> changed_unit_ids
    )
    {
        if (_battle_board == null || battle_state == null || changed_unit_ids == null)
            return;
        if (IsPresentationBusy)
        {
            CancelPresentationPlayback();
            return;
        }
        BattleBoardUnitUpdateSnapshot update = _board_snapshot_builder.BuildUnitUpdate(
            battle_state,
            changed_unit_ids,
            ResolveBoardSkillDefinition
        );
        _battle_board.RefreshUnits(update);
        _request_map_viewport_update();
    }

    public void RefreshLogs(BattleState battle_state)
    {
        if (log_label == null)
            return;
        log_label.Text = BuildRecentLogText(battle_state);
        _refresh_mini_battle_feed_visibility();
        _layout_mini_battle_feed();
    }

    internal static string BuildRecentLogText(BattleState battleState) =>
        string.Join("\n", BattleHudAdapter.BuildRecentBattleLogLines(battleState));

    public void Refresh(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        IEnumerable<Vector2I> selected_skill_valid_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id
    )
    {
        _refresh_internal(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_name,
            selected_skill_variant_name,
            selected_skill_target_coords,
            selected_skill_valid_target_coords,
            selected_skill_required_coord_count,
            selected_skill_target_unit_ids,
            selected_skill_variant_id,
            true
        );
    }

    private void _refresh_internal(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        IEnumerable<Vector2I> selected_skill_valid_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id,
        bool redraw_board,
        BattlePreview selected_skill_preview_override = null,
        bool use_selected_skill_preview_override = false
    )
    {
        if (battle_state == null)
        {
            HideBattle();
            return;
        }

        List<Vector2I> targetCoords = CloneVector2IList(selected_skill_target_coords);
        List<Vector2I> validTargetCoords = CloneVector2IList(selected_skill_valid_target_coords);
        List<StringName> targetUnitIds = CloneStringNameList(selected_skill_target_unit_ids);
        selected_skill_id = NormalizeStringName(selected_skill_id);
        selected_skill_variant_id = NormalizeStringName(selected_skill_variant_id);
        BattlePreview selectedSkillPreview = use_selected_skill_preview_override
            ? selected_skill_preview_override
            : !StringNameIsEmpty(selected_skill_id)
                ? _runtime_proxy?.PreviewSelectedBattleSkillAtCoord(selected_coord)
                : null;
        if (!use_selected_skill_preview_override)
        {
            CacheSelectedSkillPreview(
                battle_state,
                selected_coord,
                selected_skill_id,
                selected_skill_variant_id,
                selectedSkillPreview
            );
        }

        BattleHudSnapshot snapshot = _hud_adapter.BuildSnapshot(
            battle_state,
            selected_coord,
            selected_skill_id,
            selected_skill_name ?? "",
            selected_skill_variant_name ?? "",
            targetCoords,
            selected_skill_required_coord_count,
            targetUnitIds,
            selected_skill_variant_id,
            _resolve_encounter_display_name(),
            selectedSkillPreview
        );
        BattleBoardRenderSnapshot boardSnapshot = redraw_board
            ? _board_snapshot_builder.Build(battle_state, ResolveBoardSkillDefinition)
            : null;
        ReplaceTimelineUnitIds(CaptureTimelineUnitIds(battle_state));
        _apply_presentation(
            snapshot,
            boardSnapshot,
            selected_coord,
            selected_skill_id,
            targetCoords,
            validTargetCoords,
            redraw_board,
            EffectPreviewCoords(snapshot, selectedSkillPreview)
        );
    }

    private static List<Vector2I> EffectPreviewCoords(BattleHudSnapshot snapshot, BattlePreview preview)
    {
        if (preview?.allowed != true || snapshot?.SelectedSkillTargetSelectionMode is not ("single_coord" or "coord_pair"))
            return new List<Vector2I>();
        return CloneVector2IList(preview.TargetCoordsTyped);
    }

    private void _apply_presentation(
        BattleHudSnapshot snapshot,
        BattleBoardRenderSnapshot board_snapshot,
        Vector2I selected_coord,
        StringName selected_skill_id,
        IReadOnlyCollection<Vector2I> target_coords,
        IReadOnlyCollection<Vector2I> valid_target_coords,
        bool redraw_board,
        IReadOnlyCollection<Vector2I> effect_preview_coords
    )
    {
        if (snapshot == null)
            return;
        long presentationGeneration = redraw_board ? BeginPresentationSnapshot(board_snapshot) : -1;
        _apply_snapshot(snapshot);
        if (_battle_board != null)
        {
            StringName targetSelectionMode = new(
                string.IsNullOrEmpty(snapshot.SelectedSkillTargetSelectionMode)
                    ? "single_unit"
                    : snapshot.SelectedSkillTargetSelectionMode
            );
            if (StringNameIsEmpty(selected_skill_id) && valid_target_coords.Count > 0)
                targetSelectionMode = "movement";
            int minCount = snapshot.SelectedSkillTargetMinCount;
            int maxCount = snapshot.SelectedSkillTargetMaxCount;
            IReadOnlyDictionary<Vector2I, string> hitBadges =
                _build_selected_skill_target_hit_badges(
                    selected_coord,
                    selected_skill_id,
                    target_coords,
                    valid_target_coords,
                    snapshot
                );
            if (redraw_board)
            {
                _battle_board.Configure(
                    board_snapshot,
                    selected_coord,
                    target_coords,
                    valid_target_coords,
                    targetSelectionMode,
                    minCount,
                    maxCount,
                    hitBadges,
                    snapshot.SelectedSkillCoordinatedActorUnitIds,
                    effect_preview_coords
                );
            }
            else
            {
                _battle_board.UpdateSelection(
                    selected_coord,
                    target_coords,
                    valid_target_coords,
                    targetSelectionMode,
                    minCount,
                    maxCount,
                    hitBadges,
                    snapshot.SelectedSkillCoordinatedActorUnitIds,
                    effect_preview_coords
                );
            }
            _battle_board._controller.ShowTerrainAttackRayPreview(snapshot.HitPreviewPayload.TerrainAttackDisadvantage);
            ApplyPreparedMovementSelection();
            _request_map_viewport_update();
        }
        if (redraw_board)
            _resize_map_viewport();
        CompletePresentationSnapshot(presentationGeneration);
    }

    private IReadOnlyDictionary<Vector2I, string> _build_selected_skill_target_hit_badges(
        Vector2I selected_coord,
        StringName selected_skill_id,
        IReadOnlyCollection<Vector2I> selected_skill_target_coords,
        IReadOnlyCollection<Vector2I> selected_skill_valid_target_coords,
        BattleHudSnapshot snapshot
    )
    {
        var badges = new Dictionary<Vector2I, string>();
        if (StringNameIsEmpty(selected_skill_id))
            return badges;
        foreach (var badge in _hud_adapter.BuildRevivalTargetBadges(
            selected_skill_id, selected_skill_valid_target_coords)) badges[badge.Key] = badge.Value;
        string badgeText = snapshot?.SelectedSkillHitBadgeText ?? "";
        if (string.IsNullOrEmpty(badgeText))
            return badges;
        bool canShowOnSelected =
            selected_skill_valid_target_coords.Contains(selected_coord)
            || selected_skill_target_coords.Contains(selected_coord);
        if (canShowOnSelected)
            badges[selected_coord] = badgeText;
        return badges;
    }

    public void HideBattle()
    {
        ForgetPresentationPlayback();
        _cancel_battle_reveal();
        _clear_pending_show_battle_payload();
        TryCloseBattleSystemMenu();
        _close_battle_equipment_panel();
        ClearHoverPreview();
        ClearSelectedSkillPreviewCache();
        _set_placeholder_state();
        Visible = false;
        _battle_board?.ClearBoard();
        _request_map_viewport_update();
    }

    private StringName _resolve_battle_id(BattleState battle_state) =>
        battle_state != null ? battle_state.battle_id : new StringName("");

    private int _begin_battle_reveal_if_needed(StringName battle_id)
    {
        if (StringNameIsEmpty(battle_id))
            return 0;
        if (battle_id == _revealed_battle_id || battle_id == _revealing_battle_id)
            return 0;
        _battle_reveal_ticket += 1;
        int revealTicket = _battle_reveal_ticket;
        _revealing_battle_id = battle_id;
        _revealed_battle_id = "";
        _battle_reveal_started_at_msec = (long)Time.GetTicksMsec();
        _update_battle_loading_state(true, LOADING_PROGRESS_PREPARE);
        return revealTicket;
    }

    private void _cancel_battle_reveal()
    {
        _invalidate_battle_reveal();
        _update_battle_loading_state(false, 0.0f);
    }

    private void _invalidate_battle_reveal()
    {
        _battle_reveal_ticket += 1;
        _revealing_battle_id = "";
        _revealed_battle_id = "";
        _battle_loading_progress = 0.0f;
    }

    private void _begin_battle_first_presented_frame(int reveal_ticket, StringName battle_id)
    {
        _complete_battle_reveal_async(reveal_ticket, battle_id);
    }

    private async void _complete_battle_reveal_async(int reveal_ticket, StringName battle_id)
    {
        if (!_is_battle_reveal_current(reveal_ticket, battle_id))
            return;
        _update_battle_loading_state(true, LOADING_PROGRESS_DRAW_REQUESTED);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!_is_battle_reveal_current(reveal_ticket, battle_id))
            return;
        _apply_pending_show_battle_payload();
        if (!_is_battle_reveal_current(reveal_ticket, battle_id))
            return;
        bool contentReady = IsBattleRenderContentReady();
        int waitedFrames = 0;
        while (!contentReady && waitedFrames < MAX_BATTLE_RENDER_READY_FRAMES)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!_is_battle_reveal_current(reveal_ticket, battle_id))
                return;
            _request_map_viewport_update();
            contentReady = IsBattleRenderContentReady();
            waitedFrames += 1;
        }
        if (!_is_battle_reveal_current(reveal_ticket, battle_id))
            return;
        _update_battle_loading_state(true, LOADING_PROGRESS_FRAME_QUEUED);
        // 等按需渲染的这一帧真正落地 GPU 再揭示，避免首帧拿到陈旧/半成品帧（SubViewport 为 UPDATE_ONCE）。
        // headless 下 frame_post_draw 永不触发，直接 await 会永久挂起，必须退回 process_frame。
        if (DisplayServer.GetName() == "headless")
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        else
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (!_is_battle_reveal_current(reveal_ticket, battle_id))
            return;
        float elapsedSeconds =
            ((long)Time.GetTicksMsec() - _battle_reveal_started_at_msec) / 1000.0f;
        float remainingSeconds = MIN_BATTLE_LOADING_DURATION_SECONDS - elapsedSeconds;
        if (remainingSeconds > 0.0f)
        {
            long targetTimeMsec =
                _battle_reveal_started_at_msec
                + Mathf.RoundToInt(MIN_BATTLE_LOADING_DURATION_SECONDS * 1000.0f);
            while ((long)Time.GetTicksMsec() < targetTimeMsec)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!_is_battle_reveal_current(reveal_ticket, battle_id))
                    return;
            }
        }
        if (!_is_battle_reveal_current(reveal_ticket, battle_id))
            return;
        _revealing_battle_id = "";
        _revealed_battle_id = battle_id;
        Visible = true;
        _update_battle_loading_state(false, LOADING_PROGRESS_READY);
    }

    private void _apply_pending_show_battle_payload()
    {
        if (!_has_pending_show_battle_payload)
            return;
        BattleBoardRenderSnapshot boardSnapshot = _pending_board_snapshot;
        BattleHudSnapshot hudSnapshot = _pending_hud_snapshot;
        Vector2I selectedCoord = _pending_selected_coord;
        StringName selectedSkillId = _pending_selected_skill_id;
        List<Vector2I> selectedSkillTargetCoords = _pending_selected_skill_target_coords;
        List<Vector2I> selectedSkillValidTargetCoords =
            _pending_selected_skill_valid_target_coords;
        List<Vector2I> effectPreviewCoords = _pending_effect_preview_coords;
        Dictionary<int, StringName> timelineUnitIds = new(_pending_timeline_unit_ids_by_slot);
        _clear_pending_show_battle_payload();
        ReplaceTimelineUnitIds(timelineUnitIds);
        _apply_presentation(
            hudSnapshot,
            boardSnapshot,
            selectedCoord,
            selectedSkillId,
            selectedSkillTargetCoords,
            selectedSkillValidTargetCoords,
            true,
            effectPreviewCoords
        );
    }

    private bool _is_battle_reveal_current(int reveal_ticket, StringName battle_id)
    {
        return reveal_ticket == _battle_reveal_ticket
            && !StringNameIsEmpty(battle_id)
            && battle_id == _revealing_battle_id;
    }

    private void _update_battle_loading_state(bool is_loading, float progress_value)
    {
        _battle_loading_progress = Mathf.Clamp(progress_value, 0.0f, LOADING_PROGRESS_READY);
        EmitSignal(SignalName.battle_loading_state_changed, is_loading, _battle_loading_progress);
    }

    public void _on_battle_board_cell_clicked(Vector2I coord)
    {
        if (!HandlePreparedMovementClick(coord))
            EmitSignal(SignalName.battle_cell_clicked, coord);
    }

    public void _on_battle_board_cell_right_clicked(Vector2I coord)
    {
        if (!CancelPreparedMovementSelection())
            EmitSignal(SignalName.battle_cell_right_clicked, coord);
    }

    public void _on_battle_board_cell_hovered(Vector2I coord)
    {
        if (!CanHandleBattleBoardHover())
            return;
        if (!HandlePreparedMovementHover(coord))
            EmitSignal(SignalName.battle_cell_hovered, coord);
    }

    private bool CanHandleBattleBoardHover()
    {
        // Children exit before this panel disconnects their signals. A viewport
        // MouseExited during teardown must not restart HUD work for an exited board.
        return IsInsideTree()
            && !IsQueuedForDeletion()
            && GodotObject.IsInstanceValid(_battle_board)
            && _battle_board.IsInsideTree()
            && !_battle_board.IsQueuedForDeletion()
            && _battle_board._controller != null;
    }

    public BattlePreview UpdateHoverPreview(
        BattleState battle_state,
        Vector2I hover_coord,
        IEnumerable<Vector2I> valid_target_coords,
        StringName selected_skill_id,
        StringName selected_skill_variant_id
    )
    {
        if (hover_overlay == null)
            return null;
        if (battle_state == null)
        {
            _clear_hover_preview_state();
            hover_overlay.Clear();
            _battle_board?._controller?.ShowTerrainAttackRayPreview(null);
            _battle_board?.SetEffectPreviewCoords(null);
            _battle_board?.ClearHoverOverlays();
            _request_map_viewport_update();
            return null;
        }
        if (hover_coord == InvalidHoverCoord)
        {
            _hover_source_present = false;
            _battle_board?._controller?.ShowTerrainAttackRayPreview(null);
            _battle_board?.SetEffectPreviewCoords(null);
            _battle_board?.ClearHoverOverlays();
            _request_map_viewport_update();
            return null;
        }
        List<Vector2I> validTargetCoords = CloneVector2IList(valid_target_coords);
        _hover_preview_valid_coords = CloneVector2IList(validTargetCoords);
        _hover_preview_selected_skill_id = NormalizeStringName(selected_skill_id);
        _hover_preview_selected_skill_variant_id = NormalizeStringName(selected_skill_variant_id);
        BattlePreview hoverPreview = !StringNameIsEmpty(_hover_preview_selected_skill_id)
            ? _runtime_proxy?.PreviewSelectedBattleSkillAtCoord(hover_coord)
            : null;
        _battle_board?.SetEffectPreviewCoords(hoverPreview?.allowed == true && hoverPreview.HasGroundTerrainEffectCoords
            ? hoverPreview.TargetCoordsTyped : null);

        BattleHoverSnapshot preview = _hud_adapter.BuildHoverPreview(
            battle_state,
            hover_coord,
            _hover_preview_selected_skill_id,
            _hover_preview_selected_skill_variant_id,
            validTargetCoords,
            hoverPreview
        );
        _battle_board?._controller?.ShowTerrainAttackRayPreview(preview.HitPreview.TerrainAttackDisadvantage);
        _battle_board?.SetHoverTileCoord(hover_coord);
        _battle_board?.SetMovementPathPreview(
            !preview.HasSelectedSkill ? preview.MovementPathCoords : null,
            !preview.HasSelectedSkill ? preview.MovementPathCost : -1,
            !preview.HasSelectedSkill ? preview.ActiveUnitMoveRemaining : -1
        );
        _battle_board?.SetThreatRangeOverlay(
            preview.TargetUnit?.IsEnemy == true ? preview.TargetUnit.ThreatRangeCoords : null
        );
        _request_map_viewport_update();
        bool hasInvalidReason =
            preview.HasSelectedSkill
            && !preview.HoverIsValidTarget
            && !string.IsNullOrWhiteSpace(preview.InvalidTargetReason);
        _hover_source_present =
            preview.TargetUnit != null
            || !string.IsNullOrEmpty(preview.TerrainText)
            || !string.IsNullOrEmpty(preview.TileDetailText)
            || preview.MovementPathCost >= 0
            || (preview.HasSelectedSkill && preview.HoverIsValidTarget)
            || hasInvalidReason;
        if (!_hover_source_present) return hoverPreview;
        bool coordOrVisibilityChanged =
            _hover_preview_coord != hover_coord || !hover_overlay.Visible;
        if (coordOrVisibilityChanged)
        {
            _hover_overlay_anchor = _hover_viewport_position;
            _hover_settle_elapsed = 0.0;
            _hover_settle_frames = 0;
            hover_overlay.SetScrollInteractionArmed(false);
        }
        _hover_preview_coord = hover_coord;
        _hover_exit_elapsed = 0;
        hover_overlay.ApplyPreview(preview);
        if (!hover_overlay.Visible)
            return hoverPreview;
        if (
            coordOrVisibilityChanged
            || hover_overlay.ContentRevision != _hover_overlay_last_content_revision
            || !_hover_overlay_anchor.IsEqualApprox(_hover_overlay_last_anchor)
        )
        {
            _hover_overlay_layout_dirty = true;
            _position_hover_overlay(hover_coord);
        }
        return hoverPreview;
    }

    public void ClearHoverPreview()
    {
        _clear_hover_preview_state();
        hover_overlay?.Clear();
        _battle_board?._controller?.ShowTerrainAttackRayPreview(null);
        _battle_board?.SetEffectPreviewCoords(null);
        _battle_board?.ClearHoverOverlays();
        _request_map_viewport_update();
    }

    private void _clear_hover_preview_state()
    {
        _hover_source_present = false;
        _hover_exit_elapsed = 0;
        _hover_settle_elapsed = 0;
        _hover_settle_frames = 0;
        _hover_overlay_layout_dirty = false;
        _hover_overlay_last_content_revision = 0;
        _hover_overlay_last_anchor = Vector2.Zero;
        _hover_preview_coord = InvalidHoverCoord;
        _hover_preview_valid_coords.Clear();
        _hover_preview_selected_skill_id = "";
        _hover_preview_selected_skill_variant_id = "";
    }

    private void CacheSelectedSkillPreview(
        BattleState battleState,
        Vector2I selectedCoord,
        StringName selectedSkillId,
        StringName selectedSkillVariantId,
        BattlePreview preview
    )
    {
        if (battleState == null || StringNameIsEmpty(selectedSkillId))
        {
            ClearSelectedSkillPreviewCache();
            return;
        }
        _selected_skill_preview_cache = preview;
        _selected_skill_preview_cache_battle_id = battleState.battle_id;
        _selected_skill_preview_cache_coord = selectedCoord;
        _selected_skill_preview_cache_skill_id = NormalizeStringName(selectedSkillId);
        _selected_skill_preview_cache_variant_id = NormalizeStringName(selectedSkillVariantId);
    }

    private bool HasCachedSelectedSkillPreview(
        BattleState battleState,
        Vector2I selectedCoord,
        StringName selectedSkillId,
        StringName selectedSkillVariantId
    )
    {
        return battleState != null
            && _selected_skill_preview_cache_battle_id == battleState.battle_id
            && _selected_skill_preview_cache_coord == selectedCoord
            && _selected_skill_preview_cache_skill_id == NormalizeStringName(selectedSkillId)
            && _selected_skill_preview_cache_variant_id
                == NormalizeStringName(selectedSkillVariantId);
    }

    private void ClearSelectedSkillPreviewCache()
    {
        _selected_skill_preview_cache = null;
        _selected_skill_preview_cache_battle_id = "";
        _selected_skill_preview_cache_coord = InvalidHoverCoord;
        _selected_skill_preview_cache_skill_id = "";
        _selected_skill_preview_cache_variant_id = "";
    }

    public override void _Process(double delta)
    {
        ProcessPresentationPlayback(delta);
        UpdateFacingChooserPosition();
        if (hover_overlay == null || !hover_overlay.Visible)
            return;
        if (_hover_preview_coord == InvalidHoverCoord)
            return;
        _hover_settle_elapsed += delta;
        _hover_settle_frames += 1;
        if (
            hover_overlay.HasScrollableStatuses
            && (
                _hover_settle_elapsed >= HOVER_SCROLL_SETTLE_SECONDS
                || (
                    DisplayServer.GetName() == "headless"
                    && _hover_settle_frames >= HOVER_SCROLL_SETTLE_HEADLESS_FRAMES
                )
            )
        )
        {
            hover_overlay.SetScrollInteractionArmed(true);
        }
        if (!_hover_source_present && !hover_overlay.HasPointerInside())
        {
            _hover_exit_elapsed += delta;
            if (_hover_exit_elapsed >= 0.2)
            {
                ClearHoverPreview();
                return;
            }
        }
        else _hover_exit_elapsed = 0;
        Vector2 settledMinSize = hover_overlay.GetCombinedMinimumSize();
        bool sizeSettling =
            Mathf.Abs(hover_overlay.Size.X - settledMinSize.X) > 1.0f
            || Mathf.Abs(hover_overlay.Size.Y - settledMinSize.Y) > 1.0f;
        if (_hover_overlay_layout_dirty || sizeSettling)
            _position_hover_overlay(_hover_preview_coord);
    }

    private void _on_map_hover_exited()
    {
        _hover_source_present = false;
        if (CanHandleBattleBoardHover())
            _battle_board.ClearHover();
    }

    internal void RefreshCurrentHover(BattleState battleState)
    {
        if (hover_overlay?.Visible != true || _runtime_proxy == null || IsLoadingBattle()) return;
        Vector2I coord;
        if (hover_overlay.HasPointerInside() && hover_overlay.DisplayedUnitId != "")
        {
            BattleUnitState unit = battleState?.GetUnit(hover_overlay.DisplayedUnitId);
            if (unit == null || !unit.IsAlive()) { ClearHoverPreview(); return; }
            coord = unit.GetAnchorCoord();
        }
        else
        {
            if (!_hover_source_present) return;
            coord = _battle_board.ResolveHoverCoord(_hover_viewport_position);
        }
        UpdateHoverPreview(battleState, coord, _runtime_proxy.GetBattleOverlayTargetCoords(),
            _runtime_proxy.GetSelectedBattleSkillId(), _runtime_proxy.GetSelectedBattleSkillVariantId());
    }

    // Anchor once beside the hovered body; leave the panel stationary while its
    // content is read or scrolled, and clamp it above the command dock and left of the log dock.
    private void _position_hover_overlay(Vector2I hover_coord)
    {
        if (hover_overlay == null || map_viewport_container == null)
            return;
        hover_overlay.ResetSize();
        Vector2 overlaySize = hover_overlay.Size;
        Vector2 mapPosition = _map_viewport_host.GlobalPosition - GlobalPosition;
        Vector2 mapSize = _map_viewport_host.Size;
        Vector2 anchor = GetGlobalTransform().AffineInverse()
            * (map_viewport_container.GetGlobalTransform() * _hover_overlay_anchor);
        float minX = mapPosition.X + HOVER_OVERLAY_EDGE_MARGIN;
        float rightBound =
            mapPosition.X + mapSize.X - _log_dock_right_inset - HOVER_OVERLAY_EDGE_MARGIN;
        float maxX = Mathf.Max(minX, rightBound - overlaySize.X);
        float x = anchor.X + 28.0f;
        if (x + overlaySize.X > rightBound)
            x = anchor.X - overlaySize.X - 28.0f;
        x = Mathf.Clamp(x, minX, maxX);

        float minY = Mathf.Max(mapPosition.Y + 12.0f, GetTopBarBottomY() + 8.0f);
        float bottom = bottom_panel != null && bottom_panel.Visible
            ? bottom_panel.GlobalPosition.Y - GlobalPosition.Y - 12.0f
            : mapPosition.Y + mapSize.Y - 12.0f;
        if (hint_label != null && hint_label.Visible)
            bottom = Mathf.Min(bottom, hint_label.GlobalPosition.Y - GlobalPosition.Y - 8.0f);
        float maxY = Mathf.Max(minY, bottom - overlaySize.Y);
        float y = Mathf.Clamp(anchor.Y - 40.0f, minY, maxY);
        hover_overlay.Position = new Vector2(x, y);
        _hover_overlay_last_content_revision = hover_overlay.ContentRevision;
        _hover_overlay_last_anchor = _hover_overlay_anchor;
        _hover_overlay_layout_dirty = false;
    }

    private void _on_map_viewport_container_gui_input(InputEvent @event)
    {
        bool presentationBusy = IsPresentationBusy;
        if (_battle_board == null)
        {
            if (presentationBusy)
                AcceptEvent();
            return;
        }
        if (@event is InputEventMouseMotion motionEvent)
        {
            _hover_viewport_position = motionEvent.Position;
            if (
                presentationBusy
                && !_battle_board.IsViewportPanning()
                && motionEvent.ButtonMask == 0
            )
            {
                AcceptEvent();
                return;
            }
            if (
                _battle_board.HandleViewportMouseMotion(
                    motionEvent.Position,
                    (int)motionEvent.ButtonMask
                )
            )
            {
                _request_map_viewport_update();
                AcceptEvent();
            }
            else if (presentationBusy)
            {
                AcceptEvent();
            }
            return;
        }
        if (@event is not InputEventMouseButton mouseEvent)
        {
            if (presentationBusy)
                AcceptEvent();
            return;
        }

        bool handled = _battle_board.HandleViewportMouseButtonEvent(
            mouseEvent.Position,
            mouseEvent.ButtonIndex,
            mouseEvent.Pressed,
            presentationBusy
        );
        bool isCameraButton =
            mouseEvent.ButtonIndex
                is MouseButton.Middle
                    or MouseButton.WheelUp
                    or MouseButton.WheelDown;
        if (handled || _battle_board.IsViewportPanning() || isCameraButton)
            _request_map_viewport_update();
        if (handled || presentationBusy)
            AcceptEvent();
    }

    private void _ensure_battle_board()
    {
        if (_battle_board != null)
            return;

        _map_subviewport = new SubViewport
        {
            Name = "MapSubViewport",
            Disable3D = true,
            TransparentBg = true,
            HandleInputLocally = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        map_viewport_container.AddChild(_map_subviewport);

        _battle_background_rect = new ColorRect
        {
            Name = "BattleBackground",
            MouseFilter = MouseFilterEnum.Ignore,
            Color = BattleBoardRenderProfile.BackgroundColor,
            ZIndex = -4096,
        };
        _map_subviewport.AddChild(_battle_background_rect);

        Node boardInstance = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(this, BATTLE_BOARD_SCENE_PATH)
            .Instantiate();
        _battle_board = boardInstance as BattleBoard2D;
        if (_battle_board == null)
            return;
        _map_subviewport.AddChild(_battle_board);
        _battle_board.battle_cell_clicked += _on_battle_board_cell_clicked;
        _battle_board.battle_cell_right_clicked += _on_battle_board_cell_right_clicked;
        _battle_board.battle_cell_hovered += _on_battle_board_cell_hovered;
        _battle_board.CameraPositionChanged += _on_battle_board_camera_position_changed;
    }

    private void _on_battle_board_camera_position_changed()
    {
        _request_map_viewport_update();
        UpdateFacingChooserPosition();
    }

    private void _resize_map_viewport()
    {
        if (map_viewport_container == null || _map_subviewport == null || _battle_board == null)
            return;
        if (_map_viewport_host == null)
            return;
        // Render the board at physical pixels, counter-scaled inside the logical
        // UI host. Godot transforms mouse events into these same local pixels.
        Vector2 pixelScale = GetViewport().GetStretchTransform().Scale;
        pixelScale = new Vector2(Mathf.Max(pixelScale.X, 1.0f), Mathf.Max(pixelScale.Y, 1.0f));
        Vector2 containerSize = _map_viewport_host.Size * pixelScale;
        Vector2I viewportSize = new(
            Mathf.Max(Mathf.RoundToInt(containerSize.X), 1),
            Mathf.Max(Mathf.RoundToInt(containerSize.Y), 1)
        );
        _map_subviewport.Size = viewportSize;
        map_viewport_container.Size = viewportSize;
        map_viewport_container.Scale = Vector2.One / pixelScale;
        if (_battle_background_rect != null)
            _battle_background_rect.Size = viewportSize;
        _battle_board.SetViewportSize(viewportSize);
        _request_map_viewport_update();
    }

    private void _update_hud_layout()
    {
        _update_hud_layout_core();
        _schedule_deferred_hud_layout();
    }

    private void _schedule_deferred_hud_layout()
    {
        if (_deferred_hud_layout_queued || !IsInsideTree())
            return;
        _deferred_hud_layout_queued = true;
        CallDeferred(MethodName._run_deferred_hud_layout);
    }

    private void _run_deferred_hud_layout()
    {
        _deferred_hud_layout_queued = false;
        if (!IsInsideTree() || IsQueuedForDeletion())
            return;
        _update_hud_layout_core();
    }

    private void _update_hud_layout_core()
    {
        if (bottom_panel == null || top_bar == null || map_frame == null)
            return;
        _sync_cast_modifier_strip_visibility_without_layout();

        float viewportWidth = Size.X;
        float availableWidth = Mathf.Min(
            Mathf.Max(viewportWidth - 24.0f - _log_dock_right_inset, 310.0f),
            1360.0f
        );
        if (viewportWidth > 0.0f)
            availableWidth = Mathf.Min(availableWidth, Mathf.Max(viewportWidth - 24.0f, 0.0f));

        HBoxContainer bottomBand = bottom_panel.GetNodeOrNull<HBoxContainer>("BottomBand");
        float bandSeparation = bottomBand?.GetThemeConstant("separation") ?? 12.0f;
        float unitWidth =
            unit_card?.Visible == true ? unit_card.GetCombinedMinimumSize().X : 0.0f;
        float actionDockWidth =
            right_action_dock?.Visible == true
                ? right_action_dock.GetCombinedMinimumSize().X
                : 0.0f;
        float reservedSideWidth =
            unitWidth + (actionDockWidth > 0.0f ? actionDockWidth + bandSeparation : 0.0f);

        float skillWidth = 0.0f;
        if (skill_panel?.Visible == true)
        {
            const float panelHorizontalPadding = 20.0f;
            var skillScroll = GetNodeOrNull<ScrollContainer>("%SkillScroll");
            float scrollBarWidth = skillScroll?.GetVScrollBar()?.GetCombinedMinimumSize().X ?? 0.0f;
            int slotCount = skill_grid?.GetChildCount() ?? 0;
            float maxSkillBudget = Mathf.Max(
                availableWidth
                    - reservedSideWidth
                    - (unitWidth > 0.0f ? bandSeparation : 0.0f),
                120.0f
            );
            if (slotCount > 0 && skill_grid != null && skillScroll?.Visible == true)
            {
                float stride =
                    BattleUiTheme.SKILL_SLOT_SIZE() + skill_grid.GetThemeConstant("h_separation");
                float padding = panelHorizontalPadding + scrollBarWidth;
                int maxColumns = Mathf.Max(
                    1,
                    Mathf.FloorToInt((maxSkillBudget - padding) / stride)
                );
                skillWidth = Mathf.Min(slotCount, maxColumns) * stride + padding;
            }
            if (skill_panel.GetNodeOrNull<VBoxContainer>("SkillLayout") is VBoxContainer skillLayout)
            {
                foreach (Node childNode in skillLayout.GetChildren())
                {
                    if (childNode is not Control child || !child.Visible || child == skillScroll)
                        continue;
                    skillWidth = Mathf.Max(
                        skillWidth,
                        child.GetCombinedMinimumSize().X + panelHorizontalPadding
                    );
                }
            }
            skillWidth = Mathf.Min(skillWidth, maxSkillBudget);
        }

        float totalWidth = unitWidth;
        if (skillWidth > 0.0f)
            totalWidth += (totalWidth > 0.0f ? bandSeparation : 0.0f) + skillWidth;
        if (actionDockWidth > 0.0f)
            totalWidth += (totalWidth > 0.0f ? bandSeparation : 0.0f) + actionDockWidth;

        float width = Mathf.Min(availableWidth, totalWidth);
        const float bottomMarginOffset = -12.0f;
        bottom_panel.AnchorLeft = 0.0f;
        bottom_panel.AnchorRight = 0.0f;
        bottom_panel.OffsetLeft = 12.0f;
        bottom_panel.OffsetRight = 12.0f + width;
        bottom_panel.OffsetBottom = bottomMarginOffset;
        float minHeight = _measure_bottom_panel_min_height();
        bottom_panel.OffsetTop = bottomMarginOffset - minHeight;
        // Force immediate minimum-size re-evaluation after width updates to avoid 1-frame height lag.
        float refreshedHeight = Mathf.Max(minHeight, _measure_bottom_panel_min_height());
        bottom_panel.OffsetTop = bottomMarginOffset - refreshedHeight;

        // The board fills the screen. Only the visible HUD islands intercept input;
        // changing a resource, status, or skill selection must not resize the board.
        map_frame.OffsetTop = 0.0f;
        map_frame.OffsetBottom = 0.0f;

        if (hint_label != null)
        {
            float hintMaxWidth = Mathf.Max(viewportWidth - 24.0f - _log_dock_right_inset, 310.0f);
            float hintWidth = Mathf.Min(Mathf.Max(width, 460.0f), hintMaxWidth);
            float hintHeight = Mathf.Max(hint_label.GetCombinedMinimumSize().Y, 28.0f);
            hint_label.AnchorLeft = 0.0f;
            hint_label.AnchorRight = 0.0f;
            hint_label.AnchorTop = 1.0f;
            hint_label.AnchorBottom = 1.0f;
            hint_label.OffsetLeft = bottom_panel.OffsetLeft;
            hint_label.OffsetRight = bottom_panel.OffsetLeft + hintWidth;
            hint_label.OffsetBottom = bottom_panel.OffsetTop - 6.0f;
            hint_label.OffsetTop = hint_label.OffsetBottom - hintHeight;
        }

        _layout_mini_battle_feed();
        if (ally_overview_strip != null && GodotObject.IsInstanceValid(ally_overview_strip))
        {
            float stripHeight = Mathf.Max(
                ally_overview_strip.OffsetBottom - ally_overview_strip.OffsetTop,
                46.0f
            );
            float stripTop = GetTopBarBottomY() + 6.0f;
            ally_overview_strip.OffsetTop = stripTop;
            ally_overview_strip.OffsetBottom = stripTop + stripHeight;
        }
        if (hover_overlay?.Visible == true && _hover_preview_coord != InvalidHoverCoord)
            _hover_overlay_layout_dirty = true;
    }

    private float _measure_bottom_panel_min_height()
    {
        float height = bottom_panel?.GetCombinedMinimumSize().Y ?? 0.0f;
        if (unit_card?.Visible == true)
            height = Mathf.Max(height, unit_card.GetCombinedMinimumSize().Y);
        if (skill_panel?.Visible == true)
            height = Mathf.Max(height, skill_panel.GetCombinedMinimumSize().Y);
        if (right_action_dock?.Visible == true)
            height = Mathf.Max(height, right_action_dock.GetCombinedMinimumSize().Y);
        return height;
    }

    private void _layout_mini_battle_feed()
    {
        if (_mini_battle_feed_panel == null || !_mini_battle_feed_panel.Visible)
            return;
        float viewportWidth = Size.X;
        float feedWidth = _mini_battle_feed_collapsed
            ? 124.0f
            : Mathf.Clamp(viewportWidth * 0.24f, 240.0f, 340.0f);
        float feedLeftX = viewportWidth - 12.0f - feedWidth;
        float bottomOffset = -12.0f;
        bool overlapsHint =
            hint_label != null
            && hint_label.Visible
            && hint_label.OffsetRight + 10.0f > feedLeftX;
        bool overlapsBottom =
            bottom_panel != null
            && bottom_panel.Visible
            && bottom_panel.OffsetRight + 10.0f > feedLeftX;
        if (overlapsHint)
            bottomOffset = hint_label.OffsetTop - 6.0f;
        else if (overlapsBottom)
            bottomOffset = bottom_panel.OffsetTop - 6.0f;

        _mini_battle_feed_panel.AnchorLeft = 1.0f;
        _mini_battle_feed_panel.AnchorRight = 1.0f;
        _mini_battle_feed_panel.AnchorTop = 1.0f;
        _mini_battle_feed_panel.AnchorBottom = 1.0f;
        _mini_battle_feed_panel.OffsetRight = -12.0f;
        _mini_battle_feed_panel.OffsetLeft = -12.0f - feedWidth;
        float feedHeight = Mathf.Max(
            _mini_battle_feed_panel.GetCombinedMinimumSize().Y,
            _mini_battle_feed_collapsed ? 30.0f : 66.0f
        );
        _mini_battle_feed_panel.OffsetBottom = bottomOffset;
        _mini_battle_feed_panel.OffsetTop = bottomOffset - feedHeight;
    }

    private void _request_map_viewport_update()
    {
        _update_zoom_chip();
        if (_map_subviewport == null)
            return;
        _map_subviewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void _apply_static_skin()
    {
        AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());

        foreach (PanelContainer panel in new[] { map_frame, bottom_panel })
        {
            panel.AddThemeStyleboxOverride(
                "panel",
                _build_panel_style(
                    Colors.Transparent,
                    Colors.Transparent,
                    0,
                    0,
                    new Color(0, 0, 0, 0)
                )
            );
        }

        top_bar.AddThemeStyleboxOverride(
            "panel",
            _build_panel_style(
                Colors.Transparent,
                Colors.Transparent,
                BattleUiTheme.TOPBAR_RADIUS(),
                0,
                new Color(0, 0, 0, 0),
                BattleUiTheme.PANEL_CONTENT_MARGIN()
            )
        );

        foreach (PanelContainer paddedPanel in new[] { unit_card, skill_panel })
        {
            StyleBoxFlat paddedStyle = _build_panel_style(
                BattleUiTheme.PANEL_BG_ALT(),
                BattleUiTheme.PANEL_EDGE_SOFT(),
                BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                BattleUiTheme.PANEL_BORDER(),
                new Color(0, 0, 0, 0),
                BattleUiTheme.PANEL_CONTENT_MARGIN()
            );
            paddedStyle.ContentMarginTop = 5;
            paddedStyle.ContentMarginBottom = 5;
            paddedPanel.AddThemeStyleboxOverride("panel", paddedStyle);
        }

        if (right_action_dock != null)
        {
            StyleBoxFlat actionDockStyle = _build_panel_style(
                BattleUiTheme.PANEL_BG_ALT(),
                BattleUiTheme.PANEL_EDGE(),
                BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                BattleUiTheme.PANEL_BORDER(),
                new Color(0, 0, 0, 0),
                BattleUiTheme.PANEL_CONTENT_MARGIN()
            );
            actionDockStyle.ContentMarginTop = 6;
            actionDockStyle.ContentMarginBottom = 6;
            right_action_dock.AddThemeStyleboxOverride("panel", actionDockStyle);
        }

        _cached_portrait_frame_style = _build_panel_style(
            BattleUiTheme.PANEL_BG_DEEP(),
            BattleUiTheme.PANEL_EDGE_GLOW(),
            BattleUiTheme.PANEL_RADIUS_SMALL(),
            BattleUiTheme.PANEL_BORDER()
        );
        portrait_frame.AddThemeStyleboxOverride("panel", _cached_portrait_frame_style);

        _style_header_label(
            header_title_label,
            BattleUiTheme.FONT_HEADING(),
            BattleUiTheme.TEXT_PRIMARY()
        );
        _style_header_label(
            objective_status_label,
            BattleUiTheme.FONT_LABEL(),
            BattleUiTheme.TEXT_PRIMARY()
        );
        objective_status_label.AddThemeColorOverride(
            "font_outline_color",
            new Color(0.02f, 0.03f, 0.05f, 0.96f)
        );
        objective_status_label.AddThemeConstantOverride("outline_size", 3);
        Color objectiveBg = BattleUiTheme.PANEL_BG_DEEP();
        objectiveBg.A = 0.88f;
        StyleBoxFlat objectiveCapsuleStyle = _build_panel_style(
            objectiveBg,
            BattleUiTheme.PANEL_EDGE(),
            BattleUiTheme.PANEL_RADIUS_SMALL(),
            1
        );
        objectiveCapsuleStyle.ContentMarginLeft = 10;
        objectiveCapsuleStyle.ContentMarginRight = 10;
        objectiveCapsuleStyle.ContentMarginTop = 4;
        objectiveCapsuleStyle.ContentMarginBottom = 4;
        objective_status_label.AddThemeStyleboxOverride("normal", objectiveCapsuleStyle);
        _style_header_label(tu_label, BattleUiTheme.FONT_HEADING(), BattleUiTheme.TEXT_PRIMARY());
        _style_header_label(
            ready_label,
            BattleUiTheme.FONT_HEADING(),
            BattleUiTheme.TEXT_PRIMARY()
        );
        _style_header_label(
            mode_value_label,
            BattleUiTheme.FONT_HEADING(),
            BattleUiTheme.TEXT_PRIMARY()
        );
        _style_header_label(
            unit_name_label,
            BattleUiTheme.FONT_TITLE(),
            BattleUiTheme.TEXT_PRIMARY()
        );
        _style_header_label(
            unit_role_label,
            BattleUiTheme.FONT_LABEL(),
            BattleUiTheme.TEXT_SECONDARY()
        );
        _style_header_label(
            skill_subtitle_label,
            BattleUiTheme.FONT_LABEL(),
            BattleUiTheme.TEXT_SECONDARY()
        );
        _style_header_label(
            portrait_glyph_label,
            BattleUiTheme.FONT_GLYPH(),
            BattleUiTheme.TEXT_PRIMARY()
        );
        _style_stat_label(hp_value_label);
        _style_stat_label(stamina_value_label);
        _style_stat_label(mp_value_label);
        _style_stat_label(aura_value_label);
        _style_ap_value_label(ap_value_label);
        _style_ap_prefix_label();

        _apply_chip_skin(round_chip, BattleUiTheme.PANEL_EDGE_SOFT());
        _apply_chip_skin(mode_chip, BattleUiTheme.PANEL_EDGE_SOFT());
        if (_zoom_chip != null)
        {
            _apply_chip_skin(_zoom_chip, BattleUiTheme.PANEL_EDGE_SOFT());
            _style_header_label(
                _zoom_value_label,
                BattleUiTheme.FONT_HEADING(),
                BattleUiTheme.TEXT_SECONDARY()
            );
        }

        _apply_cached_progress_bar_skin(hp_bar, BattleUiTheme.RESOURCE_HP());
        _apply_cached_progress_bar_skin(stamina_bar, BattleUiTheme.RESOURCE_STAMINA());
        _apply_cached_progress_bar_skin(mp_bar, BattleUiTheme.RESOURCE_MP());
        _apply_cached_progress_bar_skin(aura_bar, BattleUiTheme.RESOURCE_AURA());
    }

    private void _set_placeholder_state()
    {
        _battleEquipmentSnapshot = null;
        _equipment_melee_status = BattleHudEquipmentMeleeStatusSnapshot.Hidden;
        _battleEquipmentBackpackEntriesByIndex.Clear();
        _battle_equipment_feedback_text = "";
        _selected_backpack_instance_id = "";
        _selected_backpack_slot_id = "";
        _focus_unit_id = "";
        _focus_unit_coord = InvalidHoverCoord;
        _last_snapshot_hint_text = "";
        _last_snapshot_mode_text = "手动";
        _presentation_busy_visual_active = false;
        _presentation_buffered_skill_slot_index = -1;
        _buffered_action_hint = "";
        if (resolve_button != null)
            resolve_button.Modulate = Colors.White;
        if (_tactical_action_strip != null)
            _tactical_action_strip.Modulate = Colors.White;
        if (mode_chip != null)
            _apply_chip_skin(mode_chip, BattleUiTheme.PANEL_EDGE_SOFT());
        SyncSkillGridBusyVisualState(false, -1);
        header_title_label.Text = "遭遇战";
        objective_status_label.Text = "";
        objective_status_label.TooltipText = "";
        objective_status_label.Visible = false;
        tu_label.Text = "TU --";
        ready_label.Text = "就绪 0";
        mode_value_label.Text = "手动";
        unit_name_label.Text = "待命";
        unit_role_label.Text = "未选中单位";
        _clear_focus_portrait_binding();
        portrait_glyph_label.Text = "?";
        portrait_glyph_label.Visible = true;
        _set_progress_bar_values(hp_bar, hp_value_label, 0, 1, "HP", BattleUiTheme.RESOURCE_HP());
        _set_progress_bar_values(stamina_bar, stamina_value_label, 0, 1, "体力", BattleUiTheme.RESOURCE_STAMINA());
        _set_progress_bar_values(mp_bar, mp_value_label, 0, 1, "MP", BattleUiTheme.RESOURCE_MP());
        _set_progress_bar_values(aura_bar, aura_value_label, 0, 1, "斗气", BattleUiTheme.RESOURCE_AURA());
        _rebuild_ap_dots(0, 2);
        mp_bar.Visible = false;
        mp_value_label.Visible = false;
        aura_bar.Visible = false;
        aura_value_label.Visible = false;
        skill_subtitle_label.Text = PLACEHOLDER_SKILL_SUBTITLE;
        skill_subtitle_label.TooltipText = "";
        _show_skill_subtitle = false;
        _castModifierStripPresenter?.ResetPlaceholderState();
        UpdateSkillHeaderVisibility();
        _timeline_unit_ids_by_slot.Clear();
        if (barrier_status_label != null)
        {
            barrier_status_label.Text = "";
            barrier_status_label.Visible = false;
        }
        if (_barrier_status_pill != null)
            _barrier_status_pill.Visible = false;
        _rebuild_fate_badges(Array.Empty<BattleHudFateBadgeSnapshot>());
        _rebuild_status_badges(Array.Empty<BattleHudStatusEffectSnapshot>());
        _rebuild_skill_grid(Array.Empty<BattleHudSkillSlotSnapshot>());
        _rebuild_timeline_row(Array.Empty<BattleHudQueueEntrySnapshot>());
        _apply_command_dock(BattleHudSnapshot.Empty);
        RefreshPredeterminedRollButton();
        _refresh_battle_equipment_ui();
    }

    internal void _apply_snapshot(BattleHudSnapshot snapshot)
    {
        if (snapshot == null || snapshot.IsEmpty)
        {
            _set_placeholder_state();
            return;
        }
        _battleEquipmentSnapshot = snapshot.EquipmentPanel;
        BattleHudGearSetHudSnapshot gearSetHud = snapshot.GearSetHud;
        _equipment_melee_status =
            gearSetHud?.ActiveUnitMeleeStatus ?? snapshot.EquipmentMeleeStatus;
        header_title_label.Text = string.IsNullOrEmpty(snapshot.HeaderTitle)
            ? "遭遇战"
            : snapshot.HeaderTitle;
        BattleHudObjectiveProgressSnapshot objectiveProgress =
            snapshot.ObjectiveProgress;
        bool hasObjectiveProgress = objectiveProgress?.IsValid == true;
        objective_status_label.Text = hasObjectiveProgress
            ? $"{objectiveProgress.Title} · {objectiveProgress.ProgressText}"
            : "";
        objective_status_label.TooltipText = hasObjectiveProgress
            ? objectiveProgress.ProgressText
            : "";
        objective_status_label.Visible = hasObjectiveProgress;
        tu_label.Text = snapshot.RoundBadge?.TuText ?? "TU --";
        ready_label.Text = snapshot.RoundBadge?.ReadyText ?? "就绪 0";
        round_chip.TooltipText = ready_label.Text;
        _last_snapshot_mode_text = string.IsNullOrEmpty(snapshot.ModeText)
            ? "手动"
            : snapshot.ModeText;
        if (!_presentation_busy_visual_active)
            mode_value_label.Text = _last_snapshot_mode_text;
        _refresh_focus_unit_card(snapshot.FocusUnit);
        _rebuild_timeline_row(snapshot.QueueEntries);
        _rebuild_skill_grid(snapshot.SkillSlots, snapshot.EquipmentPanel.ActiveUnitId);
        skill_subtitle_label.Text = snapshot.SkillSubtitle;
        skill_subtitle_label.TooltipText = snapshot.SelectedSkillPreviewTooltipText;
        _show_skill_subtitle = ShouldShowSkillSubtitle(snapshot);
        if (gearSetHud?.HasSelectionProjection == true)
        {
            _castModifierStripPresenter?.ApplyAll(
                gearSetHud.CastModifiers,
                _equipment_melee_status
            );
        }
        else
        {
            _refresh_equipment_spell_option();
            _refresh_equipment_melee_selection();
            _refresh_equipment_ranged_augment();
        }
        UpdateSkillHeaderVisibility();
        skill_panel.TooltipText = string.Join("\n", new[]
        {
            snapshot.SkillSubtitle,
            snapshot.SelectedSkillPreviewTooltipText,
            snapshot.BarrierSummaryText,
            snapshot.HintText,
        }.Where(text => !string.IsNullOrEmpty(text)));
        _rebuild_fate_badges(snapshot.SelectedSkillFateBadges);
        _apply_command_dock(snapshot);
        if (gearSetHud?.HasSelectionProjection == true)
            _tacticalGearActionPresenter?.ApplyTacticalActions(gearSetHud.TacticalActions);
        else
            RefreshPredeterminedRollButton();
        RefreshSearchButton();
        _refresh_battle_equipment_ui();
    }

    private void _refresh_equipment_spell_option()
    {
        RefreshEquipmentInsightSelection();
        RefreshHuntCaptureSelection();
        BattleEquipmentSpellOptionSnapshot option =
            _runtime_proxy?.GetSelectedEquipmentSpellOption()
            ?? BattleEquipmentSpellOptionSnapshot.None;
        ApplyEquipmentSpellOption(option);
    }

    internal void ApplyEquipmentSpellOptionForTest(BattleEquipmentSpellOptionSnapshot option) =>
        ApplyEquipmentSpellOption(option);

    private void ApplyEquipmentSpellOption(BattleEquipmentSpellOptionSnapshot option) =>
        _castModifierStripPresenter?.ApplySpellOption(option);

    private void _refresh_equipment_ranged_augment() =>
        ApplyEquipmentRangedAugmentSelection(
            _runtime_proxy?.GetSelectedEquipmentRangedAugmentSelection()
            ?? BattleEquipmentRangedAugmentSelectionSnapshot.Empty
        );

    internal void ApplyEquipmentRangedAugmentSelectionForTest(
        BattleEquipmentRangedAugmentSelectionSnapshot selection
    ) => ApplyEquipmentRangedAugmentSelection(selection);

    private void ApplyEquipmentRangedAugmentSelection(
        BattleEquipmentRangedAugmentSelectionSnapshot selection
    ) => _castModifierStripPresenter?.ApplyRangedAugmentSelection(selection);

    private static bool HasValidSkillSubtitleText(string text)
    {
        string trimmed = text?.Trim() ?? "";
        return !string.IsNullOrEmpty(trimmed)
            && !string.Equals(trimmed, PLACEHOLDER_SKILL_SUBTITLE, StringComparison.Ordinal);
    }

    private static bool ShouldShowSkillSubtitle(BattleHudSnapshot snapshot)
    {
        if (snapshot == null || !HasValidSkillSubtitleText(snapshot.SkillSubtitle))
            return false;
        if (snapshot.CommandDock?.ClearSkillEnabled == true)
            return true;
        if (
            !string.IsNullOrEmpty(snapshot.SkillTitle)
            && !string.Equals(snapshot.SkillTitle, "技能矩阵", StringComparison.Ordinal)
        )
            return true;
        if (
            !string.IsNullOrEmpty(snapshot.SelectedSkillHitPreviewText)
            || !string.IsNullOrEmpty(snapshot.SelectedSkillDamagePreviewText)
            || !string.IsNullOrEmpty(snapshot.SelectedSkillSaveBranchPreviewText)
        )
            return true;
        foreach (BattleHudSkillSlotSnapshot slot in snapshot.SkillSlots)
        {
            if (slot?.IsSelected == true)
                return true;
        }
        return false;
    }

    private void UpdateSkillHeaderVisibility()
    {
        bool showSpellOptions =
            _castModifierStripPresenter?.ShowSpellOption == true
            || _castModifierStripPresenter?.ShowPreparedSpellOption == true;
        bool hasSubtitle = HasValidSkillSubtitleText(skill_subtitle_label?.Text);
        bool showSubtitle = _show_skill_subtitle && hasSubtitle;
        if (skill_subtitle_label != null)
            skill_subtitle_label.Visible = showSubtitle || (showSpellOptions && hasSubtitle);
        _castModifierStripPresenter?.SyncSpellOptionsVisibility();
        if (skill_header != null)
            skill_header.Visible = showSubtitle || showSpellOptions;
    }

    // Region A — resolve button in the TopBar right cell; regions B/C — the command
    // band and the hint/log info rows inside the skill panel column. Built in code so
    // each button's enable state and emitted signal stay together. The panel stays a
    // pure renderer: buttons emit panel-level signals, WorldMapSystem routes them.
    private void _set_progress_bar_values(
        ProgressBar progress_bar,
        Label value_label,
        int current_value,
        int max_value,
        string label_prefix,
        Color? fill_color = null
    )
    {
        int safeMax = Mathf.Max(max_value, 1);
        progress_bar.MaxValue = safeMax;
        progress_bar.Value = Mathf.Clamp(current_value, 0, safeMax);
        _apply_cached_progress_bar_skin(progress_bar, fill_color ?? Colors.White);
        value_label.VerticalAlignment = VerticalAlignment.Center;
        value_label.Text = $"{label_prefix} {current_value}/{safeMax}";
    }

    private void _apply_cached_progress_bar_skin(ProgressBar progressBar, Color fillColor)
    {
        if (progressBar == null)
            return;
        progressBar.ShowPercentage = false;
        _cached_progress_bar_bg_style ??= _build_button_style(
            BattleUiTheme.PANEL_BG_DEEP(),
            BattleUiTheme.PANEL_EDGE_SOFT(),
            3,
            1
        );
        if (!_cached_progress_bar_fill_styles.TryGetValue(fillColor, out StyleBoxFlat fillStyle))
        {
            fillStyle = _build_button_style(
                fillColor.Darkened(0.06f),
                fillColor.Lightened(0.08f),
                3,
                0
            );
            _cached_progress_bar_fill_styles[fillColor] = fillStyle;
        }
        if (progressBar.GetThemeStylebox("background") != _cached_progress_bar_bg_style)
            progressBar.AddThemeStyleboxOverride("background", _cached_progress_bar_bg_style);
        if (progressBar.GetThemeStylebox("fill") != fillStyle)
            progressBar.AddThemeStyleboxOverride("fill", fillStyle);
    }

    private Texture2D _resolve_unit_portrait_texture(StringName spriteAssetId)
    {
        if (StringNameIsEmpty(spriteAssetId))
            return null;
        if (_unit_portrait_texture_cache.TryGetValue(spriteAssetId, out Texture2D cached))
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
        _unit_portrait_texture_cache[spriteAssetId] = texture;
        return texture;
    }

    private static void _configure_cropped_portrait_texture_rect(
        TextureRect textureRect,
        Texture2D texture,
        bool squareFrame
    )
    {
        textureRect.Texture = texture;
        Vector2 texSize = texture.GetSize();
        bool isTallHumanoid = texSize.X > 0.0f && texSize.Y > texSize.X * 1.15f;
        textureRect.LayoutMode = 1;
        textureRect.AnchorLeft = 0.0f;
        textureRect.AnchorRight = 1.0f;
        textureRect.AnchorTop = 0.0f;
        textureRect.AnchorBottom = isTallHumanoid ? (squareFrame ? 1.72f : 1.38f) : 1.0f;
        textureRect.OffsetLeft = 0.0f;
        textureRect.OffsetTop = 0.0f;
        textureRect.OffsetRight = 0.0f;
        textureRect.OffsetBottom = 0.0f;
    }

    private void _clear_cached_styleboxes()
    {
        _cached_progress_bar_bg_style = null;
        _cached_progress_bar_fill_styles.Clear();
        _cached_portrait_frame_style = null;
        _cached_reaction_badge_active_style = null;
        _cached_reaction_badge_empty_style = null;
        _cached_chip_styles.Clear();
        _cached_pip_dot_styles.Clear();
        _cached_fate_badge_styles.Clear();
        _cached_timeline_button_styles.Clear();
        _cached_skill_slot_hover_style = null;
        _cached_skill_slot_pressed_style = null;
    }

    private static void _clear_container(Node container)
    {
        if (container == null)
            return;
        foreach (Node child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }

    internal static PackedScene BattleBoardSceneForTest() =>
        EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(BATTLE_BOARD_SCENE_PATH);

    private static List<Vector2I> CloneVector2IList(IEnumerable<Vector2I> source) =>
        source != null ? new List<Vector2I>(source) : new List<Vector2I>();

    private static List<StringName> CloneStringNameList(IEnumerable<StringName> source)
    {
        var result = new List<StringName>();
        if (source == null)
            return result;
        foreach (StringName value in source)
        {
            if (!StringNameIsEmpty(value))
                result.Add(value);
        }
        return result;
    }

    private static StringName NormalizeStringName(StringName value) => value ?? new StringName("");

    private static bool StringNameIsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());

}
