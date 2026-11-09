using System;
using System.Linq;
using Godot;

public partial class run_temporary_skill_pending_origin_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { PaidContinuationOutlivesPage(); LostSourceCancelsPaidContinuation(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Temporary paid continuation origin regression"));
    }

    // The production six-spell catalog is instantaneous. Seed a paid continuation to
    // exercise the generic cast owner independently of authoring another spell.
    private static BattlePendingCastState SeedPaidContinuation(TemporarySkillRuntimeFixture f)
    {
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blur"), f.Actor))) { }
        var grant = f.Actor.TemporarySkills.Grants.Single();
        var cast = f.Runtime.CaptureHudEquipmentSpellCast(f.Actor, f.Skills["mage_blur"], f.Skills["mage_blur"].CombatProfile.EffectDefinitions);
        cast.Committed = true; cast.PaidMp = 40;
        var pending = new BattlePendingCastState
        {
            SourceUnitId = f.Actor.unit_id, SkillId = "mage_blur", TargetMode = BattleTargetMode.Unit,
            StartedCoord = f.Actor.GetAnchorCoord(), RemainingCastProgress = 10, LastMaintenanceCheckpointHp = f.Actor.GetCurrentHp(),
            CostTransaction = new SkillCostTransaction { SkillId = "mage_blur", SkillLevel = 5,
                EquipmentSpellCast = cast, TemporarySkillOrigin = BattleTemporarySkillCastOrigin.FromGrant(grant) },
        };
        pending.SetTargetUnitIds(new[] { f.Actor.unit_id });
        f.Actor.TemporarySkills.Consume(grant.GrantId);
        f.Actor.SetPendingCast(pending);
        return pending;
    }

    private void PaidContinuationOutlivesPage()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var pending = SeedPaidContinuation(f);
        var clone = pending.Clone();
        _test.Eq(clone.CostTransaction.TemporarySkillOrigin.SkillLevel, 5, "Continuation clone retains its independent grade.");
        f.State.timeline.current_tu = 400;
        BattleTemporarySkillRules.Reconcile(f.Actor, f.Bindings, 400);
        using var batch = new BattleEventBatch();
        f.Runtime._casting_time_service.ReconcilePendingCasts(batch);
        _test.True(f.Actor.HasPendingCast(), "An exhausted or naturally expired page does not cancel a paid continuation.");
        f.Actor.pending_cast.RemainingCastProgress = 0;
        _test.True(f.Actor.pending_cast.IsComplete, "The pending owner, rather than its input clone, becomes ready.");
        using (var boundary = f.Runtime.BeginReactionBoundary(batch))
        {
            f.Runtime._casting_time_service.CompleteReadyPendingCasts(batch);
            boundary.Complete();
        }
        var status = f.Actor.GetStatusEffect("blurred_form");
        _test.True(status != null, "Continuation resolves its original gameplay.");
        _test.False(status?.HasEligibleProgression ?? true, "Continuation restores reproduction's no-growth origin.");
        _test.Eq(status?.duration ?? -1, 100, "Continuation keeps the paid grade after its page disappears.");
    }

    private void LostSourceCancelsPaidContinuation()
    {
        using var f = new TemporarySkillRuntimeFixture();
        SeedPaidContinuation(f);
        f.RemoveSlot("ring_1");
        using var batch = new BattleEventBatch();
        f.Runtime._casting_time_service.ReconcilePendingCasts(batch);
        _test.False(f.Actor.HasPendingCast(), "A missing required ring cancels a paid continuation.");
        _test.Eq(f.State.GetEquipmentPeriodUses(BattleEquipmentUsageOwnerKey.GearSetBattle(f.Actor.unit_id, "eternal_apprentice_set"),
            "eternal_apprentice_pages"), 1, "Source cancellation refunds no signed-page allowance.");
    }
}
