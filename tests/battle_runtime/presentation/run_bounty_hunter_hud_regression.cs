using System;
using System.Linq;
using Godot;

public partial class run_bounty_hunter_hud_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        BattleMapPanel panel = null;
        try
        {
            using var fixture = new BountyHunterRuntimeFixture();
            var port = new BountyHunterSelectionPort(fixture);
            using var selection = new GameRuntimeBattleSelection(); selection.Setup(port);
            _test.True(port.Select(selection, "basic_attack").Ok, "The ordinary production weapon skill can be selected.");
            var empty = selection.GetHuntCaptureSelection();
            _test.True(empty.Visible && empty.Options.Count == 0, "P0 keeps ordinary attacks available and shows no capture quote.");
            _test.True(selection.PreviewSelectedBattleSkillAtCoord(fixture.Prey.GetAnchorCoord()).allowed,
                "The ordinary legal weapon attack is not blocked by missing capture progress.");
            fixture.SetPoints(3);
            var full = selection.GetHuntCaptureSelection();
            _test.Eq(full.Options.Count, 2, "At exactly half HP and P3 the real player menu offers both modes.");
            _test.True(BattleEquipmentHuntPresentation.Summary(fixture.State, fixture.Source).Contains("条件 AC +2", StringComparison.Ordinal),
                "The production summary reads the actual active conditional AC value.");
            long epoch = full.Options[0].MarkEpoch;
            selection.SetHuntCaptureMode(EquipmentHuntCaptureMode.Quick);
            fixture.SetPoints(2);
            selection.GetHuntCaptureSelection();
            selection.AttemptBattleMoveTo(fixture.Prey.GetAnchorCoord());
            _test.Eq(port.LastIssuedCommand.GetHuntCaptureQuote().PointsBefore, 3, "The final click retains the price actually displayed, even after HUD refresh.");
            _test.Eq(port.LastIssuedCommand.GetHuntCaptureQuote().MarkEpoch, epoch, "The final click preserves the displayed target continuity identity.");
            _test.Eq(BattleEquipmentHuntRules.GetProgress(fixture.State, fixture.Source, fixture.Group).Points, 2,
                "An expired quote cannot spend progress or silently select another mode.");
            selection.ClearBattleSkillSelection();
            _test.Eq(selection.GetHuntCaptureSelection().SelectedMode, EquipmentHuntCaptureMode.None, "Cancel clears the selected capture.");
            fixture.SetPoints(3); port.Select(selection, "basic_attack"); selection.GetHuntCaptureSelection();
            selection.SetHuntCaptureMode(EquipmentHuntCaptureMode.Quick);
            selection.AttemptBattleMoveTo(fixture.Prey.GetAnchorCoord());
            var spent = BattleEquipmentHuntRules.GetProgress(fixture.State, fixture.Source, fixture.Group);
            _test.Eq(spent.Points, 1, "A fresh quick capture atomically spends two progress.");
            _test.True(spent.CaptureUsedForTarget && spent.CapturesUsed == 1, "The HUD progress view reports the shared battle/target payment.");
            _test.False(BattleEquipmentHuntPresentation.Summary(fixture.State, fixture.Source).Contains("条件 AC +2", StringComparison.Ordinal),
                "The real-time conditional defense immediately disappears after capture spending.");

            using (var ranged = new BountyHunterRuntimeFixture())
            using (var rangedSelection = new GameRuntimeBattleSelection())
            {
                ranged.Source.ApplyWeaponProjectionTyped(new WeaponProjection
                {
                    weapon_profile_kind = "equipped", weapon_profile_type_id = "bounty_hud_bow", weapon_range_type = "ranged",
                    weapon_family = "bow", weapon_current_grip = "two_handed", weapon_attack_range = 6,
                    weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 }, weapon_uses_two_hands = true,
                    weapon_physical_damage_tag = "physical_pierce",
                });
                ranged.SetPoints(3);
                var rangedPort = new BountyHunterSelectionPort(ranged); rangedSelection.Setup(rangedPort);
                _test.True(rangedPort.Select(rangedSelection, "basic_attack").Ok, "A ranged ordinary attack uses the same capture selection gateway.");
                _test.Eq(rangedSelection.GetHuntCaptureSelection().Options.Count, 2, "The ranged weapon root exposes both modes without a ranged augment.");
                rangedSelection.SetHuntCaptureMode(EquipmentHuntCaptureMode.Complete);
                var preview = rangedSelection.PreviewSelectedBattleSkillAtCoord(ranged.Prey.GetAnchorCoord());
                _test.True(preview.allowed, "A normal ranged weapon attack accepts the independently selected capture.");
                rangedSelection.AttemptBattleMoveTo(ranged.NextPrey.GetAnchorCoord());
                _test.Eq(rangedPort.LastIssuedCommand.GetHuntCaptureMode(), EquipmentHuntCaptureMode.None, "Changing the target clears capture instead of attaching it to another enemy.");
                _test.Eq(BattleEquipmentHuntRules.GetProgress(ranged.State, ranged.Source, ranged.Group).CapturesUsed, 0,
                    "The different target's ordinary attack never spends the prey's capture budget.");
            }

            panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
            Root.AddChild(panel);
            panel.ApplyHuntCaptureSelection(full);
            var selector = panel.GetNode<OptionButton>("%HuntCaptureSelector");
            _test.Eq(selector.ItemCount, 3, "The production control renders none, complete and quick choices independently of melee/ranged augments.");
            _test.True(selector.TooltipText.Contains("只作用首阶段，落空不后移", StringComparison.Ordinal), "The player sees the first-stage capture limitation.");
            _test.True(selector.GetItemText(2).Contains("支付后 P=1 / 条件 AC +0", StringComparison.Ordinal), "The displayed quick quote explains its post-payment defense cost.");
            int requested = -1;
            panel.battle_hunt_capture_mode_selected += mode => requested = mode;
            selector.EmitSignal(OptionButton.SignalName.ItemSelected, 2L);
            _test.Eq(requested, (int)EquipmentHuntCaptureMode.Quick, "Native menu input emits the typed selection mode.");

            fixture.Prime(); fixture.SetPoints(3);
            // Move all other allied observers away so concealment is a real negative observation case.
            fixture.Runtime.GetGridService().PlaceUnit(fixture.State, fixture.Ally, new(8, 8));
            fixture.Runtime.GetGridService().PlaceUnit(fixture.State, fixture.Prey, new(6, 2));
            new BattleConcealmentService(fixture.State, fixture.Runtime.GetGridService(), () => 20)
                .GrantInvisibility(fixture.Prey, "bounty_hud_hidden", 120);
            var hidden = selection.GetHuntCaptureSelection();
            _test.False(hidden.Visible, "Hidden prey offers no HP-sensitive capture options or position information.");
            string summary = BattleEquipmentHuntPresentation.Summary(fixture.State, fixture.Source);
            _test.True(summary.Contains("缉捕 3/3", StringComparison.Ordinal) && !summary.Contains("猎物：当前猎物", StringComparison.Ordinal),
                "A hidden prey retains only the wearer's known progress, not refreshed target facts.");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally
        {
            if (panel != null && GodotObject.IsInstanceValid(panel)) { Root.RemoveChild(panel); panel.Free(); }
            RequestTestExit(_test.Finish("Bounty hunter player capture selection and HUD regression"));
        }
    }
}
