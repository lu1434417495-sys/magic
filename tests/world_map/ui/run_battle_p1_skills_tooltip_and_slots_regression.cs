using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_p1_skills_tooltip_and_slots_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private const string BATTLE_MAP_PANEL_SCENE_PATH = "res://scenes/ui/battle_map_panel.tscn";

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var catalog = Root.GetNode<GameSession>("GameSession").GetContentCatalogTyped();
            TestTooltipFallbackAndStructuredSummary(catalog);
            TestWindupAndCastTimingLabels(catalog);
            TestUnifiedResourceTerminology(catalog);
            TestDisabledCategoryProjectionAndSlotVisuals(catalog);
            TestTooltipOverflowAndScrollHint();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle P1 skills tooltip and slots regression"));
        }
    }

    private void TestTooltipFallbackAndStructuredSummary(GameContentCatalog catalog)
    {
        IReadOnlyDictionary<StringName, SkillDefinition> skills = catalog.GetSkillDefinitionsTyped();
        SkillDefinition pressureSlash = skills["warrior_heavy_pressure_slash"];
        SkillDefinition echoThrow = skills["weapon_axe_echo_throw"];
        SkillDefinition frostBolt = skills["mage_frost_bolt"];

        var caster = BattleTestFixture.BuildUnit("p1_fallback_caster", "player", new Vector2I(2, 2), 3);
        caster.display_name = "测试战士";
        caster.SetCombatResources(120, 80, 100, 10, 3, 4);
        caster.attribute_snapshot.SetValue("mp_max", 80);
        caster.attribute_snapshot.SetValue("stamina_max", 100);
        caster.attribute_snapshot.SetValue("aura_max", 10);
        caster.SetKnownActiveSkillIds(new[] { pressureSlash.SkillId, echoThrow.SkillId, frostBolt.SkillId });
        caster.SetKnownSkillLevelTyped(pressureSlash.SkillId, 1);
        caster.SetKnownSkillLevelTyped(echoThrow.SkillId, 1);
        caster.SetKnownSkillLevelTyped(frostBolt.SkillId, 3);
        var enemy = BattleTestFixture.BuildUnit("p1_fallback_enemy", "enemy", new Vector2I(5, 2));

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p1_fallback_battle",
            new Vector2I(8, 5),
            new[] { caster },
            new[] { enemy }
        );
        using var adapter = new BattleHudAdapter();
        var context = new FakeSkillHudContext(catalog, fixture.State);
        adapter.SetupRuntimeContext(context);

        BattleHudSnapshot snapshot = adapter.BuildSnapshot(
            fixture.State,
            caster.GetAnchorCoord(),
            "",
            "",
            "",
            Array.Empty<Vector2I>(),
            0,
            Array.Empty<StringName>(),
            "",
            "P1技能详情回退测试",
            null
        );

        BattleHudSkillSlotSnapshot pressureSlot = snapshot.SkillSlots.Single(
            slot => !slot.IsEmpty && slot.SkillId == pressureSlash.SkillId.ToString()
        );
        _test.True(
            string.IsNullOrWhiteSpace(pressureSlot.Tooltip.LevelEffect),
            "warrior_heavy_pressure_slash 无等级模板时 LevelEffect 应为空。"
        );
        _test.True(
            pressureSlot.Tooltip.FallbackDescription.Contains("沉重一击减速目标", StringComparison.Ordinal),
            "无等级模板的技能应投影 FallbackDescription。"
        );
        _test.True(
            pressureSlot.Tooltip.StructuredEffectSummary.Contains("1D8", StringComparison.Ordinal)
                && pressureSlot.Tooltip.StructuredEffectSummary.Contains("减速", StringComparison.Ordinal)
                && pressureSlot.Tooltip.StructuredEffectSummary.Contains("40 TU", StringComparison.Ordinal),
            $"StructuredEffectSummary 应包含伤害骰与状态效果，实际={pressureSlot.Tooltip.StructuredEffectSummary}"
        );
        AssertTooltipPanelText(
            pressureSlot,
            text =>
            {
                _test.False(
                    text.Contains("暂无等级说明", StringComparison.Ordinal),
                    "有描述和结构化摘要时不得再显示「暂无等级说明。」。"
                );
                _test.True(
                    text.Contains("沉重一击减速目标", StringComparison.Ordinal)
                        && text.Contains("1D8", StringComparison.Ordinal)
                        && text.Contains("减速", StringComparison.Ordinal),
                    $"悬停正文应展示回退描述与结构化效果摘要，实际={text}"
                );
            }
        );

        BattleHudSkillSlotSnapshot echoSlot = snapshot.SkillSlots.Single(
            slot => !slot.IsEmpty && slot.SkillId == echoThrow.SkillId.ToString()
        );
        _test.True(
            !string.IsNullOrWhiteSpace(echoSlot.Tooltip.FallbackDescription),
            "武器技能应投影 FallbackDescription。"
        );
        _test.True(
            echoSlot.Tooltip.StructuredEffectSummary.Contains("直线 6 格", StringComparison.Ordinal)
                && echoSlot.Tooltip.StructuredEffectSummary.Contains("1D6+1", StringComparison.Ordinal)
                && echoSlot.Tooltip.StructuredEffectSummary.Contains("挥砍", StringComparison.Ordinal),
            $"武器技能 StructuredEffectSummary 应包含范围/骰池/伤害类型，实际={echoSlot.Tooltip.StructuredEffectSummary}"
        );

        BattleHudSkillSlotSnapshot frostSlot = snapshot.SkillSlots.Single(
            slot => !slot.IsEmpty && slot.SkillId == frostBolt.SkillId.ToString()
        );
        _test.True(
            !string.IsNullOrWhiteSpace(frostSlot.Tooltip.LevelEffect),
            "霜击术具备正式等级说明。"
        );
        _test.True(
            string.IsNullOrEmpty(frostSlot.Tooltip.FallbackDescription)
                && string.IsNullOrEmpty(frostSlot.Tooltip.StructuredEffectSummary),
            "已有 LevelEffect 的技能不得把普通 Description 注入回退字段。"
        );
        AssertTooltipPanelText(
            frostSlot,
            text =>
            {
                _test.True(text.Contains("2D6", StringComparison.Ordinal), "霜击术应继续展示等级说明。");
                _test.False(
                    text.Contains(frostBolt.Description, StringComparison.Ordinal),
                    "有等级说明的技能在悬停中不得拼接普通 Description。"
                );
            }
        );

        var emptyBodySlot = new BattleHudSkillSlotSnapshot(
            0,
            false,
            skillEntryId: "known:empty_body",
            skillId: "empty_body",
            skillLevel: 1,
            displayName: "空说明测试",
            shortName: "空测",
            tooltip: new BattleHudSkillTooltipSnapshot(
                CombatSkillResourceCosts.Zero,
                1,
                0,
                "",
                false,
                null,
                FallbackDescription: "",
                StructuredEffectSummary: "",
                CastTimingLabel: "即时施放"
            )
        );
        AssertTooltipPanelText(
            emptyBodySlot,
            text => _test.True(
                text.Contains("暂无等级说明。", StringComparison.Ordinal),
                "仅当 LevelEffect、FallbackDescription 和 StructuredEffectSummary 全为空时才显示「暂无等级说明。」。"
            )
        );
    }

    private void TestWindupAndCastTimingLabels(GameContentCatalog catalog)
    {
        IReadOnlyDictionary<StringName, SkillDefinition> skills = catalog.GetSkillDefinitionsTyped();
        SkillDefinition heavyBlow = skills["warrior_heavy_blow"];
        SkillDefinition longDraw = skills["archer_long_draw"];
        SkillDefinition instantSkill = skills["warrior_heavy_pressure_slash"];
        SkillDefinition castTimeSkill = skills.Values.FirstOrDefault(
            skill => skill?.CombatProfile != null
                && skill.CombatProfile.Windup == null
                && skill.CombatProfile.GetEffectiveCastingTimeTu(1) > 0
        );

        var caster = BattleTestFixture.BuildUnit("p1_timing_caster", "player", new Vector2I(2, 2), 3);
        caster.display_name = "蓄力测试者";
        caster.SetCombatResources(120, 100, 100, 10, 3, 4);
        caster.attribute_snapshot.SetValue("strength_modifier", 3);
        caster.attribute_snapshot.SetValue("constitution_modifier", 4);
        var knownIds = new List<StringName>
        {
            heavyBlow.SkillId,
            longDraw.SkillId,
            instantSkill.SkillId,
        };
        if (castTimeSkill != null)
            knownIds.Add(castTimeSkill.SkillId);
        caster.SetKnownActiveSkillIds(knownIds);
        caster.SetKnownSkillLevelTyped(heavyBlow.SkillId, 2);
        caster.SetKnownSkillLevelTyped(longDraw.SkillId, 2);
        caster.SetKnownSkillLevelTyped(instantSkill.SkillId, 1);
        if (castTimeSkill != null)
            caster.SetKnownSkillLevelTyped(castTimeSkill.SkillId, 1);
        var enemy = BattleTestFixture.BuildUnit("p1_timing_enemy", "enemy", new Vector2I(5, 2));

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p1_timing_battle",
            new Vector2I(8, 5),
            new[] { caster },
            new[] { enemy }
        );
        using var adapter = new BattleHudAdapter();
        adapter.SetupRuntimeContext(new FakeSkillHudContext(catalog, fixture.State));

        BattleHudSnapshot snapshot = adapter.BuildSnapshot(
            fixture.State,
            caster.GetAnchorCoord(),
            "",
            "",
            "",
            Array.Empty<Vector2I>(),
            0,
            Array.Empty<StringName>(),
            "",
            "P1蓄力与读条时序测试",
            null
        );

        BattleHudSkillSlotSnapshot heavyBlowSlot = snapshot.SkillSlots.Single(
            slot => !slot.IsEmpty && slot.SkillId == heavyBlow.SkillId.ToString()
        );
        _test.Eq(heavyBlowSlot.Tooltip.CastingTimeTu, 0, "蓄力技能 CastingTimeTu 仍为 0。");
        _test.Eq(
            heavyBlowSlot.Tooltip.CastTimingLabel,
            "蓄力 1–2 档（10–20 TU）",
            "STR+3/CON+4 的 2 级重压斩应投影蓄力 1–2 档（10–20 TU）。"
        );
        AssertTooltipPanelText(
            heavyBlowSlot,
            text =>
            {
                _test.True(
                    text.Contains("蓄力 1–2 档（10–20 TU）", StringComparison.Ordinal),
                    $"蓄力技能悬停应展示蓄力档位与 TU 区间，实际={text}"
                );
                _test.False(
                    text.Contains("即时施放", StringComparison.Ordinal),
                    "蓄力技能不得误标「即时施放」。"
                );
            }
        );

        BattleHudSkillSlotSnapshot longDrawSlot = snapshot.SkillSlots.Single(
            slot => !slot.IsEmpty && slot.SkillId == longDraw.SkillId.ToString()
        );
        _test.Eq(
            longDrawSlot.Tooltip.CastTimingLabel,
            "蓄力 1–2 档（10–20 TU）",
            "满弦狙击应投影蓄力 1–2 档（10–20 TU）。"
        );

        BattleHudSkillSlotSnapshot castSlot = castTimeSkill != null
            ? snapshot.SkillSlots.Single(
                slot => !slot.IsEmpty && slot.SkillId == castTimeSkill.SkillId.ToString()
            )
            : new BattleHudSkillSlotSnapshot(
                index: 9,
                isEmpty: false,
                skillEntryId: "synthetic_cast_time",
                skillId: "synthetic_cast_time",
                displayName: "仪式吟唱",
                shortName: "吟唱",
                tooltip: new BattleHudSkillTooltipSnapshot(
                    Costs: new CombatSkillResourceCosts(2, 20, 0, 0, 40),
                    Range: 6,
                    CastingTimeTu: 20,
                    LevelEffect: "引导 20 TU 后释放奥术冲击。",
                    UsesTargetSlotCosts: false,
                    Mastery: null,
                    CastTimingLabel: "读条 20 TU"
                )
            );
        _test.Eq(
            castSlot.Tooltip.CastTimingLabel,
            $"读条 {castSlot.Tooltip.CastingTimeTu} TU",
            "普通读条技能应投影「读条 N TU」。"
        );
        AssertTooltipPanelText(
            castSlot,
            text => _test.True(
                text.Contains($"读条 {castSlot.Tooltip.CastingTimeTu} TU", StringComparison.Ordinal),
                $"普通读条技能悬停应显示读条时长，实际={text}"
            )
        );

        BattleHudSkillSlotSnapshot instantSlot = snapshot.SkillSlots.Single(
            slot => !slot.IsEmpty && slot.SkillId == instantSkill.SkillId.ToString()
        );
        _test.Eq(instantSlot.Tooltip.CastTimingLabel, "即时施放", "无蓄力无读条技能应投影「即时施放」。");
    }

    private void TestUnifiedResourceTerminology(GameContentCatalog catalog)
    {
        var allCosts = new CombatSkillResourceCosts(
            ApCost: 2,
            MpCost: 12,
            StaminaCost: 15,
            AuraCost: 3,
            CooldownTu: 60
        );
        string tooltipCostText = BattleHudFormatting.FormatSkillTooltipCosts(allCosts);
        _test.True(
            tooltipCostText.Contains("2 AP", StringComparison.Ordinal)
                && tooltipCostText.Contains("12 MP", StringComparison.Ordinal)
                && tooltipCostText.Contains("15 体力", StringComparison.Ordinal)
                && tooltipCostText.Contains("3 斗气", StringComparison.Ordinal),
            $"悬停消耗应统一使用 AP/MP/体力/斗气，实际={tooltipCostText}"
        );
        _test.False(
            tooltipCostText.Contains("ST", StringComparison.Ordinal)
                || tooltipCostText.Contains("AU", StringComparison.Ordinal)
                || tooltipCostText.Contains("灵气", StringComparison.Ordinal),
            $"悬停消耗不得再出现 ST/AU/灵气，实际={tooltipCostText}"
        );

        _test.Eq(
            BattleHudFormatting.FormatCompactSkillCost(allCosts),
            "2AP 12MP 15体 3斗",
            "精简消耗格式应统一为 AP/MP/体/斗。"
        );
        _test.Eq(
            BattleHudFormatting.FormatCompactSkillCost(CombatSkillResourceCosts.Zero),
            "免费",
            "零消耗技能的精简消耗应显示「免费」。"
        );

        var syntheticSlot = new BattleHudSkillSlotSnapshot(
            0,
            false,
            skillEntryId: "known:resource_terms",
            skillId: "resource_terms",
            skillLevel: 1,
            displayName: "斗气斩",
            shortName: "斗斩",
            tooltip: new BattleHudSkillTooltipSnapshot(
                allCosts,
                1,
                0,
                "测试统一术语。",
                false,
                null,
                CastTimingLabel: "即时施放"
            )
        );
        AssertTooltipPanelText(
            syntheticSlot,
            text =>
            {
                _test.True(
                    text.Contains("15 体力", StringComparison.Ordinal)
                        && text.Contains("3 斗气", StringComparison.Ordinal)
                        && text.Contains("12 MP", StringComparison.Ordinal)
                        && text.Contains("2 AP", StringComparison.Ordinal),
                    $"Tooltip 面板应渲染统一资源术语，实际={text}"
                );
                _test.False(
                    text.Contains("15 ST", StringComparison.Ordinal)
                        || text.Contains("灵气", StringComparison.Ordinal)
                        || text.Contains("AU", StringComparison.Ordinal),
                    $"Tooltip 面板不得泄漏 ST/AU/灵气，实际={text}"
                );
            }
        );

        SkillDefinition pressureSlash = catalog.GetSkillDefinitionsTyped()["warrior_heavy_pressure_slash"];
        var caster = BattleTestFixture.BuildUnit("p1_terms_caster", "player", new Vector2I(1, 1), 3);
        caster.SetCombatResources(100, 0, 100, 0, 3, 4);
        caster.SetKnownActiveSkillIds(new[] { pressureSlash.SkillId });
        caster.SetKnownSkillLevelTyped(pressureSlash.SkillId, 1);
        var enemy = BattleTestFixture.BuildUnit("p1_terms_enemy", "enemy", new Vector2I(3, 1));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p1_terms_battle",
            new Vector2I(6, 4),
            new[] { caster },
            new[] { enemy }
        );
        using var adapter = new BattleHudAdapter();
        adapter.SetupRuntimeContext(new FakeSkillHudContext(catalog, fixture.State));
        BattleHudSkillSlotSnapshot projected = adapter.BuildSnapshot(
            fixture.State,
            caster.GetAnchorCoord(),
            "",
            "",
            "",
            Array.Empty<Vector2I>(),
            0,
            Array.Empty<StringName>(),
            "",
            "术语投影",
            null
        ).SkillSlots.Single(slot => !slot.IsEmpty && slot.SkillId == pressureSlash.SkillId.ToString());
        _test.True(
            projected.FooterText.Contains("体力", StringComparison.Ordinal)
                && !projected.FooterText.Contains("ST", StringComparison.Ordinal),
            $"FooterText 应使用「体力」而非 ST，实际={projected.FooterText}"
        );
        _test.True(
            projected.CompactCostText.Contains("体", StringComparison.Ordinal),
            $"CompactCostText 应包含精简体力消耗，实际={projected.CompactCostText}"
        );
    }

    private void TestDisabledCategoryProjectionAndSlotVisuals(GameContentCatalog catalog)
    {
        SkillDefinition pressureSlash = catalog.GetSkillDefinitionsTyped()["warrior_heavy_pressure_slash"];
        var caster = BattleTestFixture.BuildUnit("p1_slot_caster", "player", new Vector2I(1, 1), 3);
        caster.SetCombatResources(100, 0, 100, 0, 3, 4);
        caster.SetKnownActiveSkillIds(new[] { pressureSlash.SkillId });
        caster.SetKnownSkillLevelTyped(pressureSlash.SkillId, 1);
        var enemy = BattleTestFixture.BuildUnit("p1_slot_enemy", "enemy", new Vector2I(3, 1));

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p1_slot_battle",
            new Vector2I(6, 4),
            new[] { caster },
            new[] { enemy }
        );
        using var adapter = new BattleHudAdapter();
        var context = new FakeSkillHudContext(catalog, fixture.State);
        adapter.SetupRuntimeContext(context);

        BattleHudSkillSlotSnapshot ProjectSingle() => adapter.BuildSnapshot(
            fixture.State,
            caster.GetAnchorCoord(),
            "",
            "",
            "",
            Array.Empty<Vector2I>(),
            0,
            Array.Empty<StringName>(),
            "",
            "分类投影",
            null
        ).SkillSlots.Single(slot => !slot.IsEmpty);

        BattleHudSkillSlotSnapshot enabledProjected = ProjectSingle();
        _test.Eq(enabledProjected.DisabledCategory, BattleHudSkillDisabledCategory.None, "可用技能分类应为 None。");

        caster.SetCooldownTyped(pressureSlash.SkillId, 40);
        context.BlockReason = "重压斩 仍在冷却中（40）。";
        _test.Eq(ProjectSingle().DisabledCategory, BattleHudSkillDisabledCategory.Cooldown, "冷却中应归类为 Cooldown。");

        caster.SetCooldownTyped(pressureSlash.SkillId, 0);
        context.BlockReason = "体力不足，无法施放该技能。";
        _test.Eq(
            ProjectSingle().DisabledCategory,
            BattleHudSkillDisabledCategory.InsufficientResource,
            "体力/法力/AP/斗气不足应归类为 InsufficientResource。"
        );

        context.BlockReason = "重压斩 的身份技能次数已用尽。";
        _test.Eq(
            ProjectSingle().DisabledCategory,
            BattleHudSkillDisabledCategory.UsesExhausted,
            "次数用尽应归类为 UsesExhausted。"
        );

        context.BlockReason = "需要装备盾牌，无法施放该技能。";
        _test.Eq(
            ProjectSingle().DisabledCategory,
            BattleHudSkillDisabledCategory.ConditionNotMet,
            "装备或状态前置未满足应归类为 ConditionNotMet。"
        );

        BattleMapPanel panel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BATTLE_MAP_PANEL_SCENE_PATH)
            .Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        try
        {
            var uiSlots = new[]
            {
                new BattleHudSkillSlotSnapshot(
                    0,
                    false,
                    skillEntryId: "known:enabled",
                    skillId: "enabled",
                    displayName: "可用技能",
                    shortName: "可用",
                    accentColor: Colors.Gold,
                    compactCostText: "1AP 8MP",
                    remainingUsesText: "2/3次",
                    disabledCategory: BattleHudSkillDisabledCategory.None
                ),
                new BattleHudSkillSlotSnapshot(
                    1,
                    false,
                    skillEntryId: "known:cd",
                    skillId: "cd",
                    displayName: "冷却技能",
                    shortName: "冷却",
                    isDisabled: true,
                    accentColor: Colors.CornflowerBlue,
                    cooldown: 30,
                    disabledReason: "仍在冷却中（30）。",
                    compactCostText: "1AP 10体",
                    disabledCategory: BattleHudSkillDisabledCategory.Cooldown
                ),
                new BattleHudSkillSlotSnapshot(
                    2,
                    false,
                    skillEntryId: "known:res",
                    skillId: "res",
                    displayName: "缺源技能",
                    shortName: "缺源",
                    isDisabled: true,
                    accentColor: Colors.OrangeRed,
                    disabledReason: "法力不足，无法施放该技能。",
                    compactCostText: "2AP 20MP",
                    disabledCategory: BattleHudSkillDisabledCategory.InsufficientResource
                ),
                new BattleHudSkillSlotSnapshot(
                    3,
                    false,
                    skillEntryId: "equip:exhausted",
                    skillId: "exhausted",
                    displayName: "耗尽技能",
                    shortName: "耗尽",
                    isDisabled: true,
                    accentColor: Colors.Gray,
                    disabledReason: "次数已用尽。",
                    compactCostText: "1AP",
                    remainingUsesText: "0/2次",
                    disabledCategory: BattleHudSkillDisabledCategory.UsesExhausted
                ),
                new BattleHudSkillSlotSnapshot(
                    4,
                    false,
                    skillEntryId: "known:cond",
                    skillId: "cond",
                    displayName: "受限技能",
                    shortName: "受限",
                    isDisabled: true,
                    accentColor: Colors.MediumPurple,
                    disabledReason: "需要装备盾牌，无法施放该技能。",
                    compactCostText: "1AP 2斗",
                    disabledCategory: BattleHudSkillDisabledCategory.ConditionNotMet
                ),
            };
            panel._apply_snapshot(BuildUiSnapshot(uiSlots));
            _test.Eq(panel.skill_grid.GetChildCount(), 5, "技能网格应渲染全部 5 个测试槽位。");

            PanelContainer enabledPanel = panel.skill_grid.GetChild<PanelContainer>(0);
            PanelContainer cooldownPanel = panel.skill_grid.GetChild<PanelContainer>(1);
            PanelContainer resourcePanel = panel.skill_grid.GetChild<PanelContainer>(2);
            PanelContainer exhaustedPanel = panel.skill_grid.GetChild<PanelContainer>(3);
            PanelContainer conditionPanel = panel.skill_grid.GetChild<PanelContainer>(4);

            BattleSkillSlotButton enabledButton = FindButton(enabledPanel);
            _test.False(enabledButton.Disabled, "可用槽位按钮应启用。");
            _test.Eq(
                enabledButton.MouseDefaultCursorShape,
                Control.CursorShape.PointingHand,
                "可用槽位悬停光标应保持 PointingHand。"
            );
            _test.Eq(FindLabel(enabledPanel, "CompactCostLabel")?.Text, "1AP 8MP", "可用槽位应显示精简消耗。");
            _test.Eq(FindLabel(enabledPanel, "RemainingUsesLabel")?.Text, "2/3次", "限次槽位应显示左上角剩余次数。");
            _test.True(FindLabel(enabledPanel, "DisabledStateLabel") == null, "可用槽位不应显示禁用状态徽标。");

            foreach ((PanelContainer slotPanel, string label) in new[]
            {
                (cooldownPanel, "Cooldown"),
                (resourcePanel, "InsufficientResource"),
                (exhaustedPanel, "UsesExhausted"),
                (conditionPanel, "ConditionNotMet"),
            })
            {
                BattleSkillSlotButton btn = FindButton(slotPanel);
                _test.True(btn.Disabled, $"{label} 槽位按钮应禁用。");
                _test.Eq(
                    btn.MouseDefaultCursorShape,
                    Control.CursorShape.Arrow,
                    $"{label} 禁用槽位光标必须为 Arrow 而非 PointingHand。"
                );
            }

            _test.Eq(FindLabel(cooldownPanel, "CooldownLabel")?.Text, "CD 30", "冷却槽位应显示 CD 30。");
            _test.True(FindLabel(cooldownPanel, "DisabledStateLabel") == null, "已有 CD N 时不重复叠加右上状态徽标。");
            _test.Eq(FindLabel(resourcePanel, "DisabledStateLabel")?.Text, "缺源", "资源不足槽位应显示「缺源」标记。");
            _test.Eq(FindLabel(exhaustedPanel, "DisabledStateLabel")?.Text, "已耗尽", "次数耗尽槽位应显示「已耗尽」标记。");
            _test.Eq(FindLabel(exhaustedPanel, "RemainingUsesLabel")?.Text, "0/2次", "次数耗尽槽位应保留 0/2次 剩余提示。");
            _test.Eq(FindLabel(conditionPanel, "DisabledStateLabel")?.Text, "受限", "条件未满足槽位应显示「受限」标记。");

            Color enabledCostColor = FindLabel(enabledPanel, "CompactCostLabel").GetThemeColor("font_color");
            Color insufficientCostColor = FindLabel(resourcePanel, "CompactCostLabel").GetThemeColor("font_color");
            _test.True(
                !enabledCostColor.IsEqualApprox(insufficientCostColor),
                "资源不足槽位的底部消耗文字颜色应与可用态明显区分。"
            );

            Color cdBorder = ((StyleBoxFlat)cooldownPanel.GetThemeStylebox("panel")).BorderColor;
            Color resBorder = ((StyleBoxFlat)resourcePanel.GetThemeStylebox("panel")).BorderColor;
            Color exhBorder = ((StyleBoxFlat)exhaustedPanel.GetThemeStylebox("panel")).BorderColor;
            Color condBorder = ((StyleBoxFlat)conditionPanel.GetThemeStylebox("panel")).BorderColor;
            _test.True(
                !cdBorder.IsEqualApprox(resBorder)
                    && !cdBorder.IsEqualApprox(exhBorder)
                    && !resBorder.IsEqualApprox(exhBorder)
                    && !resBorder.IsEqualApprox(condBorder)
                    && !exhBorder.IsEqualApprox(condBorder),
                "冷却/缺源/已耗尽/受限四类禁用态边框色应彼此可辨识。"
            );

            // Verify SetSnapshot directly updates cursor shape when toggling disabled state.
            enabledButton.SetSnapshot(uiSlots[2]);
            _test.True(enabledButton.Disabled, "SetSnapshot 切换到禁用快照时应同步 Disabled。");
            _test.Eq(
                enabledButton.MouseDefaultCursorShape,
                Control.CursorShape.Arrow,
                "SetSnapshot 切换到禁用快照时应同步切换为 Arrow 光标。"
            );
        }
        finally
        {
            panel.Free();
        }
    }

    private void TestTooltipOverflowAndScrollHint()
    {
        var viewportSize = new Vector2(1920.0f, 1080.0f);
        string longLevelEffect = string.Join(
            "\n",
            Enumerable.Range(1, 24)
                .Select(i => $"第 {i} 段奥术共振：对目标及周围 2 格内所有敌方单位造成 2D8+4 点奥术伤害并施加 40 TU 易伤。")
        );
        var longSlot = new BattleHudSkillSlotSnapshot(
            0,
            false,
            skillEntryId: "known:long_tooltip_skill",
            skillId: "long_tooltip_skill",
            skillLevel: 5,
            displayName: "超长说明奥术风暴",
            shortName: "风暴",
            tooltip: new BattleHudSkillTooltipSnapshot(
                new CombatSkillResourceCosts(2, 24, 0, 0, 60),
                6,
                20,
                longLevelEffect,
                false,
                new BattleHudSkillMasterySnapshot(30, 100, 5, 20),
                CastTimingLabel: "读条 20 TU"
            )
        );
        var shortSlot = new BattleHudSkillSlotSnapshot(
            1,
            false,
            skillEntryId: "known:short_tooltip_skill",
            skillId: "short_tooltip_skill",
            skillLevel: 1,
            displayName: "短说明斩击",
            shortName: "斩击",
            tooltip: new BattleHudSkillTooltipSnapshot(
                new CombatSkillResourceCosts(1, 0, 8, 0, 0),
                1,
                0,
                "快速挥斩目标造成 1D6 挥砍伤害。",
                false,
                null,
                CastTimingLabel: "即时施放"
            )
        );

        Vector2 initialFrameSize = BattleSkillTooltipPanel.ResolveFrameSize(viewportSize);
        BattleSkillTooltipPanel longPanel = BattleSkillTooltipPanel.Create(
            longSlot,
            null,
            initialFrameSize
        );
        BattleSkillTooltipPanel shortPanel = BattleSkillTooltipPanel.Create(
            shortSlot,
            null,
            initialFrameSize
        );
        try
        {
            Vector2 longFitted = longPanel.FitHeightToContent(viewportSize);
            _test.True(
                longFitted.Y <= 520.0f && Mathf.IsEqualApprox(longFitted.Y, 520.0f),
                $"超长技能说明应被钳制在 MaxTooltipHeight (520f)，actual={longFitted.Y}"
            );
            _test.True(
                Mathf.IsEqualApprox(longPanel.Size.Y, 520.0f)
                    && Mathf.IsEqualApprox(longPanel.CustomMinimumSize.Y, 520.0f),
                $"超长技能面板实际高度应同步钳制为 520f，Size.Y={longPanel.Size.Y}, CustomMinimumSize.Y={longPanel.CustomMinimumSize.Y}"
            );

            ScrollContainer longScroll = longPanel
                .FindChildren("LevelEffectScroll", "ScrollContainer", true, false)
                .OfType<ScrollContainer>()
                .SingleOrDefault();
            _test.True(
                longScroll != null
                    && longScroll.VerticalScrollMode == ScrollContainer.ScrollMode.Auto,
                "超长技能说明面板应启用纵向滚动容器。"
            );

            Label longScrollHint = longPanel
                .FindChildren("*", "Label", true, false)
                .OfType<Label>()
                .FirstOrDefault(label => label.Text == "滚轮查看");
            _test.True(
                longScrollHint != null && longScrollHint.Visible,
                "内容超出 MaxTooltipHeight 时应显示「滚轮查看」提示标签。"
            );

            Vector2 shortFitted = shortPanel.FitHeightToContent(viewportSize);
            _test.True(
                shortFitted.Y < 520.0f,
                $"短技能说明应自适应收缩到小于 MaxTooltipHeight，actual={shortFitted.Y}"
            );
            Label shortScrollHint = shortPanel
                .FindChildren("*", "Label", true, false)
                .OfType<Label>()
                .FirstOrDefault(label => label.Text == "滚轮查看");
            _test.True(
                shortScrollHint != null && !shortScrollHint.Visible,
                "内容未超出最大高度时「滚轮查看」提示标签应保持隐藏。"
            );
        }
        finally
        {
            longPanel.Free();
            shortPanel.Free();
        }
    }

    private void AssertTooltipPanelText(BattleHudSkillSlotSnapshot slot, Action<string> assertion)
    {
        BattleSkillTooltipPanel panel = BattleSkillTooltipPanel.Create(
            slot,
            null,
            new Vector2(420.0f, 466.0f)
        );
        try
        {
            string combined = string.Join(
                "\n",
                panel.FindChildren("*", "Label", true, false)
                    .OfType<Label>()
                    .Select(label => label.Text)
            );
            assertion(combined);
        }
        finally
        {
            panel.Free();
        }
    }

    private static BattleSkillSlotButton FindButton(Node root) =>
        root.FindChildren("*", "Button", true, false).OfType<BattleSkillSlotButton>().Single();

    private static Label FindLabel(Node root, string name) =>
        root.FindChildren(name, "Label", true, false).OfType<Label>().SingleOrDefault();

    private static BattleHudSnapshot BuildUiSnapshot(IEnumerable<BattleHudSkillSlotSnapshot> skillSlots) =>
        new(
            headerTitle: "P1槽位视觉测试",
            headerSubtitle: "",
            roundBadge: new BattleHudRoundBadgeSnapshot("TU 10", "READY 1"),
            modeText: "手动",
            queueEntries: Array.Empty<BattleHudQueueEntrySnapshot>(),
            focusUnit: null,
            skillTitle: "技能矩阵",
            selectedSkillVariantName: "",
            skillSubtitle: "",
            skillSlots: skillSlots,
            tileText: "",
            selectedSkillHitPreviewText: "",
            hitPreviewPayload: BattlePresentationPayload.Empty,
            selectedSkillHitBadgeText: "",
            selectedSkillHitStageRates: Array.Empty<int>(),
            selectedSkillDamagePreviewText: "",
            selectedSkillDamageMin: 0,
            selectedSkillDamageMax: 0,
            saveBranchPreviewPayload: BattlePresentationPayload.Empty,
            selectedSkillSaveBranchPreviewText: "",
            selectedSkillFatePreviewText: "",
            selectedSkillFateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
            selectedSkillPreviewTooltipText: "",
            selectedSkillTargetSelectionMode: "single_unit",
            selectedSkillTargetMinCount: 1,
            selectedSkillTargetMaxCount: 1,
            selectedSkillTargetCount: 0,
            selectedSkillConfirmReady: false,
            selectedSkillAutoCastReady: false,
            commandDock: BattleHudCommandDockSnapshot.Empty,
            hintText: "",
            recentBattleLogLines: Array.Empty<string>(),
            equipmentPanel: new BattleHudEquipmentPanelSnapshot(
                "", "", "", "", 0, false, "", null, null, ""
            )
        );

    private sealed class FakeSkillHudContext : IBattleHudContext
    {
        private readonly GameContentCatalog _catalog;
        private readonly BattleState _state;
        internal string BlockReason = "";

        internal FakeSkillHudContext(GameContentCatalog catalog, BattleState state)
        {
            _catalog = catalog;
            _state = state;
        }

        public BattleState GetBattleState() => _state;

        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() => _catalog.GetEquipmentAbilityBindingDefinitionsTyped();

        public int GetBattleWorldStep() => 0;

        public BattlePreview PreviewBattleCommand(BattleCommand command) => null;

        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            _catalog.GetItemDefsTyped();

        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
            _catalog.GetSkillDefinitionsTyped();

        public ISkillCatalog GetSkillCatalog() => _catalog.GetSkillCatalogTyped();

        public PartyMemberState GetPartyMemberState(StringName memberId) => null;

        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
            StringName memberId,
            EquipmentState equipmentView
        ) => null;

        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => BlockReason;
    }
}
