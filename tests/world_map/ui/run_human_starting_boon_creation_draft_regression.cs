using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_human_starting_boon_creation_draft_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene CreationScene = GD.Load<PackedScene>(
        "res://scenes/ui/character_creation_window.tscn"
    );

    private static readonly StringName[] AttributeIds =
    {
        "strength", "agility", "constitution", "perception", "intelligence", "willpower",
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            TestFreshDraftAndSealing();
            await TestResizeDoesNotRerollAttributes();
            await TestHideAndReopenStopsOldReroll();
            await TestThresholdPreservationAndResetButton();
            await TestCancelReopenAndLuckBoundary();
            await TestStartingBoonReceiptOverlayContract();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Human starting boon creation draft regression"));
        }
    }

    private async Task TestResizeDoesNotRerollAttributes()
    {
        CharacterCreationWindow window = CreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await ToSignal(this, SignalName.ProcessFrame);
            var draft = new CharacterCreationDraft();
            window.BindDraft(draft);
            window.ShowWindow();
            window.name_input.Text = "Resize stability";
            window._on_name_confirmed();
            Dictionary<StringName, int> initialRaw = new(window._rolled_attributes);
            _test.Eq(initialRaw.Count, AttributeIds.Length, "Initial free roll should contain six values.");
            int initialRerollCount = draft.RerollCount;
            _test.Eq(initialRerollCount, 0, "Initial free roll should begin at R0.");

            Vector2[] sizes =
            {
                new(1280, 720),
                new(1920, 1080),
                new(3840, 2160),
                new(1280, 720),
            };
            foreach (Vector2 size in sizes)
            {
                window.Size = size;
                await ToSignal(this, SignalName.ProcessFrame);
                await WaitForAttributeLabels(window, initialRaw);
                _test.Eq(draft.RerollCount, initialRerollCount, $"Resizing to {size} must not consume rerolls.");
                foreach (KeyValuePair<StringName, int> attribute in initialRaw)
                {
                    _test.Eq(
                        draft.RawAttributes[attribute.Key.ToString()],
                        attribute.Value,
                        $"Resizing to {size} must preserve RAW {attribute.Key}."
                    );
                    _test.Eq(
                        window.GetNode<Label>(ValueLabelPath(attribute.Key)).Text,
                        attribute.Value.ToString(),
                        $"After resizing, displayed {attribute.Key} must settle to the stored value."
                    );
                }
            }
        }
        finally
        {
            window.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private async Task WaitForAttributeLabels(
        CharacterCreationWindow window,
        IReadOnlyDictionary<StringName, int> expected
    )
    {
        int stableFrames = 0;
        for (int frame = 0; frame < 180; frame++)
        {
            bool matches = AttributeIds.All(attributeId =>
                window.GetNode<Label>(ValueLabelPath(attributeId)).Text
                    == expected[attributeId].ToString());
            stableFrames = matches ? stableFrames + 1 : 0;
            if (stableFrames >= 10)
                return;
            await ToSignal(this, SignalName.ProcessFrame);
        }
        throw new TimeoutException("Attribute labels did not settle to their stored RAW values.");
    }

    private static string ValueLabelPath(StringName attributeId) => attributeId.ToString() switch
    {
        "strength" => "%StrengthValueLabel",
        "agility" => "%AgilityValueLabel",
        "constitution" => "%ConstitutionValueLabel",
        "perception" => "%PerceptionValueLabel",
        "intelligence" => "%IntelligenceValueLabel",
        "willpower" => "%WillpowerValueLabel",
        _ => throw new ArgumentOutOfRangeException(nameof(attributeId), attributeId, null),
    };

    private void TestFreshDraftAndSealing()
    {
        var draft = new CharacterCreationDraft();
        _test.Eq(draft.RerollCount, 0, "新draft必须从R0开始。");
        _test.False(draft.HasRolled, "新draft不得伪造免费的初始六维组。");
        _test.False(draft.IsSealed, "新draft初始应可编辑。");

        Dictionary<string, int> raw = BuildRaw(8);
        draft.Update(
            "draft probe", 0, true, raw,
            "human", "common_human", "", 20, "adult", "strength",
            CharacterCreationDraft.CreationPhase.Attributes
        );
        CharacterCreationDraft.Payload sealedPayload = draft.Seal();
        _test.True(draft.IsSealed, "Seal应冻结建卡输入。");
        _test.True(ReferenceEquals(sealedPayload, draft.Seal()), "重复Seal应返回同一快照以支持重试。");
        _test.Eq(sealedPayload.RawAttributes["strength"], 8, "封存快照应复制六维值。");
        bool rejected = false;
        try
        {
            draft.Update(
                "changed", 1, true, BuildRaw(9),
                "human", "common_human", "", 20, "adult", "strength",
                CharacterCreationDraft.CreationPhase.Attributes
            );
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        _test.True(rejected, "封存后不得编辑或更换结果。");
        draft.MarkConsumed();
        _test.True(draft.IsConsumed, "持久化成功后应能标记draft已消费。");
    }

    private async Task TestHideAndReopenStopsOldReroll()
    {
        CharacterCreationWindow window = CreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await ToSignal(this, SignalName.ProcessFrame);
            var draft = new CharacterCreationDraft();
            draft.Update(
                "Hide during reroll", 1, true, BuildRaw(8),
                "human", "common_human", "", 20, "adult", "strength",
                CharacterCreationDraft.CreationPhase.Attributes
            );
            window.BindDraft(draft);
            window.ShowWindow();
            string[] thresholdNodeNames =
            {
                "%StrengthThresholdSpinBox",
                "%AgilityThresholdSpinBox",
                "%ConstitutionThresholdSpinBox",
                "%PerceptionThresholdSpinBox",
                "%IntelligenceThresholdSpinBox",
                "%WillpowerThresholdSpinBox",
            };
            foreach (string nodeName in thresholdNodeNames)
                window.GetNode<SpinBox>(nodeName).Value = 14;

            window._on_reroll_pressed();
            _test.True(window._rerolling, "高阈值自动掷骰应进入可停止的异步循环。");
            window.HideWindow();
            int countWhenHidden = draft.RerollCount;
            Dictionary<string, int> rawWhenHidden = CopyRaw(draft.RawAttributes);

            window.BindDraft(draft);
            window.ShowWindow();
            for (int frame = 0; frame < 3; frame++)
                await ToSignal(this, SignalName.ProcessFrame);

            _test.Eq(draft.RerollCount, countWhenHidden, "隐藏后重开不得让旧异步循环继续消耗重掷。");
            AssertRawEquals(draft.RawAttributes, rawWhenHidden, "旧循环不得在重开后覆盖已恢复RAW。");
        }
        finally
        {
            window.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private async Task TestCancelReopenAndLuckBoundary()
    {
        CharacterCreationWindow window = CreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await ToSignal(this, SignalName.ProcessFrame);
            using GameSession contentSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameContentCatalog catalog = contentSession.GetContentCatalogTyped();
            _test.True(catalog != null, "建卡UI应能读取process content catalog。");
            if (catalog == null)
                return;

            window.SetContentCatalog(catalog);
            window.SetStartingBoonDefinitionsTyped(catalog.GetStartingBoonDefinitionsTyped());
            TestPersistedRetryUsesSameSealedObjects(contentSession);

            var defaultNameDraft = new CharacterCreationDraft();
            window.BindDraft(defaultNameDraft);
            window.ShowWindow();
            window._on_name_confirmed();
            _test.Eq(defaultNameDraft.Name, "主角", "空姓名首次确认应在draft同步前归一化默认姓名。");
            _test.True(defaultNameDraft.HasRolled, "默认姓名路径也应正常创建免费RAW组。");
            window._cancel();

            var draft = new CharacterCreationDraft();
            window.BindDraft(draft);
            window.ShowWindow();
            window.name_input.Text = "Lucky draft";
            window._on_name_confirmed();
            _test.True(draft.HasRolled, "姓名确认后应生成首组免费RAW。");
            _test.Eq(draft.RerollCount, 0, "首组随机属性不消耗重掷次数。");
            Dictionary<string, int> initialRaw = CopyRaw(draft.RawAttributes);

            window.GetNode<SpinBox>("%StrengthThresholdSpinBox").Value = 5;
            window._on_reroll_pressed();
            await ToSignal(this, SignalName.ProcessFrame);
            Label boonPreview = FindBoonPreview(window);
            _test.Eq(draft.RerollCount, 0, "自动重掷应在R0到下一幸运档前暂停。");
            AssertRawEquals(draft.RawAttributes, initialRaw, "自动边界暂停不得暗中重掷RAW。");
            _test.True(
                boonPreview?.Text.Contains("自动重掷已暂停", StringComparison.Ordinal) == true,
                "幸运档边界暂停应向玩家说明继续点击会降档。"
            );

            window._on_reroll_pressed();
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(draft.RerollCount, 1, "再次手动点击可跨越幸运档并消耗一次重掷。");
            Dictionary<string, int> expectedRawAfterManual = CopyRaw(draft.RawAttributes);
            window._enter_race_phase();
            int currentOrigin = FindSelectedIndex(window.origin_variant_button);
            int nextOrigin = (currentOrigin + 1) % Math.Max(window.origin_variant_button.ItemCount, 1);
            if (window.origin_variant_button.ItemCount > 1)
                window._on_origin_variant_selected(nextOrigin);
            StringName savedOrigin = window._selected_origin_id;
            window._enter_age_phase();
            window._select_age_stage_card("young_adult");
            int savedAge = window._selected_age_years;
            window._enter_identity_options_phase();

            window._cancel();
            _test.Eq(draft.Phase, CharacterCreationDraft.CreationPhase.IdentityOptions,
                "取消应保留当前建卡阶段。");
            _test.Eq(draft.RerollCount, 1, "取消应保留累计重掷次数。");
            AssertRawEquals(draft.RawAttributes, expectedRawAfterManual, "取消应保留当前RAW组。");
            window.BindDraft(draft);
            window.ShowWindow();
            _test.True(window.identity_options_phase.Visible, "重开应恢复到取消前的阶段。");
            _test.Eq(window._player_name, "Lucky draft", "重开应恢复姓名。");
            _test.Eq(window._selected_origin_id, savedOrigin, "重开应恢复当前出身。");
            _test.Eq(window._selected_age_years, savedAge, "重开应恢复当前年龄。");
            _test.Eq(window._selected_race_id.ToString(), "human", "奇遇展示fixture应恢复人类种族。");
            _test.Eq(draft.RerollCount, 1, "重开不得重置幸运档计数。");
            AssertRawEquals(draft.RawAttributes, expectedRawAfterManual, "重开不得重掷或替换RAW组。");

            IReadOnlyList<StartingBoonDefinition> candidates = StartingBoonRules.GetCandidates(
                catalog.GetStartingBoonDefinitionsTyped(),
                "human",
                CharacterCreationService.MapRerollCountToHiddenLuckAtBirth(draft.RerollCount)
            );
            _test.Eq(candidates.Count, 3, "UI绑定的幸运档应从正式内容中读取三个候选。");
            boonPreview = FindBoonPreview(window);
            _test.True(boonPreview?.Visible == true, "人类幸运档应显示奇遇候选预览。");
            Godot.Collections.Array<Node> cards = window.FindChildren(
                "Boon_*",
                nameof(PanelContainer),
                true,
                false
            );
            _test.Eq(cards.Count, 3, "最终确认页应展示当前档全部三张只读卡片。");
            foreach (StartingBoonDefinition candidate in candidates)
            {
                _test.True(
                    cards.Cast<Node>().Any(card =>
                        card.FindChildren("*", nameof(Label), true, false)
                            .OfType<Label>()
                            .Any(label => label.Text == candidate.DisplayName + " · 1/3")),
                    "最终奇遇卡应使用当前档正式奖励名称和等概率标记。"
                );
                _test.True(
                    cards.Cast<Node>().Any(card =>
                        card.FindChildren("*", nameof(Label), true, false)
                            .OfType<Label>()
                            .Any(label => label.Text == candidate.Description)),
                    "奇遇卡应展示完整的正式经历描述。"
                );
            }
            var allCardTexts = cards.Cast<Node>()
                .SelectMany(card => card.FindChildren("*", nameof(Label), true, false).OfType<Label>())
                .Select(label => label.Text)
                .ToList();
            _test.True(
                allCardTexts.Any(text => text.Contains("铁制匕首", StringComparison.Ordinal)),
                "R=1 人类奇遇卡应使用中文武器显示名“铁制匕首”。"
            );
            _test.False(
                allCardTexts.Any(text => text.Contains("Iron Dagger", StringComparison.Ordinal)),
                "R=1 人类奇遇卡不得残留英文武器名 Iron Dagger。"
            );
        }
        finally
        {
            window.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private async Task TestThresholdPreservationAndResetButton()
    {
        CharacterCreationWindow window = CreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await ToSignal(this, SignalName.ProcessFrame);
            var draft = new CharacterCreationDraft();
            window.BindDraft(draft);
            window.ShowWindow();
            window.name_input.Text = "Threshold Probe";
            window._on_name_confirmed();

            SpinBox strSpin = window.GetNode<SpinBox>("%StrengthThresholdSpinBox");
            SpinBox agiSpin = window.GetNode<SpinBox>("%AgilityThresholdSpinBox");
            strSpin.Value = 10;
            agiSpin.Value = 9;
            Button resetButton = window.FindChild("ResetThresholdsButton", true, false) as Button;
            _test.True(resetButton != null, "属性阶段应提供重置下限按钮。");
            if (resetButton != null)
            {
                _test.Eq(resetButton.Text, "重置下限", "重置按钮文案应为“重置下限”。");
                _test.False(resetButton.Disabled, "存在高于下限 4 的阈值时重置按钮应可用。");
            }

            window.HideWindow();
            window.BindDraft(draft);
            window.ShowWindow();
            await ToSignal(this, SignalName.ProcessFrame);

            _test.Eq((int)strSpin.Value, 10, "活跃已掷 draft 在 HideWindow + ShowWindow 后应保留力量阈值。");
            _test.Eq((int)agiSpin.Value, 9, "活跃已掷 draft 在 HideWindow + ShowWindow 后应保留敏捷阈值。");

            resetButton?.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            foreach (string nodeName in new[]
            {
                "%StrengthThresholdSpinBox",
                "%AgilityThresholdSpinBox",
                "%ConstitutionThresholdSpinBox",
                "%PerceptionThresholdSpinBox",
                "%IntelligenceThresholdSpinBox",
                "%WillpowerThresholdSpinBox",
            })
            {
                _test.Eq(
                    (int)window.GetNode<SpinBox>(nodeName).Value,
                    4,
                    $"点击“重置下限”后 {nodeName} 应重置回 4。"
                );
            }
            if (resetButton != null)
                _test.True(resetButton.Disabled, "全部阈值回到 4 后“重置下限”按钮应禁用。");
        }
        finally
        {
            window.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private async Task TestStartingBoonReceiptOverlayContract()
    {
        using GameSession contentSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameContentCatalog catalog = contentSession.GetContentCatalogTyped();
        _test.True(catalog != null, "奇遇收据回归应取得 process content catalog。");
        if (catalog == null)
            return;

        IReadOnlyList<StartingBoonDefinition> legendaryBoons = StartingBoonRules.GetCandidates(
            catalog.GetStartingBoonDefinitionsTyped(),
            "human",
            2
        );
        _test.True(legendaryBoons.Count > 0, "正式配置应包含至少一条人类传奇开局奇遇。");
        if (legendaryBoons.Count == 0)
            return;

        StartingBoonDefinition boon = legendaryBoons[0];
        var overlay = new StartingBoonReceiptOverlay();
        Root.AddChild(overlay);
        try
        {
            await ToSignal(this, SignalName.ProcessFrame);

            var unpersisted = new SealedNewGameSubmission
            {
                IsPersisted = false,
                Boon = boon,
                Receipt = new StartingBoonReceipt("unpersisted-save", boon.TierId, boon.Id, 2),
            };
            bool rejected = false;
            try
            {
                LoginScreen.ShowStartingBoonReceipt(overlay, unpersisted);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            _test.True(rejected, "未持久化的提交必须被 StartingBoonReceiptOverlay 拒绝。");
            _test.False(overlay.Visible, "拒绝未持久化提交后收据浮层不得显示。");

            var persisted = new SealedNewGameSubmission
            {
                IsPersisted = true,
                Boon = boon,
                Receipt = new StartingBoonReceipt("persisted-save", boon.TierId, boon.Id, 2),
            };
            int confirmedCount = 0;
            overlay.confirmed += () => confirmedCount++;

            LoginScreen.ShowStartingBoonReceipt(overlay, persisted);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(overlay.Visible, "已持久化提交应显示 StartingBoonReceiptOverlay。");
            _test.Eq(overlay.GetTitleLabel().Text, persisted.RewardDisplayName, "收据标题应匹配奖励显示名。");
            _test.Eq(overlay.GetDescriptionLabel().Text, persisted.RewardDescription, "收据描述应匹配奖励描述。");
            Label effectLabel = overlay.FindChild("EffectSummaryLabel", true, false) as Label;
            _test.True(
                effectLabel != null && !string.IsNullOrWhiteSpace(effectLabel.Text),
                "收据浮层应展示非空的效果说明。"
            );

            var enterEvent = new InputEventKey { Keycode = Key.Enter, Pressed = true };
            overlay._UnhandledInput(enterEvent);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(confirmedCount, 1, "按下 Enter 应触发一次 confirmed 信号。");
            _test.False(overlay.Visible, "按下 Enter 确认后收据浮层应隐藏。");

            LoginScreen.ShowStartingBoonReceipt(overlay, persisted);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(overlay.Visible, "再次展示收据浮层应重新可见。");
            overlay.ConfirmButton.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(confirmedCount, 2, "点击确认按钮应再次触发 confirmed 信号。");
            _test.False(overlay.Visible, "点击确认按钮后收据浮层应隐藏。");
        }
        finally
        {
            overlay.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private void TestPersistedRetryUsesSameSealedObjects(GameSession gameSession)
    {
        var draft = new CharacterCreationDraft();
        draft.Update(
            "retry probe", 0, true, BuildRaw(8),
            "human", "common_human", "", 20, "adult", "strength",
            CharacterCreationDraft.CreationPhase.IdentityOptions
        );
        CharacterCreationDraft.Payload sealedPayload = draft.Seal();
        draft.MarkConsumed();
        var submission = new SealedNewGameSubmission
        {
            IsPersisted = true,
            SaveId = "boon-retry-already-persisted",
        };
        gameSession._active_save_id = submission.SaveId;
        int retryError = gameSession.CreateNewSaveFromDraft(
            "unused", "unused", "unused", draft, submission
        );
        _test.Eq(retryError, (int)Error.Ok, "相同封存submission的已持久化重试应返回成功。");
        _test.True(ReferenceEquals(sealedPayload, draft.Seal()), "重试不能替换或重抽封存draft。");
        _test.True(submission.Receipt == null, "已持久化的快速重试不得再次生成奇遇收据。");
    }

    private static int FindSelectedIndex(OptionButton button)
    {
        return Mathf.Clamp(button.Selected, 0, Math.Max(button.ItemCount - 1, 0));
    }

    private static Label FindBoonPreview(CharacterCreationWindow window)
    {
        return window.FindChild("StartingBoonPreviewLabel", true, false) as Label;
    }

    private static Dictionary<string, int> BuildRaw(int value)
    {
        var raw = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (StringName id in AttributeIds)
            raw[id.ToString()] = value;
        return raw;
    }

    private static Dictionary<string, int> CopyRaw(IReadOnlyDictionary<string, int> raw) =>
        new(raw, StringComparer.Ordinal);

    private static Dictionary<string, int> CopyRaw(IReadOnlyDictionary<StringName, int> raw)
    {
        var copy = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (KeyValuePair<StringName, int> item in raw)
            copy[item.Key.ToString()] = item.Value;
        return copy;
    }

    private void AssertRawEquals(
        IReadOnlyDictionary<string, int> actual,
        IReadOnlyDictionary<string, int> expected,
        string message
    )
    {
        foreach (StringName id in AttributeIds)
        {
            string key = id.ToString();
            _test.True(
                actual.TryGetValue(key, out int actualValue)
                    && expected.TryGetValue(key, out int expectedValue)
                    && actualValue == expectedValue,
                $"{message}（{key}）"
            );
        }
    }
}
