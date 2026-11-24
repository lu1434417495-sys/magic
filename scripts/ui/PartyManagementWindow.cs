using System;
using System.Collections;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

[GlobalClass]
public partial class PartyManagementWindow : ModalWindowShell
{
    [Signal]
    public delegate void leader_change_requestedEventHandler(StringName member_id);

    [Signal]
    public delegate void roster_change_requestedEventHandler(
        GStringNameArray active_member_ids,
        GStringNameArray reserve_member_ids
    );

    [Signal]
    public delegate void warehouse_requestedEventHandler();

    [Signal]
    public delegate void contingency_setup_requestedEventHandler(StringName member_id);

    [Signal]
    public delegate void promotion_requestedEventHandler(StringName member_id);

    [Signal]
    public delegate void unequip_requestedEventHandler(StringName member_id, StringName slot_id);

    [Signal]
    public delegate void closedEventHandler();

    private const float PanelViewportRatio = 0.82f;
    private static readonly Vector2 MinPanelSize = new(860.0f, 540.0f);
    private static readonly Vector2 ViewportSafeMargin = new(48.0f, 30.0f);
    private const int ContentMargin = 24;
    private const int ContentMarginVertical = 22;

    public ColorRect shade;
    public Control panel;
    public MarginContainer content_margin;
    public Label title_label;
    public Label meta_label;
    public ItemList active_list;
    public ItemList reserve_list;
    private Label _reserve_empty_label;
    public Control lists_column;
    public Button set_leader_button;
    public Control controls_column;
    public Button move_to_active_button;
    public Button move_to_reserve_button;
    public Button warehouse_button;
    public Button contingency_setup_button;
    public Button promotion_button;
    public RichTextLabel overview_label;
    public RichTextLabel attributes_label;
    public RichTextLabel equipment_label;
    public RichTextLabel skills_label;
    public RichTextLabel professions_label;
    public RichTextLabel race_label;
    public RichTextLabel traits_label;
    public RichTextLabel achievements_label;
    private TabContainer _details_tabs;
    private StringName _displayed_member_id = "";
    private ProgressionIdentityCatalogData _identity_catalog = new();
    public Label status_label;
    public Button close_button;

    private PartyManagementViewData _partyView;
    private IReadOnlyDictionary<StringName, AchievementDefinition> _achievement_defs =
        new Dictionary<StringName, AchievementDefinition>();
    private IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions =
        new Dictionary<StringName, ItemDefinition>();
    private IReadOnlyDictionary<StringName, SkillDefinition> _skill_definitions =
        new Dictionary<StringName, SkillDefinition>();
    private IReadOnlyDictionary<StringName, ProfessionDefinition> _profession_defs =
        new Dictionary<StringName, ProfessionDefinition>();
    private IReadOnlyDictionary<StringName, TraitDefinition> _trait_defs =
        new Dictionary<StringName, TraitDefinition>();
    public StringName _leader_member_id = "";
    public StringName _main_character_member_id = "";
    public StringName _selected_member_id = "";

    private readonly Dictionary<StringName, PartyMemberState> _memberStates = new();
    private readonly List<StringName> _activeMemberIds = new();
    private readonly List<StringName> _reserveMemberIds = new();
    private readonly List<StringName> _activeListMemberIds = new();
    private readonly List<StringName> _reserveListMemberIds = new();

    public override void _Ready()
    {
        shade = GetNode<ColorRect>("Shade");
        panel = GetNode<Control>("%Panel");
        content_margin = GetNode<MarginContainer>("%MarginContainer");
        title_label = GetNode<Label>("%TitleLabel");
        meta_label = GetNode<Label>("%MetaLabel");
        active_list = GetNode<ItemList>("%ActiveList");
        reserve_list = GetNode<ItemList>("%ReserveList");
        _reserve_empty_label = new Label { Text = "暂无替补成员", Name = "ReserveEmptyLabel" };
        reserve_list.GetParent().AddChild(_reserve_empty_label);
        UiListTheme.Apply(active_list);
        UiListTheme.Apply(reserve_list);
        lists_column = GetNode<Control>("%Lists");
        set_leader_button = GetNode<Button>("%SetLeaderButton");
        controls_column = GetNode<Control>("%Controls");
        move_to_active_button = GetNode<Button>("%MoveToActiveButton");
        move_to_reserve_button = GetNode<Button>("%MoveToReserveButton");
        warehouse_button = GetNode<Button>("%WarehouseButton");
        contingency_setup_button = GetNode<Button>("%ContingencySetupButton");
        promotion_button = new Button { Name = "PromotionButton", Text = "职业晋升（G）" };
        controls_column.AddChild(promotion_button);
        promotion_button.Pressed += () => EmitSignal(SignalName.promotion_requested, _selected_member_id);
        overview_label = GetNode<RichTextLabel>("%OverviewLabel");
        attributes_label = GetNode<RichTextLabel>("%AttributesLabel");
        equipment_label = GetNode<RichTextLabel>("%EquipmentLabel");
        equipment_label.MetaUnderlined = false;
        equipment_label.MetaClicked += _on_equipment_meta_clicked;
        skills_label = GetNode<RichTextLabel>("%SkillsLabel");
        professions_label = GetNode<RichTextLabel>("%ProfessionsLabel");
        race_label = GetNode<RichTextLabel>("%RaceLabel");
        traits_label = GetNode<RichTextLabel>("%TraitsLabel");
        achievements_label = GetNode<RichTextLabel>("%AchievementsLabel");
        _details_tabs = GetNode<TabContainer>("%DetailsTabs");
        SetupExplorationTab();
        status_label = GetNode<Label>("%StatusLabel");
        close_button = GetNode<Button>("%CloseButton");

        HideWindow();
        Resized += _update_responsive_layout;
        _update_responsive_layout();
        close_button.Pressed += _close_window;
        active_list.ItemSelected += index => _on_active_item_selected((int)index);
        reserve_list.ItemSelected += index => _on_reserve_item_selected((int)index);
        set_leader_button.Pressed += _on_set_leader_button_pressed;
        move_to_active_button.Pressed += _on_move_to_active_button_pressed;
        move_to_reserve_button.Pressed += _on_move_to_reserve_button_pressed;
        warehouse_button.Pressed += _on_warehouse_button_pressed;
        contingency_setup_button.Pressed += _on_contingency_setup_button_pressed;
        base._Ready();
    }

    public override void _ExitTree()
    {
        if (equipment_label != null)
            equipment_label.MetaClicked -= _on_equipment_meta_clicked;
        base._ExitTree();
    }

    protected override void _on_modal_close_requested() => _close_window();

    internal void ShowParty(PartyManagementViewData partyView, StringName selectedMemberId = default)
    {
        CapturePartyView(partyView);
        if (_resolve_member_state(selectedMemberId) != null
            && (_activeMemberIds.Contains(selectedMemberId) || _reserveMemberIds.Contains(selectedMemberId)))
            _selected_member_id = selectedMemberId;
        Visible = true;
        _update_responsive_layout();
        title_label.Text = "人物管理";
        meta_label.Text =
            $"查看人物档案、种族、职业、技能、装备、特性和成就；上阵人数上限 {PartyRosterRules.MaxActiveMemberCount}，主角必须保持上阵。";
        RefreshView();
    }

    public void SetAchievementDefs(
        IReadOnlyDictionary<StringName, AchievementDefinition> achievement_defs
    )
    {
        _achievement_defs =
            achievement_defs ?? new Dictionary<StringName, AchievementDefinition>();
        if (Visible)
            RefreshView();
    }

    public void SetItemDefs(
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        _itemDefinitions =
            itemDefinitions ?? new Dictionary<StringName, ItemDefinition>();
        if (Visible)
            RefreshView();
    }

    public void SetSkillDefinitions(
        IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions
    )
    {
        _skill_definitions =
            skill_definitions ?? new Dictionary<StringName, SkillDefinition>();
        if (Visible)
            RefreshView();
    }

    public void SetProfessionDefs(
        IReadOnlyDictionary<StringName, ProfessionDefinition> profession_defs
    )
    {
        _profession_defs = profession_defs ?? new Dictionary<StringName, ProfessionDefinition>();
        if (Visible)
            RefreshView();
    }

