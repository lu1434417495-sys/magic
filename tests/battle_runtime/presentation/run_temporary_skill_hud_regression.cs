using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_temporary_skill_hud_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        TemporarySkillRuntimeFixture fixture = null;
        BattleMapPanel panel = null;
        GameSession session = null;
        GameRuntimeFacade facade = null;
        using var adapter = new BattleHudAdapter();
        try
        {
            Root.Size = new Vector2I(1920, 1080);
            fixture = new TemporarySkillRuntimeFixture();
            fixture.Actor.display_name = "永恒学徒";
            using (fixture.Execute(fixture.UnitCommand(fixture.Actor, fixture.EquipmentEntry("study_blur"), fixture.Actor))) { }
            var temporary = fixture.TemporaryEntry("mage_blur");
            var context = new SnapshotTestRuntime
            {
                BattleState = fixture.State, BattleRuntime = fixture.Runtime,
                SkillDefinitions = fixture.Skills, ItemDefinitions = fixture.Snapshot.Items,
                GearSetDefinitions = fixture.Snapshot.GearSets, TraitDefinitions = fixture.Snapshot.Traits,
                EquipmentAbilityBindings = fixture.Bindings, WorldStep = 0,
            };
            adapter.SetupRuntimeContext(context);
            BattleHudSnapshot Snapshot() => adapter.BuildSnapshot(fixture.State, fixture.Actor.GetAnchorCoord(),
                "", "", "", Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "永恒学徒 · 临时研习", null,
                temporary.EntryRef.SkillEntryId);
            var snapshot = Snapshot();
            var slot = snapshot.SkillSlots.Single(value => value.SkillEntryId == temporary.EntryRef.SkillEntryId);
            _test.Eq(slot.SourceKind, "temporary_study", "HUD distinguishes temporary grants from learned skills.");
            _test.Eq(slot.SkillLevel, 5, "HUD shows the frozen study level.");
            _test.True(slot.IsBattleOnly && slot.Tooltip.Mastery == null, "Temporary spells expose no permanent mastery progress.");
            _test.Eq(slot.Tooltip.TemporarySkill.OriginLabel, "研习", "HUD exposes the temporary grant origin.");
            _test.Eq(slot.Tooltip.TemporarySkill.RemainingUses, 1, "HUD exposes remaining spell uses.");
            _test.Eq(slot.Tooltip.TemporarySkill.ExpiresAtTu, temporary.TemporaryExpiresAtTu, "HUD exposes the absolute TU deadline.");
            _test.Eq(slot.Tooltip.Costs.MpCost, 40, "HUD uses the actual 20 percent equipment reduction with upward rounding.");
            _test.Eq(slot.Tooltip.Costs.CooldownTu, 160, "HUD retains the original skill cooldown.");
            fixture.Actor.AddKnownActiveSkill("mage_blur");
            fixture.Actor.SetKnownSkillLevelTyped("mage_blur", 1);
            fixture.Actor.SetCurrentMp(40);
            var exactHigherGrant = Snapshot().SkillSlots.Single(value => value.SkillEntryId == temporary.EntryRef.SkillEntryId);
            _test.False(exactHigherGrant.IsDisabled, "A higher-level temporary entry is available at its exact 40 MP cost.");
            fixture.Actor.SetCurrentMp(19);
            _test.True(Snapshot().SkillSlots.Single(value => value.SkillEntryId == temporary.EntryRef.SkillEntryId).IsDisabled,
                "One MP below even the prepared temporary entry's price is rejected.");
            fixture.Actor.SetKnownSkillLevelTyped("mage_blur", 7);
            fixture.Actor.SetCurrentMp(40);
            _test.False(Snapshot().SkillSlots.Single(value => value.SkillEntryId == temporary.EntryRef.SkillEntryId).IsDisabled,
                "A lower-level frozen grant also uses its own exact MP price beside a learned level-seven entry.");
            fixture.Actor.SetCurrentMp(19);
            _test.True(Snapshot().SkillSlots.Single(value => value.SkillEntryId == temporary.EntryRef.SkillEntryId).IsDisabled,
                "A cheaper high-level learned entry cannot lower the selected grant's prepared price.");
            fixture.Actor.SetCurrentMp(500);
            snapshot = Snapshot();
            slot = snapshot.SkillSlots.Single(value => value.SkillEntryId == temporary.EntryRef.SkillEntryId);
            var preparation = snapshot.SkillSlots.Single(value => value.SkillId == "equipment_eternal_apprentice_study_blur");
            _test.Eq(preparation.Tooltip.TemporaryPreparation.TargetSkillName, fixture.Skills["mage_blur"].DisplayName,
                "Preparation names its configured target spell.");
            _test.Eq(preparation.Tooltip.TemporaryPreparation.FrozenLevel, 5, "Preparation projects its frozen grade.");
            _test.Eq(preparation.Tooltip.TemporaryPreparation.MaximumUses, 1, "Preparation projects its cast count.");
            _test.Eq(preparation.Tooltip.TemporaryPreparation.DurationTu, 300, "Preparation projects its grant lifetime.");
            _test.True(preparation.Description.Contains("冻结等级 5") && preparation.Tooltip.LevelEffect.Contains("300 TU"),
                "Both description and current effect text expose preparation specifications.");
            _test.Eq(preparation.Tooltip.TemporaryPreparation.ModeLabel, "满套：本战", "Preparation identifies its frozen mode.");
            _test.Eq(preparation.Tooltip.TemporaryPreparation.RemainingPages, 1, "One of two pages remains after signature.");
            var copy = snapshot.SkillSlots.Single(value => value.SkillId == "equipment_eternal_apprentice_copy_blur");
            _test.True(!copy.Tooltip.TemporaryPreparation.HasObservedLevel && copy.Tooltip.LevelEffect.Contains("尚未观察"),
                "Unobserved copy shows an upper bound rather than fabricating a frozen level.");
            fixture.Actor.TemporarySkills.Observe("mage_blur", 0, 0, 4);
            var zeroCopy = Snapshot().SkillSlots.Single(value => value.SkillId == "equipment_eternal_apprentice_copy_blur");
            _test.True(zeroCopy.Tooltip.TemporaryPreparation.HasObservedLevel
                && zeroCopy.Tooltip.TemporaryPreparation.FrozenLevel == 0,
                "Observed level zero remains level zero in copy information.");

            panel = GD.Load<PackedScene>("res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
            Root.AddChild(panel);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            facade = new GameRuntimeFacade();
            facade.Setup(session);
            panel.SetupRuntimeContext(null, facade);
            panel.SetupHudContext(context);
            panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            panel.ShowBattle(fixture.State, fixture.Actor.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
            ulong deadline = Time.GetTicksMsec() + 5000;
            while (panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await Frame();
            _test.False(panel.IsLoadingBattle(), "The production battle panel finishes map reveal.");
            panel._apply_snapshot(snapshot);
            await Frames(4);
            var buttons = panel.skill_grid.FindChildren("*", "Button", true, false).OfType<BattleSkillSlotButton>().ToArray();
            var button = buttons[slot.Index % 20];
            button.EmitSignal(Control.SignalName.MouseEntered);
            Control tooltip = null;
            deadline = Time.GetTicksMsec() + 1500;
            while (tooltip == null && Time.GetTicksMsec() < deadline) { await Frame(); tooltip = FindTooltip(panel); }
            _test.True(tooltip != null, "The existing skill-list button opens the production tooltip.");
            if (tooltip != null)
            {
                string text = Text(tooltip);
                _test.True(text.Contains("等级 5") && text.Contains("研习") && text.Contains("剩余 1 次")
                    && text.Contains($"截止 {temporary.TemporaryExpiresAtTu} TU") && text.Contains("40 MP"),
                    "Native tooltip renders origin, frozen level, uses, deadline and actual MP.");
                _test.True(text.Contains("不获得熟练度"), "Temporary use is not described as learned growth.");
                _test.True(new Rect2(Vector2.Zero, Root.Size).Encloses(tooltip.GetGlobalRect()),
                    "The temporary tooltip remains within the native 1920 by 1080 viewport.");
                await Capture("temporary_study_tooltip.png");
            }
            button.EmitSignal(Control.SignalName.MouseExited);
            await Frames(2);
            fixture.Actor.SetCurrentMp(0);
            var blockedSnapshot = Snapshot();
            var blocked = blockedSnapshot.SkillSlots.Single(value => value.SkillEntryId == temporary.EntryRef.SkillEntryId);
            _test.True(blocked.IsDisabled && !string.IsNullOrWhiteSpace(blocked.DisabledReason),
                "Insufficient resources retain an explicit disabled reason.");
            _test.Eq(blocked.Tooltip.Costs.MpCost, 40, "Disabled entries still show their actual price.");
            _test.Eq(slot.Tooltip.TemporarySkill.RemainingUses, 1, "Old detached tooltip snapshots remain stable.");
            panel._apply_snapshot(blockedSnapshot);
            await Frames(4);
            buttons = panel.skill_grid.FindChildren("*", "Button", true, false).OfType<BattleSkillSlotButton>().ToArray();
            button = buttons[blocked.Index % 20];
            button.EmitSignal(Control.SignalName.MouseEntered);
            tooltip = null;
            deadline = Time.GetTicksMsec() + 1500;
            while (tooltip == null && Time.GetTicksMsec() < deadline) { await Frame(); tooltip = FindTooltip(panel); }
            var discard = tooltip?.FindChildren("DiscardTemporarySkill", "Button", true, false).OfType<Button>().SingleOrDefault();
            _test.True(discard != null && discard.MouseFilter == Control.MouseFilterEnum.Stop,
                "A disabled casting entry still offers an explicit interactive discard button.");
            if (discard != null)
            {
                int ap = fixture.Actor.GetCurrentAp();
                discard.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(3);
                _test.True(fixture.Actor.TemporarySkills.FindGrant(temporary.TemporaryGrantId) == null,
                    "The production tooltip discard callback removes the selected grant.");
                _test.Eq(fixture.Actor.GetCurrentAp(), ap, "HUD discard costs no AP.");
                _test.Eq(fixture.Actor.GetCurrentMp(), 0, "HUD discard does not refund MP.");
                _test.True(fixture.EquipmentEntry("study_blur").IsSelectable,
                    "Discard preserves the second page while never refunding the first.");
            }
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally
        {
            if (GodotObject.IsInstanceValid(panel)) panel.QueueFree();
            try { await Frame(); } catch (Exception error) { _test.Fail(error.ToString()); }
            fixture?.Dispose();
            facade?.Dispose();
            session?.UnloadActiveWorld();
            session?.Dispose();
            RequestTestExit(_test.Finish("Temporary skill HUD regression"));
        }
    }

    private static string Text(Node node) => string.Join("\n", node.FindChildren("*", "Label", true, false).OfType<Label>().Select(label => label.Text));
    private static Control FindTooltip(Node node)
    {
        if (node is BattleSkillTooltipPanel tooltip) return tooltip;
        foreach (Node child in node.GetChildren()) if (FindTooltip(child) is { } found) return found;
        return null;
    }
    private async Task Frame() => await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    private async Task Frames(int count) { for (int index = 0; index < count; index++) await Frame(); }
    private async Task Capture(string filename)
    {
        string directory = OS.GetEnvironment("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR").Trim();
        if (directory.Length == 0 || DisplayServer.GetName() == "headless") return;
        if (!Path.IsPathRooted(directory)) throw new InvalidOperationException("Capture directory must be absolute.");
        string full = Path.GetFullPath(directory);
        string repository = Path.GetFullPath(ProjectSettings.GlobalizePath("res://")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full.Equals(repository, StringComparison.OrdinalIgnoreCase) || full.StartsWith(repository + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Temporary skill captures must stay outside the repository.");
        Directory.CreateDirectory(full);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(capture.SavePng(Path.Combine(full, filename)), Error.Ok, "Save native temporary-skill tooltip capture.");
    }
}
