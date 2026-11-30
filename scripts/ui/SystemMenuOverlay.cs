using System;
using System.Collections.Generic;
using Godot;

public sealed class SystemMenuActionSpec
{
    public string ActionId { get; set; } = "";
    public string NodeName { get; set; } = "";
    public string Label { get; set; } = "";
    public string ThemeTypeVariation { get; set; } = "ChronicleQuiet";
    public bool RequiresDoubleConfirm { get; set; }
    public string ConfirmLabel { get; set; } = "";
    public string ConfirmHint { get; set; } = "";
    public bool CloseOnTrigger { get; set; } = true;
    public Action OnTriggered { get; set; }
}

public sealed class SystemMenuConfig
{
    public string OverlayName { get; set; } = "SystemMenuOverlay";
    public string NodeNamePrefix { get; set; } = "SystemMenu";
    public int CanvasLayerIndex { get; set; } = 25;
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string DefaultHint { get; set; } = "";
    public IReadOnlyList<SystemMenuActionSpec> Actions { get; set; } =
        Array.Empty<SystemMenuActionSpec>();
}

public sealed partial class SystemMenuOverlay : Control
{
    private const string ChronicleThemePath = "res://scenes/ui/styles/chronicle_theme.tres";
    private const string ChroniclePanelStylePath = "res://scenes/ui/styles/chronicle_panel.tres";
    private const string DefaultButtonVariation = "ChronicleQuiet";
    private const string ConfirmButtonVariation = "ChroniclePrimary";

    private static readonly Color ShadeColor = new(0.014f, 0.018f, 0.026f, 0.64f);
    private static readonly Color TitleTextColor = new(0.96f, 0.91f, 0.80f, 1.0f);
    private static readonly Color SubtitleTextColor = new(0.76f, 0.67f, 0.49f, 0.94f);
    private static readonly Color HintTextColor = new(0.72f, 0.68f, 0.59f, 0.94f);
    private static readonly Color TextShadowColor = new(0.0f, 0.0f, 0.0f, 0.78f);
    private static readonly Color PrimaryButtonTextColor = new(0.98f, 0.89f, 0.64f, 1.0f);
    private static readonly Color PrimaryButtonHoverTextColor = new(1.0f, 0.95f, 0.78f, 1.0f);
    private static readonly Color QuietButtonTextColor = new(0.92f, 0.88f, 0.80f, 1.0f);
    private static readonly Color QuietButtonHoverTextColor = new(1.0f, 0.92f, 0.72f, 1.0f);

    private sealed class BoundActionEntry
    {
        public SystemMenuActionSpec Spec { get; init; }
        public Button Button { get; init; }
        public Action PressedHandler { get; init; }
    }

    private readonly List<BoundActionEntry> _actionEntries = new();
    private CanvasLayer _canvas;
    private ColorRect _shade;
    private Label _hintLabel;
    private StyleBoxFlat _separatorStyle;
    private StyleBoxFlat _primaryNormalStyle;
    private StyleBoxFlat _primaryHoverStyle;
    private StyleBoxFlat _primaryPressedStyle;
    private StyleBoxFlat _quietNormalStyle;
    private StyleBoxFlat _quietHoverStyle;
    private StyleBoxFlat _quietPressedStyle;
    private StyleBoxFlat _confirmNormalStyle;
    private StyleBoxFlat _confirmHoverStyle;
    private StyleBoxFlat _confirmPressedStyle;
    private string _defaultHint = "";
    private int _pendingConfirmIndex = -1;
    private bool _visibilitySignalConnected;

    public bool IsOpen => GodotObject.IsInstanceValid(this) && Visible;

    public event Action MenuOpened;
    public event Action MenuClosed;

    public SystemMenuOverlay()
    {
        Name = "SystemMenuOverlay";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 1040;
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
        DisconnectBuiltContentSignals();
        _actionEntries.Clear();
        _canvas = null;
        _shade = null;
        _hintLabel = null;
        ClearCachedStyles();
        _pendingConfirmIndex = -1;
        base._ExitTree();
    }