    public void SetTraitDefs(IReadOnlyDictionary<StringName, TraitDefinition> trait_defs)
    {
        _trait_defs = trait_defs ?? new Dictionary<StringName, TraitDefinition>();
        if (Visible)
            RefreshView();
    }

    internal void SetPartyView(PartyManagementViewData partyView)
    {
        CapturePartyView(partyView);
        if (Visible)
            RefreshView();
    }

    public void RefreshView()
    {
        _rebuild_lists();
        _restore_selection();
        _refresh_controls();
        _refresh_details();
    }

    public StringName GetSelectedMemberId() => _selected_member_id;

    public bool SelectMember(StringName member_id)
    {
        PartyMemberState memberState = _resolve_member_state(member_id);
        if (memberState == null)
            return false;
        if (_selected_member_id == member_id
            && (_activeMemberIds.Contains(member_id) || _reserveMemberIds.Contains(member_id)))
            return true;

        if (_activeMemberIds.Contains(member_id))
            _select_active_member_id(member_id);
        else if (_reserveMemberIds.Contains(member_id))
            _select_reserve_member_id(member_id);
        else
            return false;

        _refresh_controls();
        _refresh_details();
        return true;
    }

    public void HideWindow()
    {
        Visible = false;
        _partyView = null;
        _memberStates.Clear();
        _leader_member_id = "";
        _main_character_member_id = "";
        _activeMemberIds.Clear();
        _reserveMemberIds.Clear();
        _selected_member_id = "";
        _displayed_member_id = "";
        if (_details_tabs != null)
            _details_tabs.CurrentTab = 0;
        active_list?.Clear();
        reserve_list?.Clear();
        _activeListMemberIds.Clear();
        _reserveListMemberIds.Clear();
        _clear_detail_labels();
        if (status_label != null)
            status_label.Text = "";
        if (contingency_setup_button != null)
            contingency_setup_button.Disabled = true;
    }

    public void _update_responsive_layout()
    {
        if (panel == null || content_margin == null)
            return;

        Vector2 viewportSize = Size;
        if (viewportSize.X <= 0.0f || viewportSize.Y <= 0.0f)
            viewportSize = GetViewportRect().Size;
        if (viewportSize.X <= 0.0f || viewportSize.Y <= 0.0f)
            return;

        Vector2 availableSize = new(
            Mathf.Max(viewportSize.X - ViewportSafeMargin.X * 2.0f, 320.0f),
            Mathf.Max(viewportSize.Y - ViewportSafeMargin.Y * 2.0f, 320.0f)
        );
        Vector2 preferredSize = (viewportSize * PanelViewportRatio).Min(new Vector2(1360, 850));
        Vector2 panelSize = new(
            Mathf.Clamp(
                preferredSize.X,
                Mathf.Min(MinPanelSize.X, availableSize.X),
                availableSize.X
            ),
            Mathf.Clamp(
                preferredSize.Y,
                Mathf.Min(MinPanelSize.Y, availableSize.Y),
                availableSize.Y
            )
        );
        panel.CustomMinimumSize = panelSize;

        content_margin.AddThemeConstantOverride("margin_left", ContentMargin);
        content_margin.AddThemeConstantOverride("margin_top", ContentMarginVertical);
        content_margin.AddThemeConstantOverride("margin_right", ContentMargin);
        content_margin.AddThemeConstantOverride("margin_bottom", ContentMarginVertical);

        float contentWidth = Mathf.Max(panelSize.X - ContentMargin * 2.0f, 320.0f);
        float listWidth = Mathf.Clamp(contentWidth * 0.24f, 200.0f, 300.0f);
        float controlsWidth = Mathf.Clamp(contentWidth * 0.14f, 112.0f, 136.0f);
        if (contentWidth < 760.0f)
        {
            listWidth = 190.0f;
            controlsWidth = 110.0f;
        }
        lists_column.CustomMinimumSize = new Vector2(listWidth, lists_column.CustomMinimumSize.Y);
        controls_column.CustomMinimumSize = new Vector2(
            controlsWidth,
            controls_column.CustomMinimumSize.Y
        );
        foreach (
            Button button in new[]
            {
                set_leader_button,
                move_to_active_button,
                move_to_reserve_button,
                warehouse_button,
                contingency_setup_button,
            }
        )
        {
            if (button != null)
                button.CustomMinimumSize = new Vector2(controlsWidth, button.CustomMinimumSize.Y);
        }

        float textHeight = Mathf.Max(panelSize.Y - ContentMarginVertical * 2.0f - 136.0f, 300.0f);
        overview_label.CustomMinimumSize = new Vector2(
            overview_label.CustomMinimumSize.X,
            0
        );
        foreach (
            RichTextLabel label in new[]
            {
                attributes_label,
                race_label,
                traits_label,
                achievements_label,
                equipment_label,
                skills_label,
                professions_label,
            }
        )
        {
            if (label != null)
                label.CustomMinimumSize = new Vector2(label.CustomMinimumSize.X, 0);
        }
        active_list.CustomMinimumSize = new Vector2(
            active_list.CustomMinimumSize.X,
            Mathf.Max(140.0f, textHeight * 0.48f)
        );
        reserve_list.CustomMinimumSize = new Vector2(
            reserve_list.CustomMinimumSize.X,
            Mathf.Max(122.0f, textHeight * 0.42f)
        );
    }

    private PartyManagementMemberView GetMemberView(StringName memberId) =>
        _partyView != null && _partyView.Members.TryGetValue(memberId, out var view) ? view : null;

    private void CapturePartyView(PartyManagementViewData view)
    {
        _partyView = view;
        _memberStates.Clear();
        _activeMemberIds.Clear();
        _reserveMemberIds.Clear();
        _leader_member_id = view?.LeaderMemberId ?? new StringName("");
        _main_character_member_id = view?.MainCharacterMemberId ?? new StringName("");
        if (view == null)
            return;
        _activeMemberIds.AddRange(view.ActiveMemberIds);
        _reserveMemberIds.AddRange(view.ReserveMemberIds);
        foreach (var entry in view.Members)
            _memberStates[entry.Key] = entry.Value.DetachedMember;
    }

    private void _rebuild_lists()
    {
        _refresh_member_list(active_list, _activeMemberIds, _activeListMemberIds, true);
        _refresh_member_list(reserve_list, _reserveMemberIds, _reserveListMemberIds, false);
        bool hasReserve = _reserveListMemberIds.Count > 0;
        reserve_list.Visible = hasReserve;
        _reserve_empty_label.Visible = !hasReserve;
        reserve_list.GetParent<Control>().SizeFlagsVertical = hasReserve ? SizeFlags.ExpandFill : SizeFlags.Fill;
    }

    private void _refresh_member_list(ItemList list, List<StringName> memberIds,
        List<StringName> displayedIds, bool showLeader)
    {
        int visibleCount = 0;
        bool topologyChanged = false;
        foreach (StringName memberId in memberIds)
        {
            if (_resolve_member_state(memberId) == null)
                continue;
            if (visibleCount >= displayedIds.Count || displayedIds[visibleCount] != memberId)
                topologyChanged = true;
            visibleCount++;
        }
        topologyChanged |= visibleCount != displayedIds.Count || list.ItemCount != visibleCount;
        double scrollValue = list.GetVScrollBar().Value;
        if (topologyChanged)
        {
            list.Clear();
            displayedIds.Clear();
        }
        int index = 0;
        foreach (StringName memberId in memberIds)
        {
            PartyMemberState member = _resolve_member_state(memberId);
            if (member == null)
                continue;
            string label = $"{(showLeader && memberId == _leader_member_id ? "队长 · " : "")}{_build_member_list_label(member)}";
            if (topologyChanged)
            {
                list.AddItem(label);
                displayedIds.Add(memberId);
            }
            else if (list.GetItemText(index) != label)
                list.SetItemText(index, label);
            index++;
        }
        if (topologyChanged)
            list.GetVScrollBar().Value = scrollValue;
    }

    private static string _build_member_list_label(PartyMemberState memberState)
    {
        return $"{memberState.display_name}  |  HP {memberState.current_hp}  MP {memberState.current_mp}";
    }

