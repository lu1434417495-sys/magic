using System;
using System.Linq;
using Godot;
using HunterFixture = run_blood_moon_retarget_regression.Fixture;

public partial class run_blood_moon_hud_cost_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using var fixture = new HunterFixture();
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            using var adapter = new BattleHudAdapter();
            adapter.SetupRuntimeContext(new SnapshotTestRuntime
            {
                BattleState = fixture.State, BattleRuntime = fixture.Runtime,
                SkillDefinitions = snapshot.Skills, ItemDefinitions = snapshot.Items,
                GearSetDefinitions = snapshot.GearSets, TraitDefinitions = snapshot.Traits,
                EquipmentAbilityBindings = snapshot.EquipmentAbilityBindings, WorldStep = 0,
            });
            BattleHudSkillSlotSnapshot Slot() => adapter.BuildSnapshot(fixture.State,
                fixture.Source.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                0, Array.Empty<StringName>(), "", "bloodmoon_cost", null).SkillSlots
                .Single(value => value.SkillId == "equipment_blood_moon_designate_prey");
            fixture.Begin(fixture.Source);
            var initial = Slot();
            _test.Eq(initial.Tooltip.Costs.ApCost, 1, "Initial production designation tooltip reports the ordinary one AP.");
            _test.True(initial.Tooltip.LevelEffect.Contains("8格", StringComparison.Ordinal)
                && initial.Tooltip.LevelEffect.Contains("接猎", StringComparison.Ordinal),
                "Production current-level tooltip explains designation range and continuation instead of showing an empty-level placeholder.");
            using (fixture.Runtime.IssueCommand(fixture.Command("designate_prey", fixture.Prey))) { }
            _test.Eq(Slot().Tooltip.Costs.ApCost, 1, "A live current prey keeps paid replacement and refresh costs.");
            fixture.KillWithAlly(fixture.Prey);
            fixture.Prime(fixture.Source);
            BattleCommand next = fixture.Command("designate_prey", fixture.NextPrey);
            _test.Eq(fixture.Runtime.PreviewCommand(next).HuntDesignation?.ApCost ?? -1, 0,
                "Canonical command preview authorizes the real continuation's zero AP.");
            long serial = fixture.Source.EquipmentTemporalState.NormalActionSerial;
            for (int index = 0; index < 3; index++)
            {
                var slot = Slot();
                _test.Eq(slot.Tooltip.Costs.ApCost, 0, "Production skill tooltip shares the canonical dynamic continuation cost.");
                _test.False(slot.FooterText.Contains("AP 1", StringComparison.Ordinal), "The skill footer cannot advertise the stale authored AP cost.");
            }
            _test.True(fixture.Source.EquipmentTemporalState.HasRetargetToken(HunterFixture.Group),
                "Repeated HUD projection leaves the actual continuation token untouched.");
            _test.Eq(fixture.Source.EquipmentTemporalState.NormalActionSerial, serial,
                "HUD cost projection never starts or spends a normal action.");
            using (fixture.Runtime.IssueCommand(next)) { }
            _test.Eq(Slot().Tooltip.Costs.ApCost, 1, "Consuming the token restores the ordinary one-AP tooltip cost.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Blood moon hunter dynamic HUD costs regression")); }
    }
}
