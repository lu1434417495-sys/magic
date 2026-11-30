using System;
using System.Collections.Generic;
using Godot;

[GlobalClass]
public partial class StartingBoonReceiptOverlay : Control
{
    private const string CreationThemePath = "res://scenes/ui/styles/character_creation_theme.tres";
    private const string SurfaceShaderPath = "res://assets/ui/character_creation/boon_receipt_surface.gdshader";
    private const string AstralRulePath = "res://assets/ui/character_creation/astral_rule.svg";

    [Signal]
    public delegate void confirmedEventHandler();

    private bool _uiBuilt;
    private CeremonialBackdropControl _backdrop;
    private PanelContainer _card;
    private ShaderMaterial _surfaceMaterial;
    private CeremonialFrameOverlay _frameOverlay;
    private BoonMedallionControl _medallion;
    private StyleBoxFlat _tierPillStyle;
    private Label _tierLabel;
    private Label _titleLabel;
    private PanelContainer _rewardKindBadge;
    private Label _rewardKindLabel;
    private Label _descriptionLabel;
    private PanelContainer _effectBox;
    private StyleBoxFlat _effectBoxStyle;
    private Label _effectLabel;
    private Button _confirmButton;

    public Button ConfirmButton
    {
        get
        {
            EnsureUiBuilt();
            return _confirmButton;
        }
    }

    public Label GetTitleLabel()
    {
        EnsureUiBuilt();
        return _titleLabel;
    }

    public Label GetDescriptionLabel()
    {
        EnsureUiBuilt();
        return _descriptionLabel;
    }

    public override void _Ready()
    {
        EnsureUiBuilt();
        UpdateResponsiveCardWidth();
        if (Visible)
            _confirmButton.GrabFocus();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            UpdateResponsiveCardWidth();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey keyEvent)
            return;
        if (!keyEvent.Pressed || keyEvent.Echo)
            return;
        if (
            keyEvent.Keycode != Key.Enter
            && keyEvent.Keycode != Key.KpEnter
            && keyEvent.Keycode != Key.Space
            && keyEvent.Keycode != Key.Escape
        )
            return;

