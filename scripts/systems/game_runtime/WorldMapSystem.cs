using Godot;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

[GlobalClass]
public partial class WorldMapSystem : Control, IApplicationShutdownParticipant
{
    private const string ApplicationShutdownParticipantId = "world-map-system";
    private const ApplicationShutdownParticipantStage ApplicationShutdownStage =
        ApplicationShutdownParticipantStage.Runtime;
    private const int ApplicationShutdownOrder = 0;
    private const float WORLD_MOVE_REPEAT_INTERVAL = 0.16f;
    private const float BATTLE_CAMERA_PAN_VIEWPORT_SPEED = 0.65f;
    private const string STARTUP_SCENE_SETTING = "application/run/main_scene";
    private const string BATTLE_LOADING_LABEL_TEXT = "正在进入战场…";
    private const string BATTLE_LOADING_STATUS_PREPARING = "正在构筑战场地形与单位部署…";
    private const string BATTLE_LOADING_STATUS_ASSETS = "正在载入战场资源与战术视图…";
    private const string BATTLE_LOADING_STATUS_READY = "战场已就绪，即将进入…";
    private static readonly Color BATTLE_LOADING_TEXT_COLOR = new(0.91f, 0.88f, 0.81f, 1.0f);
    private static readonly Color BATTLE_LOADING_STATUS_TEXT_COLOR = new(
        0.75f,
        0.71f,
        0.63f,
        0.95f
    );
    private static readonly Color BATTLE_LOADING_PERCENT_TEXT_COLOR = new(
        0.84f,
        0.72f,
        0.48f,
        0.96f
    );
    private static readonly Color BATTLE_LOADING_BAR_BG_COLOR = new(0.06f, 0.075f, 0.095f, 0.95f);
    private static readonly Color BATTLE_LOADING_BAR_FILL_COLOR = new(0.74f, 0.58f, 0.31f, 1.0f);
    private static readonly Color BATTLE_LOADING_BAR_BORDER_COLOR = new(0.56f, 0.46f, 0.31f, 0.65f);
    private static readonly Color QUEST_BADGE_GOLD_COLOR = new(0.96f, 0.82f, 0.42f, 1.0f);
    private static readonly Color QUEST_TRACKER_CLAIMABLE_COLOR = new(0.96f, 0.82f, 0.42f, 1.0f);
    private static readonly Color QUEST_TRACKER_ACTIVE_COLOR = new(0.95f, 0.89f, 0.72f, 1.0f);
    private const float BATTLE_LOADING_PROGRESS_MIN = 0.0f;
    private const float BATTLE_LOADING_PROGRESS_MAX = 100.0f;
    private const string BATTLE_LOADING_MODAL_ID = "battle_loading";
    private const string ContingencySetupWindowScenePath =
        "res://scenes/ui/contingency_setup_window.tscn";
    private const string DisplaySettingsWindowScenePath =
        "res://scenes/ui/display_settings_window.tscn";
    private const string SaveListWindowScenePath =
        "res://scenes/ui/save_list_window.tscn";
    private const string WorldMapScenePath =
        "res://scenes/main/world_map.tscn";
    private const float LOG_DOCK_DESIGN_BOTTOM_MARGIN = 60.0f;
    private const float LOG_DOCK_DESIGN_RIGHT_MARGIN = 12.0f;
    private const float LOG_DOCK_MIN_HEIGHT = 360.0f;
    private const float LOG_DOCK_MAX_HEIGHT = 520.0f;
    private const float LOG_DOCK_BATTLE_TOP_MARGIN = 96.0f;
    private const float LOG_DOCK_BATTLE_BOTTOM_MARGIN = 184.0f;
    private const float WORLD_HUD_STATUS_GAP = 10.0f;
    private const float STATUS_PANEL_FALLBACK_BOTTOM_Y = 44.0f;
    private const float LEFT_HUD_COLUMN_RIGHT_EDGE = 356.0f;
    private const float QUEST_TOAST_MAX_WIDTH = 560.0f;
    private const float QUEST_TOAST_MIN_WIDTH = 280.0f;

    public WorldMapView world_map_view;
    public Control map_viewport;
    public BattleMapPanel battle_map_panel;
    public RuntimeLogDock runtime_log_dock;
    public Control status_panel;
    public Label status_label;
    public SettlementWindow settlement_window;
    public QuestBoardWindow quest_board_window;
    public ShopWindow shop_service_modal;
    public ShopWindow forge_service_modal;
    public ShopWindow stagecoach_service_modal;
    // Dedicated modal for NPC quest offers; driven by RuntimeModalKind.NpcQuestOffer.
    public NpcQuestOfferDialog npc_quest_offer_dialog;
    public QuestJournalWindow quest_journal_window;
    public Button quest_button;
    public CharacterInfoWindow character_info_window;
    public PartyManagementWindow party_management_window;
    public ContingencySetupWindow contingency_setup_window;
    public PartyWarehouseWindow party_warehouse_window;
    public PromotionChoiceWindow promotion_choice_window;
    public MasteryRewardWindow character_reward_window;
    public BattleLootSettlementWindow battle_loot_settlement_window;
    public SubmapEntryWindow submap_entry_window;
    public DisplaySettingsWindow display_settings_window;
    public SaveListWindow save_list_window;
    private readonly DisplaySettingsService _display_settings_service = new();
    private DisplaySettingsService.DisplaySettings _display_settings;
    private VBoxContainer _left_hud_column;
    public Control submap_hint_panel;
    public Label submap_hint_label;
    public Button submap_return_button;
    public Control bottom_action_bar;
    private Control _bottom_actions_container;
    private Control _bottom_actions_spacer;
    public Button party_button;
    public Button promotion_reminder_button;
    public Button menu_button;
    private SystemMenuOverlay _world_system_menu;
    private Control _quest_tracker_panel;
    private Control _quest_tracker_body;
    private Label _quest_tracker_title;
    private Button _quest_tracker_toggle_button;
    private Label _quest_tracker_objectives;
    private Label _quest_tracker_hint;
    private Button _quest_tracker_open_button;
    private bool _quest_tracker_collapsed;
    private Control _quest_toast_panel;
    private Label _quest_toast_label;
    private long _last_consumed_world_notification_seq;
    private readonly Queue<WorldNotificationEntry> _quest_toast_queue = new();
    private bool _is_quest_toast_active;
    private string _last_enqueued_toast_message = "";
    private Tween _quest_toast_tween;
    public Control battle_loading_overlay;
    public Label battle_loading_label;
    public Label battle_loading_status_label;
    public ProgressBar battle_loading_progress_bar;
    public Label battle_loading_percent_label;
    private StyleBoxFlat _battleLoadingBarBgStyle;
    private StyleBoxFlat _battleLoadingBarFillStyle;
    private Control _statusBarAccent;
    private Control _bottomActionBarAccent;

    private enum BufferedBattleInputKind
    {
        None = 0,
        SelectSkillSlot,
        WaitOrResolve,
        ResetFocus,
        Retreat,
    }

    public GameSession _game_session;
    public GameRuntimeFacade _runtime;
    internal WorldMapRuntimeProxy _runtime_proxy = new WorldMapRuntimeProxy();
    public List<Key> _held_world_move_keys = new();
    public float _world_move_repeat_timer;
    private readonly HashSet<Key> _held_battle_camera_pan_keys = new();
    private BufferedBattleInputKind _buffered_battle_input_kind = BufferedBattleInputKind.None;
    private int _buffered_battle_skill_slot_index = -1;
    private StringName _buffered_battle_id = "";
    private string _buffered_battle_input_hint = "";
    private bool _flushing_buffered_battle_input;
    private ApplicationLifetimeCoordinator _applicationLifetimeCoordinator;
    private bool _signalsConnected;
    private bool _closed;

    string IApplicationShutdownParticipant.ShutdownParticipantId =>
        ApplicationShutdownParticipantId;

    ApplicationShutdownParticipantStage IApplicationShutdownParticipant.ShutdownStage =>
        ApplicationShutdownStage;

    int IApplicationShutdownParticipant.ShutdownOrder => ApplicationShutdownOrder;

    ValueTask IApplicationShutdownParticipant.CloseForApplicationShutdownAsync(
        ShutdownReport report
    )
    {
        CloseRuntimeOwner(report);
        return ValueTask.CompletedTask;
    }

    public override void _Ready()
    {
        _game_session = GetTree()?.Root.GetNodeOrNull<GameSession>("GameSession");
        if (_game_session == null)
        {
            GameLog.Error("World map requires the GameSession autoload.", "worldmap.missing_session", "worldmap");
            return;
        }
        if (!_game_session.HasActiveWorld())
        {
            GameLog.Error("World map requires an active save loaded in GameSession.", "worldmap.no_active_save", "worldmap");
            return;
        }
        if (_game_session.GetGenerationDefinition() == null)
        {
            GameLog.Error("GameSession is missing an active world generation definition.", "worldmap.missing_generation_definition", "worldmap");
            return;
        }

        BindNodes();
        EnsureWorldSystemMenu();
        EnsureWorldNavigationWidgets();
        var runtime = new GameRuntimeFacade();
        runtime.Setup(_game_session);
        _runtime = runtime;
        var proxy = new WorldMapRuntimeProxy();
        _runtime_proxy = proxy;
        proxy.Setup(_runtime, this);
        _last_consumed_world_notification_seq = _runtime_proxy.GetLatestWorldNotificationSequence();
        RegisterApplicationShutdownParticipant();

        battle_map_panel.SetupRuntimeContext(_runtime_proxy, _runtime);

        Resized += _update_responsive_log_layout;
        if (status_panel != null)
            status_panel.Resized += _update_responsive_log_layout;
        _signalsConnected = true;
        if (runtime_log_dock != null)
            runtime_log_dock.panel_layout_changed += _update_responsive_log_layout;
        _update_responsive_log_layout();
        CallDeferred(MethodName._update_responsive_log_layout);

        battle_map_panel.battle_loading_state_changed += _on_battle_loading_state_changed;
        battle_map_panel.HideBattle();
        runtime_log_dock?.ClearLogs();
        _apply_battle_loading_overlay_skin();
        _apply_world_hud_skin();
        _set_battle_loading_overlay(false, 0.0f);

        GameContentCatalog contentCatalog = _game_session.GetContentCatalogTyped();
        party_management_window.SetAchievementDefs(contentCatalog.GetAchievementDefsTyped());
        party_management_window.SetItemDefs(contentCatalog.GetItemDefsTyped());
        party_management_window.SetTraitDefs(contentCatalog.GetTraitDefsTyped());
        party_management_window.SetSkillDefinitions(contentCatalog.GetSkillDefinitionsTyped());
        contingency_setup_window.SetDisplayDefinitions(contentCatalog.GetSkillDefinitionsTyped(), contentCatalog.GetItemDefsTyped());
        party_management_window.SetProfessionDefs(contentCatalog.GetProfessionDefsTyped());
        party_management_window.SetIdentityCatalog(contentCatalog.GetProgressionIdentityCatalogTyped());
        party_management_window.SetStartingBoonDefinitions(
            contentCatalog.GetStartingBoonDefinitionsTyped()
        );
        party_management_window.SetExplorationToolProviders(
            memberId => _runtime_proxy.GetExplorationToolSnapshot(memberId),
            (memberId, checkKind, difficultyClass) =>
                _runtime_proxy.RunManualAbilityCheck(memberId, checkKind, difficultyClass)
        );

        ConnectSignals();
        world_map_view.Configure(
            _runtime_proxy.GetGridSystem(),
            _runtime_proxy.GetFogSystem(),
            _runtime_proxy.GetWorldRuntimeData(),
            _runtime_proxy.GetPlayerCoord(),
            _runtime_proxy.GetSelectedCoord(),
            _runtime_proxy.IsPlayerVisibleOnWorldMap(),
            _runtime_proxy.GetPlayerFactionId()
        );
        ConfigureWorldMinimapFromRuntime();
        WorldRuntimeViewModel initialWorldViewModel = _runtime_proxy.GetWorldRuntimeViewModel(0);
        world_map_view.SetWorldRenderMetadata(
            initialWorldViewModel.WorldStep,
            initialWorldViewModel.ActiveQuestEncounterAnchorIds,
            initialWorldViewModel.EncounterRiskLevels
        );
        RenderFromRuntime(true);
    }

    public override void _ExitTree() => CloseRuntimeOwner();

    private void CloseRuntimeOwner(ShutdownReport shutdownReport = null, bool sessionReplaced = false)
    {
        if (_closed)
        {
            UnregisterApplicationShutdownParticipant();
            return;
        }
        _closed = true;
        UnregisterApplicationShutdownParticipant();

        try
        {
            if (_signalsConnected)
            {
                _signalsConnected = false;
                DisconnectSignals();
            }
            if (battle_map_panel != null)
            {
                battle_map_panel.CancelPresentationPlayback(BattleMapPanel.PresentationEndReason.Disposed);
                battle_map_panel.SetupRuntimeContext(null, null);
            }
        }
        finally
        {
            WorldMapRuntimeProxy runtimeProxy = _runtime_proxy;
            GameRuntimeFacade runtime = _runtime;
            _runtime_proxy = null;
            _runtime = null;
            try
            {
                runtimeProxy?.Dispose();
            }
            finally
            {
                if (sessionReplaced)
                {
                    runtime?.CloseAfterSessionReplacement();
                }
                else if (runtime != null && shutdownReport != null)
                {
                    int finalSaveError = runtime.CloseForApplicationShutdown();
                    if (finalSaveError != (int)Error.Ok)
                    {
                        shutdownReport.RecordFailure(
                            "runtime-final-save:world-map",
                            $"GameRuntimeFacade final save failed with {(Error)finalSaveError}."
                        );
                    }
                }
                else
                {
                    runtime?.Dispose();
                }
                _clear_world_move_hold();
                CancelWorldAutoWalk();
                _clear_battle_camera_pan_hold();
                ClearBufferedBattleInput(syncVisual: false);
                KillQuestToastTween();
                ClearNodeRefs();
                _game_session = null;
            }
        }
    }

    private void RegisterApplicationShutdownParticipant()
    {
        ApplicationLifetimeCoordinator coordinator = GetTree()
            ?.Root.GetNodeOrNull<ApplicationLifetimeCoordinator>(
                "ApplicationLifetimeCoordinator"
            );
        if (coordinator == null)
        {
            throw new InvalidOperationException(
                "WorldMapSystem requires ApplicationLifetimeCoordinator."
            );
        }

        coordinator.RegisterParticipant(this);
        _applicationLifetimeCoordinator = coordinator;
    }

    private void UnregisterApplicationShutdownParticipant()
    {
        ApplicationLifetimeCoordinator coordinator = _applicationLifetimeCoordinator;
        _applicationLifetimeCoordinator = null;
        if (coordinator == null || !GodotObject.IsInstanceValid(coordinator))
            return;

        coordinator.UnregisterParticipant(this);
    }

    private float GetStatusPanelBottomY()
    {
        if (
            status_panel != null
            && GodotObject.IsInstanceValid(status_panel)
            && status_panel.Size.Y > 0.0f
        )
        {
            return status_panel.Position.Y + status_panel.Size.Y;
        }
        return STATUS_PANEL_FALLBACK_BOTTOM_Y;
    }

    private void LayoutQuestToastPanel(
        Vector2 viewportSize,
        float topY,
        float rightDockOccupiedWidth
    )
    {
        if (_quest_toast_panel == null || !GodotObject.IsInstanceValid(_quest_toast_panel))
            return;
        if (viewportSize.X <= 0.0f)
            return;

        float leftSafeEdge =
            _left_hud_column != null
            && GodotObject.IsInstanceValid(_left_hud_column)
            && _left_hud_column.Visible
                ? LEFT_HUD_COLUMN_RIGHT_EDGE + 12.0f
                : 24.0f;
        float rightSafeEdge = Mathf.Max(
            leftSafeEdge + QUEST_TOAST_MIN_WIDTH,
            viewportSize.X - rightDockOccupiedWidth - 12.0f
        );
        float availableWidth = Mathf.Max(rightSafeEdge - leftSafeEdge, QUEST_TOAST_MIN_WIDTH);
        float toastWidth = Mathf.Clamp(
            availableWidth,
            Mathf.Min(QUEST_TOAST_MIN_WIDTH, availableWidth),
            QUEST_TOAST_MAX_WIDTH
        );
        float centerX = viewportSize.X * 0.5f;
        float leftX = centerX - toastWidth * 0.5f;
        if (leftX < leftSafeEdge)
            leftX = leftSafeEdge;
        if (leftX + toastWidth > rightSafeEdge)
            leftX = Mathf.Max(leftSafeEdge, rightSafeEdge - toastWidth);

        _quest_toast_panel.AnchorLeft = 0.0f;
        _quest_toast_panel.AnchorRight = 0.0f;
        _quest_toast_panel.AnchorTop = 0.0f;
        _quest_toast_panel.AnchorBottom = 0.0f;
        if (_quest_toast_label != null && GodotObject.IsInstanceValid(_quest_toast_label))
        {
            _quest_toast_label.CustomMinimumSize = new Vector2(
                Mathf.Max(toastWidth - 40.0f, 120.0f),
                0.0f
            );
        }
        _quest_toast_panel.CustomMinimumSize = new Vector2(toastWidth, 0.0f);
        float panelHeight = Mathf.Max(_quest_toast_panel.GetCombinedMinimumSize().Y, 36.0f);
        _quest_toast_panel.OffsetLeft = leftX;
        _quest_toast_panel.OffsetRight = leftX + toastWidth;
        _quest_toast_panel.OffsetTop = topY;
        _quest_toast_panel.OffsetBottom = topY + panelHeight;
        _quest_toast_panel.Size = new Vector2(toastWidth, panelHeight);
        SyncQuestToastExclusionRect();
    }

