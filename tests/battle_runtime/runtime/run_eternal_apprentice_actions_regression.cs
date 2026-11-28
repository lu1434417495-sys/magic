using System;
using System.Linq;
using Godot;

public partial class run_eternal_apprentice_actions_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        Check("proportional recovery", ProportionalRecovery);
        Check("controlled experiment", ControlledExperiment);
        Check("pure confusion", PureConfusion);
        Check("shared reading selection", SharedReadingSelection);
        Check("shared reading source death", SharedReadingSourceDeath);
        Check("unbound equipment protection", UnboundEquipmentProtection);
        Check("page contract", GrantContract);
        RequestTestExit(_test.Finish("Eternal Apprentice v2 action regression"));
    }
    private void Check(string name, Action action)
    {
        try { action(); } catch (Exception error) { _test.Fail(name + ": " + error); }
    }
    private static void Cast(TemporarySkillRuntimeFixture fixture, string action, BattleUnitState target = null)
    {
        fixture.Prime();
        using var batch = fixture.Execute(fixture.UnitCommand(fixture.Actor, fixture.EquipmentEntry(action), target ?? fixture.Actor));
    }

    private void ProportionalRecovery()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var a = f.Actor;
        var full = f.UnitCommand(a, f.EquipmentEntry("read_mp"), a);
        _test.False(f.Runtime.PreviewCommand(full).allowed, "Full MP rejects recovery before payment.");
        int ap = a.GetCurrentAp();
        using (f.Runtime.IssueCommand(full)) { }
        _test.Eq(a.GetCurrentAp(), ap, "Rejected recovery consumes no AP.");
        a.attribute_snapshot.SetValue("mp_max", 503);
        a.SetCurrentMp(1);
        var preview = f.Runtime.PreviewCommand(f.UnitCommand(a, f.EquipmentEntry("read_mp"), a));
        _test.Eq(preview.EquipmentAbilityPreviewTyped.Actions.Sum(x => x.MpRecovery), 100,
            "Canonical preview rounds maximum MP twenty percent down.");
        _test.Eq(a.GetCurrentMp(), 1, "Preview does not mutate live MP.");
        Cast(f, "read_mp");
        _test.Eq(a.GetCurrentMp(), 101, "Book command restores the same one hundred MP.");
        _test.False(f.EquipmentEntry("read_mp").IsSelectable, "Book has one daily use.");
        a.attribute_snapshot.SetValue("hp_max", 503);
        a.SetCurrentHp(1);
        var healPreview = f.Runtime.PreviewCommand(f.UnitCommand(a, f.EquipmentEntry("experiment_heal"), a));
        _test.Eq(healPreview.EquipmentAbilityPreviewTyped.Actions.SelectMany(x => x.HealingGrants).Sum(x => x.ExpectedAmount), 100,
            "Canonical healing preview uses the same rounded recovery.");
        _test.Eq(a.GetCurrentHp(), 1, "Healing preview leaves live HP untouched.");
        Cast(f, "experiment_heal");
        _test.Eq(a.GetCurrentHp(), 101, "Stable experiment restores twenty percent maximum HP.");
        _test.False(f.EquipmentEntry("experiment_ac").IsSelectable, "Healing spends the shared battle experiment.");
        _test.False(f.EquipmentEntry("experiment_move").IsSelectable, "Movement shares that experiment quota.");
        f.RemoveSlot("ring_2");
        var ring = EquipmentInstanceState.CreateInstance("acc_eternal_apprentice_ring_2", "temporary-test:acc_eternal_apprentice_ring_2");
        a.GetEquipmentView().SetEquippedEntry("ring_2", "acc_eternal_apprentice_ring_2", new StringName[] { "ring_2" }, ring);
        f.Runtime._unit_factory.RefreshEquipmentProjection(a);
        _test.False(f.EquipmentEntry("experiment_ac").IsSelectable, "Reprojection of the original instance identity cannot refresh battle usage.");
    }

    private void ControlledExperiment()
    {
        using (var f = new TemporarySkillRuntimeFixture())
        {
            Cast(f, "experiment_ac");
            var status = f.Actor.GetStatusEffect("eternal_apprentice_experiment_ac");
            _test.Eq(status?.armor_class_bonus_per_stack ?? 0, 2, "AC branch grants typed AC plus two.");
            _test.Eq(status?.duration ?? 0, 180, "AC duration is 180 TU.");
            _test.True(status?.remove_on_source_deactivated == true, "Experiment status is source-bound.");
            f.RemoveSlot("ring_2");
            _test.False(f.Actor.HasStatusEffect("eternal_apprentice_experiment_ac"), "Losing the ring removes the armor bonus.");
        }
        using (var f = new TemporarySkillRuntimeFixture())
        {
            Cast(f, "experiment_move");
            var status = f.Actor.GetStatusEffect("eternal_apprentice_experiment_move");
            _test.Eq(status?.move_point_capacity_delta ?? 0, 2, "Movement branch grants two capacity.");
            _test.Eq(status?.duration ?? 0, 180, "Movement duration is 180 TU.");
            _test.False(f.EquipmentEntry("experiment_ac").IsSelectable, "Movement consumes the same experiment quota.");
        }
    }

    private void PureConfusion()
    {
        using var f = new TemporarySkillRuntimeFixture();
        int hp = f.Target.GetCurrentHp();
        Cast(f, "inspiration", f.Target);
        var status = f.Target.GetStatusEffect("eternal_apprentice_confusion");
        _test.True(status?.forced_weapon_confusion == true, "Failed intelligence save applies actual forced confusion.");
        _test.Eq(status?.duration ?? 0, 120, "Confusion lasts 120 TU.");
        _test.Eq(status?.forced_weapon_confusion_activation_damage_max_triggers ?? -1, 0, "Pure confusion adds no activation damage.");
        _test.Eq(f.Target.GetCurrentHp(), hp, "Wisdom flash deals no immediate damage.");
        var necklace = f.Actor.GetEquipmentView().GetEquippedInstance("necklace");
        int day = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind.PerWorldDay, 0);
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(necklace, "eternal_apprentice_inspiration",
            EquipmentAbilityUsagePeriodKind.PerWorldDay, day), 1, "First flash commits one real instance daily use.");
        f.Prime();
        _test.True(f.EquipmentEntry("inspiration").IsSelectable, "Necklace retains its second daily use.");
        Cast(f, "inspiration", f.Target);
        f.Prime();
        _test.False(f.EquipmentEntry("inspiration").IsSelectable, "Third daily wisdom flash is blocked.");
        f.RemoveSlot("necklace");
        f.Actor.GetEquipmentView().SetEquippedEntry("necklace", "acc_eternal_apprentice_necklace",
            new StringName[] { "necklace" }, necklace);
        f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor); f.Prime();
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(necklace, "eternal_apprentice_inspiration",
            EquipmentAbilityUsagePeriodKind.PerWorldDay, day), 2, "Both daily uses remain on the original necklace instance.");
        _test.False(f.EquipmentEntry("inspiration").IsSelectable, "Re-equipping the original necklace cannot restore its daily quota.");
    }

    private void SharedReadingSelection()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var allies = new[]
        {
            BattleTestFixture.BuildUnit("reading_c", "player", new(1, 2), currentHp: 100),
            BattleTestFixture.BuildUnit("reading_b", "player", new(2, 1), currentHp: 100),
            BattleTestFixture.BuildUnit("reading_a", "player", new(3, 2), currentHp: 100),
            BattleTestFixture.BuildUnit("reading_d", "player", new(2, 3), currentHp: 100),
            BattleTestFixture.BuildUnit("reading_far", "player", new(9, 9), currentHp: 100),
        };
        foreach (var ally in allies) { f.State.SetUnit(ally); f.State.ally_unit_ids.Add(ally.unit_id); }
        allies[0].SetCurrentHp(20); allies[1].SetCurrentHp(20); allies[2].SetCurrentHp(10); allies[3].SetCurrentHp(50); allies[4].SetCurrentHp(1);
        var command = f.UnitCommand(f.Actor, f.EquipmentEntry("shared_reading"), f.Actor);
        var preview = f.Runtime.PreviewCommand(command);
        var recipients = preview.EquipmentAbilityPreviewTyped.Actions.SelectMany(x => x.TemporaryHitPointGrants).Select(x => x.TargetUnitId).ToArray();
        _test.True(recipients.SequenceEqual(new StringName[] { f.Actor.unit_id, "reading_a", "reading_b", "reading_c" }),
            "Self is first, then three friends ordered by HP percentage and ordinal unit ID.");
        _test.Eq(((BattleUnitReadView)f.Actor).CurrentTemporaryHp, 0, "Preview grants no live temporary HP.");
        Cast(f, "shared_reading");
        _test.Eq(((BattleUnitReadView)f.Actor).CurrentTemporaryHp, 30, "The wearer receives thirty temporary HP despite full real HP.");
        foreach (var ally in allies.Take(3)) _test.Eq(((BattleUnitReadView)ally).CurrentTemporaryHp, 30, "Chosen friend receives thirty temporary HP.");
        _test.Eq(((BattleUnitReadView)allies[3]).CurrentTemporaryHp, 0, "Fourth other friend is excluded.");
        _test.Eq(((BattleUnitReadView)allies[4]).CurrentTemporaryHp, 0, "Out-of-radius injured friend is excluded.");
        _test.Eq(((BattleUnitReadView)f.Target).CurrentTemporaryHp, 0, "Enemies receive no protection.");
        _test.False(f.EquipmentEntry("shared_reading").IsSelectable, "Shared reading is once per battle.");
        _test.Eq(BattleTemporaryHitPointService.Read(f.Actor.DuplicateForPreview(), f.State.timeline.current_tu + 180).Remaining, 0, "Protection expires at exactly 180 TU.");
        BattleTemporaryHitPointService.Grant(allies[3], 40, f.State.timeline.current_tu + 300,
            new BattleTemporaryHitPointSourceIdentity(f.Actor.unit_id, "", "ordinary_spell_protection"), f.State.timeline.current_tu);
        f.RemoveSlot("badge");
        _test.Eq(((BattleUnitReadView)f.Actor).CurrentTemporaryHp, 0, "Badge loss clears its self protection.");
        foreach (var ally in allies.Take(3)) _test.Eq(((BattleUnitReadView)ally).CurrentTemporaryHp, 0, "Badge loss clears linked ally protection.");
        _test.Eq(((BattleUnitReadView)allies[3]).CurrentTemporaryHp, 40, "Badge loss preserves a pool supplied by an unrelated ordinary spell.");
    }

    private void SharedReadingSourceDeath()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var ally = BattleTestFixture.BuildUnit("reading_survivor", "player", new(1, 2), currentHp: 100);
        f.State.SetUnit(ally); f.State.ally_unit_ids.Add(ally.unit_id);
        Cast(f, "shared_reading");
        _test.Eq(((BattleUnitReadView)ally).CurrentTemporaryHp, 30, "Shared reading protects the linked surviving ally.");
        f.Actor.SetCurrentHp(0);
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(((BattleUnitReadView)ally).CurrentTemporaryHp, 0, "Source death clears equipment-profile temporary HP on surviving allies.");
    }

    private void UnboundEquipmentProtection()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var original = f.Bindings["binding.equipment.eternal_apprentice.badge"];
        // The current schema's default keeps existing equipment rescue pools alive
        // until their own expiry; source binding is an explicit profile opt-in.
        var profile = new EquipmentTemporaryHitPointDefinition
        {
            ProfileId = "unbound_equipment_control", Trigger = EquipmentTemporaryHitPointTriggerKind.GrantedAction,
            GrantedActionId = "grant.eternal_apprentice.shared_reading", Radius = 2, MaxTargets = 4,
            IncludeSourceFirst = true, Minimum = 30, Maximum = 30, DurationTu = 180,
            ReplacementGroupId = "global_temporary_hit_points", Priority = 100,
        };
        _test.False(profile.SourceBound, "Equipment profile source binding defaults to false.");
        BattleTestFixture.PublishEquipmentAbilityBinding(
            f.Runtime,
            original with { Profiles = original.Profiles.With(profile) }
        );
        var ally = BattleTestFixture.BuildUnit("unbound_equipment_survivor", "player", new(1, 2), currentHp: 100);
        f.State.SetUnit(ally); f.State.ally_unit_ids.Add(ally.unit_id);
        Cast(f, "shared_reading");
        _test.Eq(((BattleUnitReadView)f.Actor).CurrentTemporaryHp, 30, "Unbound equipment grants its canonical self pool.");
        _test.Eq(((BattleUnitReadView)ally).CurrentTemporaryHp, 30, "Unbound equipment grants its canonical ally pool.");
        _test.Eq(ally.GetTemporaryHitPointStateRawTyped().SourceIdentity.SourceAbilityId, profile.ProfileId,
            "Unbound equipment retains the existing profile ID identity.");
        f.RemoveSlot("badge");
        _test.Eq(((BattleUnitReadView)f.Actor).CurrentTemporaryHp, 30, "Unequipping an unbound profile preserves its self pool.");
        _test.Eq(((BattleUnitReadView)ally).CurrentTemporaryHp, 30, "Unequipping an unbound profile preserves its ally pool.");
        f.Actor.SetCurrentHp(0); f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(((BattleUnitReadView)ally).CurrentTemporaryHp, 30, "Source death preserves the unbound equipment pool on a surviving ally.");
        _test.Eq(BattleTemporaryHitPointService.Read(ally, f.State.timeline.current_tu + 180).Remaining, 0,
            "Unbound equipment still expires at its canonical duration.");
    }

    private void GrantContract()
    {
        using var f = new TemporarySkillRuntimeFixture();
        Cast(f, "study_blur");
        var grant = f.Actor.TemporarySkills.Grants.Single();
        _test.Eq(grant.SkillLevel, 5, "Predefined blur grants the real level five spell.");
        _test.Eq(grant.RemainingUses, 1, "One page gives exactly one cast.");
        int now = f.State.timeline.current_tu;
        bool Valid(BattleTemporarySkillGrant value) => BattleTemporarySkillRules.CanUseGrant(f.Actor, value, f.Bindings, now, out _);
        _test.True(Valid(grant), "Production grant satisfies its source contract.");
        _test.False(Valid(grant with { SkillLevel = 99 }), "Restored grant cannot manufacture a higher grade.");
        _test.False(Valid(grant with { RemainingUses = 100 }), "Restored grant cannot manufacture charges.");
        _test.False(Valid(grant with { Kind = EquipmentTemporarySkillActionKind.Review }), "A removed review kind cannot manufacture a spell page.");
        _test.False(Valid(grant with { RequiredTraitId = "unrelated_trait" }), "Source requirement cannot be invented.");
        _test.False(Valid(grant with { ExpiresAtTu = now + 301 }), "Grant expiry cannot exceed source duration.");
        f.Actor.TemporarySkills.Observe("mage_blur", 3, 0, 4);
        f.State.RemoveUnit(f.Actor.unit_id);
        _test.Eq(f.Actor.TemporarySkills.Observations.Count, 0, "Leaving the roster clears observations.");
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "Leaving the roster clears the page.");
    }
}
