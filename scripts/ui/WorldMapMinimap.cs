using System;
using System.Collections.Generic;
using Godot;

public partial class WorldMapMinimap : Control
{
    private const int OverviewCanvasLayerIndex = 24;
    private static readonly Vector2 ExpandedDockSize = new(204.0f, 224.0f);
    private static readonly Vector2 CollapsedDockSize = new(204.0f, 32.0f);

    private static readonly Color WarmIvoryTextColor = WorldMapChronicleSkin.WarmIvoryTextColor;
    private static readonly Color MutedParchmentTextColor = WorldMapChronicleSkin.MutedParchmentTextColor;
    private static readonly Color GoldAccentColor = WorldMapChronicleSkin.GoldAccentColor;
    private static readonly Color OverviewShadeColor = new(0.010f, 0.012f, 0.018f, 0.76f);

    internal event Action<Vector2I> MapCoordRequested;
    internal event Action OverviewVisibilityChanged;

    internal bool IsCollapsed { get; private set; }
    internal bool IsOverviewOpen { get; private set; }

    internal WorldMapGridSystem GridSystem { get; private set; }
    internal WorldMapFogSystem FogSystem { get; private set; }
    internal string PlayerFactionId { get; private set; } = "player";
    internal WorldRuntimeData WorldData { get; private set; } = WorldRuntimeData.Empty();
    internal Vector2I PlayerCoord { get; private set; } = Vector2I.Zero;
    internal Rect2 CameraVisibleRectCells { get; private set; }
    internal Vector2I? TrackedQuestCoord { get; private set; }
    internal bool TrackedQuestClaimable { get; private set; }
    internal IReadOnlySet<StringName> ActiveQuestEncounterAnchorIds { get; private set; }
    internal int WorldStep { get; private set; }

    private bool _isBuilt;
    private bool _visibilitySignalConnected;
    private PanelContainer _dockPanel;
    private Button _overviewButton;
    private Button _collapseButton;
    private Control _cornerCanvasContainer;
    private WorldMapMinimapCanvas _cornerCanvas;

    private CanvasLayer _overviewCanvasLayer;
    private ColorRect _overviewShade;
    private PanelContainer _overviewPanel;
    private Button _overviewCloseButton;
    private WorldMapMinimapCanvas _overviewMapCanvas;

    private StyleBoxFlat _dockPanelStyle;
    private StyleBoxFlat _overviewPanelStyle;
    private StyleBoxFlat _canvasFrameStyle;
    private StyleBoxFlat _buttonNormalStyle;
    private StyleBoxFlat _buttonHoverStyle;
    private StyleBoxFlat _buttonPressedStyle;

