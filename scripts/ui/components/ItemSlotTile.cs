using System;
using Godot;

public partial class ItemSlotTile : PanelContainer
{
    public const int TileSize = 76;

    private static readonly Color EmptyBackgroundColor = new(0.043f, 0.059f, 0.078f, 0.78f); // #0b0f14 @ 78%
    private static readonly Color EmptyBorderColor = new(0.341f, 0.290f, 0.212f, 0.32f); // #574a36 @ 32%
    private static readonly Color EmptyOrnamentColor = new(0.42f, 0.36f, 0.27f, 0.22f);

    private static readonly Color OccupiedBackgroundColor = new("11161d");
    private static readonly Color OccupiedHoverBackgroundColor = new("161d26");
    private static readonly Color OccupiedSelectedBackgroundColor = new("1a2029");
    private static readonly Color SelectedGoldColor = new("e2c27e");
    private static readonly Color HoverRimTint = new("f5ead0");
    private static readonly Color DangerBorderColor = new("d95b4c");

    private static readonly Color RarityCommonColor = new("857d6e");
    private static readonly Color RarityUncommonColor = new("53ad65");
    private static readonly Color RarityRareColor = new("4e95db");
    private static readonly Color RarityEpicColor = new("ae63db");
    private static readonly Color RarityLegendaryColor = new("e5a43e");
    private static readonly Color SkillBookAccentColor = new("6798cf");
    private static readonly Color StackableAccentColor = new("937e58");

    private static readonly Color QuantityInkColor = new("f4efe1");
    private static readonly Color QuantityOutlineColor = new(0.02f, 0.025f, 0.04f, 0.96f);
    private static readonly Color DefaultBottomLeftTagColor = new("e8cc86");
    private static readonly Color MonogramTextColor = new("d7ccb4");
    private static readonly Color DimmedIconModulate = new(0.72f, 0.72f, 0.72f, 0.50f);
    private static readonly Color DimmedQuantityModulate = new(1f, 1f, 1f, 0.78f);

    private static readonly Color SkillBadgeBgColor = new(0.08f, 0.14f, 0.22f, 0.90f);
    private static readonly Color SkillBadgeBorderColor = new(0.45f, 0.66f, 0.87f, 0.85f);
    private static readonly Color SkillBadgeTextColor = new("d8ecff");

    private static readonly Color PositiveBadgeBgColor = new(0.08f, 0.20f, 0.13f, 0.92f);
    private static readonly Color PositiveBadgeBorderColor = new(0.45f, 0.78f, 0.50f, 0.90f);
    private static readonly Color PositiveBadgeTextColor = new("defae6");

    private static readonly Color MutedBadgeBgColor = new(0.11f, 0.13f, 0.16f, 0.90f);
    private static readonly Color MutedBadgeBorderColor = new(0.42f, 0.45f, 0.49f, 0.78f);
    private static readonly Color MutedBadgeTextColor = new("b2b8be");

    private static readonly Color DangerBadgeBgColor = new(0.26f, 0.08f, 0.08f, 0.94f);
    private static readonly Color DangerBadgeBorderColor = new(0.86f, 0.36f, 0.30f, 0.92f);
    private static readonly Color DangerBadgeTextColor = new("ffd8d2");

    private static readonly Color GoldBadgeBgColor = new(0.24f, 0.17f, 0.06f, 0.94f);
    private static readonly Color GoldBadgeBorderColor = new(0.88f, 0.69f, 0.31f, 0.92f);
    private static readonly Color GoldBadgeTextColor = new("fce4a8");

    internal event Action<int> SlotClicked;
    internal event Action<int> SlotActivated;
    internal event Action<ItemSlotTile, int> SlotHovered;
    internal event Action<ItemSlotTile, int> SlotUnhovered;

    public int EntryIndex { get; protected set; } = -1;
    public bool IsEmpty { get; protected set; } = true;
    public bool IsSelected { get; protected set; }
    public bool IsHovered { get; protected set; }
    public TextureRect IconRect { get; protected set; }
    public Texture2D IconTexture => IconRect?.Texture;
    public Label QuantityLabel { get; protected set; }
    public ItemSlotVisualData VisualData { get; protected set; }

