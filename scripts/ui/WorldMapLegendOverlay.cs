using System;
using Godot;

public partial class WorldMapLegendOverlay : Control
{
    private const int CanvasLayerIndex = 24;

    private static readonly Color ShadeColor = new(0.010f, 0.012f, 0.018f, 0.72f);
    private static readonly Color WarmIvoryTextColor = WorldMapChronicleSkin.WarmIvoryTextColor;
    private static readonly Color MutedParchmentTextColor = WorldMapChronicleSkin.MutedParchmentTextColor;
    private static readonly Color GoldAccentColor = WorldMapChronicleSkin.GoldAccentColor;

    internal event Action Closed;

    internal bool IsOpen { get; private set; }

    private bool _isBuilt;
    private bool _visibilitySignalConnected;
    private CanvasLayer _canvas;
    private ColorRect _shade;
    private Button _closeButton;

    private StyleBoxFlat _panelStyle;
    private StyleBoxFlat _verticalSeparatorStyle;
    private StyleBoxFlat _keycapStyle;
    private StyleBoxFlat _swatchSlotStyle;
    private StyleBoxFlat _buttonNormalStyle;
    private StyleBoxFlat _buttonHoverStyle;
    private StyleBoxFlat _buttonPressedStyle;

    public WorldMapLegendOverlay()
    {
        Name = "WorldMapLegendOverlay";
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        SetControlFullRect(this);
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!_visibilitySignalConnected)
        {
            VisibilityChanged += OnOverlayVisibilityChanged;
            _visibilitySignalConnected = true;
        }
        SyncCanvasVisibility();
    }

    public override void _Ready()
    {
        base._Ready();
        SyncCanvasVisibility();
    }

    public override void _ExitTree()
    {
        if (_visibilitySignalConnected)
        {
            VisibilityChanged -= OnOverlayVisibilityChanged;
            _visibilitySignalConnected = false;
        }
        DisconnectSignals();
        Closed = null;
        _canvas = null;
        _shade = null;
        _closeButton = null;
        ClearCachedStyles();
        _isBuilt = false;
        IsOpen = false;
        base._ExitTree();
    }

    internal void Open()
    {
        if (!GodotObject.IsInstanceValid(this))
            return;
        EnsureBuilt();
        IsOpen = true;
        Visible = true;
        SyncCanvasVisibility();
    }

    internal void Close()
    {
        if (!GodotObject.IsInstanceValid(this))
            return;
        bool wasOpen = IsOpen;
        IsOpen = false;
        Visible = false;
        if (_canvas != null && GodotObject.IsInstanceValid(_canvas))
            _canvas.Visible = false;
        if (wasOpen)
            Closed?.Invoke();
    }

    internal void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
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

        _canvas = new CanvasLayer
        {
            Name = "WorldMapLegendCanvas",
            Layer = CanvasLayerIndex,
            Visible = false,
        };
        AddChild(_canvas);

        _shade = new ColorRect
        {
            Name = "LegendShade",
            Color = ShadeColor,
            MouseFilter = MouseFilterEnum.Stop,
        };
        SetControlFullRect(_shade);
        _shade.GuiInput += OnShadeGuiInput;
        _canvas.AddChild(_shade);

        var center = new CenterContainer
        {
            Name = "LegendCenter",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        SetControlFullRect(center);
        _canvas.AddChild(center);

        var panel = new PanelContainer
        {
            Name = "LegendPanel",
            CustomMinimumSize = new Vector2(600.0f, 0.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
            Theme = chronicleTheme,
        };
        panel.AddThemeStyleboxOverride("panel", _panelStyle);
        center.AddChild(panel);

        WorldMapChronicleFrame frame = WorldMapChronicleFrame.Attach(panel, cornerSize: 68.0f, headerGlowHeight: 66.0f);
        frame.InsetRuleMargin = 5.0f;

        var margin = new MarginContainer
        {
            Name = "LegendMargin",
            MouseFilter = MouseFilterEnum.Pass,
        };
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        panel.AddChild(margin);

        var rootVBox = new VBoxContainer
        {
            Name = "LegendBody",
            MouseFilter = MouseFilterEnum.Pass,
        };
        rootVBox.AddThemeConstantOverride("separation", 10);
        margin.AddChild(rootVBox);

        BuildHeader(rootVBox, WorldMapChronicleSkin.TryGetHeadingFont(chronicleTheme));

        rootVBox.AddChild(new WorldMapChronicleDivider { Name = "HeaderSeparator" });

        var columns = new HBoxContainer
        {
            Name = "LegendColumns",
            MouseFilter = MouseFilterEnum.Pass,
        };
        columns.AddThemeConstantOverride("separation", 20);
        rootVBox.AddChild(columns);

        BuildMapSymbolsColumn(columns);

        var vSep = new VSeparator { Name = "ColumnDivider", MouseFilter = MouseFilterEnum.Ignore };
        vSep.AddThemeStyleboxOverride("separator", _verticalSeparatorStyle);
        columns.AddChild(vSep);

        BuildControlsColumn(columns);

        rootVBox.AddChild(new WorldMapChronicleDivider { Name = "FooterSeparator", LineAlpha = 0.42f });

        var footerHint = new Label
        {
            Name = "LegendFooterHint",
            Text = "点击外部遮罩或按 H / Esc 关闭图例",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        footerHint.AddThemeFontSizeOverride("font_size", 11);
        footerHint.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        rootVBox.AddChild(footerHint);
    }

    private void BuildHeader(VBoxContainer parent, Font headingFont)
    {
        var headerRow = new HBoxContainer
        {
            Name = "HeaderRow",
            MouseFilter = MouseFilterEnum.Pass,
        };
        headerRow.AddThemeConstantOverride("separation", 12);
        parent.AddChild(headerRow);

        var titleColumn = new VBoxContainer
        {
            Name = "LegendTitleColumn",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleColumn.AddThemeConstantOverride("separation", 0);
        headerRow.AddChild(titleColumn);

        var titleLabel = new Label
        {
            Name = "LegendTitleLabel",
            Text = "编年史图例与操作指引",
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
            Name = "LegendSubtitleLabel",
            Text = "大地图标识速查 · 探索操作与快捷键",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        subtitleLabel.AddThemeFontSizeOverride("font_size", 11);
        subtitleLabel.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        titleColumn.AddChild(subtitleLabel);

        _closeButton = new Button
        {
            Name = "LegendCloseButton",
            Text = "关闭 · H / Esc",
            CustomMinimumSize = new Vector2(108.0f, 30.0f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        _closeButton.AddThemeFontSizeOverride("font_size", 12);
        WorldMapChronicleSkin.ApplyButtonStyles(_closeButton, _buttonNormalStyle, _buttonHoverStyle, _buttonPressedStyle);
        _closeButton.Pressed += OnCloseButtonPressed;
        headerRow.AddChild(_closeButton);
    }

    private void BuildMapSymbolsColumn(HBoxContainer columns)
    {
        var col = new VBoxContainer
        {
            Name = "MapSymbolsColumn",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(264.0f, 0.0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        col.AddThemeConstantOverride("separation", 6);
        columns.AddChild(col);

        col.AddChild(CreateSectionHeader("地图标识"));

        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.Player, "主角位置", "当前队伍所在格");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.SettlementTiers, "六档据点", "村 / 镇 / 城 / 主城 / 据点 / 都会");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.QuestBadges, "任务角标", "! 可接委托 · ? 待交回执");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.Resources, "采集资源点", "农田 / 药园 / 矿场");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.HostileEncounter, "敌对遭遇", "可见区域内的活跃敌人");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.QuestEncounter, "任务目标遭遇", "当前委托指定的讨伐目标");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.SuppressedEncounter, "已压制遭遇", "压制期内暂不主动截击");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.WorldNpc, "野外人物 NPC", "右键查看人物信息或交互");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.SubmapEntry, "子地图裂隙入口", "已发现的特殊秘境与入口");
        AddLegendSwatchRow(col, WorldMapLegendSwatchKind.FogStates, "迷雾状态", "可见 / 已探索 / 未探索");
    }

    private void BuildControlsColumn(HBoxContainer columns)
    {
        var col = new VBoxContainer
        {
            Name = "ControlsColumn",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(248.0f, 0.0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        col.AddThemeConstantOverride("separation", 5);
        columns.AddChild(col);

        col.AddChild(CreateSectionHeader("探索操作与快捷键"));

        AddHotkeyRow(col, "WASD / 方向键", "连续移动");
        AddHotkeyRow(col, "左键点击", "交互 / 自动寻路");
        AddHotkeyRow(col, "滚轮", "四档缩放");
        AddHotkeyRow(col, "左键 / 中键拖拽", "自由平移镜头");
        AddHotkeyRow(col, "Space / Home", "一键回中主角");
        AddHotkeyRow(col, "Enter", "执行上下文主操作");
        AddHotkeyRow(col, "P", "队伍管理");
        AddHotkeyRow(col, "I", "队伍仓库");
        AddHotkeyRow(col, "J", "任务日志");
        AddHotkeyRow(col, "G", "职业晋升");
        AddHotkeyRow(col, "M", "全图编年史总览");
        AddHotkeyRow(col, "H", "图例与操作指引");
        AddHotkeyRow(col, "L", "运行日志面板");
        AddHotkeyRow(col, "Esc", "关闭浮层 / 系统菜单");
    }

    private static Control CreateSectionHeader(string text)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);

        var label = new Label
        {
            Text = $"❖ {text}",
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 13);
        label.AddThemeColorOverride("font_color", GoldAccentColor);
        WorldMapChronicleSkin.ApplyTextShadow(label);
        row.AddChild(label);

        row.AddChild(
            new WorldMapChronicleDivider
            {
                ShowCenterLozenge = false,
                FadeLeft = false,
                FadeRight = true,
                LineAlpha = 0.5f,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            }
        );
        return row;
    }

    private void AddLegendSwatchRow(
        VBoxContainer parent,
        WorldMapLegendSwatchKind kind,
        string title,
        string subtitle
    )
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);

        var medallion = new PanelContainer
        {
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        medallion.AddThemeStyleboxOverride("panel", _swatchSlotStyle);
        row.AddChild(medallion);

        var swatch = new WorldMapLegendSwatch
        {
            Kind = kind,
            CustomMinimumSize = new Vector2(36.0f, 22.0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        medallion.AddChild(swatch);

        var textCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        textCol.AddThemeConstantOverride("separation", 0);
        row.AddChild(textCol);

        var titleLabel = new Label
        {
            Text = title,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 12);
        titleLabel.AddThemeColorOverride("font_color", WarmIvoryTextColor);
        textCol.AddChild(titleLabel);

        var subLabel = new Label
        {
            Text = subtitle,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        subLabel.AddThemeFontSizeOverride("font_size", 11);
        subLabel.AddThemeColorOverride("font_color", MutedParchmentTextColor);
        textCol.AddChild(subLabel);
    }

    private void AddHotkeyRow(VBoxContainer parent, string keyText, string descText)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);

        var keyPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(110.0f, 22.0f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        keyPanel.AddThemeStyleboxOverride("panel", _keycapStyle);
        row.AddChild(keyPanel);

        var keyLabel = new Label
        {
            Text = keyText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        keyLabel.AddThemeFontSizeOverride("font_size", 11);
        keyLabel.AddThemeColorOverride("font_color", GoldAccentColor);
        WorldMapChronicleSkin.ApplyTextShadow(keyLabel, 0.9f);
        keyPanel.AddChild(keyLabel);

        var descLabel = new Label
        {
            Text = descText,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        descLabel.AddThemeFontSizeOverride("font_size", 12);
        descLabel.AddThemeColorOverride("font_color", WarmIvoryTextColor);
        row.AddChild(descLabel);
    }

    private void OnCloseButtonPressed() => Close();

    private void OnShadeGuiInput(InputEvent @event)
    {
        if (!IsOpen)
            return;
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            _shade?.AcceptEvent();
            Close();
        }
    }

    private void OnOverlayVisibilityChanged()
    {
        if (IsInsideTree() && !IsVisibleInTree() && IsOpen)
        {
            IsOpen = false;
            if (_canvas != null && GodotObject.IsInstanceValid(_canvas))
                _canvas.Visible = false;
            return;
        }
        SyncCanvasVisibility();
    }

    private void SyncCanvasVisibility()
    {
        if (_canvas != null && GodotObject.IsInstanceValid(_canvas) && GodotObject.IsInstanceValid(this))
            _canvas.Visible = IsOpen && IsVisibleInTree();
    }

    private void DisconnectSignals()
    {
        if (_shade != null && GodotObject.IsInstanceValid(_shade))
            _shade.GuiInput -= OnShadeGuiInput;
        if (_closeButton != null && GodotObject.IsInstanceValid(_closeButton))
            _closeButton.Pressed -= OnCloseButtonPressed;
    }

    private void EnsureStyles()
    {
        if (_panelStyle != null)
            return;

        _panelStyle = WorldMapChronicleSkin.BuildPanelStyle(shadowSize: 32.0f, shadowOffsetY: 10.0f, shadowAlpha: 0.70f);
        _panelStyle.BgColor = new Color(0.026f, 0.029f, 0.036f, 0.985f);

        _verticalSeparatorStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.76f, 0.62f, 0.36f, 0.26f),
            ContentMarginLeft = 1.0f,
            ContentMarginRight = 0.0f,
        };

        _keycapStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.085f, 0.074f, 0.060f, 0.96f),
            BorderColor = new Color(0.72f, 0.58f, 0.34f, 0.70f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
            ContentMarginLeft = 6.0f,
            ContentMarginRight = 6.0f,
            ContentMarginTop = 1.0f,
            ContentMarginBottom = 1.0f,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.45f),
            ShadowSize = 2,
            ShadowOffset = new Vector2(0.0f, 1.0f),
            AntiAliasing = true,
        };

        _swatchSlotStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.016f, 0.017f, 0.021f, 0.92f),
            BorderColor = new Color(0.76f, 0.62f, 0.36f, 0.36f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomRight = 12,
            CornerRadiusBottomLeft = 12,
            ContentMarginLeft = 3.0f,
            ContentMarginRight = 3.0f,
            ContentMarginTop = 2.0f,
            ContentMarginBottom = 2.0f,
            AntiAliasing = true,
        };

        _buttonNormalStyle = WorldMapChronicleSkin.BuildButtonNormalStyle(10.0f, 3.0f);
        _buttonHoverStyle = WorldMapChronicleSkin.BuildButtonHoverStyle(10.0f, 3.0f);
        _buttonPressedStyle = WorldMapChronicleSkin.BuildButtonPressedStyle(10.0f, 3.0f);
    }

    private void ClearCachedStyles()
    {
        _panelStyle = null;
        _verticalSeparatorStyle = null;
        _keycapStyle = null;
        _swatchSlotStyle = null;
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

internal enum WorldMapLegendSwatchKind
{
    Player = 0,
    SettlementTiers = 1,
    QuestBadges = 2,
    Resources = 3,
    HostileEncounter = 4,
    QuestEncounter = 5,
    SuppressedEncounter = 6,
    WorldNpc = 7,
    SubmapEntry = 8,
    FogStates = 9,
    TrackedQuest = 10,
    CameraView = 11,
}

public partial class WorldMapLegendSwatch : Control
{
    private static readonly Color[] SettlementTierColors =
    {
        new(0.54f, 0.64f, 0.42f, 1.0f), // Village
        new(0.46f, 0.60f, 0.72f, 1.0f), // Town
        new(0.76f, 0.60f, 0.36f, 1.0f), // City
        new(0.66f, 0.46f, 0.68f, 1.0f), // Capital
        new(0.80f, 0.38f, 0.26f, 1.0f), // WorldStronghold
        new(0.90f, 0.75f, 0.38f, 1.0f), // Metropolis
    };

    private static readonly Color[] ResourceColors =
    {
        new(0.76f, 0.64f, 0.32f, 0.95f), // Farm
        new(0.32f, 0.68f, 0.48f, 0.95f), // Herb Garden
        new(0.56f, 0.62f, 0.70f, 0.95f), // Mine
    };

    private static readonly Color[] FogColors =
    {
        new(0.32f, 0.34f, 0.36f, 0.96f), // Visible
        new(0.18f, 0.19f, 0.20f, 0.90f), // Explored
        new(0.012f, 0.010f, 0.010f, 1.0f), // Unexplored
    };

    internal WorldMapLegendSwatchKind Kind { get; set; }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        switch (Kind)
        {
            case WorldMapLegendSwatchKind.Player:
                DrawCircle(center, 8.0f, new Color(0.96f, 0.82f, 0.44f, 0.26f));
                DrawCircle(center, 6.0f, new Color(0.05f, 0.06f, 0.08f, 1.0f));
                DrawCircle(center, 4.6f, new Color(0.98f, 0.96f, 0.88f, 1.0f));
                DrawArc(center, 6.2f, 0.0f, Mathf.Tau, 20, new Color(0.96f, 0.82f, 0.44f, 0.95f), 1.3f, true);
                break;

            case WorldMapLegendSwatchKind.SettlementTiers:
                for (int i = 0; i < SettlementTierColors.Length; i++)
                {
                    int col = i % 3;
                    int row = i / 3;
                    Vector2 crestCenter = new(8.0f + col * 10.0f, 6.0f + row * 10.0f);
                    Color tier = SettlementTierColors[i];
                    DrawShield(crestCenter, 3.8f, 4.3f, new Color(0.055f, 0.050f, 0.044f, 0.96f));
                    DrawShield(crestCenter, 2.9f, 3.3f, tier);
                    DrawShieldOutline(crestCenter, 3.8f, 4.3f, new Color(0.92f, 0.78f, 0.44f, 0.90f), 1.0f);
                }
                break;

            case WorldMapLegendSwatchKind.QuestBadges:
                DrawQuestBadgeCircle(new Vector2(center.X - 8.5f, center.Y), new Color(0.88f, 0.58f, 0.20f, 0.98f), "!");
                DrawQuestBadgeCircle(new Vector2(center.X + 8.5f, center.Y), new Color(0.96f, 0.80f, 0.28f, 0.98f), "?");
                break;

            case WorldMapLegendSwatchKind.Resources:
                for (int i = 0; i < ResourceColors.Length; i++)
                {
                    Vector2 stampCenter = new(7.5f + i * 10.5f, center.Y - 1.5f);
                    Color color = ResourceColors[i];
                    DrawOctagon(stampCenter, 4.4f, new Color(0.055f, 0.052f, 0.048f, 0.95f));
                    DrawOctagon(stampCenter, 3.2f, color);
                    DrawOctagonOutline(stampCenter, 4.4f, new Color(0.06f, 0.05f, 0.04f, 0.96f), 1.0f);
                    // Miniature charge pip accents underneath
                    DrawDiamond(new Vector2(stampCenter.X - 2.0f, center.Y + 6.0f), 1.4f, color);
                    DrawDiamond(new Vector2(stampCenter.X + 2.0f, center.Y + 6.0f), 1.4f, color);
                }
                break;

            case WorldMapLegendSwatchKind.HostileEncounter:
                DrawCircle(center, 8.5f, new Color(0.88f, 0.20f, 0.18f, 0.20f));
                DrawOctagon(center, 7.0f, new Color(0.068f, 0.048f, 0.046f, 0.96f));
                DrawOctagon(center, 5.4f, new Color(0.10f, 0.03f, 0.03f, 0.96f));
                DrawOctagonOutline(center, 7.0f, new Color(0.56f, 0.46f, 0.32f, 0.88f), 1.1f);
                DrawArc(center, 5.8f, 0.0f, Mathf.Tau, 20, new Color(0.88f, 0.16f, 0.20f, 0.96f), 1.6f, true);
                // Etched crossed blades inside wax seal
                DrawLine(center + new Vector2(-3.0f, -3.0f), center + new Vector2(3.0f, 3.0f), new Color(0.92f, 0.87f, 0.78f, 0.96f), 1.3f, true);
                DrawLine(center + new Vector2(3.0f, -3.0f), center + new Vector2(-3.0f, 3.0f), new Color(0.92f, 0.87f, 0.78f, 0.96f), 1.3f, true);
                DrawDiamond(center, 1.5f, new Color(0.88f, 0.16f, 0.20f, 0.98f));
                break;

            case WorldMapLegendSwatchKind.QuestEncounter:
                DrawCircle(center, 9.0f, new Color(0.95f, 0.79f, 0.38f, 0.22f));
                DrawArc(center, 7.8f, 0.0f, Mathf.Tau, 24, new Color(0.95f, 0.79f, 0.38f, 0.96f), 1.6f, true);
                DrawOctagon(center, 6.0f, new Color(0.07f, 0.045f, 0.045f, 0.96f));
                DrawArc(center, 5.0f, 0.0f, Mathf.Tau, 20, new Color(0.78f, 0.24f, 0.20f, 0.96f), 1.4f, true);
                DrawStar(center, 3.8f, 1.6f, new Color(0.96f, 0.82f, 0.40f, 1.0f));
                break;

            case WorldMapLegendSwatchKind.SuppressedEncounter:
                DrawOctagon(center, 6.8f, new Color(0.14f, 0.13f, 0.12f, 0.62f));
                DrawOctagonOutline(center, 6.8f, new Color(0.54f, 0.49f, 0.42f, 0.72f), 1.2f);
                DrawDiamond(center, 2.2f, new Color(0.32f, 0.29f, 0.25f, 0.72f));
                DrawLine(center + new Vector2(-5.5f, 5.5f), center + new Vector2(5.5f, -5.5f), new Color(0.68f, 0.62f, 0.52f, 0.82f), 1.4f, true);
                break;

            case WorldMapLegendSwatchKind.WorldNpc:
                DrawCircle(center, 8.0f, new Color(0.34f, 0.64f, 0.74f, 0.18f));
                DrawCircle(center, 6.6f, new Color(0.042f, 0.056f, 0.072f, 0.96f));
                DrawArc(center, 6.6f, 0.0f, Mathf.Tau, 24, new Color(0.86f, 0.71f, 0.40f, 0.92f), 1.2f, true);
                DrawArc(center, 5.2f, 0.0f, Mathf.Tau, 20, new Color(0.34f, 0.64f, 0.74f, 0.96f), 1.4f, true);
                // Hooded traveler silhouette + lantern gem
                DrawColoredPolygon(
                    new[]
                    {
                        center + new Vector2(0.0f, -3.4f),
                        center + new Vector2(2.4f, -0.6f),
                        center + new Vector2(3.2f, 3.0f),
                        center + new Vector2(-3.2f, 3.0f),
                        center + new Vector2(-2.4f, -0.6f),
                    },
                    new Color(0.42f, 0.70f, 0.78f, 0.95f)
                );
                DrawDiamond(center + new Vector2(0.0f, 0.8f), 1.8f, new Color(0.92f, 0.89f, 0.82f, 1.0f));
                break;

            case WorldMapLegendSwatchKind.SubmapEntry:
                DrawCircle(center, 8.4f, new Color(0.88f, 0.71f, 0.34f, 0.20f));
                DrawOctagon(center, 7.0f, new Color(0.10f, 0.06f, 0.04f, 1.0f));
                DrawOctagonOutline(center, 7.0f, new Color(0.88f, 0.71f, 0.34f, 0.96f), 1.5f);
                // Gothic rift archway + amber vortex core
                DrawPolyline(
                    new[]
                    {
                        center + new Vector2(-3.0f, 3.4f),
                        center + new Vector2(-3.0f, -0.8f),
                        center + new Vector2(0.0f, -3.8f),
                        center + new Vector2(3.0f, -0.8f),
                        center + new Vector2(3.0f, 3.4f),
                    },
                    new Color(0.88f, 0.71f, 0.34f, 0.96f),
                    1.2f,
                    true
                );
                DrawDiamond(center + new Vector2(0.0f, 0.4f), 2.2f, new Color(0.98f, 0.82f, 0.40f, 0.98f));
                DrawCircle(center + new Vector2(0.0f, 0.4f), 0.9f, new Color(0.10f, 0.06f, 0.04f, 1.0f));
                break;

            case WorldMapLegendSwatchKind.FogStates:
                for (int i = 0; i < FogColors.Length; i++)
                {
                    var rect = new Rect2(3.0f + i * 11.0f, center.Y - 4.5f, 9.0f, 9.0f);
                    DrawRect(rect, FogColors[i]);
                    Color rim = i == 0
                        ? new Color(0.94f, 0.78f, 0.44f, 0.78f)
                        : new Color(0.76f, 0.62f, 0.36f, 0.42f);
                    DrawRect(rect, rim, false, 1.0f);
                }
                break;

            case WorldMapLegendSwatchKind.TrackedQuest:
                DrawCircle(center, 8.0f, new Color(0.96f, 0.76f, 0.30f, 0.22f));
                DrawArc(center, 6.4f, 0.0f, Mathf.Tau, 22, new Color(0.06f, 0.045f, 0.03f, 0.9f), 2.8f, true);
                DrawArc(center, 6.4f, 0.0f, Mathf.Tau, 22, new Color(0.96f, 0.76f, 0.30f, 0.98f), 1.4f, true);
                DrawDiamond(center, 4.2f, new Color(0.06f, 0.045f, 0.03f, 0.9f));
                DrawDiamond(center, 3.2f, new Color(0.98f, 0.84f, 0.40f, 1.0f));
                break;

            case WorldMapLegendSwatchKind.CameraView:
            {
                var rect = new Rect2(center.X - 11.0f, center.Y - 6.5f, 22.0f, 13.0f);
                DrawRect(rect, new Color(0.96f, 0.82f, 0.44f, 0.08f));
                DrawRect(rect, new Color(0.04f, 0.03f, 0.02f, 0.7f), false, 3.0f);
                DrawRect(rect, new Color(0.98f, 0.85f, 0.48f, 0.95f), false, 1.2f);
                break;
            }
        }
    }

    private void DrawQuestBadgeCircle(Vector2 center, Color fillColor, string glyph)
    {
        const float radius = 6.8f;
        DrawCircle(center, radius + 1.0f, new Color(0.16f, 0.10f, 0.03f, 1.0f));
        DrawCircle(center, radius, fillColor);
        Font font = GetThemeDefaultFont();
        if (font == null)
            return;
        const int fontSize = 11;
        Vector2 size = font.GetStringSize(glyph, HorizontalAlignment.Left, -1.0f, fontSize);
        var pos = new Vector2(
            center.X - size.X * 0.5f,
            center.Y + (font.GetAscent(fontSize) - font.GetDescent(fontSize)) * 0.5f
        );
        DrawString(font, pos, glyph, HorizontalAlignment.Left, -1.0f, fontSize, new Color(0.08f, 0.05f, 0.02f, 1.0f));
    }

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

    private void DrawOctagon(Vector2 center, float radius, Color color)
    {
        var points = new Vector2[8];
        for (int i = 0; i < 8; i++)
        {
            float angle = (Mathf.Pi * 0.125f) + i * (Mathf.Tau / 8.0f);
            points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        DrawColoredPolygon(points, color);
    }

    private void DrawOctagonOutline(Vector2 center, float radius, Color color, float width)
    {
        var points = new Vector2[9];
        for (int i = 0; i <= 8; i++)
        {
            float angle = (Mathf.Pi * 0.125f) + (i % 8) * (Mathf.Tau / 8.0f);
            points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        DrawPolyline(points, color, width, true);
    }

    private static Vector2[] BuildShieldPoints(Vector2 center, float halfW, float halfH)
    {
        return new[]
        {
            new Vector2(center.X, center.Y - halfH),
            new Vector2(center.X + halfW, center.Y - halfH * 0.80f),
            new Vector2(center.X + halfW * 0.92f, center.Y + halfH * 0.16f),
            new Vector2(center.X, center.Y + halfH),
            new Vector2(center.X - halfW * 0.92f, center.Y + halfH * 0.16f),
            new Vector2(center.X - halfW, center.Y - halfH * 0.80f),
        };
    }

    private void DrawShield(Vector2 center, float halfW, float halfH, Color color)
    {
        DrawColoredPolygon(BuildShieldPoints(center, halfW, halfH), color);
    }

    private void DrawShieldOutline(Vector2 center, float halfW, float halfH, Color color, float width)
    {
        Vector2[] pts = BuildShieldPoints(center, halfW, halfH);
        var closed = new Vector2[pts.Length + 1];
        Array.Copy(pts, closed, pts.Length);
        closed[pts.Length] = pts[0];
        DrawPolyline(closed, color, width, true);
    }

    private void DrawStar(Vector2 center, float outerRadius, float innerRadius, Color color)
    {
        const int pointsCount = 5;
        var vertices = new Vector2[pointsCount * 2];
        for (int i = 0; i < vertices.Length; i++)
        {
            float angle = -Mathf.Pi * 0.5f + i * (Mathf.Pi / pointsCount);
            float r = i % 2 == 0 ? outerRadius : innerRadius;
            vertices[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
        }
        DrawColoredPolygon(vertices, color);
    }
}