    public WorldMapMinimap()
    {
        Name = "WorldMapMinimap";
        MouseFilter = MouseFilterEnum.Pass;
        CustomMinimumSize = ExpandedDockSize;
        Size = ExpandedDockSize;
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!_visibilitySignalConnected)
        {
            VisibilityChanged += OnSelfVisibilityChanged;
            _visibilitySignalConnected = true;
        }
    }

    public override void _Ready()
    {
        base._Ready();
        EnsureBuilt();
        SyncCollapseVisuals();
        SyncOverviewVisibility();
    }

    public override void _ExitTree()
    {
        if (_visibilitySignalConnected)
        {
            VisibilityChanged -= OnSelfVisibilityChanged;
            _visibilitySignalConnected = false;
        }
        DisconnectSignals();
        MapCoordRequested = null;
        OverviewVisibilityChanged = null;

        GridSystem = null;
        FogSystem = null;
        WorldData = WorldRuntimeData.Empty();
        ActiveQuestEncounterAnchorIds = null;

        _dockPanel = null;
        _overviewButton = null;
        _collapseButton = null;
        _cornerCanvasContainer = null;
        _cornerCanvas = null;
        _overviewCanvasLayer = null;
        _overviewShade = null;
        _overviewPanel = null;
        _overviewCloseButton = null;
        _overviewMapCanvas = null;
        ClearCachedStyles();
        _isBuilt = false;
        IsOverviewOpen = false;
        base._ExitTree();
    }

    internal void Configure(
        WorldMapGridSystem gridSystem,
        WorldMapFogSystem fogSystem,
        string playerFactionId
    )
    {
        GridSystem = gridSystem;
        FogSystem = fogSystem;
        PlayerFactionId = string.IsNullOrWhiteSpace(playerFactionId)
            ? "player"
            : playerFactionId.Trim();
        QueueCanvasRedraws();
    }

    internal void UpdateState(
        WorldRuntimeData worldData,
        Vector2I playerCoord,
        Rect2 cameraVisibleRectCells,
        Vector2I? trackedQuestCoord,
        bool trackedQuestClaimable,
        IReadOnlySet<StringName> activeQuestEncounterAnchorIds,
        int worldStep
    )
    {
        WorldData = worldData ?? WorldRuntimeData.Empty();
        PlayerCoord = playerCoord;
        CameraVisibleRectCells = cameraVisibleRectCells;
        TrackedQuestCoord = trackedQuestCoord;
        TrackedQuestClaimable = trackedQuestClaimable;
        ActiveQuestEncounterAnchorIds = activeQuestEncounterAnchorIds;
        WorldStep = Math.Max(worldStep, 0);
        QueueCanvasRedraws();
    }

    internal void SetCollapsed(bool collapsed)
    {
        if (IsCollapsed == collapsed && _isBuilt)
            return;
        IsCollapsed = collapsed;
        EnsureBuilt();
        SyncCollapseVisuals();
    }

    internal void ToggleCollapsed() => SetCollapsed(!IsCollapsed);

    internal void OpenOverview()
    {
        if (!GodotObject.IsInstanceValid(this))
            return;
        EnsureBuilt();
        bool wasOpen = IsOverviewOpen;
        IsOverviewOpen = true;
        UpdateOverviewLayoutSize();
        SyncOverviewVisibility();
        QueueCanvasRedraws();
        if (!wasOpen)
            OverviewVisibilityChanged?.Invoke();
    }

    internal void CloseOverview()
    {
        if (!GodotObject.IsInstanceValid(this))
            return;
        bool wasOpen = IsOverviewOpen;
        IsOverviewOpen = false;
        SyncOverviewVisibility();
        if (wasOpen)
            OverviewVisibilityChanged?.Invoke();
    }

    internal void ToggleOverview()
    {
        if (IsOverviewOpen)
            CloseOverview();
        else
            OpenOverview();
    }

    internal Vector2 GetDockSize() => IsCollapsed ? CollapsedDockSize : ExpandedDockSize;

    internal void HandleCanvasCoordSelected(Vector2I coord, bool fromOverview)
    {
        if (fromOverview)
            CloseOverview();
        MapCoordRequested?.Invoke(coord);
    }

    private void EnsureBuilt()
    {
        if (_isBuilt)
            return;
        _isBuilt = true;

        Theme chronicleTheme = WorldMapChronicleSkin.TryLoadChronicleTheme();
        if (chronicleTheme != null)
            Theme = chronicleTheme;

        EnsureStyles();
        BuildCornerDock(chronicleTheme);
        BuildOverviewOverlay(chronicleTheme);
    }

    private void BuildCornerDock(Theme chronicleTheme)
    {
        _dockPanel = new PanelContainer
        {
            Name = "MinimapDockPanel",
            MouseFilter = MouseFilterEnum.Stop,
            Theme = chronicleTheme,
        };
        SetControlFullRect(_dockPanel);
        _dockPanel.AddThemeStyleboxOverride("panel", _dockPanelStyle);
        AddChild(_dockPanel);

        WorldMapChronicleFrame dockFrame = WorldMapChronicleFrame.Attach(_dockPanel, cornerSize: 30.0f, headerGlowHeight: 30.0f);
        dockFrame.InsetRuleMargin = 0.0f;

        var dockMargin = new MarginContainer
        {
            Name = "DockMargin",
            MouseFilter = MouseFilterEnum.Pass,
        };
        dockMargin.AddThemeConstantOverride("margin_left", 6);
        dockMargin.AddThemeConstantOverride("margin_right", 6);
        dockMargin.AddThemeConstantOverride("margin_top", 4);
        dockMargin.AddThemeConstantOverride("margin_bottom", 5);
        _dockPanel.AddChild(dockMargin);

        var dockVBox = new VBoxContainer
        {
            Name = "DockContent",
            MouseFilter = MouseFilterEnum.Pass,
        };
        dockVBox.AddThemeConstantOverride("separation", 4);
        dockMargin.AddChild(dockVBox);

        var headerRow = new HBoxContainer
        {
            Name = "HeaderRow",
            CustomMinimumSize = new Vector2(0.0f, 22.0f),
            MouseFilter = MouseFilterEnum.Pass,
        };
        headerRow.AddThemeConstantOverride("separation", 4);
        dockVBox.AddChild(headerRow);

        var titleLabel = new Label
        {
            Name = "MinimapTitleLabel",
            Text = "◈ 编年史缩略图",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 11);
        titleLabel.AddThemeColorOverride("font_color", GoldAccentColor);
        WorldMapChronicleSkin.ApplyTextShadow(titleLabel);
        headerRow.AddChild(titleLabel);

        _overviewButton = CreateCompactButton("OverviewButton", "总览·M", new Vector2(54.0f, 22.0f));
        _overviewButton.TooltipText = "打开全图编年史总览 (M)";
        _overviewButton.Pressed += OnOverviewButtonPressed;
        headerRow.AddChild(_overviewButton);

        _collapseButton = CreateCompactButton("CollapseButton", "−", new Vector2(22.0f, 22.0f));
        _collapseButton.TooltipText = "收起缩略图";
        _collapseButton.Pressed += OnCollapseButtonPressed;
        headerRow.AddChild(_collapseButton);

        var canvasFrame = new PanelContainer
        {
            Name = "CornerCanvasFrame",
            CustomMinimumSize = new Vector2(188.0f, 188.0f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass,
        };
        canvasFrame.AddThemeStyleboxOverride("panel", _canvasFrameStyle);
        dockVBox.AddChild(canvasFrame);
        _cornerCanvasContainer = canvasFrame;

        _cornerCanvas = new WorldMapMinimapCanvas
        {
            Name = "CornerMapCanvas",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _cornerCanvas.Bind(this, isOverviewMode: false);
        canvasFrame.AddChild(_cornerCanvas);
    }

    private void BuildOverviewOverlay(Theme chronicleTheme)
    {
        _overviewCanvasLayer = new CanvasLayer
        {
            Name = "WorldMapOverviewCanvas",
            Layer = OverviewCanvasLayerIndex,
            Visible = false,
        };
        AddChild(_overviewCanvasLayer);

        _overviewShade = new ColorRect
        {
            Name = "OverviewShade",
            Color = OverviewShadeColor,
            MouseFilter = MouseFilterEnum.Stop,
        };
        SetControlFullRect(_overviewShade);
        _overviewShade.GuiInput += OnOverviewShadeGuiInput;
        _overviewShade.Resized += OnOverviewViewportResized;
        _overviewCanvasLayer.AddChild(_overviewShade);

        var center = new CenterContainer
        {
            Name = "OverviewCenter",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        SetControlFullRect(center);
        _overviewCanvasLayer.AddChild(center);

        _overviewPanel = new PanelContainer
        {
            Name = "OverviewPanel",
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
            Theme = chronicleTheme,
        };
        _overviewPanel.AddThemeStyleboxOverride("panel", _overviewPanelStyle);
        center.AddChild(_overviewPanel);

        WorldMapChronicleFrame overviewFrame = WorldMapChronicleFrame.Attach(_overviewPanel, cornerSize: 68.0f, headerGlowHeight: 64.0f);
        overviewFrame.InsetRuleMargin = 5.0f;

        var margin = new MarginContainer
        {
            Name = "OverviewMargin",
            MouseFilter = MouseFilterEnum.Pass,
        };
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        _overviewPanel.AddChild(margin);

        var body = new VBoxContainer
        {
            Name = "OverviewBody",
            MouseFilter = MouseFilterEnum.Pass,
        };
        body.AddThemeConstantOverride("separation", 8);
        margin.AddChild(body);

        var titleBar = new HBoxContainer
        {
            Name = "OverviewTitleBar",
            MouseFilter = MouseFilterEnum.Pass,
        };
        titleBar.AddThemeConstantOverride("separation", 10);
        body.AddChild(titleBar);

        var titleColumn = new VBoxContainer
        {
            Name = "OverviewTitleColumn",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleColumn.AddThemeConstantOverride("separation", 0);
        titleBar.AddChild(titleColumn);

        Font headingFont = WorldMapChronicleSkin.TryGetHeadingFont(chronicleTheme);
        var titleLabel = new Label
        {
            Name = "OverviewTitleLabel",
            Text = "世界编年史总览",
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (headingFont != null)
            titleLabel.AddThemeFontOverride("font", headingFont);
        titleLabel.AddThemeFontSizeOverride("font_size", 22);
        titleLabel.AddThemeColorOverride("font_color", WarmIvoryTextColor);
        WorldMapChronicleSkin.ApplyTextShadow(titleLabel, 0.85f, 2);
        if (headingFont != null)
            WorldMapChronicleSkin.ApplyHeadingWeight(titleLabel, WarmIvoryTextColor);
        titleColumn.AddChild(titleLabel);

        var subtitleLabel = new Label
        {
            Name = "OverviewSubtitleLabel",
            Text = "点击任意格定位镜头 · M / Esc 关闭",
            ClipText = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        subtitleLabel.AddThemeFontSizeOverride("font_size", 11);
        subtitleLabel.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        titleColumn.AddChild(subtitleLabel);

        _overviewCloseButton = CreateCompactButton("OverviewCloseButton", "关闭 · Esc", new Vector2(92.0f, 30.0f));
        _overviewCloseButton.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _overviewCloseButton.AddThemeFontSizeOverride("font_size", 12);
        _overviewCloseButton.Pressed += OnOverviewCloseButtonPressed;
        titleBar.AddChild(_overviewCloseButton);

        body.AddChild(new WorldMapChronicleDivider { Name = "OverviewSeparator" });

        var mapFrame = new PanelContainer
        {
            Name = "OverviewMapFrame",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass,
        };
        mapFrame.AddThemeStyleboxOverride("panel", _canvasFrameStyle);
        body.AddChild(mapFrame);

        _overviewMapCanvas = new WorldMapMinimapCanvas
        {
            Name = "OverviewMapCanvas",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _overviewMapCanvas.Bind(this, isOverviewMode: true);
        mapFrame.AddChild(_overviewMapCanvas);

        body.AddChild(BuildOverviewLegendRow());

        UpdateOverviewLayoutSize();
    }

    private static HBoxContainer BuildOverviewLegendRow()
    {
        var row = new HBoxContainer
        {
            Name = "OverviewLegendHint",
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddThemeConstantOverride("separation", 14);

        (WorldMapLegendSwatchKind Kind, string Text)[] entries =
        {
            (WorldMapLegendSwatchKind.Player, "主角"),
            (WorldMapLegendSwatchKind.SettlementTiers, "据点"),
            (WorldMapLegendSwatchKind.TrackedQuest, "追踪任务"),
            (WorldMapLegendSwatchKind.HostileEncounter, "可见敌对"),
            (WorldMapLegendSwatchKind.Resources, "资源"),
            (WorldMapLegendSwatchKind.CameraView, "当前视野"),
        };
        foreach ((WorldMapLegendSwatchKind kind, string text) in entries)
        {
            var chip = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            chip.AddThemeConstantOverride("separation", 4);
            chip.AddChild(
                new WorldMapLegendSwatch
                {
                    Kind = kind,
                    CustomMinimumSize = new Vector2(34.0f, 20.0f),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                    MouseFilter = MouseFilterEnum.Ignore,
                }
            );
            var label = new Label
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", 11);
            label.AddThemeColorOverride("font_color", MutedParchmentTextColor);
            chip.AddChild(label);
            row.AddChild(chip);
        }
        return row;
    }

    private void SyncCollapseVisuals()
    {
        if (!_isBuilt)
            return;

        if (_cornerCanvasContainer != null && GodotObject.IsInstanceValid(_cornerCanvasContainer))
            _cornerCanvasContainer.Visible = !IsCollapsed;

        if (_collapseButton != null && GodotObject.IsInstanceValid(_collapseButton))
        {
            _collapseButton.Text = IsCollapsed ? "+" : "−";
            _collapseButton.TooltipText = IsCollapsed ? "展开缩略图" : "收起缩略图";
        }

        Vector2 dockSize = GetDockSize();
        CustomMinimumSize = dockSize;
        if (AnchorTop >= 0.99f && AnchorBottom >= 0.99f)
            OffsetTop = OffsetBottom - dockSize.Y;
        if (AnchorLeft >= 0.99f && AnchorRight >= 0.99f)
            OffsetLeft = OffsetRight - dockSize.X;
        Size = dockSize;
        QueueCanvasRedraws();
    }

    private void SyncOverviewVisibility()
    {
        if (_overviewCanvasLayer != null && GodotObject.IsInstanceValid(_overviewCanvasLayer))
            _overviewCanvasLayer.Visible = IsOverviewOpen && IsVisibleInTree();
    }

    private void UpdateOverviewLayoutSize()
    {
        if (_overviewPanel == null || !GodotObject.IsInstanceValid(_overviewPanel))
            return;

        Vector2 viewportSize = IsInsideTree()
            ? GetViewportRect().Size
            : new Vector2(1280.0f, 720.0f);
        if (viewportSize.X <= 0.0f || viewportSize.Y <= 0.0f)
            viewportSize = new Vector2(1280.0f, 720.0f);

        float targetHeight = Mathf.Clamp(viewportSize.Y * 0.72f, 380.0f, 940.0f);
        float maxWidth = Mathf.Max(viewportSize.X - 64.0f, 360.0f);

        Vector2I worldCells = GridSystem?.GetWorldSizeCells() ?? new Vector2I(1, 1);
        float aspect =
            worldCells.X > 0 && worldCells.Y > 0
                ? (float)worldCells.X / worldCells.Y
                : 1.0f;
        float mapAreaHeight = Mathf.Max(targetHeight - 128.0f, 240.0f);
        float mapAreaWidth = Mathf.Clamp(mapAreaHeight * aspect, 320.0f, maxWidth - 48.0f);
        float panelWidth = Mathf.Clamp(mapAreaWidth + 48.0f, 560.0f, maxWidth);
        float panelHeight = Mathf.Clamp(targetHeight, 380.0f, Mathf.Max(viewportSize.Y - 48.0f, 380.0f));

        _overviewPanel.CustomMinimumSize = new Vector2(
            Mathf.Round(panelWidth),
            Mathf.Round(panelHeight)
        );
    }

    private void QueueCanvasRedraws()
    {
        if (_cornerCanvas != null && GodotObject.IsInstanceValid(_cornerCanvas) && !IsCollapsed)
            _cornerCanvas.QueueRedraw();
        if (_overviewMapCanvas != null && GodotObject.IsInstanceValid(_overviewMapCanvas) && IsOverviewOpen)
            _overviewMapCanvas.QueueRedraw();
    }

    private void OnOverviewButtonPressed() => ToggleOverview();

    private void OnCollapseButtonPressed() => ToggleCollapsed();

    private void OnOverviewCloseButtonPressed() => CloseOverview();

    private void OnOverviewViewportResized()
    {
        if (IsOverviewOpen)
        {
            UpdateOverviewLayoutSize();
            QueueCanvasRedraws();
        }
    }

    private void OnOverviewShadeGuiInput(InputEvent @event)
    {
        if (!IsOverviewOpen)
            return;
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            _overviewShade?.AcceptEvent();
            CloseOverview();
        }
    }

    private void OnSelfVisibilityChanged()
    {
        if (IsInsideTree() && !IsVisibleInTree() && IsOverviewOpen)
            CloseOverview();
        else
            SyncOverviewVisibility();
    }

    private void DisconnectSignals()
    {
        if (_overviewButton != null && GodotObject.IsInstanceValid(_overviewButton))
            _overviewButton.Pressed -= OnOverviewButtonPressed;
        if (_collapseButton != null && GodotObject.IsInstanceValid(_collapseButton))
            _collapseButton.Pressed -= OnCollapseButtonPressed;
        if (_overviewCloseButton != null && GodotObject.IsInstanceValid(_overviewCloseButton))
            _overviewCloseButton.Pressed -= OnOverviewCloseButtonPressed;
        if (_overviewShade != null && GodotObject.IsInstanceValid(_overviewShade))
        {
            _overviewShade.GuiInput -= OnOverviewShadeGuiInput;
            _overviewShade.Resized -= OnOverviewViewportResized;
        }
    }

    private Button CreateCompactButton(string name, string text, Vector2 minSize)
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            CustomMinimumSize = minSize,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        button.AddThemeFontSizeOverride("font_size", 11);
        WorldMapChronicleSkin.ApplyButtonStyles(button, _buttonNormalStyle, _buttonHoverStyle, _buttonPressedStyle);
        return button;
    }

    private void EnsureStyles()
    {
        if (_dockPanelStyle != null)
            return;

        _dockPanelStyle = WorldMapChronicleSkin.BuildPanelStyle(shadowSize: 14.0f, shadowOffsetY: 4.0f, shadowAlpha: 0.55f);
        _overviewPanelStyle = WorldMapChronicleSkin.BuildPanelStyle(shadowSize: 32.0f, shadowOffsetY: 10.0f, shadowAlpha: 0.72f);
        _overviewPanelStyle.BgColor = new Color(0.026f, 0.029f, 0.036f, 0.985f);

        _canvasFrameStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.012f, 0.012f, 0.014f, 1.0f),
            BorderColor = new Color(0.70f, 0.57f, 0.34f, 0.62f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 1,
            CornerRadiusTopRight = 1,
            CornerRadiusBottomRight = 1,
            CornerRadiusBottomLeft = 1,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.45f),
            ShadowSize = 4,
        };

        _buttonNormalStyle = WorldMapChronicleSkin.BuildButtonNormalStyle(5.0f, 2.0f);
        _buttonHoverStyle = WorldMapChronicleSkin.BuildButtonHoverStyle(5.0f, 2.0f);
        _buttonPressedStyle = WorldMapChronicleSkin.BuildButtonPressedStyle(5.0f, 2.0f);
    }

    private void ClearCachedStyles()
    {
        _dockPanelStyle = null;
        _overviewPanelStyle = null;
        _canvasFrameStyle = null;
        _buttonNormalStyle = null;
        _buttonHoverStyle = null;
        _buttonPressedStyle = null;
    }

    private static void SetControlFullRect(Control control)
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
}

public partial class WorldMapMinimapCanvas : Control
{
    private static readonly Color CanvasBackdropColor = new(0.012f, 0.012f, 0.014f, 1.0f);
    private static readonly Color ParchmentTint = new(0.80f, 0.74f, 0.64f, 1.0f);
    private static readonly Color ParchmentBackdropTint = new(0.20f, 0.18f, 0.16f, 1.0f);
    private static readonly Color ParchmentFallbackColor = new(0.30f, 0.25f, 0.18f, 1.0f);
    private static readonly Color MapBorderGoldColor = new(0.80f, 0.66f, 0.40f, 0.72f);
    private static readonly Color InkOutlineColor = new(0.06f, 0.045f, 0.03f, 0.88f);

    // Fog texels use straight alpha over the parchment: ink-dark unknown, smoked explored, clear visible.
    private static readonly byte[] UnexploredFogTexel = { 12, 9, 7, 196 };
    private static readonly byte[] ExploredFogTexel = { 24, 17, 10, 72 };
    private static readonly byte[] VisibleFogTexel = { 40, 28, 14, 0 };

    private static readonly Color VillageTierColor = new(0.57f, 0.75f, 0.43f, 1.0f);
    private static readonly Color TownTierColor = new(0.51f, 0.70f, 0.84f, 1.0f);
    private static readonly Color CityTierColor = new(0.78f, 0.63f, 0.42f, 1.0f);
    private static readonly Color CapitalTierColor = new(0.74f, 0.48f, 0.76f, 1.0f);
    private static readonly Color StrongholdTierColor = new(0.90f, 0.43f, 0.31f, 1.0f);
    private static readonly Color MetropolisTierColor = new(0.95f, 0.82f, 0.45f, 1.0f);
    private static readonly Color FallbackTierColor = new(0.76f, 0.62f, 0.36f, 1.0f);

    private static readonly Color FarmColor = new(0.48f, 0.73f, 0.35f, 0.95f);
    private static readonly Color HerbColor = new(0.26f, 0.82f, 0.58f, 0.95f);
    private static readonly Color MineColor = new(0.72f, 0.77f, 0.84f, 0.95f);

    private static readonly Color HostileEncounterColor = new(0.92f, 0.28f, 0.24f, 0.96f);
    private static readonly Color SuppressedEncounterColor = new(0.54f, 0.50f, 0.44f, 0.68f);
    private static readonly Color WorldEventColor = new(0.95f, 0.78f, 0.28f, 0.98f);
    private static readonly Color WorldNpcColor = new(0.42f, 0.77f, 0.87f, 0.95f);
    private static readonly Color QuestActiveColor = new(0.96f, 0.76f, 0.30f, 0.98f);
    private static readonly Color QuestClaimableColor = new(1.0f, 0.88f, 0.36f, 1.0f);
    private static readonly Color PlayerFillColor = new(0.98f, 0.96f, 0.88f, 1.0f);
    private static readonly Color PlayerRimColor = new(0.05f, 0.06f, 0.08f, 1.0f);
    private static readonly Color CameraRectStrokeColor = new(0.98f, 0.85f, 0.48f, 0.95f);
    private static readonly Color CameraRectShadowColor = new(0.04f, 0.03f, 0.02f, 0.70f);
    private static readonly Color CameraRectFillColor = new(0.96f, 0.82f, 0.44f, 0.07f);
    private static readonly Color LabelBgColor = new(0.045f, 0.036f, 0.028f, 0.90f);
    private static readonly Color LabelBorderColor = new(0.80f, 0.66f, 0.40f, 0.78f);
    private static readonly Color LabelTextColor = new(0.97f, 0.92f, 0.80f, 1.0f);

    private WorldMapMinimap _owner;
    private bool _isOverviewMode;
    private bool _isDragging;

    private Texture2D _parchmentTexture;
    private Texture2D _compassTexture;
    private Image _fogImage;
    private ImageTexture _fogTexture;
    private byte[] _fogBytes;
    private Vector2I _fogImageSize;

    public WorldMapMinimapCanvas()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    internal void Bind(WorldMapMinimap owner, bool isOverviewMode)
    {
        _owner = owner;
        _isOverviewMode = isOverviewMode;
    }

    public override void _Ready()
    {
        base._Ready();
        _parchmentTexture = WorldMapChronicleSkin.TryLoadTexture(WorldMapChronicleSkin.ParchmentTexturePath);
        _compassTexture = WorldMapChronicleSkin.TryLoadTexture(WorldMapChronicleSkin.CompassTexturePath);
    }

    public override void _ExitTree()
    {
        _owner = null;
        _isDragging = false;
        _parchmentTexture = null;
        _compassTexture = null;
        ReleaseFogTexture();
        base._ExitTree();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
        else if (what == NotificationMouseExit)
            _isDragging = false;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_owner == null)
            return;

        if (@event is InputEventMouseButton mouseButton && mouseButton.ButtonIndex == MouseButton.Left)
        {
            if (mouseButton.Pressed)
            {
                _isDragging = !_isOverviewMode;
                if (TryLocalToWorldCoord(mouseButton.Position, out Vector2I coord))
                    _owner.HandleCanvasCoordSelected(coord, _isOverviewMode);
            }
            else
            {
                _isDragging = false;
            }
            AcceptEvent();
            return;
        }

        if (@event is InputEventMouseMotion mouseMotion && _isDragging && !_isOverviewMode)
        {
            if (TryLocalToWorldCoord(mouseMotion.Position, out Vector2I coord))
                _owner.HandleCanvasCoordSelected(coord, fromOverview: false);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), CanvasBackdropColor);

        if (_owner == null || _owner.GridSystem == null || _owner.FogSystem == null)
            return;
        if (!TryComputeMapTransform(out Vector2I worldSize, out Rect2 mapRect, out float cellPx))
            return;

        DrawParchment(mapRect);
        DrawFogLayer(worldSize, mapRect);
        DrawCompassRose(mapRect);
        DrawEdgeVignette(mapRect);
        DrawSettlements(mapRect.Position, cellPx);
        DrawResources(mapRect.Position, cellPx);
        DrawWorldEvents(mapRect.Position, cellPx);
        DrawEncounters(mapRect.Position, cellPx);
        DrawWorldNpcs(mapRect.Position, cellPx);
        DrawTrackedQuest(worldSize, mapRect.Position, cellPx);
        DrawPlayer(worldSize, mapRect.Position, cellPx);
        DrawCameraViewportRect(worldSize, mapRect.Position, cellPx);
        DrawMapBorder(mapRect);

        if (_isOverviewMode)
            DrawOverviewSettlementLabels(mapRect, cellPx);
    }

    private bool TryComputeMapTransform(
        out Vector2I worldSize,
        out Rect2 mapRect,
        out float cellPx
    )
    {
        worldSize = _owner?.GridSystem?.GetWorldSizeCells() ?? Vector2I.Zero;
        if (worldSize.X <= 0 || worldSize.Y <= 0 || Size.X <= 4.0f || Size.Y <= 4.0f)
        {
            mapRect = default;
            cellPx = 0.0f;
            return false;
        }

        float pad = _isOverviewMode ? 10.0f : 3.0f;
        float availW = Mathf.Max(Size.X - pad * 2.0f, 1.0f);
        float availH = Mathf.Max(Size.Y - pad * 2.0f, 1.0f);
        cellPx = Mathf.Min(availW / worldSize.X, availH / worldSize.Y);
        if (cellPx <= 0.0f)
        {
            mapRect = default;
            return false;
        }

        var mapSize = new Vector2(worldSize.X * cellPx, worldSize.Y * cellPx);
        var origin = (Size - mapSize) * 0.5f;
        mapRect = new Rect2(origin, mapSize);
        return true;
    }

    private bool TryLocalToWorldCoord(Vector2 localPos, out Vector2I coord)
    {
        if (!TryComputeMapTransform(out Vector2I worldSize, out Rect2 mapRect, out float cellPx))
        {
            coord = Vector2I.Zero;
            return false;
        }

        int x = Mathf.Clamp(
            Mathf.FloorToInt((localPos.X - mapRect.Position.X) / cellPx),
            0,
            worldSize.X - 1
        );
        int y = Mathf.Clamp(
            Mathf.FloorToInt((localPos.Y - mapRect.Position.Y) / cellPx),
            0,
            worldSize.Y - 1
        );
        coord = new Vector2I(x, y);
        return true;
    }

    private void DrawParchment(Rect2 mapRect)
    {
        if (_parchmentTexture != null && _isOverviewMode)
            DrawTextureRect(_parchmentTexture, new Rect2(Vector2.Zero, Size), false, ParchmentBackdropTint);
        if (_parchmentTexture != null)
            DrawTextureRect(_parchmentTexture, mapRect, false, ParchmentTint);
        else
            DrawRect(mapRect, ParchmentFallbackColor);
    }

    // One texel per world cell, uploaded into a reused Image/ImageTexture and drawn with linear
    // filtering so fog boundaries read as soft ink washes instead of hard cell staircases.
    private void DrawFogLayer(Vector2I worldSize, Rect2 mapRect)
    {
        if (!RebuildFogTexture(worldSize))
            return;
        DrawTextureRect(_fogTexture, mapRect, false);
    }

    private bool RebuildFogTexture(Vector2I worldSize)
    {
        WorldMapFogSystem fogSystem = _owner.FogSystem;
        string factionId = _owner.PlayerFactionId;
        int byteCount = worldSize.X * worldSize.Y * 4;
        if (_fogBytes == null || _fogBytes.Length != byteCount)
            _fogBytes = new byte[byteCount];

        int offset = 0;
        for (int y = 0; y < worldSize.Y; y++)
        {
            for (int x = 0; x < worldSize.X; x++)
            {
                WorldMapFogStateKind state = WorldMapFogSystem.ToFogStateKind(
                    fogSystem.GetFogState(new Vector2I(x, y), factionId)
                );
                byte[] texel = state switch
                {
                    WorldMapFogStateKind.Visible => VisibleFogTexel,
                    WorldMapFogStateKind.Explored => ExploredFogTexel,
                    _ => UnexploredFogTexel,
                };
                _fogBytes[offset] = texel[0];
                _fogBytes[offset + 1] = texel[1];
                _fogBytes[offset + 2] = texel[2];
                _fogBytes[offset + 3] = texel[3];
                offset += 4;
            }
        }

        if (_fogImage == null || _fogTexture == null || _fogImageSize != worldSize)
        {
            ReleaseFogTexture();
            _fogImage = Image.CreateFromData(worldSize.X, worldSize.Y, false, Image.Format.Rgba8, _fogBytes);
            if (_fogImage == null)
                return false;
            _fogTexture = ImageTexture.CreateFromImage(_fogImage);
            _fogImageSize = worldSize;
            return _fogTexture != null;
        }

        _fogImage.SetData(worldSize.X, worldSize.Y, false, Image.Format.Rgba8, _fogBytes);
        _fogTexture.Update(_fogImage);
        return true;
    }

    private void ReleaseFogTexture()
    {
        _fogTexture?.Dispose();
        _fogTexture = null;
        _fogImage?.Dispose();
        _fogImage = null;
        _fogImageSize = Vector2I.Zero;
    }

    private void DrawCompassRose(Rect2 mapRect)
    {
        if (_compassTexture == null)
            return;
        float size;
        Vector2 position;
        float alpha;
        if (_isOverviewMode)
        {
            size = Mathf.Clamp(Mathf.Min(mapRect.Size.X, mapRect.Size.Y) * 0.24f, 64.0f, 150.0f);
            position = mapRect.End - new Vector2(size + 12.0f, size + 12.0f);
            alpha = 0.62f;
        }
        else
        {
            size = Mathf.Clamp(Mathf.Min(mapRect.Size.X, mapRect.Size.Y) * 0.22f, 26.0f, 46.0f);
            position = new Vector2(mapRect.End.X - size - 4.0f, mapRect.Position.Y + 4.0f);
            alpha = 0.50f;
        }
        DrawTextureRect(_compassTexture, new Rect2(position, new Vector2(size, size)), false, new Color(1.0f, 1.0f, 1.0f, alpha));
    }

    private void DrawEdgeVignette(Rect2 mapRect)
    {
        float depth = Mathf.Min(mapRect.Size.X, mapRect.Size.Y) * (_isOverviewMode ? 0.07f : 0.09f);
        if (depth < 2.0f)
            return;
        Color dark = new(0.02f, 0.015f, 0.01f, 0.55f);
        Color clear = new(0.02f, 0.015f, 0.01f, 0.0f);
        Vector2 p0 = mapRect.Position;
        Vector2 p1 = mapRect.End;
        // top, bottom, left, right gradient bands (overlap at corners deepens them naturally)
        DrawPolygon(
            new[] { p0, new Vector2(p1.X, p0.Y), new Vector2(p1.X, p0.Y + depth), new Vector2(p0.X, p0.Y + depth) },
            new[] { dark, dark, clear, clear }
        );
        DrawPolygon(
            new[] { new Vector2(p0.X, p1.Y - depth), new Vector2(p1.X, p1.Y - depth), p1, new Vector2(p0.X, p1.Y) },
            new[] { clear, clear, dark, dark }
        );
        DrawPolygon(
            new[] { p0, new Vector2(p0.X + depth, p0.Y), new Vector2(p0.X + depth, p1.Y), new Vector2(p0.X, p1.Y) },
            new[] { dark, clear, clear, dark }
        );
        DrawPolygon(
            new[] { new Vector2(p1.X - depth, p0.Y), new Vector2(p1.X, p0.Y), p1, new Vector2(p1.X - depth, p1.Y) },
            new[] { clear, dark, dark, clear }
        );
    }

    private void DrawMapBorder(Rect2 mapRect)
    {
        DrawRect(mapRect.Grow(0.5f), InkOutlineColor, false, 2.0f);
        DrawRect(mapRect.Grow(-1.5f), MapBorderGoldColor, false, 1.0f);
        if (_isOverviewMode)
            DrawRect(mapRect.Grow(-4.5f), new Color(0.80f, 0.66f, 0.40f, 0.26f), false, 1.0f);
    }

    private void DrawSettlements(Vector2 mapOrigin, float cellPx)
    {
        WorldRuntimeData worldData = _owner.WorldData;
        if (worldData == null)
            return;

        float minDrawSize = _isOverviewMode ? 8.0f : 3.6f;
        float outline = _isOverviewMode ? 1.5f : 1.0f;
        foreach (WorldMapSettlementRecordData settlement in worldData.Settlements)
        {
            if (settlement == null)
                continue;
            if (!TryGetSettlementDiscovery(settlement, out bool anyVisible))
                continue;

            Vector2I sizeCells = new(
                Mathf.Max(settlement.FootprintSize.X, 1),
                Mathf.Max(settlement.FootprintSize.Y, 1)
            );
            Vector2 center = mapOrigin + new Vector2(
                (settlement.Origin.X + sizeCells.X * 0.5f) * cellPx,
                (settlement.Origin.Y + sizeCells.Y * 0.5f) * cellPx
            );
            var drawSize = new Vector2(
                Mathf.Max(sizeCells.X * cellPx, minDrawSize),
                Mathf.Max(sizeCells.Y * cellPx, minDrawSize)
            );
            var rect = new Rect2(center - drawSize * 0.5f, drawSize);
            Color tierColor = ResolveSettlementTierColor(settlement.Tier);
            if (!anyVisible)
                tierColor = new Color(tierColor.R * 0.72f, tierColor.G * 0.72f, tierColor.B * 0.72f, 0.90f);

            if (_isOverviewMode)
                DrawRect(rect.Grow(3.0f), new Color(0.0f, 0.0f, 0.0f, 0.28f));
            DrawRect(rect.Grow(outline), InkOutlineColor);
            DrawRect(rect, tierColor);
            if (_isOverviewMode && rect.Size.X >= 8.0f)
            {
                // engraved inner bevel: light top-left, dark bottom-right
                DrawLine(rect.Position + new Vector2(1.0f, 1.0f), new Vector2(rect.End.X - 1.0f, rect.Position.Y + 1.0f), new Color(1.0f, 0.96f, 0.82f, 0.45f), 1.0f);
                DrawLine(rect.Position + new Vector2(1.0f, 1.0f), new Vector2(rect.Position.X + 1.0f, rect.End.Y - 1.0f), new Color(1.0f, 0.96f, 0.82f, 0.30f), 1.0f);
                DrawLine(new Vector2(rect.Position.X + 1.0f, rect.End.Y - 1.0f), rect.End - new Vector2(1.0f, 1.0f), new Color(0.0f, 0.0f, 0.0f, 0.40f), 1.0f);
            }
            DrawRect(
                rect,
                anyVisible
                    ? new Color(0.98f, 0.88f, 0.60f, 0.85f)
                    : new Color(0.70f, 0.60f, 0.40f, 0.60f),
                false,
                1.0f
            );
        }
    }

    private void DrawOverviewSettlementLabels(Rect2 mapRect, float cellPx)
    {
        Font font = GetThemeDefaultFont();
        WorldRuntimeData worldData = _owner.WorldData;
        if (font == null || worldData == null)
            return;

        const int fontSize = 12;
        var placedRects = new List<Rect2>();
        foreach (WorldMapSettlementRecordData settlement in worldData.Settlements)
        {
            if (settlement == null || string.IsNullOrWhiteSpace(settlement.DisplayName))
                continue;
            if (!TryGetSettlementDiscovery(settlement, out bool anyVisible))
                continue;

            Vector2I sizeCells = new(
                Mathf.Max(settlement.FootprintSize.X, 1),
                Mathf.Max(settlement.FootprintSize.Y, 1)
            );
            Vector2 center = mapRect.Position + new Vector2(
                (settlement.Origin.X + sizeCells.X * 0.5f) * cellPx,
                (settlement.Origin.Y + sizeCells.Y) * cellPx
            );

            string name = settlement.DisplayName.Trim();
            Vector2 textSize = font.GetStringSize(name, HorizontalAlignment.Left, -1.0f, fontSize);
            const float padX = 9.0f;
            const float padY = 2.0f;
            Vector2 boxSize = textSize + new Vector2(padX * 2.0f, padY * 2.0f);
            float x = Mathf.Clamp(
                center.X - boxSize.X * 0.5f,
                mapRect.Position.X + 2.0f,
                Mathf.Max(mapRect.Position.X + 2.0f, mapRect.End.X - boxSize.X - 2.0f)
            );
            float minY = mapRect.Position.Y + 2.0f;
            float maxY = Mathf.Max(minY, mapRect.End.Y - boxSize.Y - 2.0f);
            float y = center.Y + 4.0f;
            if (y + boxSize.Y > mapRect.End.Y - 2.0f)
                y = mapRect.Position.Y + settlement.Origin.Y * cellPx - boxSize.Y - 4.0f;
            y = Mathf.Clamp(y, minY, maxY);

            var bgRect = new Rect2(new Vector2(x, y), boxSize);
            for (int attempt = 0; attempt < 4; attempt++)
            {
                bool overlaps = false;
                foreach (Rect2 existing in placedRects)
                {
                    if (bgRect.Grow(1.5f).Intersects(existing))
                    {
                        overlaps = true;
                        float aboveY = existing.Position.Y - boxSize.Y - 3.0f;
                        float belowY = existing.End.Y + 3.0f;
                        y = belowY <= maxY ? belowY : Mathf.Clamp(aboveY, minY, maxY);
                        bgRect = new Rect2(new Vector2(x, y), boxSize);
                        break;
                    }
                }
                if (!overlaps)
                    break;
            }
            placedRects.Add(bgRect);
            DrawCartouche(font, fontSize, bgRect, padX, padY, name, anyVisible ? 1.0f : 0.78f);
        }
    }

    // Banner-style nameplate: ink plate, gold rule, notched lozenge end caps.
    private void DrawCartouche(Font font, int fontSize, Rect2 rect, float padX, float padY, string text, float alpha)
    {
        Color bg = new(LabelBgColor.R, LabelBgColor.G, LabelBgColor.B, LabelBgColor.A * alpha);
        Color border = new(LabelBorderColor.R, LabelBorderColor.G, LabelBorderColor.B, LabelBorderColor.A * alpha);
        float midY = rect.Position.Y + rect.Size.Y * 0.5f;
        float notch = Mathf.Min(5.0f, rect.Size.Y * 0.45f);
        Vector2[] plate =
        {
            new(rect.Position.X + notch, rect.Position.Y),
            new(rect.End.X - notch, rect.Position.Y),
            new(rect.End.X, midY),
            new(rect.End.X - notch, rect.End.Y),
            new(rect.Position.X + notch, rect.End.Y),
            new(rect.Position.X, midY),
        };
        DrawColoredPolygon(OffsetPoints(plate, new Vector2(0.0f, 1.5f)), new Color(0.0f, 0.0f, 0.0f, 0.40f * alpha));
        DrawColoredPolygon(plate, bg);
        var outline = new Vector2[plate.Length + 1];
        plate.CopyTo(outline, 0);
        outline[plate.Length] = plate[0];
        DrawPolyline(outline, border, 1.0f, true);

        Color accent = new(0.96f, 0.82f, 0.44f, 0.9f * alpha);
        DrawCircle(new Vector2(rect.Position.X + notch + 1.5f, midY), 1.2f, accent);
        DrawCircle(new Vector2(rect.End.X - notch - 1.5f, midY), 1.2f, accent);

        Vector2 textPos = new(rect.Position.X + padX, rect.Position.Y + padY + font.GetAscent(fontSize));
        DrawString(font, textPos + new Vector2(0.0f, 1.0f), text, HorizontalAlignment.Left, -1.0f, fontSize, new Color(0.0f, 0.0f, 0.0f, 0.7f * alpha));
        DrawString(
            font,
            textPos,
            text,
            HorizontalAlignment.Left,
            -1.0f,
            fontSize,
            new Color(LabelTextColor.R, LabelTextColor.G, LabelTextColor.B, alpha)
        );
    }

    private static Vector2[] OffsetPoints(Vector2[] points, Vector2 offset)
    {
        var result = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++)
            result[i] = points[i] + offset;
        return result;
    }

    private void DrawResources(Vector2 mapOrigin, float cellPx)
    {
        WorldRuntimeData worldData = _owner.WorldData;
        if (worldData == null)
            return;

        WorldMapFogSystem fogSystem = _owner.FogSystem;
        string factionId = _owner.PlayerFactionId;
        float markerSize = Mathf.Max(cellPx * 0.85f, _isOverviewMode ? 4.6f : 2.4f);
        Vector2 half = Vector2.One * (markerSize * 0.5f);

        foreach (WorldMapResourceNodeData node in worldData.ResourceNodes)
        {
            if (node == null || !node.Exists)
                continue;
            WorldMapFogStateKind fog = WorldMapFogSystem.ToFogStateKind(
                fogSystem.GetFogState(node.WorldCoord, factionId)
            );
            if (fog == WorldMapFogStateKind.Unexplored)
                continue;

            Color color = node.NodeKind switch
            {
                WorldMapResourceNodeData.KindFarm => FarmColor,
                WorldMapResourceNodeData.KindHerbGarden => HerbColor,
                _ => MineColor,
            };
            if (fog == WorldMapFogStateKind.Explored)
                color = new Color(color.R * 0.74f, color.G * 0.74f, color.B * 0.74f, 0.82f);

            Vector2 center = CellCenter(node.WorldCoord, mapOrigin, cellPx);
            var rect = new Rect2(center - half, Vector2.One * markerSize);
            DrawRect(rect.Grow(1.0f), InkOutlineColor);
            DrawRect(rect, color);
        }
    }

    private void DrawWorldEvents(Vector2 mapOrigin, float cellPx)
    {
        WorldRuntimeData worldData = _owner.WorldData;
        if (worldData == null)
            return;

        WorldMapFogSystem fogSystem = _owner.FogSystem;
        string factionId = _owner.PlayerFactionId;
        float radius = Mathf.Max(cellPx * 0.7f, _isOverviewMode ? 4.8f : 2.8f);

        foreach (WorldMapEventData evt in worldData.WorldEvents)
        {
            if (evt == null || !evt.IsDiscovered)
                continue;
            WorldMapFogStateKind fog = WorldMapFogSystem.ToFogStateKind(
                fogSystem.GetFogState(evt.WorldCoord, factionId)
            );
            if (fog == WorldMapFogStateKind.Unexplored)
                continue;

            float r = evt.IsTriggerableSubmapEntry ? radius * 1.15f : radius;
            Color color = fog == WorldMapFogStateKind.Visible
                ? WorldEventColor
                : new Color(WorldEventColor.R * 0.76f, WorldEventColor.G * 0.76f, WorldEventColor.B * 0.76f, 0.85f);
            Vector2 center = CellCenter(evt.WorldCoord, mapOrigin, cellPx);
            DrawDiamond(center, r + 1.3f, InkOutlineColor);
            DrawDiamond(center, r, color);
        }
    }

    private void DrawEncounters(Vector2 mapOrigin, float cellPx)
    {
        WorldRuntimeData worldData = _owner.WorldData;
        if (worldData == null)
            return;

        WorldMapFogSystem fogSystem = _owner.FogSystem;
        string factionId = _owner.PlayerFactionId;
        IReadOnlySet<StringName> questAnchors = _owner.ActiveQuestEncounterAnchorIds;
        int worldStep = _owner.WorldStep;
        float radius = Mathf.Max(cellPx * 0.55f, _isOverviewMode ? 4.0f : 2.2f);

        foreach (EncounterAnchorData anchor in worldData.EncounterAnchors)
        {
            if (anchor == null || anchor.is_cleared)
                continue;
            if (!fogSystem.IsVisible(anchor.world_coord, factionId))
                continue;

            Vector2 center = CellCenter(anchor.world_coord, mapOrigin, cellPx);
            bool isQuest = questAnchors != null && questAnchors.Contains(anchor.entity_id);
            bool isSuppressed = anchor.suppressed_until_step > worldStep;
            if (isQuest)
            {
                DrawCircle(center, radius + 2.8f, InkOutlineColor);
                DrawCircle(center, radius + 1.8f, QuestActiveColor);
                DrawCircle(center, radius, HostileEncounterColor);
            }
            else if (isSuppressed)
            {
                DrawCircle(center, radius * 0.85f + 1.0f, InkOutlineColor);
                DrawCircle(center, radius * 0.85f, SuppressedEncounterColor);
            }
            else
            {
                DrawCircle(center, radius + 1.0f, InkOutlineColor);
                DrawCircle(center, radius, HostileEncounterColor);
            }
        }
    }

    private void DrawWorldNpcs(Vector2 mapOrigin, float cellPx)
    {
        WorldRuntimeData worldData = _owner.WorldData;
        if (worldData == null)
            return;

        WorldMapFogSystem fogSystem = _owner.FogSystem;
        string factionId = _owner.PlayerFactionId;
        float radius = Mathf.Max(cellPx * 0.52f, _isOverviewMode ? 3.7f : 2.1f);

        foreach (WorldMapNpcData npc in worldData.WorldNpcs)
        {
            if (npc == null || npc.IsEmpty)
                continue;
            if (!fogSystem.IsVisible(npc.Coord, factionId))
                continue;
            Vector2 center = CellCenter(npc.Coord, mapOrigin, cellPx);
            DrawCircle(center, radius + 1.0f, InkOutlineColor);
            DrawCircle(center, radius, WorldNpcColor);
        }
    }

    private void DrawTrackedQuest(Vector2I worldSize, Vector2 mapOrigin, float cellPx)
    {
        if (!_owner.TrackedQuestCoord.HasValue)
            return;
        Vector2I coord = _owner.TrackedQuestCoord.Value;
        if (coord.X < 0 || coord.Y < 0 || coord.X >= worldSize.X || coord.Y >= worldSize.Y)
            return;

        Vector2 center = CellCenter(coord, mapOrigin, cellPx);
        Color accent = _owner.TrackedQuestClaimable ? QuestClaimableColor : QuestActiveColor;
        float outerRadius = _isOverviewMode ? 9.5f : 5.4f;
        float diamondRadius = _isOverviewMode ? 5.0f : 3.1f;

        DrawCircle(center, outerRadius + 1.5f, new Color(accent.R, accent.G, accent.B, 0.16f));
        DrawCircle(center, outerRadius, new Color(accent.R, accent.G, accent.B, 0.22f));
        DrawArc(center, outerRadius * 0.80f, 0.0f, Mathf.Tau, 24, InkOutlineColor, _isOverviewMode ? 3.2f : 2.4f, true);
        DrawArc(center, outerRadius * 0.80f, 0.0f, Mathf.Tau, 24, accent, _isOverviewMode ? 1.8f : 1.3f, true);
        DrawDiamond(center, diamondRadius + 1.2f, InkOutlineColor);
        DrawDiamond(center, diamondRadius, accent);
    }

    private void DrawPlayer(Vector2I worldSize, Vector2 mapOrigin, float cellPx)
    {
        Vector2I coord = _owner.PlayerCoord;
        if (coord.X < 0 || coord.Y < 0 || coord.X >= worldSize.X || coord.Y >= worldSize.Y)
            return;

        Vector2 center = CellCenter(coord, mapOrigin, cellPx);
        float radius = _isOverviewMode ? 5.0f : 3.3f;
        DrawCircle(center, radius + 4.0f, new Color(0.98f, 0.84f, 0.46f, 0.18f));
        DrawCircle(center, radius + 2.4f, new Color(0.98f, 0.84f, 0.46f, 0.34f));
        DrawCircle(center, radius + 1.2f, PlayerRimColor);
        DrawCircle(center, radius, PlayerFillColor);
        if (_isOverviewMode)
            DrawCircle(center, radius * 0.38f, new Color(0.86f, 0.62f, 0.24f, 1.0f));
    }

    private void DrawCameraViewportRect(Vector2I worldSize, Vector2 mapOrigin, float cellPx)
    {
        Rect2 camRect = _owner.CameraVisibleRectCells;
        if (camRect.Size.X <= 0.0f || camRect.Size.Y <= 0.0f)
            return;

        float x0 = Mathf.Clamp(camRect.Position.X, 0.0f, worldSize.X);
        float y0 = Mathf.Clamp(camRect.Position.Y, 0.0f, worldSize.Y);
        float x1 = Mathf.Clamp(camRect.End.X, 0.0f, worldSize.X);
        float y1 = Mathf.Clamp(camRect.End.Y, 0.0f, worldSize.Y);
        if (x1 <= x0 || y1 <= y0)
            return;

        var drawRect = new Rect2(
            mapOrigin.X + x0 * cellPx,
            mapOrigin.Y + y0 * cellPx,
            Mathf.Max((x1 - x0) * cellPx, 4.0f),
            Mathf.Max((y1 - y0) * cellPx, 4.0f)
        );
        float stroke = _isOverviewMode ? 1.6f : 1.2f;
        DrawRect(drawRect, CameraRectFillColor);
        DrawRect(drawRect, CameraRectShadowColor, false, stroke + 2.0f);
        DrawRect(drawRect, CameraRectStrokeColor, false, stroke);
        DrawViewportCornerTicks(drawRect);
    }

    private void DrawViewportCornerTicks(Rect2 rect)
    {
        float tick = Mathf.Min(_isOverviewMode ? 8.0f : 4.0f, Mathf.Min(rect.Size.X, rect.Size.Y) * 0.4f);
        if (tick < 2.0f)
            return;
        float width = _isOverviewMode ? 2.4f : 1.8f;
        Color color = new(1.0f, 0.92f, 0.62f, 1.0f);
        Vector2 tl = rect.Position;
        Vector2 tr = new(rect.End.X, rect.Position.Y);
        Vector2 bl = new(rect.Position.X, rect.End.Y);
        Vector2 br = rect.End;
        DrawPolyline(new[] { tl + new Vector2(0, tick), tl, tl + new Vector2(tick, 0) }, color, width);
        DrawPolyline(new[] { tr + new Vector2(-tick, 0), tr, tr + new Vector2(0, tick) }, color, width);
        DrawPolyline(new[] { bl + new Vector2(0, -tick), bl, bl + new Vector2(tick, 0) }, color, width);
        DrawPolyline(new[] { br + new Vector2(-tick, 0), br, br + new Vector2(0, -tick) }, color, width);
    }

    private bool TryGetSettlementDiscovery(
        WorldMapSettlementRecordData settlement,
        out bool anyVisible
    )
    {
        WorldMapFogSystem fogSystem = _owner.FogSystem;
        string factionId = _owner.PlayerFactionId;
        int w = Mathf.Max(settlement.FootprintSize.X, 1);
        int h = Mathf.Max(settlement.FootprintSize.Y, 1);

        bool anyDiscovered = false;
        anyVisible = false;
        for (int dy = 0; dy < h; dy++)
        {
            for (int dx = 0; dx < w; dx++)
            {
                WorldMapFogStateKind state = WorldMapFogSystem.ToFogStateKind(
                    fogSystem.GetFogState(settlement.Origin + new Vector2I(dx, dy), factionId)
                );
                if (state == WorldMapFogStateKind.Visible)
                {
                    anyDiscovered = true;
                    anyVisible = true;
                    return true;
                }
                if (state == WorldMapFogStateKind.Explored)
                    anyDiscovered = true;
            }
        }
        return anyDiscovered;
    }

    private static Color ResolveSettlementTierColor(int tier) =>
        (SettlementTierKind)tier switch
        {
            SettlementTierKind.Village => VillageTierColor,
            SettlementTierKind.Town => TownTierColor,
            SettlementTierKind.City => CityTierColor,
            SettlementTierKind.Capital => CapitalTierColor,
            SettlementTierKind.WorldStronghold => StrongholdTierColor,
            SettlementTierKind.Metropolis => MetropolisTierColor,
            _ => FallbackTierColor,
        };

    private static Vector2 CellCenter(Vector2I coord, Vector2 mapOrigin, float cellPx) =>
        mapOrigin + new Vector2((coord.X + 0.5f) * cellPx, (coord.Y + 0.5f) * cellPx);

    private void DrawDiamond(Vector2 center, float radius, Color color)
    {
        Vector2[] points =
        {
            center + new Vector2(0.0f, -radius),
            center + new Vector2(radius, 0.0f),
            center + new Vector2(0.0f, radius),
            center + new Vector2(-radius, 0.0f),
        };
        DrawColoredPolygon(points, color);
    }
}
