using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleMapPanel
{
    private const string SKILL_ICON_GRAYSCALE_SHADER =
        "res://assets/shaders/skill_icon_grayscale.gdshader";
    private static readonly Color SKILL_ICON_DISABLED_MODULATE = new(0.62f, 0.62f, 0.62f, 0.85f);

    private readonly List<TextureRect> _skill_icon_nodes = new();
    private string _last_skill_grid_signature = "";
    private const int SkillPageSize = 20;
    private IReadOnlyList<BattleHudSkillSlotSnapshot> _skill_page_slots =
        Array.Empty<BattleHudSkillSlotSnapshot>();
    private int _skill_page_index;
    private string _skill_page_unit_id = "";
    private string _skill_page_selected_entry_id = "";
    private HBoxContainer _skill_page_controls;
    private Button _skill_previous_page;
    private Button _skill_next_page;
    private Label _skill_page_label;

    private void _rebuild_skill_grid(
        IReadOnlyList<BattleHudSkillSlotSnapshot> slots,
        string activeUnitId = ""
    )
    {
        _skill_page_slots = slots ?? Array.Empty<BattleHudSkillSlotSnapshot>();
        if (_skill_page_unit_id != activeUnitId)
        {
            _skill_page_unit_id = activeUnitId;
            _skill_page_index = 0;
            _skill_page_selected_entry_id = "";
        }
        BattleHudSkillSlotSnapshot selected = _skill_page_slots.FirstOrDefault(slot => slot.IsSelected);
        string selectedEntry = selected?.SkillEntryId ?? "";
        if (selectedEntry.Length > 0 && selectedEntry != _skill_page_selected_entry_id)
            _skill_page_index = selected.Index / SkillPageSize;
        _skill_page_selected_entry_id = selectedEntry;
        _render_skill_page();
    }

    private void _render_skill_page()
    {
        _ensure_skill_page_controls();
        int skillCount = _skill_page_slots.Count(slot => !slot.IsEmpty);
        int pageCount = Math.Max(1, (skillCount + SkillPageSize - 1) / SkillPageSize);
        _skill_page_index = Math.Clamp(_skill_page_index, 0, pageCount - 1);
        _skill_page_controls.Visible = pageCount > 1;
        _skill_previous_page.Disabled = _skill_page_index == 0;
        _skill_next_page.Disabled = _skill_page_index >= pageCount - 1;
        _skill_page_label.Text = $"技能 {_skill_page_index + 1} / {pageCount}";
        _skill_page_label.TooltipText = "每页20项；1—9快捷键对应首页技能。";
        IReadOnlyList<BattleHudSkillSlotSnapshot> slots = _skill_page_slots
            .Where(slot => !slot.IsEmpty)
            .Skip(_skill_page_index * SkillPageSize)
            .Take(SkillPageSize)
            .ToArray();
        // Rebuilding 20 slot nodes (panels + margins + glyphs + labels + styleboxes)
        // on every battle snapshot apply is expensive. The slot set/state usually
        // doesn't change between ticks, so skip the teardown+recreate when the
        // render-affecting data is identical to the last build.
        string signature = _build_skill_grid_signature(slots);
        if (skill_grid.GetChildCount() > 0 && signature == _last_skill_grid_signature)
            return;
        _last_skill_grid_signature = signature;

        ClearSkillIconPresentationBindings();
        _clear_container(skill_grid);
        foreach (BattleHudSkillSlotSnapshot slot in slots)
        {
            // Keep command indices stable without presenting unused placeholders.
            if (!slot.IsEmpty)
                skill_grid.AddChild(_create_skill_slot(slot));
        }
        _update_skill_grid_columns();
    }

    private void _ensure_skill_page_controls()
    {
        if (_skill_page_controls != null)
            return;
        _skill_page_controls = new HBoxContainer
        {
            Name = "SkillPageControls",
            Alignment = BoxContainer.AlignmentMode.End,
        };
        _skill_previous_page = _create_dock_button("PreviousSkillPage", "上一页");
        _skill_next_page = _create_dock_button("NextSkillPage", "下一页");
        _skill_page_label = new Label
        {
            Name = "SkillPageLabel",
            VerticalAlignment = VerticalAlignment.Center,
        };
        _apply_button_skin(_skill_previous_page, true);
        _apply_button_skin(_skill_next_page, true);
        _skill_previous_page.Pressed += () => _change_skill_page(-1);
        _skill_next_page.Pressed += () => _change_skill_page(1);
        _skill_page_controls.AddChild(_skill_previous_page);
        _skill_page_controls.AddChild(_skill_page_label);
        _skill_page_controls.AddChild(_skill_next_page);
        Node layout = skill_grid.GetParent().GetParent();
        layout.AddChild(_skill_page_controls);
        layout.MoveChild(_skill_page_controls, skill_grid.GetParent().GetIndex());
    }

    private void _change_skill_page(int direction)
    {
        _skill_page_index += direction;
        skill_grid.GetParent<ScrollContainer>().ScrollVertical = 0;
        _render_skill_page();
    }

    private static string _build_skill_grid_signature(
        IReadOnlyList<BattleHudSkillSlotSnapshot> slots
    )
    {
        var builder = new System.Text.StringBuilder();
        foreach (BattleHudSkillSlotSnapshot slot in slots)
        {
            builder.Append(slot.Index).Append('|');
            if (slot.IsEmpty)
            {
                builder.Append("e;");
                continue;
            }
            builder
                .Append(slot.SkillEntryId).Append('|')
                .Append(slot.DisplayName).Append('|')
                .Append(slot.Description).Append('|')
                .Append(slot.DisabledReason).Append('|')
                .Append(slot.SkillLevel).Append('|')
                .Append(slot.Hotkey).Append('|')
                .Append(slot.IsBattleOnly).Append('|')
                .Append(slot.Tooltip).Append('|')
                .Append(slot.AccentColor).Append('|')
                .Append(slot.ShortName).Append('|')
                .Append(slot.FooterText).Append('|')
                .Append(slot.IconKey).Append('|')
                .Append(slot.IsSelected ? '1' : '0')
                .Append(slot.IsDisabled ? '1' : '0')
                .Append(slot.Cooldown)
                .Append(';');
        }
        return builder.ToString();
    }

    private void _update_skill_grid_columns()
    {
        if (skill_grid == null)
            return;
        int slotCount = skill_grid.GetChildCount();
        var scroll = skill_grid.GetParent<ScrollContainer>();
        scroll.Visible = slotCount > 0;
        if (slotCount == 0)
        {
            scroll.ScrollVertical = 0;
            scroll.CustomMinimumSize = Vector2.Zero;
            return;
        }
        // Reserve scrollbar width even before overflow so the grid does not
        // oscillate between two and three rows as the scrollbar appears.
        float available = scroll.Size.X - scroll.GetVScrollBar().GetCombinedMinimumSize().X;
        if (available <= 0.0f)
            return;
        int hSeparation = skill_grid.GetThemeConstant("h_separation");
        float cellStride = BattleUiTheme.SKILL_SLOT_SIZE() + hSeparation;
        int columns = Mathf.FloorToInt((available + hSeparation) / cellStride);
        columns = Mathf.Clamp(columns, 1, slotCount);
        if (skill_grid.Columns != columns)
            skill_grid.Columns = columns;
        int rows = (slotCount + columns - 1) / columns;
        int visibleRows = Mathf.Min(rows, 2);
        scroll.CustomMinimumSize = new Vector2(0,
            visibleRows * BattleUiTheme.SKILL_SLOT_SIZE()
            + (visibleRows - 1) * skill_grid.GetThemeConstant("v_separation"));
    }

    private Control _create_skill_slot(BattleHudSkillSlotSnapshot slot)
    {
        bool isEmpty = slot?.IsEmpty != false;
        bool isDisabled = slot?.IsDisabled == true;

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(
                BattleUiTheme.SKILL_SLOT_SIZE(),
                BattleUiTheme.SKILL_SLOT_SIZE()
            ),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        panel.AddThemeStyleboxOverride("panel", _build_skill_slot_style(slot));

        // The artwork fills the slot inside its border. Hotkeys remain in the
        // tooltip; status indicators overlay the image instead of shrinking it.
        Control glyphNode = _create_skill_glyph_node(slot, isEmpty, isDisabled);
        panel.AddChild(glyphNode);

        if (!isEmpty)
        {
            // A PanelContainer stretches direct children; anchor the band inside
            // a plain Control so it cannot cover the glyph.
            var overlay = new Control { MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(overlay);
            int cdValue = slot.Cooldown;
            if (cdValue > 0)
            {
                var cdLabel = new Label
                {
                    Name = "CooldownLabel",
                    Text = $"CD {cdValue}",
                    HorizontalAlignment = HorizontalAlignment.Right,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                overlay.AddChild(cdLabel);
                cdLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                cdLabel.OffsetLeft = 3;
                cdLabel.OffsetTop = 2;
                cdLabel.OffsetRight = -3;
                cdLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
                cdLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_ACCENT());
                cdLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.025f, 0.04f, 0.95f));
                cdLabel.AddThemeConstantOverride("outline_size", 5);
            }
            var glowBand = new ColorRect
            {
                Name = "FateGlow",
                MouseFilter = MouseFilterEnum.Ignore,
                LayoutMode = 1,
                AnchorLeft = 0.0f,
                AnchorRight = 1.0f,
                AnchorTop = 1.0f,
                AnchorBottom = 1.0f,
                OffsetTop = -BattleUiTheme.SKILL_GLOW_BAND_HEIGHT(),
                OffsetLeft = 0.0f,
                OffsetRight = 0.0f,
                OffsetBottom = 0.0f,
            };
            Color accentColor = slot?.AccentColor ?? BattleUiTheme.FATE_GATE();
            if (isDisabled)
                accentColor = new Color(accentColor.R, accentColor.G, accentColor.B, 0.32f);
            glowBand.Color = accentColor;
            overlay.AddChild(glowBand);
        }

        var clickTarget = new BattleSkillSlotButton
        {
            Flat = true,
            FocusMode = FocusModeEnum.None,
            LayoutMode = 1,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
            Disabled = isEmpty || isDisabled,
            Text = "",
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        if (!isEmpty)
        {
            clickTarget.SetSnapshot(slot);
        }
        // Keep the artwork visible under the button's hover and press feedback.
        clickTarget.AddThemeStyleboxOverride("hover", _build_panel_style(
            new Color(1, 1, 1, 0.12f), Colors.Transparent, 0, 0));
        clickTarget.AddThemeStyleboxOverride("pressed", _build_panel_style(
            new Color(0, 0, 0, 0.22f), Colors.Transparent, 0, 0));
        int slotIndex = slot?.Index ?? -1;
        clickTarget.Pressed += () => _on_skill_slot_pressed(slotIndex);
        clickTarget.DiscardRequested += temporary =>
        {
            BattleHudSnapshot refreshed = _hud_adapter.DiscardTemporarySkill(temporary.UnitId, temporary.GrantId);
            if (refreshed == null) return;
            ClearSelectedSkillPreviewCache();
            _apply_snapshot(refreshed);
        };
        panel.AddChild(clickTarget);
        return panel;
    }

    public void _on_skill_slot_pressed(int index)
    {
        if (index < 0)
            return;
        EmitSignal(SignalName.battle_skill_slot_selected, index);
    }

    private Control _create_skill_glyph_node(
        BattleHudSkillSlotSnapshot slot,
        bool is_empty,
        bool is_disabled
    )
    {
        if (is_empty)
        {
            return new Control
            {
                SizeFlagsVertical = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
        }

        string iconKey = slot?.IconKey ?? "";
        Texture2D texture = _resolve_skill_icon(iconKey);
        if (texture != null)
        {
            var icon = new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            if (is_disabled)
            {
                icon.Modulate = SKILL_ICON_DISABLED_MODULATE;
                icon.Material = _get_skill_icon_grayscale_material();
            }
            _skill_icon_nodes.Add(icon);
            return icon;
        }

        var glyphLabel = new Label
        {
            Text = !string.IsNullOrEmpty(slot?.ShortName) ? slot.ShortName : "--",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        glyphLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_TITLE());
        glyphLabel.AddThemeColorOverride(
            "font_color",
            is_disabled ? BattleUiTheme.TEXT_MUTED() : BattleUiTheme.TEXT_PRIMARY()
        );
        return glyphLabel;
    }

    private void ClearSkillIconPresentationBindings()
    {
        foreach (TextureRect icon in _skill_icon_nodes)
        {
            if (!GodotObject.IsInstanceValid(icon))
                continue;
            icon.Material = null;
            icon.Texture = null;
        }
        _skill_icon_nodes.Clear();
    }

    private Texture2D _resolve_skill_icon(string icon_key)
    {
        if (string.IsNullOrEmpty(icon_key))
            return null;
        if (_skill_icon_cache.TryGetValue(icon_key, out Texture2D cachedTexture))
            return cachedTexture;
        Texture2D texture = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
            this,
            icon_key
        );
        _skill_icon_cache[icon_key] = texture;
        return texture;
    }

    private ShaderMaterial _get_skill_icon_grayscale_material()
    {
        if (_skill_icon_grayscale_material?.Shader != null)
            return _skill_icon_grayscale_material;
        if (ResourceLoader.Exists(SKILL_ICON_GRAYSCALE_SHADER, "Shader")
            && EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                this,
                SKILL_ICON_GRAYSCALE_SHADER
            ) is Shader shader)
        {
            _skill_icon_grayscale_material = EnsurePresentationLease().Value;
            _skill_icon_grayscale_material.Shader = shader;
        }
        return _skill_icon_grayscale_material?.Shader != null
            ? _skill_icon_grayscale_material
            : null;
    }

    private GodotProjectionLease<ShaderMaterial> EnsurePresentationLease()
    {
        if (_presentationLease != null)
            return _presentationLease;
        var material = new ShaderMaterial();
        try
        {
            _presentationLease = GodotProjectionLease<ShaderMaterial>.CreateOwnedRoot(
                material,
                "battle-map-panel-presentation",
                LifetimeDomain.SceneTree,
                "BattleMapPanel.skill_icon_grayscale_material"
            );
            _skill_icon_grayscale_material = material;
            return _presentationLease;
        }
        catch
        {
            if (GodotObject.IsInstanceValid(material))
                material.Dispose();
            throw;
        }
    }

    internal ShaderMaterial ResolveSkillIconGrayscaleMaterialForTest() =>
        _get_skill_icon_grayscale_material();

    internal Texture2D ResolveSkillIconForTest(string iconKey) =>
        _resolve_skill_icon(iconKey);

    internal bool HasPresentationLeaseForTest() =>
        _presentationLease != null;

    private StyleBoxFlat _build_skill_slot_style(BattleHudSkillSlotSnapshot slot)
    {
        int radius = BattleUiTheme.PANEL_RADIUS_TINY();
        if (slot == null || slot.IsEmpty)
        {
            Color edge = BattleUiTheme.PANEL_EDGE_SOFT();
            Color emptyEdge = new(edge.R, edge.G, edge.B, 0.4f);
            return _build_panel_style(
                BattleUiTheme.PANEL_BG_DEEP(),
                emptyEdge,
                radius,
                1,
                new Color(0, 0, 0, 0)
            );
        }
        if (slot.IsSelected)
            return _build_panel_style(
                BattleUiTheme.PANEL_BG_ALT(),
                BattleUiTheme.TEXT_ACCENT(),
                radius,
                2,
                new Color(0, 0, 0, 0)
            );
        if (slot.IsDisabled)
        {
            Color bg = BattleUiTheme.PANEL_BG_DEEP();
            Color dimBg = new(bg.R, bg.G, bg.B, 0.78f);
            return _build_panel_style(
                dimBg,
                BattleUiTheme.PANEL_EDGE_SOFT(),
                radius,
                1,
                new Color(0, 0, 0, 0)
            );
        }
        return _build_panel_style(
            BattleUiTheme.PANEL_BG_DEEP(),
            BattleUiTheme.PANEL_EDGE_GLOW(),
            radius,
            2,
            new Color(0, 0, 0, 0)
        );
    }
}