    private Color _accentColor = StackableAccentColor;
    private bool _isDimmed;
    private bool _isMarkedDanger;
    private bool _isMarkedPositive;
    private StyleBoxFlat _panelStyle;
    private ItemSlotOverlay _backdropOverlay;
    private ItemSlotOverlay _foregroundOverlay;
    private Label _monogramLabel;
    private PanelContainer _topLeftBadge;
    private PanelContainer _topRightBadge;
    private Label _bottomLeftTagLabel;
    private ColorRect _durabilityStrip;
    private Button _hitButton;

    public static ItemSlotTile CreateEmptyTile()
    {
        var tile = new ItemSlotTile();
        tile.InitializeEmptyTile();
        return tile;
    }

    public static ItemSlotTile CreateOccupiedTile(ItemSlotVisualData data, bool isSelected)
    {
        var tile = new ItemSlotTile();
        tile.InitializeOccupiedTile(data, isSelected);
        return tile;
    }

    public static Color GetRarityAccentColor(
        int rarity,
        bool isEquipment,
        bool isSkillBook,
        bool isWorldUnique = false
    )
    {
        if (isWorldUnique)
            return rarity > 0 ? ResolveEquipmentRarityColor(rarity) : RarityLegendaryColor;

        if (isEquipment)
            return ResolveEquipmentRarityColor(rarity);

        if (isSkillBook)
            return SkillBookAccentColor;

        return StackableAccentColor;
    }

    public static string GetRarityDisplayName(int rarity) =>
        rarity switch
        {
            0 => "普通",
            1 => "精良",
            2 => "稀有",
            3 => "史诗",
            >= 4 => "传说",
            _ => "普通",
        };

    public static string GetCategoryDisplayName(
        bool isEquipment,
        bool isSkillBook,
        StringName itemCategory
    )
    {
        if (isEquipment || itemCategory == (StringName)"equipment")
            return "装备";
        if (isSkillBook || itemCategory == (StringName)"skill_book")
            return "技能书";
        if (itemCategory == (StringName)"consumable")
            return "消耗品";
        return "物品";
    }

    public static ItemSlotBadgeData CreateSkillBookBadge() =>
        new("技", SkillBadgeBgColor, SkillBadgeBorderColor, SkillBadgeTextColor);

    public static ItemSlotBadgeData CreatePositiveBadge(string text) =>
        new(text ?? "", PositiveBadgeBgColor, PositiveBadgeBorderColor, PositiveBadgeTextColor);

    public static ItemSlotBadgeData CreateMutedBadge(string text) =>
        new(text ?? "", MutedBadgeBgColor, MutedBadgeBorderColor, MutedBadgeTextColor);

    public static ItemSlotBadgeData CreateDangerBadge(string text) =>
        new(text ?? "", DangerBadgeBgColor, DangerBadgeBorderColor, DangerBadgeTextColor);

    public static ItemSlotBadgeData CreateGoldBadge(string text) =>
        new(text ?? "", GoldBadgeBgColor, GoldBadgeBorderColor, GoldBadgeTextColor);

    public void SetSelected(bool selected)
    {
        if (IsEmpty || IsSelected == selected)
            return;
        IsSelected = selected;
        UpdateVisualState();
    }

    public void TriggerHoverForTest()
    {
        if (IsEmpty || !IsTileAlive())
            return;
        HandleMouseEntered();
    }

    public void TriggerUnhoverForTest()
    {
        if (IsEmpty || !IsTileAlive())
            return;
        HandleMouseExited();
    }

    public void TriggerClickForTest()
    {
        if (IsEmpty || !IsTileAlive())
            return;
        HandlePressed();
    }

    public void TriggerActivateForTest()
    {
        if (IsEmpty || !IsTileAlive())
            return;
        SlotActivated?.Invoke(EntryIndex);
    }

    public override void _ExitTree()
    {
        if (_hitButton != null && GodotObject.IsInstanceValid(_hitButton))
        {
            _hitButton.MouseEntered -= HandleMouseEntered;
            _hitButton.MouseExited -= HandleMouseExited;
            _hitButton.Pressed -= HandlePressed;
            _hitButton.GuiInput -= HandleHitGuiInput;
        }
        if (IsQueuedForDeletion())
        {
            SlotClicked = null;
            SlotActivated = null;
            SlotHovered = null;
            SlotUnhovered = null;
            VisualData = null;
            if (IconRect != null && GodotObject.IsInstanceValid(IconRect))
                IconRect.Texture = null;
        }
        base._ExitTree();
    }