    public void Configure(SystemMenuConfig config)
    {
        config ??= new SystemMenuConfig();
        ClearBuiltContent();

        string overlayName = string.IsNullOrWhiteSpace(config.OverlayName)
            ? "SystemMenuOverlay"
            : config.OverlayName.Trim();
        string prefix = string.IsNullOrWhiteSpace(config.NodeNamePrefix)
            ? "SystemMenu"
            : config.NodeNamePrefix.Trim();

        Theme chronicleTheme = GD.Load<Theme>(ChronicleThemePath);
        Name = overlayName;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 1040;
        Theme = chronicleTheme;
        SetControlFullRect(this);

        _defaultHint = config.DefaultHint ?? "";
        _pendingConfirmIndex = -1;

        _canvas = new CanvasLayer
        {
            Name = $"{prefix}Canvas",
            Layer = config.CanvasLayerIndex,
            Visible = false,
        };
        AddChild(_canvas);

        _shade = new ColorRect
        {
            Name = $"{prefix}Shade",
            Color = ShadeColor,
            MouseFilter = MouseFilterEnum.Stop,
        };
        SetControlFullRect(_shade);
        _shade.GuiInput += OnShadeGuiInput;
        _canvas.AddChild(_shade);

        var center = new CenterContainer
        {
            Name = $"{prefix}Center",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        SetControlFullRect(center);
        _canvas.AddChild(center);

        var panel = new PanelContainer
        {
            Name = $"{prefix}Panel",
            CustomMinimumSize = new Vector2(436.0f, 0.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
            Theme = chronicleTheme,
        };
        StyleBox panelStyle = BuildModalPanelStyle();
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        center.AddChild(panel);
        ChronicleWindowDecoration.Attach(panel, null);

        var margin = new MarginContainer
        {
            Name = $"{prefix}Margin",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        margin.AddThemeConstantOverride("margin_left", 30);
        margin.AddThemeConstantOverride("margin_right", 30);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 24);
        panel.AddChild(margin);

        var content = new VBoxContainer { Name = $"{prefix}Content" };
        content.AddThemeConstantOverride("separation", 10);
        margin.AddChild(content);

        var titleLabel = new Label
        {
            Name = $"{prefix}TitleLabel",
            Text = config.Title ?? "",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "ChronicleTitle",
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 26);
        titleLabel.AddThemeColorOverride("font_color", TitleTextColor);
        titleLabel.AddThemeColorOverride("font_shadow_color", TextShadowColor);
        titleLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        titleLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        content.AddChild(titleLabel);

        var subtitleLabel = new Label
        {
            Name = $"{prefix}SubtitleLabel",
            Text = config.Subtitle ?? "",
            HorizontalAlignment = HorizontalAlignment.Center,
            Visible = !string.IsNullOrWhiteSpace(config.Subtitle),
        };
        StyleSecondaryLabel(subtitleLabel, 13, SubtitleTextColor);
        content.AddChild(subtitleLabel);

        EnsureMenuStyles();
        var separator = new HSeparator { Name = $"{prefix}Separator" };
        separator.AddThemeStyleboxOverride("separator", _separatorStyle);
        content.AddChild(separator);

        IReadOnlyList<SystemMenuActionSpec> actions =
            config.Actions ?? Array.Empty<SystemMenuActionSpec>();
        for (int index = 0; index < actions.Count; index++)
        {
            SystemMenuActionSpec spec = actions[index];
            if (spec == null)
                continue;

            int entryIndex = _actionEntries.Count;
            string nodeName = !string.IsNullOrWhiteSpace(spec.NodeName)
                ? spec.NodeName.Trim()
                : !string.IsNullOrWhiteSpace(spec.ActionId)
                    ? $"{prefix}{spec.ActionId.Trim()}Button"
                    : $"{prefix}ActionButton{entryIndex}";
            string variation = string.IsNullOrWhiteSpace(spec.ThemeTypeVariation)
                ? DefaultButtonVariation
                : spec.ThemeTypeVariation.Trim();

            Button button = CreateModalButton(nodeName, spec.Label ?? "", variation);
            ApplyButtonVisualState(button, variation, isConfirming: false);
            Action handler = () => OnActionButtonPressed(entryIndex);
            button.Pressed += handler;
            content.AddChild(button);

            _actionEntries.Add(
                new BoundActionEntry
                {
                    Spec = spec,
                    Button = button,
                    PressedHandler = handler,
                }
            );
        }

        _hintLabel = new Label
        {
            Name = $"{prefix}HintLabel",
            Text = _defaultHint,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(368.0f, 0.0f),
        };
        StyleSecondaryLabel(_hintLabel, 12, HintTextColor);
        content.AddChild(_hintLabel);

        SyncCanvasVisibility();
    }

    public void Open()
    {
        if (!GodotObject.IsInstanceValid(this))
            return;

        bool wasOpen = Visible;
        ResetConfirmState();
        Visible = true;
        SyncCanvasVisibility();
        if (!wasOpen)
            MenuOpened?.Invoke();
    }

    public void Close()
    {
        if (!GodotObject.IsInstanceValid(this))
            return;

        bool wasOpen = Visible;
        ResetConfirmState();
        Visible = false;
        if (_canvas != null && GodotObject.IsInstanceValid(_canvas))
            _canvas.Visible = false;
        if (wasOpen)
            MenuClosed?.Invoke();
    }

    public bool TryClose()
    {
        if (!IsOpen)
            return false;
        Close();
        return true;
    }

    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    public void ResetConfirmState()
    {
        _pendingConfirmIndex = -1;
        RefreshConfirmButtons();
    }

    public void SetHintMessage(string message)
    {
        if (_hintLabel != null && GodotObject.IsInstanceValid(_hintLabel))
            _hintLabel.Text = message ?? "";
    }

    private void OnActionButtonPressed(int entryIndex)
    {
        if (entryIndex < 0 || entryIndex >= _actionEntries.Count)
            return;

        SystemMenuActionSpec spec = _actionEntries[entryIndex].Spec;
        if (spec.RequiresDoubleConfirm && _pendingConfirmIndex != entryIndex)
        {
            _pendingConfirmIndex = entryIndex;
            RefreshConfirmButtons();
            return;
        }

        if (spec.CloseOnTrigger)
            Close();
        else
            ResetConfirmState();

        spec.OnTriggered?.Invoke();
    }

    private void RefreshConfirmButtons()
    {
        for (int index = 0; index < _actionEntries.Count; index++)
        {
            BoundActionEntry entry = _actionEntries[index];
            Button button = entry.Button;
            if (button == null || !GodotObject.IsInstanceValid(button))
                continue;

            bool isConfirming = index == _pendingConfirmIndex;
            SystemMenuActionSpec spec = entry.Spec;
            string baseVariation = string.IsNullOrWhiteSpace(spec.ThemeTypeVariation)
                ? DefaultButtonVariation
                : spec.ThemeTypeVariation.Trim();

            button.Text =
                isConfirming && !string.IsNullOrEmpty(spec.ConfirmLabel)
                    ? spec.ConfirmLabel
                    : spec.Label ?? "";
            string effectiveVariation = isConfirming ? ConfirmButtonVariation : baseVariation;
            button.ThemeTypeVariation = effectiveVariation;
            ApplyButtonVisualState(button, effectiveVariation, isConfirming);
        }

        if (_hintLabel != null && GodotObject.IsInstanceValid(_hintLabel))
        {
            if (_pendingConfirmIndex >= 0 && _pendingConfirmIndex < _actionEntries.Count)
            {
                string confirmHint = _actionEntries[_pendingConfirmIndex].Spec.ConfirmHint;
                _hintLabel.Text = !string.IsNullOrEmpty(confirmHint) ? confirmHint : _defaultHint;
            }
            else
            {
                _hintLabel.Text = _defaultHint;
            }
        }
    }

    private void OnShadeGuiInput(InputEvent @event)
    {
        if (!IsOpen)
            return;
        if (
            @event is InputEventMouseButton
            {
                Pressed: true,
                ButtonIndex: MouseButton.Left
            }
        )
        {
            _shade?.AcceptEvent();
            Close();
        }
    }

    private void OnOverlayVisibilityChanged() => SyncCanvasVisibility();

    private void SyncCanvasVisibility()
    {
        if (
            _canvas != null
            && GodotObject.IsInstanceValid(_canvas)
            && GodotObject.IsInstanceValid(this)
        )
        {
            _canvas.Visible = IsVisibleInTree();
        }
    }

    private void ClearBuiltContent()
    {
        DisconnectBuiltContentSignals();
        _actionEntries.Clear();
        if (_canvas != null && GodotObject.IsInstanceValid(_canvas))
        {
            if (_canvas.GetParent() == this)
                RemoveChild(_canvas);
            _canvas.QueueFree();
        }
        _canvas = null;
        _shade = null;
        _hintLabel = null;
        ClearCachedStyles();
        _pendingConfirmIndex = -1;
    }

    private void ClearCachedStyles()
    {
        _separatorStyle = null;
        _primaryNormalStyle = null;
        _primaryHoverStyle = null;
        _primaryPressedStyle = null;
        _quietNormalStyle = null;
        _quietHoverStyle = null;
        _quietPressedStyle = null;
        _confirmNormalStyle = null;
        _confirmHoverStyle = null;
        _confirmPressedStyle = null;
    }

    private void DisconnectBuiltContentSignals()
    {
        if (_shade != null && GodotObject.IsInstanceValid(_shade))
            _shade.GuiInput -= OnShadeGuiInput;
        foreach (BoundActionEntry entry in _actionEntries)
        {
            if (entry.Button != null && GodotObject.IsInstanceValid(entry.Button))
                entry.Button.Pressed -= entry.PressedHandler;
        }
    }

    private static StyleBox BuildModalPanelStyle()
    {
        StyleBox chroniclePanelBase = GD.Load<StyleBox>(ChroniclePanelStylePath);
        StyleBox panelStyle =
            chroniclePanelBase != null
                ? (StyleBox)chroniclePanelBase.Duplicate()
                : new StyleBoxFlat
                {
                    BgColor = BattleUiTheme.PANEL_BG_ALT(),
                    BorderColor = BattleUiTheme.PANEL_EDGE(),
                    BorderWidthLeft = BattleUiTheme.PANEL_BORDER(),
                    BorderWidthTop = BattleUiTheme.PANEL_BORDER(),
                    BorderWidthRight = BattleUiTheme.PANEL_BORDER(),
                    BorderWidthBottom = BattleUiTheme.PANEL_BORDER(),
                    CornerRadiusTopLeft = BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                    CornerRadiusTopRight = BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                    CornerRadiusBottomRight = BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                    CornerRadiusBottomLeft = BattleUiTheme.PANEL_RADIUS_MEDIUM(),
                };
        if (panelStyle is StyleBoxFlat flat)
        {
            flat.BgColor = new Color(0.036f, 0.043f, 0.054f, 0.975f);
            flat.BorderColor = new Color(0.74f, 0.60f, 0.36f, 0.86f);
            flat.BorderWidthLeft = 1;
            flat.BorderWidthTop = 2;
            flat.BorderWidthRight = 1;
            flat.BorderWidthBottom = 1;
            flat.CornerRadiusTopLeft = 4;
            flat.CornerRadiusTopRight = 4;
            flat.CornerRadiusBottomRight = 4;
            flat.CornerRadiusBottomLeft = 4;
            flat.ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.62f);
            flat.ShadowSize = 26;
            flat.ShadowOffset = new Vector2(0.0f, 10.0f);
        }
        panelStyle.ContentMarginLeft = 0;
        panelStyle.ContentMarginRight = 0;
        panelStyle.ContentMarginTop = 0;
        panelStyle.ContentMarginBottom = 0;
        return panelStyle;
    }

    private void EnsureMenuStyles()
    {
        if (_separatorStyle != null)
            return;

        _separatorStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.74f, 0.60f, 0.36f, 0.40f),
            ContentMarginTop = 1.0f,
            ContentMarginBottom = 0.0f,
        };