        GetViewport()?.SetInputAsHandled();
        ConfirmAndClose();
    }

    internal void ShowReceipt(SealedNewGameSubmission submission)
    {
        if (submission?.Receipt == null || !submission.IsPersisted)
            throw new InvalidOperationException(
                "Only a persisted starting boon can be shown as a receipt."
            );

        EnsureUiBuilt();

        int birthLuck = submission.Receipt.BirthLuckAtDraw;
        Color tierColor = LuckTierColor(birthLuck);
        Color tierGlow = LuckTierGlowColor(birthLuck);

        _backdrop.SetTierGlow(tierGlow);
        _frameOverlay.SetTierColor(tierColor);
        _surfaceMaterial?.SetShaderParameter("glow_color", tierGlow);

        StartingBoonRewardKind rewardKind = submission.Boon?.RewardKind ?? StartingBoonRewardKind.Equipment;
        Texture2D skillIcon = TryResolveSkillIcon(submission.Boon);
        _medallion.Configure(rewardKind, tierColor, skillIcon);

        _tierLabel.Text = $"{LuckTierName(birthLuck)} · 出生运势 {birthLuck:+0;-0;0}  {LuckTierGlyphs(birthLuck)}";
        _tierLabel.AddThemeColorOverride("font_color", tierColor);
        _tierPillStyle.BorderColor = new Color(tierColor.R, tierColor.G, tierColor.B, 0.58f);
        _effectBoxStyle.BorderColor = new Color(
            Mathf.Lerp(0.86f, tierColor.R, 0.35f),
            Mathf.Lerp(0.69f, tierColor.G, 0.35f),
            Mathf.Lerp(0.40f, tierColor.B, 0.35f),
            0.76f
        );

        _titleLabel.Text = string.IsNullOrWhiteSpace(submission.RewardDisplayName)
            ? "开局奇遇"
            : submission.RewardDisplayName;

        if (submission.Boon != null)
        {
            _rewardKindLabel.Text = RewardKindLabel(submission.Boon.RewardKind);
            _rewardKindBadge.Visible = true;
        }
        else
        {
            _rewardKindLabel.Text = "";
            _rewardKindBadge.Visible = false;
        }

        string description = submission.RewardDescription ?? "";
        _descriptionLabel.Text = description;
        _descriptionLabel.Visible = !string.IsNullOrWhiteSpace(description);

        string effectSummary = BuildEffectSummary(submission.Boon);
        _effectLabel.Text = effectSummary;
        _effectBox.Visible = !string.IsNullOrWhiteSpace(effectSummary);

        UpdateResponsiveCardWidth();
        Visible = true;
        if (IsInsideTree())
            _confirmButton.GrabFocus();
    }

    private void EnsureUiBuilt()
    {
        if (_uiBuilt)
            return;
        _uiBuilt = true;

        Name = "StartingBoonReceiptOverlay";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Both;
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;

        if (ResourceLoader.Exists(CreationThemePath))
            Theme = GD.Load<Theme>(CreationThemePath);

        _backdrop = new CeremonialBackdropControl
        {
            Name = "Backdrop",
            MouseFilter = MouseFilterEnum.Stop,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
        };
        _backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_backdrop);

        var center = new CenterContainer
        {
            Name = "CenterContainer",
            MouseFilter = MouseFilterEnum.Ignore,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
        };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var cardShellStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.022f, 0.030f, 0.044f, 0.98f),
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ShadowColor = new Color(0f, 0f, 0f, 0.78f),
            ShadowSize = 44,
            ShadowOffset = new Vector2(0f, 16f),
            ContentMarginLeft = 0f,
            ContentMarginRight = 0f,
            ContentMarginTop = 0f,
            ContentMarginBottom = 0f,
        };

        _card = new PanelContainer
        {
            Name = "ReceiptCard",
            CustomMinimumSize = new Vector2(620f, 0f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _card.AddThemeStyleboxOverride("panel", cardShellStyle);
        _card.Resized += OnCardResized;
        center.AddChild(_card);

        var surfaceRect = new ColorRect
        {
            Name = "SurfaceBackdrop",
            Color = new Color(0.024f, 0.033f, 0.048f, 0.98f),
            MouseFilter = MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        if (ResourceLoader.Exists(SurfaceShaderPath))
        {
            Shader surfaceShader = GD.Load<Shader>(SurfaceShaderPath);
            if (surfaceShader != null)
            {
                _surfaceMaterial = new ShaderMaterial { Shader = surfaceShader };
                surfaceRect.Material = _surfaceMaterial;
            }
        }
        _card.AddChild(surfaceRect);

        var cardPadding = new MarginContainer
        {
            Name = "CardPadding",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        cardPadding.AddThemeConstantOverride("margin_left", 42);
        cardPadding.AddThemeConstantOverride("margin_right", 42);
        cardPadding.AddThemeConstantOverride("margin_top", 26);
        cardPadding.AddThemeConstantOverride("margin_bottom", 28);
        _card.AddChild(cardPadding);

        var content = new VBoxContainer
        {
            Name = "Content",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        content.AddThemeConstantOverride("separation", 10);
        cardPadding.AddChild(content);

        var heroHeader = new VBoxContainer
        {
            Name = "HeroHeader",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        heroHeader.AddThemeConstantOverride("separation", 7);
        content.AddChild(heroHeader);

        var eyebrow = new Label
        {
            Name = "EyebrowLabel",
            Text = "✦  命 运 启 示 · 开 局 奇 遇  ✦",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        eyebrow.AddThemeFontSizeOverride("font_size", 13);
        eyebrow.AddThemeColorOverride("font_color", new Color(0.86f, 0.73f, 0.47f, 0.94f));
        heroHeader.AddChild(eyebrow);

        _medallion = new BoonMedallionControl
        {
            Name = "BoonMedallion",
            CustomMinimumSize = new Vector2(76f, 76f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        heroHeader.AddChild(_medallion);

        _tierPillStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.072f, 0.098f, 0.86f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            BorderColor = new Color(0.86f, 0.69f, 0.40f, 0.58f),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 14f,
            ContentMarginRight = 14f,
            ContentMarginTop = 4f,
            ContentMarginBottom = 4f,
        };
        var tierPill = new PanelContainer
        {
            Name = "TierPill",
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        tierPill.AddThemeStyleboxOverride("panel", _tierPillStyle);
        heroHeader.AddChild(tierPill);

        _tierLabel = new Label
        {
            Name = "TierLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _tierLabel.AddThemeFontSizeOverride("font_size", 13);
        tierPill.AddChild(_tierLabel);

        var titleRow = new HBoxContainer
        {
            Name = "TitleRow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleRow.AddThemeConstantOverride("separation", 10);
        heroHeader.AddChild(titleRow);

        _titleLabel = new Label
        {
            Name = "TitleLabel",
            ThemeTypeVariation = "CreationHeading",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 34);
        _titleLabel.AddThemeColorOverride("font_color", new Color(0.99f, 0.90f, 0.66f, 1f));
        _titleLabel.AddThemeColorOverride("font_shadow_color", new Color(0.45f, 0.26f, 0.05f, 0.55f));
        _titleLabel.AddThemeConstantOverride("shadow_offset_x", 0);
        _titleLabel.AddThemeConstantOverride("shadow_offset_y", 2);
        titleRow.AddChild(_titleLabel);

        var rewardKindStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.28f, 0.19f, 0.06f, 0.78f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            BorderColor = new Color(0.90f, 0.73f, 0.42f, 0.78f),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 9f,
            ContentMarginRight = 9f,
            ContentMarginTop = 3f,
            ContentMarginBottom = 3f,
        };
        _rewardKindBadge = new PanelContainer
        {
            Name = "RewardKindBadge",
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _rewardKindBadge.AddThemeStyleboxOverride("panel", rewardKindStyle);
        titleRow.AddChild(_rewardKindBadge);

        _rewardKindLabel = new Label
        {
            Name = "RewardKindLabel",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _rewardKindLabel.AddThemeFontSizeOverride("font_size", 12);
        _rewardKindLabel.AddThemeColorOverride("font_color", new Color(0.97f, 0.87f, 0.62f, 1f));
        _rewardKindBadge.AddChild(_rewardKindLabel);

        if (ResourceLoader.Exists(AstralRulePath))
        {
            var astralRule = new TextureRect
            {
                Name = "AstralDivider",
                Texture = GD.Load<Texture2D>(AstralRulePath),
                CustomMinimumSize = new Vector2(0f, 18f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Modulate = new Color(1.0f, 0.93f, 0.78f, 0.90f),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            content.AddChild(astralRule);
        }
        else
        {
            var fallbackDivider = new ColorRect
            {
                Name = "GoldDivider",
                CustomMinimumSize = new Vector2(0f, 1f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Color = new Color(0.86f, 0.69f, 0.40f, 0.52f),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            content.AddChild(fallbackDivider);
        }

        var descriptionMargin = new MarginContainer
        {
            Name = "DescriptionMargin",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        descriptionMargin.AddThemeConstantOverride("margin_left", 16);
        descriptionMargin.AddThemeConstantOverride("margin_right", 16);
        descriptionMargin.AddThemeConstantOverride("margin_top", 2);
        descriptionMargin.AddThemeConstantOverride("margin_bottom", 2);
        content.AddChild(descriptionMargin);

        _descriptionLabel = new Label
        {
            Name = "DescriptionLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _descriptionLabel.AddThemeFontSizeOverride("font_size", 16);
        _descriptionLabel.AddThemeColorOverride("font_color", new Color(0.94f, 0.90f, 0.82f, 1f));
        _descriptionLabel.AddThemeConstantOverride("line_spacing", 6);
        descriptionMargin.AddChild(_descriptionLabel);

        _effectBoxStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.045f, 0.062f, 0.088f, 0.86f),
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            BorderColor = new Color(0.88f, 0.71f, 0.41f, 0.72f),
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 18f,
            ContentMarginRight = 18f,
            ContentMarginTop = 12f,
            ContentMarginBottom = 12f,
        };
        _effectBox = new PanelContainer
        {
            Name = "EffectCallout",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _effectBox.AddThemeStyleboxOverride("panel", _effectBoxStyle);
        content.AddChild(_effectBox);

        var effectContent = new VBoxContainer
        {
            Name = "EffectContent",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        effectContent.AddThemeConstantOverride("separation", 6);
        _effectBox.AddChild(effectContent);

        var effectTitle = new Label
        {
            Name = "EffectTitleLabel",
            Text = "◆ 效果说明",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        effectTitle.AddThemeFontSizeOverride("font_size", 14);
        effectTitle.AddThemeColorOverride("font_color", new Color(0.91f, 0.76f, 0.46f, 1f));
        effectContent.AddChild(effectTitle);

        _effectLabel = new Label
        {
            Name = "EffectSummaryLabel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _effectLabel.AddThemeFontSizeOverride("font_size", 15);
        _effectLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.91f, 0.95f, 1f));
        _effectLabel.AddThemeConstantOverride("line_spacing", 4);
        effectContent.AddChild(_effectLabel);

        var footerBox = new VBoxContainer
        {
            Name = "FooterBox",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        footerBox.AddThemeConstantOverride("separation", 8);
        content.AddChild(footerBox);

        var footerNote = new Label
        {
            Name = "FooterNoteLabel",
            Text = "该奇遇已写入新存档，并将永久记录于人物详情「奇遇经历」中。",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        footerNote.AddThemeFontSizeOverride("font_size", 13);
        footerNote.AddThemeColorOverride("font_color", new Color(0.71f, 0.67f, 0.58f, 0.90f));
        footerBox.AddChild(footerNote);

        var ctaGroup = new VBoxContainer
        {
            Name = "CtaGroup",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        ctaGroup.AddThemeConstantOverride("separation", 6);
        footerBox.AddChild(ctaGroup);

        var footerRow = new HBoxContainer
        {
            Name = "FooterRow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        ctaGroup.AddChild(footerRow);

        _confirmButton = new Button
        {
            Name = "ConfirmButton",
            ThemeTypeVariation = "CreationPrimaryButton",
            Text = "确认并进入世界",
            CustomMinimumSize = new Vector2(268f, 52f),
        };
        ApplyCeremonialCtaStyles(_confirmButton);
        _confirmButton.Pressed += ConfirmAndClose;
        footerRow.AddChild(_confirmButton);

        var keyHint = new Label
        {
            Name = "KeyboardHintLabel",
            Text = "按 Enter 或空格踏入世界",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        keyHint.AddThemeFontSizeOverride("font_size", 12);
        keyHint.AddThemeColorOverride("font_color", new Color(0.68f, 0.62f, 0.50f, 0.72f));
        ctaGroup.AddChild(keyHint);

        _frameOverlay = new CeremonialFrameOverlay
        {
            Name = "CeremonialFrameOverlay",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _card.AddChild(_frameOverlay);
    }

    private static void ApplyCeremonialCtaStyles(Button button)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = new Color(0.46f, 0.31f, 0.10f, 0.94f),
            BorderWidthLeft = 1,
            BorderWidthTop = 2,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            BorderColor = new Color(0.92f, 0.76f, 0.45f, 0.95f),
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ShadowColor = new Color(0.88f, 0.64f, 0.22f, 0.28f),
            ShadowSize = 14,
            ShadowOffset = new Vector2(0f, 2f),
            ContentMarginLeft = 28f,
            ContentMarginRight = 28f,
            ContentMarginTop = 12f,
            ContentMarginBottom = 12f,
        };
        var hover = new StyleBoxFlat
        {
            BgColor = new Color(0.58f, 0.40f, 0.14f, 0.98f),
            BorderWidthLeft = 1,
            BorderWidthTop = 2,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            BorderColor = new Color(0.99f, 0.87f, 0.60f, 1.0f),
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ShadowColor = new Color(0.94f, 0.72f, 0.28f, 0.40f),
            ShadowSize = 18,
            ShadowOffset = new Vector2(0f, 2f),
            ContentMarginLeft = 28f,
            ContentMarginRight = 28f,
            ContentMarginTop = 12f,
            ContentMarginBottom = 12f,
        };
        var pressed = new StyleBoxFlat
        {
            BgColor = new Color(0.36f, 0.24f, 0.08f, 0.96f),
            BorderWidthLeft = 1,
            BorderWidthTop = 2,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            BorderColor = new Color(0.86f, 0.69f, 0.40f, 0.92f),
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ShadowColor = new Color(0.88f, 0.64f, 0.22f, 0.18f),
            ShadowSize = 8,
            ShadowOffset = new Vector2(0f, 1f),
            ContentMarginLeft = 28f,
            ContentMarginRight = 28f,
            ContentMarginTop = 12f,
            ContentMarginBottom = 12f,
        };
        var focus = new StyleBoxFlat
        {
            BgColor = new Color(0f, 0f, 0f, 0f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            BorderColor = new Color(0.98f, 0.87f, 0.60f, 0.92f),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ExpandMarginLeft = 2f,
            ExpandMarginRight = 2f,
            ExpandMarginTop = 2f,
            ExpandMarginBottom = 2f,
        };

        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", pressed);
        button.AddThemeStyleboxOverride("focus", focus);
        button.AddThemeFontSizeOverride("font_size", 18);
        button.AddThemeColorOverride("font_color", new Color(0.99f, 0.93f, 0.78f, 1f));
        button.AddThemeColorOverride("font_hover_color", new Color(1f, 0.97f, 0.88f, 1f));
        button.AddThemeColorOverride("font_pressed_color", new Color(0.94f, 0.84f, 0.62f, 1f));
        button.AddThemeColorOverride("font_focus_color", new Color(1f, 0.96f, 0.85f, 1f));
    }

    private void OnCardResized()
    {
        if (_surfaceMaterial != null && _card != null && _card.Size.Y > 1f)
            _surfaceMaterial.SetShaderParameter("card_aspect", _card.Size.X / _card.Size.Y);
        _frameOverlay?.QueueRedraw();
    }

    private void ConfirmAndClose()
    {
        if (!Visible)
            return;
        Visible = false;
        EmitSignal(SignalName.confirmed);
    }

    private void UpdateResponsiveCardWidth()
    {
        if (_card == null)
            return;
        float viewportWidth = Size.X > 0f ? Size.X : GetViewportRect().Size.X;
        float targetWidth = viewportWidth > 0f
            ? Mathf.Clamp(viewportWidth - 96f, 360f, 640f)
            : 620f;
        _card.CustomMinimumSize = new Vector2(targetWidth, 0f);
        OnCardResized();
    }

    private Texture2D TryResolveSkillIcon(StartingBoonDefinition boon)
    {
        if (boon == null || boon.RewardKind != StartingBoonRewardKind.Skill || boon.RewardId == "")
            return null;
        try
        {
            SceneTree tree = IsInsideTree() ? GetTree() : Engine.GetMainLoop() as SceneTree;
            GameSession gameSession = tree?.Root?.GetNodeOrNull<GameSession>("GameSession");
            GameContentCatalog catalog = gameSession?.GetContentCatalogTyped();
            IReadOnlyDictionary<StringName, SkillDefinition> skills = catalog?.GetSkillDefinitionsTyped();
            if (
                skills == null
                || !skills.TryGetValue(boon.RewardId, out SkillDefinition skill)
                || skill == null
                || skill.IconId == ""
            )
            {
                return null;
            }
            string iconKey = skill.IconId.ToString();
            if (iconKey.Contains("default", StringComparison.OrdinalIgnoreCase))
                return null;
            return EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                this,
                skill.IconId,
                optional: true
            );
        }
        catch
        {
            return null;
        }
    }

    private static string BuildEffectSummary(StartingBoonDefinition boon)
    {
        if (boon == null)
            return "";
        if (!string.IsNullOrWhiteSpace(boon.EffectSummary))
            return boon.EffectSummary.Trim();
        if (boon.RewardKind == StartingBoonRewardKind.Gold && boon.Amount > 0)
            return $"队伍钱包增加 {boon.Amount} 金币。";
        return "";
    }

    private static string RewardKindLabel(StartingBoonRewardKind kind) => kind switch
    {
        StartingBoonRewardKind.Equipment => "装备",
        StartingBoonRewardKind.Skill => "绝技",
        StartingBoonRewardKind.Trait => "特性",
        StartingBoonRewardKind.Gold => "金币",
        _ => "奇遇",
    };

    private static string LuckTierName(int luck) => luck switch
    {
        2 => "传奇",
        1 => "奇缘",
        0 => "佳遇",
        -1 => "转机",
        _ => "平凡",
    };

    private static string LuckTierGlyphs(int tier)
    {
        if (tier >= 2)
            return "✦✦✦✦✦";
        if (tier == 1)
            return "✦✦✦✦·";
        if (tier == 0)
            return "✦✦✦··";
        if (tier == -1)
            return "✦✦···";
        if (tier == -2)
            return "✦····";
        return "·····";
    }

    private static Color LuckTierColor(int tier)
    {
        if (tier >= 2)
            return new Color(1.0f, 0.85f, 0.4f);
        if (tier == 1)
            return new Color(0.95f, 0.85f, 0.55f);
        if (tier == 0)
            return new Color(0.92f, 0.93f, 0.95f);
        if (tier == -1)
            return new Color(0.76f, 0.74f, 0.70f);
        if (tier == -2)
            return new Color(0.68f, 0.60f, 0.52f);
        return new Color(0.75f, 0.50f, 0.42f);
    }

    private static Color LuckTierGlowColor(int tier)
    {
        if (tier >= 2)
            return new Color(0.98f, 0.74f, 0.28f, 1.0f);
        if (tier == 1)
            return new Color(0.92f, 0.78f, 0.44f, 1.0f);
        if (tier == 0)
            return new Color(0.78f, 0.82f, 0.88f, 1.0f);
        return new Color(0.70f, 0.56f, 0.38f, 1.0f);
    }
}

public partial class CeremonialBackdropControl : Control
{
    private Color _tierGlow = new(0.98f, 0.74f, 0.28f, 1f);

    public override void _Ready() => Resized += QueueRedraw;

    internal void SetTierGlow(Color tierGlow)
    {
        _tierGlow = tierGlow;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        if (w <= 1f || h <= 1f)
            return;

        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.004f, 0.007f, 0.014f, 0.84f));

        Vector2 center = Size * 0.5f;
        float maxRadius = Mathf.Min(w, h) * 0.60f;
        const int segments = 48;
        Color centerAura = new(_tierGlow.R, _tierGlow.G, _tierGlow.B, 0.075f);
        Color outerAura = new(_tierGlow.R, _tierGlow.G, _tierGlow.B, 0f);
        for (int i = 0; i < segments; i++)
        {
            float a0 = Mathf.Tau * i / segments;
            float a1 = Mathf.Tau * (i + 1) / segments;
            DrawPolygon(
                new[]
                {
                    center,
                    center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * maxRadius,
                    center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * maxRadius,
                },
                new[] { centerAura, outerAura, outerAura }
            );
        }

        Color edgeDark = new(0.001f, 0.002f, 0.006f, 0.42f);
        Color clear = new(0.001f, 0.002f, 0.006f, 0f);
        float vx = w * 0.22f;
        float vy = h * 0.22f;

        DrawPolygon(
            new[] { new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, vy), new Vector2(0, vy) },
            new[] { edgeDark, edgeDark, clear, clear }
        );
        DrawPolygon(
            new[] { new Vector2(0, h - vy), new Vector2(w, h - vy), new Vector2(w, h), new Vector2(0, h) },
            new[] { clear, clear, edgeDark, edgeDark }
        );
        DrawPolygon(
            new[] { new Vector2(0, 0), new Vector2(vx, 0), new Vector2(vx, h), new Vector2(0, h) },
            new[] { edgeDark, clear, clear, edgeDark }
        );
        DrawPolygon(
            new[] { new Vector2(w - vx, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(w - vx, h) },
            new[] { clear, edgeDark, edgeDark, clear }
        );
    }
}

public partial class CeremonialFrameOverlay : Control
{
    private Color _tierColor = new(1.0f, 0.85f, 0.4f);

    public override void _Ready() => Resized += QueueRedraw;

    internal void SetTierColor(Color tierColor)
    {
        _tierColor = tierColor;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        if (w < 48f || h < 48f)
            return;

        Color outerGold = new(0.86f, 0.69f, 0.40f, 0.90f);
        Color insetGold = new(0.76f, 0.60f, 0.34f, 0.36f);
        Color bracketGold = new(
            Mathf.Lerp(0.92f, _tierColor.R, 0.35f),
            Mathf.Lerp(0.76f, _tierColor.G, 0.35f),
            Mathf.Lerp(0.45f, _tierColor.B, 0.35f),
            0.94f
        );
        Color bracketSoft = new(0.84f, 0.68f, 0.39f, 0.48f);

        // Outer crisp antique-gold hairline border
        DrawRect(new Rect2(0.5f, 0.5f, w - 1f, h - 1f), outerGold, false, 1.5f);

        // 7px inset muted-gold hairline frame with gaps for top/bottom apex ornaments
        const float inset = 7f;
        float midX = w * 0.5f;
        float apexGap = 15f;

        DrawLine(new Vector2(inset, inset), new Vector2(midX - apexGap, inset), insetGold, 1f, true);
        DrawLine(new Vector2(midX + apexGap, inset), new Vector2(w - inset, inset), insetGold, 1f, true);
        DrawLine(new Vector2(inset, h - inset), new Vector2(midX - apexGap, h - inset), insetGold, 1f, true);
        DrawLine(new Vector2(midX + apexGap, h - inset), new Vector2(w - inset, h - inset), insetGold, 1f, true);
        DrawLine(new Vector2(inset, inset), new Vector2(inset, h - inset), insetGold, 1f, true);
        DrawLine(new Vector2(w - inset, inset), new Vector2(w - inset, h - inset), insetGold, 1f, true);

        // Four-corner stepped L-bracket filigree + corner diamond studs
        Vector2[] corners =
        {
            new(inset, inset),
            new(w - inset, inset),
            new(inset, h - inset),
            new(w - inset, h - inset),
        };
        foreach (Vector2 corner in corners)
        {
            float dx = corner.X < midX ? 1f : -1f;
            float dy = corner.Y < h * 0.5f ? 1f : -1f;

            // Outer 26px gold brackets
            DrawLine(corner, corner + new Vector2(dx * 26f, 0f), bracketGold, 1.6f, true);
            DrawLine(corner, corner + new Vector2(0f, dy * 26f), bracketGold, 1.6f, true);

            // Inset 14px double brackets
            Vector2 inner = corner + new Vector2(dx * 4.5f, dy * 4.5f);
            DrawLine(inner, inner + new Vector2(dx * 14f, 0f), bracketSoft, 1f, true);
            DrawLine(inner, inner + new Vector2(0f, dy * 14f), bracketSoft, 1f, true);

            // Corner diamond stud
            DrawDiamond(inner, 2.4f, bracketGold, filled: true);
        }

        // Top-center and bottom-center diamond apex ornaments (── ◈ ──)
        foreach (float apexY in new[] { inset, h - inset })
        {
            DrawLine(new Vector2(midX - 58f, apexY), new Vector2(midX - 13f, apexY), bracketSoft, 1.2f, true);
            DrawLine(new Vector2(midX + 13f, apexY), new Vector2(midX + 58f, apexY), bracketSoft, 1.2f, true);
            DrawCircle(new Vector2(midX - 10f, apexY), 1.4f, bracketGold);
            DrawCircle(new Vector2(midX + 10f, apexY), 1.4f, bracketGold);
            DrawDiamond(new Vector2(midX, apexY), 5.2f, new Color(0.03f, 0.045f, 0.065f, 0.96f), filled: true);
            DrawDiamond(new Vector2(midX, apexY), 5.2f, bracketGold, filled: false);
            DrawDiamond(new Vector2(midX, apexY), 2.1f, bracketGold, filled: true);
        }
    }

    private void DrawDiamond(Vector2 center, float radius, Color color, bool filled)
    {
        Vector2[] pts =
        {
            new(center.X, center.Y - radius),
            new(center.X + radius, center.Y),
            new(center.X, center.Y + radius),
            new(center.X - radius, center.Y),
            new(center.X, center.Y - radius),
        };
        if (filled)
            DrawColoredPolygon(pts[..4], color);
        else
            DrawPolyline(pts, color, 1.2f, true);
    }
}

public partial class BoonMedallionControl : Control
{
    private StartingBoonRewardKind _rewardKind = StartingBoonRewardKind.Equipment;
    private Color _tierColor = new(1.0f, 0.85f, 0.4f);
    private Texture2D _skillIcon;

    public override void _Ready() => Resized += QueueRedraw;

    internal void Configure(StartingBoonRewardKind rewardKind, Color tierColor, Texture2D skillIcon)
    {
        _rewardKind = rewardKind;
        _tierColor = tierColor;
        _skillIcon = skillIcon;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 c = Size * 0.5f;
        float scale = Mathf.Min(Size.X, Size.Y) / 76f;
        if (scale <= 0.1f)
            return;

        Color goldBright = new(0.96f, 0.82f, 0.50f, 0.96f);
        Color goldMid = new(0.84f, 0.66f, 0.36f, 0.86f);
        Color goldMuted = new(0.76f, 0.60f, 0.34f, 0.45f);
        Color ivoryHighlight = new(1.0f, 0.95f, 0.80f, 0.96f);

        // Soft layered radial tier glow
        DrawCircle(c, 37f * scale, new Color(_tierColor.R, _tierColor.G, _tierColor.B, 0.045f));
        DrawCircle(c, 32f * scale, new Color(_tierColor.R, _tierColor.G, _tierColor.B, 0.085f));
        DrawCircle(c, 26f * scale, new Color(_tierColor.R, _tierColor.G, _tierColor.B, 0.13f));

        // Outer delicate astrolabe ring & 8 compass ticks
        DrawArc(c, 33.5f * scale, 0f, Mathf.Tau, 64, goldMuted, 1.0f, true);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.Pi * 0.25f;
            Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
            bool cardinal = i % 2 == 0;
            float r0 = (cardinal ? 29.5f : 31.2f) * scale;
            float r1 = (cardinal ? 35.8f : 34.4f) * scale;
            DrawLine(c + dir * r0, c + dir * r1, cardinal ? goldBright : goldMuted, cardinal ? 1.4f : 1.0f, true);
            if (cardinal)
                DrawCircle(c + dir * (36.2f * scale), 1.4f * scale, goldBright);
        }

        // Beveled dark-obsidian medallion disc & double concentric gold rings
        DrawCircle(c, 28.5f * scale, new Color(0.025f, 0.036f, 0.054f, 0.98f));
        DrawCircle(c, 22f * scale, new Color(_tierColor.R, _tierColor.G, _tierColor.B, 0.12f));
        DrawCircle(c, 14f * scale, new Color(_tierColor.R, _tierColor.G, _tierColor.B, 0.15f));
        DrawArc(c, 28.5f * scale, 0f, Mathf.Tau, 64, goldBright, 1.8f, true);
        DrawArc(c, 24.8f * scale, 0f, Mathf.Tau, 64, new Color(goldMid.R, goldMid.G, goldMid.B, 0.52f), 1.0f, true);

        if (_skillIcon != null)
        {
            float iconSize = 32f * scale;
            Rect2 iconRect = new(c - new Vector2(iconSize * 0.5f, iconSize * 0.5f), new Vector2(iconSize, iconSize));
            DrawTextureRect(_skillIcon, iconRect, false);
            DrawArc(c, 22.8f * scale, 0f, Mathf.Tau, 48, new Color(goldBright.R, goldBright.G, goldBright.B, 0.68f), 1.2f, true);
            return;
        }

        switch (_rewardKind)
        {
            case StartingBoonRewardKind.Equipment:
                DrawEquipmentRelicSigil(c, scale, goldBright, goldMid, ivoryHighlight);
                break;
            case StartingBoonRewardKind.Skill:
                DrawSkillStarbladeSigil(c, scale, goldBright, goldMid, ivoryHighlight);
                break;
            case StartingBoonRewardKind.Trait:
                DrawTraitLaurelSigil(c, scale, goldBright, goldMid, ivoryHighlight);
                break;
            case StartingBoonRewardKind.Gold:
                DrawGoldCoinSigil(c, scale, goldBright, goldMid, ivoryHighlight);
                break;
            default:
                DrawEquipmentRelicSigil(c, scale, goldBright, goldMid, ivoryHighlight);
                break;
        }
    }

    private void DrawEquipmentRelicSigil(Vector2 c, float s, Color bright, Color mid, Color ivory)
    {
        Vector2 top = c + new Vector2(0f, -15.5f * s);
        Vector2 right = c + new Vector2(11.5f * s, 0f);
        Vector2 bottom = c + new Vector2(0f, 15.5f * s);
        Vector2 left = c + new Vector2(-11.5f * s, 0f);

        Color deepFacet = new(mid.R * 0.65f, mid.G * 0.52f, mid.B * 0.25f, 0.92f);
        Color warmFacet = new(bright.R, bright.G * 0.88f, bright.B * 0.62f, 0.94f);
        DrawPolygon(
            new[] { top, right, bottom, left },
            new[] { ivory, warmFacet, deepFacet, warmFacet }
        );
        DrawPolyline(new[] { top, right, bottom, left, top }, bright, 1.5f, true);

        Vector2 iTop = c + new Vector2(0f, -9.2f * s);
        Vector2 iRight = c + new Vector2(6.2f * s, 0f);
        Vector2 iBottom = c + new Vector2(0f, 9.2f * s);
        Vector2 iLeft = c + new Vector2(-6.2f * s, 0f);
        DrawColoredPolygon(new[] { iTop, iRight, iBottom, iLeft }, new Color(0.04f, 0.055f, 0.08f, 0.55f));
        DrawPolyline(new[] { iTop, iRight, iBottom, iLeft, iTop }, ivory, 1.1f, true);
        DrawLine(top, iTop, ivory, 1.0f, true);
        DrawLine(right, iRight, bright, 1.0f, true);
        DrawLine(bottom, iBottom, mid, 1.0f, true);
        DrawLine(left, iLeft, bright, 1.0f, true);

        DrawFourPointStar(c, 6.2f * s, 1.8f * s, ivory);
    }

    private void DrawSkillStarbladeSigil(Vector2 c, float s, Color bright, Color mid, Color ivory)
    {
        DrawFourPointStar(c, 16.5f * s, 3.8f * s, bright);
        DrawRotatedFourPointStar(c, 10.2f * s, 2.5f * s, new Color(mid.R, mid.G, mid.B, 0.85f));
        DrawFourPointStar(c, 7.5f * s, 2.0f * s, ivory);
        DrawCircle(c, 2.2f * s, ivory);
    }

    private void DrawTraitLaurelSigil(Vector2 c, float s, Color bright, Color mid, Color ivory)
    {
        DrawArc(c, 15.5f * s, Mathf.DegToRad(122f), Mathf.DegToRad(238f), 20, bright, 1.6f, true);
        DrawArc(c, 15.5f * s, Mathf.DegToRad(-58f), Mathf.DegToRad(58f), 20, bright, 1.6f, true);

        float[] leafAnglesDeg = { 140f, 165f, 195f, 220f, -40f, -15f, 15f, 40f };
        foreach (float deg in leafAnglesDeg)
        {
            float rad = Mathf.DegToRad(deg);
            Vector2 stem = c + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (15.5f * s);
            Vector2 outward = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (3.6f * s);
            Vector2 tangent = new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad)) * (2.0f * s);
            DrawLine(stem, stem + outward + tangent * 0.5f, mid, 1.3f, true);
        }

        DrawFourPointStar(c, 10.5f * s, 2.8f * s, bright);
        DrawCircle(c, 2.4f * s, ivory);
    }

    private void DrawGoldCoinSigil(Vector2 c, float s, Color bright, Color mid, Color ivory)
    {
        DrawCircle(c, 15f * s, new Color(mid.R * 0.72f, mid.G * 0.58f, mid.B * 0.25f, 0.94f));
        DrawArc(c, 15f * s, 0f, Mathf.Tau, 40, bright, 1.8f, true);
        DrawArc(c, 11.4f * s, 0f, Mathf.Tau, 36, ivory, 1.1f, true);
        DrawFourPointStar(c, 7.6f * s, 2.4f * s, ivory);
        DrawCircle(c + new Vector2(5.5f * s, -5.5f * s), 1.6f * s, ivory);
    }

    private void DrawFourPointStar(Vector2 c, float outer, float inner, Color color)
    {
        Vector2[] pts =
        {
            c + new Vector2(0f, -outer),
            c + new Vector2(inner, -inner),
            c + new Vector2(outer, 0f),
            c + new Vector2(inner, inner),
            c + new Vector2(0f, outer),
            c + new Vector2(-inner, inner),
            c + new Vector2(-outer, 0f),
            c + new Vector2(-inner, -inner),
        };
        DrawColoredPolygon(pts, color);
    }

    private void DrawRotatedFourPointStar(Vector2 c, float outer, float inner, Color color)
    {
        float d = outer * 0.7071f;
        Vector2[] pts =
        {
            c + new Vector2(d, -d),
            c + new Vector2(inner, 0f),
            c + new Vector2(d, d),
            c + new Vector2(0f, inner),
            c + new Vector2(-d, d),
            c + new Vector2(-inner, 0f),
            c + new Vector2(-d, -d),
            c + new Vector2(0f, -inner),
        };
        DrawColoredPolygon(pts, color);
    }
}