    protected void InitializeEmptyTile()
    {
        InitializeCommonLayout();
        Name = "ItemSlotEmpty";
        EntryIndex = -1;
        IsEmpty = true;
        IsSelected = false;
        IsHovered = false;
        VisualData = null;
        _isDimmed = false;
        _isMarkedDanger = false;
        _isMarkedPositive = false;
        MouseFilter = MouseFilterEnum.Ignore;

        _panelStyle = new StyleBoxFlat
        {
            BgColor = EmptyBackgroundColor,
            BorderColor = EmptyBorderColor,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
        AddThemeStyleboxOverride("panel", _panelStyle);

        var ornament = new ItemSlotOverlay
        {
            Name = "EmptyDiamondOrnament",
            MouseFilter = MouseFilterEnum.Ignore,
            Mode = ItemSlotOverlay.OverlayMode.EmptyDiamond,
            AccentColor = EmptyOrnamentColor,
        };
        AddChild(ornament);
    }

    protected void InitializeOccupiedTile(ItemSlotVisualData data, bool isSelected)
    {
        data ??= new ItemSlotVisualData();
        InitializeCommonLayout();
        Name = $"ItemSlot_{data.EntryIndex}";
        EntryIndex = data.EntryIndex;
        VisualData = data;
        IsEmpty = false;
        IsSelected = isSelected;
        IsHovered = false;
        _isDimmed = data.IsDimmed;
        _isMarkedDanger = data.IsMarkedDanger;
        _isMarkedPositive = data.IsMarkedPositive;
        _accentColor = GetRarityAccentColor(
            data.Rarity,
            data.IsEquipment,
            data.IsSkillBook,
            data.IsWorldUnique
        );
        MouseFilter = MouseFilterEnum.Pass;

        _panelStyle = new StyleBoxFlat
        {
            BgColor = OccupiedBackgroundColor,
            BorderColor = _accentColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        };
        AddThemeStyleboxOverride("panel", _panelStyle);

        // Subtle top-to-bottom rarity glow backdrop behind the icon.
        _backdropOverlay = new ItemSlotOverlay
        {
            Name = "RarityBackdrop",
            MouseFilter = MouseFilterEnum.Ignore,
            Mode = ItemSlotOverlay.OverlayMode.OccupiedBackdrop,
            AccentColor = _accentColor,
        };
        AddChild(_backdropOverlay);

        // Padded 4px inset container so the icon fills a crisp 68x68 square inside 76x76.
        var iconMargin = new MarginContainer
        {
            Name = "IconPadding",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        iconMargin.AddThemeConstantOverride("margin_left", 4);
        iconMargin.AddThemeConstantOverride("margin_right", 4);
        iconMargin.AddThemeConstantOverride("margin_top", 4);
        iconMargin.AddThemeConstantOverride("margin_bottom", 4);
        AddChild(iconMargin);

        IconRect = new TextureRect
        {
            Name = "IconRect",
            Texture = data.IconTexture,
            Visible = data.IconTexture != null,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = _isDimmed ? DimmedIconModulate : Colors.White,
        };
        iconMargin.AddChild(IconRect);

        _monogramLabel = new Label
        {
            Name = "MonogramFallback",
            Text = BuildMonogram(data.DisplayName),
            Visible = data.IconTexture == null,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = _isDimmed ? DimmedIconModulate : Colors.White,
        };
        _monogramLabel.AddThemeFontSizeOverride("font_size", 20);
        _monogramLabel.AddThemeColorOverride("font_color", MonogramTextColor);
        _monogramLabel.AddThemeColorOverride("font_outline_color", QuantityOutlineColor);
        _monogramLabel.AddThemeConstantOverride("outline_size", 3);
        iconMargin.AddChild(_monogramLabel);

        // Non-interactive chrome overlay for badges, durability strip, tags, and selection brackets.
        var chromeLayer = new Control
        {
            Name = "ChromeLayer",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(chromeLayer);

        if (data.ShowDurabilityStrip)
        {
            Color stripColor = _isMarkedDanger ? DangerBorderColor : _accentColor;
            _durabilityStrip = new ColorRect
            {
                Name = "DurabilityAccentStrip",
                Color = new Color(
                    stripColor.R,
                    stripColor.G,
                    stripColor.B,
                    _isDimmed ? 0.42f : 0.85f
                ),
                MouseFilter = MouseFilterEnum.Ignore,
                LayoutMode = 1,
                AnchorLeft = 0.0f,
                AnchorRight = 1.0f,
                AnchorTop = 1.0f,
                AnchorBottom = 1.0f,
                OffsetLeft = 2.0f,
                OffsetRight = -2.0f,
                OffsetTop = -5.0f,
                OffsetBottom = -2.0f,
            };
            chromeLayer.AddChild(_durabilityStrip);
        }

        ItemSlotBadgeData? topLeftData = data.TopLeftBadge;
        if (topLeftData == null && data.IsSkillBook)
            topLeftData = CreateSkillBookBadge();
        if (topLeftData is { HasText: true } resolvedTopLeft)
        {
            _topLeftBadge = CreateBadgeNode("TopLeftBadge", resolvedTopLeft, alignRight: false);
            chromeLayer.AddChild(_topLeftBadge);
        }

        if (data.TopRightBadge is { HasText: true } resolvedTopRight)
        {
            _topRightBadge = CreateBadgeNode("TopRightBadge", resolvedTopRight, alignRight: true);
            chromeLayer.AddChild(_topRightBadge);
        }

        if (!string.IsNullOrWhiteSpace(data.BottomLeftTagText))
        {
            _bottomLeftTagLabel = new Label
            {
                Name = "BottomLeftTagLabel",
                Text = data.BottomLeftTagText,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                ClipText = true,
                MouseFilter = MouseFilterEnum.Ignore,
                LayoutMode = 1,
                AnchorLeft = 0.0f,
                AnchorTop = 0.0f,
                AnchorRight = 1.0f,
                AnchorBottom = 1.0f,
                OffsetLeft = 4.0f,
                OffsetTop = 4.0f,
                OffsetRight = -4.0f,
                OffsetBottom = -4.0f,
            };
            _bottomLeftTagLabel.AddThemeFontSizeOverride("font_size", 11);
            _bottomLeftTagLabel.AddThemeColorOverride(
                "font_color",
                data.BottomLeftTagColor ?? DefaultBottomLeftTagColor
            );
            _bottomLeftTagLabel.AddThemeColorOverride("font_outline_color", QuantityOutlineColor);
            _bottomLeftTagLabel.AddThemeConstantOverride("outline_size", 4);
            chromeLayer.AddChild(_bottomLeftTagLabel);
        }

        bool hasExplicitQuantityText = !string.IsNullOrWhiteSpace(data.QuantityText);
        string quantityText = hasExplicitQuantityText
            ? data.QuantityText
            : data.Quantity.ToString();
        bool showQuantity = data.ShowQuantity || hasExplicitQuantityText;
        QuantityLabel = new Label
        {
            Name = "QuantityLabel",
            Text = quantityText,
            Visible = showQuantity,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = _isDimmed ? DimmedQuantityModulate : Colors.White,
            LayoutMode = 1,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 4.0f,
            OffsetTop = 4.0f,
            OffsetRight = -5.0f,
            OffsetBottom = -3.0f,
        };
        QuantityLabel.AddThemeFontSizeOverride("font_size", 13);
        QuantityLabel.AddThemeColorOverride("font_color", QuantityInkColor);
        QuantityLabel.AddThemeColorOverride("font_outline_color", QuantityOutlineColor);
        QuantityLabel.AddThemeConstantOverride("outline_size", 5);
        chromeLayer.AddChild(QuantityLabel);

        _foregroundOverlay = new ItemSlotOverlay
        {
            Name = "SelectionBracketOverlay",
            MouseFilter = MouseFilterEnum.Ignore,
            Mode = ItemSlotOverlay.OverlayMode.SelectionAndHover,
            AccentColor = _accentColor,
            LayoutMode = 1,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 0.0f,
            OffsetTop = 0.0f,
            OffsetRight = 0.0f,
            OffsetBottom = 0.0f,
        };
        chromeLayer.AddChild(_foregroundOverlay);

        _hitButton = new Button
        {
            Name = "SlotHitTarget",
            Flat = true,
            FocusMode = FocusModeEnum.None,
            Text = "",
            MouseDefaultCursorShape = CursorShape.PointingHand,
            ButtonMask = MouseButtonMask.Left,
        };
        StyleBoxEmpty emptyStyle = new();
        _hitButton.AddThemeStyleboxOverride("normal", emptyStyle);
        _hitButton.AddThemeStyleboxOverride("hover", emptyStyle);
        _hitButton.AddThemeStyleboxOverride(
            "pressed",
            new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.18f) }
        );
        _hitButton.AddThemeStyleboxOverride("focus", emptyStyle);
        _hitButton.AddThemeStyleboxOverride("disabled", emptyStyle);
        _hitButton.MouseEntered += HandleMouseEntered;
        _hitButton.MouseExited += HandleMouseExited;
        _hitButton.Pressed += HandlePressed;
        _hitButton.GuiInput += HandleHitGuiInput;
        AddChild(_hitButton);

        UpdateVisualState();
    }

    protected virtual void NotifySlotHovered() => SlotHovered?.Invoke(this, EntryIndex);

    protected virtual void NotifySlotUnhovered() => SlotUnhovered?.Invoke(this, EntryIndex);

    private void InitializeCommonLayout()
    {
        CustomMinimumSize = new Vector2(TileSize, TileSize);
        Size = new Vector2(TileSize, TileSize);
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        ClipContents = true;
    }

    private void HandleMouseEntered()
    {
        if (IsEmpty || !IsTileAlive())
            return;
        IsHovered = true;
        UpdateVisualState();
        NotifySlotHovered();
    }

    private void HandleMouseExited()
    {
        if (IsEmpty || !IsTileAlive())
            return;
        IsHovered = false;
        UpdateVisualState();
        NotifySlotUnhovered();
    }

    private void HandlePressed()
    {
        if (IsEmpty || !IsTileAlive())
            return;
        SlotClicked?.Invoke(EntryIndex);
    }

    private void HandleHitGuiInput(InputEvent @event)
    {
        if (
            !IsEmpty
            && IsTileAlive()
            && @event is InputEventMouseButton
            {
                ButtonIndex: MouseButton.Left,
                Pressed: true,
                DoubleClick: true
            }
        )
        {
            SlotActivated?.Invoke(EntryIndex);
        }
    }

    private void UpdateVisualState()
    {
        if (IsEmpty || _panelStyle == null)
            return;

        Color baseBorderColor = _isMarkedDanger
            ? DangerBorderColor
            : _isDimmed
                ? _accentColor.Darkened(0.38f)
                : _accentColor;

        if (IsSelected)
        {
            _panelStyle.BgColor = OccupiedSelectedBackgroundColor;
            if (_isMarkedDanger)
            {
                _panelStyle.BorderColor = IsHovered
                    ? DangerBorderColor.Lerp(HoverRimTint, 0.30f)
                    : DangerBorderColor;
            }
            else
            {
                _panelStyle.BorderColor = IsHovered
                    ? SelectedGoldColor.Lerp(HoverRimTint, 0.35f)
                    : SelectedGoldColor;
            }
        }
        else if (IsHovered)
        {
            _panelStyle.BgColor = OccupiedHoverBackgroundColor;
            _panelStyle.BorderColor = baseBorderColor.Lerp(HoverRimTint, 0.45f);
        }
        else
        {
            _panelStyle.BgColor = OccupiedBackgroundColor;
            _panelStyle.BorderColor = baseBorderColor;
        }

        if (_backdropOverlay != null && GodotObject.IsInstanceValid(_backdropOverlay))
        {
            _backdropOverlay.IsHighlighted = IsSelected || IsHovered;
            _backdropOverlay.IsDangerState = _isMarkedDanger;
            _backdropOverlay.IsPositiveState = _isMarkedPositive && !_isMarkedDanger;
            _backdropOverlay.IsDimmedState = _isDimmed;
            _backdropOverlay.QueueRedraw();
        }
        if (_foregroundOverlay != null && GodotObject.IsInstanceValid(_foregroundOverlay))
        {
            _foregroundOverlay.IsSelectedState = IsSelected;
            _foregroundOverlay.IsHoveredState = IsHovered;
            _foregroundOverlay.IsDangerState = _isMarkedDanger;
            _foregroundOverlay.IsPositiveState = _isMarkedPositive && !_isMarkedDanger;
            _foregroundOverlay.QueueRedraw();
        }
    }

    private bool IsTileAlive() => GodotObject.IsInstanceValid(this) && !IsQueuedForDeletion();

    private static Color ResolveEquipmentRarityColor(int rarity) =>
        rarity switch
        {
            0 => RarityCommonColor,
            1 => RarityUncommonColor,
            2 => RarityRareColor,
            3 => RarityEpicColor,
            >= 4 => RarityLegendaryColor,
            _ => RarityCommonColor,
        };

    private static PanelContainer CreateBadgeNode(
        string name,
        ItemSlotBadgeData badgeData,
        bool alignRight
    )
    {
        var badge = new PanelContainer
        {
            Name = name,
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(18f, 18f),
            LayoutMode = 1,
            AnchorLeft = alignRight ? 1.0f : 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = alignRight ? 1.0f : 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = alignRight ? -22.0f : 4.0f,
            OffsetTop = 4.0f,
            OffsetRight = alignRight ? -4.0f : 22.0f,
            OffsetBottom = 22.0f,
            GrowHorizontal = alignRight ? GrowDirection.Begin : GrowDirection.End,
            GrowVertical = GrowDirection.End,
        };
        badge.AddThemeStyleboxOverride(
            "panel",
            new StyleBoxFlat
            {
                BgColor = badgeData.BackgroundColor,
                BorderColor = badgeData.BorderColor,
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 2,
                CornerRadiusTopRight = 2,
                CornerRadiusBottomRight = 2,
                CornerRadiusBottomLeft = 2,
                ContentMarginLeft = 2f,
                ContentMarginRight = 2f,
                ContentMarginTop = 0f,
                ContentMarginBottom = 0f,
            }
        );
        var glyph = new Label
        {
            Text = badgeData.Text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        glyph.AddThemeFontSizeOverride("font_size", 11);
        glyph.AddThemeColorOverride("font_color", badgeData.TextColor);
        glyph.AddThemeColorOverride("font_outline_color", QuantityOutlineColor);
        glyph.AddThemeConstantOverride("outline_size", 2);
        badge.AddChild(glyph);
        return badge;
    }

    private static string BuildMonogram(string displayName)
    {
        string trimmed = (displayName ?? "").Trim();
        if (trimmed.Length == 0)
            return "物";
        if (trimmed.Length == 1)
            return trimmed.ToUpperInvariant();
        return trimmed.Substring(0, 2).ToUpperInvariant();
    }
}

public partial class ItemSlotOverlay : Control
{
    private static readonly Color SelectedGoldColor = new("e2c27e");
    private static readonly Color HoverRimTint = new("f5ead0");
    private static readonly Color DangerWashColor = new(0.85f, 0.22f, 0.18f, 0.16f);
    private static readonly Color DangerAccentTint = new("d95b4c");

    public enum OverlayMode
    {
        EmptyDiamond,
        OccupiedBackdrop,
        SelectionAndHover,
    }

    public OverlayMode Mode { get; set; }
    public Color AccentColor { get; set; } = Colors.White;
    public bool IsHighlighted { get; set; }
    public bool IsSelectedState { get; set; }
    public bool IsHoveredState { get; set; }
    public bool IsDangerState { get; set; }
    public bool IsPositiveState { get; set; }
    public bool IsDimmedState { get; set; }

    public override void _Ready()
    {
        Resized += QueueRedraw;
    }

    public override void _ExitTree()
    {
        Resized -= QueueRedraw;
        base._ExitTree();
    }

    public override void _Draw()
    {
        if (Size.X <= 4f || Size.Y <= 4f)
            return;

        switch (Mode)
        {
            case OverlayMode.EmptyDiamond:
                DrawEmptyDiamond();
                break;
            case OverlayMode.OccupiedBackdrop:
                DrawOccupiedBackdrop();
                break;
            case OverlayMode.SelectionAndHover:
                DrawSelectionAndHover();
                break;
        }
    }

    private void DrawEmptyDiamond()
    {
        Vector2 center = Size * 0.5f;
        const float radius = 7f;
        Vector2[] diamond =
        {
            new(center.X, center.Y - radius),
            new(center.X + radius, center.Y),
            new(center.X, center.Y + radius),
            new(center.X - radius, center.Y),
            new(center.X, center.Y - radius),
        };
        DrawPolyline(diamond, AccentColor, 1.0f, true);
        DrawCircle(center, 1.5f, AccentColor);
    }

    private void DrawOccupiedBackdrop()
    {
        float inset = 2f;
        float w = Size.X - inset * 2f;
        float h = Size.Y - inset * 2f;
        if (w <= 0f || h <= 0f)
            return;

        Color glowColor = IsDangerState ? DangerAccentTint : AccentColor;
        float dimFactor = IsDimmedState && !IsDangerState ? 0.45f : 1.0f;

        // Subtle top-to-bottom rarity glow band (BG3 metallic recess feel).
        float topAlpha = (IsHighlighted ? 0.28f : 0.17f) * dimFactor;
        float midAlpha = (IsHighlighted ? 0.11f : 0.06f) * dimFactor;
        DrawRect(
            new Rect2(inset, inset, w, h * 0.45f),
            new Color(glowColor.R, glowColor.G, glowColor.B, topAlpha)
        );
        DrawRect(
            new Rect2(inset, inset + h * 0.45f, w, h * 0.30f),
            new Color(glowColor.R, glowColor.G, glowColor.B, midAlpha)
        );

        // Inner metallic bevel rim.
        DrawRect(
            new Rect2(inset + 0.5f, inset + 0.5f, w - 1f, h - 1f),
            new Color(1f, 0.96f, 0.86f, (IsHighlighted ? 0.16f : 0.07f) * dimFactor),
            false,
            1.0f
        );
    }

    private void DrawSelectionAndHover()
    {
        if (IsDangerState)
        {
            DrawRect(
                new Rect2(2f, 2f, Size.X - 4f, Size.Y - 4f),
                DangerWashColor,
                true
            );
        }

        if (IsHoveredState && !IsSelectedState)
        {
            DrawRect(
                new Rect2(2f, 2f, Size.X - 4f, Size.Y - 4f),
                new Color(1f, 0.96f, 0.86f, 0.08f),
                true
            );
        }

        if (!IsSelectedState)
            return;

        Color bracketColor = IsHoveredState
            ? SelectedGoldColor.Lerp(HoverRimTint, 0.35f)
            : SelectedGoldColor;
        const float pad = 3.5f;
        const float arm = 11f;
        const float thickness = 2.0f;

        // Top-left L-bracket
        DrawPolyline(
            new[]
            {
                new Vector2(pad, pad + arm),
                new Vector2(pad, pad),
                new Vector2(pad + arm, pad),
            },
            bracketColor,
            thickness,
            true
        );
        // Top-right L-bracket
        DrawPolyline(
            new[]
            {
                new Vector2(Size.X - pad - arm, pad),
                new Vector2(Size.X - pad, pad),
                new Vector2(Size.X - pad, pad + arm),
            },
            bracketColor,
            thickness,
            true
        );
        // Bottom-left L-bracket
        DrawPolyline(
            new[]
            {
                new Vector2(pad, Size.Y - pad - arm),
                new Vector2(pad, Size.Y - pad),
                new Vector2(pad + arm, Size.Y - pad),
            },
            bracketColor,
            thickness,
            true
        );
        // Bottom-right L-bracket
        DrawPolyline(
            new[]
            {
                new Vector2(Size.X - pad - arm, Size.Y - pad),
                new Vector2(Size.X - pad, Size.Y - pad),
                new Vector2(Size.X - pad, Size.Y - pad - arm),
            },
            bracketColor,
            thickness,
            true
        );
    }
}
