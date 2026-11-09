using System;
using System.Linq;
using Godot;

public partial class run_temporary_skill_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        Check("free page and original cast", FreePageAndOriginalCast);
        Check("frozen mode and instance lock", FrozenModeAndInstanceLock);
        Check("daily mode stays daily", DailyModeStaysDaily);
        Check("completion observation", CompletionObservation);
        Check("catalog and grade zero", CatalogAndGradeZero);
        Check("expiry and source loss", ExpiryAndSourceLoss);
        Check("cost journal", ExceptionRestoresCastCosts);
        Check("automatic origin isolation", AutomaticOriginCannotObserveOrGrow);
        RequestTestExit(_test.Finish("Temporary skill v2 runtime regression"));
    }
    private void Check(string label, Action action)
    { try { action(); } catch (Exception error) { _test.Fail(label + ": " + error); } }

    private void FreePageAndOriginalCast()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var a = f.Actor;
        a.AddKnownActiveSkill("mage_blur"); a.SetKnownSkillLevelTyped("mage_blur", 1);
        var prepare = f.UnitCommand(a, f.EquipmentEntry("study_blur"), a);
        int ap = a.GetCurrentAp(), mp = a.GetCurrentMp(), tu = f.State.timeline.current_tu;
        _test.True(f.Runtime.PreviewCommand(prepare).allowed, "Known skills may still select a preset page.");
        _test.Eq(a.TemporarySkills.Grants.Count, 0, "Preview creates no page.");
        using (f.Execute(prepare)) { }
        var page = a.TemporarySkills.Grants.Single();
        _test.Eq(a.GetCurrentAp(), ap, "Signing costs no AP.");
        _test.Eq(a.GetCurrentMp(), mp, "Signing costs no MP.");
        _test.Eq(f.State.timeline.current_tu, tu, "Signing does not advance time.");
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.UnitActing, "Signing leaves the same ordinary input window.");
        _test.Eq(page.SkillLevel, 5, "Preset freezes grade five.");
        _test.Eq(page.RemainingUses, 1, "Every page contains exactly one cast.");
        _test.False(f.EquipmentEntry("study_blink").IsSelectable, "A second kind cannot coexist with the current page.");
        var detached = BattleDetachedPreviewState.Create(f.State);
        detached.GetUnit(a.unit_id).TemporarySkills.Consume(page.GrantId);
        _test.Eq(a.TemporarySkills.Grants.Count, 1, "Detached consumption cannot mutate live page.");
        var cast = f.UnitCommand(a, f.TemporaryEntry("mage_blur"), a);
        _test.True(f.Runtime.PreviewCommand(cast).allowed, "Frozen entry uses canonical legality.");
        using (f.Execute(cast)) { }
        _test.Eq(a.GetCurrentMp(), mp - 40, "Original 50 MP receives the current 20 percent reduction once.");
        _test.Eq(a.GetCurrentAp(), ap - 1, "Actual spell pays its original AP.");
        _test.Eq(a.TemporarySkills.Grants.Count, 0, "Paid cast consumes the one page.");
        _test.Eq(a.GetStatusEffect("blurred_form")?.duration ?? 0, 100, "Original grade-five gameplay survives reproduction.");
        _test.False(a.GetStatusEffect("blurred_form")?.HasEligibleProgression ?? true, "Reproduction cannot earn delayed mastery.");
        _test.Eq(a.GetKnownSkillLevelTyped("mage_blur", -1), 1, "Permanent learned level is unchanged.");
        _test.True(a.GetCooldownTyped("mage_blur") > 0, "Both entries share the skill-id cooldown.");
        _test.Eq(f.Observer.TemporarySkills.Observations.Count, 0, "Reproduction provides no new observation.");
        f.Prime();
        using (f.Execute(f.UnitCommand(a, f.EquipmentEntry("study_blur"), a))) { }
        _test.False(f.Runtime.PreviewCommand(f.UnitCommand(a, f.TemporaryEntry("mage_blur"), a)).allowed,
            "A new page cannot bypass cooldown.");
        _test.Eq(a.TemporarySkills.Grants.Count, 1, "A blocked precommit leaves the page intact.");
        f.Runtime.TryDiscardTemporarySkill(a.unit_id, a.TemporarySkills.Grants.Single().GrantId);
        _test.False(f.EquipmentEntry("study_blink").IsSelectable, "Two signed pages exhaust the shared battle allowance.");
    }

    private void FrozenModeAndInstanceLock()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var ring = f.Actor.GetEquipmentView().GetEquippedInstance("ring_1");
        _test.True(f.State.IsTemporarySkillInstanceOccupied(ring.instance_id), "Opening full set locks the real ring instance.");
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blur"), f.Actor))) { }
        f.RemoveSlot("badge");
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "Dropping below ten pieces clears the full-mode page.");
        f.Actor.TemporarySkills.Observe("mage_blur", 5, 0, 4);
        _test.False(f.EquipmentEntry("copy_blur").IsSelectable, "Full mode cannot fall back to a daily allowance.");
        var receiver = f.Actor.DuplicateForPreview(); receiver.unit_id = "late_receiver";
        f.State.SetUnit(receiver);
        var received = f.Entries(receiver).Single(e => e.EntryRef.SkillId == "equipment_eternal_apprentice_copy_blur");
        _test.False(received.IsSelectable, "A receiver cannot call a full-mode ring's daily allowance.");
        _test.Eq(received.DisabledReason, new StringName("temporary_skill_instance_occupied"), "Failure identifies the instance occupation.");
        f.Runtime.SetupStateForTests(f.State);
        _test.True(f.State.IsTemporarySkillInstanceOccupied(ring.instance_id), "Runtime rebinding preserves occupation.");
        _test.Eq(f.State.GetEquipmentPeriodUses(BattleEquipmentUsageOwnerKey.GearSetBattle(f.Actor.unit_id, "eternal_apprentice_set"),
            "eternal_apprentice_pages"), 1, "Source loss and rebinding preserve spent pages.");
    }

    private void DailyModeStaysDaily()
    {
        using var f = new TemporarySkillRuntimeFixture(false);
        _test.False(f.EquipmentEntry("study_blur").IsSelectable, "A nine-piece opener has no preset tools.");
        var item = f.Snapshot.Items["acc_eternal_apprentice_badge"];
        f.Actor.GetEquipmentView().SetEquippedEntry("badge", item.ItemId, item.GetEquipmentSlotIdsTyped(),
            EquipmentInstanceState.CreateInstance(item.ItemId, "late_badge"));
        f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor); f.Prime();
        _test.False(f.EquipmentEntry("study_blur").IsSelectable, "Equipping the tenth piece midbattle grants no pages.");
        f.Actor.TemporarySkills.Observe("mage_blur", 5, 0, 4);
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("copy_blur"), f.Actor))) { }
        var page = f.Actor.TemporarySkills.Grants.Single();
        _test.Eq(page.SkillLevel, 3, "Daily mode caps observed grade at three despite current ten pieces.");
        f.Runtime.TryDiscardTemporarySkill(f.Actor.unit_id, page.GrantId);
        _test.False(f.EquipmentEntry("copy_blur").IsSelectable, "Discard does not refund the real instance's daily quota.");
    }

    private void CompletionObservation()
    {
        using var f = new TemporarySkillRuntimeFixture();
        f.Target.faction_id = f.Actor.faction_id;
        f.Prime(f.Target);
        var known = f.Entries(f.Target).Single(e => e.EntryRef.SkillId == "mage_blur");
        using (f.Execute(f.UnitCommand(f.Target, known, f.Target))) { }
        _test.Eq(f.Actor.TemporarySkills.FindObservation("mage_blur")?.Level ?? -1, 7, "Friendly completed ordinary spell records its real grade.");
        f.Actor.TemporarySkills.Observe("mage_blur", 0, 0, 4);
        _test.Eq(f.Actor.TemporarySkills.FindObservation("mage_blur").Level, 0, "A later grade-zero observation replaces the previous high grade.");
        f.Actor.TemporarySkills.Clear(); f.Target.SetCooldownTyped("mage_blur", 0); f.Prime(f.Target);
        f.Resolver.AfterResolution = (source, _) => { if (source == f.Target) f.Actor.SetAnchorCoord(new(14, 14)); };
        using (f.Execute(f.UnitCommand(f.Target, known, f.Target))) { }
        _test.Eq(f.Actor.TemporarySkills.Observations.Count, 0, "Visibility is checked after full resolution, not at cost payment.");
    }

    private void CatalogAndGradeZero()
    {
        using var f = new TemporarySkillRuntimeFixture();
        foreach (var id in new[] { "mage_cinder_bolt", "mage_crystal_pike", "mage_arcane_missile", "mage_blur", "mage_dispel_magic", "mage_blink" })
            f.Actor.TemporarySkills.Observe(id, 0, 0, 4);
        _test.Eq(f.Actor.TemporarySkills.Observations.Count, 4, "Catalog keeps only four most recent distinct spells.");
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("copy_blur"), f.Actor))) { }
        _test.Eq(f.Actor.TemporarySkills.Grants.Single().SkillLevel, 0, "Observed zero is never promoted to a catalog ceiling.");
        f.Runtime.TryDiscardTemporarySkill(f.Actor.unit_id, f.Actor.TemporarySkills.Grants.Single().GrantId);
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blur"), f.Actor))) { }
        _test.Eq(f.Actor.TemporarySkills.Grants.Single().SkillLevel, 5, "A zero observation cannot lower the distinct preset source.");
    }

    private void ExpiryAndSourceLoss()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blur"), f.Actor))) { }
        var page = f.Actor.TemporarySkills.Grants.Single();
        f.State.timeline.current_tu = page.ExpiresAtTu;
        BattleTemporarySkillRules.Reconcile(f.Actor, f.Bindings, f.State.timeline.current_tu);
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "Exact expiry prohibits a new submission.");
        f.Prime();
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blur"), f.Actor))) { }
        using (f.Execute(f.UnitCommand(f.Actor, f.TemporaryEntry("mage_blur"), f.Actor))) { }
        f.RemoveSlot("ring_1");
        _test.True(f.Actor.HasStatusEffect("blurred_form"), "Losing access does not remove an already applied original spell effect.");
        _test.Eq(f.Actor.TemporarySkills.Observations.Count, 0, "Removing ring clears observations even with the hat present.");
    }

    private void ExceptionRestoresCastCosts()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blur"), f.Actor))) { }
        int mp = f.Actor.GetCurrentMp(), ap = f.Actor.GetCurrentAp();
        var page = f.Actor.TemporarySkills.Grants.Single();
        f.Resolver.AfterResolution = (_, _) => throw new InvalidOperationException("controlled failure");
        bool threw = false;
        try { using var batch = f.Runtime.IssueCommand(f.UnitCommand(f.Actor, f.TemporaryEntry("mage_blur"), f.Actor)); }
        catch (InvalidOperationException) { threw = true; }
        _test.True(threw, "Controlled effect exception reaches resource journal.");
        _test.Eq(f.Actor.GetCurrentMp(), mp, "Exception restores MP.");
        _test.Eq(f.Actor.GetCurrentAp(), ap, "Exception restores AP.");
        _test.True(f.Actor.TemporarySkills.FindGrant(page.GrantId) != null, "Exception restores page use.");
    }

    private void AutomaticOriginCannotObserveOrGrow()
    {
        using var f = new TemporarySkillRuntimeFixture();
        _test.True(f.Skills["mage_blink"].ContingencyAutomationProfile != null, "Production blink retains its contingency storage metadata.");
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blink"), f.Actor))) { }
        _test.False(f.Actor.KnowsActiveSkill("mage_blink"), "A manual temporary blink does not create permanent contingency-eligible learned progress.");
        var scoped = new BattleSkillAvailabilityService(f.Skills, f.Bindings, f.Snapshot.Items).BuildView(new BattleSkillAvailabilityQuery
        {
            User = f.Actor, BattleState = f.State, WorldStep = 0, Consumer = BattleSkillAvailabilityConsumer.ScopedAutoCast,
            IncludeKnownSkills = false, IncludeEquipmentSkills = false, IncludeTemporarySkills = true,
        });
        _test.Eq(scoped.SkillEntries.Count, 0, "Scoped automatic casts cannot enumerate a temporary manual page.");
        var request = new AutoCastRequest
        {
            CasterUnitId = f.Target.unit_id, OwnerMemberId = "auto_owner", OwnerUnitId = f.Target.unit_id,
            SetupId = "automatic_fixture", InstanceId = "automatic_instance", SourceSkillId = "contingency_fixture",
            SourceSkillLevel = 7, SourceSkillGrantSourceType = UnitSkillGrantSourceType.Player, StoredSkillId = "mage_blur", CastLevel = 5,
            TargetResolution = ContingencyTargetResolutionResult.UnitTarget(f.Target.unit_id, f.Target.GetAnchorCoord()),
            ReleaseContext = new ContingencyReleaseContext { InstanceId = "automatic_instance", SetupId = "automatic_fixture",
                OwnerMemberId = "auto_owner", OwnerUnitId = f.Target.unit_id, CasterUnitId = f.Target.unit_id, TriggerType = "fixture" },
        };
        using var batch = new BattleEventBatch();
        // Internal work descended from a reproduced command inherits its scope;
        // this does not change ordinary learned auto-cast progression semantics.
        using var reproducedProgression = f.Target.EnterSkillProgressionScope(SkillProgressionEligibility.Ineligible);
        using (var boundary = f.Runtime.BeginReactionBoundary(batch))
        {
            using (f.Runtime.EffectExecutionContext.Push(BattleEffectOrigin.AutoCast(request)))
                _test.True(f.Runtime._skill_orchestrator.ExecuteAutoCast(request, batch), "The formal automatic route still resolves its original spell.");
            boundary.Complete();
        }
        _test.False(f.Target.GetStatusEffect("blurred_form")?.HasEligibleProgression ?? true, "Internal status contributions descended from reproduction retain no-growth origin.");
        _test.Eq(f.Actor.TemporarySkills.Observations.Count, 0, "An automatic completed spell never enters observed candidates.");
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 1, "An unrelated automatic cast cannot consume the manual page.");
    }
}
