using System;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_party_management_capture_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try { TestCapture(); }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Party management capture regression")); }
    }

    private void TestCapture()
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        using var creation = new GDictionary
        {
            ["display_name"] = "Human", ["race_id"] = "human", ["subrace_id"] = "common_human",
            ["origin_id"] = "human_freeman", ["versatility_pick"] = "strength",
            ["age_years"] = 18, ["biological_age_years"] = 18, ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0, ["age_profile_id"] = "human_age_profile",
            ["natural_age_stage_id"] = "young_adult", ["effective_age_stage_id"] = "young_adult",
            ["effective_age_stage_source_type"] = "", ["effective_age_stage_source_id"] = "",
            ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10,
            ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
            ["action_threshold"] = 30, ["reroll_count"] = 0,
        };
        var hero = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            "hero", creation, content.IdentityCatalog, creationWorldStep: 0);
        if (hero == null) throw new InvalidOperationException("Human creation fixture failed.");
        var party = new PartyState { leader_member_id = "hero", main_character_member_id = "hero", active_member_ids = new StringNameList { "hero" } };
        party.SetMemberState(hero);
        using var manager = new CharacterManagementModule();
        manager.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
            content.Quests, content.Traits, null, content.IdentityCatalog, content.GearSets);
        manager.ConfigurePractice(content.Practice);
        _test.True(manager.LearnSkillTyped("hero", "basic_meditation"), "Fixture learns meditation.");
        _test.True(manager.LearnSkillTyped("hero", "basic_cultivation"), "Fixture learns cultivation.");
        hero.SetCurrentMp(17);
        hero.SetCurrentAura(21);

        var set = content.GearSets[new StringName("phoenix_rebirth_set")];
        for (int index = 0; index < 2; index++)
        {
            StringName id = set.MemberItemIds[index];
            ItemDefinition item = content.Items[id];
            StringName slot = item.GetEquipmentSlotIdsTyped()[0];
            _test.True(hero.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                EquipmentInstanceState.CreateInstance(id, new StringName($"capture_set_{index}"))), "Fixture equips set piece.");
        }

        using var payload = new GDictionary
        {
            ["setup_id"] = "test_reservation", ["display_name"] = "Reservation", ["enabled"] = true,
            ["charged"] = true, ["source_skill_id"] = "mage_chain_contingency", ["source_skill_level"] = 5,
            ["matrix_load"] = 3, ["reserved_mp_max"] = 6,
            ["material_costs"] = new Godot.Collections.Array { new GDictionary { ["item_id"] = "special_contingency_gem", ["quantity"] = 1 } },
            ["trigger"] = new GDictionary { ["type"] = "hp_below_percent", ["subject"] = "owner", ["percent"] = 30, ["crossing_only"] = true, ["timing"] = "after_hp_changed" },
            ["release_mode"] = "burst_release",
            ["stored_spells"] = new Godot.Collections.Array { new GDictionary { ["stored_skill_id"] = "mage_mirror_image", ["cast_level"] = 2, ["order"] = 1, ["target_resolver"] = new GDictionary { ["type"] = "self" }, ["parameter_bindings"] = new GDictionary(), ["fallback_policy"] = "skip_if_invalid" } },
        };
        var setup = ContingencyMatrixSetupState.FromDictionary(payload);
        if (setup == null) throw new InvalidOperationException("Reservation fixture failed.");
        party.SetMemberState(hero.WithContingencySetupsForMutation(new[] { setup }));
        hero = party.GetMemberState("hero");
        var view = PartyManagementViewBuilder.Capture(party, manager).Members["hero"];
        CheckParity(manager, view);
        _test.True(view.GearSets.ActiveSets.Count > 0, "Capture contains set evaluation.");
        _test.Eq(view.MpPractice.EffectiveMaximum, manager.GetMemberAttributeSnapshot("hero").GetValue("mp_max"), "Reserved MP uses effective pool.");
        _test.Eq(view.Attributes.GetValue("reserved_mp_max"), 6, "Capture preserves charged MP reservation.");
        int capturedMp = view.MpPractice.Current;
        int capturedMaximum = view.MpPractice.EffectiveMaximum;
        string capturedName = view.DetachedMember.display_name;
        hero.display_name = "changed";
        hero.SetCurrentMp(3);
        hero.progression.unit_base_attributes.SetAttributeValue("mp_max", 200);
        StringName firstSlot = content.Items[set.MemberItemIds[0]].GetEquipmentSlotIdsTyped()[0];
        hero.equipment_state.ClearSlot(firstSlot);
        _test.Eq(view.DetachedMember.display_name, capturedName, "Old member remains detached.");
        _test.True(view.DetachedMember.equipment_state.GetEquippedItemId(firstSlot) != "", "Old equipment remains detached.");
        _test.True(view.GearSets.ActiveSets.Count > 0, "Old gear evaluation remains frozen.");
        _test.Eq(view.MpPractice.Current, capturedMp, "Old practice current remains frozen.");
        _test.Eq(view.MpPractice.EffectiveMaximum, capturedMaximum, "Old effective maximum remains frozen.");
        view.DetachedMember.display_name = "view-only";
        _test.Eq(hero.display_name, "changed", "Editing detached member cannot edit canonical member.");
        var next = PartyManagementViewBuilder.Capture(party, manager).Members["hero"];
        _test.Eq(next.DetachedMember.display_name, "changed", "Recapture sees changed name.");
        _test.Eq(next.MpPractice.Current, 3, "Recapture sees changed resource.");
        _test.Eq(next.DetachedMember.equipment_state.GetEquippedItemId(firstSlot), new StringName(""), "Recapture sees removed gear.");
        _test.True(next.MpPractice.EffectiveMaximum != capturedMaximum, "Recapture recalculates maximum.");
        CheckParity(manager, next);

        // Verify detached GearSetGrantedActions capture isolation with worldStep & equipmentAbilityBindings.
        GearSetDefinition dragonSet = content.GearSets[new StringName("dragon_scale_set")];
        var dragonParty = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
        };
        var dragonHero = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            "hero", creation, content.IdentityCatalog, creationWorldStep: 0);
        if (dragonHero == null) throw new InvalidOperationException("Dragon hero fixture failed.");
        for (int index = 0; index < dragonSet.MemberItemIds.Count; index++)
        {
            StringName id = dragonSet.MemberItemIds[index];
            ItemDefinition item = content.Items[id];
            StringName slot = item.GetEquipmentSlotIdsTyped()[0];
            _test.True(dragonHero.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                EquipmentInstanceState.CreateInstance(id, new StringName($"capture_dragon_{index}"))), "Fixture equips dragon piece.");
        }
        dragonParty.SetMemberState(dragonHero);
        using var dragonManager = new CharacterManagementModule();
        dragonManager.setup(dragonParty, content.Skills, content.Professions, content.Achievements, content.Items,
            content.Quests, content.Traits, null, content.IdentityCatalog, content.GearSets);
        PartyManagementMemberView capturedBeforeUse = PartyManagementViewBuilder.Capture(
            dragonParty, dragonManager, worldStep: 27, equipmentAbilityBindings: content.EquipmentAbilityBindings
        ).Members["hero"];
        _test.Eq(capturedBeforeUse.GearSetGrantedActions.Count, 1, "Capture includes active gear set granted actions.");
        _test.Eq(capturedBeforeUse.GearSetGrantedActions[0].RemainingUses, 1, "Captured granted action has 1 remaining use before mutation.");
        EquipmentInstanceState headAnchor = dragonHero.equipment_state.GetEquippedInstance("head");
        headAnchor?.ability_usage_periods.Add(new EquipmentAbilityUsagePeriodState
        {
            AbilityId = "grant.dragon_scale.oath.dragon_blood_boil",
            PeriodKind = "per_world_day",
            PeriodIndex = 1,
            UsedCount = 1,
        });
        _test.Eq(capturedBeforeUse.GearSetGrantedActions[0].RemainingUses, 1, "Mutating live usage ledger must not alter previously captured granted action view.");
        PartyManagementMemberView capturedAfterUse = PartyManagementViewBuilder.Capture(
            dragonParty, dragonManager, worldStep: 27, equipmentAbilityBindings: content.EquipmentAbilityBindings
        ).Members["hero"];
        _test.Eq(capturedAfterUse.GearSetGrantedActions[0].RemainingUses, 0, "Recapture reflects updated daily usage.");
        _test.False(capturedAfterUse.GearSetGrantedActions[0].IsAvailable, "Recapture marks exhausted granted action unavailable.");
    }

    private void CheckParity(CharacterManagementModule manager, PartyManagementMemberView view)
    {
        CheckPractice(manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp), view.MpPractice, "MP");
        CheckPractice(manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Aura), view.AuraPractice, "Aura");
        var expectedTraits = manager.BuildEffectiveTraitProjectionForEquipmentView("hero", view.DetachedMember.equipment_state).GetInstancesReadView();
        _test.True(expectedTraits.Select(x => (x.TraitId, x.EffectiveInstanceKey, x.SourceType, x.SourceId, x.Rank, x.Stacks))
            .SequenceEqual(view.EffectiveTraits.Select(x => (x.TraitId, x.EffectiveInstanceKey, x.SourceType, x.SourceId, x.Rank, x.Stacks))), "Traits match independent query.");
        var expectedGear = manager.EvaluateGearSets("hero", view.DetachedMember.equipment_state);
        _test.True(expectedGear.ActiveSets.Select(x => (x.GearSetId, x.EquippedPieceCount))
            .SequenceEqual(view.GearSets.ActiveSets.Select(x => (x.GearSetId, x.EquippedPieceCount))), "Gear sets match independent query.");
    }

    private void CheckPractice(PracticeTrackSnapshot expected, PracticeTrackSnapshot actual, string label)
    {
        _test.True(expected != null && actual != null, $"{label} practice exists.");
        if (expected == null || actual == null) return;
        _test.True((expected.Resource, expected.SkillId, expected.DisplayName, expected.Level, expected.Capacity, expected.Threshold,
                expected.DailyWork, expected.DailyRecovery, expected.Current, expected.EffectiveMaximum, expected.Mastery,
                expected.MasteryRequired, expected.NextFocusStep, expected.WorkFine, expected.RecoveryFine)
            == (actual.Resource, actual.SkillId, actual.DisplayName, actual.Level, actual.Capacity, actual.Threshold,
                actual.DailyWork, actual.DailyRecovery, actual.Current, actual.EffectiveMaximum, actual.Mastery,
                actual.MasteryRequired, actual.NextFocusStep, actual.WorkFine, actual.RecoveryFine), $"{label} practice fields match independent query.");
    }
}
