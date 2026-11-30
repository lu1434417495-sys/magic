using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_party_professions_ui_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene PartyManagementWindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/party_management_window.tscn"
    );

    private readonly TestHarness _test = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            await CheckNewTriggeredProfessionsScenario();
            await CheckMixedOwnedAndTriggeredAndEmptySwitchingScenario();

            if (
                DisplayServer.GetName() != "headless"
                && OS.GetEnvironment("MAGIC_PROFESSIONS_CAPTURE_DIR").Length > 0
            )
            {
                await CaptureNativeProfessionsViews();
            }
        }
        catch (Exception error)
        {
            _test.Fail($"Unhandled exception: {error}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Party professions UI regression"));
        }
    }

    private async Task CheckNewTriggeredProfessionsScenario()
    {
        PartyManagementWindow window = null;
        using var manager = new CharacterManagementModule();
        try
        {
            PartyState party = BuildPartyWithReserve(_content);
            SetupManager(manager, party, _content);
            SeedNewTriggeredProfessions(manager, "hero");

            PartyManagementViewData view = PartyManagementViewBuilder.Capture(party, manager);
            PartyManagementMemberView heroView = view.Members["hero"];
            _test.True(heroView.PromotionOfferCount >= 2, "Lv.0 训练角色应存在至少 2 项可晋升提案。");
            _test.True(heroView.PromotionReadyProfessions.Count >= 2, "Capture 应投影出至少 2 个可就职新职业。");

            PartyPromotionReadyProfessionSnapshot warriorReady = heroView.PromotionReadyProfessions
                .FirstOrDefault(p => p.ProfessionId == new StringName("warrior"));
            PartyPromotionReadyProfessionSnapshot archerReady = heroView.PromotionReadyProfessions
                .FirstOrDefault(p => p.ProfessionId == new StringName("archer"));
            _test.True(warriorReady != null && archerReady != null, "Capture 应同时包含战士与弓箭手可晋升投影。");
            foreach (PartyPromotionReadyProfessionSnapshot ready in new[] { warriorReady, archerReady })
            {
                if (ready == null)
                    continue;
                _test.True(ready.IsNewProfessionUnlock, $"{ready.ProfessionId} 应标记为新职业解锁。");
                _test.Eq(ready.CurrentRank, 0, $"{ready.ProfessionId} 当前阶位应为 0。");
                _test.Eq(ready.TargetRank, 1, $"{ready.ProfessionId} 目标阶位应为 1。");
                _test.True(ready.TriggerOptions.Count > 0, $"{ready.ProfessionId} 应包含非空触发技能列表。");
                _test.True(ready.HitDieSides > 0, $"{ready.ProfessionId} 应包含有效职业生命骰。");
                _test.True(ready.RacialHitDieCount > 0 && ready.RacialHitDieSides > 0, $"{ready.ProfessionId} 应包含有效种族生命骰预览。");
            }

            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            window = PartyManagementWindowScene.Instantiate<PartyManagementWindow>();
            Root.AddChild(window);
            ConfigureWindowDefinitions(window, _content);
            window.ShowParty(view, "hero");
            await Frames();

            var tabs = window.GetNode<TabContainer>("%DetailsTabs");
            _test.Eq(tabs.GetTabTitle(3), "职业", "Tab 3 标题应保持为「职业」。");
            tabs.CurrentTab = 3;
            await Frames();

            Control heroBadgesRow = window.GetNodeOrNull<Control>("%HeroBadgesRow");
            _test.True(
                FindControlByName(heroBadgesRow, "HeroPromotionReadyBadge") != null,
                "存在可晋升职业时，%HeroBadgesRow 内应展示 HeroPromotionReadyBadge。"
            );

            Control tab3 = tabs.GetTabControl(3);
            Control summaryBanner = FindControlByName(tab3, "ProfessionSummaryBanner");
            _test.True(summaryBanner != null, "职业页顶部应渲染 ProfessionSummaryBanner。");
            Button bannerPromoteBtn = FindButtonByName(summaryBanner, "ProfessionBannerPromoteButton");
            _test.True(bannerPromoteBtn != null, "存在可晋升职业时，ProfessionSummaryBanner 内应渲染 ProfessionBannerPromoteButton。");

            Control readySection = FindControlByName(tab3, "PromotionReadySection");
            _test.True(readySection != null, "存在可晋升职业时应渲染 PromotionReadySection。");
            _test.True(
                FindControlByName(readySection, "PromotionReadyCard_warrior") != null
                    && FindControlByName(readySection, "PromotionReadyCard_archer") != null,
                "PromotionReadySection 应渲染战士与弓箭手可晋升卡片。"
            );
            _test.True(
                FindControlByName(readySection, "PromotionTriggerChip_warrior_warrior_guard") != null
                    && FindControlByName(readySection, "PromotionTriggerChip_archer_archer_aimed_shot") != null,
                "可晋升卡片应渲染对应的触发技能芯片。"
            );
            _test.True(
                FindControlByName(tab3, "OwnedProfessionsSection") != null,
                "职业页应渲染 OwnedProfessionsSection。"
            );
            _test.True(
                FindControlByName(tab3, "ProfessionEmptyStateCard") == null,
                "存在可晋升新职业时，不应退化显示 ProfessionEmptyStateCard。"
            );
            _test.False(window.promotion_button.Disabled, "存在可晋升职业时底部晋升按钮应启用。");

            string mirrorText = window.professions_label.Text;
            _test.True(
                mirrorText.Contains("当前可晋升职业", StringComparison.Ordinal)
                    && mirrorText.Contains("战士", StringComparison.Ordinal)
                    && mirrorText.Contains("弓箭手", StringComparison.Ordinal),
                "隐藏 professions_label 镜像文本应包含「当前可晋升职业」及触发职业名称。"
            );

            // Verify clicking PromotionReadyActionButton_warrior emits promotion_requested with hero ID.
            int signalCount = 0;
            StringName receivedMemberId = "";
            window.promotion_requested += memberId =>
            {
                signalCount++;
                receivedMemberId = memberId;
            };
            Button warriorActionBtn = FindButtonByName(readySection, "PromotionReadyActionButton_warrior");
            _test.True(warriorActionBtn != null, "战士可晋升卡片应包含 PromotionReadyActionButton_warrior。");
            warriorActionBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            _test.Eq(signalCount, 1, "点击 PromotionReadyActionButton_warrior 应发射一次 promotion_requested。");
            _test.Eq(receivedMemberId, new StringName("hero"), "promotion_requested 应携带当前选中成员 hero。");

            bannerPromoteBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            _test.Eq(signalCount, 2, "点击 ProfessionBannerPromoteButton 应发射一次 promotion_requested。");
            _test.Eq(receivedMemberId, new StringName("hero"), "横幅晋升按钮应携带当前选中成员 hero。");
        }
        finally
        {
            await DisposeNode(window);
        }
    }

    private async Task CheckMixedOwnedAndTriggeredAndEmptySwitchingScenario()
    {
        PartyManagementWindow window = null;
        using var manager = new CharacterManagementModule();
        try
        {
            PartyState party = BuildPartyWithReserve(_content);
            SetupManager(manager, party, _content);
            SeedMixedOwnedAndTriggeredProfessions(manager, "hero");

            PartyManagementViewData view = PartyManagementViewBuilder.Capture(party, manager);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            window = PartyManagementWindowScene.Instantiate<PartyManagementWindow>();
            Root.AddChild(window);
            ConfigureWindowDefinitions(window, _content);
            window.ShowParty(view, "hero");
            await Frames();

            var tabs = window.GetNode<TabContainer>("%DetailsTabs");
            tabs.CurrentTab = 3;
            await Frames();

            Control tab3 = tabs.GetTabControl(3);
            Control readySection = FindControlByName(tab3, "PromotionReadySection");
            Control ownedSection = FindControlByName(tab3, "OwnedProfessionsSection");
            _test.True(readySection != null && ownedSection != null, "混合场景应同时渲染可晋升区与已就职区。");

            // PromotionReadySection: Warrior (1 -> 2) and Archer (new 0 -> 1), NOT Mage.
            Control warriorReadyCard = FindControlByName(readySection, "PromotionReadyCard_warrior");
            Control archerReadyCard = FindControlByName(readySection, "PromotionReadyCard_archer");
            _test.True(warriorReadyCard != null, "混合场景 PromotionReadySection 应展示战士 1 阶 → 2 阶卡片。");
            _test.True(archerReadyCard != null, "混合场景 PromotionReadySection 应展示弓箭手新职业卡片。");
            _test.True(
                FindControlByName(readySection, "PromotionReadyCard_mage") == null,
                "未满足下一阶条件的法师不应出现在 PromotionReadySection。"
            );
            if (warriorReadyCard != null)
            {
                _test.True(
                    ContainsLabelText(warriorReadyCard, "1 阶 → 2 阶"),
                    "已就职战士的可晋升卡片应明确展示「1 阶 → 2 阶」。"
                );
            }
            if (archerReadyCard != null)
            {
                _test.True(
                    ContainsLabelText(archerReadyCard, "新职业"),
                    "未就职弓箭手的可晋升卡片应明确标注「新职业」。"
                );
            }

            // OwnedProfessionsSection: Warrior (ready for 2) + Mage (not ready for 2).
            Control warriorOwnedCard = FindControlByName(ownedSection, "ProfessionCard_warrior");
            _test.True(warriorOwnedCard != null, "已就职区应渲染 ProfessionCard_warrior。");
            _test.True(
                FindControlByName(warriorOwnedCard, "ProfessionRankBar_warrior") != null,
                "战士卡片应渲染阶位进度条 ProfessionRankBar_warrior。"
            );
            Button ownedWarriorPromoteBtn = FindButtonByName(warriorOwnedCard, "ProfessionOwnedPromoteButton_warrior");
            _test.True(
                ownedWarriorPromoteBtn != null,
                "已就职且满足下一阶条件的战士卡片应渲染 ProfessionOwnedPromoteButton_warrior。"
            );
            _test.True(
                FindControlByName(warriorOwnedCard, "ProfessionNextRankCard_warrior") != null,
                "战士卡片应渲染 ProfessionNextRankCard_warrior。"
            );
            _test.True(
                FindControlByName(warriorOwnedCard, "ProfessionHistoryCard_warrior") != null,
                "战士卡片应渲染晋升记录 ProfessionHistoryCard_warrior。"
            );
            if (warriorOwnedCard != null)
            {
                _test.True(
                    ContainsLabelText(warriorOwnedCard, "百战筋骨"),
                    "战士 1 阶已就职卡片应展示生效职业特性「百战筋骨」。"
                );
            }

            Control mageOwnedCard = FindControlByName(ownedSection, "ProfessionCard_mage");
            _test.True(mageOwnedCard != null, "已就职区应渲染未达晋升条件的 ProfessionCard_mage。");
            _test.True(
                FindControlByName(mageOwnedCard, "ProfessionRankBar_mage") != null,
                "法师卡片应渲染 ProfessionRankBar_mage。"
            );
            _test.True(
                FindControlByName(mageOwnedCard, "ProfessionOwnedPromoteButton_mage") == null,
                "未达下一阶条件的法师卡片不应渲染 ProfessionOwnedPromoteButton_mage。"
            );
            Control mageNextRankCard = FindControlByName(mageOwnedCard, "ProfessionNextRankCard_mage");
            _test.True(
                mageNextRankCard != null && ContainsLabelText(mageNextRankCard, "下次晋升"),
                "未达下一阶条件的法师卡片应展示 ProfessionNextRankCard_mage 晋升条件进度。"
            );

            // Hidden mirror retains both ready block and owned history.
            _test.True(
                window.professions_label.Text.Contains("当前可晋升职业", StringComparison.Ordinal)
                    && window.professions_label.Text.Contains("晋升至 1 阶", StringComparison.Ordinal),
                "混合场景 professions_label 镜像应同时保留当前可晋升职业与晋升至 1 阶历史。"
            );

            // Owned promote button fires promotion_requested.
            int ownedPromoteCount = 0;
            StringName ownedPromoteMember = "";
            window.promotion_requested += memberId =>
            {
                ownedPromoteCount++;
                ownedPromoteMember = memberId;
            };
            ownedWarriorPromoteBtn?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            _test.Eq(ownedPromoteCount, 1, "点击 ProfessionOwnedPromoteButton_warrior 应发射一次 promotion_requested。");
            _test.Eq(ownedPromoteMember, new StringName("hero"), "已就职卡片晋升按钮应携带成员 ID hero。");

            // Layout enclosure (720p & 1080p) + MouseFilter hygiene on the rich mixed scenario.
            Control professionsVisualRoot = FindControlByName(tab3, "ProfessionsVisualRoot");
            _test.True(professionsVisualRoot != null, "Tab 3 内应存在 ProfessionsVisualRoot。");
            AssertMouseFilterHygiene(professionsVisualRoot, "ProfessionsVisualRoot");

            foreach (Vector2I logicalSize in new[] { new Vector2I(1280, 720), new Vector2I(1920, 1080) })
            {
                Root.ContentScaleSize = logicalSize;
                Root.Size = logicalSize;
                await Frames();
                _test.True(
                    new Rect2(Vector2.Zero, window.Size).Encloses(window.panel.GetGlobalRect()),
                    $"逻辑分辨率 {logicalSize.X}x{logicalSize.Y} 下人物管理面板不得撑出视口。"
                );
                _test.True(
                    window.panel.GetGlobalRect().Encloses(window.close_button.GetGlobalRect()),
                    $"逻辑分辨率 {logicalSize.X}x{logicalSize.Y} 下关闭按钮必须保持在面板可见区域内。"
                );
            }

            // Switch to untrained reserve member (0 professions, 0 ready offers).
            _test.True(window.SelectMember("reserve"), "应可切换至未训练的替补成员 reserve。");
            await Frames();

            Control heroBadgesRow = window.GetNodeOrNull<Control>("%HeroBadgesRow");
            _test.True(
                FindControlByName(heroBadgesRow, "HeroPromotionReadyBadge") == null,
                "切换至无晋升资格成员后，HeroPromotionReadyBadge 应移除。"
            );
            _test.True(
                FindControlByName(tab3, "PromotionReadySection") == null,
                "切换至无晋升资格成员后，PromotionReadySection 应不存在。"
            );
            _test.True(
                FindControlByName(tab3, "ProfessionBannerPromoteButton") == null,
                "切换至无晋升资格成员后，ProfessionBannerPromoteButton 应不存在。"
            );
            _test.True(
                FindControlByName(tab3, "ProfessionEmptyStateCard") != null,
                "切换至 0 职业且 0 可晋升成员后，应展示 ProfessionEmptyStateCard。"
            );
            _test.True(window.promotion_button.Disabled, "无晋升资格成员的底部晋升按钮应禁用。");
        }
        finally
        {
            await DisposeNode(window);
        }
    }

    private async Task CaptureNativeProfessionsViews()
    {
        string captureDir = OS.GetEnvironment("MAGIC_PROFESSIONS_CAPTURE_DIR");
        System.IO.Directory.CreateDirectory(captureDir);

        PartyManagementWindow window = null;
        using var manager = new CharacterManagementModule();
        var wait = new E2eWait(this);
        var input = new E2eInputDriver(this, wait);
        try
        {
            // Scenario 1: Lv.0 with triggered new professions at 1280x720
            PartyState party1 = BuildPartyWithReserve(_content);
            SetupManager(manager, party1, _content);
            SeedNewTriggeredProfessions(manager, "hero");

            Root.Size = new Vector2I(1280, 720);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            window = PartyManagementWindowScene.Instantiate<PartyManagementWindow>();
            Root.AddChild(window);
            ConfigureWindowDefinitions(window, _content);
            window.ShowParty(PartyManagementViewBuilder.Capture(party1, manager), "hero");
            await Frames(8);

            var tabs = window.GetNode<TabContainer>("%DetailsTabs");
            tabs.CurrentTab = 3;
            await Frames(6);

            await CaptureViewportPng(
                window,
                System.IO.Path.Combine(captureDir, "professions-new-triggered-720.png"),
                expectedHeight: 720,
                "保存 720p Lv.0 新职业触发截图"
            );

            // Scenario 2: Mixed owned + triggered next rank + new triggered second profession + features + history
            PartyState party2 = BuildPartyWithReserve(_content);
            SetupManager(manager, party2, _content);
            SeedMixedOwnedAndTriggeredProfessions(manager, "hero");
            window.SetPartyView(PartyManagementViewBuilder.Capture(party2, manager));
            window.SelectMember("hero");
            tabs.CurrentTab = 3;
            await Frames(6);

            var profScroll = (ScrollContainer)tabs.GetTabControl(3);
            profScroll.ScrollVertical = 0;
            await Frames(4);

            await CaptureViewportPng(
                window,
                System.IO.Path.Combine(captureDir, "professions-mixed-720.png"),
                expectedHeight: 720,
                "保存 720p 混合职业页截图"
            );

            // Real mouse wheel scroll on the Professions tab ScrollContainer
            for (int step = 0; step < 14; step++)
                await input.ClickAtAsync(profScroll, profScroll.Size * 0.5f, MouseButton.WheelDown);
            await Frames(4);
            _test.True(profScroll.ScrollVertical > 0, "720p 原生职业页应支持真实滚轮向下滚动。");

            await CaptureViewportPng(
                window,
                System.IO.Path.Combine(captureDir, "professions-mixed-720-scrolled.png"),
                expectedHeight: 720,
                "保存 720p 混合职业页滚动后截图"
            );

            // Native 4K (3840x2160) with 1920x1080 logical scale
            Root.Size = new Vector2I(3840, 2160);
            Root.ContentScaleSize = new Vector2I(1920, 1080);
            await Frames(10);
            profScroll.ScrollVertical = 0;
            await Frames(4);

            await CaptureViewportPng(
                window,
                System.IO.Path.Combine(captureDir, "professions-mixed-2160.png"),
                expectedHeight: 2160,
                "保存 4K 混合职业页截图"
            );
        }
        finally
        {
            await input.ReleaseAllAsync();
            await DisposeNode(window);
        }
    }

    private static PartyState BuildPartyWithReserve(ContentSnapshot content)
    {
        var party = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
            reserve_member_ids = new StringNameList { "reserve" },
        };
        party.SetMemberState(CreateHumanMember("hero", "晨曦剑士", content));
        party.SetMemberState(CreateHumanMember("reserve", "见习旅伴", content));
        return party;
    }

    private static PartyMemberState CreateHumanMember(
        string id,
        string displayName,
        ContentSnapshot content
    )
    {
        using var payload = new GDictionary
        {
            ["display_name"] = displayName,
            ["race_id"] = "human",
            ["subrace_id"] = "common_human",
            ["origin_id"] = "human_freeman",
            ["versatility_pick"] = "strength",
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = "human_age_profile",
            ["natural_age_stage_id"] = "young_adult",
            ["effective_age_stage_id"] = "young_adult",
            ["effective_age_stage_source_type"] = "",
            ["effective_age_stage_source_id"] = "",
            ["strength"] = 13,
            ["agility"] = 12,
            ["constitution"] = 12,
            ["perception"] = 11,
            ["intelligence"] = 13,
            ["willpower"] = 11,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
        return CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                id,
                payload,
                content.IdentityCatalog,
                creationWorldStep: 0
            )
            ?? throw new InvalidOperationException($"Failed to create human member fixture '{id}'.");
    }

    private static void SetupManager(
        CharacterManagementModule manager,
        PartyState party,
        ContentSnapshot content
    )
    {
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
        manager.ConfigurePractice(content.Practice);
    }

    private void SeedNewTriggeredProfessions(CharacterManagementModule manager, StringName memberId)
    {
        foreach (StringName skillId in new StringName[]
                 {
                     "warrior_guard",
                     "warrior_heavy_strike",
                     "warrior_backstep",
                     "archer_aimed_shot",
                     "archer_backstep_shot",
                 })
        {
            _test.True(manager.LearnSkill(memberId, skillId), $"应成功学习技能 {skillId}。");
        }
        manager.GrantBattleMastery(memberId, "warrior_guard", 100000);
        manager.GrantBattleMastery(memberId, "warrior_heavy_strike", 100000);
        manager.GrantBattleMastery(memberId, "archer_aimed_shot", 100000);
    }

    private void SeedMixedOwnedAndTriggeredProfessions(
        CharacterManagementModule manager,
        StringName memberId
    )
    {
        // 1. Learn warrior skills (3 melee books), train 2 triggers, promote warrior to Rank 1 -> 1 trigger remains for Warrior Rank 2!
        foreach (StringName skillId in new StringName[]
                 {
                     "warrior_guard",
                     "warrior_heavy_strike",
                     "warrior_backstep",
                 })
        {
            _test.True(manager.LearnSkill(memberId, skillId), $"应成功学习战士技能 {skillId}。");
        }
        manager.GrantBattleMastery(memberId, "warrior_guard", 100000);
        manager.GrantBattleMastery(memberId, "warrior_heavy_strike", 100000);

        PendingProfessionChoice warriorOffer = manager.GetPromotionOffers(memberId)
            .FirstOrDefault(offer => offer.CandidateProfessionIdsTyped.Contains(new StringName("warrior")));
        _test.True(warriorOffer?.DefaultSelection?.IsWellFormed == true, "应生成合法的战士 1 阶晋升提案。");
        if (warriorOffer?.DefaultSelection != null)
        {
            CharacterProgressionDelta warriorDelta = manager.PromoteProfession(
                memberId,
                "warrior",
                warriorOffer.DefaultSelection
            );
            _test.Eq(warriorDelta.PromotionFailure, PromotionFailureKind.None, "战士 1 阶正式晋升应成功。");
        }

        // 2. Learn mage skills (2 mage skills), train 1 trigger, promote mage to Rank 1 -> 0 mage triggers remain (owned non-ready profession!).
        foreach (StringName skillId in new StringName[] { "mage_arcane_missile", "mage_arcane_aegis" })
            _test.True(manager.LearnSkill(memberId, skillId), $"应成功学习法师技能 {skillId}。");
        manager.GrantBattleMastery(memberId, "mage_arcane_missile", 100000);

        PendingProfessionChoice mageOffer = manager.GetPromotionOffers(memberId)
            .FirstOrDefault(offer => offer.CandidateProfessionIdsTyped.Contains(new StringName("mage")));
        _test.True(mageOffer?.DefaultSelection?.IsWellFormed == true, "应生成合法的法师 1 阶晋升提案。");
        if (mageOffer?.DefaultSelection != null)
        {
            CharacterProgressionDelta mageDelta = manager.PromoteProfession(
                memberId,
                "mage",
                mageOffer.DefaultSelection
            );
            _test.Eq(mageDelta.PromotionFailure, PromotionFailureKind.None, "法师 1 阶正式晋升应成功。");
        }

        // 3. Learn archer skills (2 archer skills), train 1 trigger -> newly triggered Archer Rank 1!
        foreach (StringName skillId in new StringName[] { "archer_aimed_shot", "archer_backstep_shot" })
            _test.True(manager.LearnSkill(memberId, skillId), $"应成功学习弓箭手技能 {skillId}。");
        manager.GrantBattleMastery(memberId, "archer_aimed_shot", 100000);
    }

    private void AssertMouseFilterHygiene(Node root, string contextLabel)
    {
        if (root == null)
            return;
        if (root is Control control && control is not BaseButton)
        {
            _test.True(
                control.MouseFilter != Control.MouseFilterEnum.Stop,
                $"{contextLabel} 非交互节点 {control.Name} ({control.GetType().Name}) 不得使用 MouseFilter.Stop 拦截滚轮。"
            );
        }
        int childCount = root.GetChildCount();
        for (int i = 0; i < childCount; i++)
            AssertMouseFilterHygiene(root.GetChild(i), contextLabel);
    }

    private static void ConfigureWindowDefinitions(
        PartyManagementWindow window,
        ContentSnapshot content
    )
    {
        window.SetItemDefs(content.Items);
        window.SetAchievementDefs(content.Achievements);
        window.SetSkillDefinitions(content.Skills);
        window.SetProfessionDefs(content.Professions);
        window.SetTraitDefs(content.Traits);
        window.SetIdentityCatalog(content.IdentityCatalog);
        window.SetStartingBoonDefinitions(content.StartingBoons);
    }

    private static Control FindControlByName(Node root, string name) =>
        root?.FindChild(name, recursive: true, owned: false) as Control;

    private static Button FindButtonByName(Node root, string name) =>
        root?.FindChild(name, recursive: true, owned: false) as Button;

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

    private async Task CaptureViewportPng(
        Node viewportNode,
        string path,
        int expectedHeight,
        string label
    )
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image screenshot = viewportNode.GetViewport().GetTexture().GetImage();
        _test.Eq(screenshot.GetHeight(), expectedHeight, $"{label}：截图高度应为 {expectedHeight}。");
        _test.Eq(screenshot.SavePng(path), Error.Ok, $"{label}：应成功写出 PNG。");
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