    public void _update_responsive_log_layout()
    {
        if (runtime_log_dock == null || map_viewport == null)
            return;
        Vector2 viewportSize = Size;
        if (viewportSize.X <= 0.0f || viewportSize.Y <= 0.0f)
            return;
        float panelWidth = runtime_log_dock.GetResponsivePanelWidth(viewportSize.X);
        float rightMargin = LOG_DOCK_DESIGN_RIGHT_MARGIN;
        bool isBattleActive = _runtime_proxy != null && _runtime_proxy.IsBattleActive();
        float worldHudTopY = GetStatusPanelBottomY() + WORLD_HUD_STATUS_GAP;
        float topMargin = worldHudTopY;
        float bottomMargin = LayoutWorldMinimapAndComputeLogBottomMargin(
            viewportSize,
            isBattleActive
        );
        if (isBattleActive && battle_map_panel != null)
        {
            topMargin = Mathf.Max(
                LOG_DOCK_BATTLE_TOP_MARGIN,
                battle_map_panel.GetTopBarBottomY() + 8.0f
            );
            bottomMargin = Mathf.Max(
                LOG_DOCK_BATTLE_BOTTOM_MARGIN,
                battle_map_panel.GetBottomHudReservedHeight() + 12.0f
            );
        }
        else if (isBattleActive)
        {
            topMargin = LOG_DOCK_BATTLE_TOP_MARGIN;
            bottomMargin = LOG_DOCK_BATTLE_BOTTOM_MARGIN;
        }
        float availableHeight = Mathf.Max(viewportSize.Y - topMargin - bottomMargin, 0.0f);
        float preferredHeight = runtime_log_dock.GetPreferredHeight(
            availableHeight,
            LOG_DOCK_MIN_HEIGHT
        );
        if (!runtime_log_dock.IsCollapsed())
            preferredHeight = Mathf.Clamp(
                preferredHeight,
                Mathf.Min(LOG_DOCK_MIN_HEIGHT, availableHeight),
                Mathf.Min(isBattleActive ? LOG_DOCK_MAX_HEIGHT : 360.0f, availableHeight)
            );
        Vector2 panelSize = new(panelWidth, preferredHeight);

        runtime_log_dock.AnchorLeft = 1.0f;
        runtime_log_dock.AnchorTop = 0.0f;
        runtime_log_dock.AnchorRight = 1.0f;
        runtime_log_dock.AnchorBottom = 0.0f;
        runtime_log_dock.OffsetLeft = -rightMargin - panelSize.X;
        runtime_log_dock.OffsetTop = topMargin;
        runtime_log_dock.OffsetRight = -rightMargin;
        runtime_log_dock.OffsetBottom = topMargin + panelSize.Y;
        runtime_log_dock.ApplyLayoutScale(1.0f);
        map_viewport.OffsetRight = 0.0f;

        if (!isBattleActive)
        {
            if (_left_hud_column != null && GodotObject.IsInstanceValid(_left_hud_column))
            {
                _left_hud_column.OffsetTop = worldHudTopY;
                _left_hud_column.ResetSize();
            }
            LayoutQuestToastPanel(viewportSize, worldHudTopY, panelSize.X + rightMargin);
            UpdateWorldCameraSafeInsets(viewportSize, isBattleActive, panelSize.X, rightMargin);
            UpdateWorldCommandDockButtonActiveStates();
        }

        if (isBattleActive && battle_map_panel != null)
        {
            bool isExpanded = !runtime_log_dock.IsCollapsed();
            battle_map_panel.SetLogDockRightInset(
                isExpanded ? panelSize.X + rightMargin + 8.0f : 0.0f,
                isExpanded
            );
        }
        else
        {
            battle_map_panel?.SetLogDockRightInset(0.0f, false);
        }
    }

    public void RenderFromRuntime()
    {
        RenderFromRuntimeCore(true, null, null);
    }

    public void RenderFromRuntime(bool refresh_world)
    {
        RenderFromRuntimeCore(refresh_world, null, null);
    }

    public void RenderFromRuntime(bool refresh_world, GDictionary command_result)
    {
        RenderFromRuntimeCore(refresh_world, command_result, null);
    }

    // A successful selection command changes selection/status only. Ordinary render
    // entry points remain explicit fresh-snapshot boundaries for mutable runtime state.
    internal void RenderPartySelectionFromRuntime(GDictionary commandResult)
    {
        RenderFromRuntimeCore(false, commandResult, null, partySelectionOnly: true);
    }

    internal void RenderFromRuntime(
        bool refresh_world,
        BattlePresentationDelta battle_presentation_delta
    )
    {
        if (!IsBattlePresentationBusy && battle_map_panel != null
            && battle_presentation_delta?.ActionPresentations.Count > 0
            && battle_map_panel.PlayPresentation(battle_presentation_delta.ActionPresentations))
        {
            SyncBattlePresentationBusyVisualState();
            return;
        }
        RenderFromRuntimeCore(refresh_world, null, battle_presentation_delta);
    }

    internal bool IsBattlePresentationPlaying => battle_map_panel?.IsPresentationPlaying == true;
    internal bool IsBattlePresentationBusy => battle_map_panel?.IsPresentationBusy == true;

    private void OnBattlePresentationSynchronizationRequested(BattleMapPanel.PresentationSynchronizationRequest request)
    {
        if (_closed || _runtime == null || battle_map_panel?.IsPresentationSynchronizationCurrent(request) != true)
            return;
        RenderFromRuntime(true);
    }

    private void RenderFromRuntimeCore(
        bool refresh_world,
        GDictionary command_result,
        BattlePresentationDelta battle_presentation_delta,
        bool partySelectionOnly = false
    )
    {
        if (_runtime == null)
            return;
        // Coalesce refreshes until playback finishes; no live runtime state is
        // retained by the visual player. The completion event refreshes all facts.
        if (IsBattlePresentationPlaying)
            return;
        // nearbyLimit:0 — RenderFromRuntime only reads status/coords/modal from the
        // view model, never NearbyEncounters/NearbyWorldEvents (those feed the text
        // snapshot via a separate path). Passing 0 skips an O(all anchors) scan+sort
        // that otherwise ran on every render of both world and battle maps.
        WorldRuntimeViewModel worldViewModel = _runtime_proxy.GetWorldRuntimeViewModel(0);
        // 裸节点（未进场景树、UI 子节点未装配）上的渲染是 no-op；
        // headless 测试经 proxy 自动渲染时不应 NRE 吞掉 Quit。
        if (world_map_view == null || battle_map_panel == null)
            return;
        string modalId = worldViewModel.ActiveModalId;
        bool isBattleActive = _runtime_proxy.IsBattleActive();
        if (status_label != null)
        {
            status_label.Text = BuildWorldTelemetryStatusText(worldViewModel);
        }
        if (status_panel != null)
            status_panel.Visible = !isBattleActive;
        bool battlePanelWasVisible = battle_map_panel.Visible;
        UpdatePromotionReminder();
        UpdateQuestButtonBadge();
        DrainAndDisplayWorldNotifications(isBattleActive);
        if (bottom_action_bar != null)
            bottom_action_bar.Visible = !isBattleActive;
        bool isModalOpen = _runtime_proxy.IsModalWindowOpen();
        UpdateWorldTelemetryBar(worldViewModel, isBattleActive, isModalOpen);
        UpdateWorldCommandDock(worldViewModel, isBattleActive, isModalOpen);
        if (party_button != null)
            party_button.Disabled = isBattleActive || isModalOpen;
        if (quest_button != null)
            quest_button.Disabled = isBattleActive || isModalOpen;
        if (menu_button != null)
            menu_button.Disabled = isBattleActive || isModalOpen;

        if (isBattleActive)
        {
            CloseWorldSystemMenu();
            HideWorldNavigationOverlaysForBattle();
            world_map_view.Visible = false;
            if (submap_hint_panel != null)
                submap_hint_panel.Visible = false;
            if (_left_hud_column != null)
                _left_hud_column.Visible = false;
            BattleState battleState = _runtime_proxy.GetBattleState();
            bool skipBattlePanelRefresh =
                battle_map_panel.Visible
                && battle_presentation_delta != null
                && !battle_presentation_delta.RequiresPanelRefresh;
            if (skipBattlePanelRefresh)
            {
                if (
                    (
                        battle_presentation_delta.DirtyFlags
                        & BattlePresentationDirtyFlags.Log
                    ) != 0
                )
                {
                    // Keep the compact command-dock log current without touching board/HUD state.
                    battle_map_panel.RefreshLogs(battleState);
                }
            }
            else
            {
                string refreshMode = DictString(command_result, "battle_refresh_mode", "full");
                Vector2I selectedCoord = _runtime_proxy.GetBattleSelectedCoord();
                StringName selectedSkillId = _runtime_proxy.GetSelectedBattleSkillId();
                string selectedSkillName = _runtime_proxy.GetSelectedBattleSkillName();
                string selectedSkillVariantName =
                    _runtime_proxy.GetSelectedBattleSkillVariantName();
                StringName selectedSkillVariantId =
                    _runtime_proxy.GetSelectedBattleSkillVariantId();
                IReadOnlyList<Vector2I> selectedTargetCoords =
                    _runtime_proxy.GetSelectedBattleSkillTargetCoords();
                IReadOnlyList<StringName> selectedTargetUnitIds =
                    _runtime_proxy.GetSelectedBattleSkillTargetUnitIds();
                IReadOnlyList<Vector2I> validTargetCoords =
                    _runtime_proxy.GetBattleOverlayTargetCoords();
                int requiredCoordCount =
                    _runtime_proxy.GetSelectedBattleSkillRequiredCoordCount();
                bool useTypedOverlayRefresh =
                    battle_map_panel.Visible
                    && battle_presentation_delta?.RequiresPanelRefresh == true
                    && !battle_presentation_delta.RequiresFullBoardRefresh;
                if (
                    useTypedOverlayRefresh
                    || (battle_map_panel.Visible && refreshMode == "overlay")
                )
                {
                    battle_map_panel.RefreshOverlay(
                        battleState,
                        selectedCoord,
                        selectedSkillId,
                        selectedSkillName,
                        selectedSkillVariantName,
                        selectedTargetCoords,
                        validTargetCoords,
                        requiredCoordCount,
                        selectedTargetUnitIds,
                        selectedSkillVariantId
                    );
                    if (
                        battle_presentation_delta != null
                        && (
                            battle_presentation_delta.DirtyFlags
                            & BattlePresentationDirtyFlags.Units
                        ) != 0
                    )
                    {
                        battle_map_panel.RefreshUnits(
                            battleState,
                            battle_presentation_delta.ChangedUnitIds
                        );
                    }
                }
                else
                {
                    battle_map_panel.ShowBattle(
                        battleState,
                        selectedCoord,
                        selectedSkillId,
                        selectedSkillName,
                        selectedSkillVariantName,
                        selectedTargetCoords,
                        validTargetCoords,
                        requiredCoordCount,
                        selectedTargetUnitIds,
                        selectedSkillVariantId
                    );
                }
            }
            if (!skipBattlePanelRefresh)
                battle_map_panel.RefreshCurrentHover(battleState);
            _set_battle_loading_overlay(
                battle_map_panel.IsLoadingBattle(),
                battle_map_panel.GetLoadingProgress()
            );
            if (ShouldRefreshBattleLogDock(battlePanelWasVisible, battle_presentation_delta))
                runtime_log_dock?.ShowBattleLogs(battleState);
        }
        else
        {
            if (isModalOpen)
            {
                CloseWorldSystemMenu();
                CancelWorldAutoWalk();
                HideWorldHoverTooltip();
                CloseWorldLegendOverlay();
                CloseWorldMinimapOverview();
            }
            ShowWorldMinimapForExploration();
            world_map_view.Visible = true;
            battle_map_panel.HideBattle();
            _set_battle_loading_overlay(modalId == BATTLE_LOADING_MODAL_ID, 0.0f);
            world_map_view.SetWorldRenderMetadata(
                worldViewModel.WorldStep,
                worldViewModel.ActiveQuestEncounterAnchorIds,
                worldViewModel.EncounterRiskLevels
            );
            if (refresh_world)
            {
                world_map_view.RefreshWorld(_runtime_proxy.GetWorldRuntimeData());
                ConfigureWorldMinimapFromRuntime();
            }
            world_map_view.SetSettlementQuestBadges(_runtime_proxy.GetSettlementQuestBadgesTyped());
            world_map_view.SetRuntimeState(
                worldViewModel.PlayerCoord,
                worldViewModel.SelectedCoord,
                worldViewModel.PlayerVisible
            );
            if (submap_hint_panel != null)
                submap_hint_panel.Visible = _runtime_proxy.IsSubmapActive();
            if (submap_hint_label != null)
                submap_hint_label.Text = worldViewModel.SubmapReturnHintText;
            if (submap_return_button != null)
                submap_return_button.Disabled = isBattleActive || isModalOpen;
            runtime_log_dock?.ShowWorldLogs(
                _runtime_proxy.GetLogSnapshotPlain(120),
                worldViewModel.ActiveMapDisplayName,
                worldViewModel.StatusText
            );
        }

        UpdateQuestTracker(isBattleActive, modalId);
        if (_left_hud_column != null)
        {
            _left_hud_column.Visible =
                !isBattleActive
                && (
                    (submap_hint_panel != null && submap_hint_panel.Visible)
                    || (_quest_tracker_panel != null && _quest_tracker_panel.Visible)
                );
            _left_hud_column.ResetSize();
        }

        _update_responsive_log_layout();
        if (!isBattleActive)
            RefreshWorldMinimapState(worldViewModel);
        if (battlePanelWasVisible != isBattleActive)
            CallDeferred(MethodName._update_responsive_log_layout);

        RenderWindows(modalId, partySelectionOnly);

        if (!isBattleActive || !string.IsNullOrEmpty(modalId))
        {
            _clear_battle_camera_pan_hold();
            ClearBufferedBattleInput(syncVisual: true);
        }
        else if (!IsBattlePresentationBusy)
        {
            if (_buffered_battle_input_kind != BufferedBattleInputKind.None)
                TryFlushBufferedBattleInput();
            else
                battle_map_panel?.SetPresentationBusyVisualState(false, -1, "");
        }
        else
        {
            SyncBattlePresentationBusyVisualState();
        }
    }

    internal static bool ShouldRefreshBattleLogDock(
        bool battlePanelWasVisible,
        BattlePresentationDelta battlePresentationDelta
    ) =>
        !battlePanelWasVisible
        || battlePresentationDelta == null
        || (
            battlePresentationDelta.DirtyFlags
            & (BattlePresentationDirtyFlags.Log | BattlePresentationDirtyFlags.FullBoard)
        ) != 0;

