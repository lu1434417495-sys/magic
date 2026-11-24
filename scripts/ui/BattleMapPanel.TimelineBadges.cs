using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleMapPanel
{
    [Signal]
    public delegate void battle_unit_focus_requestedEventHandler(
        StringName unit_id,
        Vector2I coord
    );

    [Signal]
    public delegate void battle_unit_inspect_requestedEventHandler(
        StringName unit_id,
        Vector2I coord
    );

    private const int TIMELINE_QUEUE_ENTRY_LIMIT = 7;
    private readonly Dictionary<int, StringName> _timeline_unit_ids_by_slot = new();
    private Dictionary<int, StringName> _pending_timeline_unit_ids_by_slot = new();
    private readonly List<TextureRect> _timeline_portrait_nodes = new();
    private readonly List<TextureRect> _ally_overview_portrait_nodes = new();
    public PanelContainer ally_overview_strip;
    public VBoxContainer ally_overview_list;
    private ScrollContainer _ally_overview_scroll;

    private void _clear_timeline_portrait_bindings()
    {
        foreach (TextureRect rect in _timeline_portrait_nodes)
        {
            if (GodotObject.IsInstanceValid(rect))
                rect.Texture = null;
        }
        _timeline_portrait_nodes.Clear();
    }

    private void _clear_ally_overview_portrait_bindings()
    {
        foreach (TextureRect rect in _ally_overview_portrait_nodes)
        {
            if (GodotObject.IsInstanceValid(rect))
                rect.Texture = null;
        }
        _ally_overview_portrait_nodes.Clear();
    }

    private void ReplaceTimelineUnitIds(Dictionary<int, StringName> unitIdsBySlot)
    {
        _timeline_unit_ids_by_slot.Clear();
        if (unitIdsBySlot == null)
            return;
        foreach ((int slotIndex, StringName unitId) in unitIdsBySlot)
            _timeline_unit_ids_by_slot[slotIndex] = unitId;
    }

    private static Dictionary<int, StringName> CaptureTimelineUnitIds(BattleState battleState)
    {
        var result = new Dictionary<int, StringName>();
        if (battleState == null)
            return result;

        var readyLookup = new HashSet<StringName>();
        if (battleState.timeline?.ready_unit_ids != null)
        {
            foreach (StringName readyId in battleState.timeline.ready_unit_ids)
                readyLookup.Add(readyId);
        }

        var orderedIds = new List<StringName>();
        var seenIds = new HashSet<StringName>();
        if (
            battleState.TryGetUnitTyped(battleState.active_unit_id, out BattleUnitState activeUnit)
            && activeUnit.IsAlive()
        )
        {
            orderedIds.Add(activeUnit.unit_id);
            seenIds.Add(activeUnit.unit_id);
        }

        if (battleState.timeline?.ready_unit_ids != null)
        {
            foreach (StringName readyUnitId in battleState.timeline.ready_unit_ids)
            {
                if (
                    seenIds.Contains(readyUnitId)
                    || !battleState.TryGetUnitTyped(readyUnitId, out BattleUnitState readyUnit)
                    || !readyUnit.IsAlive()
                )
                    continue;
                orderedIds.Add(readyUnitId);
                seenIds.Add(readyUnitId);
            }
        }

        var remainingUnits = new List<BattleUnitState>();
        foreach (BattleUnitState unitState in battleState.Units())
        {
            if (unitState == null || !unitState.IsAlive() || seenIds.Contains(unitState.unit_id))
                continue;
            remainingUnits.Add(unitState);
        }
        remainingUnits.Sort((a, b) => CompareTimelineUnitCandidates(a, b, readyLookup));
        foreach (BattleUnitState unitState in remainingUnits)
            orderedIds.Add(unitState.unit_id);

        orderedIds.RemoveAll(
            id =>
                !battleState.TryGetUnitTyped(id, out BattleUnitState candidate)
                || !BattleObservationRules.IsKnownToPlayer(battleState, candidate)
        );
        int totalEntries = Mathf.Min(orderedIds.Count, TIMELINE_QUEUE_ENTRY_LIMIT);
        for (int index = 0; index < totalEntries; index++)
            result[index + 1] = orderedIds[index];
        return result;
    }

    private static int CompareTimelineUnitCandidates(
        BattleUnitState a,
        BattleUnitState b,
        HashSet<StringName> readyLookup
    )
    {
        if (a == null)
            return 1;
        if (b == null)
            return -1;
        bool aReady = readyLookup.Contains(a.unit_id);
        bool bReady = readyLookup.Contains(b.unit_id);
        if (aReady != bReady)
            return aReady ? -1 : 1;
        int aActionProgress = a.GetActionProgressTyped();
        int bActionProgress = b.GetActionProgressTyped();
        if (aActionProgress != bActionProgress)
            return bActionProgress.CompareTo(aActionProgress);
        int aCurrentAp = a.GetCurrentAp();
        int bCurrentAp = b.GetCurrentAp();
        if (aCurrentAp != bCurrentAp)
            return bCurrentAp.CompareTo(aCurrentAp);
        return string.Compare(a.unit_id.ToString(), b.unit_id.ToString(), StringComparison.Ordinal);
    }

    private void _rebuild_fate_badges(IReadOnlyList<BattleHudFateBadgeSnapshot> badges)
    {
        _clear_container(fate_badge_row);
        fate_badge_row.Visible = badges.Count > 0;
        if (badges.Count == 0)
            return;
        foreach (BattleHudFateBadgeSnapshot badge in badges)
        {
            fate_badge_row.AddChild(_create_fate_badge(badge));
        }
    }

    // 状态徽章行挂在 UnitCard 的 InfoColumn（姓名 / 角色行之下），随焦点单位快照
    // 重建。节点在代码里构建，与指令区同一约定：面板保持纯渲染层。

    private void _create_status_badge_row()
    {
        if (unit_role_label?.GetParent() is not VBoxContainer infoColumn)
            return;
        _status_badge_row = new HFlowContainer
        {
            Name = "StatusBadgeRow",
            Visible = false,
        };
        _status_badge_row.AddThemeConstantOverride("h_separation", 6);
        _status_badge_row.AddThemeConstantOverride("v_separation", 4);
        infoColumn.AddChild(_status_badge_row);
        infoColumn.MoveChild(_status_badge_row, unit_role_label.GetIndex() + 1);
    }

    private void _rebuild_status_badges(IReadOnlyList<BattleHudStatusEffectSnapshot> statuses)
    {
        if (_status_badge_row == null)
            return;
        _clear_container(_status_badge_row);
        int badgeCount = statuses?.Count ?? 0;
        _status_badge_row.Visible = badgeCount > 0;
        if (badgeCount == 0)
            return;
        var visibleStatuses = statuses.Where(status => status != null).ToArray();
        foreach (BattleHudStatusEffectSnapshot status in visibleStatuses.Take(2))
        {
            _status_badge_row.AddChild(
                _create_fate_badge(
                    new BattleHudFateBadgeSnapshot(
                        (string.IsNullOrEmpty(status.Label) ? status.StatusId : status.Label)
                            + (status.Stacks > 1 ? $"×{status.Stacks}" : ""),
                        new StringName(status.IsDebuff ? "danger" : "calm"),
                        $"{FormatStatusBadgeText(status)}\n{status.TooltipText}"
                    ),
                    compact: true
                )
            );
        }
        if (visibleStatuses.Length > 2)
        {
            _status_badge_row.AddChild(_create_fate_badge(new BattleHudFateBadgeSnapshot(
                $"+{visibleStatuses.Length - 2}", "gate",
                string.Join("\n", visibleStatuses.Skip(2).Select(status =>
                    $"{FormatStatusBadgeText(status)}\n{status.TooltipText}"))), compact: true));
        }
    }

    internal static string FormatStatusBadgeText(BattleHudStatusEffectSnapshot status)
    {
        string text = string.IsNullOrEmpty(status.Label) ? status.StatusId : status.Label;
        if (status.Stacks > 1)
            text += $"×{status.Stacks}";
        if (status.SourceContributionCount > 1)
            text += $"[{status.SourceContributionCount}源]";
        if (status.RemainingTu >= 0)
            text += $" {status.RemainingTu}TU";
        return text;
    }

    private void _rebuild_timeline_row(IReadOnlyList<BattleHudQueueEntrySnapshot> entries)
    {
        _clear_timeline_portrait_bindings();
        _clear_container(timeline_row);
        timeline_row.Visible = entries.Count > 0;
        if (entries.Count == 0)
            return;
        var occurrenceCounts = new Dictionary<(string Name, bool IsEnemy, string HpText), int>();
        foreach (BattleHudQueueEntrySnapshot entry in entries)
        {
            if (entry.IsOverflow)
            {
                timeline_row.AddChild(_create_timeline_overflow(entry));
                continue;
            }
            var occurrenceKey = (entry.Name ?? "", entry.IsEnemy, entry.HpText ?? "");
            occurrenceCounts.TryGetValue(occurrenceKey, out int occurrenceIndex);
            occurrenceCounts[occurrenceKey] = occurrenceIndex + 1;
            timeline_row.AddChild(_create_timeline_entry(entry, occurrenceIndex));
        }
    }

    private Control _create_timeline_entry(BattleHudQueueEntrySnapshot entry, int occurrenceIndex)
    {
        bool isActive = entry.IsActive;
        bool isReady = entry.IsReady;
        bool isEnemy = entry.IsEnemy;
        float hpRatio = Mathf.Clamp(entry.HpRatio, 0.0f, 1.0f);
        Color ringColor = isEnemy
            ? BattleUiTheme.TIMELINE_ENEMY_RING()
            : BattleUiTheme.TIMELINE_ALLY_RING();
        if (isActive)
            ringColor = BattleUiTheme.TIMELINE_ACTIVE_RING();

        string tooltipText = BuildTimelineTooltip(
            string.IsNullOrEmpty(entry.Name) ? "?" : entry.Name,
            entry.HpText,
            entry.ApText,
            entry.ShieldCurrent,
            entry.ShieldMax
        );
        var stack = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        stack.AddThemeConstantOverride("separation", 2);
        stack.TooltipText = tooltipText;
        if (!isReady && !isActive)
            stack.Modulate = new Color(1.0f, 1.0f, 1.0f, BattleUiTheme.TIMELINE_INACTIVE_ALPHA());

        int borderWidth = isActive ? 2 : 1;
        Color glyphColor = isActive ? BattleUiTheme.TEXT_ACCENT() : BattleUiTheme.TEXT_PRIMARY();
        Texture2D portraitTexture = _resolve_unit_portrait_texture(entry.SpriteAssetId);
        int entrySize = BattleUiTheme.TIMELINE_ENTRY_SIZE();
        var portraitButton = new Button
        {
            Name = $"TimelineEntryButton_{entry.SlotIndex}",
            CustomMinimumSize = new Vector2(entrySize, entrySize),
            Text = portraitTexture != null ? "" : (string.IsNullOrEmpty(entry.Glyph) ? "?" : entry.Glyph),
            TooltipText = tooltipText,
            FocusMode = FocusModeEnum.None,
            ClipText = true,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        (StyleBoxFlat normalStyle, StyleBoxFlat hoverStyle, StyleBoxFlat pressedStyle) =
            _get_cached_timeline_button_styles(ringColor, borderWidth);
        portraitButton.AddThemeStyleboxOverride("normal", normalStyle);
        portraitButton.AddThemeStyleboxOverride("hover", hoverStyle);
        portraitButton.AddThemeStyleboxOverride("pressed", pressedStyle);
        portraitButton.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_BODY());
        portraitButton.AddThemeColorOverride("font_color", glyphColor);
        portraitButton.AddThemeColorOverride("font_hover_color", glyphColor);
        portraitButton.AddThemeColorOverride("font_pressed_color", glyphColor);
        if (portraitTexture != null)
        {
            var clip = new Control
            {
                Name = "TimelinePortraitClip",
                ClipContents = true,
                MouseFilter = MouseFilterEnum.Ignore,
                LayoutMode = 1,
                AnchorLeft = 0.0f,
                AnchorTop = 0.0f,
                AnchorRight = 1.0f,
                AnchorBottom = 1.0f,
                OffsetLeft = borderWidth,
                OffsetTop = borderWidth,
                OffsetRight = -borderWidth,
                OffsetBottom = -borderWidth,
            };
            var portraitRect = new TextureRect
            {
                Name = "TimelinePortraitTexture",
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _configure_cropped_portrait_texture_rect(
                portraitRect,
                portraitTexture,
                squareFrame: true
            );
            _timeline_portrait_nodes.Add(portraitRect);
            clip.AddChild(portraitRect);
            portraitButton.AddChild(clip);
        }
        if (isActive)
        {
            var activeCrown = new ColorRect
            {
                Name = "ActiveCrownBar",
                MouseFilter = MouseFilterEnum.Ignore,
                LayoutMode = 1,
                AnchorLeft = 0.0f,
                AnchorRight = 1.0f,
                AnchorTop = 0.0f,
                AnchorBottom = 0.0f,
                OffsetLeft = 1.0f,
                OffsetRight = -1.0f,
                OffsetTop = 1.0f,
                OffsetBottom = 3.0f,
                Color = BattleUiTheme.TIMELINE_ACTIVE_RING(),
            };
            portraitButton.AddChild(activeCrown);
        }
        portraitButton.Pressed += () => _on_timeline_entry_pressed(entry, occurrenceIndex);
        portraitButton.GuiInput += @event =>
        {
            if (
                @event is InputEventMouseButton
                {
                    Pressed: true,
                    ButtonIndex: MouseButton.Right,
                }
            )
            {
                _on_timeline_entry_right_clicked(entry, occurrenceIndex);
                portraitButton.AcceptEvent();
            }
        };
        stack.AddChild(portraitButton);

        var hpBand = new Control
        {
            CustomMinimumSize = new Vector2(
                BattleUiTheme.TIMELINE_ENTRY_SIZE(),
                BattleUiTheme.TIMELINE_HP_BAND_HEIGHT()
            ),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        stack.AddChild(hpBand);

        var hpBg = new ColorRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            Color = BattleUiTheme.PANEL_BG_DEEP(),
        };
        hpBand.AddChild(hpBg);

        var hpFill = new ColorRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = hpRatio,
            AnchorBottom = 1.0f,
            Color = !isEnemy ? BattleUiTheme.RESOURCE_HP() : BattleUiTheme.TIMELINE_ENEMY_RING(),
        };
        hpBand.AddChild(hpFill);

        if (entry.ShieldCurrent > 0)
        {
            float shieldFrac = Mathf.Clamp(
                entry.ShieldCurrent / (float)Mathf.Max(entry.ShieldMax, entry.ShieldCurrent),
                0.15f,
                1.0f
            );
            float shieldLeft = hpRatio + shieldFrac <= 1.0f
                ? hpRatio
                : Mathf.Max(1.0f - shieldFrac, 0.0f);
            var shieldFill = new ColorRect
            {
                Name = "TimelineShieldFill",
                MouseFilter = MouseFilterEnum.Ignore,
                AnchorLeft = shieldLeft,
                AnchorTop = 0.0f,
                AnchorRight = Mathf.Clamp(shieldLeft + shieldFrac, shieldLeft, 1.0f),
                AnchorBottom = 1.0f,
                Color = SHIELD_BAR_FILL,
            };
            hpBand.AddChild(shieldFill);
        }
        return stack;
    }

    private void _on_timeline_entry_pressed(BattleHudQueueEntrySnapshot entry, int occurrenceIndex)
    {
        if (TryResolveTimelineEntryTarget(entry, occurrenceIndex, out StringName unitId, out Vector2I coord))
        {
            if (coord.X >= 0 && coord.Y >= 0)
                CenterBattleCameraOnCoord(coord, preserveZoom: true, instant: false);
            EmitSignal(SignalName.battle_unit_focus_requested, unitId, coord);
        }
    }

    private void _on_timeline_entry_right_clicked(
        BattleHudQueueEntrySnapshot entry,
        int occurrenceIndex
    )
    {
        if (TryResolveTimelineEntryTarget(entry, occurrenceIndex, out StringName unitId, out Vector2I coord))
            EmitSignal(SignalName.battle_unit_inspect_requested, unitId, coord);
    }

    private bool TryResolveTimelineEntryTarget(
        BattleHudQueueEntrySnapshot entry,
        int occurrenceIndex,
        out StringName unitId,
        out Vector2I coord
    )
    {
        unitId = entry?.UnitId ?? new StringName("");
        coord = entry?.Coord ?? new Vector2I(-1, -1);
        if (entry == null)
            return false;

        if (coord.X >= 0 && coord.Y >= 0 && !StringNameIsEmpty(unitId))
            return true;

        BattleBoardRenderSnapshot snapshot = _battle_board?._pending_snapshot;
        if (snapshot != null)
        {
            if (
                !StringNameIsEmpty(unitId)
                && snapshot.GetUnit(unitId) is { IsAlive: true } directUnit
                && snapshot.ContainsCell(directUnit.AnchorCoord)
            )
            {
                coord = directUnit.AnchorCoord;
                return true;
            }
            if (
                _timeline_unit_ids_by_slot.TryGetValue(entry.SlotIndex, out StringName mappedUnitId)
                && snapshot.GetUnit(mappedUnitId) is { IsAlive: true } mappedUnit
                && snapshot.ContainsCell(mappedUnit.AnchorCoord)
            )
            {
                unitId = mappedUnit.UnitId;
                coord = mappedUnit.AnchorCoord;
                return true;
            }
        }

        if (TryResolveTimelineEntryCoord(entry, occurrenceIndex, out Vector2I resolvedCoord))
        {
            coord = resolvedCoord;
            if (StringNameIsEmpty(unitId) && _timeline_unit_ids_by_slot.TryGetValue(entry.SlotIndex, out StringName fallbackId))
                unitId = fallbackId;
            return true;
        }
        return !StringNameIsEmpty(unitId) || (coord.X >= 0 && coord.Y >= 0);
    }

    private bool TryResolveTimelineEntryCoord(
        BattleHudQueueEntrySnapshot entry,
        int occurrenceIndex,
        out Vector2I coord
    )
    {
        coord = new Vector2I(-1, -1);
        if (entry == null)
            return false;
        if (entry.Coord.X >= 0 && entry.Coord.Y >= 0)
        {
            coord = entry.Coord;
            return true;
        }
        BattleBoardRenderSnapshot snapshot = _battle_board?._pending_snapshot;
        if (snapshot == null)
            return false;

        if (
            _timeline_unit_ids_by_slot.TryGetValue(entry.SlotIndex, out StringName mappedUnitId)
            && snapshot.GetUnit(mappedUnitId) is { IsAlive: true } mappedUnit
            && snapshot.ContainsCell(mappedUnit.AnchorCoord)
        )
        {
            coord = mappedUnit.AnchorCoord;
            return true;
        }

        if (
            entry.IsActive
            && !StringNameIsEmpty(snapshot.ActiveUnitId)
            && snapshot.GetUnit(snapshot.ActiveUnitId) is { IsAlive: true } activeUnit
            && snapshot.ContainsCell(activeUnit.AnchorCoord)
        )
        {
            coord = activeUnit.AnchorCoord;
            return true;
        }

        var exactMatches = new List<BattleBoardUnitSnapshot>();
        var nameMatches = new List<BattleBoardUnitSnapshot>();
        foreach (BattleBoardUnitSnapshot unit in snapshot.Units.Values)
        {
            if (unit == null || !unit.IsAlive || !snapshot.ContainsCell(unit.AnchorCoord))
                continue;
            bool unitIsEnemy = !snapshot.AllyUnitIds.Contains(unit.UnitId);
            if (unitIsEnemy != entry.IsEnemy)
                continue;
            if (!string.Equals(unit.DisplayName, entry.Name, StringComparison.Ordinal))
                continue;
            nameMatches.Add(unit);
            string unitHpText = $"HP {unit.CurrentHp}/{unit.MaxHp}";
            if (string.Equals(unitHpText, entry.HpText, StringComparison.Ordinal))
                exactMatches.Add(unit);
        }

        List<BattleBoardUnitSnapshot> candidates = exactMatches.Count > 0 ? exactMatches : nameMatches;
        if (candidates.Count == 0)
            return false;
        int pickedIndex = Mathf.Clamp(occurrenceIndex, 0, candidates.Count - 1);
        coord = candidates[pickedIndex].AnchorCoord;
        return true;
    }

    internal static string BuildTimelineTooltipForTest(string name, int hp, int ap) =>
        BuildTimelineTooltip(name, hp.ToString(), ap.ToString());

    private static string BuildTimelineTooltip(
        string name,
        string hpText,
        string apText,
        int shieldCurrent = 0,
        int shieldMax = 0
    )
    {
        if (shieldCurrent > 0)
            return $"{name}\n{hpText} · 护盾 {shieldCurrent}/{Mathf.Max(shieldMax, shieldCurrent)}\n{apText}";
        return $"{name}\n{hpText}\n{apText}";
    }

    internal void EnsureAllyOverviewStrip()
    {
        if (ally_overview_strip != null)
            return;
        Control hudRoot = GetNodeOrNull<Control>("%HudRoot");
        if (hudRoot == null)
            return;

        ally_overview_strip = new PanelContainer
        {
            Name = "AllyOverviewStrip",
            Visible = false,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = 12.0f,
            OffsetTop = 94.0f,
            OffsetRight = 186.0f,
            OffsetBottom = 140.0f,
            MouseFilter = MouseFilterEnum.Stop,
        };
        StyleBoxFlat stripStyle = _build_panel_style(
            BattleUiTheme.PANEL_BG_ALT(),
            BattleUiTheme.PANEL_EDGE_SOFT(),
            BattleUiTheme.PANEL_RADIUS_SMALL(),
            BattleUiTheme.PANEL_BORDER(),
            new Color(0, 0, 0, 0),
            6
        );
        ally_overview_strip.AddThemeStyleboxOverride("panel", stripStyle);

        var outerBox = new VBoxContainer { Name = "AllyOverviewBox" };
        outerBox.AddThemeConstantOverride("separation", 4);
        ally_overview_strip.AddChild(outerBox);

        var titleLabel = new Label
        {
            Name = "AllyOverviewTitle",
            Text = "友方总览",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        titleLabel.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_SECONDARY());
        outerBox.AddChild(titleLabel);

        _ally_overview_scroll = new ScrollContainer
        {
            Name = "AllyOverviewScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        outerBox.AddChild(_ally_overview_scroll);

        ally_overview_list = new VBoxContainer
        {
            Name = "AllyOverviewList",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        ally_overview_list.AddThemeConstantOverride("separation", 4);
        _ally_overview_scroll.AddChild(ally_overview_list);

        hudRoot.AddChild(ally_overview_strip);
    }

    internal void RefreshAllyOverviewStrip(
        IReadOnlyList<BattleHudAllyOverviewEntrySnapshot> entries
    )
    {
        EnsureAllyOverviewStrip();
        if (ally_overview_strip == null || ally_overview_list == null)
            return;
        _clear_ally_overview_portrait_bindings();
        _clear_container(ally_overview_list);
        if (entries == null || entries.Count == 0)
        {
            ally_overview_strip.Visible = false;
            return;
        }
        foreach (BattleHudAllyOverviewEntrySnapshot entry in entries)
        {
            if (entry == null)
                continue;
            ally_overview_list.AddChild(_create_ally_overview_entry(entry));
        }
        float desiredHeight = Mathf.Min(entries.Count * 42.0f + 32.0f, 268.0f);
        float topY = Mathf.Max(GetTopBarBottomY() + 6.0f, 94.0f);
        ally_overview_strip.OffsetTop = topY;
        ally_overview_strip.OffsetBottom = topY + desiredHeight;
        ally_overview_strip.Visible = ally_overview_list.GetChildCount() > 0;
    }

    private Control _create_ally_overview_entry(BattleHudAllyOverviewEntrySnapshot entry)
    {
        Color borderColor = !entry.IsAlive
            ? BattleUiTheme.PANEL_EDGE_SOFT()
            : entry.IsActive
                ? BattleUiTheme.TIMELINE_ACTIVE_RING()
                : entry.IsReady
                    ? BattleUiTheme.TIMELINE_ALLY_RING()
                    : BattleUiTheme.PANEL_EDGE_SOFT();
        int borderWidth = entry.IsActive ? 2 : 1;

        var card = new PanelContainer
        {
            Name = $"AllyOverviewEntry_{entry.UnitId}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(154, 32),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        StyleBoxFlat cardStyle = _build_panel_style(
            BattleUiTheme.PANEL_BG_DEEP(),
            borderColor,
            BattleUiTheme.PANEL_RADIUS_TINY(),
            borderWidth,
            new Color(0, 0, 0, 0),
            4
        );
        card.AddThemeStyleboxOverride("panel", cardStyle);
        if (!entry.IsAlive)
            card.Modulate = new Color(0.68f, 0.68f, 0.72f, 0.65f);

        int hpMax = Mathf.Max(entry.HpMax, 1);
        int hpCurrent = Mathf.Clamp(entry.HpCurrent, 0, hpMax);
        string shieldTooltip = entry.ShieldCurrent > 0
            ? $" · 护盾 {entry.ShieldCurrent}/{Mathf.Max(entry.ShieldMax, entry.ShieldCurrent)}"
            : "";
        string statusTooltip = !string.IsNullOrEmpty(entry.StatusSummary)
            ? $"\n状态：{entry.StatusSummary}"
            : "";
        card.TooltipText =
            $"{entry.Name}\nHP {hpCurrent}/{hpMax}{shieldTooltip}\nAP {entry.ApCurrent}/{Mathf.Max(entry.ApMax, 1)} · 移动 {entry.MoveCurrent}/{Mathf.Max(entry.MoveMax, 0)}{statusTooltip}\n左键聚焦 · 右键查看人物信息";

        var outerRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        outerRow.AddThemeConstantOverride("separation", 6);
        card.AddChild(outerRow);

        Texture2D allyPortrait = _resolve_unit_portrait_texture(entry.SpriteAssetId);
        if (allyPortrait != null)
        {
            var thumbClip = new Control
            {
                Name = "AllyPortraitClip",
                CustomMinimumSize = new Vector2(24, 24),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                ClipContents = true,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            var thumbRect = new TextureRect
            {
                Name = "AllyPortraitTexture",
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _configure_cropped_portrait_texture_rect(thumbRect, allyPortrait, squareFrame: true);
            _ally_overview_portrait_nodes.Add(thumbRect);
            thumbClip.AddChild(thumbRect);
            outerRow.AddChild(thumbClip);
        }

        var layout = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        layout.AddThemeConstantOverride("separation", 2);
        outerRow.AddChild(layout);

        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        header.AddThemeConstantOverride("separation", 4);
        layout.AddChild(header);

        var nameLabel = new Label
        {
            Name = "AllyNameLabel",
            Text = string.IsNullOrEmpty(entry.Name) ? entry.UnitId.ToString() : entry.Name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        nameLabel.AddThemeColorOverride(
            "font_color",
            !entry.IsAlive
                ? BattleUiTheme.TEXT_MUTED()
                : entry.IsActive
                    ? BattleUiTheme.TEXT_ACCENT()
                    : BattleUiTheme.TEXT_PRIMARY()
        );
        header.AddChild(nameLabel);

        var apLabel = new Label
        {
            Name = "AllyApLabel",
            Text = entry.IsAlive ? $"AP {entry.ApCurrent}/{Mathf.Max(entry.ApMax, 1)}" : "倒下",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        apLabel.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        apLabel.AddThemeColorOverride(
            "font_color",
            entry.IsAlive ? BattleUiTheme.AP_DOT_FILL() : BattleUiTheme.FATE_DANGER()
        );
        header.AddChild(apLabel);

        if (entry.IsAlive && !string.IsNullOrEmpty(entry.StatusSummary))
        {
            var statusLabel = new Label
            {
                Name = "AllyStatusLabel",
                Text = entry.StatusSummary,
                CustomMinimumSize = new Vector2(0, 0),
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            statusLabel.AddThemeFontSizeOverride("font_size", 9);
            statusLabel.AddThemeColorOverride("font_color", BattleUiTheme.FATE_GATE());
            layout.AddChild(statusLabel);
        }

        var hpTrack = new Control
        {
            Name = "AllyHpTrack",
            CustomMinimumSize = new Vector2(0, 5),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        layout.AddChild(hpTrack);

        var hpTrackBg = new ColorRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            Color = BattleUiTheme.PANEL_BG(),
        };
        hpTrack.AddChild(hpTrackBg);

        float hpRatio = Mathf.Clamp(hpCurrent / (float)hpMax, 0.0f, 1.0f);
        var hpTrackFill = new ColorRect
        {
            Name = "AllyHpFill",
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = hpRatio,
            AnchorBottom = 1.0f,
            Color = entry.IsAlive ? BattleUiTheme.RESOURCE_HP() : BattleUiTheme.TEXT_MUTED(),
        };
        hpTrack.AddChild(hpTrackFill);

        if (entry.IsAlive && entry.ShieldCurrent > 0)
        {
            float shieldFrac = Mathf.Clamp(
                entry.ShieldCurrent / (float)Mathf.Max(hpMax, entry.ShieldMax),
                0.10f,
                1.0f
            );
            float shieldLeft = hpRatio + shieldFrac <= 1.0f
                ? hpRatio
                : Mathf.Max(1.0f - shieldFrac, 0.0f);
            var shieldFill = new ColorRect
            {
                Name = "AllyShieldFill",
                MouseFilter = MouseFilterEnum.Ignore,
                AnchorLeft = shieldLeft,
                AnchorTop = 0.0f,
                AnchorRight = Mathf.Clamp(shieldLeft + shieldFrac, shieldLeft, 1.0f),
                AnchorBottom = 1.0f,
                Color = SHIELD_BAR_FILL,
            };
            hpTrack.AddChild(shieldFill);
        }

        card.GuiInput += @event =>
        {
            if (@event is not InputEventMouseButton { Pressed: true } mouseButton)
                return;
            if (mouseButton.ButtonIndex == MouseButton.Left)
            {
                if (entry.Coord.X >= 0 && entry.Coord.Y >= 0)
                    CenterBattleCameraOnCoord(entry.Coord, preserveZoom: true, instant: false);
                EmitSignal(SignalName.battle_unit_focus_requested, entry.UnitId, entry.Coord);
                card.AcceptEvent();
            }
            else if (mouseButton.ButtonIndex == MouseButton.Right)
            {
                EmitSignal(SignalName.battle_unit_inspect_requested, entry.UnitId, entry.Coord);
                card.AcceptEvent();
            }
        };
        return card;
    }

    private Control _create_timeline_overflow(BattleHudQueueEntrySnapshot entry)
    {
        var chip = new PanelContainer
        {
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(0, BattleUiTheme.TIMELINE_ENTRY_SIZE()),
        };
        StyleBoxFlat chipStyle = _build_panel_style(
            BattleUiTheme.CHIP_BG(),
            BattleUiTheme.PANEL_EDGE_SOFT(),
            BattleUiTheme.PANEL_RADIUS_SMALL(),
            BattleUiTheme.PANEL_BORDER(),
            new Color(0, 0, 0, 0)
        );
        chipStyle.ContentMarginLeft = 6;
        chipStyle.ContentMarginRight = 6;
        chip.AddThemeStyleboxOverride("panel", chipStyle);

        var label = new Label
        {
            Text = string.IsNullOrEmpty(entry?.OverflowText) ? "+" : entry.OverflowText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_CAPTION());
        label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_SECONDARY());
        chip.AddChild(label);
        return chip;
    }

    private (StyleBoxFlat Normal, StyleBoxFlat Hover, StyleBoxFlat Pressed)
        _get_cached_timeline_button_styles(Color ringColor, int borderWidth)
    {
        var key = (ringColor, borderWidth);
        if (_cached_timeline_button_styles.TryGetValue(key, out var cached))
            return cached;
        var built = (
            Normal: _build_panel_style(
                BattleUiTheme.PANEL_BG_DEEP(),
                ringColor,
                BattleUiTheme.PANEL_RADIUS_TINY(),
                borderWidth,
                new Color(0, 0, 0, 0)
            ),
            Hover: _build_panel_style(
                BattleUiTheme.PANEL_BG_DEEP().Lightened(0.14f),
                ringColor.Lightened(0.16f),
                BattleUiTheme.PANEL_RADIUS_TINY(),
                borderWidth,
                new Color(0, 0, 0, 0)
            ),
            Pressed: _build_panel_style(
                BattleUiTheme.PANEL_BG_DEEP().Darkened(0.08f),
                ringColor,
                BattleUiTheme.PANEL_RADIUS_TINY(),
                borderWidth,
                new Color(0, 0, 0, 0)
            )
        );
        _cached_timeline_button_styles[key] = built;
        return built;
    }

    private Control _create_fate_badge(BattleHudFateBadgeSnapshot badge, bool compact = false)
    {
        var panel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            TooltipText = badge?.TooltipText ?? "",
        };
        panel.AddThemeStyleboxOverride(
            "panel",
            _build_fate_badge_style(badge?.Tone ?? new StringName("gate"))
        );

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", compact ? 6 : 10);
        margin.AddThemeConstantOverride("margin_top", compact ? 2 : 4);
        margin.AddThemeConstantOverride("margin_right", compact ? 6 : 10);
        margin.AddThemeConstantOverride("margin_bottom", compact ? 2 : 4);
        panel.AddChild(margin);

        var label = new Label
        {
            Text = badge?.Text ?? "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", BattleUiTheme.FONT_LABEL());
        label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        margin.AddChild(label);
        return panel;
    }

    private StyleBoxFlat _build_fate_badge_style(StringName tone)
    {
        StringName key = tone ?? new StringName("gate");
        if (_cached_fate_badge_styles.TryGetValue(key, out StyleBoxFlat cached))
            return cached;
        Color accent = BattleUiTheme.FateColor(key);
        Color tintedBg = BattleUiTheme.CHIP_BG().Lerp(accent, 0.18f);
        StyleBoxFlat style = _build_button_style(tintedBg, accent, 999, 1);
        _cached_fate_badge_styles[key] = style;
        return style;
    }
}
