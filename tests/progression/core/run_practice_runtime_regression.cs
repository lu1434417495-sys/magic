using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_practice_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _content;
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestBatchAndSave();
            TestFocusAndDeath();
            TestYearBoundaryUsesStepStart();
            TestFormalLearningAndCoexistence();
            TestPresetPracticeInitialization();
            TestAuraActivationUnlock();
            TestPermanentPracticeMultipliers();
            TestHalfPointMastery();
            TestExactMasteryAndImprint();
            TestEquipmentAndReservation();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Practice runtime regression")); }
    }
    private PartyState Party()
    {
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
        var member = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            "hero", creation, _content.IdentityCatalog, creationWorldStep: 0);
        if (member == null) throw new InvalidOperationException("Human creation fixture failed.");
        member.progression.SetSkillProgress(new UnitSkillProgress { skill_id = "basic_meditation", is_learned = true, skill_level = 0 });
        PracticeGrowthService.BindLearnedMethod(member.progression, _content.Skills[new StringName("basic_meditation")]);
        member.progression.UnlockCombatResource("mp");
        member.progression.unit_base_attributes.SetAttributeValue("mp_max", 100);
        member.SetCurrentMp(0);
        var party = new PartyState { leader_member_id = "hero", main_character_member_id = "hero", active_member_ids = new StringNameList { "hero" } };
        party.SetMemberState(member);
        return party;
    }
    private CharacterManagementModule Manager(PartyState party)
    {
        var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        manager.ConfigurePractice(_content.Practice);
        return manager;
    }
    private static string Surface(PartyState party)
    {
        var m = party.GetMemberState("hero");
        var s = m.progression.PracticeState.Mp;
        var learned = m.progression.GetSkillProgress("basic_meditation");
        return string.Join("|", m.progression.unit_base_attributes.GetAttributeValue("mp_max"), m.current_mp,
            learned.skill_level, learned.current_mastery, learned.total_mastery_earned,
            s.LastSettledWorldStep, s.PricingThreshold, s.InvestedWork, s.WorkStepRemainder,
            s.RecoveryWork, s.RecoveryStepRemainder, m.progression.PracticeState.MethodStates["basic_meditation"].MasteryCentipointRemainder);
    }
    private void TestBatchAndSave()
    {
        var batch = Party(); var split = batch.DuplicateState();
        using var a = Manager(batch); using var b = Manager(split);
        a.AdvancePracticeAndNaturalProgression(0, 15);
        var learned = batch.GetMemberState("hero").progression.GetSkillProgress("basic_meditation");
        _test.True(learned.total_mastery_earned > 0, "World steps train the active method.");
        for (int step = 1; step <= 7; step++) b.AdvancePracticeAndNaturalProgression(step - 1, step);
        using var lease = split.ToDictionaryLease();
        var loaded = PartyState.FromDictionary(lease.Value);
        _test.True(loaded != null, "Fractional practice state survives party save/load.");
        if (loaded == null) return;
        using var c = Manager(loaded);
        c.AdvancePracticeAndNaturalProgression(7, 15);
        _test.Eq(Surface(loaded), Surface(batch), "15 steps, split and save/load produce identical state.");
        var before = Surface(batch);
        a.AdvancePracticeAndNaturalProgression(0, 15);
        _test.Eq(Surface(batch), before, "A repeated interval gives no extra practice.");
        _test.Eq(batch.GetMemberState("hero").progression.PracticeState.Mp.LastSettledWorldStep, 15, "The track settles to the last world step.");
    }
    private void TestFocusAndDeath()
    {
        var party = Party(); using var manager = Manager(party);
        var selection = new Dictionary<StringName, PracticeGrowthResource> { ["hero"] = PracticeGrowthResource.Mp };
        var practice = party.GetMemberState("hero").progression.PracticeState;
        practice.Mp.AttunementRemainingSteps = 12;
        practice.Aura.AttunementRemainingSteps = 11;
        _test.True(manager.TryStartPracticeFocus(selection, 0, out _), "Eligible member can start focus.");
        _test.False(manager.TryStartPracticeFocus(selection, 0, out _), "Focus cannot be duplicated while running.");
        manager.AdvancePracticeAndNaturalProgression(0, 3);
        var member = party.GetMemberState("hero");
        _test.Eq(member.progression.PracticeState.Focus.Status, PracticeFocusStatus.Completed, "Focus completes after three steps.");
        _test.True(member.progression.PracticeState.Focus.PayoutApplied, "Completed focus applies its reward.");
        _test.Eq(practice.Mp.AttunementRemainingSteps + practice.Aura.AttunementRemainingSteps, 0,
            "Three-step focus clears both attunement counters.");
        _test.Eq(practice.NextFocusStep, 15, "Attunement clearing preserves the shared focus cooldown.");
        _test.False(manager.TryStartPracticeFocus(selection, 3, out _), "Focus cannot restart within its 15-step cooldown.");
        string before = Surface(party);
        manager.AdvancePracticeAndNaturalProgression(0, 3);
        _test.Eq(Surface(party), before, "Replaying the focus completion does not pay again.");
        int masteryBeforeDeath = member.progression.GetSkillProgress("basic_meditation").total_mastery_earned;
        var workBeforeDeath = member.progression.PracticeState.Mp.InvestedWork;
        member.SetCurrentHp(0);
        manager.AdvancePracticeAndNaturalProgression(3, 18);
        _test.Eq(member.progression.PracticeState.Mp.LastSettledWorldStep, 18, "Dead member cursor still advances.");
        _test.Eq(member.progression.PracticeState.Mp.InvestedWork, workBeforeDeath, "Death stops production without confiscating previously invested work.");
        _test.Eq(member.progression.GetSkillProgress("basic_meditation").total_mastery_earned,
            masteryBeforeDeath,
            "Dead member receives no training.");
    }

    private void TestYearBoundaryUsesStepStart()
    {
        var party = Party();
        var member = party.GetMemberState("hero");
        member.SetAgeProjection(19, 19, 0, 0);
        member.progression.PracticeState.Mp.LastSettledWorldStep = 5399;
        member.progression.PracticeState.Aura.LastSettledWorldStep = 5399;
        using var manager = Manager(party);
        int youngThreshold = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp).Threshold;
        manager.AdvancePracticeAndNaturalProgression(5399, 5400);
        _test.Eq(member.biological_age_years, 20, "The personal annual boundary advances age.");
        _test.Eq(member.progression.PracticeState.Mp.PricingThreshold, youngThreshold,
            "The annual boundary step settles practice using its starting age.");
        int adultThreshold = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp).Threshold;
        _test.True(adultThreshold != youngThreshold, "The new stage changes the subsequent practice threshold.");
        manager.AdvancePracticeAndNaturalProgression(5400, 5401);
        _test.Eq(member.progression.PracticeState.Mp.PricingThreshold, adultThreshold,
            "The next step uses the updated age stage.");
    }

    private void TestFormalLearningAndCoexistence()
    {
        var party = Party();
        var member = party.GetMemberState("hero");
        member.progression.RemoveSkillProgress("basic_meditation");
        member.progression.PracticeState = new CharacterPracticeState();
        member.progression.unit_base_attributes.SetAttributeValue("mp_max", 0);
        member.SetCurrentMp(0);
        using var manager = Manager(party);
        _test.True(manager.LearnSkillTyped("hero", "basic_meditation"), "Formal learning unlocks basic meditation.");
        _test.Eq(member.progression.unit_base_attributes.GetAttributeValue("mp_max"), 100, "First meditation grants the 100 MP seed.");
        _test.Eq(member.current_mp, 100, "First empty MP pool starts filled to its available maximum.");
        _test.True(manager.LearnSkillTyped("hero", "basic_cultivation"), "Formal learning unlocks basic cultivation.");
        _test.Eq(member.progression.unit_base_attributes.GetAttributeValue("aura_max"), 80, "First cultivation grants the 80 aura seed.");
        _test.Eq(member.current_aura, 80, "First empty aura pool starts filled to its available maximum.");
        member.SetCurrentMp(17);
        _test.False(manager.LearnSkillTyped("hero", "basic_meditation"), "Learning the same practice twice is rejected.");
        _test.Eq(member.current_mp, 17, "Repeated learning cannot refill MP.");

        member.progression.character_level = 5;
        member.progression.unit_base_attributes.SetAttributeValue("willpower", 12);
        _test.False(manager.LearnSkillTyped("hero", "meditation_deep_reservoir"),
            "Basic level zero cannot advance to intermediate.");
        _test.True(manager.LearnSkillTyped("hero", "meditation_single_flame"),
            "A second practice method is learned directly.");
        var single = member.progression.GetSkillProgress("meditation_single_flame");
        single.skill_level = 3;
        single.current_mastery = 11;
        member.progression.character_level = 5;
        _test.False(manager.LearnSkillTyped("hero", "meditation_deep_reservoir"),
            "Willpower alone cannot substitute for the method's permanent primary attribute.");
        member.progression.unit_base_attributes.SetAttributeValue("intelligence", 12);
        member.progression.unit_base_attributes.SetAttributeValue("constitution", 12);
        int threshold = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp).Threshold;
        _test.True(manager.LearnSkillTyped("hero", "meditation_deep_reservoir"),
            "A learned basic level three method and the permanent primary attribute qualify for intermediate learning.");
        _test.Eq(member.progression.GetSkillProgress("meditation_deep_reservoir").skill_level, 0,
            "A newly learned intermediate method starts at level zero.");
        _test.Eq(member.progression.GetSkillProgress("meditation_single_flame").current_mastery, 11,
            "Learning another method retains existing mastery.");
        _test.Eq(member.progression.PracticeState.Mp.ActiveMethodId, (StringName)"basic_meditation",
            "Learning additional methods leaves the first main method selected.");
        var active = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        _test.Eq(active.Threshold, threshold, "Learning another method leaves the permanent horizon unchanged.");
        _test.Eq(active.Capacity, 100, "Learning another method grants no permanent capacity.");
        _test.Eq(member.current_mp, 17, "Learning another method does not refill MP.");
        manager.AdvancePracticeAndNaturalProgression(0, 1);
        _test.Eq(single.current_mastery, 11, "The inactive method receives no daily practice mastery.");

        var inheritedParty = Party();
        var inherited = inheritedParty.GetMemberState("hero");
        inherited.progression.RemoveSkillProgress("basic_meditation");
        inherited.progression.PracticeState = new CharacterPracticeState();
        inherited.progression.unit_base_attributes.SetAttributeValue("aura_max", 65);
        inherited.progression.UnlockCombatResource("aura");
        inherited.SetCurrentAura(23);
        using var inheritedManager = Manager(inheritedParty);
        _test.True(inheritedManager.LearnSkillTyped("hero", "basic_cultivation"), "A member with an inherited aura pool learns cultivation.");
        _test.Eq(inherited.progression.unit_base_attributes.GetAttributeValue("aura_max"), 80, "Existing 65 aura rises only to the seed floor.");
        _test.Eq(inherited.current_aura, 23, "Learning does not refill an inherited pool.");
    }

    private void TestPresetPracticeInitialization()
    {
        var member = Party().GetMemberState("hero");
        UnitProgress progress = member.progression;
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = "meditation_deep_reservoir", is_learned = true });
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = "basic_cultivation", is_learned = true });
        progress.PracticeState.Mp.AttunementRemainingSteps = 3;
        progress.PracticeState.Aura.AttunementRemainingSteps = 5;

        _test.True(CharacterCreationService.InitializeCreationGrowth(member, _content.IdentityCatalog, 42, _content.Skills),
            "New members initialize growth and authored practice together.");
        _test.Eq(progress.PracticeState.Mp.ActiveMethodId, (StringName)"basic_meditation", "A preset retains its bound main method.");
        _test.Eq(progress.PracticeState.Aura.ActiveMethodId, (StringName)"basic_cultivation", "The preset fills an empty main slot.");
        _test.True(progress.PracticeState.MethodStates.ContainsKey("meditation_deep_reservoir")
            && progress.PracticeState.MethodStates.ContainsKey("basic_cultivation"), "All preset methods have independently saved state.");
        _test.Eq(progress.PracticeState.Mp.LastSettledWorldStep, 42, "Meditation begins at the creation step.");
        _test.Eq(progress.PracticeState.Aura.LastSettledWorldStep, 42, "Cultivation begins at the creation step.");
        _test.Eq(progress.PracticeState.Mp.AttunementRemainingSteps + progress.PracticeState.Aura.AttunementRemainingSteps, 0,
            "The new member owes no attunement on either track.");
    }

    private void TestAuraActivationUnlock()
    {
        var party = Party();
        var progress = party.GetMemberState("hero").progression;
        progress.unit_base_attributes.SetAttributeValue("aura_max", 120);
        _test.False(PracticeGrowthService.SyncAuraActivationUnlock(progress, _content.Skills),
            "Capacity alone does not grant activation before cultivation is learned.");
        using var manager = Manager(party);
        _test.True(manager.LearnSkillTyped("hero", "basic_cultivation"),
            "A character with inherited capacity can learn cultivation.");
        _test.True(progress.GetSkillProgress("aura_activation") is { is_learned: true, skill_level: 1 },
            "Permanent aura capacity grants the innate activation at level one.");
        _test.Eq(progress.GetSkillProgress("aura_activation").granted_source_id, (StringName)"aura_capacity_threshold",
            "The capacity gate records its own grant source.");
        _test.False(PracticeGrowthService.SyncAuraActivationUnlock(progress, _content.Skills),
            "Repeated synchronization leaves the existing activation unchanged.");

        var trainingParty = Party();
        var trainingProgress = trainingParty.GetMemberState("hero").progression;
        using var training = Manager(trainingParty);
        _test.False(training.LearnSkillTyped("hero", "aura_activation"),
            "Activation cannot be acquired through the manual learning command.");
        _test.True(training.LearnSkillTyped("hero", "basic_cultivation"), "A new cultivator starts below the activation gates.");
        _test.False(trainingProgress.GetSkillProgress("aura_activation")?.is_learned == true,
            "The first seed does not grant activation.");
        var cultivation = trainingProgress.GetSkillProgress("basic_cultivation");
        cultivation.skill_level = 2;
        cultivation.current_mastery = _content.Skills["basic_cultivation"].GetMasteryRequiredForLevel(2) - 1;
        training.GrantPracticeMasteryCentipoints(trainingProgress, "basic_cultivation", 100);
        _test.True(trainingProgress.GetSkillProgress("aura_activation") is { is_learned: true, skill_level: 1 },
            "Training a basic cultivation method to level three grants activation.");
        _test.Eq(trainingProgress.GetSkillProgress("aura_activation").granted_source_id, (StringName)"basic_cultivation",
            "The basic-method gate records its qualifying method.");

        var advanced = new UnitProgress();
        StringName intermediateId = "cultivation_tempered_breath";
        _test.True(_content.Skills.TryGetValue(intermediateId, out var method)
            && method.PracticeTierKind == SkillPracticeTierKind.Intermediate, "The fixture uses a production intermediate method.");
        advanced.SetSkillProgress(new UnitSkillProgress { skill_id = intermediateId, is_learned = true });
        _test.True(PracticeGrowthService.SyncAuraActivationUnlock(advanced, _content.Skills),
            "Learning an intermediate method qualifies independently of level, current main method, and capacity.");
        _test.Eq(advanced.GetSkillProgress("aura_activation")?.granted_source_id, intermediateId,
            "The intermediate-method gate records its qualifying method.");
    }

    private void TestPermanentPracticeMultipliers()
    {
        var party = Party();
        var member = party.GetMemberState("hero");
        using var manager = Manager(party);
        var neutral = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        _test.True(neutral.Threshold > 0 && neutral.DailyWork > 0, "Missing modifiers preserve productive neutral defaults.");

        member.progression.unit_base_attributes.SetAttributeValue("practice_mp_horizon_bonus_permil", 1000);
        member.progression.unit_base_attributes.SetAttributeValue("practice_mp_growth_bonus_permil", 1000);
        var boosted = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        _test.True(Math.Abs(boosted.Threshold - 2 * neutral.Threshold) <= 1, "A persistent +1000‰ horizon bonus doubles the threshold before rounding.");
        _test.Eq(boosted.DailyWork, neutral.DailyWork * 2m, "A persistent +1000‰ growth bonus doubles production.");

        member.progression.PracticeState.PostBattleWeaknessSteps = 1;
        var weakened = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        _test.Eq(weakened.Threshold, boosted.Threshold, "Post-battle weakness does not reprice the threshold.");
        _test.Eq(weakened.DailyWork, neutral.DailyWork, "Post-battle weakness halves the boosted work.");
        _test.Eq(weakened.DailyRecovery, boosted.DailyRecovery * 0.70m, "Post-battle weakness scales marching recovery to 70 percent.");
    }

    private void TestHalfPointMastery()
    {
        var progress = new UnitProgress();
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = "meditation_deep_reservoir", is_learned = true, skill_level = 1 });
        var service = new ProgressionService();
        service.SetupDefinitions(progress, _content.Skills, _content.Professions);
        _test.True(service.GrantSkillMastery("meditation_deep_reservoir", 312, "training"), "Training accepts whole raw points.");
        _test.Eq(progress.GetSkillProgress("meditation_deep_reservoir").skill_level, 1, "312 points remain below the 312.5 threshold.");
        _test.True(service.GrantSkillMastery("meditation_deep_reservoir", 1, "training"), "One more point crosses the half-point threshold.");
        var result = progress.GetSkillProgress("meditation_deep_reservoir");
        _test.Eq(result.skill_level, 2, "313 points cross 312.5 without rounding the threshold.");
        _test.Eq(result.current_mastery, 1, "The remaining half point is retained exactly.");
        result.skill_level = 5;
        result.current_mastery = 0;
        progress.SetSkillProgress(result);
        int totalAtCap = result.total_mastery_earned;
        int trainingAtCap = result.mastery_from_training;
        _test.False(service.GrantSkillMastery("meditation_deep_reservoir", 120, "training"), "A max-level practice refuses further mastery.");
        result = progress.GetSkillProgress("meditation_deep_reservoir");
        _test.Eq(result.current_mastery, 0, "Max-level practice stores no excess mastery.");
        _test.Eq(result.total_mastery_earned, totalAtCap, "Max-level awards do not increase lifetime mastery.");
        _test.Eq(result.mastery_from_training, trainingAtCap, "Max-level awards do not increase training mastery.");
    }

    private void TestExactMasteryAndImprint()
    {
        var party = Party();
        using var manager = Manager(party);
        var progress = party.GetMemberState("hero").progression;
        var skill = progress.GetSkillProgress("basic_meditation");
        var method = progress.PracticeState.MethodStates["basic_meditation"];

        manager.GrantPracticeMasteryCentipoints(progress, "basic_meditation", 7);
        _test.Eq(skill.current_mastery, 0, "A fractional reward below a stored unit stays in the remainder.");
        _test.True(method.MasteryCentipointRemainder > 0, "The method stores the fractional reward.");
        for (int n = 1; n < 50; n++)
            manager.GrantPracticeMasteryCentipoints(progress, "basic_meditation", 7);
        _test.Eq(skill.current_mastery, 14, "Human versatility doubles repeated fractional rewards before accumulation.");
        _test.Eq(method.MasteryCentipointRemainder, 0, "A whole number of stored units clears the remainder.");

        skill.skill_level = 4;
        skill.current_mastery = _content.Skills[new StringName("basic_meditation")].GetMasteryRequiredForLevel(4) - 1;
        int previousTotal = skill.total_mastery_earned;
        int overflow = manager.GrantPracticeMasteryCentipoints(progress, "basic_meditation", 120);
        _test.True(overflow > 0, "A payout that crosses the cap returns excess centipoints.");
        _test.Eq(skill.skill_level, 5, "Exact mastery reaches the cap.");
        _test.Eq(skill.total_mastery_earned, previousTotal + 1, "Only mastery earned through the cap is recorded.");
        _test.True(progress.PracticeState.ComprehendedAffixIds.Contains("af_spring_march"),
            "The basic signature affix is imprinted on reaching level five.");
    }

    private void TestEquipmentAndReservation()
    {
        var party = Party();
        var member = party.GetMemberState("hero");
        using var manager = Manager(party);
        var before = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        var item = _content.Items[new StringName("acc_dawn_paladin_necklace_1")];
        var instance = EquipmentInstanceState.CreateInstance(item.ItemId, "practice_equipment_test");
        instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
        instance.current_durability = 200;
        _test.True(member.equipment_state.SetEquippedEntry("necklace", item.ItemId, item.GetEquipmentSlotIdsTyped(), instance), "Practice fixture equips MP and willpower gear.");
        var equipped = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        _test.Eq(equipped.DailyWork, before.DailyWork, "Equipment does not affect permanent training work.");
        _test.Eq(equipped.Threshold, before.Threshold, "Equipment does not alter the soft threshold.");
        _test.Eq(equipped.DailyRecovery, before.DailyRecovery, "Equipment does not alter permanent recovery rate.");
        _test.True(equipped.EffectiveMaximum > before.EffectiveMaximum, "Equipped MP increases the available pool.");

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
        _test.True(setup != null, "A charged reservation fixture is valid.");
        if (setup == null) return;
        party.SetMemberState(member.WithContingencySetupsForMutation(new[] { setup }));
        member = party.GetMemberState("hero");
        var reserved = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        _test.Eq(reserved.DailyWork, equipped.DailyWork, "Reservation does not alter training work.");
        _test.Eq(reserved.DailyRecovery, equipped.DailyRecovery, "Reservation does not alter recovery rate.");
        _test.Eq(reserved.EffectiveMaximum, equipped.EffectiveMaximum - 6, "Reservation reduces available MP.");
        member.SetCurrentMp(reserved.EffectiveMaximum - 1);
        manager.AdvancePracticeAndNaturalProgression(0, 1);
        var after = manager.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
        _test.True(member.current_mp <= after.EffectiveMaximum, "Recovery is clamped to the reserved usable maximum.");
    }
}
