using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_p0_tooltips_and_equipment_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private const string BATTLE_MAP_PANEL_SCENE_PATH = "res://scenes/ui/battle_map_panel.tscn";
    private const string RUNTIME_LOG_DOCK_SCENE_PATH = "res://scenes/ui/runtime_log_dock.tscn";
    private const string OFF_HAND_BLOCK_REASON = "副手槽位当前不满足该武器的双持要求。";

    private sealed class FakeEquipmentHudContext : IBattleHudContext
    {
        private readonly BattleState _state;
        private readonly IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions;
        private readonly Func<BattleCommand, BattlePreview> _previewCallback;

        internal FakeEquipmentHudContext(
            BattleState state,
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
            Func<BattleCommand, BattlePreview> previewCallback
        )
        {
            _state = state;
            _itemDefinitions = itemDefinitions;
            _previewCallback = previewCallback;
        }

        public BattleState GetBattleState() => _state;

        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() => null;

        public int GetBattleWorldStep() => 0;

        public BattlePreview PreviewBattleCommand(BattleCommand command) =>
            _previewCallback?.Invoke(command);

        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            _itemDefinitions;

        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
            new Dictionary<StringName, SkillDefinition>();

        public ISkillCatalog GetSkillCatalog() => null;

        public PartyMemberState GetPartyMemberState(StringName memberId) => null;

        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
            StringName memberId,
            EquipmentState equipmentView
        ) => null;

        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => "";
    }

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestTooltipLabelsAllowHover();
            TestPerSlotLegalityProjectionAndUiSwitching();
            TestTwoStepConfirmationAndApCostLabels();
            TestPresentationBusyBlocksOpenAndSwap();
            TestTryCloseShadeClickIconsAndNoBattleLocalLeak();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle P0 tooltips and equipment regression"));
        }
    }

    private BattleMapPanel CreateBattleMapPanel()
    {
        BattleMapPanel panel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BATTLE_MAP_PANEL_SCENE_PATH)
            .Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        return panel;
    }

    private RuntimeLogDock CreateRuntimeLogDock()
    {
        RuntimeLogDock dock = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(RUNTIME_LOG_DOCK_SCENE_PATH)
            .Instantiate<RuntimeLogDock>();
        Root.AddChild(dock);
        return dock;
    }

    private void TestTooltipLabelsAllowHover()
    {
        BattleMapPanel panel = CreateBattleMapPanel();
        RuntimeLogDock dock = CreateRuntimeLogDock();
        try
        {
            AssertLabelAllowsTooltip(panel.GetNode<Label>("%ObjectiveStatusLabel"), "ObjectiveStatusLabel");
            AssertLabelAllowsTooltip(panel.GetNode<Label>("%UnitNameLabel"), "UnitNameLabel");
            AssertLabelAllowsTooltip(panel.GetNode<Label>("%SkillSubtitleLabel"), "SkillSubtitleLabel");
            AssertLabelAllowsTooltip(panel.GetNode<Label>("%HuntCaptureSummary"), "HuntCaptureSummary");
            AssertLabelAllowsTooltip(
                panel.GetNode<Label>("%EquipmentRangedAugmentSummary"),
                "EquipmentRangedAugmentSummary"
            );
            AssertLabelAllowsTooltip(
                panel.GetNode<Label>("%EquipmentMeleeStatusLabel"),
                "EquipmentMeleeStatusLabel"
            );

            var skillSlots = new List<BattleHudSkillSlotSnapshot>();
            for (int index = 0; index < 22; index++)
            {
                skillSlots.Add(
                    new BattleHudSkillSlotSnapshot(
                        index: index,
                        isEmpty: false,
                        skillEntryId: $"entry_{index}",
                        skillId: $"skill_{index}",
                        displayName: $"技能{index}",
                        shortName: $"技{index}",
                        skillCategory: index % 2 == 0
                            ? BattleHudSkillCategory.Weapon
                            : BattleHudSkillCategory.Profession
                    )
                );
            }
            panel._apply_snapshot(BuildHudSnapshot(skillSlots: skillSlots));
            _test.True(
                panel.GetNodeOrNull(
                    "HudRoot/BottomPanel/BottomBand/SkillPanel/SkillLayout/SkillPageControls"
                ) == null,
                "#22 统一技能栏不应再创建旧 20 项分页控件 SkillPageControls。"
            );
            HBoxContainer categoryTabs = panel.GetNodeOrNull<HBoxContainer>(
                "HudRoot/BottomPanel/BottomBand/SkillPanel/SkillLayout/SkillCategoryTabs"
            );
            _test.True(
                categoryTabs != null && categoryTabs.Visible,
                "#22 多分类技能应渲染可见分类标签栏 SkillCategoryTabs。"
            );
            if (categoryTabs != null)
            {
                bool anyHotkeyClaim = false;
                foreach (Node child in categoryTabs.FindChildren("*", "Control", true, false))
                {
                    if (child is Control control)
                    {
                        string tip = control.TooltipText ?? "";
                        string labelText = control is Button btn ? btn.Text ?? "" : control is Label lbl ? lbl.Text ?? "" : "";
                        if (
                            tip.Contains("1—9")
                            || tip.Contains("快捷键")
                            || labelText.Contains("1—9")
                            || labelText.Contains("快捷键")
                        )
                        {
                            anyHotkeyClaim = true;
                        }
                    }
                }
                _test.False(
                    anyHotkeyClaim,
                    "#4/#22 技能导航栏不得再宣称 1-9 快捷键可用。"
                );
            }

            _test.False(
                skillSlots[0].CanonicalFacts.ContainsKey("hotkey"),
                "#4 BattleHudSkillSlotSnapshot 不得再投影 hotkey 字段。"
            );
            BattleSkillTooltipPanel skillTooltip = BattleSkillTooltipPanel.Create(
                skillSlots[0],
                null,
                new Vector2(400.0f, 440.0f)
            );
            try
            {
                bool foundHotkeyBadge = false;
                foreach (Node child in skillTooltip.FindChildren("*", "Label", true, false))
                {
                    if (child is Label label && label.Text == "[1]")
                        foundHotkeyBadge = true;
                }
                _test.False(
                    foundHotkeyBadge,
                    "#4 BattleSkillTooltipPanel 标题区不得再渲染 [1] 快捷键角标。"
                );
            }
            finally
            {
                skillTooltip.Free();
            }

            AssertLabelAllowsTooltip(dock.meta_label, "RuntimeLogDock.MetaLabel");
        }
        finally
        {
            panel.Free();
            dock.Free();
        }
    }

    private void AssertLabelAllowsTooltip(Label label, string labelName)
    {
        _test.True(label != null, $"{labelName} 节点应存在。");
        if (label == null)
            return;
        _test.True(
            label.MouseFilter != Control.MouseFilterEnum.Ignore,
            $"{labelName} 承载 TooltipText，MouseFilter 不得为 Ignore，actual={label.MouseFilter}"
        );
        _test.Eq(
            label.MouseFilter,
            Control.MouseFilterEnum.Pass,
            $"{labelName} 应显式设置为 MouseFilterEnum.Pass。"
        );
    }

    private void TestPerSlotLegalityProjectionAndUiSwitching()
    {
        string iconAssetId = ResolveValidItemIconAssetId();
        (BattleState state, BattleUnitState ally, IReadOnlyDictionary<StringName, ItemDefinition> itemDefs) =
            BuildEquipmentTestBattleState(iconAssetId);

        int previewCalls = 0;
        var context = new FakeEquipmentHudContext(
            state,
            itemDefs,
            command =>
            {
                previewCalls++;
                bool allow = command.equipment_slot_id == new StringName("main_hand");
                var preview = new BattlePreview { allowed = allow };
                if (!allow)
                    preview.AddLogLine(OFF_HAND_BLOCK_REASON);
                return preview;
            }
        );

        var projector = new BattleHudEquipmentPanelProjector();
        BattleHudEquipmentPanelSnapshot equipmentSnapshot = projector.BuildEquipmentPanelSnapshot(
            context,
            state,
            ally,
            "资源正常"
        );

        _test.Eq(previewCalls, 2, "投影器应对全部允许槽位逐一校验，而非命中首槽即提前返回。");
        _test.Eq(equipmentSnapshot.BackpackEntries.Count, 1, "背包应投影 1 件双槽位测试武器。");
        BattleHudBackpackEntrySnapshot entry = equipmentSnapshot.BackpackEntries[0];
        _test.True(entry.CanEquip, "至少有一个合法槽位时条目整体仍可装备。");
        _test.Eq(entry.DefaultSlotId, "main_hand", "默认槽位应指向合法槽位 main_hand。");
        _test.Eq(entry.SlotLegalities.Count, 2, "应为 2 个允许槽位分别投影合法性。");
        _test.True(entry.CanEquipInSlot("main_hand"), "main_hand 槽位应合法。");
        _test.Eq(entry.GetDisabledReasonForSlot("main_hand"), "", "合法槽位禁用原因应为空。");
        _test.False(entry.CanEquipInSlot("off_hand"), "off_hand 槽位应被判定为非法。");
        _test.Eq(
            entry.GetDisabledReasonForSlot("off_hand"),
            OFF_HAND_BLOCK_REASON,
            "非法槽位应保留独立禁用原因。"
        );
        _test.True(
            entry.SlotDisabledReasons.TryGetValue("off_hand", out string mappedReason)
                && mappedReason == OFF_HAND_BLOCK_REASON,
            "SlotDisabledReasons 应映射 off_hand 的禁用原因。"
        );

        BattleMapPanel panel = CreateBattleMapPanel();
        try
        {
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: equipmentSnapshot));
            panel._open_battle_equipment_panel();

            _test.True(panel.IsBattleEquipmentPanelOpen, "打开背包后 IsBattleEquipmentPanelOpen 应为 true。");
            _test.False(
                panel._battle_equipment_equip_button.Disabled,
                "默认选中合法槽位 main_hand 时，装备按钮应可用。"
            );

            Control comparePanel = FindNodeByName<Control>(panel, "BattleEquipmentComparePanel");
            _test.True(comparePanel != null, "背包区域应存在替换对比面板 BattleEquipmentComparePanel。");
            Label currentCompareLabel = FindNodeByName<Label>(comparePanel, "CurrentSlotCompareColumnLabel");
            Label candidateCompareLabel = FindNodeByName<Label>(comparePanel, "CandidateCompareColumnLabel");
            _test.True(
                currentCompareLabel != null && currentCompareLabel.Text.Contains("制式铁剑", StringComparison.Ordinal),
                $"主手对比区应展示当前主手装备名称，actual={currentCompareLabel?.Text}"
            );
            _test.True(
                candidateCompareLabel != null && candidateCompareLabel.Text.Contains("双槽战刃", StringComparison.Ordinal),
                $"拟换上对比区应展示背包选中装备名称，actual={candidateCompareLabel?.Text}"
            );

            // 切换到非法槽位 off_hand (index 1)
            panel._on_battle_equipment_slot_selected(1);
            _test.True(
                panel._battle_equipment_equip_button.Disabled,
                "切换至非法槽位 off_hand 后，装备按钮应立即禁用。"
            );
            _test.True(
                panel._battle_equipment_equip_button.TooltipText.Contains(
                    OFF_HAND_BLOCK_REASON,
                    StringComparison.Ordinal
                ),
                $"切换至非法槽位后按钮 Tooltip 应显示该槽位禁用原因，actual={panel._battle_equipment_equip_button.TooltipText}"
            );
            _test.True(
                panel._battle_equipment_details_label.Text.Contains(
                    OFF_HAND_BLOCK_REASON,
                    StringComparison.Ordinal
                ),
                $"切换至非法槽位后详情区应显示该槽位禁用原因，actual={panel._battle_equipment_details_label.Text}"
            );
            _test.True(
                currentCompareLabel != null && currentCompareLabel.Text.Contains("空", StringComparison.Ordinal),
                $"切换至空的副手槽位后对比区应显示空槽位，actual={currentCompareLabel?.Text}"
            );

            // 切回合法槽位 main_hand (index 0)
            panel._on_battle_equipment_slot_selected(0);
            _test.False(
                panel._battle_equipment_equip_button.Disabled,
                "切回合法槽位 main_hand 后，装备按钮应恢复可用。"
            );
        }
        finally
        {
            panel.Free();
        }
    }

    private void TestTwoStepConfirmationAndApCostLabels()
    {
        string iconAssetId = ResolveValidItemIconAssetId();
        (BattleState state, BattleUnitState ally, IReadOnlyDictionary<StringName, ItemDefinition> itemDefs) =
            BuildEquipmentTestBattleState(iconAssetId);

        var context = new FakeEquipmentHudContext(
            state,
            itemDefs,
            _ => new BattlePreview { allowed = true }
        );
        var projector = new BattleHudEquipmentPanelProjector();
        BattleHudEquipmentPanelSnapshot equipmentSnapshot = projector.BuildEquipmentPanelSnapshot(
            context,
            state,
            ally,
            ""
        );

        BattleMapPanel panel = CreateBattleMapPanel();
        int equipSignals = 0;
        int unequipSignals = 0;
        panel.battle_equipment_equip_requested += (_, _, _) => equipSignals++;
        panel.battle_equipment_unequip_requested += (_, _) => unequipSignals++;
        try
        {
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: equipmentSnapshot));
            panel._open_battle_equipment_panel();

            _test.Eq(
                panel._battle_equipment_equip_button.Text,
                "装备 (-2 AP)",
                "装备按钮应明确标注 (-2 AP)。"
            );

            // 首次点击装备：进入确认态，不提交命令
            panel._on_battle_equipment_equip_pressed();
            _test.Eq(equipSignals, 0, "首次点击装备应只进入确认态，不得立即提交命令。");
            _test.Eq(
                panel._battle_equipment_equip_button.Text,
                "确认装备 (-2 AP)",
                "首次点击后装备按钮应切换为确认态文案。"
            );
            _test.True(
                panel._battle_equipment_status_label.Text.Contains("确认装备", StringComparison.Ordinal),
                $"首次点击后状态栏应提示二次确认，actual={panel._battle_equipment_status_label.Text}"
            );

            // 切换目标槽位应自动清除待确认态
            panel._on_battle_equipment_slot_selected(1);
            _test.Eq(
                panel._battle_equipment_equip_button.Text,
                "装备 (-2 AP)",
                "切换目标槽位后应自动清除待确认态。"
            );

            // 切回槽位 0，进入确认态后若快照变化应自动清除待确认态
            panel._on_battle_equipment_slot_selected(0);
            panel._on_battle_equipment_equip_pressed();
            _test.Eq(panel._battle_equipment_equip_button.Text, "确认装备 (-2 AP)", "应再次进入确认态。");
            var changedSnapshot = new BattleHudEquipmentPanelSnapshot(
                equipmentSnapshot.Title,
                equipmentSnapshot.Meta,
                equipmentSnapshot.ActiveUnitId,
                equipmentSnapshot.ActiveUnitName,
                3,
                equipmentSnapshot.CanChangeEquipment,
                equipmentSnapshot.DisabledReason,
                equipmentSnapshot.Slots,
                equipmentSnapshot.BackpackEntries,
                equipmentSnapshot.SummaryText
            );
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: changedSnapshot));
            _test.Eq(
                panel._battle_equipment_equip_button.Text,
                "装备 (-3 AP)",
                "刷新快照变化后应自动清除待确认态并同步最新 AP 消耗。"
            );

            // 恢复原快照，连续两次点击才提交
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: equipmentSnapshot));
            panel._on_battle_equipment_equip_pressed();
            _test.Eq(equipSignals, 0, "重新进入确认态的首次点击不应提交。");
            _test.Eq(panel._battle_equipment_equip_button.Text, "确认装备 (-2 AP)", "应再次进入确认态。");
            panel._on_battle_equipment_equip_pressed();
            _test.Eq(equipSignals, 1, "二次点击确认装备后应提交换装请求。");
            _test.Eq(
                panel._battle_equipment_equip_button.Text,
                "装备 (-2 AP)",
                "提交换装后按钮应恢复普通态。"
            );

            // 卸下按钮同样标注 (-2 AP) 且需要二次确认
            Button mainHandUnequip = FindFirstEnabledButton(panel._battle_equipment_slot_list);
            _test.True(mainHandUnequip != null, "已装备的主手槽位应有可用的卸下按钮。");
            if (mainHandUnequip != null)
            {
                _test.Eq(mainHandUnequip.Text, "卸下 (-2 AP)", "卸下按钮应明确标注 (-2 AP)。");
                mainHandUnequip.EmitSignal(BaseButton.SignalName.Pressed);
                _test.Eq(unequipSignals, 0, "首次点击卸下不应立即提交命令。");

                Button confirmingUnequip = FindFirstEnabledButton(panel._battle_equipment_slot_list);
                _test.True(confirmingUnequip != null, "刷新后仍应存在已装备槽位的卸下按钮。");
                _test.Eq(
                    confirmingUnequip?.Text,
                    "确认卸下 (-2 AP)",
                    "首次点击卸下后按钮应切换为“确认卸下 (-2 AP)”。"
                );

                // 关闭再打开面板应自动清除待确认态
                panel._close_battle_equipment_panel();
                panel._open_battle_equipment_panel();
                Button resetUnequip = FindFirstEnabledButton(panel._battle_equipment_slot_list);
                _test.Eq(resetUnequip?.Text, "卸下 (-2 AP)", "关闭面板应清除待确认态。");

                // 两次点击完成卸下
                resetUnequip?.EmitSignal(BaseButton.SignalName.Pressed);
                _test.Eq(unequipSignals, 0, "再次首点卸下不应提交。");
                Button confirmSecond = FindFirstEnabledButton(panel._battle_equipment_slot_list);
                confirmSecond?.EmitSignal(BaseButton.SignalName.Pressed);
                _test.Eq(unequipSignals, 1, "二次点击确认卸下后应提交卸下请求。");
            }
        }
        finally
        {
            panel.Free();
        }
    }

    private void TestPresentationBusyBlocksOpenAndSwap()
    {
        string iconAssetId = ResolveValidItemIconAssetId();
        (BattleState state, BattleUnitState ally, IReadOnlyDictionary<StringName, ItemDefinition> itemDefs) =
            BuildEquipmentTestBattleState(iconAssetId);
        BattleUnitState enemy = BattleTestFixture.BuildUnit("p0_busy_enemy", "enemy", new Vector2I(2, 0));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p0_equip_presentation_busy",
            new Vector2I(3, 2),
            new[] { ally },
            new[] { enemy }
        );
        fixture.State.SetPartyBackpackView(state.GetPartyBackpackView());
        BattleUnitState liveAlly = fixture.State.GetUnit(ally.unit_id);
        liveAlly.SetEquipmentView(ally.GetEquipmentView());
        liveAlly.SetCurrentAp(2);

        var context = new FakeEquipmentHudContext(
            fixture.State,
            itemDefs,
            _ => new BattlePreview { allowed = true }
        );
        var projector = new BattleHudEquipmentPanelProjector();
        BattleHudEquipmentPanelSnapshot equipmentSnapshot = projector.BuildEquipmentPanelSnapshot(
            context,
            fixture.State,
            liveAlly,
            ""
        );

        BattleMapPanel panel = CreateBattleMapPanel();
        int equipSignals = 0;
        int unequipSignals = 0;
        panel.battle_equipment_equip_requested += (_, _, _) => equipSignals++;
        panel.battle_equipment_unequip_requested += (_, _) => unequipSignals++;
        try
        {
            panel.Show();
            panel.Refresh(
                fixture.State,
                Vector2I.Zero,
                "",
                "",
                "",
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                0,
                Array.Empty<StringName>(),
                ""
            );
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: equipmentSnapshot));

            bool started = panel.PlayMovements(
                new[]
                {
                    new BattleMovementPresentation(
                        liveAlly.unit_id,
                        new[] { new Vector2I(0, 0), new Vector2I(1, 0) },
                        new[] { BattleFacing.East, BattleFacing.East },
                        new[] { false, false }
                    ),
                }
            );
            _test.True(started && panel.IsPresentationBusy, "移动演出启动后 IsPresentationBusy 应为 true。");

            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: equipmentSnapshot));
            Button openButton = panel.equipment_button_slot.GetNode<Button>("BattleEquipmentButton");
            _test.True(openButton.Disabled, "演出期间应禁用战中背包打开按钮。");
            _test.True(
                openButton.TooltipText.Contains("动作演出进行中", StringComparison.Ordinal),
                $"演出期间打开按钮 Tooltip 应说明原因，actual={openButton.TooltipText}"
            );

            panel._open_battle_equipment_panel();
            _test.False(panel.IsBattleEquipmentPanelOpen, "演出期间调用打开背包不得打开面板。");

            // 若演出开始前背包已打开，演出期间点击装备/卸下也必须被拦截
            panel.CancelPresentationPlayback(BattleMapPanel.PresentationEndReason.Skipped);
            panel.HideBattle();
            panel.Show();
            panel.Refresh(
                fixture.State,
                Vector2I.Zero,
                "",
                "",
                "",
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                0,
                Array.Empty<StringName>(),
                ""
            );
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: equipmentSnapshot));
            panel._open_battle_equipment_panel();
            _test.True(panel.IsBattleEquipmentPanelOpen, "空闲时应能正常打开背包。");

            bool startedWhileOpen = panel.PlayMovements(
                new[]
                {
                    new BattleMovementPresentation(
                        liveAlly.unit_id,
                        new[] { new Vector2I(0, 0), new Vector2I(1, 0) },
                        new[] { BattleFacing.East, BattleFacing.East },
                        new[] { false, false }
                    ),
                }
            );
            _test.True(startedWhileOpen && panel.IsPresentationBusy, "应再次进入演出锁状态。");

            panel._on_battle_equipment_equip_pressed();
            panel._on_battle_equipment_equip_pressed();
            panel._on_battle_equipment_unequip_pressed("main_hand", "inst_equipped_sword");
            panel._on_battle_equipment_unequip_pressed("main_hand", "inst_equipped_sword");
            _test.Eq(equipSignals, 0, "演出锁期间不得提交装备请求。");
            _test.Eq(unequipSignals, 0, "演出锁期间不得提交卸下请求。");
            _test.True(
                panel._battle_equipment_equip_button.Disabled,
                "演出锁期间装备按钮应处于禁用状态。"
            );
            _test.True(
                panel._battle_equipment_status_label.Text.Contains("动作演出进行中", StringComparison.Ordinal),
                $"演出锁期间状态栏应给出中文提示，actual={panel._battle_equipment_status_label.Text}"
            );
        }
        finally
        {
            panel.HideBattle();
            panel.Free();
        }
    }

    private void TestTryCloseShadeClickIconsAndNoBattleLocalLeak()
    {
        string iconAssetId = ResolveValidItemIconAssetId();
        (BattleState state, BattleUnitState ally, IReadOnlyDictionary<StringName, ItemDefinition> itemDefs) =
            BuildEquipmentTestBattleState(iconAssetId);
        var context = new FakeEquipmentHudContext(
            state,
            itemDefs,
            _ => new BattlePreview { allowed = true }
        );
        var projector = new BattleHudEquipmentPanelProjector();
        BattleHudEquipmentPanelSnapshot equipmentSnapshot = projector.BuildEquipmentPanelSnapshot(
            context,
            state,
            ally,
            ""
        );

        BattleMapPanel panel = CreateBattleMapPanel();
        try
        {
            _test.False(panel.IsBattleEquipmentPanelOpen, "初始状态背包应为关闭。");
            _test.False(panel.TryCloseBattleEquipmentPanel(), "背包未打开时 TryCloseBattleEquipmentPanel 应返回 false。");

            // 空槽位文案不得泄漏 battle-local 内部术语
            var emptySlotsSnapshot = new BattleHudEquipmentPanelSnapshot(
                "队伍随身背包",
                "说明",
                "u1",
                "测试单位",
                2,
                true,
                "",
                Array.Empty<BattleHudEquipmentSlotSnapshot>(),
                Array.Empty<BattleHudBackpackEntrySnapshot>(),
                ""
            );
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: emptySlotsSnapshot));
            panel._open_battle_equipment_panel();
            _test.True(panel.IsBattleEquipmentPanelOpen, "打开后 IsBattleEquipmentPanelOpen 应为 true。");
            Label emptySlotLabel = panel._battle_equipment_slot_list.GetChildOrNull<Label>(0);
            _test.True(emptySlotLabel != null, "空槽位列表应显示提示 Label。");
            _test.False(
                emptySlotLabel?.Text.Contains("battle-local", StringComparison.OrdinalIgnoreCase) == true,
                $"空槽位文案不得泄漏 battle-local 术语，actual={emptySlotLabel?.Text}"
            );

            // TryCloseBattleEquipmentPanel 应关闭并返回 true
            _test.True(panel.TryCloseBattleEquipmentPanel(), "背包打开时 TryCloseBattleEquipmentPanel 应返回 true。");
            _test.False(panel.IsBattleEquipmentPanelOpen, "调用 TryCloseBattleEquipmentPanel 后应关闭。");
            _test.False(panel.TryCloseBattleEquipmentPanel(), "重复调用 TryCloseBattleEquipmentPanel 应返回 false。");

            // 验证图标渲染与遮罩左键关闭（右键不关闭）
            panel._apply_snapshot(BuildHudSnapshot(equipmentPanel: equipmentSnapshot));
            panel._open_battle_equipment_panel();
            if (!string.IsNullOrEmpty(iconAssetId))
            {
                Texture2D listIcon = panel._battle_equipment_backpack_list.GetItemIcon(0);
                _test.True(listIcon != null, "有效 iconAssetId 应在背包列表项渲染装备图标。");
                TextureRect slotIcon = FindNodeByName<TextureRect>(panel._battle_equipment_slot_list, "SlotItemIcon");
                _test.True(slotIcon != null && slotIcon.Texture != null, "已装备槽位行应渲染装备图标。");
            }

            ColorRect shade = panel.GetNodeOrNull<ColorRect>(
                "HudRoot/BattleEquipmentOverlay/ModalCanvas/BattleEquipmentShade"
            );
            _test.True(shade != null, "应存在半透明遮罩 BattleEquipmentShade。");
            if (shade != null)
            {
                shade.EmitSignal(
                    Control.SignalName.GuiInput,
                    new InputEventMouseButton
                    {
                        Pressed = true,
                        ButtonIndex = MouseButton.Right,
                    }
                );
                _test.True(panel.IsBattleEquipmentPanelOpen, "右键点击遮罩不应关闭背包弹窗。");

                shade.EmitSignal(
                    Control.SignalName.GuiInput,
                    new InputEventMouseButton
                    {
                        Pressed = true,
                        ButtonIndex = MouseButton.Left,
                    }
                );
                _test.False(panel.IsBattleEquipmentPanelOpen, "左键点击遮罩应关闭背包弹窗。");
            }
        }
        finally
        {
            panel.Free();
        }
    }

    private string ResolveValidItemIconAssetId()
    {
        GameSession session = Root.GetNodeOrNull<GameSession>("GameSession");
        if (session == null)
            return "";
        foreach (ItemDefinition def in session.GetItemDefsTyped().Values)
        {
            if (def != null && !string.IsNullOrEmpty(def.IconAssetId))
                return def.IconAssetId;
        }
        return "";
    }

    private static (
        BattleState State,
        BattleUnitState Ally,
        IReadOnlyDictionary<StringName, ItemDefinition> ItemDefs
    ) BuildEquipmentTestBattleState(string iconAssetId)
    {
        var equippedDef = new ItemDefinition(
            "test_iron_sword",
            "制式铁剑",
            "可靠的单手铁剑。",
            iconAssetId,
            isStackable: false,
            basePrice: 100,
            buyPrice: 100,
            sellPrice: 50,
            sellable: true,
            maxStack: 1,
            itemCategory: "equipment",
            tags: Array.Empty<StringName>(),
            craftingGroups: Array.Empty<StringName>(),
            questGroups: Array.Empty<StringName>(),
            traitIds: Array.Empty<StringName>(),
            traitRollGroups: Array.Empty<TraitRollGroupDefinition>(),
            equipmentSlotIds: new[] { "main_hand" },
            attributeModifiers: Array.Empty<AttributeModifierDefinition>(),
            grantedSkillId: "",
            occupiedSlotIds: Array.Empty<string>(),
            equipRequirement: null,
            equipmentTypeId: "weapon",
            weaponProfile: null,
            maxDexBonus: -1
        );
        var dualSlotDef = new ItemDefinition(
            "test_dual_blade",
            "双槽战刃",
            "可在主手或副手测试合法性的战刃。",
            iconAssetId,
            isStackable: false,
            basePrice: 180,
            buyPrice: 180,
            sellPrice: 90,
            sellable: true,
            maxStack: 1,
            itemCategory: "equipment",
            tags: Array.Empty<StringName>(),
            craftingGroups: Array.Empty<StringName>(),
            questGroups: Array.Empty<StringName>(),
            traitIds: Array.Empty<StringName>(),
            traitRollGroups: Array.Empty<TraitRollGroupDefinition>(),
            equipmentSlotIds: new[] { "main_hand", "off_hand" },
            attributeModifiers: Array.Empty<AttributeModifierDefinition>(),
            grantedSkillId: "",
            occupiedSlotIds: Array.Empty<string>(),
            equipRequirement: null,
            equipmentTypeId: "weapon",
            weaponProfile: null,
            maxDexBonus: -1
        );
        var itemDefs = new Dictionary<StringName, ItemDefinition>
        {
            [equippedDef.ItemId] = equippedDef,
            [dualSlotDef.ItemId] = dualSlotDef,
        };

        BattleUnitState ally = BattleTestFixture.BuildUnit(
            "p0_equip_ally",
            "player",
            new Vector2I(0, 0),
            currentAp: 2
        );
        ally.display_name = "前锋骑士";
        var equipmentState = new EquipmentState();
        equipmentState.SetEquippedEntry(
            "main_hand",
            equippedDef.ItemId,
            new[] { new StringName("main_hand") },
            EquipmentInstanceState.CreateInstance(equippedDef.ItemId, "inst_equipped_sword")
        );
        ally.SetEquipmentView(equipmentState);

        var backpack = new WarehouseState();
        backpack.AddEquipmentInstance(
            EquipmentInstanceState.CreateInstance(dualSlotDef.ItemId, "inst_dual_blade")
        );

        BattleState state = BattleTestFixture.BuildFlatState("p0_equip_battle", new Vector2I(3, 2));
        BattleTestFixture.InstallUnits(state, new[] { ally }, Array.Empty<BattleUnitState>());
        state.SetPartyBackpackView(backpack);
        return (state, ally, itemDefs);
    }

    private static BattleHudSnapshot BuildHudSnapshot(
        IEnumerable<BattleHudSkillSlotSnapshot> skillSlots = null,
        BattleHudEquipmentPanelSnapshot equipmentPanel = null
    ) =>
        new(
            "战斗地图",
            "",
            new BattleHudRoundBadgeSnapshot("TU 1", "READY 1"),
            "手动",
            Array.Empty<BattleHudQueueEntrySnapshot>(),
            null,
            "技能矩阵",
            "",
            "",
            skillSlots ?? Array.Empty<BattleHudSkillSlotSnapshot>(),
            "",
            "",
            BattlePresentationPayload.Empty,
            "",
            Array.Empty<int>(),
            "",
            0,
            0,
            BattlePresentationPayload.Empty,
            "",
            "",
            Array.Empty<BattleHudFateBadgeSnapshot>(),
            "",
            "single_unit",
            1,
            1,
            0,
            false,
            false,
            BattleHudCommandDockSnapshot.Empty,
            "",
            Array.Empty<string>(),
            equipmentPanel
                ?? new BattleHudEquipmentPanelSnapshot(
                    "", "", "", "", 2, false, "", null, null, ""
                )
        );

    private static T FindNodeByName<T>(Node root, string targetName) where T : Node
    {
        if (root == null)
            return null;
        if (root is T match && root.Name == targetName)
            return match;
        foreach (Node child in root.GetChildren())
        {
            T found = FindNodeByName<T>(child, targetName);
            if (found != null)
                return found;
        }
        return null;
    }

    private static Button FindFirstEnabledButton(Node root)
    {
        if (root == null)
            return null;
        if (root is Button button && !button.Disabled)
            return button;
        foreach (Node child in root.GetChildren())
        {
            Button found = FindFirstEnabledButton(child);
            if (found != null)
                return found;
        }
        return null;
    }
}
