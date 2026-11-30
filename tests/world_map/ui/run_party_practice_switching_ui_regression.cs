using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_party_practice_switching_ui_regression : LifecycleTestSceneTree
{
    private const string SettlementId = "practice_village";
    private const string TempTestName = "party-practice-switching";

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
            CheckPracticeIconCatalogCompleteness();
            await CheckPracticeWorkbenchUiSignalsAndDisabledStates();
            await CheckPartyPracticeRuntimeRoundTripAndGates();

            if (
                DisplayServer.GetName() != "headless"
                && OS.GetEnvironment("MAGIC_PARTY_PRACTICE_CAPTURE_DIR").Length > 0
            )
            {
                await CaptureNativePracticeWorkbench();
            }
        }
        catch (Exception error)
        {
            _test.Fail($"Unhandled exception: {error}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Party practice switching UI regression"));
        }
    }

    private void CheckPracticeIconCatalogCompleteness()
    {
        _test.Eq(
            _content.Practice.Methods.Count,
            16,
            "修炼功法目录应包含全部 16 门功法。"
        );

        var methodIconIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (StringName methodId in _content.Practice.Methods.Keys)
        {
            bool hasSkill = _content.Skills.TryGetValue(methodId, out SkillDefinition skillDef);
            _test.True(hasSkill && skillDef != null, $"功法 {methodId} 应存在对应的 SkillDefinition。");
            if (!hasSkill || skillDef == null)
                continue;

            string iconId = skillDef.IconId.ToString();
            _test.True(
                !string.IsNullOrWhiteSpace(iconId),
                $"功法 {methodId} 的 SkillDefinition.IconId 应非空。"
            );
            if (methodId != new StringName("basic_meditation"))
            {
                _test.True(
                    !string.Equals(iconId, "basic_meditation", StringComparison.Ordinal),
                    $"功法 {methodId} 不得继续复用占位图标 basic_meditation（实际：{iconId}）。"
                );
            }
            _test.True(
                methodIconIds.Add(iconId),
                $"功法 {methodId} 的 IconId '{iconId}' 应在 16 门功法中保持唯一。"
            );
        }

        _test.Eq(methodIconIds.Count, 16, "16 门修炼功法应拥有 16 个互不相同的 IconId。");

        bool hasAuraActivation = _content.Skills.TryGetValue(
            new StringName("aura_activation"),
            out SkillDefinition auraActivationSkill
        );
        _test.True(
            hasAuraActivation && auraActivationSkill != null,
            "技能目录应包含 aura_activation。"
        );
        if (hasAuraActivation && auraActivationSkill != null)
        {
            string auraIconId = auraActivationSkill.IconId.ToString();
            _test.True(
                !string.IsNullOrWhiteSpace(auraIconId),
                "aura_activation 的 SkillDefinition.IconId 应非空。"
            );
            _test.True(
                !string.Equals(auraIconId, "basic_meditation", StringComparison.Ordinal),
                $"aura_activation 不得复用占位图标 basic_meditation（实际：{auraIconId}）。"
            );
            _test.True(
                !methodIconIds.Contains(auraIconId),
                $"aura_activation 的 IconId '{auraIconId}' 应与 16 门功法图标保持唯一。"
            );
        }
    }

    private async Task CheckPracticeWorkbenchUiSignalsAndDisabledStates()
    {
        PartyManagementWindow window = null;
        var manager = new CharacterManagementModule();
        try
        {
            PartyState party = BuildPracticeParty(_content);
            manager.setup(
                party,
                _content.Skills,
                _content.Professions,
                _content.Achievements,
                _content.Items,
                _content.Quests,
                _content.Traits,
                null,
                _content.IdentityCatalog,
                _content.GearSets
            );
            manager.ConfigurePractice(_content.Practice);

            PartyMemberState hero = party.GetMemberState("hero");
            ConfigureHeroPracticeFixture(hero, _content);

            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            window = PartyManagementWindowScene.Instantiate<PartyManagementWindow>();
            Root.AddChild(window);
            ConfigureWindowDefinitions(window, _content);

            const string disabledReason = "需身处安全据点内，方可切换主修功法或调整自由拓印槽。";
            var wildContext = new PartyPracticeManagementContext(false, "", "", disabledReason);
            window.ShowParty(
                PartyManagementViewBuilder.Capture(
                    party,
                    manager,
                    practiceManagement: wildContext
                ),
                "hero"
            );
            await Frames();

            var tabs = window.GetNode<TabContainer>("%DetailsTabs");
            tabs.CurrentTab = 1;
            await Frames();

            Control attrTab = tabs.GetTabControl(1);
            Control sectionRoot = FindControlByName(attrTab, "PracticeVisualSectionRoot");
            _test.True(sectionRoot != null, "属性页应渲染 PracticeVisualSectionRoot。");
            _test.True(
                FindControlByName(sectionRoot, "PracticeLocationBanner") != null,
                "修炼工作台应渲染据点状态横幅 PracticeLocationBanner。"
            );
            _test.True(
                FindControlByName(sectionRoot, "PracticeTrackCard_mp") != null
                    && FindControlByName(sectionRoot, "PracticeTrackCard_aura") != null,
                "修炼工作台应渲染冥想与斗气双轨卡片 PracticeTrackCard_mp / PracticeTrackCard_aura。"
            );
            _test.True(
                FindControlByName(sectionRoot, "PracticeMethodList_mp") != null
                    && FindControlByName(sectionRoot, "PracticeMethodList_aura") != null,
                "修炼工作台应渲染双轨已学功法列表 PracticeMethodList_mp / PracticeMethodList_aura。"
            );
            _test.True(
                FindControlByName(sectionRoot, "PracticeTrackHero_mp") != null
                    && FindControlByName(sectionRoot, "PracticeTrackHero_aura") != null,
                "双轨卡片应渲染主修头部区 PracticeTrackHero_mp / PracticeTrackHero_aura。"
            );
            foreach (string tileName in new[]
            {
                "PracticeStatTile_mp_capacity",
                "PracticeStatTile_mp_recovery",
                "PracticeStatTile_mp_work",
                "PracticeStatTile_aura_capacity",
                "PracticeStatTile_aura_recovery",
                "PracticeStatTile_aura_work",
            })
            {
                Control tile = FindControlByName(sectionRoot, tileName);
                _test.True(
                    tile != null && HasAnyNonEmptyLabel(tile),
                    $"修炼轨道卡片应渲染紧凑 KPI 指标砖 {tileName} 且包含非空文本。"
                );
            }

            AssertTrackIconFrame(sectionRoot, "PracticeTrackIcon_mp");
            AssertTrackIconFrame(sectionRoot, "PracticeTrackIcon_aura");

            string[] expectedMethodRows =
            {
                "PracticeMethodRow_mp_basic_meditation",
                "PracticeMethodRow_mp_meditation_deep_reservoir",
                "PracticeMethodRow_mp_meditation_boundless_vault",
                "PracticeMethodRow_aura_basic_cultivation",
                "PracticeMethodRow_aura_cultivation_tempered_breath",
                "PracticeMethodRow_aura_cultivation_inner_furnace",
            };
            foreach (string rowName in expectedMethodRows)
            {
                Control row = FindControlByName(sectionRoot, rowName);
                _test.True(row != null, $"修炼工作台应渲染已学功法条目行 {rowName}。");
                if (row != null)
                {
                    _test.True(
                        ContainsLabelText(row, "主 ")
                            && ContainsLabelText(row, "功量")
                            && ContainsLabelText(row, "回复"),
                        $"功法条目行 {rowName} 应展示主修属性、功量与回复等关键信息。"
                    );
                    AssertNoEmptyVisibleLabels(row, rowName);
                }
            }

            (string IconNodeName, string MethodId)[] expectedMethodIcons =
            {
                ("PracticeMethodIcon_mp_basic_meditation", "basic_meditation"),
                ("PracticeMethodIcon_mp_meditation_deep_reservoir", "meditation_deep_reservoir"),
                ("PracticeMethodIcon_mp_meditation_boundless_vault", "meditation_boundless_vault"),
                ("PracticeMethodIcon_aura_basic_cultivation", "basic_cultivation"),
                ("PracticeMethodIcon_aura_cultivation_tempered_breath", "cultivation_tempered_breath"),
                ("PracticeMethodIcon_aura_cultivation_inner_furnace", "cultivation_inner_furnace"),
            };
            var methodTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            var distinctTextureKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string iconNodeName, string methodId) in expectedMethodIcons)
            {
                Texture2D iconTexture = GetIconTexture(sectionRoot, iconNodeName);
                _test.True(
                    iconTexture != null,
                    $"已学功法图标框 {iconNodeName} 应包含非空 TextureRect.Texture。"
                );
                if (iconTexture != null)
                {
                    methodTextures[methodId] = iconTexture;
                    string key = GetTextureKey(iconTexture);
                    _test.True(
                        distinctTextureKeys.Add(key),
                        $"功法 {methodId} 的图标纹理应与其他功法区分，不得共享同一占位纹理（纹理：{key}）。"
                    );
                }
            }
            _test.Eq(
                distinctTextureKeys.Count,
                expectedMethodIcons.Length,
                "全部 6 门已学功法应解析到 6 个互不相同的 Texture2D 资源。"
            );

            Texture2D mpTrackTexBefore = GetIconTexture(sectionRoot, "PracticeTrackIcon_mp");
            Texture2D auraTrackTexBefore = GetIconTexture(sectionRoot, "PracticeTrackIcon_aura");
            if (mpTrackTexBefore != null && methodTextures.TryGetValue("basic_meditation", out Texture2D basicMedTex))
            {
                _test.Eq(
                    GetTextureKey(mpTrackTexBefore),
                    GetTextureKey(basicMedTex),
                    "换法前冥想主修图标 PracticeTrackIcon_mp 应与 basic_meditation 行图标一致。"
                );
            }
            if (auraTrackTexBefore != null && methodTextures.TryGetValue("basic_cultivation", out Texture2D basicCultTex))
            {
                _test.Eq(
                    GetTextureKey(auraTrackTexBefore),
                    GetTextureKey(basicCultTex),
                    "斗气主修图标 PracticeTrackIcon_aura 应与 basic_cultivation 行图标一致。"
                );
            }

            Button mpSwitchWild = FindButtonByName(
                sectionRoot,
                "PracticeSwitchButton_mp_meditation_deep_reservoir"
            );
            Button auraSwitchWild = FindButtonByName(
                sectionRoot,
                "PracticeSwitchButton_aura_cultivation_tempered_breath"
            );
            _test.True(
                mpSwitchWild != null && auraSwitchWild != null,
                "非主修已学功法应提供设为主修按钮。"
            );
            if (mpSwitchWild != null)
            {
                _test.True(mpSwitchWild.Disabled, "野外状态下冥想换法按钮应禁用。");
                _test.True(
                    mpSwitchWild.TooltipText.Contains("安全据点", StringComparison.Ordinal),
                    $"野外状态下冥想换法按钮 Tooltip 应包含禁用原因（实际：{mpSwitchWild.TooltipText}）。"
                );
            }
            if (auraSwitchWild != null)
            {
                _test.True(auraSwitchWild.Disabled, "野外状态下斗气换法按钮应禁用。");
                _test.True(
                    auraSwitchWild.TooltipText.Contains("安全据点", StringComparison.Ordinal),
                    $"野外状态下斗气换法按钮 Tooltip 应包含禁用原因（实际：{auraSwitchWild.TooltipText}）。"
                );
            }

            _test.True(
                FindControlByName(sectionRoot, "PracticeComprehendedFooter") != null
                    && FindControlByName(sectionRoot, "PracticeComprehendedAffixFlow") != null
                    && FindControlByName(sectionRoot, "PracticeComprehendedAffix_af_gentle_slope") != null
                    && FindControlByName(sectionRoot, "PracticeComprehendedAffix_af_mind_reserve") != null
                    && FindControlByName(sectionRoot, "PracticeComprehendedAffix_af_root_stance") != null,
                "底部个人已领悟词条库应展示 af_gentle_slope / af_mind_reserve / af_root_stance 词条胶囊。"
            );

            // Switch to safe settlement context
            var safeContext = new PartyPracticeManagementContext(
                true,
                SettlementId,
                "修炼村",
                ""
            );
            window.SetPartyView(
                PartyManagementViewBuilder.Capture(
                    party,
                    manager,
                    practiceManagement: safeContext
                )
            );
            await Frames();

            sectionRoot = FindControlByName(attrTab, "PracticeVisualSectionRoot");
            Button mpSwitchSafe = FindButtonByName(
                sectionRoot,
                "PracticeSwitchButton_mp_meditation_deep_reservoir"
            );
            _test.True(
                mpSwitchSafe != null && !mpSwitchSafe.Disabled,
                "安全据点状态下 PracticeSwitchButton_mp_meditation_deep_reservoir 应可点击。"
            );

            int switchSignalCount = 0;
            StringName switchMemberId = "";
            StringName switchTrackId = "";
            StringName switchMethodId = "";
            window.practice_method_switch_requested += (memberId, trackId, targetMethodId) =>
            {
                switchSignalCount++;
                switchMemberId = memberId;
                switchTrackId = trackId;
                switchMethodId = targetMethodId;
            };
            mpSwitchSafe?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);

            _test.Eq(switchSignalCount, 1, "点击设为主修按钮应延迟发射一次 practice_method_switch_requested。");
            _test.Eq(switchMemberId, new StringName("hero"), "换法信号应携带成员 ID hero。");
            _test.Eq(switchTrackId, new StringName("meditation"), "换法信号应携带轨道 ID meditation。");
            _test.Eq(
                switchMethodId,
                new StringName("meditation_deep_reservoir"),
                "换法信号应携带目标功法 ID meditation_deep_reservoir。"
            );

            // Switch active meditation method to Lv.3 meditation_deep_reservoir (unlocks free slot 2, slotIndex=1)
            hero.progression.PracticeState.Mp.ActiveMethodId = "meditation_deep_reservoir";
            window.SetPartyView(
                PartyManagementViewBuilder.Capture(
                    party,
                    manager,
                    practiceManagement: safeContext
                )
            );
            await Frames();

            sectionRoot = FindControlByName(attrTab, "PracticeVisualSectionRoot");
            Texture2D mpTrackTexAfter = GetIconTexture(sectionRoot, "PracticeTrackIcon_mp");
            Texture2D deepReservoirTexAfter = GetIconTexture(
                sectionRoot,
                "PracticeMethodIcon_mp_meditation_deep_reservoir"
            );
            Texture2D basicMedTexAfter = GetIconTexture(
                sectionRoot,
                "PracticeMethodIcon_mp_basic_meditation"
            );
            _test.True(
                mpTrackTexAfter != null && deepReservoirTexAfter != null && basicMedTexAfter != null,
                "切换冥想主修后 PracticeTrackIcon_mp 与相关功法行图标均应保持有效纹理。"
            );
            if (mpTrackTexAfter != null && deepReservoirTexAfter != null && basicMedTexAfter != null)
            {
                _test.Eq(
                    GetTextureKey(mpTrackTexAfter),
                    GetTextureKey(deepReservoirTexAfter),
                    "切换为深池冥想法后，PracticeTrackIcon_mp 图标应同步切换为 meditation_deep_reservoir 纹理。"
                );
                _test.True(
                    !string.Equals(
                        GetTextureKey(mpTrackTexAfter),
                        GetTextureKey(basicMedTexAfter),
                        StringComparison.Ordinal
                    ),
                    "切换为深池冥想法后，PracticeTrackIcon_mp 图标不得再停留在 basic_meditation 纹理。"
                );
            }
            _test.True(
                FindControlByName(sectionRoot, "PracticeSlots_mp") != null
                    && FindControlByName(sectionRoot, "PracticeSlotCard_mp_1") != null,
                "切换为 Lv.3 渊池冥想法后应渲染冥想槽位区与自由槽 2 卡片 PracticeSlotCard_mp_1。"
            );
            OptionButton slotOption = FindOptionButtonByName(sectionRoot, "PracticeSlotOption_mp_1");
            _test.True(
                slotOption != null && !slotOption.Disabled,
                "安全据点下已解锁的自由槽 2 下拉框 PracticeSlotOption_mp_1 应存在且启用。"
            );
            int gentleSlopeIndex = FindOptionIndexByMetadata(slotOption, "af_gentle_slope");
            _test.True(
                gentleSlopeIndex >= 0,
                "PracticeSlotOption_mp_1 选项列表应包含已领悟同轨词条 af_gentle_slope。"
            );

            int slotSignalCount = 0;
            StringName slotMemberId = "";
            StringName slotSkillId = "";
            int slotIndexReceived = -1;
            StringName slotAffixId = "";
            window.practice_slot_configure_requested += (memberId, skillId, slotIndex, affixId) =>
            {
                slotSignalCount++;
                slotMemberId = memberId;
                slotSkillId = skillId;
                slotIndexReceived = slotIndex;
                slotAffixId = affixId;
            };
            if (slotOption != null && gentleSlopeIndex >= 0)
            {
                slotOption.Select(gentleSlopeIndex);
                slotOption.EmitSignal(OptionButton.SignalName.ItemSelected, gentleSlopeIndex);
                await Frames(2);
            }

            _test.Eq(slotSignalCount, 1, "选择自由槽拓印词条应延迟发射一次 practice_slot_configure_requested。");
            _test.Eq(slotMemberId, new StringName("hero"), "拓印信号应携带成员 ID hero。");
            _test.Eq(
                slotSkillId,
                new StringName("meditation_deep_reservoir"),
                "拓印信号应携带功法 ID meditation_deep_reservoir。"
            );
            _test.Eq(slotIndexReceived, 1, "拓印信号应携带自由槽 2 索引 1。");
            _test.Eq(slotAffixId, new StringName("af_gentle_slope"), "拓印信号应携带词条 ID af_gentle_slope。");

            // Feedback banner + hidden text mirror parity
            window.SetPracticeFeedback("测试换法成功反馈", isError: false);
            await Frames(1);
            sectionRoot = FindControlByName(attrTab, "PracticeVisualSectionRoot");
            Control feedbackBanner = FindControlByName(sectionRoot, "PracticeFeedbackBanner");
            _test.True(
                feedbackBanner != null
                    && feedbackBanner.IsVisibleInTree()
                    && ContainsLabelText(feedbackBanner, "测试换法成功反馈"),
                "调用 SetPracticeFeedback 后应渲染并显示 PracticeFeedbackBanner 及反馈文案。"
            );
            _test.True(
                window.attributes_label.Text.Contains("修炼（六维容器与拓印词条）：", StringComparison.Ordinal),
                "隐藏文本镜像 attributes_label.Text 应保留既有修炼段落标题。"
            );
        }
        finally
        {
            await DisposeNode(window);
            manager.Dispose();
        }
    }

    private async Task CheckPartyPracticeRuntimeRoundTripAndGates()
    {
        Fixture fixture = await CreateRuntimeFixture();
        try
        {
            GameRuntimeFacade runtime = fixture.Runtime;
            PartyMemberState hero = runtime.GetPartyState().GetMemberState("hero");
            ConfigureHeroPracticeFixture(hero, _content);
            _test.Eq(
                runtime.FlushCanonicalRuntimeState("party_practice_runtime_baseline"),
                (int)Error.Ok,
                "运行时基线持久化应成功。"
            );

            // 1. Inside safe settlement with Party modal open
            PartyPracticeManagementContext safeCtx = runtime.CapturePartyPracticeManagementContext();
            _test.True(safeCtx.CanManage, "身处安全据点内时 CapturePartyPracticeManagementContext.CanManage 应为 true。");
            _test.Eq(
                safeCtx.SettlementId,
                new StringName(SettlementId),
                "安全据点上下文应指向当前脚下据点 practice_village。"
            );

            RuntimeCommandResult switchResult = runtime.CommandPartySwitchPracticeMethodTyped(
                "hero",
                PracticeGrowthResource.Mp,
                "meditation_deep_reservoir"
            );
            _test.True(switchResult.Ok, $"人物管理换法命令在安全据点应成功：{switchResult.Message}");
            hero = runtime.GetPartyState().GetMemberState("hero");
            _test.Eq(
                hero.progression.PracticeState.Mp.ActiveMethodId,
                new StringName("meditation_deep_reservoir"),
                "换法后冥想主修功法应切换为 meditation_deep_reservoir。"
            );
            _test.Eq(
                hero.progression.PracticeState.Mp.AttunementRemainingSteps,
                3,
                "人族切换主修后经脉调息步数应为 3 步。"
            );

            RuntimeCommandResult imprintResult = runtime.CommandPartyConfigurePracticeSlotTyped(
                "hero",
                "meditation_deep_reservoir",
                1,
                "af_gentle_slope"
            );
            _test.True(imprintResult.Ok, $"人物管理自由槽拓印命令在安全据点应成功：{imprintResult.Message}");
            hero = runtime.GetPartyState().GetMemberState("hero");
            _test.Eq(
                hero.progression.PracticeState.MethodStates["meditation_deep_reservoir"].GetCustomSlotAffix(1),
                new StringName("af_gentle_slope"),
                "自由槽 2 应写入拓印词条 af_gentle_slope。"
            );

            RuntimeCommandResult restoreResult = runtime.CommandPartyConfigurePracticeSlotTyped(
                "hero",
                "meditation_deep_reservoir",
                1,
                ""
            );
            _test.True(restoreResult.Ok, $"传入空词条恢复功法原配应成功：{restoreResult.Message}");
            hero = runtime.GetPartyState().GetMemberState("hero");
            _test.Eq(
                hero.progression.PracticeState.MethodStates["meditation_deep_reservoir"].GetCustomSlotAffix(1),
                new StringName(""),
                "恢复原配后自由槽 2 自定义词条应清空。"
            );

            // 2. Outside settlement in the wild (3, 3)
            runtime.SetPlayerCoord(new Vector2I(3, 3));
            PartyPracticeManagementContext wildCtx = runtime.CapturePartyPracticeManagementContext();
            _test.False(wildCtx.CanManage, "移出据点至野外 (3, 3) 后 CanManage 应为 false。");
            string beforeWild = RuntimeState(runtime);
            RuntimeCommandResult wildRejected = runtime.CommandPartySwitchPracticeMethodTyped(
                "hero",
                PracticeGrowthResource.Mp,
                "basic_meditation"
            );
            _test.False(wildRejected.Ok, "野外状态下调用人物管理换法命令应被拒绝。");
            _test.Eq(RuntimeState(runtime), beforeWild, "野外拒绝换法后不得改写任何队伍或世界状态。");

            // 3. Persistence failure rollback inside settlement
            runtime.SetPlayerCoord(Vector2I.Zero);
            string beforeFail = RuntimeState(runtime);
            string diskBeforeFail = DiskPayload(fixture.Session);
            fixture.Session.fail_payload_write = true;
            RuntimeCommandResult failResult = runtime.CommandPartySwitchPracticeMethodTyped(
                "hero",
                PracticeGrowthResource.Mp,
                "basic_meditation"
            );
            _test.False(failResult.Ok, "持久化失败时换法命令不得返回成功。");
            _test.Eq(
                failResult.Code,
                RuntimeCommandCode.PersistenceFailure,
                "持久化失败应返回类型化错误码 RuntimeCommandCode.PersistenceFailure。"
            );
            _test.Eq(RuntimeState(runtime), beforeFail, "持久化失败后应完整回滚内存队伍与世界状态。");
            _test.Eq(DiskPayload(fixture.Session), diskBeforeFail, "持久化失败后磁盘存档内容应保持不变。");
        }
        finally
        {
            fixture.Session.fail_payload_write = false;
            await DisposeRuntimeFixture(fixture);
        }
    }

    private async Task CaptureNativePracticeWorkbench()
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
                "Native party practice capture requires isolated test user data."
            );
        }

        string captureDir = OS.GetEnvironment("MAGIC_PARTY_PRACTICE_CAPTURE_DIR");
        System.IO.Directory.CreateDirectory(captureDir);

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

            PartyState party = world._runtime.GetPartyState();
            PartyMemberState hero = party.GetMemberState(party.leader_member_id);
            _test.True(hero != null, "隔离世界场景应存在主角成员。");
            if (hero == null)
                return;

            // Ensure player stands on a visible safe settlement
            if (!world._runtime.CapturePartyPracticeManagementContext().CanManage)
            {
                WorldRuntimeData worldData = world._runtime_proxy.GetWorldRuntimeData();
                WorldMapSettlementRecordData targetSettlement = worldData?.Settlements.FirstOrDefault();
                _test.True(targetSettlement != null, "测试世界应至少包含一个可用安全据点。");
                if (targetSettlement != null)
                {
                    world._runtime.SetPlayerCoord(targetSettlement.Origin);
                    StringName factionId = world._runtime_proxy.GetPlayerFactionId();
                    world._runtime._fog_system.RebuildVisibilityForFaction(
                        factionId,
                        new[]
                        {
                            new VisionSourceData(
                                hero.member_id.ToString(),
                                targetSettlement.Origin,
                                8,
                                factionId
                            ),
                        }
                    );
                    world.RenderFromRuntime(true);
                    await Frames(2);
                }
            }
            _test.True(
                world._runtime.CapturePartyPracticeManagementContext().CanManage,
                "原生截图前玩家应处于可见安全据点内。"
            );

            // Seed multi-method + comprehended affixes on isolated runtime hero
            ConfigureHeroPracticeFixture(hero, _content);
            _test.Eq(
                world._runtime.FlushCanonicalRuntimeState("native_party_practice_capture_setup"),
                (int)Error.Ok,
                "原生截图前应成功同步隔离存档状态。"
            );

            // 1. 720p before switch
            Root.Size = new Vector2I(1280, 720);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            await Frames(8);

            await input.ClickAsync(world.party_button);
            await wait.UntilAsync(
                () => world.party_management_window.Visible,
                60,
                "大地图打开人物管理窗口"
            );

            PartyManagementWindow window = world.party_management_window;
            var tabs = window.GetNode<TabContainer>("%DetailsTabs");
            Rect2 attrTabRect = await RevealTabWithPointer(tabs.GetTabBar(), 1, input);
            await input.ClickAtAsync(tabs.GetTabBar(), attrTabRect.GetCenter());
            await Frames(4);
            _test.Eq(tabs.CurrentTab, 1, "原生指针应切入 Tab 1 属性页。");

            var attrScroll = (ScrollContainer)tabs.GetTabControl(1);
            Control sectionRoot = FindControlByName(attrScroll, "PracticeVisualSectionRoot");
            _test.True(sectionRoot != null, "原生属性页应存在 PracticeVisualSectionRoot。");
            ScrollControlToTop(attrScroll, sectionRoot, topPadding: 8);
            await Frames(4);

            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(captureDir, "practice-before-switch-720.png"),
                new Vector2I(1280, 720),
                "保存 720p 换法前修炼工作台截图"
            );

            // 2. 4K before switch
            Root.Size = new Vector2I(3840, 2160);
            Root.ContentScaleSize = new Vector2I(1920, 1080);
            await Frames(10);

            sectionRoot = FindControlByName(attrScroll, "PracticeVisualSectionRoot");
            ScrollControlToTop(attrScroll, sectionRoot, topPadding: 8);
            await Frames(4);

            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(captureDir, "practice-before-switch-2160.png"),
                new Vector2I(3840, 2160),
                "保存 4K 换法前修炼工作台截图"
            );

            // 3. Real pointer click to switch meditation active method in 4K
            Button switchBtn = FindButtonByName(
                sectionRoot,
                "PracticeSwitchButton_mp_meditation_deep_reservoir"
            );
            _test.True(
                switchBtn != null && !switchBtn.Disabled,
                "4K 原生窗口中应存在可点击的 PracticeSwitchButton_mp_meditation_deep_reservoir。"
            );
            if (switchBtn != null)
            {
                attrScroll.EnsureControlVisible(switchBtn);
                await Frames(4);
                await input.ClickAsync(switchBtn);
                await wait.UntilAsync(
                    () =>
                        world._runtime.GetPartyState()
                            .GetMemberState(party.leader_member_id)
                            ?.progression.PracticeState.Mp.ActiveMethodId
                        == new StringName("meditation_deep_reservoir"),
                    60,
                    "点击设为主修后等待冥想主修切换为 meditation_deep_reservoir"
                );
                await Frames(4);
            }

            hero = world._runtime.GetPartyState().GetMemberState(party.leader_member_id);
            _test.Eq(
                hero.progression.PracticeState.Mp.ActiveMethodId,
                new StringName("meditation_deep_reservoir"),
                "4K 真实点击后冥想主修应切换为 meditation_deep_reservoir。"
            );
            sectionRoot = FindControlByName(attrScroll, "PracticeVisualSectionRoot");
            Texture2D nativeMpTrackTex = GetIconTexture(sectionRoot, "PracticeTrackIcon_mp");
            Texture2D nativeDeepTex = GetIconTexture(
                sectionRoot,
                "PracticeMethodIcon_mp_meditation_deep_reservoir"
            );
            Texture2D nativeBasicMedTex = GetIconTexture(
                sectionRoot,
                "PracticeMethodIcon_mp_basic_meditation"
            );
            _test.True(
                nativeMpTrackTex != null && nativeDeepTex != null && nativeBasicMedTex != null,
                "4K 真实换法后 PracticeTrackIcon_mp 与冥想行图标应具有有效 Texture2D。"
            );
            if (nativeMpTrackTex != null && nativeDeepTex != null && nativeBasicMedTex != null)
            {
                _test.Eq(
                    GetTextureKey(nativeMpTrackTex),
                    GetTextureKey(nativeDeepTex),
                    "4K 真实换法后 PracticeTrackIcon_mp 纹理应切换为 meditation_deep_reservoir。"
                );
                _test.True(
                    !string.Equals(
                        GetTextureKey(nativeMpTrackTex),
                        GetTextureKey(nativeBasicMedTex),
                        StringComparison.Ordinal
                    ),
                    "4K 真实换法后 PracticeTrackIcon_mp 纹理应与 basic_meditation 不同。"
                );
            }
            Control feedbackBanner = FindControlByName(sectionRoot, "PracticeFeedbackBanner");
            _test.True(
                feedbackBanner != null && feedbackBanner.IsVisibleInTree(),
                "4K 真实换法后 PracticeFeedbackBanner 应可见。"
            );
            ScrollControlToTop(attrScroll, sectionRoot, topPadding: 8);
            await Frames(4);

            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(captureDir, "practice-after-switch-2160.png"),
                new Vector2I(3840, 2160),
                "保存 4K 换法后修炼工作台截图"
            );

            // 4. Real free slot imprint in 4K
            OptionButton slotOption = FindOptionButtonByName(sectionRoot, "PracticeSlotOption_mp_1");
            _test.True(
                slotOption != null && !slotOption.Disabled,
                "换法后自由槽 2 下拉框 PracticeSlotOption_mp_1 应存在且可操作。"
            );
            int gentleSlopeIdx = FindOptionIndexByMetadata(slotOption, "af_gentle_slope");
            _test.True(gentleSlopeIdx >= 0, "自由槽 2 选项中应存在 af_gentle_slope。");
            if (slotOption != null && gentleSlopeIdx >= 0)
            {
                attrScroll.EnsureControlVisible(slotOption);
                await Frames(3);
                slotOption.Select(gentleSlopeIdx);
                slotOption.EmitSignal(OptionButton.SignalName.ItemSelected, gentleSlopeIdx);
                await wait.UntilAsync(
                    () =>
                        world._runtime.GetPartyState()
                            .GetMemberState(party.leader_member_id)
                            ?.progression.PracticeState.MethodStates
                            .TryGetValue(new StringName("meditation_deep_reservoir"), out PracticeMethodState m) == true
                        && m.GetCustomSlotAffix(1) == new StringName("af_gentle_slope"),
                    60,
                    "等待自由槽 2 拓印覆写为 af_gentle_slope"
                );
                await Frames(4);
            }

            sectionRoot = FindControlByName(attrScroll, "PracticeVisualSectionRoot");
            Control slotCard = FindControlByName(sectionRoot, "PracticeSlotCard_mp_1");
            _test.True(
                slotCard != null && ContainsLabelText(slotCard, "拓印覆写"),
                "自由槽 2 拓印后 PracticeSlotCard_mp_1 应显示“拓印覆写”状态。"
            );
            Control comprehendedFooter = FindControlByName(sectionRoot, "PracticeComprehendedFooter");
            if (comprehendedFooter != null)
                ScrollControlToBottom(attrScroll, comprehendedFooter, bottomPadding: 12);
            else
                ScrollControlToTop(attrScroll, FindControlByName(sectionRoot, "PracticeSlots_mp") ?? sectionRoot, topPadding: 8);
            await Frames(4);

            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(captureDir, "practice-after-slot-imprint-2160.png"),
                new Vector2I(3840, 2160),
                "保存 4K 自由槽拓印后修炼工作台截图"
            );

            // 5. Switch back to 720p after switch & imprint
            Root.Size = new Vector2I(1280, 720);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            await Frames(10);

            sectionRoot = FindControlByName(attrScroll, "PracticeVisualSectionRoot");
            ScrollControlToTop(attrScroll, sectionRoot, topPadding: 8);
            await Frames(4);

            await CaptureViewportPng(
                world,
                System.IO.Path.Combine(captureDir, "practice-after-switch-720.png"),
                new Vector2I(1280, 720),
                "保存 720p 换法与拓印后修炼工作台截图"
            );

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

    private static PartyState BuildPracticeParty(ContentSnapshot content)
    {
        var party = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
            gold = 200,
        };
        party.SetMemberState(CreateHumanMember("hero", "修炼行者", content));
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
            ["strength"] = 12,
            ["agility"] = 11,
            ["constitution"] = 12,
            ["perception"] = 11,
            ["intelligence"] = 14,
            ["willpower"] = 13,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
        PartyMemberState member =
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                id,
                payload,
                content.IdentityCatalog
            );
        if (member == null)
            throw new InvalidOperationException($"Could not create human practice member '{id}'.");
        return member;
    }

    private static void ConfigureHeroPracticeFixture(
        PartyMemberState hero,
        ContentSnapshot content
    )
    {
        string[] methodIds =
        {
            "basic_meditation",
            "meditation_deep_reservoir",
            "meditation_boundless_vault",
            "basic_cultivation",
            "cultivation_tempered_breath",
            "cultivation_inner_furnace",
        };
        foreach (string skillId in methodIds)
        {
            hero.progression.SetSkillProgress(
                new UnitSkillProgress
                {
                    skill_id = skillId,
                    is_learned = true,
                    skill_level = 3,
                }
            );
            PracticeGrowthService.BindLearnedMethod(
                hero.progression,
                content.Skills[new StringName(skillId)]
            );
        }

        hero.progression.PracticeState.Mp.ActiveMethodId = "basic_meditation";
        hero.progression.PracticeState.Mp.AttunementRemainingSteps = 0;
        hero.progression.PracticeState.Aura.ActiveMethodId = "basic_cultivation";
        hero.progression.PracticeState.Aura.AttunementRemainingSteps = 0;
        hero.progression.PracticeState.ComprehendedAffixIds.Add("af_gentle_slope");
        hero.progression.PracticeState.ComprehendedAffixIds.Add("af_mind_reserve");
        hero.progression.PracticeState.ComprehendedAffixIds.Add("af_root_stance");
    }

    private async Task<Fixture> CreateRuntimeFixture()
    {
        var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(
            TempTestName,
            out string directory
        );
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        try
        {
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.Name = "PartyPracticeSwitchingSession";
            Root.AddChild(session);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            PartyState party = BuildPracticeParty(_content);
            using GDictionary world = BuildWorld();
            session.ConfigureRuntimeWorldForTests(
                "party-practice-test",
                "test",
                world,
                party,
                "runtime_test",
                "Party practice switching test",
                new Vector2I(8, 8),
                TestWorldGenerationDefinitionFactory.Load("test")
            );

            runtime = new GameRuntimeFacade
            {
                _generation_definition = session._generation_definition,
            };
            runtime.SetupForTestFixture(
                gameSession: session,
                partyState: party,
                playerCoord: Vector2I.Zero,
                selectedCoord: Vector2I.Zero,
                playerFactionId: "player",
                activeModalKind: RuntimeModalKind.Party
            );
            runtime._world_map_data_context.BindRootWorldData(world);

            GameContentCatalog catalog = session.GetContentCatalogTyped();
            runtime._world_map_data_context.ConfigureEncounterChallenges(
                new EncounterChallengeCatalog(
                    catalog.GetBattleEncounterDefinitions(),
                    catalog.GetEncounterRosterDefinitions(),
                    catalog.GetEnemyTemplateDefinitions()
                )
            );
            foreach (WildEncounterRosterDefinition roster in catalog.GetEncounterRosterDefinitions().Values)
                runtime.SetWildEncounterRosterDefinitionForTests(roster);
            foreach (BattleEncounterDefinition encounter in catalog.GetBattleEncounterDefinitions().Values)
                runtime.SetBattleEncounterDefinitionForTests(encounter);

            runtime._world_map_data_context.SyncActiveWorldContext(
                session._generation_definition,
                runtime._grid_system,
                Vector2I.Zero,
                Vector2I.Zero
            );
            runtime._fog_system.Setup(new Vector2I(8, 8));
            runtime._fog_system.RebuildVisibilityForFaction(
                "player",
                new[] { new VisionSourceData("party-practice-test", Vector2I.Zero, 8, "player") }
            );
            runtime._character_management.setup(
                party,
                _content.Skills,
                _content.Professions,
                _content.Achievements,
                _content.Items,
                _content.Quests,
                true,
                _content.Traits,
                session.AllocateEquipmentInstanceId,
                _content.IdentityCatalog,
                _content.GearSets
            );
            runtime._character_management.ConfigurePractice(_content.Practice);
            runtime._party_warehouse_service.Setup(
                party,
                _content.Items,
                session.AllocateEquipmentInstanceId
            );
            runtime._party_item_use_service.Setup(
                party,
                _content.Items,
                _content.Skills,
                runtime._party_warehouse_service,
                runtime._character_management
            );
            runtime._party_equipment_service.Setup(
                party,
                _content.Items,
                runtime._party_warehouse_service,
                session.AllocateEquipmentInstanceId
            );
            runtime._settlement_command_handler.SetupRuntime(runtime);
            runtime._warehouse_handler.Setup(runtime);
            runtime._quest_command_handler.Setup(runtime);
            runtime._reward_flow_handler.Setup(runtime);
            return new Fixture(runtime, session, directory);
        }
        catch
        {
            await DisposeRuntimeFixtureParts(runtime, session, directory, verifyClear: false);
            throw;
        }
    }

    private Task DisposeRuntimeFixture(Fixture fixture) =>
        DisposeRuntimeFixtureParts(fixture.Runtime, fixture.Session, fixture.Directory, verifyClear: true);

    private async Task DisposeRuntimeFixtureParts(
        GameRuntimeFacade runtime,
        GameSession session,
        string directory,
        bool verifyClear
    )
    {
        try
        {
            try
            {
                runtime?.Dispose();
            }
            finally
            {
                if (session != null)
                {
                    session.fail_payload_write = false;
                    try
                    {
                        int error = session.ClearPersistedGame();
                        if (verifyClear)
                            _test.Eq(error, (int)Error.Ok, "隔离运行时存档应清理成功。");
                    }
                    finally
                    {
                        if (session.IsInsideTree())
                        {
                            session.QueueFree();
                            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
                        }
                        else
                        {
                            session.Dispose();
                        }
                    }
                }
            }
        }
        finally
        {
            GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempTestName, directory);
        }
    }

    private static GDictionary BuildWorld() =>
        new()
        {
            ["map_seed"] = 1,
            ["world_step"] = 0,
            ["next_equipment_instance_serial"] = 1,
            ["active_submap_id"] = "",
            ["submap_return_stack"] = new GArray(),
            ["settlements"] = new GArray
            {
                BuildSettlement(SettlementId, Vector2I.Zero),
                BuildSettlement("other_village", new Vector2I(2, 0)),
            },
            ["world_events"] = new GArray(),
            ["encounter_anchors"] = new GArray(),
            ["resource_nodes"] = new GArray(),
            ["mounted_submaps"] = new GDictionary(),
            ["world_npcs"] = new GArray(),
            ["player_start_coord"] = Vector2I.Zero,
            ["player_start_settlement_id"] = SettlementId,
            ["player_start_settlement_name"] = "修炼村",
            ["fog_states"] = new GDictionary
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new GDictionary(),
            },
        };

    private static GDictionary BuildSettlement(string id, Vector2I origin) =>
        new()
        {
            ["entity_id"] = $"settlement_{id}",
            ["template_id"] = "template_practice",
            ["settlement_id"] = id,
            ["display_name"] = "修炼村",
            ["tier"] = 1,
            ["tier_name"] = "村镇",
            ["faction_id"] = "neutral",
            ["country_id"] = "",
            ["origin"] = origin,
            ["footprint_size"] = Vector2I.One,
            ["facilities"] = new GArray(),
            ["service_npcs"] = new GArray(),
            ["is_player_start"] = origin == Vector2I.Zero,
            ["available_services"] = new GArray
            {
                new GDictionary
                {
                    ["action_id"] = "service:rest_full",
                    ["facility_name"] = "旅店",
                    ["npc_name"] = "店主",
                    ["service_type"] = "整备",
                    ["interaction_script_id"] = "service_rest_full",
                },
            },
            ["settlement_state"] = new GDictionary
            {
                ["visited"] = true,
                ["reputation"] = 0,
                ["active_conditions"] = new GArray(),
                ["cooldowns"] = new GDictionary(),
                ["shop_states"] = new GDictionary(),
            },
        };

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

    private static OptionButton FindOptionButtonByName(Node root, string name) =>
        root?.FindChild(name, recursive: true, owned: false) as OptionButton;

    private static int FindOptionIndexByMetadata(OptionButton optionButton, string expectedMetadata)
    {
        if (optionButton == null)
            return -1;
        for (int i = 0; i < optionButton.ItemCount; i++)
        {
            Variant meta = optionButton.GetItemMetadata(i);
            string value = meta.VariantType switch
            {
                Variant.Type.String => meta.AsString(),
                Variant.Type.StringName => meta.AsStringName().ToString(),
                _ => "",
            };
            if (string.Equals(value, expectedMetadata, StringComparison.Ordinal))
                return i;
        }
        return -1;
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

    private static bool HasAnyNonEmptyLabel(Node root)
    {
        if (root == null)
            return false;
        if (root is Label label && !string.IsNullOrWhiteSpace(label.Text))
            return true;
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            if (HasAnyNonEmptyLabel(root.GetChild(i)))
                return true;
        }
        return false;
    }

    private void AssertNoEmptyVisibleLabels(Node root, string contextLabel)
    {
        if (root == null)
            return;
        if (root is Label label && label.Visible)
        {
            _test.True(
                !string.IsNullOrWhiteSpace(label.Text),
                $"{contextLabel} 不应存在空文本可见 Label（节点：{label.Name}）。"
            );
        }
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
            AssertNoEmptyVisibleLabels(root.GetChild(i), contextLabel);
    }

    private void AssertTrackIconFrame(Node sectionRoot, string iconNodeName)
    {
        Control iconFrame = FindControlByName(sectionRoot, iconNodeName);
        _test.True(iconFrame != null, $"修炼轨道卡片应渲染主修图标框 {iconNodeName}。");
        if (iconFrame == null)
            return;

        Vector2 minSize = iconFrame.CustomMinimumSize;
        _test.True(
            minSize.X >= 48f && minSize.X <= 64f && minSize.Y >= 48f && minSize.Y <= 64f,
            $"{iconNodeName} 的 CustomMinimumSize 应在 48..64 范围内（实际：{minSize}）。"
        );
        TextureRect rect = FindTextureRect(iconFrame);
        _test.True(
            rect != null && rect.Texture != null,
            $"{iconNodeName} 内部应包含非空 TextureRect.Texture（不得退化为文字占位符）。"
        );
    }

    private static TextureRect FindTextureRect(Node root)
    {
        if (root == null)
            return null;
        if (root is TextureRect rect)
            return rect;
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            TextureRect found = FindTextureRect(root.GetChild(i));
            if (found != null)
                return found;
        }
        return null;
    }

    private static Texture2D GetIconTexture(Node root, string iconNodeName)
    {
        Control frame = FindControlByName(root, iconNodeName);
        return FindTextureRect(frame)?.Texture;
    }

    private static string GetTextureKey(Texture2D texture)
    {
        if (texture == null)
            return "";
        return !string.IsNullOrEmpty(texture.ResourcePath)
            ? texture.ResourcePath
            : $"instance:{texture.GetInstanceId()}";
    }

    private static void ScrollControlToTop(
        ScrollContainer scroll,
        Control target,
        int topPadding = 8
    )
    {
        if (scroll == null || target == null)
            return;
        float deltaY = target.GetGlobalRect().Position.Y - scroll.GetGlobalRect().Position.Y;
        scroll.ScrollVertical = Math.Max(0, (int)Math.Round(scroll.ScrollVertical + deltaY - topPadding));
    }

    private static void ScrollControlToBottom(
        ScrollContainer scroll,
        Control target,
        int bottomPadding = 12
    )
    {
        if (scroll == null || target == null)
            return;
        float deltaY = target.GetGlobalRect().End.Y - scroll.GetGlobalRect().End.Y;
        scroll.ScrollVertical = Math.Max(0, (int)Math.Round(scroll.ScrollVertical + deltaY + bottomPadding));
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

    private static string RuntimeState(GameRuntimeFacade runtime) =>
        Canonical(
            new Dictionary<string, object>
            {
                ["party"] = runtime.GetPartyState().BuildSaveSnapshotPlain(),
                ["world"] = runtime._world_map_data_context.GetRootWorldDataSnapshotPlain(),
                ["player_coord"] = runtime.GetPlayerCoord(),
            }
        );

    private string DiskPayload(GameSession session)
    {
        int error = session.ReadSavePayload(
            session.GetActiveSavePath(),
            out Dictionary<string, object> payload,
            false
        );
        _test.Eq(error, (int)Error.Ok, "已提交的完整存档应可读取。");
        return Canonical(payload);
    }

    private static string Canonical(object value) => JsonSerializer.Serialize(Normalize(value));

    private static object Normalize(object value)
    {
        if (value is IReadOnlyDictionary<string, object> map)
        {
            var result = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> entry in map)
                result.Add(entry.Key, Normalize(entry.Value));
            return result;
        }
        if (value is Vector2I coord)
            return new[] { coord.X, coord.Y };
        if (value is StringName name)
            return name.ToString();
        if (value is IEnumerable list && value is not string)
        {
            var result = new List<object>();
            foreach (object entry in list)
                result.Add(Normalize(entry));
            return result;
        }
        return value;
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

    private sealed record Fixture(GameRuntimeFacade Runtime, GameSession Session, string Directory);
}