        _primaryNormalStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.25f, 0.175f, 0.082f, 0.94f),
            borderColor: new Color(0.84f, 0.69f, 0.42f, 0.96f),
            borderTop: 1,
            borderBottom: 2,
            shadowAlpha: 0.32f,
            shadowSize: 4
        );
        _primaryHoverStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.35f, 0.255f, 0.12f, 0.97f),
            borderColor: new Color(0.95f, 0.81f, 0.54f, 1.0f),
            borderTop: 1,
            borderBottom: 2,
            shadowAlpha: 0.40f,
            shadowSize: 6
        );
        _primaryPressedStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.20f, 0.14f, 0.06f, 0.96f),
            borderColor: new Color(0.88f, 0.74f, 0.46f, 1.0f),
            borderTop: 2,
            borderBottom: 1,
            shadowAlpha: 0.0f,
            shadowSize: 0
        );

        _quietNormalStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.082f, 0.089f, 0.104f, 0.88f),
            borderColor: new Color(0.58f, 0.47f, 0.30f, 0.58f),
            borderTop: 1,
            borderBottom: 1,
            shadowAlpha: 0.24f,
            shadowSize: 3
        );
        _quietHoverStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.24f, 0.18f, 0.09f, 0.92f),
            borderColor: new Color(0.86f, 0.71f, 0.43f, 0.96f),
            borderTop: 1,
            borderBottom: 1,
            shadowAlpha: 0.32f,
            shadowSize: 4
        );
        _quietPressedStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.18f, 0.13f, 0.06f, 0.96f),
            borderColor: new Color(0.84f, 0.70f, 0.44f, 1.0f),
            borderTop: 2,
            borderBottom: 1,
            shadowAlpha: 0.0f,
            shadowSize: 0
        );

        _confirmNormalStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.32f, 0.16f, 0.07f, 0.95f),
            borderColor: new Color(0.95f, 0.68f, 0.34f, 1.0f),
            borderTop: 1,
            borderBottom: 2,
            shadowAlpha: 0.36f,
            shadowSize: 5
        );
        _confirmHoverStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.42f, 0.21f, 0.09f, 0.98f),
            borderColor: new Color(1.0f, 0.78f, 0.44f, 1.0f),
            borderTop: 1,
            borderBottom: 2,
            shadowAlpha: 0.44f,
            shadowSize: 6
        );
        _confirmPressedStyle = BuildMenuButtonStyle(
            bgColor: new Color(0.26f, 0.12f, 0.05f, 0.98f),
            borderColor: new Color(0.92f, 0.64f, 0.30f, 1.0f),
            borderTop: 2,
            borderBottom: 1,
            shadowAlpha: 0.0f,
            shadowSize: 0
        );
    }

    private static StyleBoxFlat BuildMenuButtonStyle(
        Color bgColor,
        Color borderColor,
        int borderTop,
        int borderBottom,
        float shadowAlpha,
        int shadowSize
    )
    {
        var style = new StyleBoxFlat
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = borderTop,
            BorderWidthBottom = borderBottom,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
            ContentMarginLeft = 16.0f,
            ContentMarginRight = 16.0f,
            ContentMarginTop = 8.0f,
            ContentMarginBottom = 8.0f,
            AntiAliasing = true,
        };
        if (shadowSize > 0 && shadowAlpha > 0.0f)
        {
            style.ShadowColor = new Color(0.0f, 0.0f, 0.0f, shadowAlpha);
            style.ShadowSize = shadowSize;
            style.ShadowOffset = new Vector2(0.0f, 2.0f);
        }
        return style;
    }

    private void ApplyButtonVisualState(Button button, string effectiveVariation, bool isConfirming)
    {
        if (button == null || !GodotObject.IsInstanceValid(button))
            return;
        EnsureMenuStyles();
        if (isConfirming)
        {
            button.AddThemeStyleboxOverride("normal", _confirmNormalStyle);
            button.AddThemeStyleboxOverride("hover", _confirmHoverStyle);
            button.AddThemeStyleboxOverride("pressed", _confirmPressedStyle);
            button.AddThemeStyleboxOverride("hover_pressed", _confirmPressedStyle);
            button.AddThemeStyleboxOverride("focus", _confirmHoverStyle);
            button.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_ACCENT());
            button.AddThemeColorOverride("font_hover_color", PrimaryButtonHoverTextColor);
            button.AddThemeColorOverride("font_pressed_color", PrimaryButtonTextColor);
        }
        else if (string.Equals(effectiveVariation, ConfirmButtonVariation, StringComparison.Ordinal))
        {
            button.AddThemeStyleboxOverride("normal", _primaryNormalStyle);
            button.AddThemeStyleboxOverride("hover", _primaryHoverStyle);
            button.AddThemeStyleboxOverride("pressed", _primaryPressedStyle);
            button.AddThemeStyleboxOverride("hover_pressed", _primaryPressedStyle);
            button.AddThemeStyleboxOverride("focus", _primaryHoverStyle);
            button.AddThemeColorOverride("font_color", PrimaryButtonTextColor);
            button.AddThemeColorOverride("font_hover_color", PrimaryButtonHoverTextColor);
            button.AddThemeColorOverride("font_pressed_color", PrimaryButtonTextColor);
        }
        else
        {
            button.AddThemeStyleboxOverride("normal", _quietNormalStyle);
            button.AddThemeStyleboxOverride("hover", _quietHoverStyle);
            button.AddThemeStyleboxOverride("pressed", _quietPressedStyle);
            button.AddThemeStyleboxOverride("hover_pressed", _quietPressedStyle);
            button.AddThemeStyleboxOverride("focus", _quietHoverStyle);
            button.AddThemeColorOverride("font_color", QuietButtonTextColor);
            button.AddThemeColorOverride("font_hover_color", QuietButtonHoverTextColor);
            button.AddThemeColorOverride("font_pressed_color", PrimaryButtonTextColor);
        }
    }

    private static Button CreateModalButton(string name, string text, string themeTypeVariation) =>
        new()
        {
            Name = name,
            Text = text,
            CustomMinimumSize = new Vector2(0.0f, 40.0f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            ThemeTypeVariation = themeTypeVariation,
        };

    private static void StyleSecondaryLabel(Label label, int fontSize, Color? color = null)
    {
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color ?? BattleUiTheme.TEXT_SECONDARY());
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
