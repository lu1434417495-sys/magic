using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class PartyManagementWindow
{
    private VBoxContainer _overviewVisualRoot;
    private VBoxContainer _attributesVisualRoot;
    private VBoxContainer _practiceVisualSectionRoot;
    private VBoxContainer _raceVisualRoot;
    private VBoxContainer _professionsVisualRoot;
    private VBoxContainer _skillsVisualRoot;
    private VBoxContainer _equipmentVisualRoot;
    private VBoxContainer _traitsVisualRoot;
    private VBoxContainer _achievementsVisualRoot;
    private bool _visualTabsInitialized;
    private readonly Dictionary<StringName, PanelContainer> _overviewEquipChipsBySlotId = new();

    partial void SetupVisualTabs()
    {
        if (_details_tabs == null || _visualTabsInitialized)
            return;

        _overviewVisualRoot = AttachVisualTabRoot(0, "Overview");
        _attributesVisualRoot = AttachVisualTabRoot(1, "Attributes");
        _raceVisualRoot = AttachVisualTabRoot(2, "Race");
        _professionsVisualRoot = AttachVisualTabRoot(3, "Professions");
        _skillsVisualRoot = AttachVisualTabRoot(4, "Skills");
        _equipmentVisualRoot = AttachVisualTabRoot(5, "Equipment");
        _traitsVisualRoot = AttachVisualTabRoot(6, "Traits");
        _achievementsVisualRoot = AttachVisualTabRoot(7, "Achievements");
        _visualTabsInitialized = true;
    }

    partial void RefreshVisualTabs(
        PartyMemberState memberState,
        AttributeSnapshot snapshot,
        IReadOnlyList<BattleEffectiveTraitInstanceReadView> effectiveTraits
    )
    {
        if (_details_tabs != null && !_visualTabsInitialized)
            SetupVisualTabs();

        if (memberState == null)
        {
            ClearVisualTabs("当前成员数据不可用。");
            return;
        }

        IReadOnlyList<BattleEffectiveTraitInstanceReadView> safeTraits =
            effectiveTraits ?? Array.Empty<BattleEffectiveTraitInstanceReadView>();
        UnitProgress progression = memberState.progression as UnitProgress;

        BuildOverviewVisualTab(memberState, snapshot, progression);
        BuildAttributesVisualTab(memberState, snapshot);
        BuildRaceVisualTab(memberState, safeTraits);
        BuildProfessionsVisualTab(memberState, progression);
        BuildSkillsVisualTab(progression, snapshot);
        BuildEquipmentVisualTab(memberState);
        BuildTraitsVisualTab(memberState, safeTraits);
        BuildAchievementsVisualTab(progression);
    }

    partial void ClearVisualTabs(string emptyMessage)
    {
        _overviewEquipChipsBySlotId.Clear();
        _equipmentSlotTilesById.Clear();
        _practiceVisualSectionRoot = null;
        foreach (VBoxContainer root in EnumerateVisualRoots())
            PartyUiStyleFactory.ClearVisualContainer(root);

        if (
            !string.IsNullOrWhiteSpace(emptyMessage)
            && _overviewVisualRoot != null
            && GodotObject.IsInstanceValid(_overviewVisualRoot)
        )
        {
            _overviewVisualRoot.AddChild(PartyUiStyleFactory.CreateEmptyStateCard(emptyMessage));
        }
    }

    partial void DisposeVisualTabs()
    {
        _overviewEquipChipsBySlotId.Clear();
        _equipmentSlotTilesById.Clear();
        _practiceVisualSectionRoot = null;
        foreach (VBoxContainer root in EnumerateVisualRoots())
            PartyUiStyleFactory.ClearVisualContainer(root);
    }

    private VBoxContainer AttachVisualTabRoot(int tabIndex, string namePrefix)
    {
        if (_details_tabs == null || tabIndex < 0 || tabIndex >= _details_tabs.GetTabCount())
            return null;
        if (_details_tabs.GetTabControl(tabIndex) is not ScrollContainer scroll)
            return null;

        string marginName = $"{namePrefix}VisualMargin";
        if (scroll.GetNodeOrNull<MarginContainer>(marginName) is { } existingMargin)
            return existingMargin.GetNodeOrNull<VBoxContainer>($"{namePrefix}VisualRoot");

        var margin = new MarginContainer
        {
            Name = marginName,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_bottom", 14);

        var root = new VBoxContainer
        {
            Name = $"{namePrefix}VisualRoot",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        root.AddThemeConstantOverride("separation", 12);
        margin.AddChild(root);
        scroll.AddChild(margin);
        return root;
    }

    private VBoxContainer[] EnumerateVisualRoots() =>
        new[]
        {
            _overviewVisualRoot,
            _attributesVisualRoot,
            _raceVisualRoot,
            _professionsVisualRoot,
            _skillsVisualRoot,
            _equipmentVisualRoot,
            _traitsVisualRoot,
            _achievementsVisualRoot,
        };

    // =========================================================================
    // Tab 0: 概览
    // =========================================================================

    private void BuildOverviewVisualTab(
        PartyMemberState memberState,
        AttributeSnapshot snapshot,
        UnitProgress progression
    )
    {
        if (_overviewVisualRoot == null || !GodotObject.IsInstanceValid(_overviewVisualRoot))
            return;

        _overviewEquipChipsBySlotId.Clear();
        PartyUiStyleFactory.ClearVisualContainer(_overviewVisualRoot);

        // --- Top 2-column strip: Identity dossier & Combat readiness ---
        GridContainer topGrid = CreateVisualGrid(2, hSep: 12, vSep: 12);
        _overviewVisualRoot.AddChild(topGrid);

        topGrid.AddChild(BuildOverviewProfileCard(memberState, progression));
        topGrid.AddChild(BuildOverviewReadinessCard(memberState, snapshot, progression));

        // --- Middle section: Core 6 attributes ---
        _overviewVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader("核心六维", "基础属性", PartyUiStyleFactory.BorderGold)
        );
        GridContainer coreAttrGrid = CreateVisualGrid(3, hSep: 10, vSep: 10);
        _overviewVisualRoot.AddChild(coreAttrGrid);
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
        {
            int score = _get_snapshot_value(snapshot, attributeId);
            string scoreText = snapshot != null && snapshot.HasValue(attributeId) ? score.ToString() : "—";
            string modBadge = FormatAttributeModifierBadge(snapshot, attributeId, includePrefix: false);
            coreAttrGrid.AddChild(
                PartyUiStyleFactory.CreateStatTile(
                    CharacterAttributeDisplayText.GetLabel(attributeId),
                    scoreText,
                    modBadge
                )
            );
        }

        // --- Bottom 2-column strip: Equipped summary & Achievement progress ---
        GridContainer bottomGrid = CreateVisualGrid(2, hSep: 12, vSep: 12);
        _overviewVisualRoot.AddChild(bottomGrid);

        bottomGrid.AddChild(BuildOverviewEquipmentCard(memberState));
        bottomGrid.AddChild(BuildOverviewAchievementCard(progression));
    }

    private PanelContainer BuildOverviewProfileCard(
        PartyMemberState memberState,
        UnitProgress progression
    )
    {
        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: PartyUiStyleFactory.BorderGold,
            highlighted: false,
            padH: 14,
            padV: 12
        );

        HBoxContainer titleRow = CreateVisualHBox(8);
        body.AddChild(titleRow);

        Label nameLabel = CreateVisualLabel(
            memberState.display_name,
            17,
            PartyUiStyleFactory.TextBrightGold,
            wrap: false
        );
        nameLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        nameLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        titleRow.AddChild(nameLabel);

        bool isActive = _activeMemberIds.Contains(memberState.member_id);
        titleRow.AddChild(
            PartyUiStyleFactory.CreatePill(
                isActive ? "上阵" : "替补",
                isActive ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentSlate,
                fontSize: 11
            )
        );

        HFlowContainer rolePills = CreateVisualFlowRow(6, 4);
        if (memberState.member_id == _main_character_member_id)
            rolePills.AddChild(PartyUiStyleFactory.CreatePill("主角", PartyUiStyleFactory.BorderActive, fontSize: 11));
        if (memberState.member_id == _leader_member_id)
            rolePills.AddChild(PartyUiStyleFactory.CreatePill("队长", PartyUiStyleFactory.AccentAmber, fontSize: 11));
        rolePills.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"Lv.{(progression != null ? progression.character_level : 0)}",
                PartyUiStyleFactory.BorderGold,
                fontSize: 11
            )
        );
        rolePills.AddChild(
            PartyUiStyleFactory.CreatePill(
                UiDisplayLabels.ControlMode(memberState.control_mode.ToString()),
                PartyUiStyleFactory.AccentAzure,
                fontSize: 11
            )
        );
        body.AddChild(rolePills);

        body.AddChild(CreateDivider());

        string primaryProfession = ResolvePrimaryProfessionLabel(progression);
        body.AddChild(
            PartyUiStyleFactory.CreateKeyValueRow(
                "主修职业",
                string.IsNullOrEmpty(primaryProfession) ? "未就职" : primaryProfession,
                string.IsNullOrEmpty(primaryProfession)
                    ? PartyUiStyleFactory.TextSubtle
                    : PartyUiStyleFactory.TextGold,
                fontSize: 13
            )
        );

        GDictionary summary = _get_identity_summary(memberState.member_id);
        if (summary.Count > 0)
        {
            string raceLabel = DictString(summary, "race_label", "").StripEdges();
            string subraceLabel = DictString(summary, "subrace_label", "").StripEdges();
            string raceDisplay = string.IsNullOrEmpty(subraceLabel)
                ? raceLabel
                : $"{raceLabel} · {subraceLabel}";
            if (!string.IsNullOrEmpty(raceDisplay))
                body.AddChild(PartyUiStyleFactory.CreateKeyValueRow("种族", raceDisplay, fontSize: 13));

            int ageYears = DictInt(summary, "age_years", 0);
            string ageStage = UiDisplayLabels.AgeStage(
                DictString(summary, "effective_age_stage_label", "")
            );
            string ageDisplay = string.IsNullOrEmpty(ageStage)
                ? $"{ageYears} 岁"
                : $"{ageYears} 岁 · {ageStage}";
            body.AddChild(PartyUiStyleFactory.CreateKeyValueRow("年龄", ageDisplay, fontSize: 13));

            string bodyDisplay =
                $"{UiDisplayLabels.BodySize(DictString(summary, "body_size_category", ""))}（{DictInt(summary, "body_size", 0)}）";
            body.AddChild(PartyUiStyleFactory.CreateKeyValueRow("体型", bodyDisplay, fontSize: 13));

            string bloodline = JoinLabelPair(
                DictString(summary, "bloodline_label", ""),
                DictString(summary, "bloodline_stage_label", "")
            );
            if (!string.IsNullOrEmpty(bloodline))
            {
                body.AddChild(
                    PartyUiStyleFactory.CreateKeyValueRow(
                        "血脉",
                        bloodline,
                        PartyUiStyleFactory.TextGold,
                        fontSize: 13
                    )
                );
            }

            string ascension = JoinLabelPair(
                DictString(summary, "ascension_label", ""),
                DictString(summary, "ascension_stage_label", "")
            );
            if (!string.IsNullOrEmpty(ascension))
            {
                body.AddChild(
                    PartyUiStyleFactory.CreateKeyValueRow(
                        "升华",
                        ascension,
                        PartyUiStyleFactory.AccentAzure,
                        fontSize: 13
                    )
                );
            }
        }
        else
        {
            string bodyDisplay =
                $"{UiDisplayLabels.BodySize(memberState.body_size_category.ToString())}（{memberState.body_size}）";
            body.AddChild(PartyUiStyleFactory.CreateKeyValueRow("体型", bodyDisplay, fontSize: 13));
        }

        return card;
    }

    private PanelContainer BuildOverviewReadinessCard(
        PartyMemberState memberState,
        AttributeSnapshot snapshot,
        UnitProgress progression
    )
    {
        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: PartyUiStyleFactory.BorderGold,
            highlighted: false,
            padH: 14,
            padV: 12
        );

        body.AddChild(CreateVisualLabel("战备与资源", 14, PartyUiStyleFactory.TextGold, wrap: false));

        int hpMax = _get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.HpMax));
        body.AddChild(
            PartyUiStyleFactory.CreateResourceGauge(
                "HP",
                memberState.current_hp,
                hpMax,
                PartyUiStyleFactory.AccentHp,
                height: 20
            )
        );

        int mpMax = _get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.MpMax));
        if (
            _is_combat_resource_visible(
                progression,
                CombatResourceIds.ToStringName(CombatResourceIdKind.Mp),
                memberState.current_mp,
                mpMax
            )
        )
        {
            body.AddChild(
                PartyUiStyleFactory.CreateResourceGauge(
                    "MP",
                    memberState.current_mp,
                    mpMax,
                    PartyUiStyleFactory.AccentMp,
                    height: 20
                )
            );
        }

        int auraMax = _get_snapshot_value(snapshot, AttributeService.ToStringName(AttributeIdKind.AuraMax));
        if (
            _is_combat_resource_visible(
                progression,
                CombatResourceIds.ToStringName(CombatResourceIdKind.Aura),
                memberState.current_aura,
                auraMax
            )
        )
        {
            body.AddChild(
                PartyUiStyleFactory.CreateResourceGauge(
                    "斗气",
                    memberState.current_aura,
                    auraMax,
                    PartyUiStyleFactory.AccentAura,
                    height: 20
                )
            );
        }

        HFlowContainer combatMetrics = CreateVisualFlowRow(6, 6);
        TryAddSnapshotMetricPill(
            combatMetrics,
            snapshot,
            AttributeService.ARMOR_CLASS,
            "护甲 AC",
            PartyUiStyleFactory.AccentAzure,
            signed: false
        );
        TryAddSnapshotMetricPill(
            combatMetrics,
            snapshot,
            AttributeService.ATTACK_BONUS,
            "攻击",
            PartyUiStyleFactory.AccentAmber,
            signed: true
        );
        TryAddSnapshotMetricPill(
            combatMetrics,
            snapshot,
            AttributeService.SPELL_PROFICIENCY_BONUS,
            "施法",
            PartyUiStyleFactory.AccentMp,
            signed: true
        );
        TryAddSnapshotMetricPill(
            combatMetrics,
            snapshot,
            AttributeService.ACTION_POINTS,
            "行动点",
            PartyUiStyleFactory.BorderGold,
            signed: false
        );
        TryAddSnapshotMetricPill(
            combatMetrics,
            snapshot,
            AttributeService.ACTION_THRESHOLD,
            "行动阈值",
            PartyUiStyleFactory.AccentSlate,
            signed: false
        );

        if (combatMetrics.GetChildCount() > 0)
        {
            body.AddChild(CreateDivider());
            body.AddChild(combatMetrics);
        }
        else
        {
            combatMetrics.Free();
        }

        return card;
    }

    private PanelContainer BuildOverviewEquipmentCard(PartyMemberState memberState)
    {
        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            padH: 14,
            padV: 12
        );

        EquipmentState equipmentState = memberState.equipment_state;
        var equippedSlots = new List<(StringName SlotId, EquipmentEntryState Entry)>();
        foreach (StringName slotId in EquipmentRules.GetAllSlotIdsTyped())
        {
            StringName entrySlotId = GetEntrySlotForSlot(equipmentState, slotId);
            if (entrySlotId != (StringName)"" && entrySlotId != slotId)
                continue;
            StringName itemId = GetEquippedItemId(equipmentState, slotId);
            if (itemId == (StringName)"")
                continue;
            EquipmentEntryState entry = equipmentState?.GetEntry(slotId);
            if (entry != null)
                equippedSlots.Add((slotId, entry));
        }

        HBoxContainer headerRow = CreateVisualHBox(8);
        headerRow.AddChild(CreateVisualLabel("当前装备概览", 14, PartyUiStyleFactory.TextGold, wrap: false));
        headerRow.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"{equippedSlots.Count} 件",
                equippedSlots.Count > 0 ? PartyUiStyleFactory.BorderGold : PartyUiStyleFactory.AccentSlate,
                fontSize: 11
            )
        );
        body.AddChild(headerRow);

        PartyManagementMemberView memberView = GetMemberView(memberState.member_id);
        GearSetEvaluationSnapshot gearSets = memberView?.GearSets;
        if (gearSets != null && gearSets.ActiveSets.Count > 0)
        {
            HFlowContainer setStrip = CreateVisualFlowRow(6, 4);
            foreach (GearSetActivationSummary set in gearSets.ActiveSets)
            {
                if (set == null || set.EquippedPieceCount <= 0)
                    continue;
                int activeCount = set.Thresholds.Count(t => t != null && t.IsActive);
                string setName = string.IsNullOrEmpty(set.DisplayName)
                    ? set.GearSetId.ToString()
                    : set.DisplayName;
                string badgeText = activeCount > 0
                    ? $"套装 · {setName} ({set.EquippedPieceCount}/{set.TotalPieceCount})"
                    : $"{setName} ({set.EquippedPieceCount}/{set.TotalPieceCount})";
                setStrip.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        badgeText,
                        activeCount > 0 ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentSlate,
                        fontSize: 11
                    )
                );
            }
            if (setStrip.GetChildCount() > 0)
                body.AddChild(setStrip);
            else
                setStrip.Free();
        }

        if (equippedSlots.Count == 0)
        {
            body.AddChild(CreateVisualLabel("尚未装备任何物品。", 13, PartyUiStyleFactory.TextSubtle));
            return card;
        }

        HFlowContainer itemChips = CreateVisualFlowRow(6, 6);
        foreach ((StringName slotId, EquipmentEntryState entry) in equippedSlots)
        {
            ItemDefinition itemDef = GetTypedObject(_itemDefinitions, entry.item_id);
            EquipmentInstanceState instance = entry.GetEquipmentInstance();
            int rarity = instance?.rarity ?? 0;
            bool isWorldUnique = WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(itemDef);
            Color accent = ItemSlotTile.GetRarityAccentColor(
                rarity,
                isEquipment: true,
                isSkillBook: false,
                isWorldUnique: isWorldUnique
            );

            var chip = new PanelContainer
            {
                Name = $"OverviewEquipChip_{slotId}",
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            chip.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.RecessBg,
                    border: new Color(accent.R, accent.G, accent.B, 0.58f),
                    padH: 7,
                    padV: 5,
                    cornerRadius: 3
                )
            );
            HBoxContainer chipRow = CreateVisualHBox(6);
            chipRow.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            chip.AddChild(chipRow);

            string itemName = _get_item_display_name(entry.item_id);
            chipRow.AddChild(
                PartyUiStyleFactory.CreateIconBox(this, itemDef?.IconAssetId, itemName, accent, 26)
            );

            VBoxContainer textCol = CreateVisualVBox(1);
            textCol.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            textCol.AddChild(
                CreateVisualLabel(
                    itemName,
                    12,
                    accent.Lerp(PartyUiStyleFactory.TextIvory, 0.40f),
                    wrap: false
                )
            );
            textCol.AddChild(
                CreateVisualLabel(
                    EquipmentRules.GetSlotLabel(slotId),
                    11,
                    PartyUiStyleFactory.TextSubtle,
                    wrap: false
                )
            );
            chipRow.AddChild(textCol);
            SetSubtreeMouseIgnore(chipRow);

            StringName capturedSlotId = slotId;
            _overviewEquipChipsBySlotId[slotId] = chip;
            chip.MouseEntered += () => ShowOverviewEquipmentHoverTooltip(capturedSlotId, chip);
            chip.MouseExited += () =>
                HideEquipmentHoverByKey(BuildOverviewHoverKey(capturedSlotId));
            itemChips.AddChild(chip);
        }
        body.AddChild(itemChips);

        return card;
    }

    private PanelContainer BuildOverviewAchievementCard(UnitProgress progression)
    {
        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            padH: 14,
            padV: 12
        );

        body.AddChild(CreateVisualLabel("成就进度摘要", 14, PartyUiStyleFactory.TextGold, wrap: false));

        if (progression == null || _achievement_defs.Count == 0)
        {
            body.AddChild(CreateVisualLabel("暂无成就数据。", 13, PartyUiStyleFactory.TextSubtle));
            return card;
        }

        int unlockedCount = 0;
        var inProgress = new List<AchievementProgressPreview>();
        string recentUnlockedName = "";
        int recentUnlockedTime = 0;

        foreach (StringName achievementId in GetSortedKeys(_achievement_defs))
        {
            AchievementDefinition achievementDef = GetTypedObject(_achievement_defs, achievementId);
            if (achievementDef == null)
                continue;

            AchievementProgressState state = progression.GetAchievementProgressState(achievementId);
            if (state != null && state.is_unlocked)
            {
                unlockedCount += 1;
                int unlockedAt = state.unlocked_at_unix_time;
                if (unlockedAt >= recentUnlockedTime)
                {
                    recentUnlockedTime = unlockedAt;
                    recentUnlockedName = achievementDef.DisplayName;
                }
                continue;
            }

            int currentValue = state?.current_value ?? 0;
            if (currentValue <= 0)
                continue;
            int threshold = Mathf.Max(achievementDef.Threshold, 1);
            inProgress.Add(
                new AchievementProgressPreview(
                    achievementDef.DisplayName,
                    currentValue,
                    achievementDef.Threshold,
                    currentValue / (float)threshold
                )
            );
        }

        inProgress.Sort(
            (left, right) =>
            {
                int ratioCompare = right.ProgressRatio.CompareTo(left.ProgressRatio);
                return ratioCompare != 0
                    ? ratioCompare
                    : string.CompareOrdinal(left.DisplayName, right.DisplayName);
            }
        );

        HFlowContainer statsRow = CreateVisualFlowRow(6, 4);
        statsRow.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"已解锁 {unlockedCount}",
                unlockedCount > 0 ? PartyUiStyleFactory.BorderActive : PartyUiStyleFactory.AccentSlate,
                fontSize: 12
            )
        );
        statsRow.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"进行中 {inProgress.Count}",
                inProgress.Count > 0 ? PartyUiStyleFactory.AccentAzure : PartyUiStyleFactory.AccentSlate,
                fontSize: 12
            )
        );
        body.AddChild(statsRow);

        body.AddChild(
            PartyUiStyleFactory.CreateKeyValueRow(
                "最近解锁",
                string.IsNullOrEmpty(recentUnlockedName) ? "暂无" : recentUnlockedName,
                string.IsNullOrEmpty(recentUnlockedName)
                    ? PartyUiStyleFactory.TextSubtle
                    : PartyUiStyleFactory.TextBrightGold,
                fontSize: 13
            )
        );

        if (inProgress.Count == 0)
        {
            body.AddChild(CreateVisualLabel("当前无进行中成就条目。", 12, PartyUiStyleFactory.TextSubtle));
            return card;
        }

        body.AddChild(CreateDivider());
        int previewCount = Mathf.Min(inProgress.Count, 3);
        for (int index = 0; index < previewCount; index++)
        {
            AchievementProgressPreview entry = inProgress[index];
            VBoxContainer progressRow = CreateVisualVBox(3);
            progressRow.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow(
                    entry.DisplayName,
                    $"{entry.CurrentValue} / {entry.Threshold}",
                    PartyUiStyleFactory.TextIvory,
                    fontSize: 12
                )
            );
            progressRow.AddChild(
                PartyUiStyleFactory.CreateProgressBar(
                    entry.CurrentValue,
                    Math.Max(entry.Threshold, 1),
                    PartyUiStyleFactory.AccentAzure,
                    height: 6
                )
            );
            body.AddChild(progressRow);
        }

        return card;
    }

    // =========================================================================
    // Tab 1: 属性
    // =========================================================================

    private void BuildAttributesVisualTab(PartyMemberState memberState, AttributeSnapshot snapshot)
    {
        if (_attributesVisualRoot == null || !GodotObject.IsInstanceValid(_attributesVisualRoot))
            return;

        PartyUiStyleFactory.ClearVisualContainer(_attributesVisualRoot);

        // --- Section 1: Base 6 Attributes ---
        _attributesVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader("基础六维", "主属性与调整值", PartyUiStyleFactory.BorderGold)
        );
        if (snapshot == null)
        {
            _attributesVisualRoot.AddChild(PartyUiStyleFactory.CreateEmptyStateCard("暂无属性数据。"));
        }
        else
        {
            GridContainer baseGrid = CreateVisualGrid(3, hSep: 10, vSep: 10);
            _attributesVisualRoot.AddChild(baseGrid);
            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            {
                string valueText = snapshot.HasValue(attributeId)
                    ? snapshot.GetValue(attributeId).ToString()
                    : "—";
                string modBadge = FormatAttributeModifierBadge(snapshot, attributeId, includePrefix: true);
                baseGrid.AddChild(
                    PartyUiStyleFactory.CreateStatTile(
                        CharacterAttributeDisplayText.GetLabel(attributeId),
                        valueText,
                        modBadge
                    )
                );
            }
        }

        // --- Section 2: Combat & Resource Attributes ---
        IReadOnlyList<GameRuntimeCharacterInfoEntry> combatEntries =
            GameRuntimeCharacterInfoBuilder.BuildCombatAttributeEntries(snapshot);
        _attributesVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader("资源与战斗属性", null, PartyUiStyleFactory.AccentAzure)
        );
        (PanelContainer combatCard, VBoxContainer combatBody) = PartyUiStyleFactory.CreateCard(
            padH: 14,
            padV: 11
        );
        _attributesVisualRoot.AddChild(combatCard);

        bool onlyEmptyCombatNote =
            combatEntries.Count == 1
            && combatEntries[0].Kind != GameRuntimeCharacterInfoEntryKind.Pair;
        if (combatEntries.Count == 0 || onlyEmptyCombatNote)
        {
            combatBody.AddChild(
                CreateVisualLabel(
                    combatEntries.Count == 1 ? combatEntries[0].Text : "暂无战斗属性数据。",
                    13,
                    PartyUiStyleFactory.TextSubtle
                )
            );
        }
        else
        {
            GridContainer combatGrid = CreateVisualGrid(2, hSep: 10, vSep: 6);
            combatBody.AddChild(combatGrid);
            foreach (GameRuntimeCharacterInfoEntry entry in combatEntries)
            {
                (PanelContainer cell, VBoxContainer cellBody) = CreateRecessBlock(padH: 10, padV: 6);
                if (entry.Kind == GameRuntimeCharacterInfoEntryKind.Pair)
                {
                    cellBody.AddChild(
                        PartyUiStyleFactory.CreateKeyValueRow(
                            entry.Label,
                            entry.Value,
                            PartyUiStyleFactory.TextIvory,
                            fontSize: 13
                        )
                    );
                }
                else
                {
                    cellBody.AddChild(CreateVisualLabel(entry.Text, 13, PartyUiStyleFactory.TextMuted));
                }
                combatGrid.AddChild(cell);
            }
        }

        // --- Section 3: Practice (修炼 · 六维容器与拓印词条) ---
        BuildPracticeVisualSection(memberState.member_id);

        // --- Section 4: Fate & Luck (命运与幸运) ---
        _attributesVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader("命运与幸运", "气运修正", PartyUiStyleFactory.BorderGold)
        );
        GridContainer fateGrid = CreateVisualGrid(5, hSep: 8, vSep: 8);
        _attributesVisualRoot.AddChild(fateGrid);

        AddLuckTile(fateGrid, "出生隐藏幸运", memberState.GetHiddenLuckAtBirth());
        AddLuckTile(fateGrid, "信仰幸运加值", memberState.GetFaithLuckBonus());
        AddLuckTile(fateGrid, "有效幸运", memberState.GetEffectiveLuck());
        AddLuckTile(fateGrid, "战斗幸运", memberState.GetCombatLuckScore());
        AddLuckTile(fateGrid, "掉落幸运", memberState.GetDropLuck());
    }

    partial void RefreshPracticeVisualSectionOnly()
    {
        if (_details_tabs != null && !_visualTabsInitialized)
            SetupVisualTabs();

        PartyMemberState memberState = _resolve_member_state(_selected_member_id);
        if (memberState == null)
            return;

        if (
            _practiceVisualSectionRoot == null
            || !GodotObject.IsInstanceValid(_practiceVisualSectionRoot)
            || _practiceVisualSectionRoot.GetParent() != _attributesVisualRoot
        )
        {
            BuildAttributesVisualTab(memberState, _build_attribute_snapshot(memberState));
            return;
        }

        PopulatePracticeVisualSection(memberState.member_id);
    }

    private void BuildPracticeVisualSection(StringName memberId)
    {
        if (_attributesVisualRoot == null || !GodotObject.IsInstanceValid(_attributesVisualRoot))
            return;

        if (
            _practiceVisualSectionRoot == null
            || !GodotObject.IsInstanceValid(_practiceVisualSectionRoot)
            || _practiceVisualSectionRoot.GetParent() != _attributesVisualRoot
        )
        {
            _practiceVisualSectionRoot = CreateVisualVBox(10);
            _practiceVisualSectionRoot.Name = "PracticeVisualSectionRoot";
            _attributesVisualRoot.AddChild(_practiceVisualSectionRoot);
        }

        PopulatePracticeVisualSection(memberId);
    }

    private void PopulatePracticeVisualSection(StringName memberId)
    {
        if (
            _practiceVisualSectionRoot == null
            || !GodotObject.IsInstanceValid(_practiceVisualSectionRoot)
        )
            return;

        PartyUiStyleFactory.ClearVisualContainer(_practiceVisualSectionRoot);

        PartyManagementMemberView view = GetMemberView(memberId);
        PracticeTrackSnapshot mp = view?.MpPractice;
        PracticeTrackSnapshot aura = view?.AuraPractice;
        PracticeTrackSnapshot availablePractice = mp ?? aura;
        PracticeHarmonySnapshot harmony = mp?.Harmony ?? aura?.Harmony;
        PartyPracticeManagementContext management = _partyView?.PracticeManagement;
        bool canManage = management is { CanManage: true };
        string disabledReason = !string.IsNullOrWhiteSpace(management?.DisabledReason)
            ? management.DisabledReason.Trim()
            : "需身处安全据点内，方可切换主修功法或调整自由拓印槽。";

        string headerBadge = harmony != null && harmony.Tier > 0
            ? $"心气相通 · 第 {harmony.Tier} 重"
            : "六维容器";
        Color headerAccent = harmony != null && harmony.Tier > 0
            ? PartyUiStyleFactory.AccentEmerald
            : PartyUiStyleFactory.BorderGold;

        _practiceVisualSectionRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader("修炼 · 六维容器与拓印词条", headerBadge, headerAccent)
        );

        // Harmony & Post-battle weakness banner strip
        HFlowContainer stateBanners = CreateVisualFlowRow(8, 6);
        if (harmony != null && harmony.Tier > 0)
        {
            string aspectText = harmony.PrimalAspect switch
            {
                PrimalAspectKind.JudgementBlade => "混元【裁决剑罡相】",
                PrimalAspectKind.AdamantBastion => "混元【不动金刚相】",
                PrimalAspectKind.EternalSpring => "混元【生生济世相】",
                PrimalAspectKind.StarfireCataclysm => "混元【焚星狂澜相】",
                _ => "",
            };
            stateBanners.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"心气相通：第 {harmony.Tier} 重",
                    PartyUiStyleFactory.AccentEmerald,
                    fontSize: 12
                )
            );
            if (harmony.IsSkewedFallback)
            {
                stateBanners.AddChild(
                    PartyUiStyleFactory.CreatePill("双池偏盛降阶", PartyUiStyleFactory.AccentAmber, fontSize: 12)
                );
            }
            if (!string.IsNullOrEmpty(aspectText))
            {
                stateBanners.AddChild(
                    PartyUiStyleFactory.CreatePill(aspectText, PartyUiStyleFactory.BorderActive, fontSize: 12)
                );
            }
        }
        else
        {
            stateBanners.AddChild(
                PartyUiStyleFactory.CreatePill("心气相通：尚未形成", PartyUiStyleFactory.AccentSlate, fontSize: 12)
            );
        }

        if (availablePractice is { PostBattleWeaknessSteps: > 0 })
        {
            stateBanners.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"残烛温养期 · 剩余 {availablePractice.PostBattleWeaknessSteps} 世界步（旅店整备可立即平复）",
                    PartyUiStyleFactory.AccentCrimson,
                    fontSize: 12
                )
            );
        }
        _practiceVisualSectionRoot.AddChild(stateBanners);

        // Settlement management status banner
        _practiceVisualSectionRoot.AddChild(
            BuildPracticeLocationBanner(management, canManage, disabledReason)
        );

        // Recent action feedback banner
        if (!string.IsNullOrWhiteSpace(_practiceFeedbackText))
        {
            _practiceVisualSectionRoot.AddChild(
                BuildPracticeFeedbackBanner(_practiceFeedbackText, _practiceFeedbackIsError)
            );
        }

        // Dual-track cards: 冥想 & 斗气
        GridContainer tracksGrid = CreateVisualGrid(2, hSep: 12, vSep: 12);
        _practiceVisualSectionRoot.AddChild(tracksGrid);
        tracksGrid.AddChild(
            BuildPracticeTrackCard(
                memberId,
                "mp",
                PracticeGrowthService.TrackMeditation,
                "冥想",
                mp,
                PartyUiStyleFactory.AccentMp,
                canManage,
                disabledReason
            )
        );
        tracksGrid.AddChild(
            BuildPracticeTrackCard(
                memberId,
                "aura",
                PracticeGrowthService.TrackCultivation,
                "斗气",
                aura,
                PartyUiStyleFactory.AccentAura,
                canManage,
                disabledReason
            )
        );

        // Footer summary & personal comprehended affix library
        if (availablePractice != null)
        {
            _practiceVisualSectionRoot.AddChild(
                BuildPracticeComprehendedFooter(availablePractice)
            );
        }
    }

    private static PanelContainer BuildPracticeLocationBanner(
        PartyPracticeManagementContext management,
        bool canManage,
        string disabledReason
    )
    {
        Color accent = canManage ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentAmber;
        Color bg = canManage ? PartyUiStyleFactory.CardHighlightBg : PartyUiStyleFactory.CardMutedBg;

        var banner = new PanelContainer
        {
            Name = "PracticeLocationBanner",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        banner.AddThemeStyleboxOverride(
            "panel",
            PartyUiStyleFactory.CreateCardStyle(
                bg: bg,
                leftAccentWidth: 3,
                leftAccentColor: accent,
                padH: 12,
                padV: 8,
                cornerRadius: 3
            )
        );

        VBoxContainer body = CreateVisualVBox(4);
        banner.AddChild(body);

        if (canManage)
        {
            string settlementName = string.IsNullOrWhiteSpace(management?.SettlementDisplayName)
                ? "安全据点"
                : management.SettlementDisplayName.Trim();
            body.AddChild(
                CreateVisualLabel(
                    $"安全据点 · {settlementName}  ·  可直接切换主修功法与调整自由拓印槽",
                    13,
                    PartyUiStyleFactory.TextBrightGold,
                    wrap: true
                )
            );
            body.AddChild(
                CreateVisualLabel(
                    "切换主修将进入经脉调息（期间本命槽照常生效，自由槽暂挂；旅店整备或潜修可立即清零）",
                    11,
                    PartyUiStyleFactory.TextMuted,
                    wrap: true
                )
            );
        }
        else
        {
            body.AddChild(
                CreateVisualLabel(
                    $"当前仅可查看 · {disabledReason}",
                    12,
                    PartyUiStyleFactory.AccentAmber.Lerp(PartyUiStyleFactory.TextIvory, 0.45f),
                    wrap: true
                )
            );
        }

        return banner;
    }

    private static PanelContainer BuildPracticeFeedbackBanner(string message, bool isError)
    {
        Color accent = isError ? PartyUiStyleFactory.AccentCrimson : PartyUiStyleFactory.AccentEmerald;
        (PanelContainer banner, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: accent,
            highlighted: !isError,
            padH: 12,
            padV: 8
        );
        banner.Name = "PracticeFeedbackBanner";

        HBoxContainer row = CreateVisualHBox(8);
        row.AddChild(
            PartyUiStyleFactory.CreatePill(
                isError ? "操作受限" : "已生效",
                accent,
                fontSize: 11
            )
        );
        Label textLabel = CreateVisualLabel(
            message,
            12,
            isError
                ? PartyUiStyleFactory.AccentCrimson.Lerp(PartyUiStyleFactory.TextIvory, 0.45f)
                : PartyUiStyleFactory.TextIvory,
            wrap: true
        );
        textLabel.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(textLabel);
        body.AddChild(row);
        return banner;
    }

    private string ResolvePracticeMethodIconId(StringName skillId, StringName snapshotIconId)
    {
        if (snapshotIconId != null && snapshotIconId != (StringName)"")
            return snapshotIconId.ToString();
        SkillDefinition skillDef = GetTypedObject(_skill_definitions, skillId);
        if (skillDef != null && skillDef.IconId != (StringName)"")
            return skillDef.IconId.ToString();
        return "";
    }

    private string ResolvePracticeMethodDescription(StringName skillId, string snapshotDescription)
    {
        if (!string.IsNullOrWhiteSpace(snapshotDescription))
            return snapshotDescription.Trim();
        SkillDefinition skillDef = GetTypedObject(_skill_definitions, skillId);
        return string.IsNullOrWhiteSpace(skillDef?.Description) ? "" : skillDef.Description.Trim();
    }

    private static Color ResolvePracticeTierAccentColor(int tier, Color trackAccent) =>
        tier switch
        {
            <= 0 => trackAccent.Lerp(PartyUiStyleFactory.AccentSlate, 0.25f),
            1 => PartyUiStyleFactory.AccentAzure,
            2 => PartyUiStyleFactory.AccentAmber,
            _ => PartyUiStyleFactory.BorderActive,
        };

    private static Color ResolvePracticeRateAccentColor(int percent) =>
        percent > 100
            ? PartyUiStyleFactory.AccentEmerald
            : percent < 100
                ? PartyUiStyleFactory.AccentAmber
                : PartyUiStyleFactory.AccentSlate;

    private static string FormatPracticeAttributePair(
        StringName primaryAttributeId,
        StringName secondaryAttributeId
    )
    {
        string primaryLabel = CharacterAttributeDisplayText.GetLabel(primaryAttributeId);
        return secondaryAttributeId != (StringName)""
            ? $"主 {primaryLabel} · 辅 {CharacterAttributeDisplayText.GetLabel(secondaryAttributeId)}"
            : $"主 {primaryLabel}";
    }

    private static string FormatPracticeDailyWork(decimal dailyWork) =>
        dailyWork == 0m || dailyWork >= 0.01m
            ? dailyWork.ToString("0.##")
            : dailyWork.ToString("0.####");

    private static string BuildPracticeMethodTooltip(
        string displayName,
        string tierLabel,
        int level,
        string attrText,
        int? velocityPercent,
        int? recoveryPercent,
        string innateAffixLabel,
        string description
    )
    {
        var lines = new List<string> { $"《{displayName}》 · {tierLabel} · Lv.{level}" };
        if (!string.IsNullOrWhiteSpace(attrText))
        {
            string statLine = velocityPercent.HasValue && recoveryPercent.HasValue
                ? $"{attrText}  ·  功量 {velocityPercent.Value}%  ·  回复 {recoveryPercent.Value}%"
                : attrText;
            lines.Add(statLine);
        }
        if (!string.IsNullOrWhiteSpace(innateAffixLabel))
            lines.Add($"本命词条：{innateAffixLabel}");
        if (!string.IsNullOrWhiteSpace(description))
            lines.Add(description);
        return string.Join("\n", lines);
    }

    private static PanelContainer CreatePracticeKpiTile(
        string nodeName,
        string labelText,
        string primaryValue,
        Color primaryColor,
        string unitSuffix,
        string tooltipText,
        Control bottomContent = null
    )
    {
        var tile = new PanelContainer
        {
            Name = nodeName,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
            TooltipText = tooltipText ?? "",
        };
        tile.AddThemeStyleboxOverride(
            "panel",
            PartyUiStyleFactory.CreateCardStyle(
                bg: PartyUiStyleFactory.RecessBg,
                border: PartyUiStyleFactory.BorderSubtle,
                padH: 7,
                padV: 6,
                cornerRadius: 3
            )
        );

        VBoxContainer body = CreateVisualVBox(3);
        tile.AddChild(body);

        Label microLabel = CreateVisualLabel(
            labelText,
            10,
            PartyUiStyleFactory.TextMuted,
            wrap: false
        );
        microLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        microLabel.ClipText = true;
        microLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        body.AddChild(microLabel);

        HBoxContainer valueRow = CreateVisualHBox(3);
        Label valueLabel = CreateVisualLabel(primaryValue, 16, primaryColor, wrap: false);
        valueLabel.SizeFlagsVertical = Control.SizeFlags.Fill;
        valueLabel.VerticalAlignment = VerticalAlignment.Bottom;
        if (string.IsNullOrWhiteSpace(unitSuffix))
        {
            valueLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            valueLabel.ClipText = true;
            valueLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        valueRow.AddChild(valueLabel);

        if (!string.IsNullOrWhiteSpace(unitSuffix))
        {
            Label suffixLabel = CreateVisualLabel(
                unitSuffix,
                11,
                PartyUiStyleFactory.TextMuted,
                wrap: false
            );
            suffixLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            suffixLabel.SizeFlagsVertical = Control.SizeFlags.Fill;
            suffixLabel.VerticalAlignment = VerticalAlignment.Bottom;
            suffixLabel.ClipText = true;
            suffixLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            valueRow.AddChild(suffixLabel);
        }
        body.AddChild(valueRow);

        if (bottomContent != null)
            body.AddChild(bottomContent);

        return tile;
    }

    private PanelContainer BuildPracticeTrackCard(
        StringName memberId,
        string trackKey,
        StringName trackId,
        string trackLabel,
        PracticeTrackSnapshot practice,
        Color accentColor,
        bool canManage,
        string disabledReason
    )
    {
        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: practice != null ? accentColor : PartyUiStyleFactory.BorderMuted,
            highlighted: false,
            padH: 12,
            padV: 11
        );
        card.Name = $"PracticeTrackCard_{trackKey}";

        if (practice == null)
        {
            body.AddChild(CreateVisualLabel(trackLabel, 15, PartyUiStyleFactory.TextGold, wrap: false));
            body.AddChild(CreateVisualLabel("尚未装备主修功法。", 13, PartyUiStyleFactory.TextSubtle));
            return card;
        }

        string activeDisplayName = string.IsNullOrWhiteSpace(practice.DisplayName)
            ? practice.SkillId.ToString()
            : practice.DisplayName;
        string tierLabel = PracticeGrowthService.GetTierDisplayName(practice.Tier);
        Color tierAccent = ResolvePracticeTierAccentColor(practice.Tier, accentColor);
        string activeIconId = ResolvePracticeMethodIconId(practice.SkillId, practice.IconId);
        string activeDescription = ResolvePracticeMethodDescription(
            practice.SkillId,
            practice.Description
        );

        PracticeMethodCandidateSnapshot activeCandidate = null;
        if (practice.LearnedMethods != null)
        {
            foreach (PracticeMethodCandidateSnapshot candidate in practice.LearnedMethods)
            {
                if (candidate != null && (candidate.IsActive || candidate.SkillId == practice.SkillId))
                {
                    activeCandidate = candidate;
                    break;
                }
            }
        }

        string activeAttrText = activeCandidate != null
            ? FormatPracticeAttributePair(
                activeCandidate.PrimaryAttributeId,
                activeCandidate.SecondaryAttributeId
            )
            : "";
        string activeInnateAffixLabel = activeCandidate != null
            ? (
                !string.IsNullOrWhiteSpace(activeCandidate.InnateAffixDisplayName)
                    ? activeCandidate.InnateAffixDisplayName
                    : activeCandidate.InnateAffixId.ToString()
            )
            : "";
        string activeTooltip = BuildPracticeMethodTooltip(
            activeDisplayName,
            tierLabel,
            practice.Level,
            activeAttrText,
            activeCandidate?.VelocityPercent,
            activeCandidate?.RecoveryPercent,
            activeInnateAffixLabel,
            activeDescription
        );

        // A. Active Method Hero Header
        HBoxContainer heroRow = CreateVisualHBox(10);
        heroRow.Name = $"PracticeTrackHero_{trackKey}";
        body.AddChild(heroRow);

        Color activeIconBorder = practice.Tier >= 3
            ? PartyUiStyleFactory.BorderActive
            : tierAccent.Lerp(PartyUiStyleFactory.BorderActive, 0.35f);
        PanelContainer activeIconBox = PartyUiStyleFactory.CreateIconBox(
            this,
            activeIconId,
            activeDisplayName,
            activeIconBorder,
            56
        );
        activeIconBox.Name = $"PracticeTrackIcon_{trackKey}";
        activeIconBox.TooltipText = activeTooltip;
        heroRow.AddChild(activeIconBox);

        VBoxContainer heroInfoCol = CreateVisualVBox(4);
        heroRow.AddChild(heroInfoCol);

        HBoxContainer titleRow = CreateVisualHBox(5);
        titleRow.AddChild(PartyUiStyleFactory.CreateCompactPill(trackLabel, accentColor, fontSize: 11));

        Label titleLabel = CreateVisualLabel(
            activeDisplayName,
            17,
            PartyUiStyleFactory.TextBrightGold,
            wrap: false
        );
        titleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        titleLabel.VerticalAlignment = VerticalAlignment.Center;
        titleLabel.ClipText = true;
        titleLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        titleRow.AddChild(titleLabel);

        titleRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                $"Lv.{practice.Level}",
                PartyUiStyleFactory.BorderActive,
                fontSize: 11
            )
        );
        titleRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(tierLabel, tierAccent, fontSize: 11)
        );
        heroInfoCol.AddChild(titleRow);

        HFlowContainer metaPills = CreateVisualFlowRow(5, 3);
        metaPills.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                "主修",
                PartyUiStyleFactory.BorderActive,
                bgOverride: PartyUiStyleFactory.CardHighlightBg,
                fontSize: 11
            )
        );
        metaPills.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                $"同轨已学 {practice.LearnedMethodIds.Count} 门",
                PartyUiStyleFactory.AccentSlate,
                fontSize: 11
            )
        );
        if (practice.IsAttuning)
        {
            metaPills.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"调息剩 {practice.AttunementRemainingSteps} 步 · 自由槽暂挂",
                    PartyUiStyleFactory.AccentAmber,
                    fontSize: 11
                )
            );
        }
        heroInfoCol.AddChild(metaPills);

        if (activeCandidate != null)
        {
            string heroHighlight = !string.IsNullOrWhiteSpace(activeInnateAffixLabel)
                ? $"{activeAttrText}  ·  本命：{activeInnateAffixLabel}"
                : activeAttrText;
            Label highlightLabel = CreateVisualLabel(
                heroHighlight,
                11,
                PartyUiStyleFactory.TextGold.Lerp(PartyUiStyleFactory.TextIvory, 0.35f),
                wrap: true
            );
            heroInfoCol.AddChild(highlightLabel);
        }

        // B. Prominent Pool Gauge + 3-Column KPI Stat Tiles + Compact Mastery Bar
        body.AddChild(
            PartyUiStyleFactory.CreateResourceGauge(
                "当前可用池",
                practice.Current,
                practice.EffectiveMaximum,
                accentColor,
                height: 22
            )
        );

        double efficiency = PracticeGrowthRules.Efficiency(
            practice.Capacity,
            practice.Threshold,
            practice.CurveFlags
        );
        GridContainer kpiGrid = CreateVisualGrid(3, hSep: 6, vSep: 6);
        body.AddChild(kpiGrid);

        var capBarSlot = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            CustomMinimumSize = new Vector2(0, 14),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        capBarSlot.AddChild(
            PartyUiStyleFactory.CreateProgressBar(
                practice.Capacity,
                Math.Max(practice.Threshold, Math.Max(practice.Capacity, 1)),
                PartyUiStyleFactory.BorderGold,
                height: 5
            )
        );
        kpiGrid.AddChild(
            CreatePracticeKpiTile(
                $"PracticeStatTile_{trackKey}_capacity",
                "永久容量 / 软阈值",
                practice.Capacity.ToString(),
                PartyUiStyleFactory.TextBrightGold,
                $"/ {practice.Threshold}",
                $"永久容量 {practice.Capacity} / 软阈值 {practice.Threshold}",
                capBarSlot
            )
        );

        Control recoverySub = activeCandidate != null
            ? CreateVisualLabel(
                $"回复系数 {activeCandidate.RecoveryPercent}%",
                10,
                ResolvePracticeRateAccentColor(activeCandidate.RecoveryPercent)
                    .Lerp(PartyUiStyleFactory.TextIvory, 0.35f),
                wrap: false
            )
            : CreateVisualLabel("日均自然回充", 10, PartyUiStyleFactory.TextSubtle, wrap: false);
        if (recoverySub is Label recoverySubLabel)
        {
            recoverySubLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            recoverySubLabel.ClipText = true;
            recoverySubLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        kpiGrid.AddChild(
            CreatePracticeKpiTile(
                $"PracticeStatTile_{trackKey}_recovery",
                "自然日回复",
                $"+{practice.DailyRecovery:0.##}",
                PartyUiStyleFactory.AccentEmerald,
                "/日",
                $"自然日回复 +{practice.DailyRecovery:0.##} / 日",
                recoverySub
            )
        );

        Color efficiencyColor = efficiency >= 0.8
            ? PartyUiStyleFactory.AccentEmerald
            : PartyUiStyleFactory.AccentAmber;
        Label efficiencyLabel = CreateVisualLabel(
            $"效率 {efficiency:0.#%}",
            10,
            efficiencyColor.Lerp(PartyUiStyleFactory.TextIvory, 0.25f),
            wrap: false
        );
        efficiencyLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        efficiencyLabel.ClipText = true;
        efficiencyLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        kpiGrid.AddChild(
            CreatePracticeKpiTile(
                $"PracticeStatTile_{trackKey}_work",
                "每日功量",
                $"+{FormatPracticeDailyWork(practice.DailyWork)}",
                PartyUiStyleFactory.AccentAzure,
                "",
                $"每日基础功量 +{practice.DailyWork:0.####} · 吸收效率 {efficiency:0.##%}",
                efficiencyLabel
            )
        );

        // Compact Mastery Bar
        VBoxContainer masteryBlock = CreateVisualVBox(3);
        if (practice.MasteryRequired > 0)
        {
            masteryBlock.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow(
                    "功法熟练度",
                    $"{practice.Mastery:0.##} / {practice.MasteryRequired:0.##}",
                    PartyUiStyleFactory.TextIvory,
                    fontSize: 12
                )
            );
            masteryBlock.AddChild(
                PartyUiStyleFactory.CreateProgressBar(
                    (double)practice.Mastery,
                    (double)practice.MasteryRequired,
                    PartyUiStyleFactory.AccentEmerald,
                    height: 6
                )
            );
        }
        else
        {
            masteryBlock.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow(
                    "功法熟练度",
                    "已臻 5 级圆满",
                    PartyUiStyleFactory.TextBrightGold,
                    fontSize: 12
                )
            );
            masteryBlock.AddChild(
                PartyUiStyleFactory.CreateProgressBar(1.0, 1.0, PartyUiStyleFactory.BorderActive, height: 6)
            );
        }
        body.AddChild(masteryBlock);

        // C. Visual Learned Methods Workbench
        IReadOnlyList<PracticeMethodCandidateSnapshot> learnedMethods = practice.LearnedMethods;
        if (learnedMethods != null && learnedMethods.Count > 0)
        {
            body.AddChild(CreateDivider());
            VBoxContainer methodsSection = CreateVisualVBox(6);
            methodsSection.Name = $"PracticeMethodList_{trackKey}";

            HBoxContainer methodsHeader = CreateVisualHBox(6);
            Label methodsTitle = CreateVisualLabel(
                "同轨已学功法",
                13,
                PartyUiStyleFactory.TextGold,
                wrap: false
            );
            methodsTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            methodsTitle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            methodsTitle.VerticalAlignment = VerticalAlignment.Center;
            methodsHeader.AddChild(methodsTitle);

            methodsHeader.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"{learnedMethods.Count} 门",
                    PartyUiStyleFactory.AccentSlate,
                    fontSize: 11
                )
            );
            if (practice.SwitchAttunementSteps > 0)
            {
                methodsHeader.AddChild(
                    PartyUiStyleFactory.CreateCompactPill(
                        $"切法调息 {practice.SwitchAttunementSteps} 步",
                        PartyUiStyleFactory.AccentAmber,
                        fontSize: 11
                    )
                );
            }
            methodsSection.AddChild(methodsHeader);

            foreach (PracticeMethodCandidateSnapshot candidate in learnedMethods)
            {
                if (candidate == null)
                    continue;
                methodsSection.AddChild(
                    BuildPracticeMethodCandidateRow(
                        memberId,
                        trackKey,
                        trackId,
                        trackLabel,
                        practice,
                        candidate,
                        accentColor,
                        canManage,
                        disabledReason
                    )
                );
            }

            if (learnedMethods.Count == 1)
            {
                methodsSection.AddChild(
                    CreateVisualLabel(
                        "学习更多同轨功法后，可在此一键切换主修。",
                        11,
                        PartyUiStyleFactory.TextSubtle,
                        wrap: true
                    )
                );
            }

            body.AddChild(methodsSection);
        }

        // D. Practice Affix Slots
        if (practice.Slots != null && practice.Slots.Count > 0)
        {
            body.AddChild(CreateDivider());
            VBoxContainer slotsSection = CreateVisualVBox(6);
            slotsSection.Name = $"PracticeSlots_{trackKey}";
            slotsSection.AddChild(
                CreateVisualLabel("拓印词条槽位", 13, PartyUiStyleFactory.TextGold, wrap: false)
            );

            foreach (PracticeSlotSnapshot slot in practice.Slots)
            {
                if (slot == null)
                    continue;
                slotsSection.AddChild(
                    BuildPracticeSlotCard(
                        memberId,
                        trackKey,
                        practice,
                        slot,
                        canManage,
                        disabledReason
                    )
                );
            }

            body.AddChild(slotsSection);
        }

        return card;
    }

    private PanelContainer BuildPracticeMethodCandidateRow(
        StringName memberId,
        string trackKey,
        StringName trackId,
        string trackLabel,
        PracticeTrackSnapshot practice,
        PracticeMethodCandidateSnapshot candidate,
        Color accentColor,
        bool canManage,
        string disabledReason
    )
    {
        string candidateName = string.IsNullOrWhiteSpace(candidate.DisplayName)
            ? candidate.SkillId.ToString()
            : candidate.DisplayName;
        string tierLabel = PracticeGrowthService.GetTierDisplayName(candidate.Tier);
        Color tierAccent = ResolvePracticeTierAccentColor(candidate.Tier, accentColor);
        string candidateIconId = ResolvePracticeMethodIconId(candidate.SkillId, candidate.IconId);
        string candidateDescription = ResolvePracticeMethodDescription(
            candidate.SkillId,
            candidate.Description
        );
        string attrText = FormatPracticeAttributePair(
            candidate.PrimaryAttributeId,
            candidate.SecondaryAttributeId
        );
        string innateAffixLabel = !string.IsNullOrWhiteSpace(candidate.InnateAffixDisplayName)
            ? candidate.InnateAffixDisplayName
            : candidate.InnateAffixId.ToString();
        string rowTooltip = BuildPracticeMethodTooltip(
            candidateName,
            tierLabel,
            candidate.Level,
            attrText,
            candidate.VelocityPercent,
            candidate.RecoveryPercent,
            innateAffixLabel,
            candidateDescription
        );

        var rowCard = new PanelContainer
        {
            Name = $"PracticeMethodRow_{trackKey}_{candidate.SkillId}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
            TooltipText = rowTooltip,
        };
        rowCard.AddThemeStyleboxOverride(
            "panel",
            candidate.IsActive
                ? PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardHighlightBg,
                    leftAccentWidth: 3,
                    leftAccentColor: PartyUiStyleFactory.BorderActive,
                    padH: 8,
                    padV: 7,
                    cornerRadius: 3
                )
                : PartyUiStyleFactory.CreateRecessStyle(padH: 8, padV: 7)
        );

        HBoxContainer mainRow = CreateVisualHBox(8);
        rowCard.AddChild(mainRow);

        // Left: 44x44 Technique Icon
        Color candidateIconBorder = candidate.IsActive
            ? PartyUiStyleFactory.BorderActive
            : tierAccent;
        PanelContainer iconBox = PartyUiStyleFactory.CreateIconBox(
            this,
            candidateIconId,
            candidateName,
            candidateIconBorder,
            44
        );
        iconBox.Name = $"PracticeMethodIcon_{trackKey}_{candidate.SkillId}";
        iconBox.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        iconBox.TooltipText = rowTooltip;
        mainRow.AddChild(iconBox);

        // Middle: Title + Tier/Level + Structured Scannable Chips
        VBoxContainer infoCol = CreateVisualVBox(4);
        mainRow.AddChild(infoCol);

        HFlowContainer titleRow = CreateVisualFlowRow(5, 3);
        Label nameLabel = CreateVisualLabel(
            candidateName,
            14,
            candidate.IsActive ? PartyUiStyleFactory.TextBrightGold : PartyUiStyleFactory.TextIvory,
            wrap: false
        );
        nameLabel.VerticalAlignment = VerticalAlignment.Center;
        titleRow.AddChild(nameLabel);

        titleRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(tierLabel, tierAccent, fontSize: 11)
        );
        titleRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                $"Lv.{candidate.Level}",
                PartyUiStyleFactory.BorderGold,
                fontSize: 11
            )
        );
        infoCol.AddChild(titleRow);

        HFlowContainer chipsRow = CreateVisualFlowRow(4, 3);
        chipsRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                attrText,
                PartyUiStyleFactory.BorderGold,
                bgOverride: PartyUiStyleFactory.RecessBg,
                fontSize: 10
            )
        );
        chipsRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                $"功量 {candidate.VelocityPercent}%",
                ResolvePracticeRateAccentColor(candidate.VelocityPercent),
                fontSize: 10
            )
        );
        chipsRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                $"回复 {candidate.RecoveryPercent}%",
                ResolvePracticeRateAccentColor(candidate.RecoveryPercent),
                fontSize: 10
            )
        );
        if (!string.IsNullOrWhiteSpace(innateAffixLabel))
        {
            chipsRow.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"本命 · {innateAffixLabel}",
                    accentColor,
                    fontSize: 10
                )
            );
        }
        infoCol.AddChild(chipsRow);

        // Right: Active Pill or Switch Action Button
        var actionCol = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        if (candidate.IsActive)
        {
            actionCol.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    "当前主修",
                    PartyUiStyleFactory.BorderActive,
                    bgOverride: PartyUiStyleFactory.CardHighlightBg,
                    fontSize: 11
                )
            );
        }
        else
        {
            var switchButton = new Button
            {
                Name = $"PracticeSwitchButton_{trackKey}_{candidate.SkillId}",
                Text = "设为主修",
                CustomMinimumSize = new Vector2(0, 26),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                FocusMode = Control.FocusModeEnum.None,
                Disabled = !canManage,
                TooltipText = canManage
                    ? $"将《{candidateName}》设为{trackLabel}主修功法；切换后将进入 {practice.SwitchAttunementSteps} 世界步经脉调息（本命槽照常生效，自由槽暂挂）。"
                    : disabledReason,
            };
            PartyUiStyleFactory.ApplyCompactButtonStyles(switchButton, primary: canManage);
            switchButton.AddThemeFontSizeOverride("font_size", 12);

            StringName capturedMemberId = memberId;
            StringName capturedTrackId = trackId;
            StringName capturedMethodId = candidate.SkillId;
            switchButton.Pressed += () =>
                DeferPracticeUiAction(() =>
                    EmitSignal(
                        SignalName.practice_method_switch_requested,
                        capturedMemberId,
                        capturedTrackId,
                        capturedMethodId
                    )
                );
            actionCol.AddChild(switchButton);
        }
        mainRow.AddChild(actionCol);

        return rowCard;
    }

    private PanelContainer BuildPracticeSlotCard(
        StringName memberId,
        string trackKey,
        PracticeTrackSnapshot practice,
        PracticeSlotSnapshot slot,
        bool canManage,
        string disabledReason
    )
    {
        string prefix = slot.SlotIndex == 0 ? "本命槽①" : $"自由槽{slot.SlotIndex + 1}";
        (PanelContainer slotBox, VBoxContainer slotBody) = CreateRecessBlock(padH: 9, padV: 6);
        slotBox.Name = $"PracticeSlotCard_{trackKey}_{slot.SlotIndex}";

        HFlowContainer slotRow = CreateVisualFlowRow(6, 4);
        slotRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                prefix,
                slot.SlotIndex == 0 ? PartyUiStyleFactory.BorderActive : PartyUiStyleFactory.AccentSlate,
                fontSize: 11
            )
        );

        if (!slot.IsUnlocked)
        {
            slotRow.AddChild(
                CreateVisualLabel(
                    $"需 {slot.UnlockLevel} 级解锁（原配：{slot.DisplayName}）",
                    12,
                    PartyUiStyleFactory.TextSubtle,
                    wrap: true
                )
            );
            slotBody.AddChild(slotRow);
            return slotBox;
        }

        Color affixTitleColor = !slot.IsEffective
            ? PartyUiStyleFactory.TextMuted
            : slot.SlotIndex == 0
                ? PartyUiStyleFactory.TextBrightGold
                : PartyUiStyleFactory.TextIvory;
        Label affixLabel = CreateVisualLabel(
            slot.DisplayName,
            13,
            affixTitleColor,
            wrap: false
        );
        affixLabel.VerticalAlignment = VerticalAlignment.Center;
        slotRow.AddChild(affixLabel);

        string sourceText = slot.SlotIndex == 0
            ? "锁死本命"
            : slot.IsOverride ? "拓印覆写" : "功法原配";
        Color sourceColor = slot.SlotIndex == 0
            ? PartyUiStyleFactory.BorderGold
            : slot.IsOverride
                ? PartyUiStyleFactory.AccentAzure
                : PartyUiStyleFactory.AccentSlate;
        slotRow.AddChild(PartyUiStyleFactory.CreateCompactPill(sourceText, sourceColor, fontSize: 11));
        if (!slot.IsEffective)
        {
            slotRow.AddChild(
                PartyUiStyleFactory.CreateCompactPill("调息暂挂", PartyUiStyleFactory.AccentAmber, fontSize: 11)
            );
        }
        slotBody.AddChild(slotRow);

        if (slot.SlotIndex <= 0)
            return slotBox;

        // Unlocked free slot configuration row
        HBoxContainer configRow = CreateVisualHBox(6);
        Label configPrefix = CreateVisualLabel("拓印：", 11, PartyUiStyleFactory.TextMuted, wrap: false);
        configPrefix.VerticalAlignment = VerticalAlignment.Center;
        configRow.AddChild(configPrefix);

        var slotOption = new OptionButton
        {
            Name = $"PracticeSlotOption_{trackKey}_{slot.SlotIndex}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(0, 26),
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            FocusMode = Control.FocusModeEnum.None,
        };
        ApplyPracticeOptionButtonStyles(slotOption);

        string defaultOptionLabel = ResolvePracticeSlotDefaultOptionLabel(practice, slot);
        slotOption.AddItem(defaultOptionLabel, 0);
        slotOption.SetItemMetadata(0, "");

        IReadOnlyList<PracticeAffixOptionSnapshot> allowedOverrides =
            slot.AllowedOverrides ?? Array.Empty<PracticeAffixOptionSnapshot>();
        string currentOverrideId = slot.IsOverride ? slot.SelectedAffixId.ToString() : "";
        int selectedOptionIndex = 0;
        var seenAffixIds = new HashSet<StringName>();
        int nextId = 1;

        foreach (PracticeAffixOptionSnapshot option in allowedOverrides)
        {
            if (option == null || option.AffixId == (StringName)"")
                continue;
            if (option.AffixId == slot.DefaultAffixId && !slot.IsOverride)
                continue;
            if (option.AffixId == slot.DefaultAffixId && option.AffixId != slot.SelectedAffixId)
                continue;
            if (!seenAffixIds.Add(option.AffixId))
                continue;

            string optionName = string.IsNullOrWhiteSpace(option.DisplayName)
                ? option.AffixId.ToString()
                : option.DisplayName;
            string optionText = string.IsNullOrWhiteSpace(option.TierLabel)
                ? optionName
                : $"{optionName}（{option.TierLabel}）";
            string optionIdText = option.AffixId.ToString();

            slotOption.AddItem(optionText, nextId);
            int addedIndex = slotOption.ItemCount - 1;
            slotOption.SetItemMetadata(addedIndex, optionIdText);
            if (
                slot.IsOverride
                && string.Equals(optionIdText, currentOverrideId, StringComparison.Ordinal)
            )
            {
                selectedOptionIndex = addedIndex;
            }
            nextId++;
        }

        if (
            slot.IsOverride
            && selectedOptionIndex == 0
            && !string.IsNullOrEmpty(currentOverrideId)
        )
        {
            string fallbackText = string.IsNullOrWhiteSpace(slot.DisplayName)
                ? currentOverrideId
                : slot.DisplayName;
            slotOption.AddItem(fallbackText, nextId);
            int fallbackIndex = slotOption.ItemCount - 1;
            slotOption.SetItemMetadata(fallbackIndex, currentOverrideId);
            selectedOptionIndex = fallbackIndex;
        }

        slotOption.Select(selectedOptionIndex);

        bool hasAllowedOverrides = slotOption.ItemCount > 1;
        bool optionEnabled = canManage && (hasAllowedOverrides || slot.IsOverride);
        slotOption.Disabled = !optionEnabled;
        if (!canManage)
        {
            slotOption.TooltipText = disabledReason;
        }
        else if (!hasAllowedOverrides && !slot.IsOverride)
        {
            slotOption.TooltipText = "尚未感悟可装配到此槽位的词条。";
        }
        else
        {
            slotOption.TooltipText =
                $"为《{practice.DisplayName}》自由槽{slot.SlotIndex + 1}配置拓印词条，或恢复功法原配。";
        }

        StringName capturedMemberId = memberId;
        StringName capturedSkillId = practice.SkillId;
        int capturedSlotIndex = slot.SlotIndex;
        string capturedCurrentOverrideId = currentOverrideId;
        OptionButton capturedOption = slotOption;
        slotOption.ItemSelected += selectedIdx =>
        {
            int idx = (int)selectedIdx;
            if (idx < 0 || idx >= capturedOption.ItemCount)
                return;
            Variant meta = capturedOption.GetItemMetadata(idx);
            string chosenAffixId = meta.VariantType switch
            {
                Variant.Type.String => meta.AsString(),
                Variant.Type.StringName => meta.AsStringName().ToString(),
                _ => "",
            };
            if (string.Equals(chosenAffixId, capturedCurrentOverrideId, StringComparison.Ordinal))
                return;
            DeferPracticeUiAction(() =>
                EmitSignal(
                    SignalName.practice_slot_configure_requested,
                    capturedMemberId,
                    capturedSkillId,
                    capturedSlotIndex,
                    new StringName(chosenAffixId)
                )
            );
        };

        configRow.AddChild(slotOption);
        slotBody.AddChild(configRow);
        return slotBox;
    }

    private static string ResolvePracticeSlotDefaultOptionLabel(
        PracticeTrackSnapshot practice,
        PracticeSlotSnapshot slot
    )
    {
        if (!slot.IsOverride && !string.IsNullOrWhiteSpace(slot.DisplayName))
            return $"原配 · {slot.DisplayName}";

        if (slot.DefaultAffixId != (StringName)"")
        {
            if (practice?.ComprehendedAffixes != null)
            {
                foreach (PracticeAffixOptionSnapshot affix in practice.ComprehendedAffixes)
                {
                    if (
                        affix != null
                        && affix.AffixId == slot.DefaultAffixId
                        && !string.IsNullOrWhiteSpace(affix.DisplayName)
                    )
                    {
                        return $"原配 · {affix.DisplayName}";
                    }
                }
            }

            if (slot.AllowedOverrides != null)
            {
                foreach (PracticeAffixOptionSnapshot option in slot.AllowedOverrides)
                {
                    if (
                        option != null
                        && option.AffixId == slot.DefaultAffixId
                        && !string.IsNullOrWhiteSpace(option.DisplayName)
                    )
                    {
                        return $"原配 · {option.DisplayName}";
                    }
                }
            }

            return $"恢复功法原配（{slot.DefaultAffixId}）";
        }

        return "恢复功法原配";
    }

    private static void ApplyPracticeOptionButtonStyles(OptionButton optionButton)
    {
        if (optionButton == null)
            return;

        PartyUiStyleFactory.ApplyCompactButtonStyles(optionButton, primary: false);
        optionButton.AddThemeFontSizeOverride("font_size", 12);

        if (optionButton.GetPopup() is { } popup)
        {
            popup.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardBg,
                    border: PartyUiStyleFactory.BorderGold,
                    padH: 6,
                    padV: 4,
                    cornerRadius: 3
                )
            );
            popup.AddThemeStyleboxOverride(
                "hover",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardHighlightBg,
                    border: PartyUiStyleFactory.BorderActive,
                    padH: 6,
                    padV: 3,
                    cornerRadius: 2
                )
            );
            popup.AddThemeFontSizeOverride("font_size", 12);
            popup.AddThemeColorOverride("font_color", PartyUiStyleFactory.TextIvory);
            popup.AddThemeColorOverride("font_hover_color", PartyUiStyleFactory.TextBrightGold);
            popup.AddThemeColorOverride("font_disabled_color", PartyUiStyleFactory.TextSubtle);
        }
    }

    private static PanelContainer BuildPracticeComprehendedFooter(
        PracticeTrackSnapshot availablePractice
    )
    {
        (PanelContainer footer, VBoxContainer footerBody) = CreateRecessBlock(padH: 12, padV: 9);
        footer.Name = "PracticeComprehendedFooter";

        IReadOnlyList<PracticeAffixOptionSnapshot> comprehendedAffixes =
            availablePractice.ComprehendedAffixes ?? Array.Empty<PracticeAffixOptionSnapshot>();
        int comprehendedCount = comprehendedAffixes.Count > 0
            ? comprehendedAffixes.Count
            : availablePractice.ComprehendedAffixIds?.Count ?? 0;

        HFlowContainer footerChips = CreateVisualFlowRow(8, 6);
        footerChips.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"个人已领悟词条库：{comprehendedCount} 项",
                PartyUiStyleFactory.BorderGold,
                fontSize: 12
            )
        );
        footerChips.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"共享潜修下次可用步：{availablePractice.NextFocusStep}",
                PartyUiStyleFactory.AccentAzure,
                fontSize: 12
            )
        );
        footerBody.AddChild(footerChips);

        if (comprehendedAffixes.Count > 0)
        {
            footerBody.AddChild(CreateDivider());
            HFlowContainer affixFlow = CreateVisualFlowRow(6, 5);
            affixFlow.Name = "PracticeComprehendedAffixFlow";
            foreach (PracticeAffixOptionSnapshot affix in comprehendedAffixes)
            {
                if (affix == null)
                    continue;
                string displayName = string.IsNullOrWhiteSpace(affix.DisplayName)
                    ? affix.AffixId.ToString()
                    : affix.DisplayName;
                string trackText = string.IsNullOrWhiteSpace(affix.TrackLabel)
                    ? ""
                    : $" · {affix.TrackLabel}";
                string secretSuffix = affix.IsWorldSecret ? " · 秘传" : "";
                string pillText = $"{displayName}{trackText}{secretSuffix}";

                Color pillAccent = affix.IsWorldSecret
                    ? PartyUiStyleFactory.BorderActive
                    : affix.TrackLabel switch
                    {
                        "冥想" => PartyUiStyleFactory.AccentMp,
                        "斗气" => PartyUiStyleFactory.AccentAura,
                        _ => PartyUiStyleFactory.BorderGold,
                    };
                Color? bgOverride = affix.IsWorldSecret
                    ? PartyUiStyleFactory.CardHighlightBg
                    : null;

                PanelContainer pill = PartyUiStyleFactory.CreatePill(
                    pillText,
                    pillAccent,
                    bgOverride: bgOverride,
                    fontSize: 11
                );
                pill.Name = $"PracticeComprehendedAffix_{affix.AffixId}";
                if (!string.IsNullOrWhiteSpace(affix.TierLabel))
                {
                    pill.TooltipText =
                        $"{displayName}（{affix.TierLabel}{trackText}{(affix.IsWorldSecret ? " · 世界秘传" : "")}）";
                }
                affixFlow.AddChild(pill);
            }
            footerBody.AddChild(affixFlow);
        }

        return footer;
    }

    private void AddLuckTile(GridContainer grid, string label, int value)
    {
        Color valueColor = value > 0
            ? PartyUiStyleFactory.AccentEmerald
            : value < 0
                ? PartyUiStyleFactory.AccentCrimson
                : PartyUiStyleFactory.TextIvory;
        string valueText = value > 0 ? $"+{value}" : value.ToString();
        grid.AddChild(PartyUiStyleFactory.CreateStatTile(label, valueText, valueColor: valueColor));
    }

    // =========================================================================
    // Tab 2: 种族
    // =========================================================================

    private void BuildRaceVisualTab(
        PartyMemberState member,
        IReadOnlyList<BattleEffectiveTraitInstanceReadView> effectiveTraits
    )
    {
        if (_raceVisualRoot == null || !GodotObject.IsInstanceValid(_raceVisualRoot))
            return;

        PartyUiStyleFactory.ClearVisualContainer(_raceVisualRoot);

        GDictionary summary = _get_identity_summary(member.member_id);
        _identity_catalog.RaceDefs.TryGetValue(member.race_id, out RaceDefinition race);
        _identity_catalog.SubraceDefs.TryGetValue(member.subrace_id, out SubraceDefinition subrace);
        _identity_catalog.OriginDefs.TryGetValue(member.origin_id, out OriginDefinition origin);
        _identity_catalog.BloodlineDefs.TryGetValue(member.bloodline_id, out BloodlineDefinition bloodline);
        _identity_catalog.BloodlineStageDefs.TryGetValue(member.bloodline_stage_id, out BloodlineStageDefinition bloodlineStage);
        _identity_catalog.AscensionDefs.TryGetValue(member.ascension_id, out AscensionDefinition ascension);
        _identity_catalog.AscensionStageDefs.TryGetValue(member.ascension_stage_id, out AscensionStageDefinition ascensionStage);

        // --- Section 1: Heritage & Age Dossier ---
        string raceHeaderBadge = summary.Count > 0
            ? DictString(summary, "race_label", race?.DisplayName ?? "")
            : race?.DisplayName ?? "";
        _raceVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader("种族与血脉档案", raceHeaderBadge, PartyUiStyleFactory.AccentEmerald)
        );

        (PanelContainer dossierCard, VBoxContainer dossierBody) = PartyUiStyleFactory.CreateCard(
            accentColor: PartyUiStyleFactory.AccentEmerald,
            padH: 14,
            padV: 12
        );
        _raceVisualRoot.AddChild(dossierCard);

        GridContainer dossierGrid = CreateVisualGrid(2, hSep: 16, vSep: 6);
        dossierBody.AddChild(dossierGrid);

        if (summary.Count > 0)
        {
            string raceLabel = DictString(summary, "race_label", "").StripEdges();
            if (!string.IsNullOrEmpty(raceLabel))
                dossierGrid.AddChild(PartyUiStyleFactory.CreateKeyValueRow("种族", raceLabel, PartyUiStyleFactory.TextBrightGold, 13));

            string subraceLabel = DictString(summary, "subrace_label", "").StripEdges();
            if (!string.IsNullOrEmpty(subraceLabel))
                dossierGrid.AddChild(PartyUiStyleFactory.CreateKeyValueRow("亚种", subraceLabel, PartyUiStyleFactory.TextGold, 13));

            dossierGrid.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow("年龄", $"{DictInt(summary, "age_years", 0)} 岁", fontSize: 13)
            );
            dossierGrid.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow(
                    "自然阶段",
                    UiDisplayLabels.AgeStage(DictString(summary, "natural_age_stage_label", "")),
                    fontSize: 13
                )
            );
            dossierGrid.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow(
                    "有效阶段",
                    UiDisplayLabels.AgeStage(DictString(summary, "effective_age_stage_label", "")),
                    fontSize: 13
                )
            );
            dossierGrid.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow(
                    "体型",
                    $"{UiDisplayLabels.BodySize(DictString(summary, "body_size_category", ""))}（{DictInt(summary, "body_size", 0)}）",
                    fontSize: 13
                )
            );
        }
        else
        {
            dossierGrid.AddChild(
                PartyUiStyleFactory.CreateKeyValueRow(
                    "体型",
                    $"{UiDisplayLabels.BodySize(member.body_size_category.ToString())}（{member.body_size}）",
                    fontSize: 13
                )
            );
        }

        dossierGrid.AddChild(
            PartyUiStyleFactory.CreateKeyValueRow("生理年龄", $"{member.biological_age_years} 岁", fontSize: 13)
        );
        dossierGrid.AddChild(
            PartyUiStyleFactory.CreateKeyValueRow("星界记忆", $"{member.astral_memory_years} 年", fontSize: 13)
        );
        if (origin != null)
            dossierGrid.AddChild(PartyUiStyleFactory.CreateKeyValueRow("出身", origin.DisplayName, PartyUiStyleFactory.TextGold, 13));

        string bloodlineDisplay = JoinLabelPair(
            summary.Count > 0 ? DictString(summary, "bloodline_label", "") : bloodline?.DisplayName ?? "",
            summary.Count > 0 ? DictString(summary, "bloodline_stage_label", "") : bloodlineStage?.DisplayName ?? ""
        );
        if (!string.IsNullOrEmpty(bloodlineDisplay))
            dossierGrid.AddChild(PartyUiStyleFactory.CreateKeyValueRow("血脉", bloodlineDisplay, PartyUiStyleFactory.TextGold, 13));

        string ascensionDisplay = JoinLabelPair(
            summary.Count > 0 ? DictString(summary, "ascension_label", "") : ascension?.DisplayName ?? "",
            summary.Count > 0 ? DictString(summary, "ascension_stage_label", "") : ascensionStage?.DisplayName ?? ""
        );
        if (!string.IsNullOrEmpty(ascensionDisplay))
            dossierGrid.AddChild(PartyUiStyleFactory.CreateKeyValueRow("升华", ascensionDisplay, PartyUiStyleFactory.AccentAzure, 13));

        // --- Racial Growth Card ---
        RacialGrowthProfileDefinition growthProfile = RacialGrowthRules.ResolveGrowthProfile(
            _identity_catalog,
            member.race_id,
            member.subrace_id
        );
        if (
            growthProfile != null
            && member.racial_growth_profile_id == growthProfile.ProfileId
            && member.racial_growth_points >= 0
            && member.racial_growth_points <= growthProfile.Cap
        )
        {
            RacialGrowthDisplaySnapshot growthSnapshot = RacialGrowthPresentation.Build(
                _identity_catalog,
                member.race_id,
                member.subrace_id,
                member.racial_growth_points
            );
            if (growthSnapshot != null)
                _raceVisualRoot.AddChild(BuildRacialGrowthCard(growthSnapshot));
        }

        // --- Starting Boon Callout Plaque ---
        StartingBoonReceipt boonReceipt = member.StartingBoon;
        if (
            boonReceipt != null
            && _startingBoonDefinitions != null
            && _startingBoonDefinitions.TryGetValue(boonReceipt.BoonId, out StartingBoonDefinition boonDef)
            && boonDef != null
            && boonDef.Id == boonReceipt.BoonId
            && boonDef.TierId == boonReceipt.TierId
        )
        {
            (PanelContainer boonCard, VBoxContainer boonBody) = PartyUiStyleFactory.CreateCard(
                accentColor: PartyUiStyleFactory.BorderActive,
                highlighted: true,
                padH: 14,
                padV: 12
            );
            HFlowContainer boonHeader = CreateVisualFlowRow(8, 4);
            boonHeader.AddChild(CreateVisualLabel("奇遇经历（当时获得）", 14, PartyUiStyleFactory.TextGold, wrap: false));
            boonHeader.AddChild(
                PartyUiStyleFactory.CreatePill(boonDef.DisplayName, PartyUiStyleFactory.BorderActive, fontSize: 12)
            );
            boonBody.AddChild(boonHeader);
            if (!string.IsNullOrWhiteSpace(boonDef.Description))
                boonBody.AddChild(CreateVisualLabel(boonDef.Description, 13, PartyUiStyleFactory.TextIvory));
            _raceVisualRoot.AddChild(boonCard);
        }

        // --- Lore Card ---
        var loreItems = new List<(string Title, string Description)>();
        TryAddLoreItem(loreItems, race?.DisplayName, race?.Description);
        TryAddLoreItem(loreItems, subrace?.DisplayName, subrace?.Description);
        TryAddLoreItem(loreItems, origin != null ? $"出身 · {origin.DisplayName}" : null, origin?.Description);
        TryAddLoreItem(loreItems, bloodline?.DisplayName, bloodline?.Description);
        TryAddLoreItem(loreItems, bloodlineStage?.DisplayName, bloodlineStage?.Description);
        TryAddLoreItem(loreItems, ascension?.DisplayName, ascension?.Description);
        TryAddLoreItem(loreItems, ascensionStage?.DisplayName, ascensionStage?.Description);

        if (loreItems.Count > 0)
        {
            (PanelContainer loreCard, VBoxContainer loreBody) = PartyUiStyleFactory.CreateCard(padH: 14, padV: 11);
            loreBody.AddChild(CreateVisualLabel("传承与纪略", 14, PartyUiStyleFactory.TextGold, wrap: false));
            for (int index = 0; index < loreItems.Count; index++)
            {
                if (index > 0)
                    loreBody.AddChild(CreateDivider());
                (string loreTitle, string loreDesc) = loreItems[index];
                loreBody.AddChild(CreateVisualLabel(loreTitle, 13, PartyUiStyleFactory.TextBrightGold, wrap: false));
                loreBody.AddChild(CreateVisualLabel(loreDesc, 13, PartyUiStyleFactory.TextMuted));
            }
            _raceVisualRoot.AddChild(loreCard);
        }

        // --- Innate Abilities & Modifiers Chip Cloud ---
        BuildRaceInnateAbilitiesSection(member, summary, race, subrace, origin);

        // --- Active Identity Traits ---
        var identityTraits = effectiveTraits
            .Where(instance =>
                instance.IsPresent
                && TraitContentRules.ToSourceKind(instance.SourceType) == TraitSourceKind.Identity
            )
            .ToList();

        _raceVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader(
                "生效的身份特性",
                $"{identityTraits.Count} 项",
                identityTraits.Count > 0 ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentSlate
            )
        );
        if (identityTraits.Count == 0)
        {
            _raceVisualRoot.AddChild(
                PartyUiStyleFactory.CreateEmptyStateCard("当前没有生效的种族、出身、血脉或升华特性。")
            );
        }
        else
        {
            foreach (BattleEffectiveTraitInstanceReadView traitInstance in identityTraits)
                _raceVisualRoot.AddChild(CreateVisualTraitCard(member, traitInstance));
        }
    }

    private PanelContainer BuildRacialGrowthCard(RacialGrowthDisplaySnapshot snapshot)
    {
        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: PartyUiStyleFactory.BorderGold,
            highlighted: true,
            padH: 14,
            padV: 12
        );

        string currentStageLabel = !string.IsNullOrWhiteSpace(snapshot.CurrentStage?.DisplayName)
            ? snapshot.CurrentStage.DisplayName
            : snapshot.CurrentStage?.StageId.ToString() ?? "未知阶段";

        HFlowContainer headerRow = CreateVisualFlowRow(8, 4);
        headerRow.AddChild(CreateVisualLabel("种族成长", 15, PartyUiStyleFactory.TextBrightGold, wrap: false));
        headerRow.AddChild(
            PartyUiStyleFactory.CreatePill($"G {snapshot.Points} / {snapshot.Cap}", PartyUiStyleFactory.BorderActive, fontSize: 12)
        );
        headerRow.AddChild(
            PartyUiStyleFactory.CreatePill(currentStageLabel, PartyUiStyleFactory.AccentEmerald, fontSize: 12)
        );
        headerRow.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"生命骰 {snapshot.CurrentHitDieCount}d{snapshot.HitDieSides}",
                PartyUiStyleFactory.AccentHp,
                fontSize: 12
            )
        );
        body.AddChild(headerRow);

        body.AddChild(
            PartyUiStyleFactory.CreateProgressBar(
                snapshot.Points,
                Math.Max(snapshot.Cap, 1),
                PartyUiStyleFactory.AccentEmerald,
                height: 9
            )
        );

        if (snapshot.NextStage == null)
        {
            body.AddChild(CreateVisualLabel("下一阶段：已达成长上限", 13, PartyUiStyleFactory.TextGold));
            return card;
        }

        string nextStageLabel = !string.IsNullOrWhiteSpace(snapshot.NextStage.DisplayName)
            ? snapshot.NextStage.DisplayName
            : snapshot.NextStage.StageId.ToString();
        body.AddChild(
            CreateVisualLabel(
                $"下一阶段：G {snapshot.NextStage.MinimumPoints} · {nextStageLabel} · 生命骰 {snapshot.NextHitDieCount}d{snapshot.HitDieSides}",
                13,
                PartyUiStyleFactory.TextIvory
            )
        );

        HFlowContainer gainsFlow = CreateVisualFlowRow(6, 4);
        foreach (RacialGrowthAttributeDelta delta in snapshot.FutureAttributeDeltas)
        {
            string val = delta.Mode == (StringName)"percent"
                ? $"{delta.Value:+0;-0;0}%"
                : $"{delta.Value:+0;-0;0}";
            string rankSuffix = delta.ValuePerRank == 0 ? "" : $"（每阶 {delta.ValuePerRank:+0;-0;0}）";
            gainsFlow.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"{CharacterAttributeDisplayText.GetLabel(delta.AttributeId)} {val}{rankSuffix}",
                    PartyUiStyleFactory.BorderGold,
                    fontSize: 11
                )
            );
        }
        int dieGain = snapshot.NextHitDieCount - snapshot.CurrentHitDieCount;
        if (dieGain != 0)
        {
            gainsFlow.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"种族生命骰 {dieGain:+0;-0;0}d{snapshot.HitDieSides}",
                    PartyUiStyleFactory.AccentEmerald,
                    fontSize: 11
                )
            );
        }
        if (gainsFlow.GetChildCount() > 0)
            body.AddChild(gainsFlow);
        else
            gainsFlow.Free();

        return card;
    }

    private void BuildRaceInnateAbilitiesSection(
        PartyMemberState member,
        GDictionary summary,
        RaceDefinition race,
        SubraceDefinition subrace,
        OriginDefinition origin
    )
    {
        HFlowContainer chips = CreateVisualFlowRow(6, 6);
        var narrativeLines = new List<(string Badge, string Text, Color Accent)>();

        if (race != null)
            chips.AddChild(PartyUiStyleFactory.CreatePill($"基础速度 {race.BaseSpeed}", PartyUiStyleFactory.AccentAzure, fontSize: 12));
        if (subrace != null && subrace.SpeedBonus != 0)
        {
            chips.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"亚种速度 {subrace.SpeedBonus:+0;-0;0}",
                    subrace.SpeedBonus > 0 ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentCrimson,
                    fontSize: 12
                )
            );
        }

        AppendIdentityArrayChips(chips, summary, "save_advantage_tags", "豁免优势", PartyUiStyleFactory.AccentEmerald);
        AppendIdentityArrayChips(chips, summary, "save_disadvantage_tags", "豁免劣势", PartyUiStyleFactory.AccentCrimson);
        AppendIdentityArrayChips(chips, summary, "save_immunity_tags", "豁免免疫", PartyUiStyleFactory.BorderActive);

        if (
            summary.TryGetValue("damage_resistances", out Variant resistanceValue)
            && resistanceValue.VariantType == Variant.Type.Dictionary
        )
        {
            GDictionary resistances = resistanceValue.AsGodotDictionary();
            foreach (Variant key in resistances.Keys)
            {
                string dmgLabel = IdentityLabel(key.AsString());
                string tierLabel = IdentityLabel(resistances[key].AsString());
                chips.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"抗性 · {dmgLabel}（{tierLabel}）",
                        PartyUiStyleFactory.AccentAzure,
                        fontSize: 12
                    )
                );
            }
        }

        if (race != null)
        {
            AppendIdentityTagChips(chips, "种族熟练", race.ProficiencyTags, PartyUiStyleFactory.AccentSlate);
            AppendIdentityTagChips(chips, "种族视觉", race.VisionTags, PartyUiStyleFactory.AccentSlate);
            AppendModifierChips(chips, race.AttributeModifiers, 1, "种族");
        }
        if (subrace != null)
        {
            AppendIdentityTagChips(chips, "亚种熟练", subrace.ProficiencyTags, PartyUiStyleFactory.AccentSlate);
            AppendIdentityTagChips(chips, "亚种视觉", subrace.VisionTags, PartyUiStyleFactory.AccentSlate);
            AppendModifierChips(chips, subrace.AttributeModifiers, 1, "亚种");
        }
        if (origin != null)
        {
            AppendModifierChips(chips, origin.AttributeModifiers, 1, "出身");
            if (origin.AllowsAttributeChoice && member.versatility_pick != (StringName)"")
            {
                chips.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"出身自选 · {CharacterAttributeDisplayText.GetLabel(member.versatility_pick)} +1",
                        PartyUiStyleFactory.BorderGold,
                        fontSize: 12
                    )
                );
            }
        }

        CollectIdentityNarrativeLines(narrativeLines, summary, "trait_summary", "身份能力", PartyUiStyleFactory.AccentEmerald);
        CollectIdentityNarrativeLines(narrativeLines, summary, "racial_skill_lines", "种族技能", PartyUiStyleFactory.AccentAzure);

        bool hasChips = chips.GetChildCount() > 0;
        if (!hasChips && narrativeLines.Count == 0)
        {
            chips.Free();
            return;
        }

        _raceVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader("天赋能力与属性修正", null, PartyUiStyleFactory.BorderGold)
        );
        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(padH: 14, padV: 11);
        _raceVisualRoot.AddChild(card);

        if (hasChips)
            body.AddChild(chips);
        else
            chips.Free();
        if (hasChips && narrativeLines.Count > 0)
            body.AddChild(CreateDivider());
        foreach ((string badge, string text, Color accent) in narrativeLines)
        {
            HBoxContainer lineRow = CreateVisualHBox(8);
            lineRow.AddChild(PartyUiStyleFactory.CreatePill(badge, accent, fontSize: 11));
            Label lineLabel = CreateVisualLabel(text, 13, PartyUiStyleFactory.TextIvory);
            lineLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            lineRow.AddChild(lineLabel);
            body.AddChild(lineRow);
        }
    }

    // Tab 3: 职业 — implemented in PartyManagementWindow.VisualTabs.Professions.cs

    // =========================================================================
    // Shared Visual Helpers (Strict MouseFilter Hygiene)
    // =========================================================================

    private static Label CreateVisualLabel(
        string text,
        int fontSize,
        Color color,
        bool wrap = true,
        HorizontalAlignment align = HorizontalAlignment.Left
    )
    {
        var label = new Label
        {
            Text = text ?? "",
            HorizontalAlignment = align,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (wrap)
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static HFlowContainer CreateVisualFlowRow(int hSep = 6, int vSep = 6)
    {
        var flow = new HFlowContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        flow.AddThemeConstantOverride("h_separation", hSep);
        flow.AddThemeConstantOverride("v_separation", vSep);
        return flow;
    }

    private static GridContainer CreateVisualGrid(int columns, int hSep = 10, int vSep = 10)
    {
        var grid = new GridContainer
        {
            Columns = Math.Max(1, columns),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        grid.AddThemeConstantOverride("h_separation", hSep);
        grid.AddThemeConstantOverride("v_separation", vSep);
        return grid;
    }

    private static HBoxContainer CreateVisualHBox(int sep = 8)
    {
        var row = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        row.AddThemeConstantOverride("separation", sep);
        return row;
    }

    private static VBoxContainer CreateVisualVBox(int sep = 6)
    {
        var col = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        col.AddThemeConstantOverride("separation", sep);
        return col;
    }

    private static (PanelContainer box, VBoxContainer body) CreateRecessBlock(
        int padH = 10,
        int padV = 8
    )
    {
        var box = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        box.AddThemeStyleboxOverride("panel", PartyUiStyleFactory.CreateRecessStyle(padH, padV));
        VBoxContainer body = CreateVisualVBox(5);
        box.AddChild(body);
        return (box, body);
    }

    private static ColorRect CreateDivider() =>
        new()
        {
            Color = PartyUiStyleFactory.DividerColor,
            CustomMinimumSize = new Vector2(0, 1),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

    private static string FormatAttributeModifierBadge(
        AttributeSnapshot snapshot,
        StringName attributeId,
        bool includePrefix
    )
    {
        if (snapshot == null)
            return null;
        StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(attributeId);
        if (!snapshot.HasValue(modifierId))
            return null;
        int mod = snapshot.GetValue(modifierId);
        return includePrefix ? $"调整值 {mod:+0;-0;0}" : $"{mod:+0;-0;0}";
    }

    private static void TryAddSnapshotMetricPill(
        HFlowContainer container,
        AttributeSnapshot snapshot,
        StringName attributeId,
        string label,
        Color accent,
        bool signed
    )
    {
        if (snapshot == null || !snapshot.HasValue(attributeId))
            return;
        int value = snapshot.GetValue(attributeId);
        string formatted = signed ? $"{value:+0;-0;0}" : value.ToString();
        container.AddChild(PartyUiStyleFactory.CreatePill($"{label} {formatted}", accent, fontSize: 12));
    }

    private string ResolvePrimaryProfessionLabel(UnitProgress progression)
    {
        if (progression == null)
            return "";
        StringName bestId = "";
        int bestRank = -1;
        bool bestActive = false;
        foreach (StringName professionId in progression.GetSortedProfessionIdsTyped())
        {
            UnitProfessionProgress progress = progression.GetProfessionProgress(professionId);
            if (progress == null || progress.is_hidden)
                continue;
            if (
                bestId == (StringName)""
                || (progress.is_active && !bestActive)
                || (progress.is_active == bestActive && progress.rank > bestRank)
            )
            {
                bestId = professionId;
                bestRank = progress.rank;
                bestActive = progress.is_active;
            }
        }
        if (bestId == (StringName)"")
            return "";
        return $"{_get_profession_display_name(bestId)} · {bestRank} 阶";
    }

    private static string JoinLabelPair(string primary, string secondary)
    {
        string first = (primary ?? "").StripEdges();
        string second = (secondary ?? "").StripEdges();
        if (string.IsNullOrEmpty(first))
            return "";
        return string.IsNullOrEmpty(second) ? first : $"{first} · {second}";
    }

    private static void TryAddLoreItem(
        List<(string Title, string Description)> target,
        string title,
        string description
    )
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(description))
            return;
        target.Add((title.Trim(), description.Trim()));
    }

    private static void AppendIdentityArrayChips(
        HFlowContainer chips,
        GDictionary summary,
        string key,
        string prefix,
        Color accent
    )
    {
        if (!summary.TryGetValue(key, out Variant value) || value.VariantType != Variant.Type.Array)
            return;
        foreach (Variant entry in value.AsGodotArray())
        {
            string label = IdentityLabel(entry.AsString());
            if (!string.IsNullOrWhiteSpace(label))
                chips.AddChild(PartyUiStyleFactory.CreatePill($"{prefix} · {label}", accent, fontSize: 12));
        }
    }

    private static void AppendIdentityTagChips(
        HFlowContainer chips,
        string prefix,
        IEnumerable<StringName> tags,
        Color accent
    )
    {
        if (tags == null)
            return;
        foreach (StringName tag in tags)
        {
            string label = IdentityLabel(tag.ToString());
            if (!string.IsNullOrWhiteSpace(label))
                chips.AddChild(PartyUiStyleFactory.CreatePill($"{prefix} · {label}", accent, fontSize: 12));
        }
    }

    private void AppendModifierChips(
        HFlowContainer chips,
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        int rank,
        string prefix
    )
    {
        foreach (string mod in _build_modifier_lines(modifiers, rank))
        {
            chips.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"{prefix} · {mod}",
                    PartyUiStyleFactory.BorderGold,
                    fontSize: 12
                )
            );
        }
    }

    private static void CollectIdentityNarrativeLines(
        List<(string Badge, string Text, Color Accent)> lines,
        GDictionary summary,
        string key,
        string badge,
        Color accent
    )
    {
        if (!summary.TryGetValue(key, out Variant value) || value.VariantType != Variant.Type.Array)
            return;
        foreach (Variant entry in value.AsGodotArray())
        {
            string text = IdentityLabel(entry.AsString());
            if (!string.IsNullOrWhiteSpace(text))
                lines.Add((badge, text, accent));
        }
    }
}
