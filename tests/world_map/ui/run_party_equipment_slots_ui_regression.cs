using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_party_equipment_slots_ui_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene PartyManagementWindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/party_management_window.tscn"
    );

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            await CheckEquipmentSlotsHoverEntriesAndActions();
            await CheckHeadlessUnequipRoundTrip();

            if (
                DisplayServer.GetName() != "headless"
                && OS.GetEnvironment("MAGIC_PARTY_EQUIP_CAPTURE_DIR").Length > 0
            )
            {
                await CaptureWorldEquipmentWindow();
            }
        }
        catch (Exception error)
        {
            _test.Fail($"Unhandled exception: {error}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Party equipment slots UI regression"));
        }
    }

    private async Task CheckEquipmentSlotsHoverEntriesAndActions()
    {
        PartyManagementWindow window = null;
        var manager = new CharacterManagementModule();
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            Dictionary<StringName, TraitDefinition> traits = BuildTraitsWithRollFixtures(content);
            PartyState party = BuildBaseParty();
            PartyMemberState hero = party.GetMemberState("hero");

            // Equip dragon_scale helmet on head (2 real fixed traits) + painted flame_mage pieces + two-handed weapon
            string dragonScaleHeadId = content.GearSets["dragon_scale_set"].MemberItemIds[0].ToString();
            EquipPiece(
                hero,
                content,
                dragonScaleHeadId,
                "head",
                "eq_ds_head",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                20
            );
            EquipmentInstanceState equippedBody = EquipPiece(
                hero,
                content,
                "armor_flame_mage_body",
                "body",
                "eq_fm_body",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                22
            );
            equippedBody?.trait_instances.Add(
                TraitInstanceState.Create(
                    "roll_eq_body_1",
                    "fixture_flame_roll",
                    TraitSourceKind.EquipmentRoll,
                    equippedBody.instance_id,
                    rank: 2,
                    stacks: 3,
                    rollValues: new[] { TraitRollValueState.CreateInt("strength", 4) }
                )
            );
            equippedBody?.trait_instances.Add(
                TraitInstanceState.Create(
                    "roll_eq_body_2",
                    "fixture_frost_roll",
                    TraitSourceKind.EquipmentRoll,
                    equippedBody.instance_id,
                    rank: 1,
                    stacks: 2,
                    rollValues: new[] { TraitRollValueState.CreateInt("constitution", 3) }
                )
            );
            EquipPiece(hero, content, "armor_flame_mage_hands", "hands", "eq_fm_hands", EquipmentInstanceState.RarityTier.RARE, 11);
            EquipPiece(hero, content, "acc_flame_mage_cloak_4", "cloak", "eq_fm_cloak", EquipmentInstanceState.RarityTier.RARE, 12);
            EquipPiece(hero, content, "acc_flame_mage_necklace_4", "necklace", "eq_fm_neck", EquipmentInstanceState.RarityTier.EPIC, 15);
            EquipPiece(hero, content, "acc_flame_mage_ring_1_4", "ring_1", "eq_fm_ring1", EquipmentInstanceState.RarityTier.UNCOMMON, 9);
            EquipPiece(hero, content, "acc_flame_mage_badge_4", "badge", "eq_fm_badge", EquipmentInstanceState.RarityTier.RARE, 13);
            EquipPiece(hero, content, "ash_longbow", "main_hand", "eq_twohand_bow", EquipmentInstanceState.RarityTier.UNCOMMON, 10);

            // Seed warehouse gear to prove Equipment tab stays decoupled from warehouse drawer and +N badges
            party.warehouse_state.AddEquipmentInstance(
                CreateEquipmentInstance("armor_silvermoon_ranger_head", "wh_head_1", EquipmentInstanceState.RarityTier.EPIC, 16)
            );
            party.warehouse_state.AddEquipmentInstance(
                CreateEquipmentInstance("armor_silvermoon_ranger_feet", "wh_feet_1", EquipmentInstanceState.RarityTier.RARE, 12)
            );

            manager.setup(
                party,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                traits,
                null,
                content.IdentityCatalog,
                content.GearSets
            );

            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            window = PartyManagementWindowScene.Instantiate<PartyManagementWindow>();
            Root.AddChild(window);
            ConfigureWindowDefinitions(window, content, traits);
            window.ShowParty(PartyManagementViewBuilder.Capture(party, manager), "hero");
            await Frames();

            var tabs = window.GetNode<TabContainer>("%DetailsTabs");
            tabs.CurrentTab = 5;
            await Frames();

            Control equipTab = tabs.GetTabControl(5);
            IReadOnlyList<StringName> allSlotIds = EquipmentRules.GetAllSlotIdsTyped();
            _test.Eq(allSlotIds.Count, 12, "正式装备系统应包含 12 个槽位。");

            // 1. No static details box and no warehouse replacement drawer
            _test.True(
                FindControlByName(equipTab, "SelectedSlotInspector") == null,
                "装备页不得存在静态装备详情框 SelectedSlotInspector。"
            );
            _test.True(
                FindControlByName(equipTab, "WarehouseReplacementDrawer") == null,
                "装备页不得存在仓库替换抽屉 WarehouseReplacementDrawer。"
            );
            Control boardSummary = FindControlByName(equipTab, "EquipmentBoardSummary");
            _test.True(
                boardSummary != null,
                "装备页应保留右侧紧凑摘要与操作区 EquipmentBoardSummary。"
            );

            // 2. All 12 EquipSlotTile_<slotId> exist, visible, <= 64x64, and have NO +N warehouse count badges
            foreach (StringName slotId in allSlotIds)
            {
                Control tile = FindControlByName(equipTab, $"EquipSlotTile_{slotId}");
                _test.True(tile != null, $"装备页应存在槽位瓦片 EquipSlotTile_{slotId}。");
                if (tile != null)
                {
                    _test.True(tile.IsVisibleInTree(), $"槽位瓦片 EquipSlotTile_{slotId} 应可见。");
                    _test.True(
                        tile.Size.X <= 64f && tile.Size.Y <= 64f,
                        $"槽位瓦片 EquipSlotTile_{slotId} 应保持紧凑正方形（实际 {tile.Size}）。"
                    );
                    Button hitButton = FindButtonByName(tile, $"EquipSlotButton_{slotId}");
                    _test.True(
                        hitButton != null,
                        $"槽位瓦片 EquipSlotTile_{slotId} 应包含点击按钮 EquipSlotButton_{slotId}。"
                    );
                    _test.False(
                        HasWarehouseCountBadge(tile),
                        $"槽位瓦片 EquipSlotTile_{slotId} 不得显示 +1/+2 仓库数量角标。"
                    );
                }
            }

            // 3. Painted-icon slots render real non-null TextureRect icons
            bool hasAppCoordinator = Root.GetNodeOrNull("ApplicationLifetimeCoordinator") != null;
            _test.True(hasAppCoordinator, "无头测试环境应加载 ApplicationLifetimeCoordinator 以解析正式物品图标。");
            foreach (
                string paintedSlot in new[] { "body", "hands", "cloak", "necklace", "ring_1", "badge" }
            )
            {
                Control tile = FindControlByName(equipTab, $"EquipSlotTile_{paintedSlot}");
                TextureRect iconRect = FindFirstDescendant<TextureRect>(tile);
                _test.True(
                    iconRect != null && iconRect.Texture != null,
                    $"已穿戴彩绘装备槽位 {paintedSlot} 应渲染非空 TextureRect 贴图。"
                );
            }

            // 4. Multi-Fixed-Trait Verification (head -> Dragon Scale Helmet)
            _test.True(window.TriggerEquipmentSlotHoverForTest("head"), "悬停头部槽位应显示龙鳞头盔悬浮弹窗。");
            await Frames(1);
            ItemTooltipPanel tooltip = window.equipment_hover_tooltip;
            _test.True(
                tooltip != null
                    && tooltip.Visible
                    && tooltip.EntriesSection != null
                    && tooltip.EntriesSection.Visible
                    && !tooltip.DescriptionLabel.Visible,
                "悬停龙鳞头盔时应显示结构化词条区 EntriesSection 并隐藏旧纯文本 DescriptionLabel。"
            );
            VerifyEntryCardStructure(tooltip, "龙鳞头盔");
            List<ItemTooltipEntryData> headFixedTraits = tooltip
                .DisplayedData.Entries.Where(entry => entry.CategoryTag == "固有特性")
                .ToList();
            _test.True(
                headFixedTraits.Count >= 2,
                $"龙鳞头盔应渲染至少 2 条独立的“固有特性”词条（实际 {headFixedTraits.Count}）。"
            );
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "固有特性", "龙鳞头盔火焰抗性")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "固有特性", "屠龙专注"),
                "龙鳞头盔应在 EntriesSection 中分别渲染独立的“龙鳞头盔火焰抗性”与“屠龙专注”词条卡片。"
            );
            _test.True(
                CountRenderedEntryCards(tooltip.EntriesSection, "固有特性") >= 2,
                "EntriesSection 中渲染的“固有特性”卡片数量应至少为 2。"
            );
            _test.True(
                new Rect2(Vector2.Zero, window.Size).Encloses(tooltip.GetGlobalRect()),
                "悬停龙鳞头盔弹窗应完整位于视口内。"
            );

            // 5. Multi-Stat + Fixed Trait + Multi-Random-Affix + Multi-Effect Verification (body -> 烈焰法袍)
            _test.True(window.TriggerEquipmentSlotHoverForTest("body"), "悬停身躯槽位应显示烈焰法袍悬浮弹窗。");
            await Frames(1);
            string bodyTooltipFooter = tooltip.FooterHintLabel?.Text ?? "";
            _test.True(
                tooltip.Visible
                    && tooltip.TitleLabel.Text.Contains("烈焰法袍", StringComparison.Ordinal)
                    && tooltip.SubtitleLabel.Text.Contains("身躯", StringComparison.Ordinal)
                    && tooltip.MetaSummaryLabel.Text.Contains("身躯防具槽", StringComparison.Ordinal)
                    && tooltip.EntriesSection.Visible
                    && !tooltip.DescriptionLabel.Visible,
                "悬停烈焰法袍弹窗应展示名称、槽位、MetaSummary 槽位用途、独立词条区并隐藏空 DescriptionLabel。"
            );
            VerifyEntryCardStructure(tooltip, "烈焰法袍");
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "防具", "护甲敏捷上限：6"),
                "烈焰法袍应包含独立的“防具”词条卡片（护甲敏捷上限：6）。"
            );
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "属性", "护甲 AC +2")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "属性", "法力上限 +20")
                    && CountRenderedEntryCards(tooltip.EntriesSection, "属性") >= 2,
                "烈焰法袍应将“护甲 AC +2”与“法力上限 +20”拆分为两条独立的“属性”词条卡片。"
            );
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "固有特性", "薪火法袍"),
                "烈焰法袍应包含独立的“固有特性”词条卡片（薪火法袍）。"
            );
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "随机词条", "fixture_flame_roll", "力量：4")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "随机词条", "fixture_frost_roll", "体质：3")
                    && CountRenderedEntryCards(tooltip.EntriesSection, "随机词条") >= 2,
                "烈焰法袍应将两条随机词条（fixture_flame_roll/力量：4 与 fixture_frost_roll/体质：3）渲染为独立卡片。"
            );
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "装备效果", "火焰伤害减半")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "装备效果", "每日一次致死时恢复20%最大生命")
                    && CountRenderedEntryCards(tooltip.EntriesSection, "装备效果") >= 2,
                "烈焰法袍应将分号分隔的两条装备效果拆分为独立的“装备效果”词条卡片。"
            );
            _test.False(
                bodyTooltipFooter.Contains("下方查看完整词条", StringComparison.Ordinal)
                    || bodyTooltipFooter.Contains("详情区", StringComparison.Ordinal),
                "悬停弹窗页脚不得再引用已移除的静态装备详情框。"
            );
            _test.True(
                new Rect2(Vector2.Zero, window.Size).Encloses(tooltip.GetGlobalRect()),
                "悬停烈焰法袍弹窗应完整位于视口内。"
            );

            // 6. Weapon (main_hand), linked (off_hand), and empty (feet) hover + anchor selection
            _test.True(window.TriggerEquipmentSlotHoverForTest("main_hand"), "悬停主手武器槽位应显示悬浮弹窗。");
            await Frames(1);
            VerifyEntryCardStructure(tooltip, "主手武器");
            _test.True(
                tooltip.Visible
                    && tooltip.EntriesSection.Visible
                    && HasRenderedEntryCard(tooltip.EntriesSection, "武器伤害", ""),
                "悬停主手武器槽位弹窗应在 EntriesSection 中展示“武器伤害”词条卡片。"
            );
            _test.True(
                new Rect2(Vector2.Zero, window.Size).Encloses(tooltip.GetGlobalRect()),
                "悬停主手武器弹窗应完整位于视口内。"
            );

            Control offHandTile = FindControlByName(equipTab, "EquipSlotTile_off_hand");
            _test.True(
                ContainsLabelText(offHandTile, "联"),
                "双手武器应在紧凑副手槽位显示联动角标。"
            );
            _test.True(window.TriggerEquipmentSlotHoverForTest("off_hand"), "悬停联动占用副手槽位应显示悬浮弹窗。");
            await Frames(1);
            string offHandCallout = tooltip.CalloutLabel?.Text ?? "";
            VerifyEntryCardStructure(tooltip, "联动副手");
            _test.True(
                tooltip.TitleLabel.Text.Contains("副手", StringComparison.Ordinal)
                    && offHandCallout.Contains("主手", StringComparison.Ordinal)
                    && offHandCallout.Contains("联动占用", StringComparison.Ordinal)
                    && tooltip.EntriesSection.Visible
                    && HasRenderedEntryCard(tooltip.EntriesSection, "武器伤害", ""),
                "悬停联动占用副手槽位弹窗应展示主手联动占用提示与锚点武器的“武器伤害”词条。"
            );

            _test.True(window.SelectEquipmentSlot("off_hand"), "应能选中联动占用的 off_hand 槽位。");
            await Frames(2);
            boardSummary = FindControlByName(equipTab, "EquipmentBoardSummary");
            Button inspectMainHandBtn = FindButtonByName(boardSummary, "InspectAnchorSlotButton_main_hand");
            Button unequipMainHandBtn = FindButtonByName(boardSummary, "UnequipSlotButton_main_hand");
            _test.True(
                inspectMainHandBtn != null && unequipMainHandBtn != null,
                "选中联动占用槽位时，EquipmentBoardSummary 应提供查看锚点槽位与卸下锚点按钮。"
            );
            inspectMainHandBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            _test.Eq(
                window.GetSelectedEquipmentSlotId(),
                new StringName("main_hand"),
                "点击 InspectAnchorSlotButton_main_hand 应切换选中至 main_hand。"
            );

            _test.True(window.TriggerEquipmentSlotHoverForTest("feet"), "悬停空置脚部槽位应显示悬浮弹窗。");
            await Frames(1);
            _test.True(
                tooltip.Visible
                    && !tooltip.EntriesSection.Visible
                    && tooltip.DescriptionLabel.Visible
                    && tooltip.DescriptionLabel.Text.Contains("脚部防具槽", StringComparison.Ordinal),
                "悬停空置脚部槽位应隐藏 EntriesSection 并在 DescriptionLabel 中展示脚部防具槽用途。"
            );
            window.ClearEquipmentSlotHover();
            _test.False(tooltip.Visible, "清除悬停后弹窗应隐藏。");

            // 7. Production long weapons keep every structured entry inside one scrollable body.
            EquipPiece(
                hero,
                content,
                "weapon_unique_rapier_memoryeater_vine",
                "main_hand",
                "eq_memoryeater_tooltip",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                24
            );
            window.SetPartyView(PartyManagementViewBuilder.Capture(party, manager));
            tabs.CurrentTab = 5;
            await Frames(2);
            _test.True(
                window.TriggerEquipmentSlotHoverForTest("main_hand"),
                "悬停正式噬忆血蔓应显示共享装备悬浮卡片。"
            );
            await Frames(2);
            VerifyEntryCardStructure(tooltip, "噬忆血蔓");
            _test.True(
                tooltip.TitleLabel.Text.Contains("噬忆血蔓", StringComparison.Ordinal)
                    && string.IsNullOrEmpty(tooltip.DisplayedData.Description)
                    && tooltip.DisplayedData.Entries.Count(
                        entry => entry.CategoryTag == "固有特性"
                    ) == 6,
                "噬忆血蔓应从正式内容投影 6 条固有特性；即使独立 Description 为空，也不得漏算长词条正文。"
            );
            _test.True(
                tooltip.IsBodyScrollable
                    && tooltip.FooterHintLabel.Text.Contains(
                        ItemTooltipPanel.ScrollFooterHint,
                        StringComparison.Ordinal
                    ),
                "噬忆血蔓长词条应启用共享正文滚动并提示滚轮查看完整内容。"
            );
            _test.True(
                tooltip.GetGlobalRect().Encloses(tooltip.BodyScroll.GetGlobalRect()),
                "噬忆血蔓 BodyScroll 可视区域应完整位于悬浮卡片边框内。"
            );
            await ScrollTooltipToBottomAndAssertFinalEntry(tooltip, "噬忆血蔓");

            EquipPiece(
                hero,
                content,
                "weapon_unique_battleaxe_dragon_scale",
                "main_hand",
                "eq_dragon_scale_axe_tooltip",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                24
            );
            window.SetPartyView(PartyManagementViewBuilder.Capture(party, manager));
            tabs.CurrentTab = 5;
            await Frames(2);
            _test.True(
                window.TriggerEquipmentSlotHoverForTest("main_hand"),
                "悬停正式龙鳞之斧应显示共享装备悬浮卡片。"
            );
            await Frames(2);
            _test.True(
                tooltip.TitleLabel.Text.Contains("龙鳞之斧", StringComparison.Ordinal)
                    && string.IsNullOrEmpty(tooltip.DisplayedData.Description)
                    && tooltip.DisplayedData.Entries.Count(
                        entry => entry.CategoryTag == "固有特性"
                    ) == 5,
                "龙鳞之斧应从正式内容投影 5 条固有特性，不能因独立 Description 为空而丢失长词条。"
            );
            _test.Eq(
                tooltip.BodyScroll.ScrollVertical,
                0,
                "切换到新的长装备时共享正文滚动位置应重置到顶部。"
            );
            window.ClearEquipmentSlotHover();

            // 8. Actions & Signals: UnequipSlotButton_body & EquipmentOpenWarehouseButton
            _test.True(window.SelectEquipmentSlot("body"), "应能选中 body 槽位。");
            await Frames(2);

            int unequipSignalCount = 0;
            StringName unequipMember = "";
            StringName unequipSlot = "";
            window.unequip_requested += (memberId, slotId) =>
            {
                unequipSignalCount++;
                unequipMember = memberId;
                unequipSlot = slotId;
            };
            boardSummary = FindControlByName(equipTab, "EquipmentBoardSummary");
            Button unequipBodyBtn = FindButtonByName(boardSummary, "UnequipSlotButton_body");
            _test.True(
                unequipBodyBtn != null,
                "已穿戴 body 槽位在 EquipmentBoardSummary 中应提供 UnequipSlotButton_body。"
            );
            unequipBodyBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(1);
            _test.Eq(unequipSignalCount, 1, "点击 UnequipSlotButton_body 应发射一次 unequip_requested 信号。");
            _test.Eq(unequipMember, new StringName("hero"), "unequip_requested 应携带正确 member_id。");
            _test.Eq(unequipSlot, new StringName("body"), "unequip_requested 应携带正确 slot_id。");

            int warehouseSignalCount = 0;
            window.warehouse_requested += () => warehouseSignalCount++;
            Button openWarehouseBtn = FindButtonByName(boardSummary, "EquipmentOpenWarehouseButton");
            _test.True(
                openWarehouseBtn != null,
                "EquipmentBoardSummary 中应提供 EquipmentOpenWarehouseButton。"
            );
            openWarehouseBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(1);
            _test.Eq(
                warehouseSignalCount,
                1,
                "点击 EquipmentOpenWarehouseButton 应发射一次 warehouse_requested 信号。"
            );

            // 9. Overview Tab Hover (Tab 0) shows the exact same structured entry cards
            tabs.CurrentTab = 0;
            await Frames(2);
            _test.True(
                window.TriggerOverviewEquipmentHoverForTest("body"),
                "概览页悬停已穿戴 body 装备筹码应显示结构化悬浮弹窗。"
            );
            await Frames(1);
            VerifyEntryCardStructure(tooltip, "概览页烈焰法袍");
            _test.True(
                tooltip.Visible
                    && tooltip.TitleLabel.Text.Contains("烈焰法袍", StringComparison.Ordinal)
                    && tooltip.EntriesSection.Visible
                    && HasRenderedEntryCard(tooltip.EntriesSection, "属性", "护甲 AC +2")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "固有特性", "薪火法袍")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "随机词条", "fixture_flame_roll", "力量：4")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "装备效果", "火焰伤害减半"),
                "概览页悬停弹窗应展示与装备页一致的独立词条卡片（属性、固有特性、随机词条、装备效果）。"
            );
            _test.True(
                new Rect2(Vector2.Zero, window.Size).Encloses(tooltip.GetGlobalRect()),
                "概览页装备悬停弹窗应完整位于视口内。"
            );
            window.ClearEquipmentSlotHover();
            _test.False(tooltip.Visible, "清除概览页悬停后弹窗应隐藏。");
        }
        finally
        {
            await DisposeNode(window);
            manager.Dispose();
        }
    }

    private async Task CheckHeadlessUnequipRoundTrip()
    {
        PartyManagementWindow window = null;
        var manager = new CharacterManagementModule();
        var warehouseService = new PartyWarehouseService();
        var equipmentService = new PartyEquipmentService();
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            PartyState party = BuildBaseParty();
            PartyMemberState hero = party.GetMemberState("hero");

            EquipPiece(
                hero,
                content,
                "armor_flame_mage_body",
                "body",
                "eq_rt_flame_body",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                21
            );

            warehouseService.Setup(party, content.Items);
            equipmentService.Setup(party, content.Items, warehouseService);
            manager.setup(
                party,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                null,
                content.IdentityCatalog,
                content.GearSets
            );

            window = PartyManagementWindowScene.Instantiate<PartyManagementWindow>();
            Root.AddChild(window);
            ConfigureWindowDefinitions(window, content);
            PartyEquipmentService.EquipmentActionResult lastResult = null;
            window.unequip_requested += (memberId, slotId) =>
            {
                lastResult = equipmentService.UnequipItemTyped(memberId, slotId);
                window.SetPartyView(PartyManagementViewBuilder.Capture(party, manager));
            };

            window.ShowParty(PartyManagementViewBuilder.Capture(party, manager), "hero");
            var tabs = window.GetNode<TabContainer>("%DetailsTabs");
            tabs.CurrentTab = 5;
            await Frames();
            Control equipTab = tabs.GetTabControl(5);

            _test.True(window.SelectEquipmentSlot("body"), "应能选中已穿戴的 body 槽位。");
            await Frames(2);

            Control bodyTileBefore = FindControlByName(equipTab, "EquipSlotTile_body");
            TextureRect bodyIconBefore = FindFirstDescendant<TextureRect>(bodyTileBefore);
            _test.True(
                bodyIconBefore != null && bodyIconBefore.Texture != null,
                "卸下前 body 槽位瓦片应渲染非空装备图标贴图。"
            );

            Control boardSummary = FindControlByName(equipTab, "EquipmentBoardSummary");
            Button unequipBodyBtn = FindButtonByName(boardSummary, "UnequipSlotButton_body");
            _test.True(unequipBodyBtn != null, "EquipmentBoardSummary 应提供 UnequipSlotButton_body。");
            unequipBodyBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);

            _test.True(
                lastResult != null && lastResult.Success,
                $"卸下 body 装备应执行成功（error={lastResult?.ErrorCode ?? "null"}）。"
            );
            _test.Eq(
                hero.equipment_state.GetEquippedItemId("body"),
                new StringName(""),
                "卸下后 hero.equipment_state.body 应为空。"
            );
            _test.True(
                warehouseService.HasEquipmentInstance("eq_rt_flame_body", "armor_flame_mage_body"),
                "卸下的烈焰法袍实例 eq_rt_flame_body 应归还至 party.warehouse_state。"
            );
            _test.True(
                FindControlByName(equipTab, "SelectedSlotInspector") == null
                    && FindControlByName(equipTab, "WarehouseReplacementDrawer") == null,
                "卸下刷新后装备页仍不得渲染 SelectedSlotInspector 或 WarehouseReplacementDrawer。"
            );

            Control bodyTileAfter = FindControlByName(equipTab, "EquipSlotTile_body");
            TextureRect bodyIconAfter = FindFirstDescendant<TextureRect>(bodyTileAfter);
            _test.True(
                bodyIconAfter == null || bodyIconAfter.Texture == null,
                "卸下后 body 槽位瓦片应刷新为空槽位徽记，不再显示已卸下装备贴图。"
            );

            _test.True(
                window.TriggerEquipmentSlotHoverForTest("body"),
                "卸下后悬停 body 槽位应显示空槽位悬浮弹窗。"
            );
            await Frames(1);
            ItemTooltipPanel tooltip = window.equipment_hover_tooltip;
            _test.True(
                tooltip != null
                    && tooltip.Visible
                    && !tooltip.EntriesSection.Visible
                    && tooltip.DescriptionLabel.Visible
                    && tooltip.DescriptionLabel.Text.Contains("身躯防具槽", StringComparison.Ordinal),
                "卸下后悬停 body 槽位弹窗应更新为空槽位状态并提示身躯防具槽用途。"
            );
            window.ClearEquipmentSlotHover();
        }
        finally
        {
            await DisposeNode(window);
            equipmentService.Dispose();
            warehouseService.Dispose();
            manager.Dispose();
        }
    }

    private async Task CaptureWorldEquipmentWindow()
    {
        string isolationRoot = OS.GetEnvironment("MAGIC_E2E_USER_DATA_ROOT");
        if (
            OS.GetEnvironment("MAGIC_E2E_ISOLATED_USER_DATA") != "1"
            || string.IsNullOrEmpty(isolationRoot)
            || !System.IO.Path.GetFullPath(OS.GetUserDataDir())
                .StartsWith(
                    System.IO.Path.GetFullPath(isolationRoot)
                        + System.IO.Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase
                )
        )
        {
            throw new InvalidOperationException(
                "Native equipment capture requires isolated test user data."
            );
        }

        WorldMapSystem world = null;
        var wait = new E2eWait(this);
        var input = new E2eInputDriver(this, wait);
        try
        {
            var session = Root.GetNode<GameSession>("GameSession");
            _test.Eq(session.CreateNewSave("test"), (int)Error.Ok, "创建隔离世界场景存档。");
            world = GD.Load<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(world);
            await wait.UntilAsync(
                () => world._runtime != null && world.party_button.Size.X > 0,
                180,
                "世界地图就绪"
            );

            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            PartyState party = world._runtime.GetPartyState();
            PartyMemberState hero = party.GetMemberState(party.leader_member_id);
            _test.True(hero != null, "隔离世界场景应存在主角成员。");
            if (hero == null)
                return;

            // Pure production content: real dragon_scale helmet on head (2 real distinct fixed traits),
            // 6 painted flame_mage pieces, and the six-trait memoryeater rapier on main_hand;
            // off_hand, feet, ring_2, and special_trinket remain empty.
            string dragonScaleHeadId = content.GearSets["dragon_scale_set"].MemberItemIds[0].ToString();
            EquipPiece(
                hero,
                content,
                dragonScaleHeadId,
                "head",
                "native_eq_dragon_scale_head",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                20
            );
            EquipPiece(
                hero,
                content,
                "armor_flame_mage_body",
                "body",
                "native_eq_flame_body",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                22
            );
            EquipPiece(
                hero,
                content,
                "armor_flame_mage_hands",
                "hands",
                "native_eq_flame_hands",
                EquipmentInstanceState.RarityTier.RARE,
                11
            );
            EquipPiece(
                hero,
                content,
                "acc_flame_mage_cloak_4",
                "cloak",
                "native_eq_flame_cloak",
                EquipmentInstanceState.RarityTier.RARE,
                9
            );
            EquipPiece(
                hero,
                content,
                "acc_flame_mage_necklace_4",
                "necklace",
                "native_eq_flame_necklace",
                EquipmentInstanceState.RarityTier.EPIC,
                15
            );
            EquipPiece(
                hero,
                content,
                "acc_flame_mage_ring_1_4",
                "ring_1",
                "native_eq_flame_ring1",
                EquipmentInstanceState.RarityTier.UNCOMMON,
                5
            );
            EquipPiece(
                hero,
                content,
                "acc_flame_mage_badge_4",
                "badge",
                "native_eq_flame_badge",
                EquipmentInstanceState.RarityTier.RARE,
                13
            );
            EquipPiece(
                hero,
                content,
                "weapon_unique_rapier_memoryeater_vine",
                "main_hand",
                "native_eq_memoryeater_vine",
                EquipmentInstanceState.RarityTier.LEGENDARY,
                24
            );

            string directory = OS.GetEnvironment("MAGIC_PARTY_EQUIP_CAPTURE_DIR");
            System.IO.Directory.CreateDirectory(directory);

            // Start at 1280x720 and open PartyManagementWindow via real click
            Root.Size = new Vector2I(1280, 720);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            await Frames(8);

            await input.ClickAsync(world.party_button);
            await wait.UntilAsync(
                () => world.party_management_window.Visible,
                60,
                "大地图打开人物管理"
            );
            PartyManagementWindow window = world.party_management_window;
            var tabs = window.GetNode<TabContainer>("%DetailsTabs");

            Rect2 equipTabRect = await RevealTabWithPointer(tabs.GetTabBar(), 5, input);
            await input.ClickAtAsync(tabs.GetTabBar(), equipTabRect.GetCenter());
            await Frames(4);
            _test.Eq(tabs.CurrentTab, 5, "原生指针应切入 Tab 5 装备页。");

            var equipScroll = (ScrollContainer)tabs.GetTabControl(5);
            _test.True(
                FindControlByName(equipScroll, "SelectedSlotInspector") == null,
                "原生装备页不得存在静态装备详情框 SelectedSlotInspector。"
            );
            _test.True(
                FindControlByName(equipScroll, "WarehouseReplacementDrawer") == null,
                "原生装备页不得存在仓库替换抽屉 WarehouseReplacementDrawer。"
            );
            Button bodySlotButton = FindButtonByName(equipScroll, "EquipSlotButton_body");
            _test.True(bodySlotButton != null, "原生界面应存在 body 槽位点击按钮。");
            if (bodySlotButton != null)
            {
                await input.ClickAsync(bodySlotButton);
                await Frames(4);
            }
            _test.Eq(
                window.GetSelectedEquipmentSlotId(),
                new StringName("body"),
                "原生点击 body 槽位后应选中 body。"
            );

            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(directory, "equip-slots-720.png"),
                new Vector2I(1280, 720),
                "保存 720p 装备槽位面板截图"
            );

            await CaptureLongWeaponTooltipWithNativePointer(
                world,
                window,
                equipScroll,
                input,
                directory,
                "720",
                new Vector2I(1280, 720),
                requireScrollable: true
            );

            // Switch to native 4K (3840x2160, ContentScale 1920x1080)
            Root.Size = new Vector2I(3840, 2160);
            Root.ContentScaleSize = new Vector2I(1920, 1080);
            await Frames(10);

            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(directory, "equip-slots-2160.png"),
                new Vector2I(3840, 2160),
                "保存 4K 装备槽位面板截图"
            );

            await CaptureLongWeaponTooltipWithNativePointer(
                world,
                window,
                equipScroll,
                input,
                directory,
                "2160",
                new Vector2I(3840, 2160),
                requireScrollable: false
            );

            // Capture 4K hover over head dragon scale helmet (2 real distinct fixed trait cards + stat cards)
            _test.True(
                window.TriggerEquipmentSlotHoverForTest("head"),
                "4K 原生窗口悬停头部龙鳞头盔应显示多特性独立词条弹窗。"
            );
            await Frames(2);
            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(directory, "equip-slots-hover-multi-trait-2160.png"),
                new Vector2I(3840, 2160),
                "保存 4K 悬停龙鳞头盔多特性独立词条弹窗截图"
            );
            window.ClearEquipmentSlotHover();
            await Frames(2);

            // Capture 4K hover over equipped body slot (烈焰法袍: separate stat, fixed trait, and 2 distinct effect clause cards)
            _test.True(
                window.TriggerEquipmentSlotHoverForTest("body"),
                "4K 原生窗口悬停已穿戴 body 槽位应显示完整独立词条弹窗。"
            );
            await Frames(2);
            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(directory, "equip-slots-hover-equipped-2160.png"),
                new Vector2I(3840, 2160),
                "保存 4K 悬停烈焰法袍独立词条弹窗截图"
            );
            window.ClearEquipmentSlotHover();
            await Frames(2);

            // Capture 4K hover over empty feet slot showing slot purpose tooltip
            equipScroll.ScrollVertical = 0;
            await Frames(4);
            _test.True(
                window.TriggerEquipmentSlotHoverForTest("feet"),
                "4K 原生窗口悬停空置脚部槽位应显示槽位用途弹窗。"
            );
            await Frames(2);
            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(directory, "equip-slots-hover-empty-2160.png"),
                new Vector2I(3840, 2160),
                "保存 4K 悬停空置槽位用途弹窗截图"
            );
            window.ClearEquipmentSlotHover();
            await Frames(2);

            await input.ClickAsync(window.close_button);
            await Frames(2);
            _test.False(window.Visible, "点击关闭按钮应安全关闭人物管理窗口。");
        }
        finally
        {
            await input.ReleaseAllAsync();
            if (world != null)
            {
                world.QueueFree();
                await Frames();
            }
        }
    }

    private async Task CaptureLongWeaponTooltipWithNativePointer(
        Node viewportNode,
        PartyManagementWindow window,
        ScrollContainer equipmentPageScroll,
        E2eInputDriver input,
        string directory,
        string sizeTag,
        Vector2I expectedSize,
        bool requireScrollable
    )
    {
        Button sourceButton = FindButtonByName(
            equipmentPageScroll,
            "EquipSlotButton_main_hand"
        );
        _test.True(sourceButton != null, $"{sizeTag} 原生装备页应存在主手槽位指针源。");
        if (sourceButton == null)
            return;

        equipmentPageScroll.EnsureControlVisible(sourceButton);
        await Frames(3);

        // WheelUp is used here as a non-selecting real pointer event: its motion enters the
        // source control, while the subsequent wheel does not invoke the button callback.
        await input.ClickAtAsync(
            sourceButton,
            sourceButton.Size * 0.5f,
            MouseButton.WheelUp
        );
        await Frames(2);

        ItemTooltipPanel tooltip = window.equipment_hover_tooltip;
        _test.True(
            tooltip != null
                && tooltip.Visible
                && tooltip.TitleLabel.Text.Contains("噬忆血蔓", StringComparison.Ordinal)
                && tooltip.DisplayedData.Entries.Count(
                    entry => entry.CategoryTag == "固有特性"
                ) == 6,
            $"{sizeTag} 原生指针进入主手槽位后应显示正式噬忆血蔓的 6 条固有特性。"
        );
        if (tooltip == null || !tooltip.Visible)
            return;

        _test.True(
            tooltip.GetGlobalRect().Encloses(tooltip.BodyScroll.GetGlobalRect()),
            $"{sizeTag} 噬忆血蔓 BodyScroll 应完整位于悬浮卡片边框内。"
        );
        if (requireScrollable)
        {
            _test.True(
                tooltip.IsBodyScrollable,
                $"{sizeTag} 噬忆血蔓长词条应产生正文滚动范围。"
            );
        }

        await CaptureViewportPng(
            viewportNode,
            System.IO.Path.Combine(
                directory,
                $"equip-slots-hover-long-weapon-top-{sizeTag}.png"
            ),
            expectedSize,
            $"保存 {sizeTag} 噬忆血蔓顶部原生截图"
        );

        int pageScrollBeforeTransfer = equipmentPageScroll.ScrollVertical;
        StringName selectedSlotBeforeTransfer = window.GetSelectedEquipmentSlotId();
        int tooltipScrollBeforeTransfer = tooltip.BodyScroll.ScrollVertical;

        // This motion leaves the equipment source and enters the tooltip itself. Waiting past
        // the exit grace proves the pending hide is cancelled by the actual pointer location.
        await input.ClickAtAsync(
            tooltip.BodyScroll,
            tooltip.BodyScroll.Size * 0.5f,
            MouseButton.WheelDown
        );
        await ToSignal(CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        _test.True(
            tooltip.Visible,
            $"{sizeTag} 指针从装备槽移入悬浮卡片后，超过 source mouse-exit grace 仍应保持可见。"
        );

        if (tooltip.IsBodyScrollable)
        {
            for (int attempt = 0; attempt < 64; attempt++)
            {
                VScrollBar scrollBar = tooltip.BodyScroll.GetVScrollBar();
                int maxScroll = Math.Max(
                    0,
                    Mathf.CeilToInt((float)(scrollBar.MaxValue - scrollBar.Page))
                );
                if (tooltip.BodyScroll.ScrollVertical >= maxScroll - 1)
                    break;
                await input.ClickAtAsync(
                    tooltip.BodyScroll,
                    tooltip.BodyScroll.Size * 0.5f,
                    MouseButton.WheelDown
                );
            }

            _test.True(
                tooltip.BodyScroll.ScrollVertical > tooltipScrollBeforeTransfer,
                $"{sizeTag} 指针位于悬浮卡片时，真实滚轮输入应滚动共享正文。"
            );

            int bottomScroll = tooltip.BodyScroll.ScrollVertical;
            int pageScrollBeforeBottomEdgeWheel = equipmentPageScroll.ScrollVertical;
            await input.ClickAtAsync(
                tooltip.BodyScroll,
                tooltip.BodyScroll.Size * 0.5f,
                MouseButton.WheelDown
            );
            _test.Eq(
                tooltip.BodyScroll.ScrollVertical,
                bottomScroll,
                $"{sizeTag} 正文到达底部后额外滚轮输入应保持在底部。"
            );
            _test.Eq(
                equipmentPageScroll.ScrollVertical,
                pageScrollBeforeBottomEdgeWheel,
                $"{sizeTag} 正文到底后的额外滚轮输入不得冒泡滚动下层装备分页。"
            );
        }

        int finalIndex = tooltip.EntriesSection.GetChildCount() - 1;
        Control finalEntry = finalIndex >= 0
            ? tooltip.EntriesSection.GetChildOrNull<Control>(finalIndex)
            : null;
        _test.True(
            finalEntry != null
                && tooltip.BodyScroll.GetGlobalRect().Encloses(finalEntry.GetGlobalRect()),
            $"{sizeTag} 噬忆血蔓底部状态应在 BodyScroll 内完整显示最后一条词条。"
        );
        _test.True(
            tooltip.GetGlobalRect().Encloses(tooltip.FooterHintLabel.GetGlobalRect())
                && tooltip.FooterHintLabel.GetGlobalRect().Position.Y
                    >= tooltip.BodyScroll.GetGlobalRect().End.Y - 1f,
            $"{sizeTag} 噬忆血蔓固定页脚应完整位于悬浮卡片内和 BodyScroll 下方。"
        );
        _test.Eq(
            equipmentPageScroll.ScrollVertical,
            pageScrollBeforeTransfer,
            $"{sizeTag} 悬浮卡片滚轮输入不得带动下层装备分页滚动。"
        );
        _test.Eq(
            window.GetSelectedEquipmentSlotId(),
            selectedSlotBeforeTransfer,
            $"{sizeTag} 悬浮卡片指针与滚轮交互不得改变下层已选装备槽位。"
        );

        await CaptureViewportPng(
            viewportNode,
            System.IO.Path.Combine(
                directory,
                $"equip-slots-hover-long-weapon-bottom-{sizeTag}.png"
            ),
            expectedSize,
            $"保存 {sizeTag} 噬忆血蔓底部原生截图"
        );

        await input.ClickAtAsync(window, new Vector2(8f, 8f), MouseButton.WheelUp);
        await ToSignal(CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        _test.False(
            tooltip.Visible,
            $"{sizeTag} 原生指针离开悬浮卡片与来源槽位后，超过 mouse-exit grace 应自动隐藏。"
        );

        window.ClearEquipmentSlotHover();
        await Frames(2);
    }

    private void VerifyEntryCardStructure(ItemTooltipPanel tooltip, string contextLabel)
    {
        _test.True(
            tooltip != null
                && tooltip.DisplayedData != null
                && tooltip.DisplayedData.Entries != null
                && tooltip.EntriesSection != null,
            $"{contextLabel}：弹窗应包含有效的 DisplayedData.Entries 与 EntriesSection。"
        );
        if (tooltip?.DisplayedData?.Entries == null || tooltip.EntriesSection == null)
            return;

        int expectedCount = tooltip.DisplayedData.Entries.Count;
        _test.Eq(
            tooltip.EntriesSection.GetChildCount(),
            expectedCount,
            $"{contextLabel}：EntriesSection 渲染的词条卡片数量应与 DisplayedData.Entries 一致。"
        );
        for (int i = 0; i < Math.Min(expectedCount, tooltip.EntriesSection.GetChildCount()); i++)
        {
            Node child = tooltip.EntriesSection.GetChild(i);
            _test.Eq(
                child.Name.ToString(),
                $"TooltipEntry_{i}",
                $"{contextLabel}：第 {i} 张词条卡片节点名应为 TooltipEntry_{i}。"
            );
            _test.True(
                child is PanelContainer,
                $"{contextLabel}：TooltipEntry_{i} 应为独立的 PanelContainer 卡片。"
            );
            Label entryTitle = child.FindChild("EntryTitle", recursive: true, owned: false) as Label;
            _test.True(
                entryTitle != null && !string.IsNullOrWhiteSpace(entryTitle.Text),
                $"{contextLabel}：TooltipEntry_{i} 应包含非空 EntryTitle 标签。"
            );
        }
    }

    private async Task ScrollTooltipToBottomAndAssertFinalEntry(
        ItemTooltipPanel tooltip,
        string contextLabel
    )
    {
        if (tooltip?.BodyScroll == null || tooltip.EntriesSection == null)
        {
            _test.Fail($"{contextLabel}：共享正文滚动容器与词条区必须存在。");
            return;
        }

        VScrollBar scrollBar = tooltip.BodyScroll.GetVScrollBar();
        int maxScroll = Math.Max(
            0,
            Mathf.CeilToInt((float)(scrollBar.MaxValue - scrollBar.Page))
        );
        _test.True(maxScroll > 0, $"{contextLabel}：长词条应产生可到达末尾的滚动范围。");
        tooltip.BodyScroll.ScrollVertical = maxScroll;
        await Frames(2);

        int finalIndex = tooltip.EntriesSection.GetChildCount() - 1;
        Control finalEntry = finalIndex >= 0
            ? tooltip.EntriesSection.GetChildOrNull<Control>(finalIndex)
            : null;
        _test.True(
            finalEntry != null
                && tooltip.BodyScroll.GetGlobalRect().Encloses(finalEntry.GetGlobalRect()),
            $"{contextLabel}：滚动到底部后最后一条正式词条应完整进入 BodyScroll 可视区域。"
        );
        _test.True(
            tooltip.GetGlobalRect().Encloses(tooltip.FooterHintLabel.GetGlobalRect())
                && tooltip.FooterHintLabel.GetGlobalRect().Position.Y
                    >= tooltip.BodyScroll.GetGlobalRect().End.Y - 1f,
            $"{contextLabel}：固定页脚应完整位于悬浮卡片内和 BodyScroll 下方。"
        );
    }

    private static bool HasRenderedEntryCard(
        VBoxContainer entriesSection,
        string categoryTag,
        string titleNeedle,
        string bodyNeedle = null
    )
    {
        if (entriesSection == null)
            return false;
        int count = entriesSection.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            Node card = entriesSection.GetChild(i);
            if (!card.Name.ToString().StartsWith("TooltipEntry_", StringComparison.Ordinal))
                continue;
            Label catLabel = card.FindChild("CategoryLabel", recursive: true, owned: false) as Label;
            Label titleLabel = card.FindChild("EntryTitle", recursive: true, owned: false) as Label;
            Label bodyLabel = card.FindChild("EntryBody", recursive: true, owned: false) as Label;

            string catText = catLabel?.Text ?? "";
            string titleText = titleLabel?.Text ?? "";
            string bodyText = bodyLabel?.Text ?? "";

            if (!string.Equals(catText, categoryTag, StringComparison.Ordinal))
                continue;
            if (
                !string.IsNullOrEmpty(titleNeedle)
                && !titleText.Contains(titleNeedle, StringComparison.Ordinal)
            )
                continue;
            if (
                !string.IsNullOrEmpty(bodyNeedle)
                && !bodyText.Contains(bodyNeedle, StringComparison.Ordinal)
                && !titleText.Contains(bodyNeedle, StringComparison.Ordinal)
            )
                continue;
            return true;
        }
        return false;
    }

    private static int CountRenderedEntryCards(VBoxContainer entriesSection, string categoryTag)
    {
        if (entriesSection == null)
            return 0;
        int matched = 0;
        int count = entriesSection.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            Node card = entriesSection.GetChild(i);
            if (!card.Name.ToString().StartsWith("TooltipEntry_", StringComparison.Ordinal))
                continue;
            Label catLabel = card.FindChild("CategoryLabel", recursive: true, owned: false) as Label;
            if (string.Equals(catLabel?.Text ?? "", categoryTag, StringComparison.Ordinal))
                matched++;
        }
        return matched;
    }

    private static bool HasWarehouseCountBadge(Node root)
    {
        if (root == null)
            return false;
        if (root is Label label)
        {
            string text = (label.Text ?? "").Trim();
            if (text.Length >= 2 && text[0] == '+' && int.TryParse(text.Substring(1), out _))
                return true;
        }
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            if (HasWarehouseCountBadge(root.GetChild(i)))
                return true;
        }
        return false;
    }

    private async Task CaptureViewportPng(
        Node viewportNode,
        string path,
        Vector2I expectedSize,
        string label
    )
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image screenshot = viewportNode.GetViewport().GetTexture().GetImage();
        _test.Eq(screenshot.GetSize(), expectedSize, $"{label}：分辨率应匹配 {expectedSize}。");
        _test.Eq(screenshot.SavePng(path), Error.Ok, $"{label}：应成功写出 PNG。");
    }

    private static PartyState BuildBaseParty()
    {
        var hero = new PartyMemberState
        {
            member_id = "hero",
            display_name = "烈焰旅者",
            race_id = "human",
            current_hp = 42,
            current_mp = 30,
        };
        hero.progression.unit_base_attributes.custom_stats["storage_space"] = 20;
        var party = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList(new StringName[] { "hero" }),
        };
        party.SetMemberState(hero);
        return party;
    }

    private static EquipmentInstanceState CreateEquipmentInstance(
        string itemId,
        string instanceId,
        EquipmentInstanceState.RarityTier rarity,
        int currentDurability
    )
    {
        EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
            new StringName(itemId),
            new StringName(instanceId)
        );
        instance.rarity = (int)rarity;
        int maxDurability = EquipmentDurabilityRules.GetMaxDurabilityForRarity(instance.rarity);
        instance.current_durability = Math.Clamp(currentDurability, 1, Math.Max(maxDurability, 1));
        return instance;
    }

    private EquipmentInstanceState EquipPiece(
        PartyMemberState member,
        ContentSnapshot content,
        string itemIdText,
        string slotIdText,
        string instanceIdText,
        EquipmentInstanceState.RarityTier rarity,
        int currentDurability
    )
    {
        StringName itemId = new(itemIdText);
        StringName slotId = new(slotIdText);
        _test.True(
            content.Items.TryGetValue(itemId, out ItemDefinition itemDef),
            $"正式内容快照应包含测试装备 {itemIdText}。"
        );
        if (itemDef == null)
            return null;
        EquipmentInstanceState instance = CreateEquipmentInstance(
            itemIdText,
            instanceIdText,
            rarity,
            currentDurability
        );
        bool equipped = member.equipment_state.SetEquippedEntry(
            slotId,
            itemId,
            itemDef.GetFinalOccupiedSlotIdsTyped(slotId),
            instance
        );
        _test.True(equipped, $"应能将 {itemIdText} 穿戴到 {slotIdText}。");
        return member.equipment_state.GetEquippedInstance(slotId);
    }

    private static Dictionary<StringName, TraitDefinition> BuildTraitsWithRollFixtures(
        ContentSnapshot content
    )
    {
        var traits = new Dictionary<StringName, TraitDefinition>(content.Traits);
        traits["fixture_flame_roll"] = TraitTestData.Definition(
            "fixture_flame_roll",
            new[] { "equipment_roll" },
            stackPolicy: "stack_by_instance",
            rollValueSchema: new[]
            {
                new TraitRollValueSchemaEntryImportModel(
                    "strength",
                    "int",
                    1,
                    9,
                    Array.Empty<string>()
                ),
            }
        );
        traits["fixture_frost_roll"] = TraitTestData.Definition(
            "fixture_frost_roll",
            new[] { "equipment_roll" },
            stackPolicy: "stack_by_instance",
            rollValueSchema: new[]
            {
                new TraitRollValueSchemaEntryImportModel(
                    "constitution",
                    "int",
                    1,
                    9,
                    Array.Empty<string>()
                ),
            }
        );
        return traits;
    }

    private static void ConfigureWindowDefinitions(
        PartyManagementWindow window,
        ContentSnapshot content,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs = null
    )
    {
        window.SetItemDefs(content.Items);
        window.SetAchievementDefs(content.Achievements);
        window.SetSkillDefinitions(content.Skills);
        window.SetProfessionDefs(content.Professions);
        window.SetTraitDefs(traitDefs ?? content.Traits);
        window.SetIdentityCatalog(content.IdentityCatalog);
        window.SetStartingBoonDefinitions(content.StartingBoons);
    }

    private static Control FindControlByName(Node root, string name)
    {
        if (root == null)
            return null;
        return root.FindChild(name, recursive: true, owned: false) as Control;
    }

    private static Button FindButtonByName(Node root, string name)
    {
        if (root == null)
            return null;
        return root.FindChild(name, recursive: true, owned: false) as Button;
    }

    private static T FindFirstDescendant<T>(Node root)
        where T : Node
    {
        if (root == null)
            return null;
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            Node child = root.GetChild(i);
            if (child is T typed)
                return typed;
            T nested = FindFirstDescendant<T>(child);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private static bool ContainsLabelText(Node root, string needle)
    {
        if (root == null)
            return false;
        if (root is Label label && label.Text.Contains(needle, StringComparison.Ordinal))
            return true;
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            if (ContainsLabelText(root.GetChild(i), needle))
                return true;
        }
        return false;
    }

    private static bool IsTabClickable(TabBar bar, int index)
    {
        Rect2 rect = bar.GetTabRect(index);
        float availableWidth = bar.Size.X;
        if (bar.GetOffsetButtonsVisible())
        {
            availableWidth -=
                bar.GetThemeIcon("increment").GetWidth()
                + bar.GetThemeIcon("decrement").GetWidth();
        }
        return rect.Size.X > 0
            && rect.Size.Y > 0
            && rect.Position.X >= 0
            && rect.Position.Y >= 0
            && rect.End.X <= availableWidth
            && rect.End.Y <= bar.Size.Y
            && bar.GetTabIdxAtPoint(rect.GetCenter()) == index;
    }

    private async Task<Rect2> RevealTabWithPointer(TabBar bar, int index, E2eInputDriver input)
    {
        for (int attempt = 0; attempt < bar.TabCount * 2 + 2; attempt++)
        {
            if (IsTabClickable(bar, index))
                return bar.GetTabRect(index);
            if (!bar.GetOffsetButtonsVisible())
                break;
            float incrementWidth = bar.GetThemeIcon("increment").GetWidth();
            float decrementWidth = bar.GetThemeIcon("decrement").GetWidth();
            bool moveLeft = index < bar.GetTabOffset();
            float x = moveLeft
                ? bar.Size.X - incrementWidth - decrementWidth * 0.5f
                : bar.Size.X - incrementWidth * 0.5f;
            await input.ClickAtAsync(bar, new Vector2(x, bar.Size.Y * 0.5f));
            await Frames(2);
        }
        throw new InvalidOperationException(
            $"Tab {index} did not become clickable after bounded pointer navigation."
        );
    }

    private async Task DisposeNode(Node node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node))
            return;
        if (node.GetParent() != null)
            node.GetParent().RemoveChild(node);
        node.Free();
        await Frames(1);
    }

    private async Task Frames(int count = 6)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
