using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

public partial class run_quest_board_window_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private PackedScene _questBoardScene;

    public override void _Initialize() => RunAfterProcessStartup(RunAsync);

    private async void RunAsync()
    {
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            _questBoardScene = GD.Load<PackedScene>("res://scenes/ui/quest_board_window.tscn");
            _test.True(_questBoardScene != null, "quest_board_window.tscn 应成功加载。");

            await TestContractBoardDisplayAndNoDuplicateNarrative();
            await TestBountyBoardDangerStarsAndNoHideOnSubmit();
            await TestConfirmationPreservesSecondSelectionAndCancelsCleanly();
            await TestTwoStepAbandonConfirmationAndMainStoryProtection();
            await TestEmptyStateAndCloseCleanup();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("QuestBoardWindow regression"));
        }
    }

    private async Task<QuestBoardWindow> CreateWindowAsync()
    {
        var window = _questBoardScene.Instantiate<QuestBoardWindow>();
        Root.AddChild(window);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        return window;
    }

    private async Task DisposeWindowAsync(QuestBoardWindow window)
    {
        if (window != null && GodotObject.IsInstanceValid(window))
        {
            window.QueueFree();
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
    }

    private static QuestBoardEntryData MakeEntry(
        string questId,
        string displayName,
        string categoryLabel = "委托",
        string description = "任务说明正文。",
        string objectiveSummary = "击败 森林狼 0/3",
        string rewardSummary = "50 金",
        string acceptDialogueText = "",
        bool isRepeatable = false,
        int dangerStars = 0,
        string dangerLabel = "",
        string stateId = "available",
        string stateLabel = "状态：待接取",
        string actionLabel = "接取契约",
        bool isEnabled = true,
        string disabledReason = "",
        bool canAbandon = false,
        string acceptConfirmationText = ""
    ) =>
        new(
            questId,
            displayName,
            categoryLabel,
            description,
            objectiveSummary,
            rewardSummary,
            detailsText: $"{description}\n目标：{objectiveSummary}\n奖励：{rewardSummary}",
            acceptDialogueText,
            isRepeatable,
            dangerStars,
            dangerLabel,
            dangerStars > 0 ? "EnemyTemplate" : "None",
            stateId,
            stateLabel,
            actionLabel,
            isEnabled,
            disabledReason,
            "",
            canAbandon,
            acceptConfirmationText
        );

    private async Task TestContractBoardDisplayAndNoDuplicateNarrative()
    {
        QuestBoardWindow window = await CreateWindowAsync();
        var data = new QuestBoardWindowData(
            QuestBoardKind.ContractBoard,
            "graystone_town_01",
            "graystone_town",
            "service:contract_board",
            "service_contract_board",
            "灰石镇委托板",
            "灰石镇 · 告示书记员",
            "已刷新委托列表。",
            "q_wolf",
            null,
            new[]
            {
                MakeEntry(
                    "q_wolf",
                    "清剿林狼",
                    categoryLabel: "委托",
                    description: "镇外松林出现狼群踪迹，请前往驱离。",
                    objectiveSummary: "击败 森林狼 0/3",
                    rewardSummary: "60 金，治疗药水 × 1",
                    acceptDialogueText: "务必多加小心。"
                ),
                MakeEntry(
                    "q_done",
                    "巡查哨塔",
                    categoryLabel: "支线",
                    description: "哨塔已经加固完毕。",
                    objectiveSummary: "前往北侧哨塔 1/1",
                    rewardSummary: "30 金",
                    stateId: "completed",
                    stateLabel: "状态：已完成",
                    actionLabel: "已完成",
                    isEnabled: false,
                    disabledReason: "该任务已完成。"
                ),
            }
        );

        window.ShowBoard(data);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "契约板应正常显示。");
        _test.Eq(window.entry_list.ItemCount, 2, "契约板应列出 2 条任务。");
        string firstItem = window.entry_list.GetItemText(0);
        _test.True(
            firstItem.StartsWith("清剿林狼", StringComparison.Ordinal),
            "列表项必须以任务名开头以兼容 E2E 匹配。"
        );
        _test.True(firstItem.Contains("[委托]"), "无星级契约项应显示分类标签。");
        _test.Eq(window.quest_title_label.Text, "清剿林狼", "详情标题应显示当前任务名。");
        _test.Eq(window.objective_label.Text, "击败 森林狼 0/3", "目标摘要应独立展示。");
        _test.Eq(window.reward_label.Text, "60 金，治疗药水 × 1", "报酬摘要应独立展示。");
        _test.True(
            window.details_label.Text.Contains("镇外松林出现狼群踪迹")
                && window.details_label.Text.Contains("务必多加小心"),
            "正文区应展示描述与接取对话。"
        );
        _test.False(
            window.details_label.Text.Contains("击败 森林狼 0/3")
                || window.details_label.Text.Contains("60 金"),
            "正文区不得重复拼接目标与报酬。"
        );
        _test.False(window.disabled_reason_label.Visible, "可用任务不显示不可操作原因。");
        _test.True(window.feedback_label.Visible, "非空反馈文案应显式展示。");
        _test.Eq(window.feedback_label.Text, "已刷新委托列表。", "反馈文案应精确匹配。");

        // 切换到不可用条目，校验 DisabledReasonLabel
        window.entry_list.Select(1);
        window.entry_list.EmitSignal(ItemList.SignalName.ItemSelected, 1L);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.disabled_reason_label.Visible, "禁用条目应显式展示不可操作原因。");
        _test.Eq(window.disabled_reason_label.Text, "该任务已完成。", "禁用原因文案应准确。");
        _test.True(window.confirm_button.Disabled, "禁用条目主按钮应置灰。");

        await DisposeWindowAsync(window);
    }

    private async Task TestBountyBoardDangerStarsAndNoHideOnSubmit()
    {
        QuestBoardWindow window = await CreateWindowAsync();
        var requests = new List<SettlementQuestBoardActionRequest>();
        window.ActionRequested += request => requests.Add(request);

        var data = new QuestBoardWindowData(
            QuestBoardKind.BountyBoard,
            "graystone_town_01",
            "graystone_town",
            "service:bounty_registry",
            "service_bounty_registry",
            "灰石镇悬赏板",
            "悬赏登记处",
            "",
            "bounty_alpha",
            null,
            new[]
            {
                MakeEntry(
                    "bounty_alpha",
                    "讨伐裂谷头狼",
                    categoryLabel: "悬赏",
                    description: "头狼正盘踞在北侧裂谷。",
                    objectiveSummary: "击败 裂谷头狼 0/1",
                    rewardSummary: "180 金",
                    dangerStars: 3,
                    dangerLabel: "危险度：★★★",
                    actionLabel: "接取悬赏"
                ),
            }
        );

        window.ShowBoard(data);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        string itemText = window.entry_list.GetItemText(0);
        _test.True(
            itemText.StartsWith("讨伐裂谷头狼  [★★★]", StringComparison.Ordinal),
            "有危险星级的悬赏项应展示星级徽记。"
        );
        _test.True(
            window.category_danger_label.Text.Contains("危险度：★★★"),
            "详情区应展示危险星级。"
        );
        _test.Eq(window.confirm_button.Text, "接取悬赏", "悬赏主按钮应显示接取悬赏。");

        window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.Eq(requests.Count, 1, "点击主按钮应发出一次强类型请求。");
        _test.Eq(requests[0].BoardKind, QuestBoardKind.BountyBoard, "悬赏板请求应携带 BountyBoard 类型。");
        _test.Eq(requests[0].ActionKind, QuestBoardActionKind.PrimaryAction, "应发出 PrimaryAction。");
        _test.Eq(requests[0].QuestId.ToString(), "bounty_alpha", "请求应携带当前悬赏 quest_id。");
        _test.False(requests[0].ConfirmAccept, "首次点击不应携带 confirm_accept。");
        _test.True(window.Visible, "提交动作前绝不应隐藏任务板窗口。");

        await DisposeWindowAsync(window);
    }

    private async Task TestConfirmationPreservesSecondSelectionAndCancelsCleanly()
    {
        QuestBoardWindow window = await CreateWindowAsync();
        var requests = new List<SettlementQuestBoardActionRequest>();
        int closedCount = 0;
        window.ActionRequested += request => requests.Add(request);
        window.closed += () => closedCount++;

        QuestBoardEntryData[] entries =
        {
            MakeEntry("q_first", "第一项任务", description: "第一项描述"),
            MakeEntry(
                "q_second",
                "第二项高危委托",
                description: "第二项描述",
                acceptConfirmationText: "此委托风险极高，确认接取？"
            ),
        };

        var initialData = new QuestBoardWindowData(
            QuestBoardKind.ContractBoard,
            "graystone_town_01",
            "graystone_town",
            "service:contract_board",
            "service_contract_board",
            "委托板",
            "",
            "",
            "q_first",
            null,
            entries
        );

        window.ShowBoard(initialData);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        // 选中第 2 项（index 1）并提交
        window.entry_list.Select(1);
        window.entry_list.EmitSignal(ItemList.SignalName.ItemSelected, 1L);
        window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.Eq(requests.Count, 1, "首次点击第 2 项应发出 PrimaryAction。");
        _test.Eq(requests[0].QuestId.ToString(), "q_second", "应提交第 2 项 quest_id。");

        // 模拟后端返回确认态（刻意将 SelectedQuestId 留给 q_first，验证 Confirmation.QuestId 优先且绝不回跳 index 0）
        var confirmingData = new QuestBoardWindowData(
            QuestBoardKind.ContractBoard,
            "graystone_town_01",
            "graystone_town",
            "service:contract_board",
            "service_contract_board",
            "委托板",
            "",
            "请确认是否接取该契约。",
            "q_first",
            new SettlementServiceConfirmationData(
                "q_second",
                "此委托风险极高，确认接取？",
                SettlementSubmissionSource.ContractBoard
            ),
            entries
        );

        window.ShowBoard(confirmingData);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        int[] selectedItems = window.entry_list.GetSelectedItems();
        _test.True(
            selectedItems.Length == 1 && selectedItems[0] == 1,
            "确认态刷新必须保持第 2 项选中，绝不重置为 index 0。"
        );
        _test.Eq(window.quest_title_label.Text, "第二项高危委托", "详情区必须对应第 2 项任务。");
        _test.Eq(window.details_label.Text, "此委托风险极高，确认接取？", "确认态应展示确认文案。");
        _test.Eq(window.confirm_button.Text, "确认", "确认态主按钮应为 确认。");
        _test.Eq(window.cancel_button.Text, "再想想", "确认态次按钮应为 再想想。");

        // 1) 点击“再想想”应发送 CancelConfirmation 而不关闭窗口
        window.cancel_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.Eq(requests.Count, 2, "点击再想想应发出 CancelConfirmation 请求。");
        _test.Eq(
            requests[1].ActionKind,
            QuestBoardActionKind.CancelConfirmation,
            "次按钮应触发 CancelConfirmation。"
        );
        _test.Eq(closedCount, 0, "取消确认不得触发 closed 信号。");
        _test.True(window.Visible, "取消确认后窗口应保持打开。");

        // 2) 确认态点击“确认”必须提交 q_second 且 ConfirmAccept == true
        window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.Eq(requests.Count, 3, "确认态点击确认应发出 PrimaryAction。");
        _test.Eq(
            requests[2].QuestId.ToString(),
            "q_second",
            "二次确认必须提交第 2 项 q_second，绝不错位提交第 0 项。"
        );
        _test.True(requests[2].ConfirmAccept, "二次确认必须携带 ConfirmAccept = true。");
        _test.True(window.Visible, "确认提交前窗口不自行隐藏。");

        await DisposeWindowAsync(window);
    }

    private async Task TestTwoStepAbandonConfirmationAndMainStoryProtection()
    {
        QuestBoardWindow window = await CreateWindowAsync();
        var requests = new List<SettlementQuestBoardActionRequest>();
        window.ActionRequested += request => requests.Add(request);

        var data = new QuestBoardWindowData(
            QuestBoardKind.ContractBoard,
            "graystone_town_01",
            "graystone_town",
            "service:contract_board",
            "service_contract_board",
            "委托板",
            "",
            "",
            "q_main",
            null,
            new[]
            {
                MakeEntry(
                    "q_main",
                    "主线调查",
                    categoryLabel: "主线",
                    stateId: "active",
                    stateLabel: "状态：进行中",
                    actionLabel: "进行中",
                    isEnabled: false,
                    disabledReason: "任务目标尚未完成。",
                    canAbandon: false
                ),
                MakeEntry(
                    "q_side",
                    "采集月光草",
                    categoryLabel: "委托",
                    stateId: "active",
                    stateLabel: "状态：进行中",
                    actionLabel: "提交物品",
                    isEnabled: true,
                    canAbandon: true
                ),
            }
        );

        window.ShowBoard(data);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.False(window.abandon_button.Visible, "不可放弃的主线任务不得显示放弃按钮。");

        window.entry_list.Select(1);
        window.entry_list.EmitSignal(ItemList.SignalName.ItemSelected, 1L);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.abandon_button.Visible, "可放弃的进行中任务应显示放弃按钮。");
        _test.Eq(window.abandon_button.Text, "放弃任务", "初次显示放弃按钮文案应为 放弃任务。");

        // 第一步点击仅切为二次确认，不发射事件
        window.abandon_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.Eq(requests.Count, 0, "第一步点击放弃不应立即发出 Abandon 请求。");
        _test.Eq(window.abandon_button.Text, "确认放弃", "第一步点击后文案应切换为 确认放弃。");

        // 切走再切回应重置确认态
        window.entry_list.Select(0);
        window.entry_list.EmitSignal(ItemList.SignalName.ItemSelected, 0L);
        window.entry_list.Select(1);
        window.entry_list.EmitSignal(ItemList.SignalName.ItemSelected, 1L);
        _test.Eq(window.abandon_button.Text, "放弃任务", "切换条目后应重置放弃二次确认态。");

        // 完整两步确认 -> 发出 Abandon
        window.abandon_button.EmitSignal(BaseButton.SignalName.Pressed);
        window.abandon_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.Eq(requests.Count, 1, "第二步点击应发出 Abandon 请求。");
        _test.Eq(requests[0].ActionKind, QuestBoardActionKind.Abandon, "应发出 QuestBoardActionKind.Abandon。");
        _test.Eq(requests[0].QuestId.ToString(), "q_side", "放弃请求应携带目标 quest_id。");
        _test.Eq(window.abandon_button.Text, "放弃任务", "发出放弃后按钮应恢复默认文案。");

        await DisposeWindowAsync(window);
    }

    private async Task TestEmptyStateAndCloseCleanup()
    {
        QuestBoardWindow window = await CreateWindowAsync();
        int closedCount = 0;
        window.closed += () => closedCount++;

        var emptyData = new QuestBoardWindowData(
            QuestBoardKind.ContractBoard,
            "graystone_town_01",
            "graystone_town",
            "service:contract_board",
            "service_contract_board",
            "灰石镇委托板",
            "暂无挂牌",
            "",
            "",
            null,
            Array.Empty<QuestBoardEntryData>()
        );

        window.ShowBoard(emptyData);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "空列表有效窗口数据应正常展示空态。");
        _test.Eq(window.entry_list.ItemCount, 0, "空态列表条目数应为 0。");
        _test.True(window.confirm_button.Disabled, "空态主按钮应禁用。");
        _test.False(window.abandon_button.Visible, "空态不显示放弃按钮。");
        _test.Eq(window.state_label.Text, "状态：暂无委托", "空态应展示友好状态提示。");

        window.cancel_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.Eq(closedCount, 1, "非确认态点击返回应发出 closed 信号。");
        _test.False(window.Visible, "关闭后窗口应隐藏。");
        _test.Eq(window.title_label.Text, "", "HideWindow 应清理标题文本。");
        _test.Eq(window.details_label.Text, "", "HideWindow 应清理正文文本。");
        _test.Eq(window.entry_list.ItemCount, 0, "HideWindow 应清空条目列表。");

        await DisposeWindowAsync(window);
    }
}
