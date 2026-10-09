using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_orc_creation_window_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene CharacterCreationScene = GD.Load<PackedScene>(
        "res://scenes/ui/character_creation_window.tscn"
    );

    private static readonly StringName[] AttributeIds =
    {
        "strength", "agility", "constitution", "perception", "intelligence", "willpower",
    };

    private static readonly StringName[] OrcSubraceIds =
    {
        "rabbit_orc", "cat_orc", "wolf_orc", "fox_orc",
        "tiger_orc", "bear_orc", "bull_orc", "boar_orc",
    };

    private static readonly string[] OrcSubraceDisplayNames =
    {
        "兔人", "猫人", "狼人", "狐人", "虎人", "熊人", "牛人", "猪人",
    };

    private static readonly StringName[] HalfOrcSubraceIds =
    {
        "rabbit_half_orc", "cat_half_orc", "wolf_half_orc", "fox_half_orc",
        "tiger_half_orc", "bear_half_orc", "bull_half_orc", "boar_half_orc",
    };

    private static readonly Dictionary<StringName, int> BaseRoll = new()
    {
        ["strength"] = 8,
        ["agility"] = 10,
        ["constitution"] = 9,
        ["perception"] = 11,
        ["intelligence"] = 7,
        ["willpower"] = 12,
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            await CheckOrcCreationSurface();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Orc creation window regression"));
        }
    }

    private async Task CheckOrcCreationSurface()
    {
        CharacterCreationWindow window = CharacterCreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await Frames();
            GameContentCatalog content = Root.GetNode<GameSession>("GameSession").GetContentCatalogTyped();
            _test.True(content != null, "兽人建卡回归应取得正式 content catalog。");
            if (content == null)
                return;

            ProgressionIdentityCatalogData identity = content.GetProgressionIdentityCatalogTyped();
            _test.True(identity.RaceDefs.TryGetValue("orc", out RaceDefinition orc),
                "正式身份目录应包含可创建兽人种族。");
            if (orc == null)
                return;

            AssertOrcContentContract(identity, orc);
            window.SetContentCatalog(content);
            window.ShowWindow();
            window.name_input.Text = "兽人建卡验证";
            window._on_name_confirmed();
            foreach ((StringName attributeId, int value) in BaseRoll)
                window._rolled_attributes[attributeId] = value;
            window._enter_race_phase();
            await Frames(2);

            AssertRaceCardVisible(window, orc.DisplayName);
            window._select_race_card("orc");
            window._enter_race_phase();
            await Frames(2);
            _test.Eq(window._selected_subrace_id, new StringName("tiger_orc"),
                "切换到兽人时应选择正式默认虎裔兽人。");
            AssertSubraceOptions(window, identity, OrcSubraceIds);
            await CaptureSubraceSelection(window);

            for (int index = 0; index < OrcSubraceIds.Length; index++)
            {
                StringName subraceId = OrcSubraceIds[index];
                StringName halfOrcSubraceId = HalfOrcSubraceIds[index];
                await CheckOrcBranch(window, identity, subraceId, halfOrcSubraceId);
            }

            AssertHalfOrcSelectionIsNotPolluted(window, identity);
            await ConfirmValidOrcPayload(window, identity);
        }
        finally
        {
            window.QueueFree();
            await Frames();
        }
    }

    private void AssertOrcContentContract(
        ProgressionIdentityCatalogData identity,
        RaceDefinition orc
    )
    {
        _test.True(identity.RaceDefs.TryGetValue("half_orc", out RaceDefinition halfOrc),
            "兽人继承检查应取得正式半兽人定义。");
        _test.Eq(orc.DisplayName, "兽人", "兽人种族卡应使用已确认的玩家可见名称。");
        _test.Eq(orc.DefaultSubraceId, new StringName("tiger_orc"),
            "兽人默认亚种应为虎裔兽人。");
        _test.Eq(orc.HitDieSides, 10, "兽人应使用 d10 种族生命骰。");
        _test.Eq(orc.RacialGrowthProfileId, new StringName(""),
            "兽人不应配置 G 成长度档案。");
        if (halfOrc != null)
        {
            AssertSameIds(orc.TraitIds, halfOrc.TraitIds,
                "兽人父种族应继承半兽人已有 trait，不另造能力。");
            AssertSameGrants(orc.RacialGrantedSkills, halfOrc.RacialGrantedSkills, "orc");
        }
        _test.Eq(orc.SubraceIds.Count, OrcSubraceIds.Length,
            "兽人应发布八支正式亚种。");
        foreach (StringName expectedId in OrcSubraceIds)
            _test.True(ContainsId(orc.SubraceIds, expectedId),
                $"兽人正式定义应包含 {expectedId}。");

        _test.True(identity.AgeProfileDefs.TryGetValue("orc_age_profile", out AgeProfileDefinition age),
            "正式身份目录应包含兽人年龄档案。");
        if (age != null)
        {
            _test.Eq(age.RaceId, new StringName("orc"), "兽人年龄档案应归属兽人。");
            _test.Eq(age.AdultAge, 15, "兽人成年边界应为 15 岁。");
            _test.Eq(age.MiddleAge, 30, "兽人中年边界应为 30 岁。");
            _test.Eq(age.OldAge, 45, "兽人老年边界应为 45 岁。");
            _test.Eq(age.VenerableAge, 55, "兽人暮年边界应为 55 岁。");
            _test.Eq(age.MaxNaturalAge, 65, "兽人自然寿命上限应为 65 岁。");
            _test.Eq(age.CreationStageIds.Count, 1, "兽人建卡只应开放一个年龄阶段。");
            if (age.CreationStageIds.Count == 1)
                _test.Eq(age.CreationStageIds[0], new StringName("adult"),
                    "兽人建卡唯一年龄阶段应为成年。");
            _test.True(age.DefaultAgeByStage.TryGetValue("adult", out int creationAge)
                    && creationAge == 18,
                "兽人成年建卡年龄应固定为 18 岁。");
        }
    }

    private void AssertRaceCardVisible(CharacterCreationWindow window, string expectedName)
    {
        bool found = false;
        foreach (Node child in window.race_card_flow.GetChildren())
        {
            Button select = child.GetNodeOrNull<Button>("Select");
            if (select?.AccessibilityName == expectedName)
            {
                found = true;
                break;
            }
        }
        _test.True(found, "正式种族目录中的兽人应动态显示为可选择种族卡。");
    }

    private void AssertSubraceOptions(
        CharacterCreationWindow window,
        ProgressionIdentityCatalogData identity,
        IReadOnlyList<StringName> expectedIds
    )
    {
        _test.Eq(window.subrace_variant_button.ItemCount, expectedIds.Count,
            "兽人种族阶段应显示八支正式亚种。");
        for (int index = 0; index < expectedIds.Count; index++)
        {
            StringName expectedId = expectedIds[index];
            int optionIndex = FindOptionIndex(window.subrace_variant_button, expectedId);
            _test.True(optionIndex >= 0, $"兽人亚种下拉应包含正式 ID {expectedId}。");
            if (optionIndex < 0)
                continue;
            _test.Eq(window.subrace_variant_button.GetItemText(optionIndex),
                OrcSubraceDisplayNames[index],
                $"{expectedId} 应显示正式名称。");
            _test.Eq(identity.SubraceDefs[expectedId].DisplayName, OrcSubraceDisplayNames[index],
                $"{expectedId} 正式定义应保留已确认的玩家可见名称。");
        }
    }

    private async Task CheckOrcBranch(
        CharacterCreationWindow window,
        ProgressionIdentityCatalogData identity,
        StringName subraceId,
        StringName halfOrcSubraceId
    )
    {
        SubraceDefinition branch = identity.SubraceDefs[subraceId];
        SubraceDefinition inherited = identity.SubraceDefs[halfOrcSubraceId];
        _test.Eq(branch.ParentRaceId, new StringName("orc"),
            $"{subraceId} 应归属兽人而不是 UI 别名。");
        AssertSameIds(branch.TraitIds, inherited.TraitIds,
            $"{subraceId} 应继承对应半兽人分支的 trait。");
        AssertSameStrings(branch.RacialTraitSummary, inherited.RacialTraitSummary,
            $"{subraceId} 应继承对应半兽人分支的玩家摘要。");
        AssertSameGrants(branch.RacialGrantedSkills, inherited.RacialGrantedSkills, subraceId);

        int optionIndex = FindOptionIndex(window.subrace_variant_button, subraceId);
        _test.True(optionIndex >= 0, $"兽人亚种下拉应包含 {subraceId}。");
        if (optionIndex < 0)
            return;
        window._on_subrace_variant_selected(optionIndex);
        window._enter_age_phase();
        await Frames(2);

        using GDictionary identityPayload = window._build_selected_identity_payload();
        _test.True(identityPayload.Count > 0, $"{subraceId} 应生成有效身份 payload。");
        if (identityPayload.Count == 0)
            return;
        _test.Eq(window.age_stage_card_flow.GetChildCount(), 1,
            $"{subraceId} 建卡只应提供固定成年选项。");
        _test.Eq(ReadId(identityPayload, "race_id"), new StringName("orc"),
            $"{subraceId} 应提交真实兽人 race_id。");
        _test.Eq(ReadId(identityPayload, "subrace_id"), subraceId,
            $"{subraceId} 应提交真实 subrace_id。");
        _test.Eq(ReadInt(identityPayload, "age_years"), 18,
            $"{subraceId} 应固定从 18 岁开始。");
        _test.Eq(ReadId(identityPayload, "natural_age_stage_id"), new StringName("adult"),
            $"{subraceId} 的 18 岁应解析为成年阶段。");
        _test.False(window.age_preview_label.Text.Contains("种族成长度", StringComparison.Ordinal)
                || window.age_preview_label.Text.Contains("G ", StringComparison.Ordinal),
            $"{subraceId} 年龄页不应显示不存在的 G 成长度。");

        string racePreview = window._build_race_preview_text(identityPayload);
        foreach (string summaryLine in branch.RacialTraitSummary)
            _test.True(racePreview.Contains(summaryLine, StringComparison.Ordinal),
                $"{subraceId} 种族预览应显示继承摘要：{summaryLine}");
        AssertNoFabricatedActiveSkill(branch, racePreview, subraceId);

        window._enter_identity_options_phase();
        await Frames(2);
        foreach (string summaryLine in branch.RacialTraitSummary)
            _test.True(window.identity_options_label.Text.Contains(summaryLine, StringComparison.Ordinal),
                $"{subraceId} 最终摘要应显示继承摘要：{summaryLine}");
        _test.False(window.identity_options_label.Text.Contains("种族成长：", StringComparison.Ordinal)
                || window.identity_options_label.Text.Contains("G ", StringComparison.Ordinal),
            $"{subraceId} 最终摘要不应伪造 G 成长度。");

        using GDictionary creationPayload = BuildCreationPayload(identityPayload);
        PartyMemberState member =
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                $"orc_ui_{subraceId}", creationPayload, identity
            );
        _test.True(member != null, $"{subraceId} 的 UI 身份 payload 应被正式创建服务接受。");
        if (member != null)
        {
            var attributes = new AttributeService();
            attributes.SetupContext(CharacterCreationService.BuildCreationAttributeContext(member, identity));
            AttributeSnapshot snapshot = attributes.GetSnapshot();
            string attributePreview = window._build_attribute_preview_text();
            foreach (StringName attributeId in AttributeIds)
            {
                int rawValue = BaseRoll[attributeId];
                int finalValue = snapshot.GetValue(attributeId);
                string expectedLine = finalValue == rawValue
                    ? $"{CharacterAttributeDisplayText.GetLabel(attributeId)}：{rawValue}"
                    : $"{CharacterAttributeDisplayText.GetLabel(attributeId)}：{rawValue} -> {finalValue}";
                _test.True(attributePreview.Contains(expectedLine, StringComparison.Ordinal),
                    $"{subraceId} UI 属性预览应与正式创建属性一致：{attributeId}。");
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(attributeId), rawValue,
                    $"{subraceId} 正式创建不得把身份修正写回 raw roll：{attributeId}。");
                _test.Eq(window._rolled_attributes[attributeId], rawValue,
                    $"{subraceId} 预览不得修改窗口 raw roll：{attributeId}。");
            }
            _test.True(attributePreview.Contains(
                    $"生命上限：{snapshot.GetValue(AttributeService.HP_MAX)}",
                    StringComparison.Ordinal
                ),
                $"{subraceId} UI 生命预览应与正式创建属性一致。");
            _test.True(attributePreview.Contains(
                    $"行动点：{snapshot.GetValue(AttributeService.ACTION_POINTS)}",
                    StringComparison.Ordinal
                ),
                $"{subraceId} UI 行动点预览应与正式创建属性一致。");
            int moveCapacity = Mathf.Max(
                BattleUnitState.DefaultMovePointsPerTurn
                    + snapshot.GetValue(AttributeContentRules.MovePointCapacityBonus),
                0
            );
            _test.True(attributePreview.Contains($"移动点容量：{moveCapacity}", StringComparison.Ordinal),
                $"{subraceId} UI 移动容量预览应与正式创建属性一致。");
        }

        if (subraceId == (StringName)"rabbit_orc" || subraceId == (StringName)"bear_orc")
            await CaptureAttributePage(window, subraceId);
        window._enter_race_phase();
    }

    private void AssertNoFabricatedActiveSkill(
        SubraceDefinition branch,
        string racePreview,
        StringName subraceId
    )
    {
        bool isRabbit = subraceId == (StringName)"rabbit_orc";
        _test.Eq(branch.RacialGrantedSkills.Count, isRabbit ? 1 : 0,
            $"{subraceId} 不应获得对应半兽人分支之外的新主动技能。");
        if (isRabbit && branch.RacialGrantedSkills.Count == 1)
            _test.Eq(branch.RacialGrantedSkills[0].SkillId, new StringName("racial_rabbit_leap"),
                "兔裔兽人唯一出生主动技能应为蹬地跃。");
        if (!isRabbit)
            _test.False(racePreview.Contains("出生学会", StringComparison.Ordinal),
                $"{subraceId} 预览不应声称获得未配置的出生主动技能。");
    }

    private void AssertHalfOrcSelectionIsNotPolluted(
        CharacterCreationWindow window,
        ProgressionIdentityCatalogData identity
    )
    {
        window._select_race_card("half_orc");
        window._enter_race_phase();
        _test.Eq(window._selected_subrace_id, new StringName("rabbit_half_orc"),
            "切回半兽人应恢复其自身默认亚种。");
        _test.Eq(window.subrace_variant_button.ItemCount, HalfOrcSubraceIds.Length,
            "兽人选择不应改变半兽人的八支候选。");
        for (int index = 0; index < HalfOrcSubraceIds.Length; index++)
        {
            StringName halfOrcId = HalfOrcSubraceIds[index];
            int optionIndex = FindOptionIndex(window.subrace_variant_button, halfOrcId);
            _test.True(optionIndex >= 0,
                $"切回半兽人时下拉应包含 {halfOrcId}。");
            if (optionIndex < 0)
                continue;
            _test.Eq(window.subrace_variant_button.GetItemText(optionIndex),
                identity.SubraceDefs[halfOrcId].DisplayName,
                "切回半兽人时应恢复半兽人亚种名称。");
        }
        using GDictionary payload = window._build_selected_identity_payload();
        _test.Eq(ReadId(payload, "race_id"), new StringName("half_orc"),
            "切回半兽人后 payload 不应残留兽人 race_id。");
        _test.Eq(ReadId(payload, "subrace_id"), new StringName("rabbit_half_orc"),
            "切回半兽人后 payload 不应残留兽人 subrace_id。");
    }

    private async Task ConfirmValidOrcPayload(
        CharacterCreationWindow window,
        ProgressionIdentityCatalogData identity
    )
    {
        window._select_race_card("orc");
        window._enter_race_phase();
        await Frames(2);
        int rabbitIndex = FindOptionIndex(window.subrace_variant_button, "rabbit_orc");
        _test.True(rabbitIndex >= 0, "最终确认前应能重新选择兔裔兽人。");
        if (rabbitIndex < 0)
            return;
        window._on_subrace_variant_selected(rabbitIndex);
        window._enter_identity_options_phase();
        await Frames(2);

        GDictionary capturedPayload = null;
        window.character_confirmed += payload => capturedPayload = payload;
        window._on_confirm_pressed();
        _test.True(capturedPayload != null, "兽人最终确认应发出完整建卡 payload。");
        if (capturedPayload == null)
            return;
        _test.Eq(ReadId(capturedPayload, "race_id"), new StringName("orc"),
            "最终确认 payload 应保留兽人身份。");
        _test.Eq(ReadId(capturedPayload, "subrace_id"), new StringName("rabbit_orc"),
            "最终确认 payload 应保留已选兔裔分支。");
        foreach (StringName attributeId in AttributeIds)
            _test.Eq(ReadInt(capturedPayload, attributeId), BaseRoll[attributeId],
                $"最终确认 payload 应保留原始掷骰：{attributeId}。");
        PartyMemberState member =
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "orc_ui_final", capturedPayload, identity
            );
        _test.True(member != null, "兽人最终确认 payload 应被正式创建服务接受。");
    }

    private GDictionary BuildCreationPayload(GDictionary identityPayload)
    {
        var payload = new GDictionary
        {
            ["display_name"] = "Orc UI Probe",
            ["reroll_count"] = 0,
        };
        foreach ((StringName attributeId, int value) in BaseRoll)
            payload[attributeId] = value;
        foreach (Variant key in identityPayload.Keys)
            payload[key] = identityPayload[key];
        return payload;
    }

    private void AssertSameIds(
        IReadOnlyList<StringName> actual,
        IReadOnlyList<StringName> expected,
        string message
    )
    {
        _test.Eq(actual.Count, expected.Count, message);
        int count = Math.Min(actual.Count, expected.Count);
        for (int index = 0; index < count; index++)
            _test.Eq(actual[index], expected[index], message);
    }

    private void AssertSameStrings(
        IReadOnlyList<string> actual,
        IReadOnlyList<string> expected,
        string message
    )
    {
        _test.Eq(actual.Count, expected.Count, message);
        int count = Math.Min(actual.Count, expected.Count);
        for (int index = 0; index < count; index++)
            _test.Eq(actual[index], expected[index], message);
    }

    private void AssertSameGrants(
        IReadOnlyList<RacialGrantedSkillDefinition> actual,
        IReadOnlyList<RacialGrantedSkillDefinition> expected,
        StringName subraceId
    )
    {
        _test.Eq(actual.Count, expected.Count,
            $"{subraceId} 应继承对应半兽人分支的出生技能数量。");
        int count = Math.Min(actual.Count, expected.Count);
        for (int index = 0; index < count; index++)
        {
            _test.Eq(actual[index].SkillId, expected[index].SkillId,
                $"{subraceId} 应继承出生技能 ID。");
            _test.Eq(actual[index].MinimumSkillLevel, expected[index].MinimumSkillLevel,
                $"{subraceId} 应继承出生技能等级。");
            _test.Eq(actual[index].ChargeKind, expected[index].ChargeKind,
                $"{subraceId} 应继承出生技能使用方式。");
            _test.Eq(actual[index].Charges, expected[index].Charges,
                $"{subraceId} 应继承出生技能次数。");
        }
    }

    private async Task CaptureSubraceSelection(CharacterCreationWindow window)
    {
        string directory = OS.GetEnvironment("MAGIC_ORC_CREATION_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        ScrollContainer scroll = window.race_phase.GetNode<ScrollContainer>("BodyScroll");
        window.subrace_variant_button.GrabFocus();
        scroll.EnsureControlVisible(window.subrace_variant_button);
        await Frames(24);
        await SaveCapture(window, directory, "orc-creation-subrace-selection");
    }

    private async Task CaptureAttributePage(CharacterCreationWindow window, StringName subraceId)
    {
        string directory = OS.GetEnvironment("MAGIC_ORC_CREATION_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        await Frames(24);
        await SaveCapture(window, directory, $"orc-creation-attributes-{subraceId}");
    }

    private async Task SaveCapture(CharacterCreationWindow window, string directory, string stem)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(
            directory,
            $"{stem}-{image.GetWidth()}x{image.GetHeight()}.png"
        );
        _test.Eq(image.SavePng(path), Error.Ok, $"保存兽人原生建卡截图：{stem}。");
        ConsoleProcessOutput.WriteStandard($"ORC_CREATION_SCREENSHOT={path}");
    }

    private static int FindOptionIndex(OptionButton button, StringName id)
    {
        for (int index = 0; index < button.ItemCount; index++)
            if (UiOptionButtonUtils.GetIdAt(button, index) == id)
                return index;
        return -1;
    }

    private static bool ContainsId(IReadOnlyList<StringName> ids, StringName expected)
    {
        foreach (StringName id in ids)
            if (id == expected)
                return true;
        return false;
    }

    private static StringName ReadId(GDictionary payload, string key) =>
        payload[key].VariantType == Variant.Type.StringName
            ? payload[key].AsStringName()
            : new StringName(payload[key].AsString());

    private static int ReadInt(GDictionary payload, StringName key) => payload[key].AsInt32();

    private async Task Frames(int count = 6)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SignalName.ProcessFrame);
    }
}