    private void _restore_selection()
    {
        if (!_activeListMemberIds.Contains(_selected_member_id)
            && !_reserveListMemberIds.Contains(_selected_member_id))
        {
            _selected_member_id = "";
            active_list.DeselectAll();
            reserve_list.DeselectAll();
            if (_activeListMemberIds.Count > 0)
                _select_active_member_id(_activeListMemberIds[0]);
            else if (_reserveListMemberIds.Count > 0)
                _select_reserve_member_id(_reserveListMemberIds[0]);
            return;
        }

        if (_activeMemberIds.Contains(_selected_member_id))
            _select_active_member_id(_selected_member_id);
        else if (_reserveMemberIds.Contains(_selected_member_id))
            _select_reserve_member_id(_selected_member_id);
    }

    private void _refresh_controls()
    {
        bool hasSelection = _selected_member_id != (StringName)"";
        bool canSetLeader = hasSelection && _activeMemberIds.Contains(_selected_member_id);
        bool canMoveToActive =
            hasSelection
            && _reserveMemberIds.Contains(_selected_member_id)
            && _activeMemberIds.Count < PartyRosterRules.MaxActiveMemberCount;
        bool canMoveToReserve =
            hasSelection
            && _activeMemberIds.Contains(_selected_member_id)
            && _activeMemberIds.Count > 1
            && _selected_member_id != _main_character_member_id;

        set_leader_button.Disabled = !canSetLeader;
        move_to_active_button.Disabled = !canMoveToActive;
        move_to_reserve_button.Disabled = !canMoveToReserve;
        warehouse_button.Disabled = _partyView == null;
        contingency_setup_button.Disabled = !hasSelection;
        int promotionCount = hasSelection ? GetMemberView(_selected_member_id)?.PromotionOfferCount ?? 0 : 0;
        promotion_button.Disabled = promotionCount == 0;
        promotion_button.Text = promotionCount > 0 ? $"职业晋升（{promotionCount} 个方案）" : "职业晋升（未就绪）";
        promotion_button.TooltipText = "将未用于成长的技能练到基础上限，即可用它提升人物等级；还需满足职业条件。";
    }

    private void _refresh_details()
    {
        if (_memberStates.Count == 0 && _partyView == null)
        {
            overview_label.Text = "当前没有队伍成员数据。";
            _clear_detail_tabs();
            status_label.Text =
                $"上阵 {_activeMemberIds.Count} / {PartyRosterRules.MaxActiveMemberCount}  |  替补 {_reserveMemberIds.Count}";
            return;
        }

        if (_selected_member_id == (StringName)"")
        {
            overview_label.Text = "请选择一名成员查看详情。";
            _clear_detail_tabs();
            status_label.Text = "";
            return;
        }

        PartyMemberState memberState = _resolve_member_state(_selected_member_id);
        if (memberState == null)
        {
            overview_label.Text = "当前成员数据不可用。";
            _clear_detail_tabs();
            status_label.Text = "";
            return;
        }

        AttributeSnapshot snapshot = _build_attribute_snapshot(memberState);
        UnitProgress progression = memberState.progression as UnitProgress;
        title_label.Text = $"人物管理 · {memberState.display_name}";
        overview_label.Text = _build_overview_text(memberState, snapshot);
        attributes_label.Text = _build_attributes_text(memberState, snapshot);
        equipment_label.Text = string.Join("\n", _build_equipment_detail_lines(memberState));
        skills_label.Text = string.Join("\n", _build_skill_detail_lines(progression, snapshot));
        professions_label.Text = string.Join("\n", _build_profession_detail_lines(progression));
        var effectiveTraits = GetMemberView(memberState.member_id)?.EffectiveTraits
            ?? Array.Empty<BattleEffectiveTraitInstanceReadView>();
        race_label.Text = _build_race_text(memberState, effectiveTraits);
        traits_label.Text = _format_detail_entries(_build_trait_entries(memberState, effectiveTraits), "\n\n");
        achievements_label.Text = _build_achievements_text(progression);
        RefreshExplorationTab(memberState);
        if (_displayed_member_id != _selected_member_id)
        {
            _displayed_member_id = _selected_member_id;
            foreach (Node child in _details_tabs.GetChildren())
                if (child is ScrollContainer scroll)
                    scroll.ScrollVertical = 0;
        }
        status_label.Text =
            $"当前队长：{_resolve_member_state(_leader_member_id)?.display_name ?? "未指定"}  |  上阵 {_activeMemberIds.Count} / {PartyRosterRules.MaxActiveMemberCount}  |  替补 {_reserveMemberIds.Count}";
    }

    private AttributeSnapshot _build_attribute_snapshot(PartyMemberState memberState) =>
        memberState == null ? null : GetMemberView(memberState.member_id)?.Attributes;

    private PartyMemberState _resolve_member_state(StringName memberId) =>
        _memberStates.TryGetValue(ProgressionDataUtils.to_string_name(memberId), out PartyMemberState member) ? member : null;

    private string _build_overview_text(PartyMemberState memberState, AttributeSnapshot snapshot)
    {
        UnitProgress progression = memberState.progression as UnitProgress;
        var lines = new List<string>
        {
            $"姓名：{memberState.display_name}",
            $"编成：{(_activeMemberIds.Contains(memberState.member_id) ? "上阵" : "替补")}",
            $"主角：{(memberState.member_id == _main_character_member_id ? "是" : "否")}",
            $"队长：{(memberState.member_id == _leader_member_id ? "是" : "否")}",
            $"身份：{(memberState.member_id == _main_character_member_id ? "主角 " : "")}{(memberState.member_id == _leader_member_id ? "队长" : "")}",
            $"控制：{UiDisplayLabels.ControlMode(memberState.control_mode.ToString())}",
            $"等级：{(progression != null ? progression.character_level : 0)}",
        };
        lines.Add("种族、年龄、血脉与升华详情见“种族”页。");
        lines.Add($"当前资源：{_format_current_resource_summary(memberState, snapshot)}");
        lines.Add("");
        lines.Add("核心属性：");
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            lines.Add(
                $"- {CharacterAttributeDisplayText.GetLabel(attributeId)}：{_get_snapshot_value(snapshot, attributeId)}"
            );
        lines.Add("");
        lines.Add("成就摘要：");
        lines.AddRange(_build_achievement_summary_lines(progression));
        return string.Join("\n", lines);
    }

    private List<string> _build_identity_overview_lines(PartyMemberState memberState)
    {
        var lines = new List<string>();
        GDictionary summary = _get_identity_summary(
            memberState != null ? memberState.member_id : new StringName("")
        );
        if (summary.Count == 0)
        {
            if (memberState != null)
                lines.Add($"体型：{UiDisplayLabels.BodySize(memberState.body_size_category.ToString())}（{memberState.body_size}）");
            return lines;
        }
        lines.Add($"种族：{DictString(summary, "race_label", "")}");
        string subraceLabel = DictString(summary, "subrace_label", "").StripEdges();
        if (!string.IsNullOrEmpty(subraceLabel))
            lines.Add($"亚种：{subraceLabel}");
        lines.Add(
            $"年龄：{DictInt(summary, "age_years", 0)} 岁  |  自然阶段：{UiDisplayLabels.AgeStage(DictString(summary, "natural_age_stage_label", ""))}  |  有效阶段：{UiDisplayLabels.AgeStage(DictString(summary, "effective_age_stage_label", ""))}"
        );
        lines.Add(
            $"体型：{UiDisplayLabels.BodySize(DictString(summary, "body_size_category", ""))}（{DictInt(summary, "body_size", 0)}）"
        );
        string bloodlineLabel = DictString(summary, "bloodline_label", "").StripEdges();
        string bloodlineStageLabel = DictString(summary, "bloodline_stage_label", "").StripEdges();
        if (!string.IsNullOrEmpty(bloodlineLabel))
            lines.Add(
                $"血脉：{bloodlineLabel}{(!string.IsNullOrEmpty(bloodlineStageLabel) ? $" · {bloodlineStageLabel}" : "")}"
            );
        string ascensionLabel = DictString(summary, "ascension_label", "").StripEdges();
        string ascensionStageLabel = DictString(summary, "ascension_stage_label", "").StripEdges();
        if (!string.IsNullOrEmpty(ascensionLabel))
            lines.Add(
                $"升华：{ascensionLabel}{(!string.IsNullOrEmpty(ascensionStageLabel) ? $" · {ascensionStageLabel}" : "")}"
            );
        return lines;
    }

