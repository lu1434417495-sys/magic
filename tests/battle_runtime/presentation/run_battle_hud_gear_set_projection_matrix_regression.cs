using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_hud_gear_set_projection_matrix_regression
    : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestRangedProjectionBoundaries();
            TestBurstProjectionSemantics();
            TestVolleyProjectionSemantics();
            TestSpellOptionProjectionSemantics();
            TestDiceFormatting();

            RequestTestExit(_test.Finish("Battle HUD gear-set projection matrix regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"Battle HUD gear-set projection matrix regression crashed: {exception}"
            );
            RequestTestExit(
                _test.Finish("Battle HUD gear-set projection matrix regression", 1)
            );
        }
    }

    private void TestRangedProjectionBoundaries()
    {
        BattleEquipmentRangedAugmentSelectionSnapshot nullProjection =
            BattleHudGearSetProjector.EnrichRangedAugmentSelection(null, null);
        _test.Eq(
            nullProjection,
            BattleEquipmentRangedAugmentSelectionSnapshot.Empty,
            "a missing ranged selection projects to the typed empty snapshot"
        );

        BattleEquipmentRangedAugmentSelectionSnapshot invalid = Selection(
            new BattleEquipmentRangedAugmentOptionSnapshot(),
            BattleEquipmentRangedAugmentMode.None
        );
        _test.True(
            ReferenceEquals(
                BattleHudGearSetProjector.EnrichRangedAugmentSelection(invalid, null),
                invalid
            ),
            "an invalid ranged option remains the caller-owned detached snapshot"
        );
    }

    private void TestBurstProjectionSemantics()
    {
        var generatedOption = new BattleEquipmentRangedAugmentOptionSnapshot
        {
            ModifierId = "eagle.dive",
            IsBurst = true,
            Available = false,
            UnavailableReason = "高差不足",
            RemainingUses = 2,
            BurstWeaponDiceCopies = 2,
            BurstBonusDice = Dice(4, 8),
            BurstDamageTag = "physical_pierce",
        };
        BattleEquipmentRangedAugmentSelectionSnapshot generated =
            BattleHudGearSetProjector.EnrichRangedAugmentSelection(
                Selection(generatedOption, BattleEquipmentRangedAugmentMode.Burst),
                null
            );
        _test.Eq(generated.Option.DisplayName, "远程爆发", "burst default name");
        _test.Eq(
            generated.Option.SummaryText,
            "额外2份主武器骰+4D8穿刺 · 剩余 2/战",
            "burst summary projects weapon copies, dice, damage, and uses"
        );
        _test.True(
            generated.Option.TooltipText.EndsWith("高差不足"),
            "burst tooltip carries its current unavailability reason"
        );
        _test.Eq(generated.Option.OffButtonLabel, "不发动", "selected burst off label");
        _test.Eq(
            generated.Option.BurstButtonLabel,
            "[当前] 远程爆发",
            "selected burst action label"
        );

        var authoredOption = generatedOption with
        {
            Available = true,
            UnavailableReason = "",
            DisplayName = "俯冲追击",
            SummaryText = "保留摘要",
            TooltipText = "保留说明",
            OffButtonLabel = "保留关闭",
            BurstButtonLabel = "保留发动",
        };
        BattleEquipmentRangedAugmentSelectionSnapshot authored =
            BattleHudGearSetProjector.EnrichRangedAugmentSelection(
                Selection(authoredOption, BattleEquipmentRangedAugmentMode.None),
                new Dictionary<StringName, EquipmentAbilityBindingDefinition>()
            );
        _test.Eq(authored.Option.DisplayName, "俯冲追击", "authored burst name is preserved");
        _test.Eq(authored.Option.SummaryText, "保留摘要", "authored burst summary is preserved");
        _test.Eq(authored.Option.TooltipText, "保留说明", "authored burst tooltip is preserved");
        _test.Eq(authored.Option.OffButtonLabel, "保留关闭", "authored off label is preserved");
        _test.Eq(authored.Option.BurstButtonLabel, "保留发动", "authored burst label is preserved");
    }

    private void TestVolleyProjectionSemantics()
    {
        BattleEquipmentRangedAugmentOptionSnapshot normalOption = VolleyOption(
            enhanced: false,
            unavailableReason: ""
        );
        BattleEquipmentRangedAugmentSelectionSnapshot normal =
            BattleHudGearSetProjector.EnrichRangedAugmentSelection(
                Selection(normalOption, BattleEquipmentRangedAugmentMode.None),
                null
            );
        _test.Eq(normal.Option.DisplayName, "远程强化", "volley default name");
        _test.Eq(normal.Option.MarkDisplayLabel, "首击附伤", "volley default mark label");
        _test.Eq(
            normal.Option.SummaryText,
            "+50% · 首击附伤 2D8 · 剩余 3/战 · 常规",
            "normal volley summary projects multiplier, mark dice, uses, and tier"
        );
        _test.True(
            normal.Option.TooltipText.Contains("集火：6D8 穿刺")
                && normal.Option.TooltipText.Contains("至多 2 名次目标各 3D8 穿刺")
                && normal.Option.TooltipText.EndsWith("当前使用常规档位。"),
            "normal volley tooltip explains both current modes"
        );
        _test.Eq(normal.Option.OffButtonLabel, "[当前] 不发动", "normal volley off label");
        _test.Eq(normal.Option.FocusButtonLabel, "集火 6D8", "normal focus label");
        _test.Eq(normal.Option.ScatterButtonLabel, "散射 3D8/目标", "normal scatter label");
        _test.Eq(normal.Option.ConfirmButtonLabel, "确认散射 (0/2)", "normal confirm label");

        BattleEquipmentRangedAugmentSelectionSnapshot enhancedSelection = Selection(
            VolleyOption(enhanced: true, unavailableReason: "今日次数耗尽"),
            BattleEquipmentRangedAugmentMode.Scatter,
            new StringName[] { "secondary_a", "secondary_b" }
        );
        BattleEquipmentRangedAugmentSelectionSnapshot enhanced =
            BattleHudGearSetProjector.EnrichRangedAugmentSelection(enhancedSelection, null);
        _test.True(
            enhanced.Option.SummaryText.EndsWith("强化")
                && enhanced.Option.TooltipText.Contains("集火：8D8 穿刺")
                && enhanced.Option.TooltipText.Contains("各 4D8 穿刺")
                && enhanced.Option.TooltipText.EndsWith("今日次数耗尽"),
            "enhanced volley uses enhanced dice and keeps the unavailable reason"
        );
        _test.Eq(
            enhanced.Option.ScatterButtonLabel,
            "[当前] 散射 4D8/目标",
            "enhanced selected scatter label"
        );
        _test.Eq(
            enhanced.Option.ConfirmButtonLabel,
            "确认散射 (2/2)",
            "enhanced confirm label reports selected targets"
        );

        BattleEquipmentRangedAugmentOptionSnapshot authoredOption = normalOption with
        {
            DisplayName = "月辉齐射",
            MarkDisplayLabel = "月痕",
            SummaryText = "保留齐射摘要",
            TooltipText = "保留齐射说明",
            OffButtonLabel = "保留不发动",
            FocusButtonLabel = "保留集火",
            ScatterButtonLabel = "保留散射",
            ConfirmButtonLabel = "保留确认",
        };
        BattleEquipmentRangedAugmentSelectionSnapshot authored =
            BattleHudGearSetProjector.EnrichRangedAugmentSelection(
                Selection(authoredOption, BattleEquipmentRangedAugmentMode.Focus),
                new Dictionary<StringName, EquipmentAbilityBindingDefinition>()
            );
        _test.Eq(authored.Option.DisplayName, "月辉齐射", "authored volley name is preserved");
        _test.Eq(authored.Option.MarkDisplayLabel, "月痕", "authored mark label is preserved");
        _test.Eq(authored.Option.SummaryText, "保留齐射摘要", "authored summary is preserved");
        _test.Eq(authored.Option.TooltipText, "保留齐射说明", "authored tooltip is preserved");
        _test.Eq(authored.Option.OffButtonLabel, "保留不发动", "authored off label is preserved");
        _test.Eq(authored.Option.FocusButtonLabel, "保留集火", "authored focus label is preserved");
        _test.Eq(authored.Option.ScatterButtonLabel, "保留散射", "authored scatter label is preserved");
        _test.Eq(authored.Option.ConfirmButtonLabel, "保留确认", "authored confirm label is preserved");
    }

    private void TestSpellOptionProjectionSemantics()
    {
        _test.Eq(
            BattleHudGearSetProjector.EnrichSpellOption(null, null, null),
            BattleEquipmentSpellOptionSnapshot.None,
            "a missing spell option projects to the typed none snapshot"
        );

        var invalid = new BattleEquipmentSpellOptionSnapshot("", 0, 0, 0, false)
        {
            Prepared = new BattlePreparedSpellOptionSnapshot("prepared", 50, 2, true),
        };
        BattleEquipmentSpellOptionSnapshot invalidResult =
            BattleHudGearSetProjector.EnrichSpellOption(invalid, null, null);
        _test.False(invalidResult.IsValid, "invalid spell option remains invalid");
        _test.Eq(
            invalidResult.Prepared.ModifierId,
            new StringName("prepared"),
            "independent preparation remains projected on an invalid damage option"
        );

        var current = new BattleEquipmentSpellOptionSnapshot(
            "burning_ring_optional",
            1,
            6,
            3,
            true
        );
        BattleEquipmentSpellOptionSnapshot enriched =
            BattleHudGearSetProjector.EnrichSpellOption(current, null, null);
        _test.Eq(enriched.DisplayName, "法术强化", "spell option default name");
        _test.Eq(enriched.DamageTagLabel, "法术伤害", "spell option default damage label");
        _test.Eq(
            enriched.Label,
            "法术强化 +1D6（剩余 3 次）",
            "spell option label consumes enriched display semantics"
        );
        _test.True(
            enriched.TooltipText.Contains("首次法术伤害额外附加 1D6"),
            "spell option tooltip consumes enriched damage semantics"
        );

        BattleEquipmentSpellOptionSnapshot authored = current with
        {
            DisplayName = "辉光强化",
            DamageTagLabel = "光耀伤害",
            Prepared = new BattlePreparedSpellOptionSnapshot("prepared", 50, 1, true)
            {
                DisplayName = "预习减耗",
            },
        };
        BattleEquipmentSpellOptionSnapshot authoredResult =
            BattleHudGearSetProjector.EnrichSpellOption(
                authored,
                new Dictionary<StringName, EquipmentAbilityBindingDefinition>(),
                new Dictionary<StringName, TraitDefinition>()
            );
        _test.Eq(authoredResult.DisplayName, "辉光强化", "authored spell name is preserved");
        _test.Eq(authoredResult.DamageTagLabel, "光耀伤害", "authored spell damage label is preserved");
        _test.Eq(
            authoredResult.Prepared.DisplayName,
            "预习减耗",
            "authored preparation name is preserved"
        );
    }

    private void TestDiceFormatting()
    {
        _test.Eq(BattleHudGearSetProjector.FormatDice(null), "0", "null dice display");
        _test.Eq(
            BattleHudGearSetProjector.FormatDice(new DiceExpressionDefinition()),
            "0",
            "empty dice display"
        );
        var mixed = new DiceExpressionDefinition
        {
            Terms = Array.AsReadOnly(
                new DiceExpressionTermDefinition[]
                {
                    null,
                    new() { DiceCount = 0, DiceSides = 8 },
                    new() { DiceCount = 2, DiceSides = 6 },
                }
            ),
            FlatBonus = 3,
        };
        _test.Eq(
            BattleHudGearSetProjector.FormatDice(mixed),
            "2D6+3",
            "dice display filters invalid terms and keeps a positive flat bonus"
        );
    }

    private static BattleEquipmentRangedAugmentOptionSnapshot VolleyOption(
        bool enhanced,
        string unavailableReason
    ) => new()
    {
        ModifierId = "silvermoon_full_hunt",
        Available = string.IsNullOrEmpty(unavailableReason),
        UnavailableReason = unavailableReason,
        RemainingUses = 3,
        MainDirectDamageMultiplierPercent = 150,
        FirstHitBonusDice = Dice(2, 8),
        FocusDice = Dice(6, 8),
        EnhancedFocusDice = Dice(8, 8),
        ScatterDice = Dice(3, 8),
        EnhancedScatterDice = Dice(4, 8),
        ScatterRadius = 2,
        AdditionalTargetLimit = 4,
        BonusDamageTag = "physical_pierce",
        Enhanced = enhanced,
    };

    private static BattleEquipmentRangedAugmentSelectionSnapshot Selection(
        BattleEquipmentRangedAugmentOptionSnapshot option,
        BattleEquipmentRangedAugmentMode mode,
        IReadOnlyList<StringName> additionalTargets = null
    ) => new(
        option,
        mode,
        "anchor",
        "训练靶",
        additionalTargets ?? Array.Empty<StringName>(),
        GameRuntimeBattleSelectionStage.Target
    );

    private static DiceExpressionDefinition Dice(int count, int sides) => new()
    {
        Terms = Array.AsReadOnly(
            new[]
            {
                new DiceExpressionTermDefinition
                {
                    DiceCount = count,
                    DiceSides = sides,
                },
            }
        ),
    };
}
