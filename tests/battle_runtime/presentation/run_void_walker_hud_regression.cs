using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using VoidWalkerFixture = run_void_walker_runtime_regression.VoidWalkerRuntimeFixture;

public partial class run_void_walker_hud_regression : LifecycleTestSceneTree
{
    private const string ToggleSkill = "equipment_void_walker_toggle_evasion";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        VoidWalkerFixture fixture = null;
        BattleMapPanel panel = null;
        GameSession session = null;
        GameRuntimeFacade facade = null;
        using var adapter = new BattleHudAdapter();
        try
        {
            Root.Size = new Vector2I(1920, 1080);
            fixture = VoidWalkerFixture.Build();
            fixture.Source.display_name = "虚空行者";
            var context = new SnapshotTestRuntime
            {
                BattleState = fixture.State, BattleRuntime = fixture.Runtime,
                SkillDefinitions = fixture.Snapshot.Skills, ItemDefinitions = fixture.Snapshot.Items,
                GearSetDefinitions = fixture.Snapshot.GearSets, TraitDefinitions = fixture.Snapshot.Traits,
                EquipmentAbilityBindings = fixture.Snapshot.EquipmentAbilityBindings, WorldStep = 0,
            };
            adapter.SetupRuntimeContext(context);
            BattleHudSnapshot Snapshot(string selectedEntry = "") => adapter.BuildSnapshot(
                fixture.State, fixture.Source.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                0, Array.Empty<StringName>(), "", "虚空行者 · 状态与技能", null, selectedEntry);
            BattleHudSkillSlotSnapshot Toggle(BattleHudSnapshot snapshot) =>
                snapshot.SkillSlots.Single(slot => slot.SkillId == ToggleSkill);

            BattleHudSnapshot initial = Snapshot();
            _test.Eq(Toggle(initial).DisplayName, "自动闪步：开（2/2）", "生产套装默认显示自动闪步开启及每战两次。");
            var unavailableRelease = initial.SkillSlots.Single(slot => slot.SkillId == "equipment_void_walker_release_force");
            _test.True(unavailableRelease.IsDisabled && unavailableRelease.DisabledReason == "尚未储存法术能量，或能量已消散。",
                "空储能的释能入口应显示具体中文不可用原因。");
            var unavailableEnd = initial.SkillSlots.Single(slot => slot.SkillId == "equipment_void_walker_end_void_incarnation");
            _test.True(unavailableEnd.IsDisabled && unavailableEnd.DisabledReason == "当前未处于可结束的形态。",
                "未进入化身时，结束入口应显示具体中文不可用原因。");
            int apBefore = fixture.Source.GetCurrentAp();
            using (fixture.Execute(fixture.BuildEquipmentUnitCommand(ToggleSkill, fixture.Source))) { }
            _test.Eq(fixture.Source.GetCurrentAp(), apBefore, "正式切换命令不消耗AP。");
            _test.Eq(Toggle(Snapshot()).DisplayName, "自动闪步：关（2/2）", "正式切换后HUD显示关闭，次数保持不变。");

            panel = GD.Load<PackedScene>("res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
            Root.AddChild(panel);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            facade = new GameRuntimeFacade();
            facade.Setup(session);
            panel.SetupRuntimeContext(null, facade);
            panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            panel.ShowBattle(fixture.State, fixture.Source.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
            ulong deadline = Time.GetTicksMsec() + 5000;
            while (panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await NextFrame();
            _test.False(panel.IsLoadingBattle(), "正式BattleMapPanel应完成地图揭示。");
            panel._apply_snapshot(Snapshot());
            await Frames(3);

            using (fixture.CastEquipmentUnit(ToggleSkill, fixture.Source)) { }
            using (fixture.CastEquipmentUnit("equipment_void_walker_absorb_spell", fixture.Source)) { }
            var preparation = Snapshot().FocusUnit.StatusEffects.Single(s => s.StatusId == "prepared_spell_absorption");
            _test.Eq(preparation.Label, "吞法封印", "正式吞法准备显示对应状态。");
            _test.True(preparation.RemainingTu > 0, "吞法准备公开剩余期限。");

            // Arrange the attacker adjacent so the formal incoming spell has a safety-improving blink.
            _test.True(fixture.Runtime.GetGridService().PlaceUnit(fixture.State, fixture.Enemy, new Vector2I(2, 3), true),
                "攻击者可放置在相邻的合法空格。");
            using (fixture.CastKnownUnit("mage_cinder_bolt", fixture.Enemy, fixture.Source)) { }
            using (fixture.CastEquipmentUnit("equipment_void_walker_void_incarnation", fixture.Source)) { }
            fixture.BeginAction(fixture.Source);
            BattleHudSnapshot current = Snapshot();
            _test.Eq(Toggle(current).DisplayName, "自动闪步：开（1/2）", "正式来袭法术触发闪步后，HUD扣除一次。");
            var form = current.FocusUnit.StatusEffects.Single(s => s.Label == "虚空化身");
            _test.Eq(form.RemainingTu, 300, "正式化身命令展示300TU期限。");
            _test.True(form.TooltipText.Contains("剩余穿墙额度 1"), "化身详情公开剩余一次穿墙额度。");
            var empowerment = current.FocusUnit.StatusEffects.Single(s => s.StatusId == "teleport_spell_empowerment");
            _test.True(empowerment.RemainingTu == 60 && empowerment.TooltipText.Contains("+30%"),
                "正式成功闪步展示60TU的下一次伤害法术强化。");
            var energy = current.FocusUnit.StatusEffects.Single(s => s.StatusId == "stored_spell_energy");
            _test.Eq(energy.Label, "吞法储能 18", "正式余烬飞弹吸收结果展示18点能量。");
            _test.True(current.SkillSlots.Single(s => s.SkillId == "equipment_void_walker_release_force").DisplayName.Contains("18"),
                "虚空释能技能名称显示当前储能值。");

            panel._apply_snapshot(current);
            panel.UpdateHoverPreview(fixture.State, fixture.Source.GetAnchorCoord(), Array.Empty<Vector2I>(), "", "");
            await Frames(4);
            _test.True(panel.hover_overlay.Visible, "正式悬停面板显示穿戴者详情。");
            string hoverText = Text(panel.hover_overlay);
            _test.True(hoverText.Contains("虚空化身") && hoverText.Contains("剩余 300 TU")
                && hoverText.Contains("剩余穿墙额度 1") && hoverText.Contains("+30%") && hoverText.Contains("吞法储能 18"),
                $"正式状态详情应完整承接typed投影，actual={hoverText}");
            _test.True(new Rect2(Vector2.Zero, Root.Size).Encloses(panel.hover_overlay.GetGlobalRect()),
                "正式状态详情框应位于1920×1080视口内。");
            await CaptureIfRequested("void_walker_status_top.png");
            ScrollContainer statusScroll = panel.hover_overlay.FindChildren("StatusScroll", "ScrollContainer", true, false)
                .OfType<ScrollContainer>().Single();
            statusScroll.ScrollVertical = (int)statusScroll.GetVScrollBar().MaxValue;
            await Frames(3);
            await CaptureIfRequested("void_walker_status_energy.png");

            // The existing skill icon owns the hover tooltip; no test-only label is introduced.
            BattleHudSkillSlotSnapshot toggle = Toggle(current);
            panel._apply_snapshot(Snapshot(toggle.SkillEntryId));
            panel.hover_overlay.Hide();
            await Frames(3);
            var buttons = panel.skill_grid.FindChildren("*", "Button", true, false).OfType<BattleSkillSlotButton>().ToArray();
            BattleSkillSlotButton button = buttons[toggle.Index % 20];
            button.EmitSignal(Control.SignalName.MouseEntered);
            deadline = Time.GetTicksMsec() + 1500;
            Control tooltip;
            do { await NextFrame(); tooltip = FindSkillTooltip(panel); }
            while (tooltip == null && Time.GetTicksMsec() < deadline);
            _test.True(tooltip != null && Text(tooltip).Contains("自动闪步：开（1/2）"),
                "正式技能图标悬停详情应显示动态开关及剩余次数。");
            await CaptureIfRequested("void_walker_toggle_skill.png");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            if (GodotObject.IsInstanceValid(panel)) panel.QueueFree();
            try { await NextFrame(); }
            catch (Exception exception) { _test.Fail($"Void Walker HUD cleanup failed: {exception}"); }
            fixture?.Dispose();
            facade?.Dispose();
            session?.UnloadActiveWorld();
            session?.Dispose();
            RequestTestExit(_test.Finish("Void Walker HUD regression"));
        }
    }

    private static string Text(Node node) => string.Join("\n", node.FindChildren("*", "Label", true, false)
        .OfType<Label>().Select(label => label.Text));
    private static Control FindSkillTooltip(Node node)
    {
        if (node is BattleSkillTooltipPanel tooltip) return tooltip;
        foreach (Node child in node.GetChildren())
            if (FindSkillTooltip(child) is { } found) return found;
        return null;
    }
    private async Task NextFrame() => await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await NextFrame(); }
    private async Task CaptureIfRequested(string filename)
    {
        string directory = OS.GetEnvironment("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR").Trim();
        if (directory.Length == 0 || DisplayServer.GetName() == "headless") return;
        if (!Path.IsPathRooted(directory)) throw new InvalidOperationException("Capture directory must be absolute.");
        string full = Path.GetFullPath(directory);
        string repository = Path.GetFullPath(ProjectSettings.GlobalizePath("res://")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full.Equals(repository, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(repository + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Void Walker native captures must stay outside the repository.");
        Directory.CreateDirectory(full);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(capture.SavePng(Path.Combine(full, filename)), Error.Ok, $"Native HUD capture saves {filename}.");
    }
}