    private string _format_current_resource_summary(
        PartyMemberState memberState,
        AttributeSnapshot snapshot
    )
    {
        UnitProgress progression = memberState?.progression as UnitProgress;
        var parts = new List<string>
        {
            $"HP {(memberState != null ? memberState.current_hp : 0)} / {_get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.HpMax))}",
        };
        if (
            _is_combat_resource_visible(
                progression,
                CombatResourceIds.ToStringName(CombatResourceIdKind.Mp),
                memberState?.current_mp ?? 0,
                _get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.MpMax))
            )
        )
            parts.Add(
                $"MP {(memberState != null ? memberState.current_mp : 0)} / {_get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.MpMax))}"
            );
        if (
            _is_combat_resource_visible(
                progression,
                CombatResourceIds.ToStringName(CombatResourceIdKind.Aura),
                memberState?.current_aura ?? 0,
                _get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.AuraMax))
            )
        )
            parts.Add(
                $"Aura {(memberState != null ? memberState.current_aura : 0)} / {_get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.AuraMax))}"
            );
        return string.Join("  ", parts);
    }

    private static bool _is_combat_resource_visible(
        UnitProgress progression,
        StringName resourceId,
        int currentValue,
        int maxValue
    )
    {
        if (progression != null && progression.HasCombatResourceUnlocked(resourceId))
            return true;
        return currentValue > 0 || maxValue > 0;
    }

    private GDictionary _get_identity_summary(StringName memberId) =>
        GetMemberView(memberId)?.IdentitySummary ?? new GDictionary();

    private string _build_attributes_text(PartyMemberState memberState, AttributeSnapshot snapshot)
    {
        if (memberState == null)
            return "当前成员数据不可用。";
        var lines = new List<string> { "基础属性：" };
        lines.Add(_format_detail_entries(GameRuntimeCharacterInfoBuilder.BuildBaseAttributeEntries(snapshot)));
        lines.Add("");
        lines.Add("资源与战斗属性：");
        lines.Add(_format_detail_entries(GameRuntimeCharacterInfoBuilder.BuildCombatAttributeEntries(snapshot)));
        lines.Add("");
        lines.Add(BuildPracticeDetailsText(memberState.member_id));
        lines.Add("");
        lines.Add("命运：");
        lines.Add($"- 出生隐藏幸运：{memberState.GetHiddenLuckAtBirth()}");
        lines.Add($"- 信仰幸运加值：{memberState.GetFaithLuckBonus()}");
        lines.Add($"- 有效幸运：{memberState.GetEffectiveLuck()}");
        lines.Add($"- 战斗幸运：{memberState.GetCombatLuckScore()}");
        lines.Add($"- 掉落幸运：{memberState.GetDropLuck()}");
        return string.Join("\n", lines);
    }

    private List<string> _build_equipment_detail_lines(PartyMemberState memberState)
    {
        var lines = new List<string>();
        if (memberState == null)
        {
            lines.Add("当前成员数据不可用。");
            return lines;
        }

        EquipmentState equipmentState = memberState.equipment_state;
        bool hasGearSetSummary = _append_gear_set_summary(lines, memberState);
        if (hasGearSetSummary)
        {
            lines.Add("");
            lines.Add("[b][color=#e8c36a]装备明细[/color][/b]");
            lines.Add("[color=#4d5468]━━━━━━━━━━━━━━━━━━━━━━━━[/color]");
        }
        var occupiedNotes = new List<string>();
        var emptySlotLabels = new List<string>();
        int filledCount = 0;
        foreach (StringName slotId in EquipmentRules.GetAllSlotIdsTyped())
        {
            StringName entrySlotId = GetEntrySlotForSlot(equipmentState, slotId);
            if (entrySlotId != (StringName)"" && entrySlotId != slotId)
            {
                occupiedNotes.Add(
                    $"{EquipmentRules.GetSlotLabel(slotId)}：由{EquipmentRules.GetSlotLabel(entrySlotId)}占用"
                );
                continue;
            }
            StringName itemId = GetEquippedItemId(equipmentState, slotId);
            if (itemId == (StringName)"")
            {
                emptySlotLabels.Add(EquipmentRules.GetSlotLabel(slotId));
                continue;
            }
            if (filledCount > 0)
                lines.Add("");
            filledCount += 1;
            _append_equipment_card(lines, slotId, equipmentState.GetEntry(slotId));
        }

        if (filledCount == 0)
            lines.Add("尚未装备任何物品。");
        foreach (string note in occupiedNotes)
            lines.Add($"[color=#6b7385]{_escape_bbcode(note)}[/color]");
        if (emptySlotLabels.Count > 0)
            lines.Add(
                $"[color=#6b7385]空置槽位：{_escape_bbcode(string.Join("、", emptySlotLabels))}[/color]"
            );
        return lines;
    }

    private bool _append_gear_set_summary(
        List<string> lines,
        PartyMemberState memberState
    )
    {
        if (lines == null || memberState == null)
            return false;
        PartyManagementMemberView memberView = GetMemberView(memberState.member_id);
        GearSetEvaluationSnapshot snapshot = memberView?.GearSets;
        if (snapshot == null || snapshot.ActiveSets.Count == 0)
            return false;

        var visibleSets = new List<GearSetActivationSummary>();
        foreach (GearSetActivationSummary set in snapshot.ActiveSets)
        {
            if (set != null && set.EquippedPieceCount > 0)
                visibleSets.Add(set);
        }
        if (visibleSets.Count == 0)
            return false;

        visibleSets.Sort(CompareGearSetSummariesForDisplay);
        IReadOnlyList<GearSetGrantedActionSummary> grantedActions =
            memberView.GearSetGrantedActions ?? Array.Empty<GearSetGrantedActionSummary>();

        lines.Add("[b][color=#e8c36a]套装进度[/color][/b]");
        lines.Add("[color=#4d5468]━━━━━━━━━━━━━━━━━━━━━━━━[/color]");
        foreach (GearSetActivationSummary set in visibleSets)
        {
            string setName = string.IsNullOrEmpty(set.DisplayName)
                ? set.GearSetId.ToString()
                : set.DisplayName;
            var activeThresholds = new List<GearSetThresholdStatus>();
            var inactiveThresholds = new List<GearSetThresholdStatus>();
            foreach (GearSetThresholdStatus threshold in set.Thresholds)
            {
                if (threshold == null)
                    continue;
                if (threshold.IsActive)
                    activeThresholds.Add(threshold);
                else
                    inactiveThresholds.Add(threshold);
            }

            string statusPill = activeThresholds.Count > 0
                ? $"[color=#7fd18b]已激活 {activeThresholds.Count} 档[/color]"
                : "[color=#6b7385]未激活[/color]";
            lines.Add(
                $"[b][color=#f0d78c]{_escape_bbcode(setName)}[/color][/b]  [color=#e8e0cf]{set.EquippedPieceCount}/{set.TotalPieceCount}件[/color]  {statusPill}"
            );

            foreach (GearSetThresholdStatus threshold in activeThresholds)
            {
                string thresholdName = string.IsNullOrEmpty(threshold.DisplayName)
                    ? threshold.ThresholdId.ToString()
                    : threshold.DisplayName;
                string mandatorySuffix = threshold.MandatoryMemberDisplayNames.Count > 0
                    ? $"（必需：{_escape_bbcode(string.Join("、", threshold.MandatoryMemberDisplayNames))}）"
                    : "";
                lines.Add(
                    $"[color=#7fd18b][已激活][/color] [b][color=#e8e0cf]{threshold.RequiredPieceCount}件 · {_escape_bbcode(thresholdName)}[/color][/b]{mandatorySuffix}"
                );
                if (!string.IsNullOrEmpty(threshold.Description))
                    lines.Add($"[color=#c9c3b3]{_escape_bbcode(threshold.Description)}[/color]");
            }

            foreach (GearSetGrantedActionSummary action in grantedActions)
            {
                if (action == null || action.GearSetId != set.GearSetId)
                    continue;
                string actionText = $"技能「{action.DisplayName}」";
                if (action.RemainingUses >= 0)
                {
                    actionText +=
                        $"：{_format_usage_period_label(action.UsagePeriodKind)}剩余 {action.RemainingUses}/{action.MaxUsesPerPeriod} 次";
                }
                if (!action.IsAvailable)
                {
                    actionText +=
                        $"（{GearSetGrantedActionProjection.FormatDisabledReasonLabel(action.DisabledReason)}）";
                }
                string actionColor = action.IsAvailable ? "#7fd18b" : "#d97c74";
                lines.Add($"[color={actionColor}]{_escape_bbcode(actionText)}[/color]");
            }

            if (inactiveThresholds.Count > 0)
            {
                GearSetThresholdStatus nextThreshold = inactiveThresholds[0];
                string nextName = string.IsNullOrEmpty(nextThreshold.DisplayName)
                    ? nextThreshold.ThresholdId.ToString()
                    : nextThreshold.DisplayName;
                int missingPieces = Math.Max(
                    nextThreshold.RequiredPieceCount - set.EquippedPieceCount,
                    0
                );
                string gapNote = _format_inactive_threshold_gap(
                    missingPieces,
                    nextThreshold.MissingMandatoryMemberDisplayNames
                );
                lines.Add(
                    $"[color=#6b7385][未激活] {nextThreshold.RequiredPieceCount}件 · {_escape_bbcode(nextName)}{gapNote}[/color]"
                );
                int remainingTiers = inactiveThresholds.Count - 1;
                if (remainingTiers > 0)
                    lines.Add($"[color=#6b7385]… 另有 {remainingTiers} 档高阶效果[/color]");
            }

            lines.Add("");
        }
        if (lines.Count > 0 && lines[^1] == "")
            lines.RemoveAt(lines.Count - 1);
        return true;
    }

    private static int CompareGearSetSummariesForDisplay(
        GearSetActivationSummary left,
        GearSetActivationSummary right
    )
    {
        bool leftHasActive = HasActiveThreshold(left);
        bool rightHasActive = HasActiveThreshold(right);
        int activeCompare = rightHasActive.CompareTo(leftHasActive);
        if (activeCompare != 0)
            return activeCompare;
        int pieceCompare = right.EquippedPieceCount.CompareTo(left.EquippedPieceCount);
        if (pieceCompare != 0)
            return pieceCompare;
        return string.CompareOrdinal(
            left.GearSetId.ToString(),
            right.GearSetId.ToString()
        );
    }

    private static bool HasActiveThreshold(GearSetActivationSummary set)
    {
        if (set?.Thresholds == null)
            return false;
        foreach (GearSetThresholdStatus threshold in set.Thresholds)
        {
            if (threshold != null && threshold.IsActive)
                return true;
        }
        return false;
    }

    private static string _format_inactive_threshold_gap(
        int missingPieces,
        IReadOnlyList<string> missingMandatoryDisplayNames
    )
    {
        bool hasMissingMandatory =
            missingMandatoryDisplayNames != null && missingMandatoryDisplayNames.Count > 0;
        if (missingPieces > 0 && hasMissingMandatory)
        {
            return $"（还差 {missingPieces} 件，缺少必需件：{_escape_bbcode(string.Join("、", missingMandatoryDisplayNames))}）";
        }
        if (missingPieces > 0)
            return $"（还差 {missingPieces} 件）";
        if (hasMissingMandatory)
        {
            return $"（缺少必需件：{_escape_bbcode(string.Join("、", missingMandatoryDisplayNames))}）";
        }
        return "";
    }

    private static string _format_usage_period_label(EquipmentAbilityUsagePeriodKind kind) =>
        kind switch
        {
            EquipmentAbilityUsagePeriodKind.PerWorldDay => "今日",
            EquipmentAbilityUsagePeriodKind.PerWorldMonth => "本月",
            EquipmentAbilityUsagePeriodKind.PerBattle => "本场战斗",
            _ => "当前周期",
        };

    private void _append_equipment_card(List<string> lines, StringName slotId, EquipmentEntryState entry)
    {
        StringName itemId = entry.item_id;
        ItemDefinition itemDef = GetTypedObject(_itemDefinitions, itemId);
        string header = $"[b][color=#e8c36a]{_escape_bbcode(_get_item_display_name(itemId))}[/color][/b]";
        if (itemDef != null)
        {
            string typeLabel = _get_equipment_type_label(itemDef.GetEquipmentTypeIdNormalized());
            if (!string.IsNullOrEmpty(typeLabel))
                header += $"（{_escape_bbcode(typeLabel)}）";
        }
        lines.Add(header);
        lines.Add(
            $"[color=#9fb0c4]槽位：{_escape_bbcode(EquipmentRules.GetSlotLabel(slotId))}[/color]  [url=unequip:{_escape_bbcode(slotId.ToString())}][color=#f0d78c][卸下][/color][/url]"
        );
        _append_equipment_instance_lines(lines, entry.GetEquipmentInstance());
        string damageLabel = _build_weapon_damage_label(itemDef);
        if (!string.IsNullOrEmpty(damageLabel))
            lines.Add($"[color=#e0c890]{_escape_bbcode(damageLabel)}[/color]");
        string propertyLabel = _build_weapon_property_label(itemDef);
        if (!string.IsNullOrEmpty(propertyLabel))
            lines.Add($"[color=#9fb0c4]{_escape_bbcode(propertyLabel)}[/color]");
        lines.Add("[color=#4d5468]━━━━━━━━━━━━━━━━━━━━━━━━[/color]");

        if (itemDef == null)
            return;

        if (!string.IsNullOrEmpty(itemDef.Description))
            lines.Add(_escape_bbcode(itemDef.Description));
        List<string> modifiers = _build_modifier_lines(itemDef.AttributeModifiers);
        if (modifiers.Count > 0)
            lines.Add($"属性修正：{_escape_bbcode(string.Join("，", modifiers))}");
        if (itemDef.IsArmor())
            lines.Add($"护甲敏捷上限：{(itemDef.MaxDexBonus < 0 ? "不限" : itemDef.MaxDexBonus.ToString())}");

        foreach (StringName traitId in itemDef.GetTraitIdsTyped())
        {
            TraitDefinition traitDef = _get_trait_def(traitId);
            if (traitDef == null || string.IsNullOrEmpty(traitDef.DisplayName))
                continue;
            lines.Add("");
            lines.Add($"[b][color=#a9d4ff]{_escape_bbcode(traitDef.DisplayName)}[/color][/b]");
            if (!string.IsNullOrEmpty(traitDef.Description))
                lines.Add(_escape_bbcode(traitDef.Description));
        }
    }

    private List<string> _build_skill_detail_lines(
        UnitProgress progression,
        AttributeSnapshot snapshot = null
    )
    {
        var lines = new List<string>();
        if (progression == null)
        {
            lines.Add("暂无技能数据。");
            return lines;
        }

        int learnedCount = 0;
        foreach (StringName skillId in progression.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress skillProgress = progression.GetSkillProgress(skillId);
            if (skillProgress == null || !skillProgress.is_learned)
                continue;
            learnedCount += 1;
            SkillDefinition skillDefinition = GetTypedObject(_skill_definitions, skillId);
            var tags = new List<string>();
            if (skillProgress.is_core)
                tags.Add("核心");
            if (progression.HasUsedGrowthTrigger(skillId))
                tags.Add($"成长已完成：命中/检定/DC +{PromotionEligibilityRules.CompletedSkillCheckBonus}");
            if (skillProgress.profession_granted_by != (StringName)"")
                tags.Add(
                    $"职业授予：{_get_profession_display_name(skillProgress.profession_granted_by)}"
                );
            else if (skillProgress.assigned_profession_id != (StringName)"")
                tags.Add(
                    $"指派：{_get_profession_display_name(skillProgress.assigned_profession_id)}"
                );
            string typeLabel = _get_skill_type_label(
                skillDefinition != null ? skillDefinition.SkillType : new StringName("")
            );
            lines.Add(
                $"{_get_skill_display_name(skillId)}  Lv.{skillProgress.skill_level}{(tags.Count > 0 ? $"  |  {string.Join("，", tags)}" : "")}"
            );
            if (!string.IsNullOrEmpty(typeLabel))
                lines.Add($"  类型：{typeLabel}");
            lines.Add(
                $"  熟练度：{(skillDefinition != null ? skillDefinition.MasteryPoints(skillProgress.current_mastery) : skillProgress.current_mastery)}  总获得：{(skillDefinition != null ? skillDefinition.MasteryPoints(skillProgress.total_mastery_earned) : skillProgress.total_mastery_earned)}"
            );
            if (skillDefinition != null && !string.IsNullOrEmpty(skillDefinition.Description))
                lines.Add($"  说明：{skillDefinition.Description}");

            int currentLevel = skillProgress.skill_level;
            if (skillDefinition != null)
            {
                var runtimeContext = new GDictionary();
                if (snapshot != null)
                {
                    runtimeContext["con_mod"] = _get_snapshot_value(
                        snapshot,
                        AttributeService.ToStringName(AttributeIdKind.ConstitutionModifier)
                    );
                    runtimeContext["will_mod"] = _get_snapshot_value(
                        snapshot,
                        AttributeService.ToStringName(AttributeIdKind.WillpowerModifier)
                    );
                }
                runtimeContext["dynamic_max_level"] = SkillEffectiveMaxLevelRules
                    .GetEffectiveMaxLevel(skillDefinition, skillProgress, progression)
                    .ToString();
                string levelDesc = SkillLevelDescriptionFormatter.BuildLevelDescription(
                    skillDefinition,
                    currentLevel,
                    runtimeContext
                );
                if (!string.IsNullOrEmpty(levelDesc))
                    lines.Add($"  当前效果：{levelDesc}");
                foreach (
                    string previewLine in _build_level_override_preview(
                        skillDefinition,
                        currentLevel
                    )
                )
                    lines.Add(previewLine);
            }
            else
            {
                lines.Add("  说明：技能定义缺失。");
            }
            if (skillProgress.merged_from_skill_ids.Count > 0)
                lines.Add($"  来源：{_format_skill_id_list(skillProgress.merged_from_skill_ids)}");
        }
        if (learnedCount <= 0)
            lines.Add("暂无已学技能。");
        else
            lines.Insert(0, $"已学技能：{learnedCount}");
        return lines;
    }

    private static List<string> _build_level_override_preview(
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        var lines = new List<string>();
        if (skillDefinition?.CombatProfile == null)
            return lines;
        IReadOnlyDictionary<int, CombatSkillLevelOverrideImportModel> overrides =
            skillDefinition.CombatProfile.LevelOverrides;
        if (overrides.Count == 0)
            return lines;
        var levels = new List<int>(overrides.Keys);
        levels.Sort();
        var nextLevels = new List<string>();
        foreach (int level in levels)
        {
            if (level <= skillLevel)
                continue;
            if (!overrides.TryGetValue(level, out CombatSkillLevelOverrideImportModel data))
                continue;
            var parts = new List<string>();
            AddLevelOverridePreviewPart(parts, "AP", data.ApCost);
            AddLevelOverridePreviewPart(parts, "MP", data.MpCost);
            AddLevelOverridePreviewPart(parts, "体力", data.StaminaCost);
            AddLevelOverridePreviewPart(parts, "单槽MP", data.MpCostPerTargetSlot);
            AddLevelOverridePreviewPart(parts, "单槽体力", data.StaminaCostPerTargetSlot);
            AddLevelOverridePreviewPart(parts, "斗气", data.AuraCost);
            AddLevelOverridePreviewPart(parts, "冷却", data.CooldownTu);
            if (parts.Count > 0)
                nextLevels.Add($"Lv.{level}：{string.Join("，", parts)}");
        }
        if (nextLevels.Count > 0)
            lines.Add($"  升级预览：{string.Join("；", nextLevels)}");
        return lines;
    }

    private static void AddLevelOverridePreviewPart(
        List<string> parts,
        string label,
        int? value
    )
    {
        if (value.HasValue)
            parts.Add($"{label}→{value.Value}");
    }

    private List<string> _build_profession_detail_lines(UnitProgress progression)
    {
        var lines = new List<string>();
        if (progression == null)
        {
            lines.Add("暂无职业数据。");
            return lines;
        }

        int professionCount = 0;
        var progressionService = new ProgressionService();
        progressionService.SetupDefinitions(progression, _skill_definitions, _profession_defs);
        IReadOnlyList<ActiveProfessionFeature> activeFeatures = ProfessionRankFeatureRules.Resolve(
            progression,
            _profession_defs
        );
        foreach (StringName professionId in progression.GetSortedProfessionIdsTyped())
        {
            UnitProfessionProgress professionProgress = progression.GetProfessionProgress(
                professionId
            );
            if (professionProgress == null || professionProgress.is_hidden)
                continue;
            professionCount += 1;
            ProfessionDefinition professionDef = GetTypedObject(
                _profession_defs,
                professionId
            );
            lines.Add(
                $"{_get_profession_display_name(professionId)}  Rank {professionProgress.rank}{(professionProgress.is_active ? "  |  激活" : "  |  未激活")}"
            );
            if (professionProgress.inactive_reason != (StringName)"")
                lines.Add($"  原因：{professionProgress.inactive_reason}");
            if (professionDef != null && !string.IsNullOrEmpty(professionDef.Description))
                lines.Add($"  说明：{professionDef.Description}");
            List<string> modifierLines = _build_modifier_lines(
                professionDef != null ? professionDef.AttributeModifiers : null,
                professionProgress.rank
            );
            if (modifierLines.Count > 0)
                lines.Add($"  属性修正：{string.Join("，", modifierLines)}");
            foreach (ActiveProfessionFeature feature in activeFeatures)
                if (feature.SourceProfessionId == professionId)
                    lines.Add($"  职业特性 · {feature.DisplayName}：{ProfessionRankFeatureDisplayText.DescribeEffect(feature.Effect)}");
            PromotionRequirementProgress requirements = progressionService.GetPromotionRequirementProgress(professionId);
            if (requirements != null)
            {
                lines.Add($"  下次晋升：{requirements.TargetRank} 阶；培养一项未消费成长技能至其基础门槛。");
                foreach (PromotionTagRequirementProgress rule in requirements.TagRequirements)
                {
                    string label = rule.Requirement.RequirePreviousProfessionPromotion ? "旧核心深修"
                        : rule.Requirement.SkillStateKind == TagRequirementSkillState.CoreMax ? "当前满级核心"
                        : rule.Requirement.SelectionRoleKind == TagRequirementSelectionRole.Qualifier ? "已学资格技能"
                        : "合格职业核心";
                    lines.Add($"    {label}：{rule.CurrentCount}/{rule.Requirement.Count}，差 {rule.Deficit}。"
                        + (rule.Requirement.LearnSourceFilterKind == TagRequirementLearnSourceFilter.Book ? " 仅计技能书来源。" : ""));
                    if (rule.Requirement.RequirePreviousProfessionPromotion)
                        lines.Add($"      补练此前用于本职业晋升的现有核心：当前等级、上限均至少 {rule.Requirement.MinSkillLevel} 且满级；本次新成长不计入。");
                }
            }
            if (professionProgress.core_skill_ids.Count > 0)
                lines.Add(
                    $"  核心技能：{_format_skill_id_list(professionProgress.core_skill_ids)}"
                );
            if (professionProgress.granted_skill_ids.Count > 0)
                lines.Add(
                    $"  授予技能：{_format_skill_id_list(professionProgress.granted_skill_ids)}"
                );
            foreach (ProfessionPromotionRecord record in professionProgress.PromotionHistoryTyped)
            {
                lines.Add($"  晋升至 {record.new_rank} 阶：{_get_skill_display_name(record.growth_trigger_skill_id)} Lv.{record.growth_trigger_level}");
                if (record.consumed_skill_ids.Count > 0)
                    lines.Add($"    已用于成长：{_format_skill_id_list(record.consumed_skill_ids)}");
                if (record.qualifier_skill_ids.Count > 0)
                    lines.Add($"    资格技能：{_format_skill_id_list(record.qualifier_skill_ids)}");
            }
        }
        if (professionCount <= 0)
            lines.Add("暂无职业。");
        else
            lines.Insert(0, $"职业：{professionCount}");
        return lines;
    }

    private void _clear_detail_labels()
    {
        if (overview_label != null)
            overview_label.Text = "";
        _clear_detail_tabs();
    }

    private void _clear_detail_tabs()
    {
        if (attributes_label != null)
            attributes_label.Text = "";
        if (equipment_label != null)
            equipment_label.Text = "";
        if (skills_label != null)
            skills_label.Text = "";
        if (professions_label != null)
            professions_label.Text = "";
        if (race_label != null)
            race_label.Text = "";
        if (traits_label != null)
            traits_label.Text = "";
        if (achievements_label != null)
            achievements_label.Text = "";
        RefreshExplorationTab(null);
    }

    private static int _get_snapshot_value(AttributeSnapshot snapshot, StringName attributeId)
    {
        return snapshot?.GetValue(attributeId) ?? 0;
    }

    private static StringName GetEquippedItemId(
        EquipmentState equipmentState,
        StringName slotId
    )
    {
        return equipmentState?.GetEquippedItemId(slotId) ?? new StringName("");
    }

    private static StringName GetEntrySlotForSlot(
        EquipmentState equipmentState,
        StringName slotId
    )
    {
        if (equipmentState != null)
            return equipmentState.GetEntrySlotForSlot(slotId);
        return GetEquippedItemId(equipmentState, slotId) != (StringName)""
            ? slotId
            : new StringName("");
    }

    private string _get_item_display_name(StringName itemId)
    {
        ItemDefinition itemDef = GetTypedObject(_itemDefinitions, itemId);
        return itemDef != null && !string.IsNullOrEmpty(itemDef.DisplayName)
            ? itemDef.DisplayName
            : itemId.ToString();
    }

    private TraitDefinition _get_trait_def(StringName traitId)
    {
        return GetTypedObject(_trait_defs, traitId);
    }

    private static string _build_weapon_damage_label(ItemDefinition itemDef)
    {
        WeaponProfileDefinition profile = itemDef?.WeaponProfile;
        if (profile == null)
            return "";
        var parts = new List<string>();
        if (profile.OneHandedDice != null)
            parts.Add(profile.OneHandedDice.ToRollLabel());
        if (profile.TwoHandedDice != null)
        {
            string twoHanded = profile.TwoHandedDice.ToRollLabel();
            if (parts.Count == 0 || parts[0] != twoHanded)
                parts.Add(twoHanded);
        }
        return string.Join(" \\ ", parts);
    }

    private static string _build_weapon_property_label(ItemDefinition itemDef)
    {
        WeaponProfileDefinition profile = itemDef?.WeaponProfile;
        if (profile == null)
            return "";
        var labels = new List<string>();
        foreach (StringName property in profile.GetPropertiesTyped())
        {
            string label = _get_weapon_property_label(property);
            if (!string.IsNullOrEmpty(label))
                labels.Add(label);
        }
        return string.Join("、", labels);
    }

    private static string _get_weapon_property_label(StringName property)
    {
        if (property == (StringName)"finesse")
            return "灵巧";
        if (property == (StringName)"light")
            return "轻型";
        if (property == (StringName)"reach")
            return "触及";
        if (property == (StringName)"thrown")
            return "投掷";
        if (property == (StringName)"two_handed")
            return "双手";
        if (property == (StringName)"versatile")
            return "多用";
        return "";
    }

    private static string _escape_bbcode(string text)
    {
        return string.IsNullOrEmpty(text) ? (text ?? "") : text.Replace("[", "[lb]");
    }

    private string _get_skill_display_name(StringName skillId)
    {
        SkillDefinition skillDefinition = GetTypedObject(_skill_definitions, skillId);
        return skillDefinition != null && !string.IsNullOrEmpty(skillDefinition.DisplayName)
            ? skillDefinition.DisplayName
            : skillId.ToString();
    }

    private string _get_profession_display_name(StringName professionId)
    {
        ProfessionDefinition professionDef = GetTypedObject(_profession_defs, professionId);
        return professionDef != null && !string.IsNullOrEmpty(professionDef.DisplayName)
            ? professionDef.DisplayName
            : professionId.ToString();
    }

    private string _format_skill_id_list(IEnumerable skillIds)
    {
        var labels = new List<string>();
        foreach (object value in skillIds)
        {
            StringName skillId = value is StringName id
                ? id
                : ProgressionDataUtils.to_string_name(value);
            labels.Add(_get_skill_display_name(skillId));
        }
        return string.Join("，", labels);
    }

    private List<string> _build_modifier_lines(
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        int rank = 1
    )
    {
        var lines = new List<string>();
        if (modifiers == null)
            return lines;
        foreach (AttributeModifierDefinition modifier in modifiers)
        {
            if (modifier == null)
                continue;
            StringName attributeId = modifier.AttributeId;
            int value = modifier.GetValueForRank(rank);
            if (attributeId == (StringName)"" || value == 0)
                continue;
            lines.Add($"{CharacterAttributeDisplayText.GetLabel(attributeId)} {value:+0;-0;0}");
        }
        return lines;
    }

    private static string _get_equipment_type_label(StringName equipmentTypeId)
    {
        if (equipmentTypeId == (StringName)"weapon")
            return "武器";
        if (equipmentTypeId == (StringName)"armor")
            return "防具";
        if (equipmentTypeId == (StringName)"accessory")
            return "饰品";
        return "";
    }

    private static string _get_skill_type_label(StringName skillType)
    {
        if (skillType == null || skillType == (StringName)"")
            return "";
        if (skillType == (StringName)"active")
            return "主动";
        if (skillType == (StringName)"passive")
            return "被动";
        if (skillType == (StringName)"combat")
            return "战斗";
        return "其他";
    }

    private List<string> _build_achievement_summary_lines(UnitProgress progression)
    {
        var lines = new List<string>();
        if (progression == null)
        {
            lines.Add("暂无成就数据。");
            return lines;
        }

        int unlockedCount = 0;
        var inProgressEntries = new List<AchievementProgressPreview>();
        string recentUnlockedName = "";
        int recentUnlockedTime = 0;

        foreach (StringName achievementId in GetSortedKeys(_achievement_defs))
        {
            AchievementDefinition achievementDef = GetTypedObject(
                _achievement_defs,
                achievementId
            );
            if (achievementDef == null)
                continue;

            AchievementProgressState progressState = progression.GetAchievementProgressState(
                achievementId
            );
            if (progressState != null && progressState.is_unlocked)
            {
                unlockedCount += 1;
                int unlockedAt = progressState.unlocked_at_unix_time;
                if (unlockedAt >= recentUnlockedTime)
                {
                    recentUnlockedTime = unlockedAt;
                    recentUnlockedName = achievementDef.DisplayName;
                }
                continue;
            }

            int currentValue = progressState?.current_value ?? 0;
            if (currentValue <= 0)
                continue;
            int threshold = Mathf.Max(achievementDef.Threshold, 1);
            inProgressEntries.Add(
                new AchievementProgressPreview(
                    achievementDef.DisplayName,
                    currentValue,
                    achievementDef.Threshold,
                    currentValue / (float)threshold
                )
            );
        }

        inProgressEntries.Sort(
            (left, right) =>
            {
                int ratioCompare = right.ProgressRatio.CompareTo(left.ProgressRatio);
                return ratioCompare != 0
                    ? ratioCompare
                    : string.CompareOrdinal(left.DisplayName, right.DisplayName);
            }
        );

        lines.Add($"已解锁：{unlockedCount}");
        lines.Add($"进行中：{inProgressEntries.Count}");
        lines.Add(
            $"最近解锁：{(!string.IsNullOrEmpty(recentUnlockedName) ? recentUnlockedName : "暂无")}"
        );
        if (inProgressEntries.Count == 0)
        {
            lines.Add("当前进行中条目：暂无");
            return lines;
        }

        lines.Add("当前进行中条目：");
        int previewCount = Mathf.Min(inProgressEntries.Count, 3);
        for (int index = 0; index < previewCount; index++)
        {
            AchievementProgressPreview entry = inProgressEntries[index];
            lines.Add($"- {entry.DisplayName} {entry.CurrentValue} / {entry.Threshold}");
        }
        return lines;
    }

    private List<string> _build_equipment_summary_lines(PartyMemberState memberState)
    {
        var lines = new List<string>();
        if (memberState == null)
        {
            lines.Add("暂无");
            return lines;
        }

        EquipmentState equipmentState = memberState.equipment_state;
        int filledCount = 0;
        foreach (StringName slotId in EquipmentRules.GetAllSlotIdsTyped())
        {
            StringName entrySlotId = GetEntrySlotForSlot(equipmentState, slotId);
            if (entrySlotId != (StringName)"" && entrySlotId != slotId)
            {
                lines.Add(
                    $"- {EquipmentRules.GetSlotLabel(slotId)}：由{EquipmentRules.GetSlotLabel(entrySlotId)}占用"
                );
                continue;
            }
            StringName itemId = GetEquippedItemId(equipmentState, slotId);
            if (itemId == (StringName)"")
                continue;
            filledCount += 1;
            lines.Add(
                $"- {EquipmentRules.GetSlotLabel(slotId)}：{_get_item_display_name(itemId)}"
            );
        }

        if (filledCount <= 0)
            lines.Add("暂无");
        return lines;
    }

    private void _select_active_member_id(StringName memberId)
    {
        _selected_member_id = memberId;
        reserve_list.DeselectAll();
        for (int index = 0; index < _activeListMemberIds.Count; index++)
        {
            if (_activeListMemberIds[index] == memberId)
            {
                active_list.Select(index);
                break;
            }
        }
    }

    private void _select_reserve_member_id(StringName memberId)
    {
        _selected_member_id = memberId;
        active_list.DeselectAll();
        for (int index = 0; index < _reserveListMemberIds.Count; index++)
        {
            if (_reserveListMemberIds[index] == memberId)
            {
                reserve_list.Select(index);
                break;
            }
        }
    }

    public void _on_active_item_selected(int index)
    {
        if (index < 0 || index >= _activeListMemberIds.Count)
            return;
        StringName memberId = _activeListMemberIds[index];
        if (memberId == (StringName)"")
            return;
        SelectMember(memberId);
    }

    public void _on_reserve_item_selected(int index)
    {
        if (index < 0 || index >= _reserveListMemberIds.Count)
            return;
        StringName memberId = _reserveListMemberIds[index];
        if (memberId == (StringName)"")
            return;
        SelectMember(memberId);
    }

    public void _on_set_leader_button_pressed()
    {
        if (
            _selected_member_id == (StringName)""
            || !_activeMemberIds.Contains(_selected_member_id)
        )
            return;
        _leader_member_id = _selected_member_id;
        _rebuild_lists();
        _restore_selection();
        _refresh_details();
        EmitSignal(SignalName.leader_change_requested, _leader_member_id);
    }

    public void _on_move_to_active_button_pressed()
    {
        if (
            _selected_member_id == (StringName)""
            || !_reserveMemberIds.Contains(_selected_member_id)
        )
            return;
        if (_activeMemberIds.Count >= PartyRosterRules.MaxActiveMemberCount)
            return;

        _reserveMemberIds.Remove(_selected_member_id);
        _activeMemberIds.Add(_selected_member_id);
        bool leaderChanged = false;
        if (_leader_member_id == (StringName)"")
        {
            _leader_member_id = _selected_member_id;
            leaderChanged = true;
        }
        _rebuild_lists();
        _select_active_member_id(_selected_member_id);
        _refresh_controls();
        _refresh_details();
        _emit_roster_change();
        if (leaderChanged)
            EmitSignal(SignalName.leader_change_requested, _leader_member_id);
    }

    public void _on_move_to_reserve_button_pressed()
    {
        if (
            _selected_member_id == (StringName)""
            || !_activeMemberIds.Contains(_selected_member_id)
        )
            return;
        if (_selected_member_id == _main_character_member_id)
        {
            status_label.Text = "主角必须保持上阵，不能移至替补。";
            return;
        }
        if (_activeMemberIds.Count <= 1)
            return;

        _activeMemberIds.Remove(_selected_member_id);
        _reserveMemberIds.Add(_selected_member_id);
        bool leaderChanged = false;
        if (_leader_member_id == _selected_member_id)
        {
            _leader_member_id = _activeMemberIds[0];
            leaderChanged = true;
        }
        _rebuild_lists();
        _select_reserve_member_id(_selected_member_id);
        _refresh_controls();
        _refresh_details();
        _emit_roster_change();
        if (leaderChanged)
            EmitSignal(SignalName.leader_change_requested, _leader_member_id);
    }

    public GStringNameArray GetActiveMemberIds() => ToStringNameArray(_activeMemberIds);

    public GStringNameArray GetReserveMemberIds() => ToStringNameArray(_reserveMemberIds);

    private void _emit_roster_change()
    {
        EmitSignal(
            SignalName.roster_change_requested,
            ToStringNameArray(_activeMemberIds),
            ToStringNameArray(_reserveMemberIds)
        );
    }

    public void _close_window()
    {
        if (!Visible)
            return;
        HideWindow();
        EmitSignal(SignalName.closed);
    }

    public void _on_warehouse_button_pressed()
    {
        if (_partyView == null)
            return;
        EmitSignal(SignalName.warehouse_requested);
    }

    public void _on_contingency_setup_button_pressed()
    {
        if (_selected_member_id == (StringName)"")
            return;
        EmitSignal(SignalName.contingency_setup_requested, _selected_member_id);
    }

    private void _on_equipment_meta_clicked(Variant meta)
    {
        if (_selected_member_id == (StringName)"")
            return;
        string metaText = meta.VariantType switch
        {
            Variant.Type.String => meta.AsString(),
            Variant.Type.StringName => meta.AsStringName().ToString(),
            _ => meta.ToString(),
        };
        const string prefix = "unequip:";
        if (string.IsNullOrEmpty(metaText) || !metaText.StartsWith(prefix, StringComparison.Ordinal))
            return;
        StringName slotId = ProgressionDataUtils.to_string_name(metaText[prefix.Length..]);
        if (slotId == (StringName)"")
            return;
        EmitSignal(SignalName.unequip_requested, _selected_member_id, slotId);
    }

    private static GStringNameArray ToStringNameArray(IEnumerable<StringName> values)
    {
        var result = new GStringNameArray();
        foreach (StringName value in values)
            result.Add(value);
        return result;
    }

    private static T GetTypedObject<T>(IReadOnlyDictionary<StringName, T> data, StringName key)
        where T : class
    {
        if (data == null)
            return null;
        return data.TryGetValue(key, out T value) ? value : null;
    }

    private static List<StringName> GetSortedKeys<T>(IReadOnlyDictionary<StringName, T> data)
    {
        var result = new List<StringName>();
        if (data == null)
            return result;
        foreach (StringName key in data.Keys)
            result.Add(key);
        result.Sort((left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));
        return result;
    }

    private static int DictInt(GDictionary data, string key, int defaultValue)
    {
        if (!TryRead(data, key, out Variant value) || value.VariantType != Variant.Type.Int)
            return defaultValue;
        return value.AsInt32();
    }

    private static string DictString(GDictionary data, string key, string defaultValue)
    {
        if (!TryRead(data, key, out Variant value))
            return defaultValue;
        return value.VariantType switch
        {
            Variant.Type.String => value.AsString(),
            Variant.Type.StringName => value.AsStringName().ToString(),
            _ => defaultValue,
        };
    }

    private static bool TryRead(GDictionary data, string key, out Variant value)
    {
        value = default;
        if (data == null || !data.ContainsKey(key))
            return false;
        value = data[key];
        return value.VariantType != Variant.Type.Nil;
    }

    private readonly record struct AchievementProgressPreview(
        string DisplayName,
        int CurrentValue,
        int Threshold,
        float ProgressRatio
    );
}
