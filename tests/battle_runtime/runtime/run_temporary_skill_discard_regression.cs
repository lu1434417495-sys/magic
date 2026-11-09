using System;
using System.Linq;
using Godot;

public partial class run_temporary_skill_discard_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { ExplicitDiscardPreservesCostsAndOwnership(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Temporary skill discard regression"));
    }

    private void ExplicitDiscardPreservesCostsAndOwnership()
    {
        using var fixture = new TemporarySkillRuntimeFixture();
        fixture.Actor.TemporarySkills.Observe("mage_blur", 5, 0, 4);
        using (fixture.Execute(fixture.UnitCommand(fixture.Actor, fixture.EquipmentEntry("copy_blur"), fixture.Actor))) { }
        var copy = fixture.Actor.TemporarySkills.Grants.Single(value => value.Kind == EquipmentTemporarySkillActionKind.Copy);
        var oldEntry = fixture.Entries().Single(value => value.TemporaryGrantId == copy.GrantId);
        fixture.Actor.SetCooldownTyped("mage_blur", 160);
        int ap = fixture.Actor.GetCurrentAp();
        int mp = fixture.Actor.GetCurrentMp();

        _test.False(fixture.Runtime.TryDiscardTemporarySkill(fixture.Observer.unit_id, copy.GrantId),
            "A current actor cannot discard another unit's grant.");
        fixture.Actor.ControlModeKind = BattleUnitControlMode.Ai;
        _test.False(fixture.Runtime.TryDiscardTemporarySkill(fixture.Actor.unit_id, copy.GrantId),
            "AI control does not expose automatic discard.");
        fixture.Actor.ControlModeKind = BattleUnitControlMode.Manual;
        fixture.Actor.ai_blackboard.madness_ai_control = true;
        _test.False(fixture.Runtime.TryDiscardTemporarySkill(fixture.Actor.unit_id, copy.GrantId),
            "A nominally manual unit temporarily controlled by AI cannot discard.");
        fixture.Actor.ai_blackboard.madness_ai_control = false;
        fixture.State.ModalStateKind = BattleModalStateKind.StartConfirm;
        _test.False(fixture.Runtime.TryDiscardTemporarySkill(fixture.Actor.unit_id, copy.GrantId),
            "An active battle modal prevents discard.");
        fixture.State.ModalStateKind = BattleModalStateKind.None;
        fixture.State.PhaseKind = BattlePhaseKind.ChoosingFacing;
        _test.False(fixture.Runtime.TryDiscardTemporarySkill(fixture.Actor.unit_id, copy.GrantId),
            "Discard requires the ordinary current action phase.");
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        _test.True(fixture.Runtime.TryDiscardTemporarySkill(fixture.Actor.unit_id, copy.GrantId), "Current manual owner can discard its copy.");
        _test.Eq(fixture.Actor.TemporarySkills.Grants.Count, 0, "Discard removes the single current page.");
        _test.Eq(fixture.Actor.GetCurrentAp(), ap, "Discard is free in AP.");
        _test.Eq(fixture.Actor.GetCurrentMp(), mp, "Discard refunds no spent MP.");
        _test.Eq(fixture.Actor.GetCooldownTyped("mage_blur"), 160, "Discard preserves the skill-id cooldown.");
        _test.True(fixture.EquipmentEntry("copy_blur").IsSelectable, "The second battle page remains available after discarding the first.");
        _test.False(fixture.Runtime.TryDiscardTemporarySkill(fixture.Actor.unit_id, copy.GrantId), "A stale grant id cannot be discarded twice.");
        var staleCommand = fixture.UnitCommand(fixture.Actor, oldEntry, fixture.Actor);
        _test.False(fixture.Runtime.PreviewCommand(staleCommand).allowed, "Discarded entry identity cannot be cast again.");
        using (fixture.Execute(fixture.UnitCommand(fixture.Actor, fixture.EquipmentEntry("study_blur"), fixture.Actor))) { }
        var study = fixture.Actor.TemporarySkills.Grants.Single();
        _test.True(fixture.Runtime.TryDiscardTemporarySkill(fixture.Actor.unit_id, study.GrantId), "Preset pages can also be explicitly discarded.");
        _test.False(fixture.EquipmentEntry("study_blur").IsSelectable, "Discard restores no battle study allowance.");
    }
}
