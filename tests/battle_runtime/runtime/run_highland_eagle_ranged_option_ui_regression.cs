using System;
using System.IO;
using Godot;

public partial class run_highland_eagle_ranged_option_ui_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene PanelScene = GD.Load<PackedScene>(
        "res://scenes/ui/battle_map_panel.tscn"
    );
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        BattleMapPanel panel = null;
        BattleTestFixture fixture = null;
        try
        {
            BattleUnitState ally = BattleTestFixture.BuildUnit(
                "silvermoon_ui_ally",
                "player",
                new Vector2I(3, 2)
            );
            BattleUnitState enemy = BattleTestFixture.BuildUnit(
                "silvermoon_ui_anchor",
                "enemy",
                new Vector2I(5, 2)
            );
            fixture = BattleTestFixture.CreateFlatBattle(
                "silvermoon_ranged_option_native",
                new Vector2I(8, 5),
                new[] { ally },
                new[] { enemy }
            );
            Vector2I moonlightSourceCoord = ally.GetAnchorCoord();
            fixture.State.GetCell(moonlightSourceCoord).timed_terrain_effects.Add(
                new BattleTerrainEffectState
                {
                    field_instance_id = "silvermoon_ui_moonlight_field",
                    effect_id = "silvermoon_ui_moonlight",
                    display_name = "人工月光",
                    effect_type = "none",
                    lifetime_policy = "timed",
                    effect_tags = new System.Collections.Generic.List<StringName>
                    {
                        BattleLocalIlluminationRules.MoonlightEffectTag,
                    },
                    power = 3,
                    remaining_tu = 300,
                    field_lifetime_updated_tu = 0,
                }
            );
            fixture.State.timeline.current_tu = 120;
            fixture.State.GetCell(new Vector2I(4, 2)).SetPassable(false);
            fixture.State.MarkMovementGeometryChanged();
            ally.SetAnchorCoord(new Vector2I(0, 4));

            BattleBoardRenderSnapshot boardSnapshot =
                new BattleBoardSnapshotBuilder().Build(fixture.State);
            _test.True(
                boardSnapshot.GetCell(new Vector2I(3, 1))?.LocalIllumination.IsMoonlit == true,
                "月光board snapshot应显示半径3内无遮挡地格。"
            );
            _test.True(
                boardSnapshot.GetCell(new Vector2I(5, 2))?.LocalIllumination.IsMoonlit != true,
                "月光board snapshot应按solid裁剪遮挡后的地格。"
            );
            _test.Eq(
                boardSnapshot.GetCell(moonlightSourceCoord)?.LocalIllumination.RemainingTu ?? 0,
                180,
                "月光board snapshot应显示当前剩余TU。"
            );
            _test.Eq(
                boardSnapshot.GetCell(moonlightSourceCoord)?.LocalIllumination.SourceCoord
                    ?? new Vector2I(-1, -1),
                moonlightSourceCoord,
                "施放者移动后月光board区域应保持原落点。"
            );
            BattleHoverSnapshot moonlightHover = new BattleHudAdapter().BuildHoverPreview(
                fixture.State,
                new Vector2I(3, 1),
                "",
                "",
                Array.Empty<Vector2I>(),
                null
            );
            _test.True(
                moonlightHover.TerrainText.Contains("月光照射")
                    && moonlightHover.TerrainText.Contains("剩余 180 TU")
                    && moonlightHover.TerrainText.Contains("半径 3 格"),
                $"月光地格hover应显示剩余TU与半径，实际：{moonlightHover.TerrainText}"
            );
            panel = PanelScene.Instantiate<BattleMapPanel>();
            Root.AddChild(panel);
            Root.Size = new Vector2I(1280, 720);
            panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            panel.ShowBattle(
                fixture.State,
                ally.GetAnchorCoord(),
                "",
                "",
                "",
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                0,
                Array.Empty<StringName>(),
                ""
            );
            await Frames(12);
            int moonlightCellVisuals = panel._battle_board.FindChildren(
                "LocalMoonlight_*",
                nameof(Sprite2D),
                recursive: true,
                owned: false
            ).Count;
            _test.True(
                moonlightCellVisuals > 1 && moonlightCellVisuals < 25,
                $"正式board应逐格绘制经遮挡裁剪的月光区域，实际视觉格数：{moonlightCellVisuals}"
            );
            panel._apply_snapshot(BuildHudSnapshot());
            await Frames(8);

            VBoxContainer row = panel.GetNode<VBoxContainer>(
                "%EquipmentRangedAugmentRow"
            );
            Label summary = panel.GetNode<Label>("%EquipmentRangedAugmentSummary");
            Button off = panel.GetNode<Button>("%EquipmentRangedAugmentOffButton");
            Button focus = panel.GetNode<Button>("%EquipmentRangedAugmentFocusButton");
            Button scatter = panel.GetNode<Button>("%EquipmentRangedAugmentScatterButton");
            Button confirm = panel.GetNode<Button>("%EquipmentRangedAugmentConfirmButton");
            int selectedMode = -1;
            int modeSignals = 0;
            int confirmSignals = 0;
            panel.battle_equipment_ranged_augment_mode_selected += mode =>
            {
                modeSignals++;
                selectedMode = mode;
            };
            panel.battle_equipment_ranged_scatter_confirmed += () => confirmSignals++;

            BattleEquipmentRangedAugmentOptionSnapshot option = BuildOption(
                remainingUses: 3,
                enhanced: false
            );
            panel.ApplyEquipmentRangedAugmentSelectionForTest(
                new BattleEquipmentRangedAugmentSelectionSnapshot(
                    option,
                    BattleEquipmentRangedAugmentMode.None,
                    "",
                    "",
                    Array.Empty<StringName>(),
                    GameRuntimeBattleSelectionStage.Target
                )
            );
            await Frames(3);
            _test.True(row.IsVisibleInTree(), "银月齐射选择应出现在正式 BattleMapPanel。 ");
            _test.True(
                summary.Text.Contains("+50%")
                    && summary.Text.Contains("2D8")
                    && summary.Text.Contains("剩余 3/战"),
                $"摘要应显示常驻倍率、月辉骰和战斗余量，实际：{summary.Text}"
            );
            _test.True(
                focus.Text.Contains("6D8") && scatter.Text.Contains("3D8/目标"),
                "白天档位应显示集火6D8、散射3D8。"
            );
            focus.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(modeSignals, 1, "集火按钮应发出一个typed模式信号。 ");
            _test.Eq(
                selectedMode,
                (int)BattleEquipmentRangedAugmentMode.Focus,
                "集火按钮应传递Focus枚举值。"
            );

            panel.ApplyEquipmentRangedAugmentSelectionForTest(
                new BattleEquipmentRangedAugmentSelectionSnapshot(
                    BuildOption(remainingUses: 2, enhanced: true),
                    BattleEquipmentRangedAugmentMode.Scatter,
                    "silvermoon_ui_anchor",
                    "训练靶",
                    new StringName[]
                    {
                        "silvermoon_ui_secondary_a",
                        "silvermoon_ui_secondary_b",
                    },
                    GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets
                )
            );
            await Frames(3);
            _test.True(
                focus.Text.Contains("8D8")
                    && scatter.Text.Contains("4D8/目标")
                    && summary.Text.Contains("强化")
                    && summary.TooltipText.Contains("集火：8D8")
                    && summary.TooltipText.Contains("散射：锚点与至多 2 名次目标各 4D8"),
                $"夜间/月光强化档位应由摘要、按钮和完整tooltip共同显示，实际摘要：{summary.Text}；tooltip：{summary.TooltipText}"
            );
            _test.True(
                summary.Text.Contains("剩余 2/战")
                    && confirm.IsVisibleInTree()
                    && confirm.Text.Contains("2/2")
                    && !confirm.Disabled,
                "散射预选应显示实际余量、显式次目标计数和可用确认按钮。"
            );
            _test.True(
                summary.Size.X >= 360.0f
                    && off.Size.X >= 120.0f
                    && focus.Size.X >= 145.0f
                    && scatter.Size.X >= 185.0f
                    && confirm.Size.X >= 165.0f,
                $"1280x720下银月选项必须为完整文案保留可读宽度，实际：摘要 {summary.Size.X:0}px，"
                    + $"不发动 {off.Size.X:0}px，集火 {focus.Size.X:0}px，散射 {scatter.Size.X:0}px，确认 {confirm.Size.X:0}px。"
            );
            confirm.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(confirmSignals, 1, "确认散射应发出一个typed确认信号。 ");

            Rect2 viewportRect = new(Vector2.Zero, Root.Size);
            foreach (Control control in new Control[] { row, summary, off, focus, scatter, confirm })
            {
                Rect2 rect = control.GetGlobalRect();
                _test.True(
                    rect.Size.X > 0 && rect.Size.Y > 0 && viewportRect.Encloses(rect),
                    $"{control.Name} 应完整位于1280x720视口内，实际：{rect}"
                );
            }
            panel.ApplyEquipmentRangedAugmentSelectionForTest(
                new BattleEquipmentRangedAugmentSelectionSnapshot(
                    new BattleEquipmentRangedAugmentOptionSnapshot
                    {
                        ModifierId = "eagle.dive", IsBurst = true, Available = true,
                        RemainingUses = 2, BurstWeaponDiceCopies = 2, BurstBonusDice = Dice(4, 8),
                    }, BattleEquipmentRangedAugmentMode.None, "", "", Array.Empty<StringName>(),
                    GameRuntimeBattleSelectionStage.Target));
            _test.True(summary.Text.Contains("2份主武器骰") && summary.Text.Contains("4D8")
                && summary.Text.Contains("剩余 2/战"), "俯击摘要应显示骰与余量。");
            _test.True(focus.Text.Contains("俯击") && !scatter.Visible, "俯击只展示单体选项。");
            focus.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(selectedMode, (int)BattleEquipmentRangedAugmentMode.Burst, "按钮应发送Burst。");
            panel.ApplyEquipmentRangedAugmentSelectionForTest(
                new BattleEquipmentRangedAugmentSelectionSnapshot(
                    new BattleEquipmentRangedAugmentOptionSnapshot
                    {
                        ModifierId = "eagle.dive", IsBurst = true, Available = false,
                        UnavailableReason = "高差不足", RemainingUses = 1,
                        BurstWeaponDiceCopies = 2, BurstBonusDice = Dice(4, 8),
                    }, BattleEquipmentRangedAugmentMode.None, "", "", Array.Empty<StringName>(),
                    GameRuntimeBattleSelectionStage.Target));
            _test.True(focus.Disabled && summary.TooltipText.Contains("高差不足"), "不可用原因应显示且不可发动。");
            panel.ApplyEquipmentRangedAugmentSelectionForTest(
                new BattleEquipmentRangedAugmentSelectionSnapshot(
                    BuildOption(3, false), BattleEquipmentRangedAugmentMode.None, "", "",
                    Array.Empty<StringName>(), GameRuntimeBattleSelectionStage.Target));
            _test.True(scatter.Visible && focus.Text.Contains("集火"), "切回银月后应恢复散射与集火。");

        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            panel?.QueueFree();
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            fixture?.Dispose();
        }
        RequestTestExit(_test.Finish("Highland Eagle ranged option UI regression"));
    }

    private static BattleEquipmentRangedAugmentOptionSnapshot BuildOption(
        int remainingUses,
        bool enhanced
    ) => new()
    {
        ModifierId = "silvermoon_full_hunt",
        Available = remainingUses > 0,
        RemainingUses = remainingUses,
        MainDirectDamageMultiplierPercent = 150,
        FirstHitBonusDice = Dice(2, 8),
        FocusDice = Dice(6, 8),
        EnhancedFocusDice = Dice(8, 8),
        ScatterDice = Dice(3, 8),
        EnhancedScatterDice = Dice(4, 8),
        ScatterRadius = 2,
        AdditionalTargetLimit = 2,
        Enhanced = enhanced,
    };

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

    private async System.Threading.Tasks.Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static BattleHudSnapshot BuildHudSnapshot() =>
        new(
            "战斗地图",
            "",
            new BattleHudRoundBadgeSnapshot("TU 12", "READY 1"),
            "手动",
            Array.Empty<BattleHudQueueEntrySnapshot>(),
            null,
            "技能矩阵",
            "",
            "选择远程射击",
            new[]
            {
                new BattleHudSkillSlotSnapshot(
                    0,
                    false,
                    skillEntryId: "archer_arrow_rain",
                    skillId: "archer_arrow_rain",
                    displayName: "精准射击",
                    shortName: "精准",
                    iconKey: "archer_arrow_rain",
                    hotkey: "1",
                    accentColor: Colors.LightSkyBlue
                ),
            },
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
            "选择技能后指定目标",
            Array.Empty<string>(),
            new BattleHudEquipmentPanelSnapshot(
                "",
                "",
                "",
                "",
                0,
                false,
                "",
                null,
                null,
                ""
            )
        );

    private async System.Threading.Tasks.Task CaptureIfRequested()
    {
        string directory = OS.GetEnvironment(
            "MAGIC_SILVERMOON_RANGED_OPTION_CAPTURE_DIR"
        ).Trim();
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
            return;
        if (!Path.IsPathRooted(directory))
            throw new InvalidOperationException(
                "MAGIC_SILVERMOON_RANGED_OPTION_CAPTURE_DIR must be absolute."
            );
        string repoRoot = ProjectSettings.GlobalizePath("res://").TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar
        );
        string fullDirectory = Path.GetFullPath(directory);
        if (fullDirectory.StartsWith(repoRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Silvermoon UI captures must stay outside the repository."
            );
        Directory.CreateDirectory(fullDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(
            capture.SavePng(
                Path.Combine(fullDirectory, "silvermoon_ranged_option_1280x720.png")
            ),
            Error.Ok,
            "native BattleMapPanel ranged option capture should save successfully"
        );
    }
}
