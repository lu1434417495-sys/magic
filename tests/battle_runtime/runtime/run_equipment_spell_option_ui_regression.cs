using System;
using System.IO;
using Godot;

public partial class run_equipment_spell_option_ui_regression : LifecycleTestSceneTree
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
                "equipment_option_ally",
                "player",
                new Vector2I(2, 2)
            );
            BattleUnitState enemy = BattleTestFixture.BuildUnit(
                "equipment_option_enemy",
                "enemy",
                new Vector2I(5, 2)
            );
            fixture = BattleTestFixture.CreateFlatBattle(
                "equipment_option_native",
                new Vector2I(8, 5),
                new[] { ally },
                new[] { enemy }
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
            panel._apply_snapshot(BuildHudSnapshot());
            await Frames(8);

            CheckButton toggle = panel.GetNode<CheckButton>(
                "%EquipmentSpellOptionToggle"
            );
            HBoxContainer header = panel.GetNode<HBoxContainer>("%SkillHeader");
            int toggleSignals = 0;
            bool lastEnabled = false;
            CheckButton prepared = panel.GetNode<CheckButton>("%PreparedSpellOptionToggle");
            int preparedSignals = 0;
            panel.battle_prepared_spell_option_toggled += _ => preparedSignals++;
            panel.battle_equipment_spell_option_toggled += enabled =>
            {
                toggleSignals++;
                lastEnabled = enabled;
            };

            panel.ApplyEquipmentSpellOptionForTest(
                new BattleEquipmentSpellOptionSnapshot(
                    "burning_ring_optional",
                    1,
                    6,
                    3,
                    true,
                    false
                ) { Prepared = new("prepared-probe", 50, 2, true) }
            );
            await Frames(3);
            _test.True(
                header.IsVisibleInTree() && toggle.IsVisibleInTree(),
                "available option should be visible through the production skill HUD tree"
            );
            Rect2 toggleRect = toggle.GetGlobalRect();
            Rect2 viewportRect = new(Vector2.Zero, Root.Size);
            _test.True(
                toggleRect.Size.X > 0
                    && toggleRect.Size.Y > 0
                    && viewportRect.Encloses(toggleRect),
                $"checkbox should have a visible rect inside the viewport: {toggleRect}"
            );
            _test.True(!toggle.ButtonPressed, "option should render unchecked by default");
            _test.True(
                toggle.Text.Contains("+1D6") && toggle.Text.Contains("3"),
                "checkbox should show the bonus dice and remaining daily uses"
            );
            _test.True(
                toggle.Text == "燃烧强化 +1D6（剩余 3 次）"
                    && toggle.TooltipText.Contains("每个目标的首次火焰伤害")
                    && toggle.TooltipText.Contains("不额外消耗 AP/MP"),
                "compact checkbox text and full tooltip should use player-facing terms"
            );

            toggle.ButtonPressed = true;
            _test.Eq(toggleSignals, 1, "manual checkbox input should emit one typed signal");
            _test.True(lastEnabled, "checkbox signal should carry the selected value");
            _test.True(prepared.IsVisibleInTree() && viewportRect.Encloses(prepared.GetGlobalRect()),
                "The independent preparation option fits beside the existing spell option in the production HUD.");
            _test.True(prepared.Text.Contains("50%") && prepared.Text.Contains("2"),
                "Preparation explains the discount and remaining battle allowance.");
            prepared.ButtonPressed = true;
            _test.Eq(preparedSignals, 1, "Preparation input emits its own typed signal.");
            _test.True(toggle.ButtonPressed, "Selecting preparation preserves the optional damage selection.");
            panel.ApplyEquipmentSpellOptionForTest(new("burning_ring_optional", 1, 6, 3, true, true)
            { Prepared = new("prepared-probe", 50, 0, false, true) });
            _test.True(prepared.Visible && prepared.Disabled && !prepared.ButtonPressed && prepared.Text.Contains("0"),
                "Exhausted preparation shows zero remaining and clears only its own selection.");
            _test.True(toggle.ButtonPressed, "Exhausting preparation preserves optional damage.");
            panel.ApplyEquipmentSpellOptionForTest(new("burning_ring_optional", 1, 6, 3, true, true)
            { Prepared = new("prepared-probe", 50, 1, true, true) });
            _test.Eq(preparedSignals, 1, "Refreshing preparation from its projection does not emit input signals.");

            panel.ApplyEquipmentInsightSelection(new BattleEquipmentInsightSelection(
                "marked_enemy",
                new[] { new BattleEquipmentInsightTargetOption("marked_enemy", "被洞见标记的敌人", 80) }
            ));
            await Frames(3);
            OptionButton insight = panel.GetNode<OptionButton>("%EquipmentInsightTarget");
            _test.True(insight.IsVisibleInTree() && viewportRect.Encloses(insight.GetGlobalRect()),
                "Insight choice should be visible inside the production skill HUD.");
            _test.Eq(insight.ItemCount, 2, "Insight offers automatic choice and the observed marked target.");
            _test.Eq(insight.Selected, 1, "The HUD retains the explicit target selection.");
            _test.True(insight.GetItemText(1).Contains("80 TU"), "The choice explains mark expiry.");
            panel.ApplyEquipmentMeleeSelectionForTest(BattleEquipmentMeleeSelectionSnapshot.Empty,
                new BattleHudEquipmentMeleeStatusSnapshot(true, 0, 0, 0, 0,
                    "可观察洞见 1 · 最近 80 TU · 洞见返还余 2 次 · 冷却 20 TU · 深渊仪式余 240 TU · "
                    + "洞察 6 格：位置与阵营共享；仅本人攻击消除隐形劣势；烟雾/墙仍阻挡 · 召唤准备余 60 TU · 准备授权余 2 次"));
            await Frames(3);
            Label equipmentStatus = panel.GetNode<Label>("%EquipmentMeleeStatusLabel");
            _test.True(equipmentStatus.IsVisibleInTree() && viewportRect.Encloses(equipmentStatus.GetGlobalRect()),
                "Equipment runtime summary stays inside the production skill HUD.");
            _test.True(equipmentStatus.TooltipText.Contains("深渊仪式余 240 TU")
                && equipmentStatus.TooltipText.Contains("烟雾/墙仍阻挡")
                && !equipmentStatus.TooltipText.Contains("当前可放电"),
                "The tooltip preserves the complete ritual summary without unrelated electric-charge text.");
            await CaptureIfRequested();
            panel.ApplyEquipmentInsightSelection(BattleEquipmentInsightSelection.Empty);
            _test.True(!insight.Visible, "Expired or unavailable insight options disappear.");

            panel.ApplyEquipmentSpellOptionForTest(
                new BattleEquipmentSpellOptionSnapshot(
                    "burning_ring_optional",
                    1,
                    6,
                    0,
                    false,
                    true
                )
            );
            _test.True(
                !header.Visible && !toggle.Visible && !toggle.ButtonPressed,
                "spent or unequipped option should disappear and clear its visual selection"
            );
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
        RequestTestExit(_test.Finish("Equipment spell option UI regression"));
    }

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
            "选择火焰法术",
            new[]
            {
                new BattleHudSkillSlotSnapshot(
                    0,
                    false,
                    skillEntryId: "mage_fireball",
                    skillId: "mage_fireball",
                    displayName: "火球术",
                    shortName: "火球",
                    iconKey: "mage_fireball",
                    hotkey: "1",
                    accentColor: Colors.OrangeRed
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
            "MAGIC_EQUIPMENT_SPELL_OPTION_CAPTURE_DIR"
        ).Trim();
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
            return;
        if (!Path.IsPathRooted(directory))
            throw new InvalidOperationException(
                "MAGIC_EQUIPMENT_SPELL_OPTION_CAPTURE_DIR must be absolute."
            );
        string repoRoot = ProjectSettings.GlobalizePath("res://").TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar
        );
        string fullDirectory = Path.GetFullPath(directory);
        if (fullDirectory.StartsWith(repoRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Equipment spell option captures must stay outside the repository."
            );
        Directory.CreateDirectory(fullDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(
            capture.SavePng(Path.Combine(fullDirectory, "equipment_spell_option_1280x720.png")),
            Error.Ok,
            "native BattleMapPanel option capture should save successfully"
        );
    }
}
