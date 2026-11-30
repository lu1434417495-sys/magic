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

        // Verify detached PromotionReadyProfessions capture & mutation isolation.
        var promoParty = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
        };
        var promoHero = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            "hero", creation, content.IdentityCatalog, creationWorldStep: 0);
        if (promoHero == null) throw new InvalidOperationException("Promotion hero fixture failed.");
        promoParty.SetMemberState(promoHero);
        using var promoManager = new CharacterManagementModule();
        promoManager.setup(promoParty, content.Skills, content.Professions, content.Achievements, content.Items,
            content.Quests, content.Traits, null, content.IdentityCatalog, content.GearSets);
        foreach (StringName skillId in new StringName[]
                 {
                     "warrior_guard",
                     "warrior_heavy_strike",
                     "warrior_backstep",
                     "archer_aimed_shot",
                     "archer_backstep_shot",
                 })
        {
            _test.True(promoManager.LearnSkill("hero", skillId), $"Promotion fixture learns {skillId}.");
        }
        promoManager.GrantBattleMastery("hero", "warrior_guard", 100000);
        promoManager.GrantBattleMastery("hero", "archer_aimed_shot", 100000);

        PartyManagementMemberView promoBefore = PartyManagementViewBuilder.Capture(
            promoParty, promoManager
        ).Members["hero"];
        _test.True(promoBefore.PromotionOfferCount >= 2, "Capture records promotion offer count.");
        _test.True(promoBefore.PromotionReadyProfessions.Count >= 2, "Capture projects all ready professions.");

        PartyPromotionReadyProfessionSnapshot capturedWarrior = promoBefore.PromotionReadyProfessions
            .FirstOrDefault(item => item.ProfessionId == new StringName("warrior"));
        PartyPromotionReadyProfessionSnapshot capturedArcher = promoBefore.PromotionReadyProfessions
            .FirstOrDefault(item => item.ProfessionId == new StringName("archer"));
        _test.True(capturedWarrior != null, "Capture includes ready warrior profession.");
        _test.True(capturedArcher != null, "Capture includes ready archer profession.");
        if (capturedWarrior != null)
        {
            _test.True(capturedWarrior.IsNewProfessionUnlock, "Lv.0 warrior offer marks IsNewProfessionUnlock.");
            _test.Eq(capturedWarrior.CurrentRank, 0, "Lv.0 warrior has CurrentRank 0.");
            _test.Eq(capturedWarrior.TargetRank, 1, "Lv.0 warrior has TargetRank 1.");
            _test.Eq(capturedWarrior.HitDieSides, 10, "Warrior snapshot preserves d10 hit die.");
            _test.True(capturedWarrior.RacialHitDieCount > 0 && capturedWarrior.RacialHitDieSides > 0,
                "Warrior snapshot captures racial hit die context.");
            _test.True(capturedWarrior.TriggerOptions.Count >= 1, "Warrior snapshot captures trigger options.");
            if (capturedWarrior.TriggerOptions.Count > 0)
            {
                _test.Eq(capturedWarrior.TriggerOptions[0].TriggerSkillId, new StringName("warrior_guard"),
                    "Warrior trigger option captures growth trigger skill.");
                _test.True(capturedWarrior.TriggerOptions[0].AssignedCoreSkillIds.Count >= 1,
                    "Warrior trigger option captures assigned core skills.");
                _test.True(capturedWarrior.TriggerOptions[0].QualifierSkillIds.Count >= 3,
                    "Warrior trigger option captures qualifier skills.");
            }
        }
        if (capturedArcher != null)
        {
            _test.True(capturedArcher.IsNewProfessionUnlock, "Lv.0 archer offer marks IsNewProfessionUnlock.");
            _test.Eq(capturedArcher.TargetRank, 1, "Lv.0 archer has TargetRank 1.");
            _test.Eq(capturedArcher.HitDieSides, 8, "Archer snapshot preserves d8 hit die.");
            _test.True(capturedArcher.NextRankGrantedSkillIds.Contains(new StringName("archer_shooting_specialization")),
                "Archer rank 1 snapshot includes granted passive skill.");
        }

        int capturedReadyCount = promoBefore.PromotionReadyProfessions.Count;
        int capturedWarriorTriggerLevel = capturedWarrior?.TriggerOptions.FirstOrDefault()?.TriggerSkillLevel ?? -1;

        // Mutate live state: promote warrior and clear archer trigger level.
        PendingProfessionChoice warriorOffer = promoManager.GetPromotionOffers("hero")
            .FirstOrDefault(offer => offer.CandidateProfessionIdsTyped.Contains(new StringName("warrior")));
        _test.True(warriorOffer?.DefaultSelection?.IsWellFormed == true, "Live manager provides well-formed warrior offer.");
        if (warriorOffer?.DefaultSelection != null)
        {
            CharacterProgressionDelta delta = promoManager.PromoteProfession("hero", "warrior", warriorOffer.DefaultSelection);
            _test.Eq(delta.PromotionFailure, PromotionFailureKind.None, "Live warrior promotion succeeds.");
        }
        UnitSkillProgress liveArcherTrigger = promoParty.GetMemberState("hero").progression.GetSkillProgress("archer_aimed_shot");
        if (liveArcherTrigger != null)
            liveArcherTrigger.skill_level = 0;

        // Previously captured snapshot must stay detached and frozen.
        _test.Eq(promoBefore.PromotionReadyProfessions.Count, capturedReadyCount,
            "Mutating live member progression must not alter captured PromotionReadyProfessions count.");
        _test.True(
            promoBefore.PromotionReadyProfessions.Any(item =>
                item.ProfessionId == new StringName("warrior")
                && item.IsNewProfessionUnlock
                && item.CurrentRank == 0
                && item.TargetRank == 1),
            "Previously captured warrior promotion snapshot remains frozen after live promotion.");
        _test.True(
            promoBefore.PromotionReadyProfessions.Any(item => item.ProfessionId == new StringName("archer")),
            "Previously captured archer promotion snapshot remains frozen after live skill reset.");
        _test.Eq(
            promoBefore.PromotionReadyProfessions
                .First(item => item.ProfessionId == new StringName("warrior"))
                .TriggerOptions[0]
                .TriggerSkillLevel,
            capturedWarriorTriggerLevel,
            "Captured trigger skill level remains detached from live state mutations.");

        // Recapture sees the live post-mutation state.
        PartyManagementMemberView promoAfter = PartyManagementViewBuilder.Capture(
            promoParty, promoManager
        ).Members["hero"];
        _test.Eq(promoAfter.PromotionOfferCount, 0, "Recapture sees zero remaining promotion offers.");
        _test.Eq(promoAfter.PromotionReadyProfessions.Count, 0, "Recapture sees empty PromotionReadyProfessions.");
        _test.Eq(promoAfter.DetachedMember.progression.GetProfessionProgress("warrior")?.rank ?? 0, 1,
            "Recapture reflects promoted warrior rank 1.");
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
