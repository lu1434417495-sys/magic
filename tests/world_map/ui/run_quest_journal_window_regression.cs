using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_quest_journal_window_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(RunAsync);
    private async void RunAsync()
    {
        QuestJournalWindow window = null;
        try
        {
            GameContentCatalog catalog = Root.GetNode<GameSession>("GameSession").GetContentCatalogTyped();
            var generation = catalog.GetWorldGenerations().Values.First();
            var party = new PartyState();
            _test.Eq(GameRuntimeQuestJournalBuilder.Build(party, catalog, generation).Entries.Count, 0,
                "日志不能泄露未接取任务和锁定后续任务。");
            var definition = catalog.GetQuestDefTyped("tutorial_first_blood");
            var objective = definition.Objectives[0];
            var state = new QuestState { quest_id = definition.QuestId };
            state.MarkAccepted(0);
            state.RecordObjectiveProgress(objective.ObjectiveId, 1, objective.TargetValue);
            party.SetActiveQuestState(state);
            var data = GameRuntimeQuestJournalBuilder.Build(party, catalog, generation);
            _test.Eq(data.Entries.Count, 1, "只展示已接的初阵。");
            _test.Eq(data.Entries[0].Objectives[0].Current, 1, "进度必须来自正式任务日志。");
            _test.Eq(data.Entries[0].CategoryLabel, "教学", "分类标签应来自正式 QuestDisplayTextFormatter。");
            _test.False(data.Entries[0].CanAbandon, "教学/主线任务不可放弃。");
            _test.Eq(data.Entries[0].Objectives[0].WarehouseOwnedCount, -1, "非提交物资目标不展示仓库持有量。");
            _test.True(data.Entries[0].Rewards.Any(r => r.Contains("50")), "详情保留正式奖励。");
            state.RecordObjectiveProgress(objective.ObjectiveId, 1, objective.TargetValue);
            _test.Eq(data.Entries[0].Objectives[0].Current, 1, "展示 DTO 应与可变任务状态隔离。");

            window = GD.Load<PackedScene>("res://scenes/ui/quest_journal_window.tscn").Instantiate<QuestJournalWindow>();
            Root.AddChild(window);
            await ToSignal(this, SignalName.ProcessFrame);
            foreach (Vector2I resolution in new[] { new Vector2I(1280, 720), new Vector2I(1920, 1080) })
            {
                Root.Size = resolution;
                window.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                window.ShowWindow(data);
                await ToSignal(this, SignalName.ProcessFrame);
                await ToSignal(this, SignalName.ProcessFrame);
                _test.True(window.GetNode<Control>("FullPanel").GetGlobalRect().IsEqualApprox(window.GetGlobalRect()),
                    "任务界面必须占满视口，而非居中小弹窗。");
                _test.Eq(window.title_label.Text, definition.DisplayName, "选择任务显示正确详情。");
                _test.True(window.objectives_label.Text.Contains("1 / 3"), "目标进度在独立任务界面可见。");
                _test.True(window.GetGlobalRect().Encloses(window.GetNode<Button>("%CloseButton").GetGlobalRect()),
                    "全屏窗口关闭按钮应始终可见。");
            }
            window.filters.CurrentTab = 2;
            _test.Eq(window.quest_list.ItemCount, 0, "已完成筛选不能混入进行中任务。");
            _test.True(window.GetNode<Label>("%EmptyLabel").Visible, "空分类有明确空态。");
            window.filters.CurrentTab = 0;
            _test.Eq(window.quest_list.ItemCount, 1, "切回全部恢复记录。");
            int closed = 0;
            window.closed += () => closed++;
            window.GetNode<Button>("%CloseButton").EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(closed, 1, "关闭请求经信号返回世界 owner。");
            _test.Eq(party.GetActiveQuestState(definition.QuestId).GetObjectiveProgress(objective.ObjectiveId), 1,
                "浏览与筛选不能改变任务进度。");

            state.MarkCompleted(2);
            party.SetQuestState(definition.QuestId, state);
            var claimable = GameRuntimeQuestJournalBuilder.Build(party, catalog, generation);
            _test.Eq(claimable.Entries[0].Stage, QuestJournalStage.Claimable, "达成目标与已领奖必须区分。");
            _test.True(claimable.Entries[0].NextStep.Contains("交付"), "待交付任务说明下一步。");
            window.HideWindow();
            window.ShowWindow(QuestJournalWindowData.Empty);
            _test.True(window.GetNode<Label>("%EmptyLabel").Visible, "新档展示空日志。");

            // M4 enhanced journal regression: categories, warehouse owned count, world localization,
            // tab counts, tracking/locate/abandon two-step confirmation & main-quest abandon guard.
            QuestDefinition herbQuest = catalog.GetQuestDefTyped("tutorial_gather_herbs");
            QuestDefinition bountyQuest = catalog.GetQuestDefTyped("bounty_wolf_raider");
            QuestDefinition folkQuest = catalog.GetQuestDefTyped("folk_farmers_plea");

            var richParty = new PartyState();
            richParty.warehouse_state.AddStack(
                new WarehouseStackState { item_id = "healing_herb", quantity = 2 }
            );

            var claimableFirstBlood = new QuestState { quest_id = definition.QuestId };
            claimableFirstBlood.MarkAccepted(0);
            claimableFirstBlood.MarkCompleted(2);
            richParty.SetClaimableQuestState(claimableFirstBlood);

            var activeHerbs = new QuestState { quest_id = herbQuest.QuestId };
            activeHerbs.MarkAccepted(1);
            richParty.SetActiveQuestState(activeHerbs);

            var activeBounty = new QuestState { quest_id = bountyQuest.QuestId };
            activeBounty.MarkAccepted(2);
            richParty.SetActiveQuestState(activeBounty);

            var failedFolk = new QuestState { quest_id = folkQuest.QuestId };
            failedFolk.MarkAccepted(3);
            failedFolk.MarkFailed(5, "deadline_expired");
            richParty.SetFailedQuestState(failedFolk);

            WorldRuntimeData worldData = BuildTestWorldRuntimeData(
                villageOrigin: new Vector2I(4, 6),
                townOrigin: new Vector2I(12, 9),
                bountyQuestId: bountyQuest.QuestId,
                bountyAnchorCoord: new Vector2I(14, 11)
            );
            _test.True(worldData != null, "测试世界数据应成功解码。");

            WorldGenerationDefinition mainGeneration =
                catalog.GetWorldGenerations().Values.FirstOrDefault(
                    g => g.GenerationId == new StringName("small")
                ) ?? generation;

            QuestJournalWindowData enhanced = GameRuntimeQuestJournalBuilder.Build(
                richParty,
                catalog,
                mainGeneration,
                worldData,
                activeBounty.quest_id
            );
            _test.Eq(enhanced.Entries.Count, 4, "应包含待交付、两个进行中与一个失败任务。");

            QuestJournalEntryData claimableEntry = enhanced.Entries.First(e => e.QuestId == definition.QuestId);
            _test.Eq(claimableEntry.SettlementName, "晨雾村", "待交付任务应解析发布者所在据点。");
            _test.True(claimableEntry.NextStep.Contains("晨雾村") && claimableEntry.NextStep.Contains("交付"),
                "待交付任务下一步应带出回哪座据点交付。");
            _test.True(claimableEntry.HasTargetCoord && claimableEntry.TargetCoord == new Vector2I(4, 6),
                "待交付任务应定位至发布据点坐标。");

            QuestJournalEntryData herbEntry = enhanced.Entries.First(e => e.QuestId == herbQuest.QuestId);
            _test.Eq(herbEntry.CategoryLabel, "教学", "药草任务应带教学分类。");
            _test.False(herbEntry.CanAbandon, "教学药草任务不可放弃。");
            _test.Eq(herbEntry.Objectives[0].WarehouseOwnedCount, 2, "SubmitItem 目标应统计共享仓库当前持有量。");
            _test.Eq(herbEntry.SettlementName, "晨雾村", "应解析发布者所在据点名称。");
            _test.True(herbEntry.Provider.Contains("晨雾村"), "委托来源应带出据点名。");
            _test.True(herbEntry.HasTargetCoord, "无遭遇锚点的活跃任务应可定位至发布据点。");
            _test.Eq(herbEntry.TargetCoord, new Vector2I(4, 6), "药草任务应定位到村医所在据点坐标。");

            QuestJournalEntryData bountyEntry = enhanced.Entries.First(e => e.QuestId == bountyQuest.QuestId);
            _test.Eq(bountyEntry.CategoryLabel, "悬赏", "悬赏任务应带悬赏分类。");
            _test.True(bountyEntry.IsRepeatable, "悬赏任务应标示可重复。");
            _test.True(bountyEntry.CanAbandon, "悬赏任务应允许在日志中放弃。");
            _test.True(bountyEntry.IsTracked, "传入 trackedQuestId 应标记为已追踪。");
            _test.True(bountyEntry.DangerStars >= 1 && bountyEntry.DangerLabel.Contains("★"),
                "战斗悬赏任务应通过 QuestDangerRatingResolver 计算星级。");
            _test.True(bountyEntry.HasTargetCoord, "带活跃绑定遭遇锚点的任务应可定位。");
            _test.Eq(bountyEntry.TargetCoord, new Vector2I(14, 11), "活跃任务应优先定位到绑定遭遇锚点坐标。");
            _test.Eq(bountyEntry.TargetCoordLabel, "荒原狼骑营地", "定位标签应取遭遇锚点名称。");

            QuestJournalEntryData failedEntry = enhanced.Entries.First(e => e.QuestId == folkQuest.QuestId);
            _test.Eq(failedEntry.CategoryLabel, "支线", "民间支线任务应带支线分类。");
            _test.True(
                !string.IsNullOrWhiteSpace(failedEntry.FailureReason)
                    && !failedEntry.FailureReason.Contains("deadline_expired", StringComparison.Ordinal),
                "失败任务应映射友好中文失败原因且不泄漏原始英文 token。"
            );

            window.HideWindow();
            window.ShowWindow(enhanced);
            await ToSignal(this, SignalName.ProcessFrame);

            _test.Eq(window.filters.GetTabTitle(0), "全部 (4)", "全部 Tab 应显示动态总数。");
            _test.Eq(window.filters.GetTabTitle(1), "进行中 (3)", "进行中 Tab 应统计进行中与待交付任务。");
            _test.Eq(window.filters.GetTabTitle(2), "已完成 (0)", "已完成 Tab 计数应准确。");
            _test.Eq(window.filters.GetTabTitle(3), "已失败 (1)", "已失败 Tab 计数应准确。");
            _test.Eq(window.title_label.Text, bountyQuest.DisplayName,
                "重开日志时应优先默认选中当前追踪任务。");

            int bountyListIndex = FindListItemIndexContaining(window.quest_list, bountyQuest.DisplayName);
            _test.True(bountyListIndex >= 0, "悬赏任务应出现在列表中。");
            string bountyListText = window.quest_list.GetItemText(bountyListIndex);
            _test.True(
                bountyListText.StartsWith("★ [悬赏] ", StringComparison.Ordinal),
                "已追踪任务列表项应以 ★ 与分类前缀显示。"
            );
            _test.True(
                window.GetNode<Label>("%CategoryBadgeLabel").Text.Contains("可重复"),
                "详情区应展示分类与可重复/危险度信息。"
            );

            Button trackButton = window.GetNode<Button>("%TrackButton");
            Button locateButton = window.GetNode<Button>("%LocateButton");
            Button abandonButton = window.GetNode<Button>("%AbandonButton");

            _test.True(trackButton.Visible && trackButton.Text == "取消追踪",
                "已追踪任务应显示取消追踪按钮。");
            _test.True(locateButton.Visible, "有目标坐标的任务应显示在地图定位按钮。");
            _test.True(abandonButton.Visible && abandonButton.Text == "放弃任务",
                "可放弃的进行中任务应显示放弃任务按钮。");

            var trackedEvents = new List<StringName>();
            var locatedEvents = new List<(Vector2I Coord, string Label)>();
            var abandonedEvents = new List<StringName>();
            window.TrackRequested += qid => trackedEvents.Add(qid);
            window.LocateRequested += (coord, label) => locatedEvents.Add((coord, label));
            window.AbandonRequested += qid => abandonedEvents.Add(qid);

            trackButton.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(trackedEvents.Count, 1, "点击追踪按钮应触发 TrackRequested。");
            _test.Eq(trackedEvents[0], bountyQuest.QuestId, "TrackRequested 应携带当前任务 ID。");

            locateButton.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(locatedEvents.Count, 1, "点击定位按钮应触发 LocateRequested。");
            _test.Eq(locatedEvents[0].Coord, new Vector2I(14, 11), "LocateRequested 应携带目标坐标。");
            _test.Eq(locatedEvents[0].Label, "荒原狼骑营地", "LocateRequested 应携带定位标签。");

            abandonButton.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(abandonedEvents.Count, 0, "放弃按钮首次点击仅进入两步确认，不得直接触发放弃。");
            _test.Eq(abandonButton.Text, "确认放弃", "首次点击放弃后文案应切换为确认放弃。");

            // Switching to another quest resets inline confirmation and shows warehouse count + main-quest guard.
            int herbListIndex = FindListItemIndexContaining(window.quest_list, herbQuest.DisplayName);
            _test.True(herbListIndex >= 0, "采集药材任务应出现在列表中。");
            window.quest_list.Select(herbListIndex);
            window.quest_list.EmitSignal(ItemList.SignalName.ItemSelected, herbListIndex);
            _test.Eq(window.title_label.Text, herbQuest.DisplayName, "切换选中应更新详情标题。");
            _test.True(
                window.objectives_label.Text.Contains("0 / 3")
                    && window.objectives_label.Text.Contains("（仓库持有 2）"),
                "SubmitItem 目标应同时保留进度格式与仓库持有量提示。"
            );
            _test.Eq(trackButton.Text, "追踪此任务", "未追踪的进行中任务应显示追踪此任务。");
            _test.False(abandonButton.Visible, "主线/教学任务不得显示放弃按钮。");

            // Returning to bounty quest resets abandon button back to step 1, then 2 clicks confirm.
            window.quest_list.Select(bountyListIndex);
            window.quest_list.EmitSignal(ItemList.SignalName.ItemSelected, bountyListIndex);
            _test.Eq(abandonButton.Text, "放弃任务", "切换任务后再切回时应重置放弃确认状态。");
            abandonButton.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(abandonedEvents.Count, 0, "重新进入第一步确认时仍不触发放弃。");
            abandonButton.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(abandonedEvents.Count, 1, "二次点击确认放弃应触发 AbandonRequested。");
            _test.Eq(abandonedEvents[0], bountyQuest.QuestId, "AbandonRequested 应携带正确的任务 ID。");
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        finally
        {
            if (window != null) { window.QueueFree(); await ToSignal(this, SignalName.ProcessFrame); }
            RequestTestExit(_test.Finish("Quest journal window regression"));
        }
    }

    private static int FindListItemIndexContaining(ItemList list, string needle)
    {
        for (int index = 0; index < list.ItemCount; index++)
        {
            if (list.GetItemText(index).Contains(needle, StringComparison.Ordinal))
                return index;
        }
        return -1;
    }

    private static WorldRuntimeData BuildTestWorldRuntimeData(
        Vector2I villageOrigin,
        Vector2I townOrigin,
        StringName bountyQuestId,
        Vector2I bountyAnchorCoord
    )
    {
        using var villageConditions = new GArray();
        using var villageCooldowns = new GDictionary();
        using var villageShopStates = new GDictionary();
        using var villageState = new GDictionary
        {
            ["visited"] = true,
            ["reputation"] = 0,
            ["active_conditions"] = villageConditions,
            ["cooldowns"] = villageCooldowns,
            ["shop_states"] = villageShopStates,
        };
        using var villageHealerService = new GDictionary
        {
            ["action_id"] = "talk_healer",
            ["facility_name"] = "村医小屋",
            ["npc_name"] = "村医",
            ["service_type"] = "npc_offer",
            ["interaction_script_id"] = "npc_village_healer",
        };
        using var villageChiefService = new GDictionary
        {
            ["action_id"] = "talk_chief",
            ["facility_name"] = "村公所",
            ["npc_name"] = "村长",
            ["service_type"] = "npc_offer",
            ["interaction_script_id"] = "npc_village_chief",
        };
        using var villageServices = new GArray { villageHealerService, villageChiefService };
        using var villageFacilities = new GArray();
        using var villageNpcs = new GArray();
        using var villageDict = new GDictionary
        {
            ["entity_id"] = "settlement_village_1",
            ["template_id"] = "template_village",
            ["settlement_id"] = "settlement_village_1",
            ["display_name"] = "晨雾村",
            ["tier"] = 1,
            ["tier_name"] = "村落",
            ["faction_id"] = "alliance",
            ["country_id"] = "country_north",
            ["origin"] = villageOrigin,
            ["footprint_size"] = Vector2I.One,
            ["facilities"] = villageFacilities,
            ["service_npcs"] = villageNpcs,
            ["available_services"] = villageServices,
            ["is_player_start"] = true,
            ["settlement_state"] = villageState,
        };

        using var townConditions = new GArray();
        using var townCooldowns = new GDictionary();
        using var townShopStates = new GDictionary();
        using var townState = new GDictionary
        {
            ["visited"] = true,
            ["reputation"] = 0,
            ["active_conditions"] = townConditions,
            ["cooldowns"] = townCooldowns,
            ["shop_states"] = townShopStates,
        };
        using var townService = new GDictionary
        {
            ["action_id"] = "bounty_registry",
            ["facility_name"] = "悬赏署",
            ["npc_name"] = "悬赏官",
            ["service_type"] = "bounty_registry",
            ["interaction_script_id"] = "service_bounty_registry",
        };
        using var townServices = new GArray { townService };
        using var townFacilities = new GArray();
        using var townNpcs = new GArray();
        using var townDict = new GDictionary
        {
            ["entity_id"] = "settlement_town_1",
            ["template_id"] = "template_town",
            ["settlement_id"] = "settlement_town_1",
            ["display_name"] = "灰石镇",
            ["tier"] = 2,
            ["tier_name"] = "城镇",
            ["faction_id"] = "alliance",
            ["country_id"] = "country_north",
            ["origin"] = townOrigin,
            ["footprint_size"] = Vector2I.One,
            ["facilities"] = townFacilities,
            ["service_npcs"] = townNpcs,
            ["available_services"] = townServices,
            ["is_player_start"] = false,
            ["settlement_state"] = townState,
        };

        using var settlements = new GArray { villageDict, townDict };
        using var returnStack = new GArray();
        using var worldEvents = new GArray();
        using var encounterAnchors = new GArray();
        using var resourceNodes = new GArray();
        using var mountedSubmaps = new GDictionary();
        using var worldNpcs = new GArray();
        using var worldDict = new GDictionary
        {
            ["map_seed"] = 1L,
            ["world_step"] = 5,
            ["next_equipment_instance_serial"] = 1,
            ["active_submap_id"] = "",
            ["player_start_settlement_id"] = "settlement_village_1",
            ["submap_return_stack"] = returnStack,
            ["settlements"] = settlements,
            ["world_events"] = worldEvents,
            ["encounter_anchors"] = encounterAnchors,
            ["resource_nodes"] = resourceNodes,
            ["mounted_submaps"] = mountedSubmaps,
            ["world_npcs"] = worldNpcs,
        };

        WorldRuntimeData worldData = WorldRuntimeData.FromDictionary(worldDict);
        worldData?.TryAddEncounterAnchor(
            new EncounterAnchorData
            {
                entity_id = QuestAcceptEncounterPlacement.BuildStableAnchorId(bountyQuestId),
                display_name = "荒原狼骑营地",
                world_coord = bountyAnchorCoord,
                faction_id = "hostile",
                region_tag = "",
                vision_range = 1,
                is_cleared = false,
                encounter_kind = EncounterAnchorData.ToStringName(EncounterAnchorKind.Single),
                encounter_profile_id = "wolf_wilds",
                growth_stage = 0,
                suppressed_until_step = 0,
            }
        );
        return worldData;
    }
}
