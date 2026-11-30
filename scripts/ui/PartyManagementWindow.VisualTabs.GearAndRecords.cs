using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class PartyManagementWindow
{
    // =========================================================================
    // Tab 4: 技能
    // =========================================================================

    private void BuildSkillsVisualTab(UnitProgress progression, AttributeSnapshot snapshot)
    {
        if (_skillsVisualRoot == null || !GodotObject.IsInstanceValid(_skillsVisualRoot))
            return;

        PartyUiStyleFactory.ClearVisualContainer(_skillsVisualRoot);

        if (progression == null)
        {
            _skillsVisualRoot.AddChild(PartyUiStyleFactory.CreateEmptyStateCard("暂无技能数据。"));
            return;
        }

        var learnedSkills = new List<(StringName SkillId, UnitSkillProgress Progress)>();
        foreach (StringName skillId in progression.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress skillProgress = progression.GetSkillProgress(skillId);
            if (skillProgress == null || !skillProgress.is_learned)
                continue;
            learnedSkills.Add((skillId, skillProgress));
        }

        _skillsVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader(
                "已学技能",
                $"共 {learnedSkills.Count} 项",
                learnedSkills.Count > 0 ? PartyUiStyleFactory.BorderGold : PartyUiStyleFactory.AccentSlate
            )
        );

        if (learnedSkills.Count == 0)
        {
            _skillsVisualRoot.AddChild(
                PartyUiStyleFactory.CreateEmptyStateCard(
                    "暂无已学技能。",
                    "通过职业授予、技能书学习或实战领悟获得的技能将在此完整展示。"
                )
            );
            return;
        }

        foreach ((StringName skillId, UnitSkillProgress skillProgress) in learnedSkills)
        {
            SkillDefinition skillDef = GetTypedObject(_skill_definitions, skillId);
            string displayName = _get_skill_display_name(skillId);
            string typeLabel = _get_skill_type_label(skillDef?.SkillType ?? new StringName(""));
            Color cardAccent = ResolveSkillAccentColor(skillDef, skillProgress);

            (PanelContainer card, VBoxContainer cardBody) = PartyUiStyleFactory.CreateCard(
                accentColor: cardAccent,
                highlighted: skillProgress.is_core,
                padH: 14,
                padV: 11
            );
            _skillsVisualRoot.AddChild(card);

            HBoxContainer mainRow = CreateVisualHBox(12);
            cardBody.AddChild(mainRow);

            // Left: 48x48 Skill Icon Box
            string iconId = skillDef != null && skillDef.IconId != (StringName)""
                ? skillDef.IconId.ToString()
                : "";
            mainRow.AddChild(
                PartyUiStyleFactory.CreateIconBox(this, iconId, displayName, cardAccent, 48)
            );

            // Right: Skill Dossier Body
            VBoxContainer infoCol = CreateVisualVBox(6);
            mainRow.AddChild(infoCol);

            int effectiveMaxLevel = skillDef != null
                ? SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(skillDef, skillProgress, progression)
                : 0;

            HFlowContainer titleRow = CreateVisualFlowRow(6, 4);
            titleRow.AddChild(
                CreateVisualLabel(
                    displayName,
                    16,
                    skillProgress.is_core ? PartyUiStyleFactory.TextBrightGold : PartyUiStyleFactory.TextIvory,
                    wrap: false
                )
            );
            string levelBadge = effectiveMaxLevel > 0
                ? $"Lv.{skillProgress.skill_level} / {effectiveMaxLevel}"
                : $"Lv.{skillProgress.skill_level}";
            titleRow.AddChild(
                PartyUiStyleFactory.CreatePill(levelBadge, PartyUiStyleFactory.BorderActive, fontSize: 12)
            );

            if (!string.IsNullOrEmpty(typeLabel))
            {
                titleRow.AddChild(
                    PartyUiStyleFactory.CreatePill(typeLabel, cardAccent, fontSize: 11)
                );
            }
            if (skillProgress.is_core)
            {
                titleRow.AddChild(
                    PartyUiStyleFactory.CreatePill("核心", PartyUiStyleFactory.BorderGold, fontSize: 11)
                );
            }
            if (progression.HasUsedGrowthTrigger(skillId))
            {
                titleRow.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"成长已完成 +{PromotionEligibilityRules.CompletedSkillCheckBonus}",
                        PartyUiStyleFactory.AccentEmerald,
                        fontSize: 11
                    )
                );
            }
            if (skillProgress.profession_granted_by != (StringName)"")
            {
                titleRow.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"职业授予：{_get_profession_display_name(skillProgress.profession_granted_by)}",
                        PartyUiStyleFactory.AccentAzure,
                        fontSize: 11
                    )
                );
            }
            else if (skillProgress.assigned_profession_id != (StringName)"")
            {
                titleRow.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"指派：{_get_profession_display_name(skillProgress.assigned_profession_id)}",
                        PartyUiStyleFactory.AccentSlate,
                        fontSize: 11
                    )
                );
            }
            if (skillDef == null)
            {
                titleRow.AddChild(
                    PartyUiStyleFactory.CreatePill("技能定义缺失", PartyUiStyleFactory.AccentAmber, fontSize: 11)
                );
            }
            infoCol.AddChild(titleRow);

            // Mastery Progress Bar
            if (skillDef != null)
            {
                decimal curPoints = skillDef.MasteryPoints(skillProgress.current_mastery);
                decimal totalPoints = skillDef.MasteryPoints(skillProgress.total_mastery_earned);
                int masteryRequired = skillDef.GetMasteryRequiredForLevel(skillProgress.skill_level);
                bool isMaxed = effectiveMaxLevel > 0 && skillProgress.skill_level >= effectiveMaxLevel;

                VBoxContainer masteryBlock = CreateVisualVBox(3);
                if (isMaxed)
                {
                    masteryBlock.AddChild(
                        PartyUiStyleFactory.CreateKeyValueRow(
                            "熟练度",
                            $"已达上限 · 总获得 {totalPoints:0.##}",
                            PartyUiStyleFactory.TextBrightGold,
                            fontSize: 12
                        )
                    );
                    masteryBlock.AddChild(
                        PartyUiStyleFactory.CreateProgressBar(1.0, 1.0, PartyUiStyleFactory.BorderActive, height: 6)
                    );
                }
                else if (masteryRequired > 0)
                {
                    decimal reqPoints = skillDef.MasteryPoints(masteryRequired);
                    masteryBlock.AddChild(
                        PartyUiStyleFactory.CreateKeyValueRow(
                            "熟练度",
                            $"{curPoints:0.##} / {reqPoints:0.##}（总获得 {totalPoints:0.##}）",
                            PartyUiStyleFactory.TextIvory,
                            fontSize: 12
                        )
                    );
                    masteryBlock.AddChild(
                        PartyUiStyleFactory.CreateProgressBar(
                            (double)curPoints,
                            Math.Max((double)reqPoints, 0.001),
                            PartyUiStyleFactory.AccentAzure,
                            height: 6
                        )
                    );
                }
                else
                {
                    masteryBlock.AddChild(
                        PartyUiStyleFactory.CreateKeyValueRow(
                            "熟练度",
                            $"{curPoints:0.##}（总获得 {totalPoints:0.##}）",
                            PartyUiStyleFactory.TextMuted,
                            fontSize: 12
                        )
                    );
                }
                infoCol.AddChild(masteryBlock);
            }
            else
            {
                infoCol.AddChild(
                    PartyUiStyleFactory.CreateKeyValueRow(
                        "熟练度",
                        $"{skillProgress.current_mastery}（总获得 {skillProgress.total_mastery_earned}）",
                        PartyUiStyleFactory.TextMuted,
                        fontSize: 12
                    )
                );
            }

            // Description
            if (skillDef != null && !string.IsNullOrEmpty(skillDef.Description))
                infoCol.AddChild(CreateVisualLabel(skillDef.Description, 13, PartyUiStyleFactory.TextMuted));

            // Current Level Effect & Upgrade Preview
            if (skillDef != null)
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
                runtimeContext["dynamic_max_level"] = effectiveMaxLevel.ToString();
                string levelDesc = SkillLevelDescriptionFormatter.BuildLevelDescription(
                    skillDef,
                    skillProgress.skill_level,
                    runtimeContext
                );
                if (!string.IsNullOrEmpty(levelDesc))
                {
                    (PanelContainer effectBox, VBoxContainer effectBody) = CreateRecessBlock(padH: 10, padV: 7);
                    effectBox.AddThemeStyleboxOverride(
                        "panel",
                        PartyUiStyleFactory.CreateCardStyle(
                            bg: PartyUiStyleFactory.RecessBg,
                            leftAccentWidth: 3,
                            leftAccentColor: PartyUiStyleFactory.BorderGold,
                            padH: 10,
                            padV: 7
                        )
                    );
                    effectBody.AddChild(CreateVisualLabel("当前效果", 11, PartyUiStyleFactory.TextGold, wrap: false));
                    effectBody.AddChild(CreateVisualLabel(levelDesc, 13, PartyUiStyleFactory.TextIvory));
                    infoCol.AddChild(effectBox);
                }

                List<string> previewLines = _build_level_override_preview(
                    skillDef,
                    skillProgress.skill_level
                );
                if (previewLines.Count > 0)
                {
                    (PanelContainer previewBox, VBoxContainer previewBody) = CreateRecessBlock(padH: 10, padV: 6);
                    foreach (string previewLine in previewLines)
                    {
                        previewBody.AddChild(
                            CreateVisualLabel(previewLine.Trim(), 12, PartyUiStyleFactory.AccentAzure)
                        );
                    }
                    infoCol.AddChild(previewBox);
                }
            }

            if (skillProgress.merged_from_skill_ids.Count > 0)
            {
                infoCol.AddChild(
                    CreateVisualLabel(
                        $"融合来源：{_format_skill_id_list(skillProgress.merged_from_skill_ids)}",
                        12,
                        PartyUiStyleFactory.TextSubtle
                    )
                );
            }
        }
    }

    private static Color ResolveSkillAccentColor(
        SkillDefinition skillDef,
        UnitSkillProgress skillProgress
    )
    {
        if (skillProgress.is_core)
            return PartyUiStyleFactory.BorderGold;
        if (skillDef == null)
            return PartyUiStyleFactory.AccentSlate;
        if (skillDef.SkillType == (StringName)"combat")
            return PartyUiStyleFactory.AccentCrimson;
        if (skillDef.SkillType == (StringName)"active")
            return PartyUiStyleFactory.AccentAzure;
        if (skillDef.SkillType == (StringName)"passive")
            return PartyUiStyleFactory.AccentEmerald;
        return PartyUiStyleFactory.AccentSlate;
    }

    // =========================================================================
    // Tab 5: 装备
    // =========================================================================

    private static readonly Color EquipSelectedSlotBorderColor = new("e2c27e");
    private static readonly Color EquipSelectedSlotBgColor = new(0.145f, 0.125f, 0.082f, 0.96f);
    private static readonly Color EquipEmptySlotBgColor = new(0.035f, 0.045f, 0.060f, 0.92f);
    private static readonly Color EquipOccupiedSlotBorderColor = new(0.64f, 0.52f, 0.34f, 0.58f);
    private static readonly Color EquipEmptyEmblemColor = new(0.55f, 0.47f, 0.34f, 0.65f);
    private static readonly Color EquipOccupiedIconModulate = new(0.70f, 0.70f, 0.70f, 0.45f);

    partial void RefreshEquipmentVisualTabOnly()
    {
        if (_details_tabs != null && !_visualTabsInitialized)
            SetupVisualTabs();

        if (_equipmentVisualRoot == null || !GodotObject.IsInstanceValid(_equipmentVisualRoot))
            return;

        PartyMemberState memberState = _resolve_member_state(_selected_member_id);
        if (memberState == null)
        {
            ClearEquipmentSlotHover();
            _equipmentSlotTilesById.Clear();
            PartyUiStyleFactory.ClearVisualContainer(_equipmentVisualRoot);
            _equipmentVisualRoot.AddChild(
                PartyUiStyleFactory.CreateEmptyStateCard("当前成员数据不可用。")
            );
            return;
        }

        PopulateEquipmentVisualTab(memberState);
    }

    private const int CompactEquipmentSlotSize = 56;
    private readonly Dictionary<StringName, PanelContainer> _equipmentSlotTilesById = new();

    private void BuildEquipmentVisualTab(PartyMemberState memberState) =>
        PopulateEquipmentVisualTab(memberState);

    public bool TriggerEquipmentSlotHoverForTest(StringName slotId)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(slotId);
        if (
            !_equipmentSlotTilesById.TryGetValue(normalized, out PanelContainer tile)
            || tile == null
            || !GodotObject.IsInstanceValid(tile)
            || !tile.IsVisibleInTree()
        )
        {
            return false;
        }
        ShowEquipmentSlotHoverTooltip(normalized, tile);
        return equipment_hover_tooltip != null && equipment_hover_tooltip.Visible;
    }

    public bool TriggerOverviewEquipmentHoverForTest(StringName slotId)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(slotId);
        if (
            !_overviewEquipChipsBySlotId.TryGetValue(normalized, out PanelContainer chip)
            || chip == null
            || !GodotObject.IsInstanceValid(chip)
            || !chip.IsVisibleInTree()
        )
        {
            return false;
        }
        ShowOverviewEquipmentHoverTooltip(normalized, chip);
        return equipment_hover_tooltip != null && equipment_hover_tooltip.Visible;
    }

    private void PopulateEquipmentVisualTab(PartyMemberState memberState)
    {
        if (_equipmentVisualRoot == null || !GodotObject.IsInstanceValid(_equipmentVisualRoot))
            return;

        ClearEquipmentSlotHover();
        _equipmentSlotTilesById.Clear();
        PartyUiStyleFactory.ClearVisualContainer(_equipmentVisualRoot);

        if (memberState == null)
        {
            _equipmentVisualRoot.AddChild(
                PartyUiStyleFactory.CreateEmptyStateCard("暂无装备数据。")
            );
            return;
        }

        EquipmentState equipmentState = memberState.equipment_state;
        IReadOnlyList<StringName> allSlotIds = EquipmentRules.GetAllSlotIdsTyped();
        if (allSlotIds.Count == 0)
            return;

        // 1. Resolve default selected slot if unset or invalid
        if (
            _selectedEquipmentSlotId == (StringName)""
            || !EquipmentRules.IsValidSlot(_selectedEquipmentSlotId)
        )
        {
            StringName defaultSlotId = allSlotIds[0];
            foreach (StringName slotId in allSlotIds)
            {
                StringName anchorSlotId = GetEntrySlotForSlot(equipmentState, slotId);
                if (anchorSlotId != slotId)
                    continue;
                EquipmentEntryState entry = equipmentState?.GetEntry(slotId);
                if (entry != null && entry.item_id != (StringName)"")
                {
                    defaultSlotId = slotId;
                    break;
                }
            }
            _selectedEquipmentSlotId = defaultSlotId;
        }

        StringName selectedSlotId = _selectedEquipmentSlotId;

        int equippedCount = 0;
        foreach (StringName slotId in allSlotIds)
        {
            StringName anchorSlotId = GetEntrySlotForSlot(equipmentState, slotId);
            if (anchorSlotId != slotId)
                continue;
            EquipmentEntryState entry = equipmentState?.GetEntry(slotId);
            if (entry != null && entry.item_id != (StringName)"")
                equippedCount += 1;
        }

        StringName selectedAnchorSlotId = GetEntrySlotForSlot(equipmentState, selectedSlotId);
        bool selectedIsOccupiedByOther =
            selectedAnchorSlotId != (StringName)"" && selectedAnchorSlotId != selectedSlotId;
        EquipmentEntryState selectedEntry =
            !selectedIsOccupiedByOther && selectedAnchorSlotId == selectedSlotId
                ? equipmentState?.GetEntry(selectedSlotId)
                : null;
        bool selectedIsEquipped =
            selectedEntry != null && selectedEntry.item_id != (StringName)"";

        // 2. Section 1: Compact 12-Slot Square Equipment Socket Board + Loadout Summary & Quick Action Row
        var boardFrame = new PanelContainer
        {
            Name = "EquipmentBoardFrame",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        boardFrame.AddThemeStyleboxOverride("panel", PartyUiStyleFactory.CreateRecessStyle(10, 8));
        _equipmentVisualRoot.AddChild(boardFrame);

        var boardRow = new HBoxContainer
        {
            Name = "EquipmentBoardRow",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        boardRow.AddThemeConstantOverride("separation", 14);
        boardFrame.AddChild(boardRow);

        var slotGrid = new VBoxContainer
        {
            Name = "EquipmentSlotGrid",
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        slotGrid.AddThemeConstantOverride("separation", 6);
        boardRow.AddChild(slotGrid);

        int splitIndex = Math.Min(6, allSlotIds.Count);
        slotGrid.AddChild(
            BuildCompactEquipmentSlotRow(
                "EquipmentSlotRowPrimary",
                "武·防",
                allSlotIds,
                0,
                splitIndex,
                equipmentState,
                selectedSlotId
            )
        );
        if (allSlotIds.Count > splitIndex)
        {
            slotGrid.AddChild(
                BuildCompactEquipmentSlotRow(
                    "EquipmentSlotRowAccessory",
                    "饰·佩",
                    allSlotIds,
                    splitIndex,
                    allSlotIds.Count,
                    equipmentState,
                    selectedSlotId
                )
            );
        }

        // Right-side compact summary & quick action row filling remaining horizontal space beside the 6x2 sockets
        boardRow.AddChild(
            BuildEquipmentBoardSummaryPanel(
                memberState,
                equipmentState,
                selectedSlotId,
                selectedAnchorSlotId,
                selectedIsOccupiedByOther,
                selectedEntry,
                selectedIsEquipped,
                equippedCount,
                allSlotIds.Count
            )
        );

        // 3. Section 2: Gear Set Progress Cards
        AppendGearSetProgressVisualSection(memberState);
    }

    private HBoxContainer BuildCompactEquipmentSlotRow(
        string rowName,
        string groupTag,
        IReadOnlyList<StringName> allSlotIds,
        int startIndex,
        int endExclusive,
        EquipmentState equipmentState,
        StringName selectedSlotId
    )
    {
        var row = new HBoxContainer
        {
            Name = rowName,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        row.AddThemeConstantOverride("separation", 6);

        var tagLabel = new Label
        {
            Text = groupTag,
            CustomMinimumSize = new Vector2(38, CompactEquipmentSlotSize),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        tagLabel.AddThemeFontSizeOverride("font_size", 11);
        tagLabel.AddThemeColorOverride("font_color", PartyUiStyleFactory.TextGold);
        row.AddChild(tagLabel);

        for (int index = startIndex; index < endExclusive; index++)
        {
            StringName slotId = allSlotIds[index];
            PanelContainer tile = BuildEquipmentSlotTile(
                equipmentState,
                slotId,
                slotId == selectedSlotId
            );
            _equipmentSlotTilesById[slotId] = tile;
            row.AddChild(tile);
        }

        return row;
    }

    private Button CreateEquipmentOpenWarehouseButton(bool primary = false, float height = 28f)
    {
        var openWarehouseButton = new Button
        {
            Name = "EquipmentOpenWarehouseButton",
            Text = "打开仓库",
            CustomMinimumSize = new Vector2(78, height),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        PartyUiStyleFactory.ApplyCompactButtonStyles(openWarehouseButton, primary: primary);
        openWarehouseButton.Pressed += () =>
            DeferEquipmentUiAction(() =>
            {
                ClearEquipmentSlotHover();
                RequestOpenWarehouse();
            });
        return openWarehouseButton;
    }

    private VBoxContainer BuildEquipmentBoardSummaryPanel(
        PartyMemberState memberState,
        EquipmentState equipmentState,
        StringName selectedSlotId,
        StringName selectedAnchorSlotId,
        bool selectedIsOccupiedByOther,
        EquipmentEntryState selectedEntry,
        bool selectedIsEquipped,
        int equippedCount,
        int totalSlotCount
    )
    {
        var summary = new VBoxContainer
        {
            Name = "EquipmentBoardSummary",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        summary.AddThemeConstantOverride("separation", 6);

        HFlowContainer topBadges = CreateVisualFlowRow(6, 4);
        topBadges.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"当前：{EquipmentRules.GetSlotLabel(selectedSlotId)}",
                PartyUiStyleFactory.BorderGold,
                fontSize: 12
            )
        );
        topBadges.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"{equippedCount} / {totalSlotCount} 已穿戴",
                equippedCount > 0 ? PartyUiStyleFactory.TextGold : PartyUiStyleFactory.AccentSlate,
                fontSize: 11
            )
        );
        summary.AddChild(topBadges);

        // Compact SelectedSlotActionRow (no static equipment effect box)
        if (selectedIsEquipped && selectedEntry != null)
        {
            ItemDefinition itemDef = GetTypedObject(_itemDefinitions, selectedEntry.item_id);
            EquipmentInstanceState instance = selectedEntry.GetEquipmentInstance();
            string itemName = _get_item_display_name(selectedEntry.item_id);
            int rarity = instance?.rarity ?? 0;
            bool isWorldUnique = WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(itemDef);
            Color rarityAccent = ItemSlotTile.GetRarityAccentColor(
                rarity,
                isEquipment: true,
                isSkillBook: false,
                isWorldUnique: isWorldUnique
            );

            HFlowContainer actionRow = CreateVisualFlowRow(8, 4);
            actionRow.Name = "SelectedSlotActionRow";

            var equippedChip = new PanelContainer
            {
                Name = $"SelectedEquipChip_{selectedSlotId}",
                CustomMinimumSize = new Vector2(0, 30),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            equippedChip.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardBg,
                    border: new Color(rarityAccent.R, rarityAccent.G, rarityAccent.B, 0.72f),
                    padH: 7,
                    padV: 3,
                    cornerRadius: 3
                )
            );

            HBoxContainer chipRow = CreateVisualHBox(6);
            chipRow.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            chipRow.Alignment = BoxContainer.AlignmentMode.Center;
            equippedChip.AddChild(chipRow);

            PanelContainer iconBox = PartyUiStyleFactory.CreateIconBox(
                this,
                itemDef?.IconAssetId,
                itemName,
                rarityAccent,
                24
            );
            iconBox.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            chipRow.AddChild(iconBox);

            Label nameLabel = CreateVisualLabel(
                itemName,
                13,
                rarityAccent.Lerp(PartyUiStyleFactory.TextIvory, 0.35f),
                wrap: false
            );
            nameLabel.VerticalAlignment = VerticalAlignment.Center;
            chipRow.AddChild(nameLabel);

            SetSubtreeMouseIgnore(chipRow);

            StringName capturedSlotId = selectedSlotId;
            equippedChip.MouseEntered += () =>
                ShowActionChipHoverTooltip(capturedSlotId, equippedChip);
            equippedChip.MouseExited += () =>
                HideEquipmentHoverByKey(BuildActionChipHoverKey(capturedSlotId));
            actionRow.AddChild(equippedChip);

            var unequipButton = new Button
            {
                Name = $"UnequipSlotButton_{selectedSlotId}",
                Text = "卸下",
                CustomMinimumSize = new Vector2(58, 30),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            PartyUiStyleFactory.ApplyCompactButtonStyles(unequipButton, primary: false);
            unequipButton.Pressed += () =>
                DeferEquipmentUiAction(() =>
                {
                    ClearEquipmentSlotHover();
                    RequestUnequipSlot(capturedSlotId);
                });
            actionRow.AddChild(unequipButton);
            actionRow.AddChild(CreateEquipmentOpenWarehouseButton(primary: false, height: 30f));

            summary.AddChild(actionRow);
        }
        else if (selectedIsOccupiedByOther)
        {
            EquipmentEntryState anchorEntry = equipmentState?.GetEntry(selectedAnchorSlotId);
            StringName anchorItemId = anchorEntry?.item_id ?? new StringName("");
            string anchorSlotLabel = EquipmentRules.GetSlotLabel(selectedAnchorSlotId);
            string anchorItemName = anchorItemId != (StringName)""
                ? _get_item_display_name(anchorItemId)
                : "双手装备";

            VBoxContainer actionRow = CreateVisualVBox(5);
            actionRow.Name = "SelectedSlotActionRow";

            actionRow.AddChild(
                CreateVisualLabel(
                    $"由「{anchorSlotLabel}」联动占用（{anchorItemName}）",
                    12,
                    PartyUiStyleFactory.AccentAmber
                )
            );

            HFlowContainer buttonsRow = CreateVisualFlowRow(6, 4);
            StringName capturedAnchorSlotId = selectedAnchorSlotId;

            var inspectButton = new Button
            {
                Name = $"InspectAnchorSlotButton_{selectedAnchorSlotId}",
                Text = $"查看{anchorSlotLabel}",
                CustomMinimumSize = new Vector2(78, 26),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            PartyUiStyleFactory.ApplyCompactButtonStyles(inspectButton, primary: true);
            inspectButton.Pressed += () =>
                DeferEquipmentUiAction(() =>
                {
                    ClearEquipmentSlotHover();
                    SelectEquipmentSlot(capturedAnchorSlotId);
                });
            buttonsRow.AddChild(inspectButton);

            var unequipAnchorButton = new Button
            {
                Name = $"UnequipSlotButton_{selectedAnchorSlotId}",
                Text = $"卸下{anchorSlotLabel}",
                CustomMinimumSize = new Vector2(78, 26),
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            PartyUiStyleFactory.ApplyCompactButtonStyles(unequipAnchorButton, primary: false);
            unequipAnchorButton.Pressed += () =>
                DeferEquipmentUiAction(() =>
                {
                    ClearEquipmentSlotHover();
                    RequestUnequipSlot(capturedAnchorSlotId);
                });
            buttonsRow.AddChild(unequipAnchorButton);
            buttonsRow.AddChild(CreateEquipmentOpenWarehouseButton(primary: false, height: 26f));

            actionRow.AddChild(buttonsRow);
            summary.AddChild(actionRow);
        }
        else
        {
            VBoxContainer actionRow = CreateVisualVBox(4);
            actionRow.Name = "SelectedSlotActionRow";
            actionRow.AddChild(
                CreateVisualLabel(
                    "当前空置 · 请打开共享仓库穿戴装备",
                    12,
                    PartyUiStyleFactory.TextIvory
                )
            );
            actionRow.AddChild(
                CreateVisualLabel(
                    GetSlotPurposeDescription(selectedSlotId),
                    11,
                    PartyUiStyleFactory.TextMuted
                )
            );
            actionRow.AddChild(CreateEquipmentOpenWarehouseButton(primary: true, height: 28f));
            summary.AddChild(actionRow);
        }

        // Active gear set pills when present
        PartyManagementMemberView memberView = GetMemberView(memberState.member_id);
        GearSetEvaluationSnapshot gearSets = memberView?.GearSets;
        if (gearSets != null && gearSets.ActiveSets.Count > 0)
        {
            HFlowContainer setPills = CreateVisualFlowRow(6, 4);
            foreach (GearSetActivationSummary set in gearSets.ActiveSets)
            {
                if (set == null || set.EquippedPieceCount <= 0)
                    continue;
                int activeCount = 0;
                foreach (GearSetThresholdStatus threshold in set.Thresholds)
                {
                    if (threshold != null && threshold.IsActive)
                        activeCount += 1;
                }
                string setName = string.IsNullOrEmpty(set.DisplayName)
                    ? set.GearSetId.ToString()
                    : set.DisplayName;
                setPills.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"{setName} {set.EquippedPieceCount}/{set.TotalPieceCount}",
                        activeCount > 0
                            ? PartyUiStyleFactory.AccentEmerald
                            : PartyUiStyleFactory.AccentSlate,
                        fontSize: 11
                    )
                );
            }
            if (setPills.GetChildCount() > 0)
                summary.AddChild(setPills);
            else
                setPills.Free();
        }

        summary.AddChild(
            CreateVisualLabel(
                "悬停装备查看独立词条与特性 · 换装请打开共享仓库",
                11,
                PartyUiStyleFactory.TextSubtle
            )
        );

        return summary;
    }

    private PanelContainer BuildEquipmentSlotTile(
        EquipmentState equipmentState,
        StringName slotId,
        bool isSelected
    )
    {
        StringName anchorSlotId = GetEntrySlotForSlot(equipmentState, slotId);
        bool isOccupiedByOther =
            anchorSlotId != (StringName)"" && anchorSlotId != slotId;
        EquipmentEntryState entry =
            !isOccupiedByOther && anchorSlotId == slotId
                ? equipmentState?.GetEntry(slotId)
                : null;
        bool isEquipped = entry != null && entry.item_id != (StringName)"";
        EquipmentEntryState anchorEntry = isOccupiedByOther
            ? equipmentState?.GetEntry(anchorSlotId)
            : null;

        ItemDefinition itemDef = isEquipped
            ? GetTypedObject(_itemDefinitions, entry.item_id)
            : null;
        EquipmentInstanceState instance = isEquipped ? entry.GetEquipmentInstance() : null;
        int rarity = instance?.rarity ?? 0;
        bool isWorldUnique =
            isEquipped && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(itemDef);
        Color rarityAccent = isEquipped
            ? ItemSlotTile.GetRarityAccentColor(
                rarity,
                isEquipment: true,
                isSkillBook: false,
                isWorldUnique: isWorldUnique
            )
            : PartyUiStyleFactory.BorderSubtle;

        Color tileBg;
        Color tileBorder;
        int borderWidth;
        if (isSelected)
        {
            tileBg = EquipSelectedSlotBgColor;
            tileBorder = EquipSelectedSlotBorderColor;
            borderWidth = 2;
        }
        else if (isEquipped)
        {
            tileBg = PartyUiStyleFactory.CardBg;
            tileBorder = new Color(rarityAccent.R, rarityAccent.G, rarityAccent.B, 0.85f);
            borderWidth = 2;
        }
        else if (isOccupiedByOther)
        {
            tileBg = PartyUiStyleFactory.CardMutedBg;
            tileBorder = EquipOccupiedSlotBorderColor;
            borderWidth = 1;
        }
        else
        {
            tileBg = EquipEmptySlotBgColor;
            tileBorder = PartyUiStyleFactory.BorderSubtle;
            borderWidth = 1;
        }

        var tile = new PanelContainer
        {
            Name = $"EquipSlotTile_{slotId}",
            CustomMinimumSize = new Vector2(CompactEquipmentSlotSize, CompactEquipmentSlotSize),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        tile.AddThemeStyleboxOverride(
            "panel",
            new StyleBoxFlat
            {
                BgColor = tileBg,
                BorderColor = tileBorder,
                BorderWidthLeft = borderWidth,
                BorderWidthTop = borderWidth,
                BorderWidthRight = borderWidth,
                BorderWidthBottom = borderWidth,
                ContentMarginLeft = 0,
                ContentMarginRight = 0,
                ContentMarginTop = 0,
                ContentMarginBottom = 0,
                CornerRadiusTopLeft = 3,
                CornerRadiusTopRight = 3,
                CornerRadiusBottomRight = 3,
                CornerRadiusBottomLeft = 3,
            }
        );

        var iconMargin = new MarginContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        iconMargin.AddThemeConstantOverride("margin_left", 4);
        iconMargin.AddThemeConstantOverride("margin_right", 4);
        iconMargin.AddThemeConstantOverride("margin_top", 4);
        iconMargin.AddThemeConstantOverride("margin_bottom", 4);
        tile.AddChild(iconMargin);

        if (isEquipped)
        {
            string itemName = _get_item_display_name(entry.item_id);
            Texture2D iconTexture = PartyUiStyleFactory.TryLoadContentTexture(
                this,
                itemDef?.IconAssetId
            );
            if (iconTexture != null)
            {
                iconMargin.AddChild(
                    new TextureRect
                    {
                        Name = "IconRect",
                        Texture = iconTexture,
                        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                        SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                    }
                );
            }
            else
            {
                iconMargin.AddChild(CreateCompactMonogramLabel(itemName, rarityAccent));
            }
            if (instance != null)
                AttachMiniDurabilityStrip(tile, instance);
        }
        else if (isOccupiedByOther)
        {
            StringName anchorItemId = anchorEntry?.item_id ?? new StringName("");
            ItemDefinition anchorItemDef = anchorItemId != (StringName)""
                ? GetTypedObject(_itemDefinitions, anchorItemId)
                : null;
            string anchorName = anchorItemId != (StringName)""
                ? _get_item_display_name(anchorItemId)
                : EquipmentRules.GetSlotLabel(anchorSlotId);
            Texture2D anchorTexture = PartyUiStyleFactory.TryLoadContentTexture(
                this,
                anchorItemDef?.IconAssetId
            );
            if (anchorTexture != null)
            {
                iconMargin.AddChild(
                    new TextureRect
                    {
                        Name = "IconRect",
                        Texture = anchorTexture,
                        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                        SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                        Modulate = EquipOccupiedIconModulate,
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                    }
                );
            }
            else
            {
                Label mono = CreateCompactMonogramLabel(anchorName, PartyUiStyleFactory.AccentAmber);
                mono.Modulate = EquipOccupiedIconModulate;
                iconMargin.AddChild(mono);
            }
        }
        else
        {
            var emblem = new Label
            {
                Text = GetSlotEmblemGlyph(slotId),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            emblem.AddThemeFontSizeOverride("font_size", 18);
            emblem.AddThemeColorOverride(
                "font_color",
                isSelected ? PartyUiStyleFactory.TextGold : EquipEmptyEmblemColor
            );
            iconMargin.AddChild(emblem);
        }

        // Corner chrome overlay (linkage tag top-left when occupied by another slot)
        if (isOccupiedByOther)
        {
            var chromeOverlay = new Control
            {
                Name = "SlotChromeOverlay",
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            tile.AddChild(chromeOverlay);

            PanelContainer linkBadge = CreateMiniSlotBadge("联", PartyUiStyleFactory.AccentAmber);
            linkBadge.MouseFilter = Control.MouseFilterEnum.Ignore;
            linkBadge.LayoutMode = 1;
            linkBadge.AnchorLeft = 0f;
            linkBadge.AnchorTop = 0f;
            linkBadge.AnchorRight = 0f;
            linkBadge.AnchorBottom = 0f;
            linkBadge.OffsetLeft = 2f;
            linkBadge.OffsetTop = 2f;
            linkBadge.OffsetRight = 20f;
            linkBadge.OffsetBottom = 17f;
            chromeOverlay.AddChild(linkBadge);
        }

        // Full-tile transparent click & hover target (Pass preserves smooth ScrollContainer wheel scrolling)
        StringName capturedSlotId = slotId;
        var emptyStyle = new StyleBoxEmpty();
        var hoverStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.89f, 0.76f, 0.49f, 0.14f),
            BorderColor = new Color(0.95f, 0.85f, 0.60f, 0.78f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };
        var pressedStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.89f, 0.76f, 0.49f, 0.22f),
            BorderColor = EquipSelectedSlotBorderColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomRight = 3,
            CornerRadiusBottomLeft = 3,
        };

        var hitButton = new Button
        {
            Name = $"EquipSlotButton_{slotId}",
            Flat = true,
            Text = "",
            FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Pass,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            ButtonMask = MouseButtonMask.Left,
        };
        hitButton.AddThemeStyleboxOverride("normal", emptyStyle);
        hitButton.AddThemeStyleboxOverride("focus", emptyStyle);
        hitButton.AddThemeStyleboxOverride("disabled", emptyStyle);
        hitButton.AddThemeStyleboxOverride("hover", hoverStyle);
        hitButton.AddThemeStyleboxOverride("pressed", pressedStyle);
        hitButton.AddThemeStyleboxOverride("hover_pressed", pressedStyle);
        hitButton.MouseEntered += () => ShowEquipmentSlotHoverTooltip(capturedSlotId, tile);
        hitButton.MouseExited += () => HideEquipmentSlotHoverTooltip(capturedSlotId);
        hitButton.Pressed += () =>
            DeferEquipmentUiAction(() =>
            {
                ClearEquipmentSlotHover();
                SelectEquipmentSlot(capturedSlotId);
            });
        tile.AddChild(hitButton);

        return tile;
    }

    private static Label CreateCompactMonogramLabel(string displayName, Color accent)
    {
        string trimmed = (displayName ?? "").Trim();
        string glyph = trimmed.Length == 0
            ? "装"
            : trimmed.Length == 1
                ? trimmed
                : trimmed.Substring(0, 2);
        var label = new Label
        {
            Text = glyph,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", accent.Lerp(PartyUiStyleFactory.TextIvory, 0.45f));
        return label;
    }

    private static string BuildSlotHoverKey(StringName slotId) => $"slot:{slotId}";

    private static string BuildActionChipHoverKey(StringName slotId) => $"action:{slotId}";

    private static string BuildOverviewHoverKey(StringName slotId) => $"overview:{slotId}";

    private Vector2 ResolveTooltipViewportSize()
    {
        Vector2 viewportSize = Size;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            viewportSize = GetViewportRect().Size;
        return viewportSize;
    }

    private void ShowEquipmentSlotHoverTooltip(StringName slotId, Control anchorControl) =>
        ShowEquipmentSlotHoverTooltipWithKey(
            slotId,
            anchorControl,
            BuildSlotHoverKey(slotId),
            footerHintOverride: null
        );

    private void ShowActionChipHoverTooltip(StringName slotId, Control anchorControl) =>
        ShowEquipmentSlotHoverTooltipWithKey(
            slotId,
            anchorControl,
            BuildActionChipHoverKey(slotId),
            footerHintOverride: null
        );

    private void ShowOverviewEquipmentHoverTooltip(StringName slotId, Control anchorControl) =>
        ShowEquipmentSlotHoverTooltipWithKey(
            slotId,
            anchorControl,
            BuildOverviewHoverKey(slotId),
            footerHintOverride: "切换至「装备」分页可查看槽位与一键卸下 · 换装请打开共享仓库"
        );

    private void ShowEquipmentSlotHoverTooltipWithKey(
        StringName slotId,
        Control anchorControl,
        string hoverKey,
        string footerHintOverride
    )
    {
        if (
            equipment_hover_tooltip == null
            || !GodotObject.IsInstanceValid(equipment_hover_tooltip)
            || anchorControl == null
            || !GodotObject.IsInstanceValid(anchorControl)
            || !Visible
        )
        {
            return;
        }

        PartyMemberState memberState = _resolve_member_state(_selected_member_id);
        if (memberState == null)
        {
            ClearEquipmentSlotHover();
            return;
        }

        _hoveredEquipmentTooltipKey = hoverKey;
        ItemTooltipData data = BuildEquipmentSlotTooltipData(
            memberState.equipment_state,
            slotId,
            footerHintOverride
        );
        equipment_hover_tooltip.ShowTooltip(
            data,
            anchorControl.GetGlobalRect(),
            ResolveTooltipViewportSize(),
            anchorControl
        );
    }

    private void HideEquipmentSlotHoverTooltip(StringName slotId) =>
        HideEquipmentHoverByKey(BuildSlotHoverKey(slotId));

    private void HideEquipmentHoverByKey(string hoverKey)
    {
        if (_hoveredEquipmentTooltipKey == hoverKey)
        {
            _hoveredEquipmentTooltipKey = "";
            equipment_hover_tooltip?.RequestHideTooltip();
        }
    }

    private static string NormalizeTooltipEntryText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        return text.Trim().TrimEnd('。', '.').Replace(" ", "", StringComparison.Ordinal);
    }

    private List<ItemTooltipEntryData> BuildEquipmentTooltipEntries(
        ItemDefinition itemDef,
        EquipmentInstanceState instance
    )
    {
        var entries = new List<ItemTooltipEntryData>();
        var emittedTraitDescriptions = new HashSet<string>(StringComparer.Ordinal);
        var emittedNormalizedTexts = new HashSet<string>(StringComparer.Ordinal);

        if (itemDef != null)
        {
            string damageLabel = _build_weapon_damage_label(itemDef);
            if (!string.IsNullOrEmpty(damageLabel))
            {
                entries.Add(
                    new ItemTooltipEntryData("武器伤害", damageLabel, "", ItemTooltipEntryTone.Stat)
                );
                emittedNormalizedTexts.Add(NormalizeTooltipEntryText(damageLabel));
            }

            string propertyLabel = _build_weapon_property_label(itemDef);
            if (!string.IsNullOrEmpty(propertyLabel))
            {
                foreach (
                    string rawProp in propertyLabel.Split(
                        '、',
                        StringSplitOptions.RemoveEmptyEntries
                    )
                )
                {
                    string prop = rawProp.Trim();
                    if (string.IsNullOrEmpty(prop))
                        continue;
                    entries.Add(
                        new ItemTooltipEntryData("武器特性", prop, "", ItemTooltipEntryTone.Stat)
                    );
                    emittedNormalizedTexts.Add(NormalizeTooltipEntryText(prop));
                }
            }

            if (itemDef.IsArmor())
            {
                string maxDexText =
                    itemDef.MaxDexBonus < 0 ? "不限" : itemDef.MaxDexBonus.ToString();
                string armorText = $"护甲敏捷上限：{maxDexText}";
                entries.Add(
                    new ItemTooltipEntryData("防具", armorText, "", ItemTooltipEntryTone.Stat)
                );
                emittedNormalizedTexts.Add(NormalizeTooltipEntryText(armorText));
            }

            List<string> modifiers = _build_modifier_lines(itemDef.AttributeModifiers);
            foreach (string rawMod in modifiers)
            {
                string mod = (rawMod ?? "").Trim();
                if (string.IsNullOrEmpty(mod))
                    continue;
                entries.Add(new ItemTooltipEntryData("属性", mod, "", ItemTooltipEntryTone.Stat));
                emittedNormalizedTexts.Add(NormalizeTooltipEntryText(mod));
            }

            foreach (StringName traitId in itemDef.GetTraitIdsTyped())
            {
                TraitDefinition traitDef = _get_trait_def(traitId);
                if (traitDef == null || string.IsNullOrEmpty(traitDef.DisplayName))
                    continue;
                string traitDesc = (traitDef.Description ?? "").Trim();
                if (!string.IsNullOrEmpty(traitDesc))
                {
                    emittedTraitDescriptions.Add(traitDesc);
                    emittedNormalizedTexts.Add(NormalizeTooltipEntryText(traitDesc));
                }
                entries.Add(
                    new ItemTooltipEntryData(
                        "固有特性",
                        traitDef.DisplayName,
                        traitDesc,
                        ItemTooltipEntryTone.FixedTrait
                    )
                );
            }
        }

        if (instance?.trait_instances != null)
        {
            foreach (TraitInstanceState trait in instance.trait_instances)
            {
                if (trait == null)
                    continue;
                TraitDefinition definition = _get_trait_def(trait.trait_id);
                string affixName = !string.IsNullOrWhiteSpace(definition?.DisplayName)
                    ? definition.DisplayName
                    : trait.trait_id.ToString();
                string title = $"{affixName}（等级 {trait.rank} · 层数 {trait.stacks}）";
                string affixDesc = (definition?.Description ?? "").Trim();
                string rollsText = CharacterTraitDisplayText.FormatRollValues(trait.roll_values);
                string body;
                if (!string.IsNullOrEmpty(affixDesc) && !string.IsNullOrEmpty(rollsText))
                    body = $"{affixDesc}\n{rollsText}";
                else if (!string.IsNullOrEmpty(affixDesc))
                    body = affixDesc;
                else
                    body = rollsText;

                entries.Add(
                    new ItemTooltipEntryData(
                        "随机词条",
                        title,
                        body,
                        ItemTooltipEntryTone.RandomAffix
                    )
                );
            }
        }

        string fullDescription = (itemDef?.Description ?? "").Trim();
        if (
            !string.IsNullOrEmpty(fullDescription)
            && !emittedTraitDescriptions.Contains(fullDescription)
            && !emittedNormalizedTexts.Contains(NormalizeTooltipEntryText(fullDescription))
        )
        {
            foreach (
                string rawClause in fullDescription.Split(
                    new[] { '；', ';', '\n' },
                    StringSplitOptions.RemoveEmptyEntries
                )
            )
            {
                string clause = rawClause.Trim();
                if (string.IsNullOrEmpty(clause))
                    continue;
                string normalizedClause = NormalizeTooltipEntryText(clause);
                if (
                    emittedTraitDescriptions.Contains(clause)
                    || emittedNormalizedTexts.Contains(normalizedClause)
                )
                {
                    continue;
                }
                emittedNormalizedTexts.Add(normalizedClause);
                entries.Add(
                    new ItemTooltipEntryData(
                        "装备效果",
                        clause,
                        "",
                        ItemTooltipEntryTone.EffectNote
                    )
                );
            }
        }

        return entries;
    }

    private ItemTooltipData BuildEquipmentSlotTooltipData(
        EquipmentState equipmentState,
        StringName slotId,
        string footerHintOverride = null
    )
    {
        string slotLabel = EquipmentRules.GetSlotLabel(slotId);
        string slotPurpose = GetSlotPurposeDescription(slotId);

        StringName anchorSlotId = GetEntrySlotForSlot(equipmentState, slotId);
        bool isOccupiedByOther =
            anchorSlotId != (StringName)"" && anchorSlotId != slotId;
        EquipmentEntryState entry =
            !isOccupiedByOther && anchorSlotId == slotId
                ? equipmentState?.GetEntry(slotId)
                : null;
        bool isEquipped = entry != null && entry.item_id != (StringName)"";

        if (isEquipped)
        {
            ItemDefinition itemDef = GetTypedObject(_itemDefinitions, entry.item_id);
            EquipmentInstanceState instance = entry.GetEquipmentInstance();
            string itemName = _get_item_display_name(entry.item_id);
            int rarity = instance?.rarity ?? 0;
            bool isWorldUnique = WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(itemDef);
            Color rarityAccent = ItemSlotTile.GetRarityAccentColor(
                rarity,
                isEquipment: true,
                isSkillBook: false,
                isWorldUnique: isWorldUnique
            );
            string rarityLabel = ItemSlotTile.GetRarityDisplayName(rarity);
            string typeLabel = itemDef != null
                ? _get_equipment_type_label(itemDef.GetEquipmentTypeIdNormalized())
                : "装备";

            var metrics = new List<ItemTooltipMetricData>
            {
                new("槽位", slotLabel, PartyUiStyleFactory.TextGold),
            };
            if (instance != null)
            {
                int maxDurability = Math.Max(
                    EquipmentDurabilityRules.GetMaxDurabilityForRarity(instance.rarity),
                    1
                );
                float ratio = Mathf.Clamp((float)instance.current_durability / maxDurability, 0f, 1f);
                metrics.Add(
                    new(
                        "耐久",
                        $"{instance.current_durability} / {maxDurability}",
                        ResolveDurabilityColor(ratio)
                    )
                );
            }

            string calloutText = "";
            if (entry.occupied_slot_ids != null && entry.occupied_slot_ids.Count > 1)
            {
                string occupiedLabels = string.Join(
                    "、",
                    entry.occupied_slot_ids.Select(EquipmentRules.GetSlotLabel)
                );
                calloutText = $"双槽占用：同时占用「{occupiedLabels}」。";
            }
            string subtitle = $"{slotLabel}槽位 · {typeLabel} · {rarityLabel}"
                + (isWorldUnique ? " · 世界唯一" : "");

            return new ItemTooltipData
            {
                Title = itemName,
                TitleColorOverride = rarityAccent.Lerp(PartyUiStyleFactory.TextIvory, 0.25f),
                Subtitle = subtitle,
                AccentColor = rarityAccent,
                IconTexture = PartyUiStyleFactory.TryLoadContentTexture(this, itemDef?.IconAssetId),
                Metrics = metrics,
                MetaSummary = $"槽位用途：{slotPurpose}",
                CalloutText = calloutText,
                CalloutTone = ItemTooltipCalloutTone.Gold,
                Entries = BuildEquipmentTooltipEntries(itemDef, instance),
                Description = "",
                FooterHint = footerHintOverride ?? "点击选中槽位可一键卸下 · 换装请打开共享仓库",
            };
        }

        if (isOccupiedByOther)
        {
            EquipmentEntryState anchorEntry = equipmentState?.GetEntry(anchorSlotId);
            StringName anchorItemId = anchorEntry?.item_id ?? new StringName("");
            ItemDefinition anchorItemDef = anchorItemId != (StringName)""
                ? GetTypedObject(_itemDefinitions, anchorItemId)
                : null;
            EquipmentInstanceState anchorInstance = anchorEntry?.GetEquipmentInstance();
            string anchorSlotLabel = EquipmentRules.GetSlotLabel(anchorSlotId);
            string anchorItemName = anchorItemId != (StringName)""
                ? _get_item_display_name(anchorItemId)
                : "双手装备";

            return new ItemTooltipData
            {
                Title = $"{slotLabel}槽位（联动占用）",
                TitleColorOverride = PartyUiStyleFactory.AccentAmber,
                Subtitle = slotPurpose,
                AccentColor = PartyUiStyleFactory.AccentAmber,
                IconTexture = PartyUiStyleFactory.TryLoadContentTexture(
                    this,
                    anchorItemDef?.IconAssetId
                ),
                Metrics = new[]
                {
                    new ItemTooltipMetricData("占用来源", anchorSlotLabel, PartyUiStyleFactory.AccentAmber),
                    new ItemTooltipMetricData("状态", "联动占用", PartyUiStyleFactory.AccentAmber),
                },
                MetaSummary = $"槽位用途：{slotPurpose}",
                CalloutText = $"当前由「{anchorSlotLabel}」装备的「{anchorItemName}」联动占用。",
                CalloutTone = ItemTooltipCalloutTone.Gold,
                Entries = BuildEquipmentTooltipEntries(anchorItemDef, anchorInstance),
                Description = $"卸下「{anchorSlotLabel}」后将自动腾出该槽位。",
                FooterHint = footerHintOverride ?? "点击选中可快速跳转主槽位或一键卸下",
            };
        }

        return new ItemTooltipData
        {
            Title = $"{slotLabel}槽位 · 空置",
            TitleColorOverride = PartyUiStyleFactory.TextGold,
            Subtitle = slotPurpose,
            AccentColor = PartyUiStyleFactory.BorderGold,
            IconTexture = null,
            Metrics = new[]
            {
                new ItemTooltipMetricData("当前状态", "空置", PartyUiStyleFactory.TextMuted),
                new ItemTooltipMetricData("槽位", slotLabel, PartyUiStyleFactory.TextGold),
            },
            MetaSummary = "",
            CalloutText = "",
            CalloutTone = ItemTooltipCalloutTone.Gold,
            Entries = Array.Empty<ItemTooltipEntryData>(),
            Description = $"该槽位用于装备：{slotPurpose}。",
            FooterHint = footerHintOverride ?? "点击上方或底部「打开仓库」前往共享仓库穿戴装备",
        };
    }

    private static void SetSubtreeMouseIgnore(Control root)
    {
        if (root == null)
            return;
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        foreach (Node child in root.GetChildren())
        {
            if (child is Control control)
                SetSubtreeMouseIgnore(control);
        }
    }

    private static string GetSlotPurposeDescription(StringName slotId) =>
        slotId.ToString() switch
        {
            "main_hand" => "主手武器槽（单手武器、双手武器、弓弩或法杖）",
            "off_hand" => "副手槽（盾牌、副手武器或法器；装备双手武器时联动占用）",
            "head" => "头部防具槽（头盔、兜帽或冠冕）",
            "body" => "身躯防具槽（胸甲、链甲、轻甲或法袍）",
            "hands" => "手部防具槽（护手、腕甲或手套）",
            "feet" => "脚部防具槽（战靴、长靴或轻履）",
            "cloak" => "披风槽（斗篷、披肩或法披）",
            "necklace" => "项链槽（吊坠、护符或项饰）",
            "ring_1" => "戒指槽位一（魔戒或指环）",
            "ring_2" => "戒指槽位二（魔戒或指环）",
            "special_trinket" => "特殊饰品槽（遗物、圣器或随身奇物）",
            "badge" => "徽章槽（职业、阵营或荣耀纹章）",
            _ => "人物装备槽位",
        };

    private void DeferEquipmentUiAction(Action action)
    {
        if (action == null)
            return;
        Callable
            .From(() =>
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
                    return;
                action();
            })
            .CallDeferred();
    }

    private static Color ResolveDurabilityColor(float ratio) =>
        ratio >= 0.5f
            ? PartyUiStyleFactory.AccentEmerald
            : ratio >= 0.25f
                ? PartyUiStyleFactory.AccentAmber
                : PartyUiStyleFactory.AccentCrimson;

    private static void AttachMiniDurabilityStrip(
        PanelContainer iconBox,
        EquipmentInstanceState instance
    )
    {
        int maxDurability = Math.Max(
            EquipmentDurabilityRules.GetMaxDurabilityForRarity(instance.rarity),
            1
        );
        float ratio = Mathf.Clamp((float)instance.current_durability / maxDurability, 0f, 1f);
        Color fillColor = ResolveDurabilityColor(ratio);

        var overlay = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        iconBox.AddChild(overlay);

        var track = new ColorRect
        {
            Color = new Color(0.02f, 0.025f, 0.035f, 0.88f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LayoutMode = 1,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = -3f,
            OffsetBottom = 0f,
        };
        overlay.AddChild(track);

        var fill = new ColorRect
        {
            Color = fillColor,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LayoutMode = 1,
            AnchorLeft = 0f,
            AnchorRight = ratio,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = -3f,
            OffsetBottom = 0f,
        };
        overlay.AddChild(fill);
    }

    private static PanelContainer CreateMiniSlotBadge(string text, Color accent)
    {
        var pill = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        Color pillBg = new(accent.R * 0.26f, accent.G * 0.26f, accent.B * 0.26f, 0.90f);
        Color pillBorder = new(accent.R, accent.G, accent.B, 0.76f);
        Color pillText = accent.Lerp(PartyUiStyleFactory.TextIvory, 0.45f);
        pill.AddThemeStyleboxOverride(
            "panel",
            PartyUiStyleFactory.CreatePillStyle(pillBg, pillBorder, padH: 5, padV: 0)
        );

        var label = new Label
        {
            Text = text ?? "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 10);
        label.AddThemeColorOverride("font_color", pillText);
        pill.AddChild(label);
        return pill;
    }

    private static string GetSlotEmblemGlyph(StringName slotId) =>
        slotId.ToString() switch
        {
            "main_hand" => "武",
            "off_hand" => "盾",
            "head" => "盔",
            "body" => "甲",
            "hands" => "手",
            "feet" => "靴",
            "cloak" => "披",
            "necklace" => "链",
            "ring_1" => "戒",
            "ring_2" => "戒",
            "special_trinket" => "饰",
            "badge" => "徽",
            _ => "槽",
        };

    private void AppendGearSetProgressVisualSection(PartyMemberState memberState)
    {
        PartyManagementMemberView memberView = GetMemberView(memberState.member_id);
        GearSetEvaluationSnapshot snapshot = memberView?.GearSets;
        if (snapshot == null || snapshot.ActiveSets.Count == 0)
            return;

        var visibleSets = new List<GearSetActivationSummary>();
        foreach (GearSetActivationSummary set in snapshot.ActiveSets)
        {
            if (set != null && set.EquippedPieceCount > 0)
                visibleSets.Add(set);
        }
        if (visibleSets.Count == 0)
            return;

        visibleSets.Sort(CompareGearSetSummariesForDisplay);
        IReadOnlyList<GearSetGrantedActionSummary> grantedActions =
            memberView.GearSetGrantedActions ?? Array.Empty<GearSetGrantedActionSummary>();

        _equipmentVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader(
                "套装进度",
                $"{visibleSets.Count} 套",
                PartyUiStyleFactory.BorderActive
            )
        );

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

            bool hasActive = activeThresholds.Count > 0;
            (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
                accentColor: hasActive ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.BorderGold,
                highlighted: hasActive,
                padH: 14,
                padV: 11
            );
            _equipmentVisualRoot.AddChild(card);

            HFlowContainer headerRow = CreateVisualFlowRow(8, 4);
            headerRow.AddChild(CreateVisualLabel(setName, 16, PartyUiStyleFactory.TextBrightGold, wrap: false));
            headerRow.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"{set.EquippedPieceCount} / {set.TotalPieceCount} 件",
                    PartyUiStyleFactory.BorderGold,
                    fontSize: 12
                )
            );
            headerRow.AddChild(
                PartyUiStyleFactory.CreatePill(
                    hasActive ? $"已激活 {activeThresholds.Count} 档" : "未激活",
                    hasActive ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentSlate,
                    fontSize: 12
                )
            );
            body.AddChild(headerRow);

            body.AddChild(
                PartyUiStyleFactory.CreateProgressBar(
                    set.EquippedPieceCount,
                    Math.Max(set.TotalPieceCount, 1),
                    hasActive ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.BorderGold,
                    height: 8
                )
            );

            // Active Threshold Sub-Cards
            foreach (GearSetThresholdStatus threshold in activeThresholds)
            {
                string thresholdName = string.IsNullOrEmpty(threshold.DisplayName)
                    ? threshold.ThresholdId.ToString()
                    : threshold.DisplayName;
                (PanelContainer tBox, VBoxContainer tBody) = CreateRecessBlock(padH: 10, padV: 7);
                tBox.AddThemeStyleboxOverride(
                    "panel",
                    PartyUiStyleFactory.CreateCardStyle(
                        bg: PartyUiStyleFactory.RecessBg,
                        leftAccentWidth: 3,
                        leftAccentColor: PartyUiStyleFactory.AccentEmerald,
                        padH: 10,
                        padV: 7
                    )
                );

                HFlowContainer tHeader = CreateVisualFlowRow(6, 4);
                tHeader.AddChild(PartyUiStyleFactory.CreatePill("已激活", PartyUiStyleFactory.AccentEmerald, fontSize: 11));
                tHeader.AddChild(
                    CreateVisualLabel(
                        $"{threshold.RequiredPieceCount}件 · {thresholdName}",
                        13,
                        PartyUiStyleFactory.TextIvory
                    )
                );
                if (threshold.MandatoryMemberDisplayNames.Count > 0)
                {
                    tHeader.AddChild(
                        PartyUiStyleFactory.CreatePill(
                            $"必需：{string.Join("、", threshold.MandatoryMemberDisplayNames)}",
                            PartyUiStyleFactory.BorderGold,
                            fontSize: 11
                        )
                    );
                }
                tBody.AddChild(tHeader);

                if (!string.IsNullOrEmpty(threshold.Description))
                    tBody.AddChild(CreateVisualLabel(threshold.Description, 12, PartyUiStyleFactory.TextMuted));
                body.AddChild(tBox);
            }

            // Granted Actions (strictly localized labels, never internal IDs)
            foreach (GearSetGrantedActionSummary action in grantedActions)
            {
                if (action == null || action.GearSetId != set.GearSetId)
                    continue;
                (PanelContainer actionBox, VBoxContainer actionBody) = CreateRecessBlock(padH: 10, padV: 6);
                HFlowContainer actionRow = CreateVisualFlowRow(6, 4);
                actionRow.AddChild(
                    CreateVisualLabel(
                        $"技能「{action.DisplayName}」",
                        13,
                        action.IsAvailable ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentCrimson,
                        wrap: false
                    )
                );
                if (action.RemainingUses >= 0)
                {
                    actionRow.AddChild(
                        PartyUiStyleFactory.CreatePill(
                            $"{_format_usage_period_label(action.UsagePeriodKind)}剩余 {action.RemainingUses}/{action.MaxUsesPerPeriod} 次",
                            action.IsAvailable ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentSlate,
                            fontSize: 11
                        )
                    );
                }
                if (!action.IsAvailable)
                {
                    string reasonLabel = GearSetGrantedActionProjection.FormatDisabledReasonLabel(
                        action.DisabledReason
                    );
                    if (!string.IsNullOrWhiteSpace(reasonLabel))
                    {
                        actionRow.AddChild(
                            PartyUiStyleFactory.CreatePill(reasonLabel, PartyUiStyleFactory.AccentCrimson, fontSize: 11)
                        );
                    }
                }
                actionBody.AddChild(actionRow);
                body.AddChild(actionBox);
            }

            // Next Inactive Threshold Preview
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
                string gapNote = FormatPlainInactiveThresholdGap(
                    missingPieces,
                    nextThreshold.MissingMandatoryMemberDisplayNames
                );

                (PanelContainer nextBox, VBoxContainer nextBody) = CreateRecessBlock(padH: 10, padV: 6);
                HFlowContainer nextRow = CreateVisualFlowRow(6, 4);
                nextRow.AddChild(PartyUiStyleFactory.CreatePill("未激活", PartyUiStyleFactory.AccentSlate, fontSize: 11));
                nextRow.AddChild(
                    CreateVisualLabel(
                        $"{nextThreshold.RequiredPieceCount}件 · {nextName}{gapNote}",
                        12,
                        PartyUiStyleFactory.TextSubtle
                    )
                );
                nextBody.AddChild(nextRow);

                int remainingTiers = inactiveThresholds.Count - 1;
                if (remainingTiers > 0)
                {
                    nextBody.AddChild(
                        CreateVisualLabel($"… 另有 {remainingTiers} 档高阶效果", 11, PartyUiStyleFactory.TextSubtle)
                    );
                }
                body.AddChild(nextBox);
            }
        }
    }

    private static string FormatPlainInactiveThresholdGap(
        int missingPieces,
        IReadOnlyList<string> missingMandatoryDisplayNames
    )
    {
        bool hasMissingMandatory =
            missingMandatoryDisplayNames != null && missingMandatoryDisplayNames.Count > 0;
        if (missingPieces > 0 && hasMissingMandatory)
        {
            return $"（还差 {missingPieces} 件，缺少必需件：{string.Join("、", missingMandatoryDisplayNames)}）";
        }
        if (missingPieces > 0)
            return $"（还差 {missingPieces} 件）";
        if (hasMissingMandatory)
            return $"（缺少必需件：{string.Join("、", missingMandatoryDisplayNames)}）";
        return "";
    }

    // =========================================================================
    // Tab 6: 特性
    // =========================================================================

    private void BuildTraitsVisualTab(
        PartyMemberState memberState,
        IReadOnlyList<BattleEffectiveTraitInstanceReadView> effectiveTraits
    )
    {
        if (_traitsVisualRoot == null || !GodotObject.IsInstanceValid(_traitsVisualRoot))
            return;

        PartyUiStyleFactory.ClearVisualContainer(_traitsVisualRoot);

        var presentTraits = effectiveTraits.Where(instance => instance.IsPresent).ToList();
        IReadOnlyList<ActiveProfessionFeature> professionFeatures =
            ProfessionRankFeatureRules.Resolve(memberState.progression, _profession_defs);
        int totalCount = presentTraits.Count + professionFeatures.Count;

        _traitsVisualRoot.AddChild(
            PartyUiStyleFactory.CreateSectionHeader(
                "生效特性",
                $"共 {totalCount} 项",
                totalCount > 0 ? PartyUiStyleFactory.BorderGold : PartyUiStyleFactory.AccentSlate
            )
        );

        if (totalCount == 0)
        {
            _traitsVisualRoot.AddChild(
                PartyUiStyleFactory.CreateEmptyStateCard(
                    "当前没有生效特性。",
                    "来自种族、出身、装备、套装、技能与职业阶位的特性都将汇聚于此。"
                )
            );
            return;
        }

        foreach (BattleEffectiveTraitInstanceReadView instance in presentTraits)
            _traitsVisualRoot.AddChild(CreateVisualTraitCard(memberState, instance));

        foreach (ActiveProfessionFeature feature in professionFeatures)
        {
            (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
                accentColor: PartyUiStyleFactory.AccentAmber,
                padH: 14,
                padV: 11
            );
            HFlowContainer header = CreateVisualFlowRow(6, 4);
            header.AddChild(CreateVisualLabel(feature.DisplayName, 15, PartyUiStyleFactory.TextBrightGold, wrap: false));
            header.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"职业 · {_get_profession_display_name(feature.SourceProfessionId)} · {feature.Rank} 阶",
                    PartyUiStyleFactory.AccentAmber,
                    fontSize: 11
                )
            );
            body.AddChild(header);

            string desc = ProfessionRankFeatureDisplayText.DescribeEffect(feature.Effect);
            if (!string.IsNullOrEmpty(desc))
                body.AddChild(CreateVisualLabel(desc, 13, PartyUiStyleFactory.TextIvory));

            _traitsVisualRoot.AddChild(card);
        }
    }

    private PanelContainer CreateVisualTraitCard(
        PartyMemberState memberState,
        BattleEffectiveTraitInstanceReadView instance
    )
    {
        TraitDefinition definition = _get_trait_def(instance.TraitId);
        string displayName = string.IsNullOrWhiteSpace(definition?.DisplayName)
            ? instance.TraitId.ToString()
            : definition.DisplayName;
        TraitSourceKind sourceKind = TraitContentRules.ToSourceKind(instance.SourceType);
        Color accent = sourceKind switch
        {
            TraitSourceKind.Identity => PartyUiStyleFactory.AccentEmerald,
            TraitSourceKind.EquipmentFixed
            or TraitSourceKind.EquipmentRoll
            or TraitSourceKind.GearSetThreshold => PartyUiStyleFactory.BorderGold,
            TraitSourceKind.Character => PartyUiStyleFactory.AccentAzure,
            _ => PartyUiStyleFactory.AccentSlate,
        };
        string sourceText = FormatVisualTraitSource(instance, memberState.equipment_state);

        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: accent,
            padH: 14,
            padV: 11
        );

        HFlowContainer headerRow = CreateVisualFlowRow(6, 4);
        headerRow.AddChild(CreateVisualLabel(displayName, 15, PartyUiStyleFactory.TextIvory, wrap: false));
        headerRow.AddChild(PartyUiStyleFactory.CreatePill(sourceText, accent, fontSize: 11));
        if (instance.Rank > 1)
        {
            headerRow.AddChild(
                PartyUiStyleFactory.CreatePill($"等级 {instance.Rank}", PartyUiStyleFactory.BorderGold, fontSize: 11)
            );
        }
        if (instance.Stacks > 1)
        {
            headerRow.AddChild(
                PartyUiStyleFactory.CreatePill($"层数 {instance.Stacks}", PartyUiStyleFactory.AccentAzure, fontSize: 11)
            );
        }
        body.AddChild(headerRow);

        if (!string.IsNullOrWhiteSpace(definition?.Description))
            body.AddChild(CreateVisualLabel(definition.Description.Trim(), 13, PartyUiStyleFactory.TextMuted));

        if (definition?.EquippedBodyArmorAcBonus > 0)
        {
            bool armorActive = CharacterTraitService.HasEffectiveBodyArmor(
                memberState.equipment_state,
                id => GetTypedObject(_itemDefinitions, id)
            );
            string armorText = armorActive
                ? $"当前已生效：护甲 AC +{definition.EquippedBodyArmorAcBonus}"
                : "当前未生效：需穿戴仍有效且提供护甲防御的身体防具";
            body.AddChild(
                PartyUiStyleFactory.CreatePill(
                    armorText,
                    armorActive ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentAmber,
                    fontSize: 11
                )
            );
        }

        string rolls = CharacterTraitDisplayText.FormatRollValues(instance.RollValues.CopyNormalized());
        if (!string.IsNullOrEmpty(rolls))
        {
            HFlowContainer rollFlow = CreateVisualFlowRow(6, 4);
            foreach (string part in rolls.Split('，', StringSplitOptions.RemoveEmptyEntries))
            {
                rollFlow.AddChild(
                    PartyUiStyleFactory.CreatePill(part.Trim(), PartyUiStyleFactory.BorderGold, fontSize: 11)
                );
            }
            body.AddChild(rollFlow);
        }

        return card;
    }

    private string FormatVisualTraitSource(
        BattleEffectiveTraitInstanceReadView instance,
        EquipmentState equipment
    )
    {
        TraitSourceKind kind = TraitContentRules.ToSourceKind(instance.SourceType);
        StringName sourceId = instance.SourceId;
        if (kind == TraitSourceKind.Identity)
        {
            if (_identity_catalog != null)
            {
                if (_identity_catalog.RaceDefs.TryGetValue(sourceId, out RaceDefinition race))
                    return $"种族 · {race.DisplayName}";
                if (_identity_catalog.SubraceDefs.TryGetValue(sourceId, out SubraceDefinition subrace))
                    return $"亚种 · {subrace.DisplayName}";
                if (_identity_catalog.OriginDefs.TryGetValue(sourceId, out OriginDefinition origin))
                    return $"出身 · {origin.DisplayName}";
                if (_identity_catalog.BloodlineDefs.TryGetValue(sourceId, out BloodlineDefinition bloodline))
                    return $"血脉 · {bloodline.DisplayName}";
                if (_identity_catalog.BloodlineStageDefs.TryGetValue(sourceId, out BloodlineStageDefinition bloodlineStage))
                    return $"血脉阶段 · {bloodlineStage.DisplayName}";
                if (_identity_catalog.AscensionDefs.TryGetValue(sourceId, out AscensionDefinition ascension))
                    return $"升华 · {ascension.DisplayName}";
                if (_identity_catalog.AscensionStageDefs.TryGetValue(sourceId, out AscensionStageDefinition ascensionStage))
                    return $"升华阶段 · {ascensionStage.DisplayName}";
            }
            return "种族 / 出身 / 血脉 / 升华";
        }
        if (kind == TraitSourceKind.Character)
        {
            SkillDefinition skill = GetTypedObject(_skill_definitions, sourceId);
            return skill != null ? $"技能 · {skill.DisplayName}" : "角色获得";
        }
        string label = kind switch
        {
            TraitSourceKind.EquipmentFixed => "装备",
            TraitSourceKind.EquipmentRoll => "装备词条",
            TraitSourceKind.GearSetThreshold => "套装",
            _ => "其他来源",
        };
        if (equipment != null)
        {
            foreach (StringName slot in equipment.GetEntrySlotIdsTyped())
            {
                EquipmentEntryState entry = equipment.GetEntry(slot);
                if (entry == null || entry.instance_id != sourceId)
                    continue;
                ItemDefinition item = GetTypedObject(_itemDefinitions, entry.item_id);
                if (item != null)
                    return $"{label} · {item.DisplayName}（{EquipmentRules.GetSlotLabel(slot)}）";
            }
        }
        return label;
    }

    // =========================================================================
    // Tab 7: 成就 (1-Column Spacious Achievement Plaques — Unlocked Only)
    // =========================================================================

    private void BuildAchievementsVisualTab(UnitProgress progression)
    {
        if (_achievementsVisualRoot == null || !GodotObject.IsInstanceValid(_achievementsVisualRoot))
            return;

        PartyUiStyleFactory.ClearVisualContainer(_achievementsVisualRoot);

        if (progression == null || _achievement_defs.Count == 0)
        {
            _achievementsVisualRoot.AddChild(PartyUiStyleFactory.CreateEmptyStateCard("暂无成就数据。"));
            return;
        }

        var unlocked = _achievement_defs.Values
            .Select(definition => (
                Definition: definition,
                Progress: progression.GetAchievementProgressState(definition.AchievementId)
            ))
            .Where(entry => entry.Progress?.is_unlocked == true)
            .OrderByDescending(entry => entry.Progress.unlocked_at_unix_time)
            .ThenBy(entry => entry.Definition.AchievementId.ToString(), StringComparer.Ordinal)
            .ToList();

        if (unlocked.Count == 0)
        {
            _achievementsVisualRoot.AddChild(
                PartyUiStyleFactory.CreateEmptyStateCard(
                    "尚未获得成就。",
                    "探索世界、完成挑战与成长突破后，荣耀徽章将铭刻于此。"
                )
            );
            return;
        }

        // Gold-crested header banner
        var banner = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 56),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        banner.AddThemeStyleboxOverride("panel", PartyUiStyleFactory.CreateHeroBannerStyle());
        HBoxContainer bannerRow = CreateVisualHBox(12);
        bannerRow.Alignment = BoxContainer.AlignmentMode.Begin;
        banner.AddChild(bannerRow);

        bannerRow.AddChild(
            PartyUiStyleFactory.CreateIconBox(this, null, "勋", PartyUiStyleFactory.BorderActive, 36)
        );
        VBoxContainer bannerText = CreateVisualVBox(2);
        bannerText.AddChild(CreateVisualLabel("荣耀成就录", 16, PartyUiStyleFactory.TextBrightGold, wrap: false));
        bannerText.AddChild(
            CreateVisualLabel("以下为该成员已经取得的全部成就与永久奖励记录。", 12, PartyUiStyleFactory.TextMuted, wrap: false)
        );
        bannerRow.AddChild(bannerText);
        bannerRow.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"已获得 {unlocked.Count} 项成就",
                PartyUiStyleFactory.BorderActive,
                fontSize: 13
            )
        );
        _achievementsVisualRoot.AddChild(banner);

        // 1-column spacious Achievement Plaques (~120px each -> smooth 4K scroll with 5 plaques)
        foreach (var entry in unlocked)
        {
            AchievementDefinition def = entry.Definition;
            AchievementProgressState progress = entry.Progress;

            var plaque = new PanelContainer
            {
                CustomMinimumSize = new Vector2(0, 120),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            plaque.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateCardStyle(
                    bg: PartyUiStyleFactory.CardHighlightBg,
                    leftAccentWidth: 3,
                    leftAccentColor: PartyUiStyleFactory.BorderGold,
                    padH: 16,
                    padV: 14
                )
            );

            HBoxContainer plaqueRow = CreateVisualHBox(14);
            plaque.AddChild(plaqueRow);

            // Left: Gold Crest Emblem
            plaqueRow.AddChild(
                PartyUiStyleFactory.CreateIconBox(this, null, "★", PartyUiStyleFactory.BorderActive, 52)
            );

            // Right: Plaque Details
            VBoxContainer contentCol = CreateVisualVBox(7);
            plaqueRow.AddChild(contentCol);

            HBoxContainer titleRow = CreateVisualHBox(10);
            Label titleLabel = CreateVisualLabel(
                def.DisplayName,
                16,
                PartyUiStyleFactory.TextBrightGold
            );
            titleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            titleRow.AddChild(titleLabel);

            if (progress.unlocked_at_unix_time > 0)
            {
                DateTimeOffset time = DateTimeOffset
                    .FromUnixTimeSeconds(progress.unlocked_at_unix_time)
                    .ToLocalTime();
                titleRow.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"取得 · {time:yyyy-MM-dd HH:mm}",
                        PartyUiStyleFactory.BorderGold,
                        fontSize: 11
                    )
                );
            }
            contentCol.AddChild(titleRow);

            if (!string.IsNullOrWhiteSpace(def.Description))
                contentCol.AddChild(CreateVisualLabel(def.Description, 13, PartyUiStyleFactory.TextIvory));

            HFlowContainer rewardsRow = CreateVisualFlowRow(6, 5);
            if (def.Rewards != null && def.Rewards.Count > 0)
            {
                foreach (AchievementRewardDefinition reward in def.Rewards)
                {
                    rewardsRow.AddChild(
                        PartyUiStyleFactory.CreatePill(
                            $"奖励 · {_format_achievement_reward(reward)}",
                            PartyUiStyleFactory.AccentEmerald,
                            fontSize: 12
                        )
                    );
                }
            }
            else
            {
                rewardsRow.AddChild(
                    PartyUiStyleFactory.CreatePill("已铭刻荣耀", PartyUiStyleFactory.BorderGold, fontSize: 11)
                );
            }
            contentCol.AddChild(rewardsRow);

            _achievementsVisualRoot.AddChild(plaque);
        }
    }
}