    public override void _Process(double delta)
    {
        if (_runtime == null)
            return;
        bool changed = _runtime_proxy.Advance((float)delta);
        if (changed)
        {
            RenderFromRuntime(true, _runtime_proxy.GetLastAdvanceBattlePresentationDelta());
        }
        if (_runtime_proxy.IsBattleActive())
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            if (_runtime_proxy.IsModalWindowOpen() || IsBattleOverlayBlockingInput())
            {
                _clear_battle_camera_pan_hold();
            }
            else
            {
                _process_battle_held_camera_pan((float)delta);
            }
            return;
        }
        _clear_battle_camera_pan_hold();
        if (_runtime_proxy.IsModalWindowOpen() || IsWorldOverlayBlockingInput())
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            return;
        }
        _process_world_held_movement((float)delta);
        if (_held_world_move_keys.Count == 0)
            ProcessWorldAutoWalk((float)delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_runtime == null || @event is not InputEventKey keyEvent)
            return;
        if (keyEvent.Pressed && !keyEvent.Echo && keyEvent.Keycode == Key.G
            && !_runtime_proxy.IsModalWindowOpen()
            && !IsWorldOverlayBlockingInput()
            && (battle_map_panel == null
                || (!battle_map_panel.IsLoadingBattle()
                    && !battle_map_panel.IsBattleEquipmentPanelOpen
                    && !battle_map_panel.IsBattleSystemMenuOpen)))
        {
            _clear_battle_camera_pan_hold();
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            _runtime_proxy.OpenPromotion();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_runtime_proxy.IsBattleActive())
        {
            if (!keyEvent.Pressed)
            {
                if (
                    _is_battle_camera_pan_key(keyEvent.Keycode)
                    && _held_battle_camera_pan_keys.Remove(keyEvent.Keycode)
                )
                {
                    GetViewport().SetInputAsHandled();
                }
                return;
            }
            if (
                _runtime_proxy.IsModalWindowOpen()
                || (battle_map_panel != null && battle_map_panel.IsLoadingBattle())
            )
            {
                _clear_battle_camera_pan_hold();
                return;
            }
            if (_is_battle_camera_pan_key(keyEvent.Keycode) && !IsBattleOverlayBlockingInput())
            {
                if (!keyEvent.Echo)
                    _held_battle_camera_pan_keys.Add(keyEvent.Keycode);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (keyEvent.Echo)
                return;
            if (_handle_battle_input(keyEvent))
                GetViewport().SetInputAsHandled();
            return;
        }
        _clear_battle_camera_pan_hold();
        if (_handle_world_input(keyEvent))
            GetViewport().SetInputAsHandled();
    }

    public bool _handle_world_input(InputEventKey key_event)
    {
        Vector2I movement = _get_world_move_direction_for_key(key_event.Keycode);
        if (!key_event.Pressed)
        {
            if (movement == Vector2I.Zero)
                return false;
            _release_world_move_key(key_event.Keycode);
            return true;
        }
        if (
            (display_settings_window != null && display_settings_window.Visible)
            || (save_list_window != null && save_list_window.Visible)
        )
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            return false;
        }
        if (IsWorldSystemMenuOpen)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            if (!key_event.Echo && key_event.Keycode == Key.Escape)
                TryCloseWorldSystemMenu();
            return true;
        }
        if (IsWorldLegendOverlayOpen)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            if (!key_event.Echo && (key_event.Keycode == Key.Escape || key_event.Keycode == Key.H))
                CloseWorldLegendOverlay();
            return true;
        }
        if (IsWorldMinimapOverviewOpen)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            if (!key_event.Echo && (key_event.Keycode == Key.Escape || key_event.Keycode == Key.M))
                CloseWorldMinimapOverview();
            return true;
        }
        if (key_event.Echo)
            return movement != Vector2I.Zero;
        if (_runtime_proxy.IsModalWindowOpen())
            return false;
        if (key_event.Keycode == Key.Escape)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            OpenWorldSystemMenu();
            return true;
        }
        if (key_event.Keycode == Key.L)
        {
            runtime_log_dock?.ToggleCollapsed();
            UpdateWorldCommandDockButtonActiveStates();
            return true;
        }
        if (key_event.Keycode == Key.H)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            ToggleWorldLegendOverlay();
            return true;
        }
        if (key_event.Keycode == Key.M)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            ToggleWorldMinimapOverview();
            return true;
        }
        if (key_event.Keycode == Key.Space || key_event.Keycode == Key.Home)
        {
            RecenterWorldCamera();
            return true;
        }
        if (movement != Vector2I.Zero)
        {
            CancelWorldAutoWalk();
            _runtime_proxy.CommandWorldMove(movement, 1);
            _press_world_move_key(key_event.Keycode);
            if (_runtime_proxy.IsBattleActive() || _runtime_proxy.IsModalWindowOpen())
                _clear_world_move_hold();
            return true;
        }
        if (key_event.Keycode == Key.P)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            _runtime_proxy.CommandOpenParty();
            return true;
        }
        if (key_event.Keycode == Key.I)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            _runtime_proxy.CommandOpenPartyWarehouse();
            return true;
        }
        if (key_event.Keycode == Key.J)
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            _runtime_proxy.CommandOpenQuestJournal();
            return true;
        }
        if (_is_world_settlement_confirm_key(key_event.Keycode))
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            _runtime_proxy.CommandTriggerWorldContextAction();
            return true;
        }
        return false;
    }

    public void _process_world_held_movement(float delta)
    {
        if (_held_world_move_keys.Count == 0)
        {
            _world_move_repeat_timer = 0.0f;
            return;
        }
        _world_move_repeat_timer -= delta;
        while (_world_move_repeat_timer <= 0.0f)
        {
            Vector2I movement = _get_active_world_move_direction();
            if (movement == Vector2I.Zero)
            {
                _clear_world_move_hold();
                return;
            }
            _runtime_proxy.CommandWorldMove(movement, 1);
            if (
                _runtime_proxy.IsBattleActive()
                || _runtime_proxy.IsModalWindowOpen()
                || IsWorldOverlayBlockingInput()
            )
            {
                _clear_world_move_hold();
                return;
            }
            _world_move_repeat_timer += WORLD_MOVE_REPEAT_INTERVAL;
        }
    }

    public Vector2I _get_world_move_direction_for_key(Key keycode)
    {
        return keycode switch
        {
            Key.Left or Key.A => Vector2I.Left,
            Key.Right or Key.D => Vector2I.Right,
            Key.Up or Key.W => Vector2I.Up,
            Key.Down or Key.S => Vector2I.Down,
            _ => Vector2I.Zero,
        };
    }

    public void _press_world_move_key(Key keycode)
    {
        _held_world_move_keys.Remove(keycode);
        _held_world_move_keys.Add(keycode);
        _world_move_repeat_timer = WORLD_MOVE_INITIAL_HOLD_DELAY;
    }

    public void _release_world_move_key(Key keycode)
    {
        bool wasActive = keycode == _get_active_world_move_keycode();
        _held_world_move_keys.Remove(keycode);
        if (_held_world_move_keys.Count == 0)
            _world_move_repeat_timer = 0.0f;
        else if (wasActive)
            _world_move_repeat_timer = WORLD_MOVE_REPEAT_INTERVAL;
    }

    public Vector2I _get_active_world_move_direction()
    {
        Key keycode = _get_active_world_move_keycode();
        return keycode == Key.None ? Vector2I.Zero : _get_world_move_direction_for_key(keycode);
    }

    public Key _get_active_world_move_keycode() =>
        _held_world_move_keys.Count == 0 ? Key.None : _held_world_move_keys[^1];

    public void _clear_world_move_hold()
    {
        _held_world_move_keys.Clear();
        _world_move_repeat_timer = 0.0f;
    }

    public bool _is_world_settlement_confirm_key(Key keycode) =>
        keycode == Key.Enter || keycode == Key.KpEnter;

    public bool _is_battle_wait_confirm_key(Key keycode) =>
        keycode == Key.Enter || keycode == Key.KpEnter;

    public bool _handle_battle_input(InputEventKey key_event)
    {
        if (
            (display_settings_window != null && display_settings_window.Visible)
            || (save_list_window != null && save_list_window.Visible)
        )
        {
            return false;
        }
        if (battle_map_panel != null && battle_map_panel.IsBattleSystemMenuOpen)
        {
            if (key_event.Keycode == Key.Escape)
                battle_map_panel.TryCloseBattleSystemMenu();
            return true;
        }
        if (battle_map_panel != null && battle_map_panel.IsBattleEquipmentPanelOpen)
        {
            if (key_event.Keycode == Key.Escape)
                battle_map_panel.TryCloseBattleEquipmentPanel();
            return true;
        }
        switch (key_event.Keycode)
        {
            // Skill slots are mouse-click only (A2): combat is a deliberate strategy
            // pace, so the 1-9 keyboard skill binding was removed. Variant/clear/
            // resolve keep keyboard shortcuts as high-frequency tactical controls.
            case Key.Q:
                _runtime_proxy.CommandBattleCycleVariant(-1);
                break;
            case Key.E:
                _runtime_proxy.CommandBattleCycleVariant(1);
                break;
            case Key.Escape:
            {
                if (_buffered_battle_input_kind != BufferedBattleInputKind.None)
                {
                    ClearBufferedBattleInput(syncVisual: true);
                    break;
                }
                if (_runtime_proxy.IsChoosingPreparedMovement())
                {
                    _runtime_proxy.CancelPreparedMovementSelection();
                    RenderFromRuntime(false);
                    break;
                }
                BattleState state = _runtime_proxy.GetBattleState();
                bool hasPendingCancelTarget =
                    _runtime_proxy.GetSelectedBattleSkillId() != ""
                    || state?.PhaseKind == BattlePhaseKind.ChoosingFacing
                    || state?.PhaseKind == BattlePhaseKind.ChoosingBonusStep;
                if (hasPendingCancelTarget)
                    _runtime_proxy.CommandBattleClearSkill();
                else
                {
                    _clear_battle_camera_pan_hold();
                    battle_map_panel?.OpenBattleSystemMenu();
                }
                break;
            }
            case Key.I:
                if (IsBattlePresentationBusy)
                    break;
                _clear_battle_camera_pan_hold();
                TryInspectFocusedOrActiveBattleUnit();
                break;
            case Key.R:
                _runtime_proxy.CommandBattleClearSkill();
                break;
            case Key.Space:
                if (IsBattlePresentationBusy)
                {
                    battle_map_panel?.CenterBattleCameraOnActiveUnit(preserveZoom: true, instant: false);
                    BufferBattleInput(
                        BufferedBattleInputKind.ResetFocus,
                        -1,
                        "演出中 · 已预约聚焦当前单位"
                    );
                    break;
                }
                _runtime_proxy.ResetBattleFocus();
                battle_map_panel?.CenterBattleCameraOnActiveUnit(preserveZoom: true, instant: false);
                break;
            case Key.A:
                return PanBattleCamera(Vector2I.Left);
            case Key.D:
                return PanBattleCamera(Vector2I.Right);
            case Key.W:
                return PanBattleCamera(Vector2I.Up);
            case Key.S:
                return PanBattleCamera(Vector2I.Down);
            case Key.Left:
                _runtime_proxy.CommandBattleMoveDirection(Vector2I.Left);
                break;
            case Key.Right:
                _runtime_proxy.CommandBattleMoveDirection(Vector2I.Right);
                break;
            case Key.Up:
                _runtime_proxy.CommandBattleMoveDirection(Vector2I.Up);
                break;
            case Key.Down:
                _runtime_proxy.CommandBattleMoveDirection(Vector2I.Down);
                break;
            default:
                if (_is_battle_wait_confirm_key(key_event.Keycode))
                {
                    if (IsBattlePresentationBusy)
                    {
                        BufferBattleInput(
                            BufferedBattleInputKind.WaitOrResolve,
                            -1,
                            "演出中 · 已预约结算（动作完成后生效）"
                        );
                    }
                    else
                    {
                        _runtime_proxy.CommandBattleWaitOrResolve();
                    }
                }
                else
                    return false;
                break;
        }
        return true;
    }

    public bool PanBattleCamera(Vector2I direction) =>
        battle_map_panel != null && battle_map_panel.PanBattleCamera(direction);

    private static bool _is_battle_camera_pan_key(Key keycode) =>
        keycode is Key.W or Key.A or Key.S or Key.D;

    private bool IsWorldOverlayBlockingInput() =>
        IsWorldSystemMenuOpen
        || IsWorldLegendOverlayOpen
        || IsWorldMinimapOverviewOpen
        || (display_settings_window != null && display_settings_window.Visible)
        || (save_list_window != null && save_list_window.Visible);

    private bool IsBattleOverlayBlockingInput() =>
        (display_settings_window != null && display_settings_window.Visible)
        || (save_list_window != null && save_list_window.Visible)
        || (
            battle_map_panel != null
            && (
                battle_map_panel.IsLoadingBattle()
                || battle_map_panel.IsBattleSystemMenuOpen
                || battle_map_panel.IsBattleEquipmentPanelOpen
            )
        );

    private void _clear_battle_camera_pan_hold() => _held_battle_camera_pan_keys.Clear();

    private Vector2 _get_held_battle_camera_pan_direction()
    {
        float x = 0.0f;
        float y = 0.0f;
        if (_held_battle_camera_pan_keys.Contains(Key.A))
            x -= 1.0f;
        if (_held_battle_camera_pan_keys.Contains(Key.D))
            x += 1.0f;
        if (_held_battle_camera_pan_keys.Contains(Key.W))
            y -= 1.0f;
        if (_held_battle_camera_pan_keys.Contains(Key.S))
            y += 1.0f;
        Vector2 direction = new(x, y);
        return direction.LengthSquared() > 1.0f ? direction.Normalized() : direction;
    }

    private void _process_battle_held_camera_pan(float delta)
    {
        if (battle_map_panel == null || _held_battle_camera_pan_keys.Count == 0 || delta <= 0.0f)
            return;
        Vector2 direction = _get_held_battle_camera_pan_direction();
        if (direction.IsZeroApprox())
            return;
        float safeDelta = Mathf.Clamp(delta, 0.0f, 0.1f);
        battle_map_panel.PanBattleCameraContinuous(
            direction * (BATTLE_CAMERA_PAN_VIEWPORT_SPEED * safeDelta)
        );
    }

    private void BufferBattleInput(
        BufferedBattleInputKind kind,
        int skillSlotIndex,
        string hintText
    )
    {
        // A confirmed retreat must not be replaced by a later selection key.
        if (_buffered_battle_input_kind == BufferedBattleInputKind.Retreat)
            return;
        _buffered_battle_input_kind = kind;
        _buffered_battle_id = _runtime_proxy?.GetBattleState()?.battle_id ?? "";
        _buffered_battle_skill_slot_index = kind == BufferedBattleInputKind.SelectSkillSlot
            ? skillSlotIndex
            : -1;
        _buffered_battle_input_hint = hintText ?? "";
        SyncBattlePresentationBusyVisualState();
    }

    private void ClearBufferedBattleInput(bool syncVisual)
    {
        _buffered_battle_input_kind = BufferedBattleInputKind.None;
        _buffered_battle_id = "";
        _buffered_battle_skill_slot_index = -1;
        _buffered_battle_input_hint = "";
        if (syncVisual && battle_map_panel != null)
        {
            if (IsBattlePresentationBusy && _runtime_proxy?.IsBattleActive() == true)
                battle_map_panel.SetPresentationBusyVisualState(true, -1, "");
            else
                battle_map_panel.SetPresentationBusyVisualState(false, -1, "");
        }
    }

    private void SyncBattlePresentationBusyVisualState()
    {
        if (battle_map_panel == null)
            return;
        if (!IsBattlePresentationBusy || _runtime_proxy?.IsBattleActive() != true)
        {
            battle_map_panel.SetPresentationBusyVisualState(false, -1, "");
            return;
        }
        battle_map_panel.SetPresentationBusyVisualState(
            true,
            _buffered_battle_skill_slot_index,
            _buffered_battle_input_hint
        );
    }

    private void TryFlushBufferedBattleInput()
    {
        if (_flushing_buffered_battle_input || IsBattlePresentationBusy)
            return;
        BufferedBattleInputKind kind = _buffered_battle_input_kind;
        int skillSlotIndex = _buffered_battle_skill_slot_index;
        StringName battleId = _buffered_battle_id;
        ClearBufferedBattleInput(syncVisual: false);
        battle_map_panel?.SetPresentationBusyVisualState(false, -1, "");

        if (
            kind == BufferedBattleInputKind.None
            || _closed
            || _runtime == null
            || _runtime_proxy == null
            || !_runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsBattlePresentationBusy
            || IsBattleOverlayBlockingInput()
        )
        {
            return;
        }

        BattleState state = _runtime_proxy.GetBattleState();
        if (state == null || state.IsEmpty() || state.battle_id != battleId
            || state.PhaseKind == BattlePhaseKind.BattleEnded)
            return;

        _flushing_buffered_battle_input = true;
        try
        {
            BattleUnitState activeUnit = state.GetUnit(state.active_unit_id);
            bool activeIsManual = activeUnit != null
                && activeUnit.IsAlive()
                && activeUnit.ControlModeKind == BattleUnitControlMode.Manual;

            switch (kind)
            {
                case BufferedBattleInputKind.SelectSkillSlot:
                    if (
                        skillSlotIndex >= 0
                        && state.PhaseKind == BattlePhaseKind.UnitActing
                        && activeIsManual
                    )
                    {
                        _runtime_proxy.CommandBattleSelectSkill(skillSlotIndex);
                    }
                    break;
                case BufferedBattleInputKind.WaitOrResolve:
                    if (
                        activeIsManual
                        && state.PhaseKind is BattlePhaseKind.UnitActing
                            or BattlePhaseKind.ChoosingFacing
                            or BattlePhaseKind.ChoosingBonusStep
                    )
                    {
                        _runtime_proxy.CommandBattleWaitOrResolve();
                    }
                    break;
                case BufferedBattleInputKind.ResetFocus:
                    _runtime_proxy.ResetBattleFocus();
                    battle_map_panel?.CenterBattleCameraOnActiveUnit(
                        preserveZoom: true,
                        instant: false
                    );
                    break;
                case BufferedBattleInputKind.Retreat:
                    ExecuteBattleRetreat();
                    break;
            }
        }
        finally
        {
            _flushing_buffered_battle_input = false;
        }
    }

    private bool TryInspectFocusedOrActiveBattleUnit()
    {
        if (_runtime == null || !_runtime_proxy.IsBattleActive())
            return false;
        BattleState battleState = _runtime_proxy.GetBattleState();
        if (battleState == null || battleState.IsEmpty())
            return false;

        Vector2I selectedCoord = _runtime_proxy.GetBattleSelectedCoord();
        BattleUnitState selectedUnit = ResolveObservedBattleUnitAtCoord(battleState, selectedCoord);
        if (selectedUnit != null)
        {
            _runtime_proxy.InspectBattleCell(selectedUnit.GetAnchorCoord());
            return true;
        }

        BattleUnitState activeUnit = battleState.GetUnit(battleState.active_unit_id);
        if (activeUnit != null && BattleObservationRules.IsKnownToPlayer(battleState, activeUnit))
        {
            _runtime_proxy.InspectBattleCell(activeUnit.GetAnchorCoord());
            return true;
        }

        foreach (StringName allyId in battleState.GetAllyUnitIdsTyped())
        {
            BattleUnitState ally = battleState.GetUnit(allyId);
            if (ally != null && ally.IsAlive())
            {
                _runtime_proxy.InspectBattleCell(ally.GetAnchorCoord());
                return true;
            }
        }

        return false;
    }

    private static BattleUnitState ResolveObservedBattleUnitAtCoord(
        BattleState battleState,
        Vector2I coord
    )
    {
        if (battleState == null || coord.X < 0 || coord.Y < 0 || !battleState.ContainsCell(coord))
            return null;
        StringName occupantId = battleState.GetCell(coord)?.occupant_unit_id ?? "";
        if (occupantId == "")
            return null;
        BattleUnitState unit = battleState.GetUnit(occupantId);
        return unit != null && BattleObservationRules.IsKnownToPlayer(battleState, unit)
            ? unit
            : null;
    }

    public void _on_battle_loading_state_changed(bool is_loading, float progress_value)
    {
        _set_battle_loading_overlay(is_loading, progress_value);
        UpdatePromotionReminder();
    }

    private void UpdatePromotionReminder()
    {
        if (promotion_reminder_button == null || _runtime == null) return;
        bool inBattle = _runtime_proxy.IsBattleActive();
        int readyCount = _runtime_proxy.GetPromotionReadyMemberCount();
        // 按 docs/design/progression/skill_driven_promotion.md 合同：世界与战斗共同显示可点击的 Chronicle 风格晋升提醒。
        promotion_reminder_button.Visible = readyCount > 0
            && _runtime.GetActiveModalKind() != RuntimeModalKind.GameOver
            && battle_map_panel?.IsLoadingBattle() != true;
        promotion_reminder_button.Text = $"可晋升（{readyCount}人）· G";
        promotion_reminder_button.TooltipText = _runtime_proxy.GetPromotionReminderText();
        promotion_reminder_button.Disabled = _runtime_proxy.IsModalWindowOpen()
            || battle_map_panel?.IsLoadingBattle() == true;
        if (inBattle)
        {
            if (promotion_reminder_button.GetParent() != this)
            {
                promotion_reminder_button.GetParent()?.RemoveChild(promotion_reminder_button);
                AddChild(promotion_reminder_button);
            }
            float topBarBottom = battle_map_panel?.top_bar != null && battle_map_panel.top_bar.Size.Y > 0.0f
                ? battle_map_panel.top_bar.Position.Y + battle_map_panel.top_bar.Size.Y
                : 68.0f;
            float topY = Mathf.Max(topBarBottom + 8.0f, 74.0f);
            promotion_reminder_button.AnchorLeft = 0;
            promotion_reminder_button.AnchorRight = 0;
            promotion_reminder_button.AnchorTop = 0;
            promotion_reminder_button.AnchorBottom = 0;
            promotion_reminder_button.OffsetLeft = 200;
            promotion_reminder_button.OffsetRight = 396;
            promotion_reminder_button.OffsetTop = topY;
            promotion_reminder_button.OffsetBottom = topY + 38.0f;
        }
        else if (
            _bottom_actions_container != null
            && promotion_reminder_button.GetParent() != _bottom_actions_container
        )
        {
            promotion_reminder_button.GetParent()?.RemoveChild(promotion_reminder_button);
            _bottom_actions_container.AddChild(promotion_reminder_button);
            if (
                _bottom_actions_spacer != null
                && GodotObject.IsInstanceValid(_bottom_actions_spacer)
                && _bottom_actions_spacer.GetParent() == _bottom_actions_container
            )
            {
                _bottom_actions_container.MoveChild(
                    promotion_reminder_button,
                    _bottom_actions_spacer.GetIndex()
                );
            }
        }
    }

    private void UpdateQuestButtonBadge()
    {
        if (quest_button == null || _runtime_proxy == null)
            return;
        int claimableCount = _runtime_proxy.GetClaimableQuestCount();
        if (claimableCount > 0)
        {
            quest_button.Text = $"◈ 任务 · J ({claimableCount}待交)";
            quest_button.AddThemeColorOverride("font_color", QUEST_BADGE_GOLD_COLOR);
        }
        else
        {
            quest_button.Text = "◈ 任务 · J";
            quest_button.RemoveThemeColorOverride("font_color");
        }
    }

    private void UpdateQuestTracker(bool isBattleActive, string modalId)
    {
        if (_quest_tracker_panel == null)
            return;
        if (
            isBattleActive
            || modalId == "quest_journal"
            || modalId == BATTLE_LOADING_MODAL_ID
            || modalId == "game_over"
        )
        {
            _quest_tracker_panel.Visible = false;
            _tracked_quest_has_coord = false;
            _tracked_quest_coord = new Vector2I(-1, -1);
            _tracked_quest_title = "";
            _tracked_quest_claimable = false;
            world_map_view?.SetTrackedQuestTarget(null, "", false);
            return;
        }

        QuestJournalEntryData tracked = _runtime_proxy?.GetTrackedQuestEntryTyped();
        if (
            tracked == null
            || (
                tracked.Stage != QuestJournalStage.Active
                && tracked.Stage != QuestJournalStage.Claimable
            )
        )
        {
            _quest_tracker_panel.Visible = false;
            _tracked_quest_has_coord = false;
            _tracked_quest_coord = new Vector2I(-1, -1);
            _tracked_quest_title = "";
            _tracked_quest_claimable = false;
            world_map_view?.SetTrackedQuestTarget(null, "", false);
            return;
        }

        _quest_tracker_panel.Visible = true;

        bool isClaimable = tracked.Stage == QuestJournalStage.Claimable;
        _tracked_quest_has_coord = tracked.HasTargetCoord;
        _tracked_quest_coord = tracked.HasTargetCoord ? tracked.TargetCoord : new Vector2I(-1, -1);
        _tracked_quest_title = tracked.Title ?? "";
        _tracked_quest_claimable = isClaimable;
        world_map_view?.SetTrackedQuestTarget(
            tracked.HasTargetCoord ? tracked.TargetCoord : null,
            _tracked_quest_title,
            isClaimable
        );

        if (_quest_tracker_title != null)
        {
            string prefix = isClaimable
                ? "【待交付】"
                : string.IsNullOrEmpty(tracked.CategoryLabel)
                    ? ""
                    : $"[{tracked.CategoryLabel}] ";
            _quest_tracker_title.Text = $"{prefix}{tracked.Title}";
            _quest_tracker_title.AddThemeColorOverride(
                "font_color",
                isClaimable ? QUEST_TRACKER_CLAIMABLE_COLOR : QUEST_TRACKER_ACTIVE_COLOR
            );
        }
        if (_quest_tracker_toggle_button != null)
            _quest_tracker_toggle_button.Text = _quest_tracker_collapsed ? "展开" : "收起";
        if (_quest_tracker_body != null)
            _quest_tracker_body.Visible = !_quest_tracker_collapsed;

        if (!_quest_tracker_collapsed)
        {
            if (_quest_tracker_hint != null)
            {
                string hint = (tracked.NextStep ?? "").Trim();
                if (
                    _quest_tracker_location_row == null
                    && tracked.HasTargetCoord
                    && !hint.Contains($"({tracked.TargetCoord.X}, {tracked.TargetCoord.Y})", StringComparison.Ordinal)
                )
                {
                    hint = string.IsNullOrEmpty(hint)
                        ? $"坐标：({tracked.TargetCoord.X}, {tracked.TargetCoord.Y})"
                        : $"{hint} ({tracked.TargetCoord.X}, {tracked.TargetCoord.Y})";
                }
                _quest_tracker_hint.Text = hint;
                _quest_tracker_hint.Visible = !string.IsNullOrEmpty(hint);
            }
            if (_quest_tracker_objectives != null)
                _quest_tracker_objectives.Text = BuildQuestTrackerObjectivesText(tracked);
            if (_quest_tracker_location_row != null)
            {
                _quest_tracker_location_row.Visible = tracked.HasTargetCoord;
                if (tracked.HasTargetCoord)
                {
                    if (_quest_tracker_coord_label != null)
                    {
                        _quest_tracker_coord_label.Text =
                            $"目标坐标：({tracked.TargetCoord.X}, {tracked.TargetCoord.Y})";
                    }
                    if (_quest_tracker_locate_button != null)
                    {
                        _quest_tracker_locate_button.Disabled =
                            _runtime_proxy.IsModalWindowOpen() || IsWorldOverlayBlockingInput();
                    }
                }
            }
            if (_quest_tracker_open_button != null)
                _quest_tracker_open_button.Disabled = _runtime_proxy.IsModalWindowOpen();
        }
        _quest_tracker_panel.ResetSize();
    }

    private static string BuildQuestTrackerObjectivesText(QuestJournalEntryData entry)
    {
        if (entry?.Objectives == null || entry.Objectives.Count == 0)
            return "";

        var selected = new List<QuestJournalObjectiveData>(2);
        foreach (QuestJournalObjectiveData objective in entry.Objectives)
        {
            if (objective != null && objective.Current < objective.Target)
            {
                selected.Add(objective);
                if (selected.Count == 2)
                    break;
            }
        }
        if (selected.Count < 2)
        {
            foreach (QuestJournalObjectiveData objective in entry.Objectives)
            {
                if (objective == null || selected.Contains(objective))
                    continue;
                selected.Add(objective);
                if (selected.Count == 2)
                    break;
            }
        }

        var lines = new List<string>(selected.Count + 1);
        foreach (QuestJournalObjectiveData objective in selected)
        {
            string mark = objective.Current >= objective.Target ? "✓" : "○";
            string warehouseSuffix =
                entry.Stage == QuestJournalStage.Active && objective.WarehouseOwnedCount >= 0
                    ? $"（仓库 {objective.WarehouseOwnedCount}）"
                    : "";
            lines.Add(
                $"{mark} {objective.Text} {objective.Current}/{objective.Target}{warehouseSuffix}"
            );
        }
        if (entry.Objectives.Count > selected.Count)
            lines.Add($"… 共 {entry.Objectives.Count} 项目标");
        return string.Join("\n", lines);
    }

    private string BuildWorldTelemetryStatusText(WorldRuntimeViewModel worldViewModel)
    {
        var parts = new List<string>(4);
        string mapName = (worldViewModel?.ActiveMapDisplayName ?? "").Trim();
        if (!string.IsNullOrEmpty(mapName))
            parts.Add($"◆ {mapName}");

        Vector2I coord = worldViewModel?.PlayerCoord ?? Vector2I.Zero;
        parts.Add($"坐标 ({coord.X}, {coord.Y})");

        int worldStep = Math.Max(worldViewModel?.WorldStep ?? 0, 0);
        int dayNumber = WorldTimeSystem.StepToDay(worldStep) + 1;
        string phaseLabel = WorldTimeSystem.IsDawnStep(worldStep)
            ? "黎明"
            : WorldTimeSystem.IsNightStep(worldStep)
                ? "夜晚"
                : "白昼";
        parts.Add($"第 {dayNumber} 天 · {phaseLabel} (第 {worldStep} 步)");

        string weatherSummary = (_runtime_proxy?.GetCurrentWorldWeatherSummaryText() ?? "").Trim();
        if (!string.IsNullOrEmpty(weatherSummary))
            parts.Add(weatherSummary);

        return string.Join("   │   ", parts);
    }

    private void DrainAndDisplayWorldNotifications(bool isBattleActive)
    {
        if (_quest_toast_panel == null || _quest_toast_label == null || _runtime_proxy == null)
            return;
        if (isBattleActive)
        {
            _quest_toast_queue.Clear();
            HideQuestToast();
            _last_consumed_world_notification_seq =
                _runtime_proxy.GetLatestWorldNotificationSequence();
            return;
        }
        IReadOnlyList<WorldNotificationEntry> notifications =
            _runtime_proxy.GetWorldNotificationsSince(_last_consumed_world_notification_seq);
        if (notifications != null && notifications.Count > 0)
        {
            for (int index = 0; index < notifications.Count; index++)
            {
                WorldNotificationEntry entry = notifications[index];
                if (entry.SequenceId > _last_consumed_world_notification_seq)
                    _last_consumed_world_notification_seq = entry.SequenceId;
                string message = (entry.Message ?? "").Trim();
                if (string.IsNullOrEmpty(message))
                    continue;
                if (
                    (_quest_toast_queue.Count > 0 || _is_quest_toast_active)
                    && string.Equals(
                        message,
                        _last_enqueued_toast_message,
                        StringComparison.Ordinal
                    )
                )
                {
                    continue;
                }
                _quest_toast_queue.Enqueue(
                    new WorldNotificationEntry(entry.SequenceId, entry.Kind, message)
                );
                _last_enqueued_toast_message = message;
            }
        }
        PumpQuestToastQueue();
    }

    public void ShowTransientToast(string message)
    {
        ShowTransientToast(message, WorldNotificationKind.System);
    }

    internal void ShowTransientToast(string message, WorldNotificationKind kind)
    {
        string trimmed = (message ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed))
            return;
        if (
            (_quest_toast_queue.Count > 0 || _is_quest_toast_active)
            && string.Equals(trimmed, _last_enqueued_toast_message, StringComparison.Ordinal)
        )
        {
            return;
        }
        _quest_toast_queue.Enqueue(new WorldNotificationEntry(0, kind, trimmed));
        _last_enqueued_toast_message = trimmed;
        PumpQuestToastQueue();
    }

    private void PumpQuestToastQueue()
    {
        if (_quest_toast_panel == null || _quest_toast_label == null || !IsInsideTree())
            return;
        if (_quest_toast_queue.Count == 0)
            return;
        if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
        {
            WorldNotificationEntry latest = default;
            while (_quest_toast_queue.Count > 0)
                latest = _quest_toast_queue.Dequeue();
            _is_quest_toast_active = false;
            ShowQuestToastEntry(latest, isHeadless: true);
            return;
        }
        if (_is_quest_toast_active)
            return;
        WorldNotificationEntry next = _quest_toast_queue.Dequeue();
        _is_quest_toast_active = true;
        ShowQuestToastEntry(next, isHeadless: false);
    }

    private void ShowQuestToastEntry(WorldNotificationEntry entry, bool isHeadless)
    {
        if (_quest_toast_panel == null || _quest_toast_label == null || !IsInsideTree())
            return;
        KillQuestToastTween();
        _quest_toast_label.Text = FormatQuestToastMessage(entry);
        float rightDockOccupied =
            runtime_log_dock != null && GodotObject.IsInstanceValid(runtime_log_dock)
                ? runtime_log_dock.GetResponsivePanelWidth(Size.X) + LOG_DOCK_DESIGN_RIGHT_MARGIN
                : 0.0f;
        LayoutQuestToastPanel(
            Size,
            GetStatusPanelBottomY() + WORLD_HUD_STATUS_GAP,
            rightDockOccupied
        );
        if (isHeadless)
        {
            _quest_toast_panel.Modulate = Colors.White;
            _quest_toast_panel.Visible = true;
            SyncQuestToastExclusionRect();
            return;
        }
        _quest_toast_panel.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        _quest_toast_panel.Visible = true;
        SyncQuestToastExclusionRect();
        _quest_toast_tween = CreateTween();
        _quest_toast_tween.TweenProperty(_quest_toast_panel, "modulate:a", 1.0f, 0.2f);
        _quest_toast_tween.TweenInterval(3.5f);
        _quest_toast_tween.TweenProperty(_quest_toast_panel, "modulate:a", 0.0f, 0.35f);
        _quest_toast_tween.TweenCallback(Callable.From(OnQuestToastFinished));
    }

    private void OnQuestToastFinished()
    {
        _is_quest_toast_active = false;
        _quest_toast_tween = null;
        if (_quest_toast_queue.Count > 0 && IsInsideTree())
        {
            PumpQuestToastQueue();
            return;
        }
        HideQuestToast();
    }

    private static string FormatQuestToastMessage(WorldNotificationEntry entry)
    {
        string message = (entry.Message ?? "").Trim();
        if (string.IsNullOrEmpty(message))
            return "";
        string icon = entry.Kind switch
        {
            WorldNotificationKind.Quest or WorldNotificationKind.Reward => "✦",
            WorldNotificationKind.Discovery => "◈",
            WorldNotificationKind.Warning => "⚠",
            _ => "◆",
        };
        if (message.StartsWith(icon, StringComparison.Ordinal))
            return message;
        return $"{icon}  {message}";
    }

    private void HideQuestToast()
    {
        KillQuestToastTween();
        _is_quest_toast_active = false;
        _last_enqueued_toast_message = "";
        if (_quest_toast_panel != null && GodotObject.IsInstanceValid(_quest_toast_panel))
        {
            _quest_toast_panel.Visible = false;
            _quest_toast_panel.Modulate = Colors.White;
        }
        SyncQuestToastExclusionRect();
    }

    private void SyncQuestToastExclusionRect()
    {
        if (world_map_view == null || !GodotObject.IsInstanceValid(world_map_view))
            return;
        if (
            _quest_toast_panel != null
            && GodotObject.IsInstanceValid(_quest_toast_panel)
            && _quest_toast_panel.Visible
            && _quest_toast_panel.Size.X > 0.0f
            && _quest_toast_panel.Size.Y > 0.0f
        )
        {
            world_map_view.SetQuestToastExclusionRect(
                new Rect2(_quest_toast_panel.Position, _quest_toast_panel.Size)
            );
            return;
        }
        world_map_view.SetQuestToastExclusionRect(null);
    }

    private void KillQuestToastTween()
    {
        Tween tween = _quest_toast_tween;
        _quest_toast_tween = null;
        if (tween != null && tween.IsValid())
            tween.Kill();
    }

    private void _apply_world_hud_skin()
    {
        AttachBarAccent(
            status_panel,
            "StatusBarChronicleAccent",
            ref _statusBarAccent,
            OnStatusBarAccentDraw,
            OnStatusBarAccentResized
        );
        AttachBarAccent(
            bottom_action_bar,
            "BottomActionBarChronicleAccent",
            ref _bottomActionBarAccent,
            OnBottomActionBarAccentDraw,
            OnBottomActionBarAccentResized
        );
        ApplyWeatherBadgeStyle(hasForecast: false, force: true);
    }

    private static void AttachBarAccent(
        Control bar,
        string name,
        ref Control accentField,
        Action onDraw,
        Action onResized
    )
    {
        if (bar == null || !GodotObject.IsInstanceValid(bar) || accentField != null)
            return;
        var accent = new Control
        {
            Name = name,
            MouseFilter = MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        bar.AddChild(accent);
        bar.MoveChild(accent, 0);
        accent.Draw += onDraw;
        accent.Resized += onResized;
        accentField = accent;
        accent.QueueRedraw();
    }

    private void OnStatusBarAccentResized() => _statusBarAccent?.QueueRedraw();

    private void OnStatusBarAccentDraw()
    {
        if (_statusBarAccent == null || !GodotObject.IsInstanceValid(_statusBarAccent))
            return;
        Vector2 size = _statusBarAccent.Size;
        if (size.X <= 8.0f || size.Y <= 8.0f)
            return;

        // Subtle warm gilded top sheen so the bar reads as dark brushed obsidian-slate.
        _statusBarAccent.DrawRect(
            new Rect2(0.0f, 0.0f, size.X, Mathf.Min(10.0f, size.Y * 0.35f)),
            new Color(0.78f, 0.63f, 0.37f, 0.045f),
            true
        );
        _statusBarAccent.DrawLine(
            new Vector2(0.0f, 0.5f),
            new Vector2(size.X, 0.5f),
            new Color(0.86f, 0.72f, 0.45f, 0.16f),
            1.0f,
            true
        );

        Color trimGold = new(0.80f, 0.65f, 0.39f, 0.52f);
        Color innerHairline = new(0.72f, 0.57f, 0.34f, 0.22f);
        float innerY = size.Y - 5.5f;
        _statusBarAccent.DrawLine(
            new Vector2(18.0f, innerY),
            new Vector2(size.X - 18.0f, innerY),
            innerHairline,
            1.0f,
            true
        );

        // Antique-gold corner brackets framing left & right edges.
        const float insetX = 7.0f;
        const float armX = 10.0f;
        const float armY = 8.0f;
        float yTop = 5.0f;
        float yBot = size.Y - 6.0f;
        DrawCornerBracket(_statusBarAccent, new Vector2(insetX, yTop), armX, armY, trimGold);
        DrawCornerBracket(_statusBarAccent, new Vector2(insetX, yBot), armX, -armY, trimGold);
        DrawCornerBracket(_statusBarAccent, new Vector2(size.X - insetX, yTop), -armX, armY, trimGold);
        DrawCornerBracket(_statusBarAccent, new Vector2(size.X - insetX, yBot), -armX, -armY, trimGold);

        // Subtle right-edge gilded diamond ornament balancing the left ◆ telemetry prefix.
        float diamondX = size.X - 20.0f;
        float diamondY = size.Y * 0.5f;
        const float r = 3.5f;
        _statusBarAccent.DrawPolyline(
            new[]
            {
                new Vector2(diamondX, diamondY - r),
                new Vector2(diamondX + r, diamondY),
                new Vector2(diamondX, diamondY + r),
                new Vector2(diamondX - r, diamondY),
                new Vector2(diamondX, diamondY - r),
            },
            new Color(0.82f, 0.67f, 0.40f, 0.56f),
            1.0f,
            true
        );
    }

    private void OnBottomActionBarAccentResized() => _bottomActionBarAccent?.QueueRedraw();

    private void OnBottomActionBarAccentDraw()
    {
        if (_bottomActionBarAccent == null || !GodotObject.IsInstanceValid(_bottomActionBarAccent))
            return;
        Vector2 size = _bottomActionBarAccent.Size;
        if (size.X <= 8.0f || size.Y <= 8.0f)
            return;

        _bottomActionBarAccent.DrawRect(
            new Rect2(0.0f, 2.0f, size.X, Mathf.Min(12.0f, size.Y * 0.28f)),
            new Color(0.78f, 0.63f, 0.37f, 0.04f),
            true
        );
        _bottomActionBarAccent.DrawLine(
            new Vector2(18.0f, 5.5f),
            new Vector2(size.X - 18.0f, 5.5f),
            new Color(0.72f, 0.57f, 0.34f, 0.22f),
            1.0f,
            true
        );

        Color trimGold = new(0.80f, 0.65f, 0.39f, 0.48f);
        const float insetX = 7.0f;
        const float armX = 10.0f;
        const float armY = 9.0f;
        float yTop = 6.0f;
        float yBot = size.Y - 6.0f;
        DrawCornerBracket(_bottomActionBarAccent, new Vector2(insetX, yTop), armX, armY, trimGold);
        DrawCornerBracket(_bottomActionBarAccent, new Vector2(insetX, yBot), armX, -armY, trimGold);
        DrawCornerBracket(_bottomActionBarAccent, new Vector2(size.X - insetX, yTop), -armX, armY, trimGold);
        DrawCornerBracket(_bottomActionBarAccent, new Vector2(size.X - insetX, yBot), -armX, -armY, trimGold);
    }

    private static void DrawCornerBracket(
        CanvasItem canvas,
        Vector2 corner,
        float dx,
        float dy,
        Color color
    )
    {
        canvas.DrawLine(corner, corner + new Vector2(dx, 0.0f), color, 1.0f, true);
        canvas.DrawLine(corner, corner + new Vector2(0.0f, dy), color, 1.0f, true);
    }

    public void _set_battle_loading_overlay(bool is_visible, float progress_value)
    {
        if (battle_loading_overlay == null || battle_loading_label == null)
            return;
        float clampedProgress = Mathf.Clamp(
            progress_value,
            BATTLE_LOADING_PROGRESS_MIN,
            BATTLE_LOADING_PROGRESS_MAX
        );
        battle_loading_label.Text = BATTLE_LOADING_LABEL_TEXT;
        if (battle_loading_status_label != null)
        {
            battle_loading_status_label.Text = clampedProgress >= 95.0f
                ? BATTLE_LOADING_STATUS_READY
                : clampedProgress >= 35.0f
                    ? BATTLE_LOADING_STATUS_ASSETS
                    : BATTLE_LOADING_STATUS_PREPARING;
        }
        if (battle_loading_progress_bar != null)
        {
            battle_loading_progress_bar.MinValue = BATTLE_LOADING_PROGRESS_MIN;
            battle_loading_progress_bar.MaxValue = BATTLE_LOADING_PROGRESS_MAX;
            battle_loading_progress_bar.Value = clampedProgress;
        }
        if (battle_loading_percent_label != null)
            battle_loading_percent_label.Text = _format_battle_loading_percent(clampedProgress);
        battle_loading_overlay.Visible = is_visible;
    }

    public void _apply_battle_loading_overlay_skin()
    {
        if (battle_loading_label == null)
            return;
        _style_loading_label(battle_loading_label, 28, BATTLE_LOADING_TEXT_COLOR);
        _style_loading_label(battle_loading_status_label, 14, BATTLE_LOADING_STATUS_TEXT_COLOR);
        _style_loading_label(battle_loading_percent_label, 14, BATTLE_LOADING_PERCENT_TEXT_COLOR);
        _style_loading_progress_bar();
    }

    public void _style_loading_label(Label label, int font_size, Color font_color)
    {
        if (label == null)
            return;
        label.AddThemeFontSizeOverride("font_size", font_size);
        label.AddThemeColorOverride("font_color", font_color);
    }

    public void _style_loading_progress_bar()
    {
        if (battle_loading_progress_bar == null)
            return;
        _battleLoadingBarBgStyle = new StyleBoxFlat
        {
            BgColor = BATTLE_LOADING_BAR_BG_COLOR,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            BorderColor = BATTLE_LOADING_BAR_BORDER_COLOR,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };
        _battleLoadingBarFillStyle = new StyleBoxFlat
        {
            BgColor = BATTLE_LOADING_BAR_FILL_COLOR,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
        battle_loading_progress_bar.AddThemeStyleboxOverride("background", _battleLoadingBarBgStyle);
        battle_loading_progress_bar.AddThemeStyleboxOverride("fill", _battleLoadingBarFillStyle);
    }

    public string _format_battle_loading_percent(float progress_value) =>
        $"{Mathf.RoundToInt(progress_value)}%";

    public void _on_world_map_cell_clicked(Vector2I coord)
    {
        HandleWorldMapCellClicked(coord);
    }

    public void _on_world_map_cell_right_clicked(Vector2I coord)
    {
        if (_runtime != null && !IsWorldOverlayBlockingInput())
        {
            CancelWorldAutoWalk();
            _runtime_proxy.InspectWorldCell(coord);
        }
    }

    public void _on_battle_cell_clicked(Vector2I coord)
    {
        if (_runtime != null)
            _runtime_proxy.SelectBattleCell(coord);
    }

    public void _on_battle_cell_right_clicked(Vector2I coord)
    {
        if (_runtime == null)
            return;
        if (_runtime_proxy.IsChoosingPreparedMovement())
        {
            _runtime_proxy.CancelPreparedMovementSelection();
            RenderFromRuntime(false);
            return;
        }
        if (_runtime_proxy.GetSelectedBattleSkillId() != "")
        {
            _runtime_proxy.CommandBattleClearSkill();
            return;
        }
        BattleState battleState = _runtime_proxy.GetBattleState();
        if (
            battleState?.PhaseKind is BattlePhaseKind.ChoosingFacing
                or BattlePhaseKind.ChoosingBonusStep
        )
        {
            _runtime_proxy.CommandBattleClearSkill();
            return;
        }
        _runtime_proxy.InspectBattleCell(coord);
    }

    public void _on_battle_cell_hovered(Vector2I coord)
    {
        if (_runtime == null || IsBattlePresentationBusy || !_runtime_proxy.IsBattleActive())
            return;
        if (battle_map_panel.IsLoadingBattle())
            return;
        StringName selectedSkillId = _runtime_proxy.GetSelectedBattleSkillId();
        IReadOnlyList<Vector2I> validTargetCoords =
            _runtime_proxy.GetBattleOverlayTargetCoords();
        StringName selectedSkillVariantId = _runtime_proxy.GetSelectedBattleSkillVariantId();
        BattleState battleState = _runtime_proxy.GetBattleState();
        BattlePreview hoverPreview = battle_map_panel.UpdateHoverPreview(
            battleState,
            coord,
            validTargetCoords,
            selectedSkillId,
            selectedSkillVariantId
        );
        if (selectedSkillId == "")
            return;
        string selectedSkillName = _runtime_proxy.GetSelectedBattleSkillName();
        string selectedSkillVariantName = _runtime_proxy.GetSelectedBattleSkillVariantName();
        IReadOnlyList<Vector2I> selectedTargetCoords =
            _runtime_proxy.GetSelectedBattleSkillTargetCoords();
        int requiredCoordCount = _runtime_proxy.GetSelectedBattleSkillRequiredCoordCount();
        IReadOnlyList<StringName> selectedTargetUnitIds =
            _runtime_proxy.GetSelectedBattleSkillTargetUnitIds();
        if (validTargetCoords.Contains(coord))
        {
            battle_map_panel.RefreshOverlayWithPreview(
                battleState,
                coord,
                selectedSkillId,
                selectedSkillName,
                selectedSkillVariantName,
                selectedTargetCoords,
                validTargetCoords,
                requiredCoordCount,
                selectedTargetUnitIds,
                selectedSkillVariantId,
                hoverPreview
            );
            return;
        }
        bool restoredCachedPreview = battle_map_panel.RefreshOverlayWithCachedPreview(
            battleState,
            _runtime_proxy.GetBattleSelectedCoord(),
            selectedSkillId,
            selectedSkillName,
            selectedSkillVariantName,
            selectedTargetCoords,
            validTargetCoords,
            requiredCoordCount,
            selectedTargetUnitIds,
            selectedSkillVariantId
        );
        if (!restoredCachedPreview)
        {
            battle_map_panel.RefreshOverlay(
                battleState,
                _runtime_proxy.GetBattleSelectedCoord(),
                selectedSkillId,
                selectedSkillName,
                selectedSkillVariantName,
                selectedTargetCoords,
                validTargetCoords,
                requiredCoordCount,
                selectedTargetUnitIds,
                selectedSkillVariantId
            );
        }
    }

    public void _on_battle_skill_slot_selected(int index)
    {
        if (_runtime == null || _runtime_proxy.IsModalWindowOpen())
            return;
        if (IsBattlePresentationBusy)
        {
            BufferBattleInput(
                BufferedBattleInputKind.SelectSkillSlot,
                index,
                "演出中 · 已预选技能（动作完成后生效）"
            );
            return;
        }
        _runtime_proxy.CommandBattleSelectSkill(index);
    }

    public void _on_battle_resolve_pressed()
    {
        if (_runtime == null || _runtime_proxy.IsModalWindowOpen())
            return;
        if (IsBattlePresentationBusy)
        {
            BufferBattleInput(
                BufferedBattleInputKind.WaitOrResolve,
                -1,
                "演出中 · 已预约结算（动作完成后生效）"
            );
            return;
        }
        _runtime_proxy.CommandBattleWaitOrResolve();
    }

    private void OnBattleFacingDirectionSelected(Vector2I direction)
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleMoveDirection(direction);
    }

    public void _on_battle_cycle_variant_pressed(int step)
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleCycleVariant(step);
    }

    public void _on_battle_clear_skill_pressed()
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleClearSkill();
    }

    private void OnBattleConfirmMultiTargetPressed()
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleConfirmMultiTarget();
    }

    private void OnBattleEquipmentSpellOptionToggled(bool enabled)
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleSetEquipmentSpellOption(enabled);
    }

    private void OnBattlePreparedSpellOptionToggled(bool enabled)
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleSetPreparedSpellOption(enabled);
    }

    private void OnBattleEquipmentDischargeToggled(bool enabled)
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleSetEquipmentDischarge(enabled);
    }

    private void OnBattleHuntCaptureModeSelected(int mode)
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen()
            && Enum.IsDefined(typeof(EquipmentHuntCaptureMode), mode))
            _runtime_proxy.CommandBattleSetHuntCaptureMode((EquipmentHuntCaptureMode)mode);
    }

    private void OnBattleEquipmentMeleeBurstSegmentsSelected(int segments)
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleSetEquipmentMeleeBurstSegments(segments);
    }

    private void OnBattleEquipmentRangedAugmentModeSelected(int mode)
    {
        if (
            _runtime != null
            && !_runtime_proxy.IsModalWindowOpen()
            && Enum.IsDefined(typeof(BattleEquipmentRangedAugmentMode), mode)
        )
        {
            _runtime_proxy.CommandBattleSetEquipmentRangedAugmentMode(
                (BattleEquipmentRangedAugmentMode)mode
            );
        }
    }

    private void OnBattleEquipmentRangedScatterConfirmed()
    {
        if (_runtime != null && !_runtime_proxy.IsModalWindowOpen())
            _runtime_proxy.CommandBattleConfirmEquipmentRangedScatter();
    }

    public void _on_settlement_action_requested(
        string settlement_id,
        string service_id,
        string action_id,
        string member_id,
        int quantity,
        string submission_source
    )
    {
        if (_runtime != null)
        {
            if (
                !SettlementSubmissionSources.TryParse(
                    submission_source,
                    out SettlementSubmissionSource source
                )
            )
            {
                source = SettlementSubmissionSource.None;
            }
            _runtime_proxy.CommandExecuteSettlementAction(
                new SettlementActionRequest(
                    new StringName(settlement_id ?? ""),
                    new StringName(
                        string.IsNullOrEmpty(service_id) ? action_id ?? "" : service_id
                    ),
                    new StringName(action_id ?? ""),
                    new StringName(member_id ?? ""),
                    Mathf.Max(quantity, 0),
                    source
                )
            );
        }
    }

    public void _on_settlement_window_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    public void _on_shop_service_modal_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    internal void OnQuestBoardActionRequested(SettlementQuestBoardActionRequest request)
    {
        if (_runtime != null)
            _runtime_proxy.CommandExecuteQuestBoardAction(request);
    }

    private void OnQuestBoardWindowClosed()
    {
        if (_runtime == null)
            return;
        string modalId = _runtime_proxy.GetActiveModalId();
        if (modalId == "contract_board" || modalId == "bounty_board")
            _runtime_proxy.CommandCloseActiveModal();
    }

    public void _on_forge_service_modal_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    public void _on_stagecoach_service_modal_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    public void _on_npc_quest_offer_dialog_action_requested(
        string settlement_id,
        string action_id,
        GDictionary payload
    )
    {
        if (_runtime != null)
            _runtime_proxy.CommandExecuteSettlementAction(action_id, payload);
    }

    private void OnNpcQuestOfferCancelConfirmationRequested()
    {
        if (_runtime == null)
            return;
        _runtime_proxy.CancelNpcQuestOfferConfirmation();
        RenderFromRuntime(true);
    }

    public void _on_npc_quest_offer_dialog_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    private void OnQuestJournalPressed()
    {
        if (_runtime == null) return;
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        _runtime_proxy.CommandOpenQuestJournal();
    }

    private void OnQuestJournalClosed()
    {
        if (_runtime != null) _runtime_proxy.CommandCloseActiveModal();
    }

    private void OnQuestJournalTrackRequested(StringName questId)
    {
        if (_runtime == null)
            return;
        _runtime_proxy.SetTrackedQuestId(questId);
        RenderFromRuntime(true);
    }

    private void OnQuestJournalLocateRequested(Vector2I coord, string label)
    {
        if (_runtime == null)
            return;
        OnQuestJournalClosed();
        world_map_view?.FocusOnCoord(coord);
        RefreshWorldMinimapState();
        string targetLabel = string.IsNullOrWhiteSpace(label) ? "目标地点" : label.Trim();
        string locateMessage = $"已定位到：{targetLabel} ({coord.X}, {coord.Y})";
        _runtime.UpdateStatus(locateMessage);
        ShowTransientToast(locateMessage, WorldNotificationKind.Info);
    }

    private void OnQuestJournalAbandonRequested(StringName questId)
    {
        if (_runtime == null)
            return;
        _runtime_proxy.CommandAbandonQuest(questId);
        RenderFromRuntime(true);
    }

    private void OnQuestTrackerTogglePressed()
    {
        _quest_tracker_collapsed = !_quest_tracker_collapsed;
        if (_runtime != null)
        {
            UpdateQuestTracker(
                _runtime_proxy.IsBattleActive(),
                _runtime_proxy.GetActiveModalId()
            );
            _left_hud_column?.ResetSize();
        }
    }

    internal void _on_shop_service_modal_action_requested(
        SettlementShopActionRequest request
    )
    {
        if (_runtime == null)
            return;
        _runtime_proxy.CommandExecuteShopAction(request);
        if (request.ActionKind == SettlementShopActionKind.Sell)
            RenderFromRuntime();
    }

    internal void _on_recruitment_service_modal_action_requested(
        SettlementRecruitmentActionRequest request
    )
    {
        if (_runtime == null || !request.IsValid)
            return;
        _runtime_proxy.CommandRecruitCandidate(request);
    }

    private void _on_forge_service_modal_action_requested(ForgeActionRequest request)
    {
        if (_runtime != null)
            _runtime_proxy.CommandExecuteForgeAction(request);
    }

    internal void _on_stagecoach_service_modal_action_requested(
        SettlementStagecoachActionRequest request
    )
    {
        if (_runtime == null || !request.IsValid)
            return;
        _runtime_proxy.CommandExecuteStagecoachAction(request);
    }

    public void _on_character_info_window_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    public void _on_party_leader_change_requested(StringName member_id)
    {
        if (_runtime != null)
            _runtime_proxy.CommandSetPartyLeader(member_id);
    }

    public void _on_party_roster_change_requested(
        GStringNameArray active_member_ids,
        GStringNameArray reserve_member_ids
    )
    {
        if (_runtime != null)
            _runtime_proxy.ApplyPartyRoster(active_member_ids, reserve_member_ids);
    }

    public void _on_party_management_window_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    public void _on_party_management_warehouse_requested()
    {
        if (_runtime != null)
            _runtime_proxy.CommandOpenPartyWarehouse();
    }

    public void _on_party_contingency_setup_requested(StringName member_id)
    {
        ShowContingencySetupWindow(member_id);
    }

    public void _on_party_unequip_requested(StringName member_id, StringName slot_id)
    {
        if (_runtime == null)
            return;
        _runtime_proxy.CommandPartyUnequipItem(member_id, slot_id);
        RenderFromRuntime(true);
    }

    public void _on_party_practice_method_switch_requested(
        StringName member_id,
        StringName track_id,
        StringName target_method_id
    )
    {
        if (_runtime == null)
            return;
        PracticeGrowthResource resource;
        switch (PracticeGrowthService.ToTrackKind(track_id))
        {
            case PracticeTrackKind.Meditation:
                resource = PracticeGrowthResource.Mp;
                break;
            case PracticeTrackKind.Cultivation:
                resource = PracticeGrowthResource.Aura;
                break;
            default:
                return;
        }
        RuntimeCommandResult result = _runtime_proxy.CommandPartySwitchPracticeMethod(
            member_id,
            resource,
            target_method_id
        );
        RenderFromRuntime(true);
        party_management_window?.SetPracticeFeedback(result.Message, !result.Ok);
    }

    public void _on_party_practice_slot_configure_requested(
        StringName member_id,
        StringName skill_id,
        int slot_index,
        StringName affix_id
    )
    {
        if (_runtime == null)
            return;
        RuntimeCommandResult result = _runtime_proxy.CommandPartyConfigurePracticeSlot(
            member_id,
            skill_id,
            slot_index,
            affix_id
        );
        RenderFromRuntime(true);
        party_management_window?.SetPracticeFeedback(result.Message, !result.Ok);
    }

    public void _on_contingency_setup_save_requested(
        StringName member_id,
        StringName setup_payload_name
    )
    {
        if (_runtime == null)
            return;
        _runtime.SaveContingencySetupTemplateRuntimeTyped(member_id, setup_payload_name);
        RefreshAfterContingencyMutation(member_id);
    }

    public void _on_contingency_setup_charge_requested(StringName member_id, StringName setup_id)
    {
        if (_runtime == null)
            return;
        _runtime.ChargeContingencySetupRuntimeTyped(member_id, setup_id);
        RefreshAfterContingencyMutation(member_id);
    }

    public void _on_contingency_setup_clear_charge_requested(StringName member_id, StringName setup_id)
    {
        if (_runtime == null)
            return;
        _runtime.ClearContingencyChargeRuntimeTyped(member_id, setup_id);
        RefreshAfterContingencyMutation(member_id);
    }

    public void _on_contingency_setup_window_closed() { }

    private void RefreshAfterContingencyMutation(StringName memberId)
    {
        RenderFromRuntime(true);
        ShowContingencySetupWindow(memberId);
        if (party_management_window != null && party_management_window.Visible)
        {
            // RenderFromRuntime already published the updated detached member facts.
            party_management_window.SelectMember(memberId);
        }
    }

    private void ShowContingencySetupWindow(StringName memberId)
    {
        if (contingency_setup_window == null || _runtime_proxy == null)
            return;
        ContingencySetupViewData view = _runtime_proxy.GetContingencySetupViewDataTyped(
            memberId, _game_session.GetContingencySetupTemplatesTyped()
        );
        if (view == null)
            return;
        contingency_setup_window.ShowView(view);
    }

    public void _on_party_button_pressed()
    {
        if (
            _runtime != null
            && !_runtime_proxy.IsBattleActive()
            && !_runtime_proxy.IsModalWindowOpen()
            && !IsWorldOverlayBlockingInput()
        )
        {
            _clear_world_move_hold();
            CancelWorldAutoWalk();
            HideWorldHoverTooltip();
            _runtime_proxy.CommandOpenParty();
        }
    }

    public void _on_party_warehouse_discard_one_requested(
        StringName item_id,
        StringName instance_id
    )
    {
        if (_runtime != null)
        {
            _runtime_proxy.CommandWarehouseDiscardOne(item_id, instance_id);
            RenderFromRuntime();
        }
    }

    public void _on_party_warehouse_discard_all_requested(StringName item_id)
    {
        if (_runtime != null)
        {
            _runtime_proxy.CommandWarehouseDiscardAll(item_id);
            RenderFromRuntime();
        }
    }

    public void _on_party_warehouse_use_requested(StringName item_id, StringName member_id)
    {
        if (_runtime != null)
        {
            _runtime_proxy.CommandWarehouseUseItem(
                item_id,
                member_id,
                (PartyItemUseService.PartyItemUseOptions)null
            );
            RenderFromRuntime();
        }
    }

    public void _on_party_warehouse_equip_requested(
        StringName item_id,
        StringName instance_id,
        StringName member_id
    )
    {
        if (_runtime != null)
        {
            _runtime_proxy.CommandPartyEquipItem(member_id, item_id, "", instance_id);
            RenderFromRuntime(true);
        }
    }

    public void _on_party_warehouse_window_closed()
    {
        if (_runtime != null)
            _runtime_proxy.CommandCloseActiveModal();
    }

    public void _on_promotion_choice_submitted(
        StringName member_id,
        StringName profession_id,
        GDictionary selection
    )
    {
        if (_runtime != null)
            _runtime_proxy.SubmitPromotionChoice(
                member_id,
                profession_id,
                PromotionCommitRequest.FromPayload(selection)
            );
    }

    public void _on_promotion_choice_cancelled()
    {
        if (_runtime != null)
            _runtime_proxy.CancelPromotionChoice();
    }

    private void OnPromotionReminderPressed() => _runtime_proxy.OpenPromotion();

    private void _on_party_promotion_requested(StringName memberId) =>
        _runtime_proxy?.OpenPromotion(memberId);

    public void _on_character_reward_confirmed()
    {
        if (_runtime != null)
            _runtime_proxy.ConfirmActiveReward();
    }

    // 只做预览查询，不触发重绘：窗口重绘会再次发出 selection_changed。
    private void _on_battle_loot_selection_changed(
        Godot.Collections.Array<StringName> take_entry_ids,
        Godot.Collections.Array<StringName> discard_item_ids,
        Godot.Collections.Array<StringName> discard_instance_ids
    )
    {
        if (_runtime == null || battle_loot_settlement_window == null)
            return;
        battle_loot_settlement_window.ApplyPreview(
            _runtime_proxy.PreviewBattleLootSettlement(
                new List<StringName>(take_entry_ids),
                BuildBattleLootDiscardRefs(discard_item_ids, discard_instance_ids)
            )
        );
    }

    private void _on_battle_loot_confirm_requested(
        Godot.Collections.Array<StringName> take_entry_ids,
        Godot.Collections.Array<StringName> discard_item_ids,
        Godot.Collections.Array<StringName> discard_instance_ids
    )
    {
        if (_runtime == null)
            return;
        _runtime_proxy.CommandConfirmBattleLoot(
            new List<StringName>(take_entry_ids),
            BuildBattleLootDiscardRefs(discard_item_ids, discard_instance_ids)
        );
    }

    private static List<BattleLootDiscardRef> BuildBattleLootDiscardRefs(
        Godot.Collections.Array<StringName> itemIds,
        Godot.Collections.Array<StringName> instanceIds
    )
    {
        var discards = new List<BattleLootDiscardRef>();
        for (int index = 0; index < itemIds.Count; index++)
            discards.Add(
                new BattleLootDiscardRef(
                    itemIds[index],
                    index < instanceIds.Count ? instanceIds[index] : new StringName("")
                )
            );
        return discards;
    }

    public void _on_submap_entry_confirmed()
    {
        if (_runtime == null)
            return;
        string modalId = _runtime_proxy.GetActiveModalId();
        if (modalId == "battle_start_confirm")
        {
            _runtime_proxy.CommandConfirmBattleStart();
            return;
        }
        if (modalId == "game_over")
        {
            if (_runtime_proxy.TryGetLatestSaveId(out string latestSaveId))
            {
                _load_save_and_reload_world(latestSaveId);
                return;
            }
            _return_to_startup_scene();
            return;
        }
        if (modalId == "resource_harvest_confirm")
        {
            _runtime_proxy.CommandConfirmResourceHarvest();
            return;
        }
        _runtime_proxy.CommandConfirmSubmapEntry();
    }

    public void _on_submap_entry_cancelled()
    {
        if (_runtime == null)
            return;
        string modalId = _runtime_proxy.GetActiveModalId();
        if (modalId == "game_over")
        {
            _return_to_startup_scene();
            return;
        }
        if (modalId == "battle_start_confirm")
        {
            RenderFromRuntime(false);
            return;
        }
        if (modalId == "resource_harvest_confirm")
        {
            _runtime_proxy.CommandCancelResourceHarvest();
            return;
        }
        _runtime_proxy.CommandCancelSubmapEntry();
    }

    private GodotProjectionLease<GDictionary> _build_confirmation_prompt(string modal_id)
    {
        if (modal_id == "submap_confirm")
        {
            using GDictionary raw = _runtime_proxy.GetPendingSubmapPrompt();
            GodotProjectionLease<GDictionary> lease = RuntimePlainPayload.ProjectDictionaryLease(
                RuntimePlainPayload.NormalizeDictionary(raw, "WorldMapSystem.submap_prompt"),
                "WorldMapSystem.submap_prompt",
                LifetimeDomain.Request,
                "WorldMapSystem.submap_prompt"
            );
            lease.Value["prompt_scenario"] = "settlement_or_submap";
            return lease;
        }
        if (modal_id == "resource_harvest_confirm")
        {
            using GDictionary raw = _runtime_proxy.GetPendingResourceHarvestPrompt();
            GodotProjectionLease<GDictionary> lease = RuntimePlainPayload.ProjectDictionaryLease(
                RuntimePlainPayload.NormalizeDictionary(
                    raw,
                    "WorldMapSystem.resource_harvest_prompt"
                ),
                "WorldMapSystem.resource_harvest_prompt",
                LifetimeDomain.Request,
                "WorldMapSystem.resource_harvest_prompt"
            );
            lease.Value["prompt_scenario"] = "resource_harvest";
            return lease;
        }
        if (modal_id == "battle_start_confirm")
        {
            GodotProjectionLease<GDictionary> lease =
                _runtime_proxy.GetPendingBattleStartPromptLease();
            lease.Value["prompt_scenario"] = "battle_start";
            return lease;
        }
        if (modal_id == "game_over")
        {
            GodotProjectionLease<GDictionary> lease =
                _runtime_proxy.GetGameOverContextLease();
            GDictionary prompt = lease.Value;
            bool hasLatestSave = _runtime_proxy.HasLatestSaveToLoad();
            string existingTitle = DictString(prompt, "title", "");
            if (
                string.IsNullOrWhiteSpace(existingTitle)
                || string.Equals(existingTitle, "Game Over", StringComparison.OrdinalIgnoreCase)
            )
            {
                prompt["title"] = "战斗败北";
            }
            prompt["prompt_scenario"] = "game_over";
            if (hasLatestSave)
            {
                prompt["confirm_text"] = "读取最近存档";
                prompt["cancel_visible"] = true;
                prompt["cancel_text"] = "返回标题";
                prompt["shortcut_hint"] = "Enter / Space 读取最近存档";
            }
            else
            {
                prompt["confirm_text"] = "返回标题";
                prompt["cancel_visible"] = false;
                prompt["shortcut_hint"] = "Enter / Space 返回标题";
            }
            prompt["cancel_button_min_size"] = new Vector2(220, 64);
            prompt["cancel_button_font_size"] = 22;
            prompt["dismiss_on_shade"] = false;
            prompt["accept_input_enabled"] = true;
            prompt["panel_min_size"] = new Vector2(760, 360);
            prompt["title_font_size"] = 40;
            prompt["description_font_size"] = 20;
            prompt["confirm_button_min_size"] = new Vector2(220, 64);
            prompt["confirm_button_font_size"] = 22;
            prompt["margin_left"] = 40;
            prompt["margin_top"] = 34;
            prompt["margin_right"] = 40;
            prompt["margin_bottom"] = 34;
            prompt["layout_separation"] = 22;
            return lease;
        }
        return RuntimePlainPayload.ProjectDictionaryLease(
            new System.Collections.Generic.Dictionary<string, object>(
                System.StringComparer.Ordinal
            ),
            "WorldMapSystem.empty_prompt",
            LifetimeDomain.Request,
            "WorldMapSystem.empty_prompt"
        );
    }

    public void _return_to_startup_scene()
    {
        _clear_world_move_hold();
        _clear_battle_camera_pan_hold();
        ClearBufferedBattleInput(syncVisual: false);
        SceneTree sceneTree = GetTree();
        if (sceneTree == null)
        {
            GameLog.Error("WorldMapSystem 无法获取 SceneTree，不能返回标题。", "worldmap.return_title.no_scene_tree", "worldmap");
            return;
        }
        string startupScenePath = _get_configured_startup_scene_path();
        if (string.IsNullOrEmpty(startupScenePath))
        {
            GameLog.Error("WorldMapSystem 未配置 application/run/main_scene，不能返回标题。", "worldmap.return_title.no_main_scene", "worldmap");
            return;
        }
        int flushError = _runtime?.FlushCanonicalRuntimeState("runtime.return_title")
            ?? (int)Error.Ok;
        if (flushError != (int)Error.Ok)
        {
            GameLog.Error(
                $"WorldMapSystem 返回标题前保存运行时状态失败，错误码 {flushError}。",
                "worldmap.return_title.save_failed",
                "worldmap"
            );
            return;
        }
        Error changeError = sceneTree.ChangeSceneToFile(startupScenePath);
        if (changeError != Error.Ok)
        {
            GameLog.Error($"WorldMapSystem 返回标题失败，错误码 {(int)changeError}。", "worldmap.return_title.failed", "worldmap");
            return;
        }
        _game_session?.UnloadActiveWorld();
    }

    public string _get_configured_startup_scene_path() =>
        ProjectSettings.GetSetting(STARTUP_SCENE_SETTING, "").AsString().StripEdges();

    private void BindNodes()
    {
        world_map_view = GetNode<WorldMapView>("MapViewport/WorldMapView");
        map_viewport = GetNode<Control>("MapViewport");
        battle_map_panel = GetNode<BattleMapPanel>("MapViewport/BattleMapPanel");
        runtime_log_dock = GetNode<RuntimeLogDock>("%RuntimeLogDock");
        status_panel = GetNodeOrNull<Control>("%StatusPanel");
        status_label = GetNodeOrNull<Label>("StatusPanel/StatusMargin/StatusLabel");
        promotion_reminder_button = GetNode<Button>("%PromotionReminderButton");
        settlement_window = GetNode<SettlementWindow>("SettlementWindow");
        quest_board_window = GetNode<QuestBoardWindow>("QuestBoardWindow");
        shop_service_modal = GetNode<ShopWindow>("ShopServiceModal");
        forge_service_modal = GetNode<ShopWindow>("ForgeServiceModal");
        stagecoach_service_modal = GetNode<ShopWindow>("StagecoachServiceModal");
        npc_quest_offer_dialog = GetNode<NpcQuestOfferDialog>("NpcQuestOfferDialog");
        quest_journal_window = GetNode<QuestJournalWindow>("QuestJournalWindow");
        quest_button = GetNode<Button>("%QuestButton");
        character_info_window = GetNode<CharacterInfoWindow>("CharacterInfoWindow");
        party_management_window = GetNode<PartyManagementWindow>("PartyManagementWindow");
        contingency_setup_window = GetNodeOrNull<ContingencySetupWindow>("ContingencySetupWindow");
        if (contingency_setup_window == null)
        {
            contingency_setup_window = EngineAssetAccess
                .ResolveCodeAssetBorrowed<PackedScene>(
                    this,
                    ContingencySetupWindowScenePath
                )
                .Instantiate<ContingencySetupWindow>();
            contingency_setup_window.Name = "ContingencySetupWindow";
            AddChild(contingency_setup_window);
        }
        party_warehouse_window = GetNode<PartyWarehouseWindow>("PartyWarehouseWindow");
        promotion_choice_window = GetNode<PromotionChoiceWindow>("PromotionChoiceWindow");
        character_reward_window = GetNode<MasteryRewardWindow>("MasteryRewardWindow");
        battle_loot_settlement_window = GetNode<BattleLootSettlementWindow>("BattleLootSettlementWindow");
        submap_entry_window = GetNode<SubmapEntryWindow>("SubmapEntryWindow");
        _left_hud_column = GetNodeOrNull<VBoxContainer>("%LeftHudColumn");
        submap_hint_panel = GetNode<Control>("%SubmapHintPanel");
        submap_hint_label = GetNode<Label>("%SubmapHintLabel");
        submap_return_button = GetNodeOrNull<Button>("%SubmapReturnButton");
        bottom_action_bar = GetNode<Control>("%BottomActionBar");
        _bottom_actions_container = GetNodeOrNull<Control>("%Actions");
        _bottom_actions_spacer =
            GetNodeOrNull<Control>("%ActionsLeftSpacer")
            ?? GetNodeOrNull<Control>("BottomActionBar/ActionMargin/Actions/ActionsSpacer");
        party_button = GetNode<Button>("%PartyButton");
        menu_button = GetNodeOrNull<Button>("%MenuButton");
        _quest_tracker_panel = GetNodeOrNull<Control>("%QuestTrackerPanel");
        _quest_tracker_body = GetNodeOrNull<Control>("%QuestTrackerBody");
        _quest_tracker_title = GetNodeOrNull<Label>("%QuestTrackerTitle");
        _quest_tracker_toggle_button = GetNodeOrNull<Button>("%QuestTrackerToggleButton");
        _quest_tracker_objectives = GetNodeOrNull<Label>("%QuestTrackerObjectives");
        _quest_tracker_hint = GetNodeOrNull<Label>("%QuestTrackerHint");
        _quest_tracker_open_button = GetNodeOrNull<Button>("%QuestTrackerOpenButton");
        _quest_toast_panel = GetNodeOrNull<Control>("%QuestToastPanel");
        _quest_toast_label = GetNodeOrNull<Label>("%QuestToastLabel");
        battle_loading_overlay = GetNode<Control>("%BattleLoadingOverlay");
        battle_loading_label = GetNode<Label>("%BattleLoadingLabel");
        battle_loading_status_label = GetNodeOrNull<Label>("%BattleLoadingStatusLabel");
        battle_loading_progress_bar = GetNode<ProgressBar>("%BattleLoadingProgressBar");
        battle_loading_percent_label = GetNode<Label>("%BattleLoadingPercentLabel");
        BindWorldHudNodes();
    }

    private void ConnectSignals()
    {
        settlement_window.action_requested += _on_settlement_action_requested;
        settlement_window.closed += _on_settlement_window_closed;
        quest_board_window.ActionRequested += OnQuestBoardActionRequested;
        quest_board_window.closed += OnQuestBoardWindowClosed;
        shop_service_modal.ShopActionRequested += _on_shop_service_modal_action_requested;
        shop_service_modal.RecruitmentActionRequested +=
            _on_recruitment_service_modal_action_requested;
        shop_service_modal.closed += _on_shop_service_modal_closed;
        forge_service_modal.ForgeActionRequested +=
            _on_forge_service_modal_action_requested;
        forge_service_modal.closed += _on_forge_service_modal_closed;
        stagecoach_service_modal.StagecoachActionRequested +=
            _on_stagecoach_service_modal_action_requested;
        stagecoach_service_modal.closed += _on_stagecoach_service_modal_closed;
        npc_quest_offer_dialog.action_requested += _on_npc_quest_offer_dialog_action_requested;
        npc_quest_offer_dialog.cancel_confirmation_requested +=
            OnNpcQuestOfferCancelConfirmationRequested;
        npc_quest_offer_dialog.closed += _on_npc_quest_offer_dialog_closed;
        quest_journal_window.TrackRequested += OnQuestJournalTrackRequested;
        quest_journal_window.LocateRequested += OnQuestJournalLocateRequested;
        quest_journal_window.AbandonRequested += OnQuestJournalAbandonRequested;
        quest_journal_window.closed += OnQuestJournalClosed;
        quest_button.Pressed += OnQuestJournalPressed;
        if (_quest_tracker_toggle_button != null)
            _quest_tracker_toggle_button.Pressed += OnQuestTrackerTogglePressed;
        if (_quest_tracker_open_button != null)
            _quest_tracker_open_button.Pressed += OnQuestJournalPressed;
        character_info_window.closed += _on_character_info_window_closed;
        party_management_window.leader_change_requested += _on_party_leader_change_requested;
        party_management_window.roster_change_requested += _on_party_roster_change_requested;
        party_management_window.warehouse_requested += _on_party_management_warehouse_requested;
        party_management_window.promotion_requested += _on_party_promotion_requested;
        party_management_window.contingency_setup_requested += _on_party_contingency_setup_requested;
        party_management_window.unequip_requested += _on_party_unequip_requested;
        party_management_window.practice_method_switch_requested +=
            _on_party_practice_method_switch_requested;
        party_management_window.practice_slot_configure_requested +=
            _on_party_practice_slot_configure_requested;
        party_management_window.closed += _on_party_management_window_closed;
        if (contingency_setup_window != null)
        {
            contingency_setup_window.save_requested += _on_contingency_setup_save_requested;
            contingency_setup_window.charge_requested += _on_contingency_setup_charge_requested;
            contingency_setup_window.clear_charge_requested += _on_contingency_setup_clear_charge_requested;
            contingency_setup_window.closed += _on_contingency_setup_window_closed;
        }
        party_warehouse_window.discard_one_requested += _on_party_warehouse_discard_one_requested;
        party_warehouse_window.discard_all_requested += _on_party_warehouse_discard_all_requested;
        party_warehouse_window.use_requested += _on_party_warehouse_use_requested;
        party_warehouse_window.equip_requested += _on_party_warehouse_equip_requested;
        party_warehouse_window.closed += _on_party_warehouse_window_closed;
        promotion_choice_window.choice_submitted += _on_promotion_choice_submitted;
        promotion_choice_window.cancelled += _on_promotion_choice_cancelled;
        character_reward_window.confirmed += _on_character_reward_confirmed;
        battle_loot_settlement_window.selection_changed += _on_battle_loot_selection_changed;
        battle_loot_settlement_window.confirm_requested += _on_battle_loot_confirm_requested;
        submap_entry_window.confirmed += _on_submap_entry_confirmed;
        submap_entry_window.cancelled += _on_submap_entry_cancelled;
        party_button.Pressed += _on_party_button_pressed;
        promotion_reminder_button.Pressed += OnPromotionReminderPressed;
        if (menu_button != null)
            menu_button.Pressed += OnWorldMenuButtonPressed;
        if (submap_return_button != null)
            submap_return_button.Pressed += OnSubmapReturnButtonPressed;
        world_map_view.cell_clicked += _on_world_map_cell_clicked;
        world_map_view.cell_right_clicked += _on_world_map_cell_right_clicked;
        battle_map_panel.battle_cell_clicked += _on_battle_cell_clicked;
        battle_map_panel.battle_facing_direction_selected += OnBattleFacingDirectionSelected;
        battle_map_panel.battle_cell_right_clicked += _on_battle_cell_right_clicked;
        battle_map_panel.battle_cell_hovered += _on_battle_cell_hovered;
        battle_map_panel.battle_skill_slot_selected += _on_battle_skill_slot_selected;
        battle_map_panel.battle_resolve_pressed += _on_battle_resolve_pressed;
        battle_map_panel.battle_cycle_variant_pressed += _on_battle_cycle_variant_pressed;
        battle_map_panel.battle_clear_skill_pressed += _on_battle_clear_skill_pressed;
        battle_map_panel.battle_confirm_multi_target_pressed += OnBattleConfirmMultiTargetPressed;
        battle_map_panel.battle_equipment_spell_option_toggled += OnBattleEquipmentSpellOptionToggled;
        battle_map_panel.battle_prepared_spell_option_toggled += OnBattlePreparedSpellOptionToggled;
        battle_map_panel.battle_equipment_discharge_toggled += OnBattleEquipmentDischargeToggled;
        battle_map_panel.battle_hunt_capture_mode_selected += OnBattleHuntCaptureModeSelected;
        battle_map_panel.battle_equipment_melee_burst_segments_selected +=
            OnBattleEquipmentMeleeBurstSegmentsSelected;
        battle_map_panel.battle_equipment_ranged_augment_mode_selected +=
            OnBattleEquipmentRangedAugmentModeSelected;
        battle_map_panel.battle_equipment_ranged_scatter_confirmed +=
            OnBattleEquipmentRangedScatterConfirmed;
        battle_map_panel.battle_unit_focus_requested += OnBattleUnitFocusRequested;
        battle_map_panel.battle_unit_inspect_requested += OnBattleUnitInspectRequested;
        battle_map_panel.battle_cancel_cast_requested += OnBattleCancelCastRequested;
        battle_map_panel.battle_retreat_requested += OnBattleRetreatRequested;
        battle_map_panel.battle_display_settings_requested += OnBattleDisplaySettingsRequested;
        battle_map_panel.battle_load_save_requested += OnBattleLoadSaveRequested;
        battle_map_panel.battle_return_to_title_requested += OnBattleReturnToTitleRequested;
        battle_map_panel.PresentationSynchronizationRequested += OnBattlePresentationSynchronizationRequested;
        ConnectWorldHudSignals();
        ConnectWorldNavigationSignals();
    }

    private void OnBattleUnitFocusRequested(StringName unitId, Vector2I coord)
    {
        if (_runtime == null || coord.X < 0 || coord.Y < 0)
            return;
        ((IGameRuntimeBattleSessionPort)_runtime).SetBattleSelectedCoord(coord);
        RenderFromRuntime(false);
    }

    private void OnBattleUnitInspectRequested(StringName unitId, Vector2I coord)
    {
        if (_runtime == null || coord.X < 0 || coord.Y < 0)
            return;
        _runtime_proxy.InspectBattleCell(coord);
    }

    private void OnBattleCancelCastRequested()
    {
        if (_runtime == null || _runtime_proxy.IsModalWindowOpen())
            return;
        _runtime_proxy.CommandBattleCancelCast();
    }

    private void OnBattleRetreatRequested()
    {
        if (_runtime == null || !_runtime_proxy.IsBattleActive() || _runtime_proxy.IsModalWindowOpen())
            return;
        battle_map_panel?.TryCloseBattleSystemMenu();
        if (IsBattlePresentationBusy)
        {
            // Skipping can synchronously publish the final snapshot and flush this input.
            BufferBattleInput(BufferedBattleInputKind.Retreat, -1, "正在结束演出并撤退…");
            battle_map_panel?.SkipCurrentPresentation();
            return;
        }
        ExecuteBattleRetreat();
    }

    private void ExecuteBattleRetreat()
    {
        RuntimeCommandResult result = _runtime_proxy.CommandBattleRetreat();
        if (!result.Ok && battle_map_panel?.hint_label != null)
            battle_map_panel.hint_label.Text = result.Message;
    }

    public bool IsWorldSystemMenuOpen =>
        _world_system_menu != null
        && GodotObject.IsInstanceValid(_world_system_menu)
        && _world_system_menu.IsOpen;

    public void OpenWorldSystemMenu()
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
        )
        {
            return;
        }
        if (
            (display_settings_window != null && display_settings_window.Visible)
            || (save_list_window != null && save_list_window.Visible)
        )
        {
            return;
        }
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        CloseWorldLegendOverlay();
        CloseWorldMinimapOverview();
        EnsureWorldSystemMenu();
        _world_system_menu?.Open();
    }

    public void CloseWorldSystemMenu()
    {
        if (_world_system_menu != null && GodotObject.IsInstanceValid(_world_system_menu))
            _world_system_menu.Close();
    }

    public bool TryCloseWorldSystemMenu() =>
        _world_system_menu != null
        && GodotObject.IsInstanceValid(_world_system_menu)
        && _world_system_menu.TryClose();

    public void ToggleWorldSystemMenu()
    {
        if (IsWorldSystemMenuOpen)
            CloseWorldSystemMenu();
        else
            OpenWorldSystemMenu();
    }

    private void EnsureWorldSystemMenu()
    {
        if (_world_system_menu != null && GodotObject.IsInstanceValid(_world_system_menu))
            return;
        _world_system_menu = new SystemMenuOverlay();
        _world_system_menu.Configure(
            new SystemMenuConfig
            {
                OverlayName = "WorldSystemMenuOverlay",
                NodeNamePrefix = "WorldSystemMenu",
                CanvasLayerIndex = 25,
                Title = "系统菜单",
                Subtitle = "世界探索 · 存档与系统选项",
                DefaultHint = "可保存进度、调整显示设置、读取存档或返回标题（Esc 关闭）。",
                Actions = new[]
                {
                    new SystemMenuActionSpec
                    {
                        ActionId = "resume",
                        NodeName = "WorldSystemMenuResumeButton",
                        Label = "继续探索",
                        ThemeTypeVariation = "ChroniclePrimary",
                        CloseOnTrigger = true,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "save",
                        NodeName = "WorldSystemMenuSaveButton",
                        Label = "保存游戏",
                        ThemeTypeVariation = "ChronicleQuiet",
                        CloseOnTrigger = true,
                        OnTriggered = OnWorldManualSaveRequested,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "display_settings",
                        NodeName = "WorldSystemMenuDisplaySettingsButton",
                        Label = "显示设置",
                        ThemeTypeVariation = "ChronicleQuiet",
                        CloseOnTrigger = true,
                        OnTriggered = OnDisplaySettingsRequested,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "load_save",
                        NodeName = "WorldSystemMenuLoadSaveButton",
                        Label = "读取存档",
                        ThemeTypeVariation = "ChronicleQuiet",
                        CloseOnTrigger = true,
                        OnTriggered = OnLoadSaveRequested,
                    },
                    new SystemMenuActionSpec
                    {
                        ActionId = "return_title",
                        NodeName = "WorldSystemMenuReturnTitleButton",
                        Label = "返回标题",
                        ThemeTypeVariation = "ChronicleQuiet",
                        RequiresDoubleConfirm = true,
                        ConfirmLabel = "确认返回标题？",
                        ConfirmHint = "再次点击“确认返回标题？”将保存当前进度并返回标题画面。",
                        CloseOnTrigger = true,
                        OnTriggered = OnWorldReturnToTitleRequested,
                    },
                },
            }
        );
        AddChild(_world_system_menu);
    }

    private void OnWorldMenuButtonPressed()
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
        )
        {
            return;
        }
        ToggleWorldSystemMenu();
    }

    private void OnSubmapReturnButtonPressed()
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || _runtime_proxy.IsBattleActive()
            || _runtime_proxy.IsModalWindowOpen()
            || IsWorldOverlayBlockingInput()
        )
        {
            return;
        }
        _clear_world_move_hold();
        CancelWorldAutoWalk();
        HideWorldHoverTooltip();
        _runtime_proxy.CommandReturnFromSubmap();
    }

    private void OnWorldManualSaveRequested()
    {
        if (_runtime == null)
            return;
        int flushError = _runtime.FlushCanonicalRuntimeState("runtime.manual_save");
        if (flushError == (int)Error.Ok)
        {
            _game_session?.RecordLogEvent(
                GameLogLevel.Info,
                "save",
                "runtime.manual_save",
                "存档已保存。"
            );
            _runtime.UpdateStatus("存档已保存。");
            ShowTransientToast("存档已保存。");
            RenderFromRuntime(false);
        }
        else
        {
            _game_session?.RecordLogEvent(
                GameLogLevel.Warning,
                "save",
                "runtime.manual_save.failed",
                $"手动保存失败，错误码 {flushError}。"
            );
            _runtime.UpdateStatus("保存失败，请查看运行日志。");
            ShowTransientToast("保存失败，请查看运行日志。", WorldNotificationKind.Warning);
            RenderFromRuntime(false);
        }
    }

    private void OnWorldReturnToTitleRequested()
    {
        if (_runtime == null)
            return;
        CloseWorldSystemMenu();
        _return_to_startup_scene();
    }

    private void OnDisplaySettingsRequested()
    {
        if (_runtime == null)
            return;
        CloseWorldSystemMenu();
        battle_map_panel?.TryCloseBattleSystemMenu();
        EnsureDisplaySettingsWindow();
        if (display_settings_window == null)
            return;
        _display_settings = _display_settings_service.NormalizeSettings(
            _display_settings_service.LoadSettings()
        );
        display_settings_window.ConfigureOptions(
            _display_settings_service.ListResolutionOptions(),
            _display_settings_service.GetSystemResolution()
        );
        display_settings_window.ShowWindow(_display_settings);
    }

    private void OnLoadSaveRequested()
    {
        if (_runtime == null || _game_session == null)
            return;
        CloseWorldSystemMenu();
        battle_map_panel?.TryCloseBattleSystemMenu();
        EnsureSaveListWindow();
        if (save_list_window == null)
            return;
        List<Dictionary<string, object>> saveSlots = _game_session.ListSaveSlotsPlain();
        save_list_window.ShowWindow(saveSlots);
    }

    private void OnBattleDisplaySettingsRequested() => OnDisplaySettingsRequested();

    private void OnBattleLoadSaveRequested() => OnLoadSaveRequested();

    private void OnBattleReturnToTitleRequested()
    {
        if (_runtime == null)
            return;
        battle_map_panel?.TryCloseBattleSystemMenu();
        _runtime_proxy.AbandonActiveBattleForMenuExit();
        _return_to_startup_scene();
    }

    private void EnsureDisplaySettingsWindow()
    {
        if (display_settings_window != null && GodotObject.IsInstanceValid(display_settings_window))
            return;
        display_settings_window = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(this, DisplaySettingsWindowScenePath)
            ?.Instantiate<DisplaySettingsWindow>();
        if (display_settings_window == null)
            return;
        display_settings_window.Name = "BattleDisplaySettingsWindow";
        AddChild(display_settings_window);
        display_settings_window.settings_apply_requested += OnBattleDisplaySettingsApplied;
        display_settings_window.cancelled += OnBattleDisplaySettingsCancelled;
    }

    private void EnsureSaveListWindow()
    {
        if (save_list_window != null && GodotObject.IsInstanceValid(save_list_window))
            return;
        save_list_window = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(this, SaveListWindowScenePath)
            ?.Instantiate<SaveListWindow>();
        if (save_list_window == null)
            return;
        save_list_window.Name = "BattleSaveListWindow";
        AddChild(save_list_window);
        save_list_window.save_load_requested += OnBattleSaveLoadSelected;
        save_list_window.closed += OnBattleSaveListClosed;
    }

    private void OnBattleDisplaySettingsApplied(Vector2I resolution, bool fullscreen)
    {
        var requested = new DisplaySettingsService.DisplaySettings(resolution, fullscreen);
        _display_settings = _display_settings_service.ApplySettings(requested, GetWindow());
        _display_settings_service.SaveSettings(_display_settings);
    }

    private void OnBattleDisplaySettingsCancelled() { }

    private void OnBattleSaveLoadSelected(string saveId)
    {
        if (string.IsNullOrWhiteSpace(saveId))
            return;
        _load_save_and_reload_world(saveId);
    }

    private void OnBattleSaveListClosed() { }

    private void _load_save_and_reload_world(string saveId)
    {
        if (_game_session == null || string.IsNullOrWhiteSpace(saveId))
            return;
        SceneTree sceneTree = GetTree();
        PackedScene worldScene = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(this, WorldMapScenePath);
        if (sceneTree == null || worldScene == null)
        {
            GameLog.Error("WorldMapSystem 无法准备读档后的世界场景。", "worldmap.load_save.scene_unavailable", "worldmap");
            return;
        }
        _clear_world_move_hold();
        _clear_battle_camera_pan_hold();
        ClearBufferedBattleInput(syncVisual: false);
        Error loadError = (Error)_game_session.LoadSave(saveId);
        if (loadError != Error.Ok)
        {
            GameLog.Error(
                $"WorldMapSystem 读取存档 '{saveId}' 失败，错误码 {(int)loadError}。",
                "worldmap.load_save.failed",
                "worldmap"
            );
            RenderFromRuntime(false);
            return;
        }
        // The session now owns a different world. Retire every old callback before
        // changing scenes; neither disposal nor a failed scene change may write it back.
        CloseRuntimeOwner(sessionReplaced: true);
        Error changeError = sceneTree.ChangeSceneToPacked(worldScene);
        if (changeError != Error.Ok)
            GameLog.Error($"WorldMapSystem 读档后切换场景失败，错误码 {(int)changeError}。", "worldmap.load_save.scene_failed", "worldmap");
    }

    private void DisconnectSignals()
    {
        Resized -= _update_responsive_log_layout;
        if (status_panel != null)
            status_panel.Resized -= _update_responsive_log_layout;
        if (_statusBarAccent != null && GodotObject.IsInstanceValid(_statusBarAccent))
        {
            _statusBarAccent.Draw -= OnStatusBarAccentDraw;
            _statusBarAccent.Resized -= OnStatusBarAccentResized;
        }
        if (_bottomActionBarAccent != null && GodotObject.IsInstanceValid(_bottomActionBarAccent))
        {
            _bottomActionBarAccent.Draw -= OnBottomActionBarAccentDraw;
            _bottomActionBarAccent.Resized -= OnBottomActionBarAccentResized;
        }
        if (runtime_log_dock != null)
            runtime_log_dock.panel_layout_changed -= _update_responsive_log_layout;
        if (battle_map_panel != null)
            battle_map_panel.battle_loading_state_changed -= _on_battle_loading_state_changed;
        if (settlement_window != null)
        {
            settlement_window.action_requested -= _on_settlement_action_requested;
            settlement_window.closed -= _on_settlement_window_closed;
        }
        if (quest_board_window != null)
        {
            quest_board_window.ActionRequested -= OnQuestBoardActionRequested;
            quest_board_window.closed -= OnQuestBoardWindowClosed;
        }
        if (shop_service_modal != null)
        {
            shop_service_modal.ShopActionRequested -= _on_shop_service_modal_action_requested;
            shop_service_modal.RecruitmentActionRequested -=
                _on_recruitment_service_modal_action_requested;
            shop_service_modal.closed -= _on_shop_service_modal_closed;
        }
        if (forge_service_modal != null)
        {
            forge_service_modal.ForgeActionRequested -=
                _on_forge_service_modal_action_requested;
            forge_service_modal.closed -= _on_forge_service_modal_closed;
        }
        if (stagecoach_service_modal != null)
        {
            stagecoach_service_modal.StagecoachActionRequested -=
                _on_stagecoach_service_modal_action_requested;
            stagecoach_service_modal.closed -= _on_stagecoach_service_modal_closed;
        }
        if (npc_quest_offer_dialog != null)
        {
            npc_quest_offer_dialog.action_requested -= _on_npc_quest_offer_dialog_action_requested;
            npc_quest_offer_dialog.cancel_confirmation_requested -=
                OnNpcQuestOfferCancelConfirmationRequested;
            npc_quest_offer_dialog.closed -= _on_npc_quest_offer_dialog_closed;
        }
        if (quest_journal_window != null)
        {
            quest_journal_window.TrackRequested -= OnQuestJournalTrackRequested;
            quest_journal_window.LocateRequested -= OnQuestJournalLocateRequested;
            quest_journal_window.AbandonRequested -= OnQuestJournalAbandonRequested;
            quest_journal_window.closed -= OnQuestJournalClosed;
        }
        if (quest_button != null) quest_button.Pressed -= OnQuestJournalPressed;
        if (_quest_tracker_toggle_button != null)
            _quest_tracker_toggle_button.Pressed -= OnQuestTrackerTogglePressed;
        if (_quest_tracker_open_button != null)
            _quest_tracker_open_button.Pressed -= OnQuestJournalPressed;
        if (character_info_window != null)
            character_info_window.closed -= _on_character_info_window_closed;
        if (party_management_window != null)
        {
            party_management_window.leader_change_requested -= _on_party_leader_change_requested;
            party_management_window.roster_change_requested -= _on_party_roster_change_requested;
            party_management_window.warehouse_requested -= _on_party_management_warehouse_requested;
            party_management_window.promotion_requested -= _on_party_promotion_requested;
            party_management_window.contingency_setup_requested -= _on_party_contingency_setup_requested;
            party_management_window.unequip_requested -= _on_party_unequip_requested;
            party_management_window.practice_method_switch_requested -=
                _on_party_practice_method_switch_requested;
            party_management_window.practice_slot_configure_requested -=
                _on_party_practice_slot_configure_requested;
            party_management_window.closed -= _on_party_management_window_closed;
        }
        if (contingency_setup_window != null)
        {
            contingency_setup_window.save_requested -= _on_contingency_setup_save_requested;
            contingency_setup_window.charge_requested -= _on_contingency_setup_charge_requested;
            contingency_setup_window.clear_charge_requested -= _on_contingency_setup_clear_charge_requested;
            contingency_setup_window.closed -= _on_contingency_setup_window_closed;
        }
        if (party_warehouse_window != null)
        {
            party_warehouse_window.discard_one_requested -= _on_party_warehouse_discard_one_requested;
            party_warehouse_window.discard_all_requested -= _on_party_warehouse_discard_all_requested;
            party_warehouse_window.use_requested -= _on_party_warehouse_use_requested;
            party_warehouse_window.equip_requested -= _on_party_warehouse_equip_requested;
            party_warehouse_window.closed -= _on_party_warehouse_window_closed;
        }
        if (promotion_choice_window != null)
        {
            promotion_choice_window.choice_submitted -= _on_promotion_choice_submitted;
            promotion_choice_window.cancelled -= _on_promotion_choice_cancelled;
        }
        if (character_reward_window != null)
            character_reward_window.confirmed -= _on_character_reward_confirmed;
        if (battle_loot_settlement_window != null)
        {
            battle_loot_settlement_window.selection_changed -= _on_battle_loot_selection_changed;
            battle_loot_settlement_window.confirm_requested -= _on_battle_loot_confirm_requested;
        }
        if (submap_entry_window != null)
        {
            submap_entry_window.confirmed -= _on_submap_entry_confirmed;
            submap_entry_window.cancelled -= _on_submap_entry_cancelled;
        }
        if (party_button != null)
            party_button.Pressed -= _on_party_button_pressed;
        if (promotion_reminder_button != null)
            promotion_reminder_button.Pressed -= OnPromotionReminderPressed;
        if (menu_button != null)
            menu_button.Pressed -= OnWorldMenuButtonPressed;
        if (submap_return_button != null)
            submap_return_button.Pressed -= OnSubmapReturnButtonPressed;
        if (world_map_view != null)
        {
            world_map_view.cell_clicked -= _on_world_map_cell_clicked;
            world_map_view.cell_right_clicked -= _on_world_map_cell_right_clicked;
        }
        if (battle_map_panel != null)
        {
            battle_map_panel.battle_cell_clicked -= _on_battle_cell_clicked;
            battle_map_panel.battle_facing_direction_selected -= OnBattleFacingDirectionSelected;
            battle_map_panel.battle_cell_right_clicked -= _on_battle_cell_right_clicked;
            battle_map_panel.battle_cell_hovered -= _on_battle_cell_hovered;
            battle_map_panel.battle_skill_slot_selected -= _on_battle_skill_slot_selected;
            battle_map_panel.battle_resolve_pressed -= _on_battle_resolve_pressed;
            battle_map_panel.battle_cycle_variant_pressed -= _on_battle_cycle_variant_pressed;
            battle_map_panel.battle_clear_skill_pressed -= _on_battle_clear_skill_pressed;
            battle_map_panel.battle_confirm_multi_target_pressed -= OnBattleConfirmMultiTargetPressed;
            battle_map_panel.battle_equipment_spell_option_toggled -= OnBattleEquipmentSpellOptionToggled;
            battle_map_panel.battle_prepared_spell_option_toggled -= OnBattlePreparedSpellOptionToggled;
            battle_map_panel.battle_equipment_discharge_toggled -= OnBattleEquipmentDischargeToggled;
            battle_map_panel.battle_hunt_capture_mode_selected -= OnBattleHuntCaptureModeSelected;
            battle_map_panel.battle_equipment_melee_burst_segments_selected -=
                OnBattleEquipmentMeleeBurstSegmentsSelected;
            battle_map_panel.battle_equipment_ranged_augment_mode_selected -=
                OnBattleEquipmentRangedAugmentModeSelected;
            battle_map_panel.battle_equipment_ranged_scatter_confirmed -=
                OnBattleEquipmentRangedScatterConfirmed;
            battle_map_panel.battle_unit_focus_requested -= OnBattleUnitFocusRequested;
            battle_map_panel.battle_unit_inspect_requested -= OnBattleUnitInspectRequested;
            battle_map_panel.battle_cancel_cast_requested -= OnBattleCancelCastRequested;
            battle_map_panel.battle_retreat_requested -= OnBattleRetreatRequested;
            battle_map_panel.battle_display_settings_requested -= OnBattleDisplaySettingsRequested;
            battle_map_panel.battle_load_save_requested -= OnBattleLoadSaveRequested;
            battle_map_panel.battle_return_to_title_requested -= OnBattleReturnToTitleRequested;
            battle_map_panel.PresentationSynchronizationRequested -= OnBattlePresentationSynchronizationRequested;
        }
        if (display_settings_window != null && GodotObject.IsInstanceValid(display_settings_window))
        {
            display_settings_window.settings_apply_requested -= OnBattleDisplaySettingsApplied;
            display_settings_window.cancelled -= OnBattleDisplaySettingsCancelled;
        }
        if (save_list_window != null && GodotObject.IsInstanceValid(save_list_window))
        {
            save_list_window.save_load_requested -= OnBattleSaveLoadSelected;
            save_list_window.closed -= OnBattleSaveListClosed;
        }
        DisconnectWorldHudSignals();
        DisconnectWorldNavigationSignals();
    }

    private void ClearNodeRefs()
    {
        world_map_view = null;
        map_viewport = null;
        battle_map_panel = null;
        runtime_log_dock = null;
        status_panel = null;
        status_label = null;
        promotion_reminder_button = null;
        settlement_window = null;
        quest_board_window = null;
        shop_service_modal = null;
        forge_service_modal = null;
        stagecoach_service_modal = null;
        npc_quest_offer_dialog = null;
        quest_journal_window = null;
        if (quest_button != null && GodotObject.IsInstanceValid(quest_button))
            quest_button.RemoveThemeColorOverride("font_color");
        quest_button = null;
        character_info_window = null;
        party_management_window = null;
        contingency_setup_window = null;
        party_warehouse_window = null;
        promotion_choice_window = null;
        character_reward_window = null;
        battle_loot_settlement_window = null;
        submap_entry_window = null;
        display_settings_window = null;
        save_list_window = null;
        _left_hud_column = null;
        submap_hint_panel = null;
        submap_hint_label = null;
        submap_return_button = null;
        bottom_action_bar = null;
        _bottom_actions_container = null;
        _bottom_actions_spacer = null;
        party_button = null;
        menu_button = null;
        _world_system_menu = null;
        KillQuestToastTween();
        if (_quest_tracker_title != null && GodotObject.IsInstanceValid(_quest_tracker_title))
            _quest_tracker_title.RemoveThemeColorOverride("font_color");
        _quest_tracker_panel = null;
        _quest_tracker_body = null;
        _quest_tracker_title = null;
        _quest_tracker_toggle_button = null;
        _quest_tracker_objectives = null;
        _quest_tracker_hint = null;
        _quest_tracker_open_button = null;
        _quest_toast_panel = null;
        _quest_toast_label = null;
        _quest_toast_queue.Clear();
        _is_quest_toast_active = false;
        _last_consumed_world_notification_seq = 0;
        _last_enqueued_toast_message = "";
        if (battle_loading_progress_bar != null && GodotObject.IsInstanceValid(battle_loading_progress_bar))
        {
            battle_loading_progress_bar.RemoveThemeStyleboxOverride("background");
            battle_loading_progress_bar.RemoveThemeStyleboxOverride("fill");
        }
        _battleLoadingBarBgStyle = null;
        _battleLoadingBarFillStyle = null;
        _statusBarAccent = null;
        _bottomActionBarAccent = null;
        battle_loading_overlay = null;
        battle_loading_label = null;
        battle_loading_status_label = null;
        battle_loading_progress_bar = null;
        battle_loading_percent_label = null;
        ClearWorldHudNodeRefs();
        ClearWorldNavigationRefs();
    }

    private void RenderWindows(string modalId, bool partySelectionOnly = false)
    {
        if (modalId == "settlement")
        {
            settlement_window.ShowSettlement(
                _runtime_proxy.GetSettlementOverviewWindowData("")
            );
            string settlementFeedback = _runtime_proxy.GetSettlementFeedbackText();
            if (!string.IsNullOrEmpty(settlementFeedback))
                settlement_window.SetFeedback(settlementFeedback);
        }
        else
            settlement_window.HideWindow();
        if (modalId == "shop")
            shop_service_modal.ShowShop(_runtime_proxy.GetShopWindowDataTyped());
        else
            shop_service_modal.HideWindow();
        if (modalId == "contract_board" || modalId == "bounty_board")
            quest_board_window.ShowBoard(_runtime_proxy.GetQuestBoardWindowDataTyped());
        else
            quest_board_window.HideWindow();
        if (modalId == "forge")
            forge_service_modal.ShowShop(_runtime_proxy.GetForgeWindowDataTyped());
        else
            forge_service_modal.HideWindow();
        if (modalId == "stagecoach")
            stagecoach_service_modal.ShowStagecoach(
                _runtime_proxy.GetStagecoachWindowDataTyped()
            );
        else
            stagecoach_service_modal.HideWindow();
        // NPC quest offer modal lifecycle is tied to RuntimeModalKind.NpcQuestOffer.
        if (modalId == "npc_quest_offer")
            npc_quest_offer_dialog.ShowDialog(_runtime_proxy.GetNpcQuestOfferWindowDataTyped());
        else
            npc_quest_offer_dialog.HideDialog();
        if (modalId == "quest_journal")
            quest_journal_window.ShowWindow(_runtime_proxy.GetQuestJournalWindowDataTyped());
        else
            quest_journal_window.HideWindow();
        if (modalId == "character_info")
        {
            GameRuntimeCharacterInfoContext infoContext = _runtime_proxy.GetCharacterInfoContextTyped();
            character_info_window.ShowCharacter(infoContext);
            ConfigureBattleCharacterInfoUnitSwitcher(infoContext);
        }
        else
            character_info_window.HideWindow();
        if (modalId == "party")
        {
            StringName selectedMemberId = _runtime_proxy.GetPartySelectedMemberId();
            if (!partySelectionOnly || !party_management_window.Visible
                || !party_management_window.SelectMember(selectedMemberId))
            {
                party_management_window.ShowParty(
                    _runtime_proxy.GetPartyManagementViewDataTyped(), selectedMemberId
                );
            }
        }
        else
            party_management_window.HideWindow();
        if (modalId == "warehouse")
            party_warehouse_window.ShowWarehouse(_runtime_proxy.GetWarehouseWindowDataTyped());
        else
            party_warehouse_window.HideWindow();
        if (modalId == "promotion")
            promotion_choice_window.ShowPromotion(
                _runtime_proxy.GetCurrentPromotionPromptSnapshotPlain()
            );
        else
            promotion_choice_window.HideWindow();
        if (modalId == "battle_loot")
            battle_loot_settlement_window.ShowSettlement(
                _runtime_proxy.GetBattleLootSettlementWindowDataTyped(),
                _runtime_proxy.GetLastBattleReportSummary()
            );
        else
            battle_loot_settlement_window.HideWindow();
        if (modalId == "reward")
            character_reward_window.ShowReward(
                _runtime_proxy.GetActiveReward(),
                _runtime_proxy.GetPendingRewardCount()
            );
        else
            character_reward_window.HideWindow();
        if (
            modalId == "submap_confirm"
            || modalId == "resource_harvest_confirm"
            || modalId == "battle_start_confirm"
            || modalId == "game_over"
        )
        {
            using GodotProjectionLease<GDictionary> promptLease =
                _build_confirmation_prompt(modalId);
            submap_entry_window.ShowPrompt(promptLease.Value);
        }
        else
            submap_entry_window.HideWindow();
    }

    private void ConfigureBattleCharacterInfoUnitSwitcher(
        GameRuntimeCharacterInfoContext infoContext
    )
    {
        if (character_info_window == null)
            return;
        if (
            infoContext == null
            || infoContext.Source != GameRuntimeCharacterInfoSource.Battle
            || _runtime_proxy == null
            || !_runtime_proxy.IsBattleActive()
        )
        {
            character_info_window.ConfigureUnitSwitcher(
                Array.Empty<(StringName UnitId, string Label, bool IsEnemy)>(),
                -1,
                null
            );
            return;
        }

        BattleState battleState = _runtime_proxy.GetBattleState();
        if (battleState == null || battleState.IsEmpty())
        {
            character_info_window.ConfigureUnitSwitcher(
                Array.Empty<(StringName UnitId, string Label, bool IsEnemy)>(),
                -1,
                null
            );
            return;
        }

        StringName playerFaction = BattleObservationRules.GetPlayerFaction(battleState);
        var entries = new List<(StringName UnitId, string Label, bool IsEnemy)>();
        var seenUnitIds = new HashSet<StringName>();

        void TryAddUnit(BattleUnitState unit, bool allowDefeated)
        {
            if (unit == null || unit.unit_id == "" || seenUnitIds.Contains(unit.unit_id))
                return;
            if (!allowDefeated && !unit.IsAlive())
                return;
            if (!BattleObservationRules.IsKnownToPlayer(battleState, unit))
                return;
            seenUnitIds.Add(unit.unit_id);
            string label = string.IsNullOrEmpty(unit.display_name)
                ? unit.unit_id.ToString()
                : unit.display_name;
            bool isEnemy = unit.faction_id != playerFaction;
            entries.Add((unit.unit_id, label, isEnemy));
        }

        foreach (StringName allyId in battleState.GetAllyUnitIdsTyped())
            TryAddUnit(battleState.GetUnit(allyId), allowDefeated: false);
        foreach (StringName enemyId in battleState.GetEnemyUnitIdsTyped())
            TryAddUnit(battleState.GetUnit(enemyId), allowDefeated: false);
        foreach (BattleUnitState unit in battleState.GetUnitsTyped())
            TryAddUnit(unit, allowDefeated: false);

        if (infoContext.UnitId != null && infoContext.UnitId != "" && !seenUnitIds.Contains(infoContext.UnitId))
            TryAddUnit(battleState.GetUnit(infoContext.UnitId), allowDefeated: true);

        int currentIndex = -1;
        for (int index = 0; index < entries.Count; index++)
        {
            if (entries[index].UnitId == infoContext.UnitId)
            {
                currentIndex = index;
                break;
            }
        }

        character_info_window.ConfigureUnitSwitcher(
            entries,
            currentIndex,
            OnBattleCharacterInfoUnitSelected
        );
    }

    private void OnBattleCharacterInfoUnitSelected(StringName unitId)
    {
        if (
            _runtime == null
            || _runtime_proxy == null
            || !_runtime_proxy.IsBattleActive()
            || unitId == null
            || unitId == ""
        )
        {
            return;
        }
        BattleState battleState = _runtime_proxy.GetBattleState();
        BattleUnitState unit = battleState?.GetUnit(unitId);
        if (unit == null || !BattleObservationRules.IsKnownToPlayer(battleState, unit))
            return;
        _runtime_proxy.SwitchBattleCharacterInfoToCoord(unit.GetAnchorCoord());
    }

    private static string DictString(GDictionary dict, string key, string fallback = "") =>
        dict != null && dict.ContainsKey(key) ? dict[key].AsString() : fallback;

    private static int DictInt(GDictionary dict, string key, int fallback = 0) =>
        dict != null && dict.ContainsKey(key) ? dict[key].AsInt32() : fallback;
}
