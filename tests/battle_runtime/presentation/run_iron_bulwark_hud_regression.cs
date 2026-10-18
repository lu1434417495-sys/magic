using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_iron_bulwark_hud_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene BattlePanelScene = GD.Load<PackedScene>(
        "res://scenes/ui/battle_map_panel.tscn"
    );
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        IronBulwarkBattleFixture fixture = null;
        BattleMapPanel panel = null;
        GameSession hudSession = null;
        GameRuntimeFacade hudRuntime = null;
        try
        {
            Root.Size = new Vector2I(1920, 1080);
            fixture = new IronBulwarkBattleFixture();
            BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
            wearer.ControlModeKind = BattleUnitControlMode.Manual;
            wearer.SetFacing(BattleFacing.East);
            BattleUnitState nearAllyA = IronBulwarkBattleFixture.Unit(
                "iron_bulwark_hud_ally_a",
                "player",
                new Vector2I(4, 3)
            );
            nearAllyA.display_name = "盾卫甲";
            BattleUnitState nearAllyB = IronBulwarkBattleFixture.Unit(
                "iron_bulwark_hud_ally_b",
                "player",
                new Vector2I(3, 5)
            );
            nearAllyB.display_name = "盾卫乙";
            BattleUnitState farAlly = IronBulwarkBattleFixture.Unit(
                "iron_bulwark_hud_ally_far",
                "player",
                new Vector2I(8, 8)
            );
            farAlly.display_name = "远处友军";
            BattleUnitState enemy = IronBulwarkBattleFixture.Unit(
                "iron_bulwark_hud_enemy",
                "enemy",
                new Vector2I(7, 3)
            );
            fixture.Start(new[] { wearer, nearAllyA, nearAllyB, farAlly }, new[] { enemy });

            StringName holdSkill = "equipment_iron_bulwark_hold_ground";
            BattleCommand hold = fixture.Command(holdSkill, wearer);
            BattlePreview holdPreview = fixture.Runtime.PreviewCommand(hold);
            try
            {
                _test.True(holdPreview.allowed, "坚守阵地正式命令应可用于构造HUD状态。");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(holdPreview);
            }
            using (BattleEventBatch batch = fixture.Runtime.IssueCommand(hold))
                _test.True(batch != null, "坚守阵地正式命令应建立HUD可读预备状态。");

            StringName formSkill = "equipment_iron_bulwark_fortress_form";
            BattleCommand form = fixture.Command(formSkill, wearer);
            BattlePreview formPreview = fixture.Runtime.PreviewCommand(form);
            try
            {
                _test.True(formPreview.allowed, "移动要塞正式命令应可用于构造HUD状态。");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(formPreview);
            }
            using (BattleEventBatch batch = fixture.Runtime.IssueCommand(form))
                _test.True(batch != null, "移动要塞正式命令应建立HUD可读状态。");

            string formalSummary = BattleEquipmentDefensePresentation.BuildSummary(fixture.State, wearer);
            _test.True(formalSummary.Contains("固守未生效")
                && formalSummary.Contains("本次防守机会可用")
                && formalSummary.Contains("堡垒形态 300 TU")
                && formalSummary.Contains("低血恢复今日可用"),
                $"正式铁壁防守摘要应公开驻足、机会、形态和低血次数，actual={formalSummary}");
            _test.True(formalSummary.Contains("坚守保护：当前朝向右前，前方90°来袭可防守")
                && formalSummary.Contains("堡垒自动保护：当前朝向右前，前方90°来袭可防守")
                && formalSummary.Contains("2格内可能受益友方：盾卫甲、盾卫乙")
                && formalSummary.Contains("每次至多3名，需与穿戴者在同次攻击中受击")
                && !formalSummary.Contains("远处友军"),
                $"typed防守摘要应说明朝向、正面扇区、范围候选、名额与同次受击条件，actual={formalSummary}");

            panel = BattlePanelScene.Instantiate<BattleMapPanel>();
            Root.AddChild(panel);
            hudSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            hudRuntime = new GameRuntimeFacade();
            hudRuntime.Setup(hudSession);
            panel.SetupRuntimeContext(null, hudRuntime);
            panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            panel.ShowBattle(
                fixture.State,
                wearer.GetAnchorCoord(),
                "",
                "",
                "",
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                0,
                Array.Empty<StringName>(),
                ""
            );
            long revealDeadlineMsec = (long)Time.GetTicksMsec() + 5000L;
            while (panel.IsLoadingBattle() && (long)Time.GetTicksMsec() < revealDeadlineMsec)
                await NextFrame();
            _test.False(panel.IsLoadingBattle(), "BattleMapPanel应完成正式揭示后再验证铁壁HUD。");

            Button open = panel.equipment_button_slot.GetNode<Button>("BattleEquipmentButton");
            open.EmitSignal(Button.SignalName.Pressed);
            await Frames(3);
            Control overlay = panel.GetNode<Control>("HudRoot/BattleEquipmentOverlay");
            Label summaryLabel = panel._battle_equipment_summary_label;
            _test.True(overlay.Visible && summaryLabel.IsVisibleInTree(), "正式战中装备面板应显示防守摘要标签。");
            _test.True(summaryLabel.Text.Contains(formalSummary),
                $"BattleMapPanel正式装备摘要应包含typed防守摘要全文，actual={summaryLabel.Text}");
            var labels = overlay.FindChildren("*", "Label", recursive: true, owned: false);
            _test.True(labels.OfType<Label>().Any(label => label.Text.Contains("铁壁要塞头盔")),
                "正式内容目录应把头部装备ID显示为中文装备名。");
            Rect2 viewport = new(Vector2.Zero, Root.Size);
            _test.True(summaryLabel.GetGlobalRect().Size.Y > 0
                && viewport.Encloses(summaryLabel.GetGlobalRect()),
                "铁壁防守摘要应在1920×1080正式视口内完整排版，不得越界。");
            await CaptureIfRequested("iron_bulwark_hud.png");
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            if (GodotObject.IsInstanceValid(panel))
                panel.QueueFree();
            try
            {
                await NextFrame();
            }
            catch (Exception cleanupException)
            {
                _test.Fail($"Iron Bulwark HUD cleanup failed: {cleanupException}");
            }
            fixture?.Dispose();
            hudRuntime?.Dispose();
            hudSession?.UnloadActiveWorld();
            hudSession?.Dispose();
            RequestTestExit(_test.Finish("Iron Bulwark HUD regression"));
        }
    }

    private async Task NextFrame() => await ToSignal(this, SceneTree.SignalName.ProcessFrame);

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await NextFrame();
    }

    private async Task CaptureIfRequested(string fileName)
    {
        string directory = OS.GetEnvironment("MAGIC_IRON_BULWARK_HUD_CAPTURE_DIR").Trim();
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
            return;
        if (!Path.IsPathRooted(directory))
            throw new InvalidOperationException("MAGIC_IRON_BULWARK_HUD_CAPTURE_DIR must be absolute.");
        string repositoryRoot = ProjectSettings.GlobalizePath("res://").TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar
        );
        string fullDirectory = Path.GetFullPath(directory);
        if (fullDirectory.StartsWith(repositoryRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Iron Bulwark native captures must stay outside the repository.");
        Directory.CreateDirectory(fullDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(capture.SavePng(Path.Combine(fullDirectory, fileName)), Error.Ok,
            $"Iron Bulwark native HUD capture should save: {fileName}");
    }
}
