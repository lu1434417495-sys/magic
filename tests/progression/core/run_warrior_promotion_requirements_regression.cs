using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

public partial class run_warrior_promotion_requirements_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            CheckStrictRequirementImport();
            CheckAuthoredRequirements(content);
            CheckFirstPromotion(content);
            CheckDeepCoreFacts(content);
            CheckDynamicCap(content);
            CheckProductionRoute(content);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Warrior promotion requirements regression"));
    }

    private void CheckStrictRequirementImport()
    {
        const string valid = """
        {"schema":1,"domain":"professions","family":"test","templates":{},"entries":[{
          "profession_id":"book_profession","display_name":"Book profession","description":"Book-only test",
          "max_rank":1,"hit_die_sides":10,"bab_progression":"full","is_initial_profession":true,"unlock_knowledge_id":"",
          "unlock_requirement":{"required_skill_ids":[],"required_tag_rules":[{
            "tag":"melee","count":1,"skill_state":"core_qualified","origin_filter":"unmerged_only",
            "selection_role":"assigned_core","learn_source_filter":"book","min_skill_level":0,
            "require_previous_profession_promotion":false
          }],"required_profession_ranks":[],"required_attribute_rules":[],"required_reputation_rules":[],
          "assigned_core_must_be_subset_of_qualifiers":false},
          "rank_requirements":[],"granted_skills":[],"attribute_modifiers":[],"active_conditions":[],
          "reactivation_mode":"auto","dependency_visibility_mode":"count_when_hidden"
        }]}
        """;
        ContentImportBatch<ProfessionImportModel> Import(string json) => ProfessionIdentityJsonImport
            .CreateProfessionDescriptor("res://test/professions", new RequirementReader(json)).Import();
        var accepted = Import(valid);
        _test.False(accepted.HasErrors, "The new requirement fields pass the production strict importer.");
        if (accepted.Entries.Count == 1)
        {
            var definition = ProfessionIdentityDefinitionProjector.Project(accepted.Entries[0].Import);
            _test.Eq(definition.UnlockRequirement.RequiredTagRules[0].LearnSourceFilterKind,
                TagRequirementLearnSourceFilter.Book, "Strict JSON projects the typed Book filter.");
        }
        JsonNode omittedDocument = JsonNode.Parse(valid);
        JsonObject omittedRule = omittedDocument["entries"][0]["unlock_requirement"]["required_tag_rules"][0].AsObject();
        foreach (string field in new[] { "learn_source_filter", "min_skill_level", "require_previous_profession_promotion" })
            omittedRule.Remove(field);
        var omitted = Import(omittedDocument.ToJsonString());
        _test.False(omitted.HasErrors, "Omitting the optional fields preserves the current schema defaults.");
        if (omitted.Entries.Count == 1)
        {
            TagRequirementDefinition rule = ProfessionIdentityDefinitionProjector.Project(omitted.Entries[0].Import)
                .UnlockRequirement.RequiredTagRules[0];
            _test.Eq(rule.LearnSourceFilterKind, TagRequirementLearnSourceFilter.Any,
                "An omitted source filter remains Any for the other six professions.");
            _test.Eq(rule.MinSkillLevel, 0, "An omitted minimum skill level remains zero.");
            _test.False(rule.RequirePreviousProfessionPromotion, "An omitted history condition remains disabled.");
        }
        foreach (var change in new[]
                 {
                     ("\"learn_source_filter\":\"book\"", "\"learn_source_filter\":\"books\"", "/learn_source_filter"),
                     ("\"min_skill_level\":0", "\"min_skill_level\":-1", "/min_skill_level"),
                     ("\"require_previous_profession_promotion\":false", "\"require_previous_profession_promotion\":true", "/require_previous_profession_promotion"),
                 })
        {
            var rejected = Import(valid.Replace(change.Item1, change.Item2, StringComparison.Ordinal));
            _test.True(rejected.HasErrors && rejected.Diagnostics.Any(diagnostic =>
                diagnostic.RuleId == "identity.json.value.invalid"
                && diagnostic.JsonPointer.EndsWith(change.Item3, StringComparison.Ordinal)),
                "Malformed requirement semantics fail at their actual JSON field.");
        }
        foreach (string field in new[] { "learn_source_filter", "min_skill_level", "require_previous_profession_promotion" })
        {
            JsonNode nullDocument = JsonNode.Parse(valid);
            nullDocument["entries"][0]["unlock_requirement"]["required_tag_rules"][0][field] = null;
            _test.True(Import(nullDocument.ToJsonString()).HasErrors,
                $"Explicit null for {field} cannot replace its current-schema default.");
        }
    }

    private sealed class RequirementReader : IContentJsonSourceReader
    {
        private readonly string _json;
        internal RequirementReader(string json) => _json = json;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            new[] { new ContentJsonSourceText("profession_requirement.json", _json) };
    }

    private void CheckAuthoredRequirements(ContentSnapshot content)
    {
        ProfessionDefinition warrior = content.Professions["warrior"];
        for (int rank = 1; rank <= 20; rank++)
        {
            var rules = rank == 1 ? warrior.UnlockRequirement.RequiredTagRules
                : warrior.GetRankRequirement(rank).RequiredTagRules;
            _test.Eq(rules.First(rule => rule.SkillStateKind == TagRequirementSkillState.CoreQualified).Count,
                rank, $"Rank {rank} requires exactly the target rank in qualified cores.");
            foreach (var rule in rules)
            {
                _test.Eq(rule.Tag, new StringName("melee"), "All counts use melee tags.");
                _test.Eq(rule.OriginFilterKind, TagRequirementOriginFilter.UnmergedOnly, "Merged skills are excluded.");
                _test.Eq(rule.LearnSourceFilterKind, TagRequirementLearnSourceFilter.Book, "All counts explicitly require Book.");
            }
            var deep = rules.FirstOrDefault(rule => rule.RequirePreviousProfessionPromotion);
            int expected = rank >= 20 ? 8 : rank >= 16 ? 6 : rank >= 12 ? 4 : rank >= 8 ? 2 : 0;
            _test.Eq(deep?.Count ?? 0, expected, $"Rank {rank} keeps its deep-core requirement.");
            if (deep != null) _test.Eq(deep.MinSkillLevel, 5, "Deep mastery excludes native 3/3.");
        }
        _test.Eq(warrior.UnlockRequirement.RequiredTagRules.First(rule =>
            rule.SelectionRoleKind == TagRequirementSelectionRole.Qualifier).Count, 3,
            "Entering the profession requires three learned skills.");
        _test.False(warrior.GetGrantedSkillsForRank(1).Any(grant => grant.SkillId == "warrior_toughness"),
            "Rank 1 no longer grants the old toughness passive.");
        foreach (ProfessionDefinition other in content.Professions.Values.Where(value => value.ProfessionId != "warrior"))
        {
            var rules = other.RankRequirements.SelectMany(value => value.RequiredTagRules)
                .Concat(other.UnlockRequirement.RequiredTagRules);
            _test.True(rules.All(rule => !rule.RequirePreviousProfessionPromotion && rule.MinSkillLevel == 0
                && rule.LearnSourceFilterKind == TagRequirementLearnSourceFilter.Any),
                $"{other.ProfessionId}: this change adds no warrior-only gates to other professions.");
        }
    }

    private void CheckFirstPromotion(ContentSnapshot content)
    {
        PartyMemberState member = ProfessionRankProgressionTestFixture.BuildMember(content, "warrior", 1,
            (before, service, _, selection) =>
            {
                _test.Eq(selection.QualifierSkillIds.Count, 3, "First promotion selects three learned qualifiers.");
                _test.Eq(selection.AssignedCoreSkillIds.Count, 1, "Only the trigger needs a core slot.");
                foreach (StringName id in selection.QualifierSkillIds.Where(id => id != selection.GrowthTriggerSkillId))
                {
                    UnitSkillProgress learned = before.progression.GetSkillProgress(id);
                    _test.Eq(learned.skill_level, 0, "The other two learned books may remain level zero.");
                    _test.False(learned.is_core, "The other two qualifiers need no prior core slot.");
                }
                _test.Eq(service.GetPromotionRequirementProgress("warrior", selection.GrowthTriggerSkillId)
                    .TagRequirements.First(rule => rule.Requirement.SkillStateKind == TagRequirementSkillState.CoreQualified)
                    .ProjectedCount, 1, "Preview includes the pending trigger as one qualified core.");
                var invalid = before.progression.DuplicateState();
                invalid.GetSkillProgress(selection.QualifierSkillIds.First(id => id != selection.GrowthTriggerSkillId))
                    .merged_from_skill_ids.Add("merged_source");
                var rejected = ProfessionRankProgressionTestFixture.CreateService(content, invalid);
                _test.False(rejected.PreparePromotion("warrior", selection,
                    CharacterHealthGrowthRules.ResolveContext(before, content.IdentityCatalog)).Ok,
                    "A merged level-zero qualifier cannot satisfy the three-book entry requirement.");
            });
        _test.Eq(member.progression.GetProfessionProgress("warrior").rank, 1, "The minimal entry setup formally promotes.");
    }

    private void CheckDeepCoreFacts(ContentSnapshot content)
    {
        TagRequirementDefinition deep = content.Professions["warrior"].GetRankRequirement(8)
            .RequiredTagRules.First(rule => rule.RequirePreviousProfessionPromotion);
        TagRequirementDefinition qualified = content.Professions["warrior"].GetRankRequirement(8)
            .RequiredTagRules.First(rule => rule.SkillStateKind == TagRequirementSkillState.CoreQualified);
        var progress = new UnitProgress { unit_id = "deep_facts" };
        var skills = new Dictionary<StringName, SkillDefinition>();
        void Add(string id, int level, int cap, int baseCap, string history = "warrior", string source = "book")
        {
            skills[id] = TestSkillDefinitionProjection.BuildSkill(id, maxLevel: cap,
                nonCoreMaxLevel: baseCap, learnSource: source, tags: new StringName[] { "melee" });
            progress.SetSkillProgress(new UnitSkillProgress
            {
                skill_id = id, is_learned = true, is_core = true,
                assigned_profession_id = "warrior", skill_level = level,
            });
            if (history != "") PromotionHistoryTestFixture.Record(progress, id, history, Math.Max(1, baseCap));
            var profession = progress.GetProfessionProgress("warrior") ?? new UnitProfessionProgress { profession_id = "warrior" };
            profession.AddCoreSkill(id);
            progress.SetProfessionProgress(profession);
        }
        Add("old_three_of_five", 3, 5, 3);
        Add("old_native_three", 3, 3, 0);
        Add("old_five", 5, 5, 0);
        Add("old_seven", 7, 7, 5);
        Add("other_history", 5, 5, 0, "other");
        Add("new_native_five", 5, 5, 0, "");
        Add("innate", 5, 5, 0, source: "innate");
        var rules = new ProfessionRuleService();
        rules.Setup(progress, skills, content.Professions);
        bool Matches(string id) => rules.SkillMatchesTagRequirement(id, "warrior", deep, true,
            new StringName[] { "new_native_five" });
        _test.True(rules.SkillMatchesTagRequirement("old_three_of_five", "warrior", qualified, false),
            "An old 3/5 retains ordinary core qualification.");
        _test.False(Matches("old_three_of_five"), "An old 3/5 is not deeply mastered.");
        _test.False(Matches("old_native_three"), "Native 3/3 cannot count as deep mastery.");
        _test.True(Matches("old_five"), "Previously promoted native 5/5 counts without an expanded cap.");
        _test.True(Matches("old_seven"), "Previously promoted 7/7 counts.");
        _test.False(Matches("other_history"), "Consumption in another profession does not count.");
        _test.False(Matches("new_native_five"), "A fully trained new trigger cannot count before its first commit.");
        _test.False(Matches("innate"), "An innate definition cannot count as a Book core.");
        UnitSkillProgress skill = progress.GetSkillProgress("old_five");
        skill.skill_level = 4;
        _test.False(Matches("old_five"), "Actual level below five invalidates deep mastery.");
        skill.skill_level = 5;
        skill.assigned_profession_id = "other";
        _test.False(Matches("old_five"), "The current assignment must still belong to this profession.");
        skill.assigned_profession_id = "warrior";
        skill.merged_from_skill_ids.Add("source");
        _test.False(Matches("old_five"), "Merged old cores cannot count.");
        skill.merged_from_skill_ids.Clear();
        skill.granted_source_type = "profession";
        _test.False(Matches("old_five"), "A profession grant cannot masquerade as a learned book.");
        skill.granted_source_type = "player";
        skill.is_core = false;
        _test.False(Matches("old_five"), "Historical consumption alone cannot replace current core membership.");
    }

    private void CheckDynamicCap(ContentSnapshot content)
    {
        var progress = new UnitProgress { unit_id = "dynamic_deep" };
        PromotionHistoryTestFixture.Record(progress, "dynamic", "warrior", 3);
        var skill = new UnitSkillProgress { skill_id = "dynamic", is_learned = true, is_core = true,
            assigned_profession_id = "warrior", skill_level = 5 };
        progress.SetSkillProgress(skill);
        progress.GetProfessionProgress("warrior").AddCoreSkill("dynamic");
        var definition = new SkillDefinition("dynamic", "Dynamic", "", "", "active", 5, 3,
            "profession_rank:warrior", 4, 1, Array.Empty<int>(), new StringName[] { "melee" }, "book",
            Array.Empty<StringName>(), "standard", Array.Empty<StringName>(), new Dictionary<StringName, int>(),
            new Dictionary<StringName, int>(), Array.Empty<StringName>(), Array.Empty<StringName>(), false,
            "inherit", Array.Empty<StringName>(), "", new Dictionary<StringName, int>(), "",
            Array.Empty<AttributeModifierDefinition>(), "", new Dictionary<int, SkillDescriptionVariables>(), null);
        var rule = content.Professions["warrior"].GetRankRequirement(8).RequiredTagRules
            .First(value => value.RequirePreviousProfessionPromotion);
        var rules = new ProfessionRuleService();
        rules.Setup(progress, new Dictionary<StringName, SkillDefinition> { ["dynamic"] = definition }, content.Professions);
        _test.True(rules.SkillMatchesTagRequirement("dynamic", "warrior", rule, false), "Dynamic 5/5 currently qualifies.");
        PromotionHistoryTestFixture.Record(progress, "later_growth", "warrior", 3);
        _test.False(rules.SkillMatchesTagRequirement("dynamic", "warrior", rule, false),
            "A later cap increase to six requires retraining before the next promotion.");
        _test.Eq(progress.GetProfessionProgress("warrior").rank, 2, "Loss of current mastery does not roll back attained rank.");
        skill.skill_level = 6;
        _test.True(rules.SkillMatchesTagRequirement("dynamic", "warrior", rule, false), "Retraining restores qualification.");
    }

    private void CheckProductionRoute(ContentSnapshot content)
    {
        using var characters = new CharacterManagementModule();
        using var runtime = new BattleRuntimeModule();
        var party = new PartyState();
        bool initialized = false;
        BattleUnitState battleUnit = null;
        var completed = ProfessionRankProgressionTestFixture.BuildMember(content, "warrior", 20,
            (member, service, rank, selection) =>
            {
                PromotionRequirementProgress preview = service.GetPromotionRequirementProgress("warrior", selection.GrowthTriggerSkillId);
                _test.True(preview.TriggerReady, $"Rank {rank}: preview recognizes the real unused milestone.");
                _test.True(preview.TagRequirements.All(rule => rule.Deficit == 0), $"Rank {rank}: preview and accepted offer agree.");
                _test.Eq(preview.TriggerMilestoneLevel,
                    PromotionEligibilityRules.GetMilestoneLevel(content.Skills[selection.GrowthTriggerSkillId], member.progression),
                    "Preview uses each skill's actual milestone rather than a fixed level three.");
                UnitProgress invalid = member.progression.DuplicateState();
                invalid.GetSkillProgress(selection.GrowthTriggerSkillId).granted_source_type = "profession";
                ProgressionService rejected = ProfessionRankProgressionTestFixture.CreateService(content, invalid);
                _test.False(rejected.GetProfessionUpgradeCandidates().Any(choice =>
                    choice.DefaultSelection.GrowthTriggerSkillId == selection.GrowthTriggerSkillId
                    && choice.CandidateProfessionIdsTyped.Contains(new StringName("warrior"))),
                    $"Rank {rank}: non-book grant is absent from candidates.");
                _test.False(rejected.PreparePromotion("warrior", selection,
                    CharacterHealthGrowthRules.ResolveContext(member, content.IdentityCatalog)).Ok,
                    $"Rank {rank}: stale complete selection also rejects a non-book grant.");
                _test.False(invalid.HasUsedGrowthTrigger(selection.GrowthTriggerSkillId), "Rejected source never consumes growth.");
                SkillDefinition original = content.Skills[selection.GrowthTriggerSkillId];
                var nonBookDefinitions = content.Skills.ToDictionary(pair => pair.Key, pair => pair.Value);
                nonBookDefinitions[original.SkillId] = TestSkillDefinitionProjection.BuildSkill(original.SkillId,
                    maxLevel: original.MaxLevel, nonCoreMaxLevel: original.NonCoreMaxLevel,
                    learnSource: "innate", tags: original.Tags);
                var nonBook = new ProgressionService();
                nonBook.SetupDefinitions(member.progression, nonBookDefinitions, content.Professions);
                _test.False(nonBook.GetPromotionRequirementProgress("warrior", original.SkillId).TriggerReady,
                    $"Rank {rank}: preview rejects a non-Book definition even with player grant metadata.");
                _test.False(nonBook.PreparePromotion("warrior", selection,
                    CharacterHealthGrowthRules.ResolveContext(member, content.IdentityCatalog)).Ok,
                    $"Rank {rank}: the formal selection rejects a non-Book definition too.");
                member.SetVitals(7, 0, 0);
                if (rank < 8) return;
                PromotionTagRequirementProgress deep = preview.TagRequirements.First(rule => rule.Requirement.RequirePreviousProfessionPromotion);
                _test.Eq(deep.CurrentCount, deep.ProjectedCount, "The new trigger never inflates deep mastery in preview.");
                invalid = member.progression.DuplicateState();
                foreach (StringName id in invalid.GetProfessionProgress("warrior").core_skill_ids)
                {
                    UnitSkillProgress old = invalid.GetSkillProgress(id);
                    int cap = SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(content.Skills[id], old, invalid);
                    if (cap >= 5) old.skill_level = Math.Min(old.skill_level, cap - 1);
                }
                rejected = ProfessionRankProgressionTestFixture.CreateService(content, invalid);
                _test.True(rejected.GetPromotionRequirementProgress("warrior", selection.GrowthTriggerSkillId)
                    .TagRequirements.First(rule => rule.Requirement.RequirePreviousProfessionPromotion).Deficit > 0,
                    $"Rank {rank}: preview exposes the need to retrain old cores.");
                _test.False(rejected.PreparePromotion("warrior", selection,
                    CharacterHealthGrowthRules.ResolveContext(member, content.IdentityCatalog)).Ok,
                    $"Rank {rank}: deep mastery is rechecked on complete commit.");
                _test.Eq(invalid.GetProfessionProgress("warrior").rank, rank - 1, "Rejection preserves prior rank.");
            }, member =>
            {
                int rank = member.progression.GetProfessionProgress("warrior").rank;
                _test.Eq(party.GetMemberState(member.member_id).progression.GetProfessionProgress("warrior").rank,
                    rank, "The formal character owner publishes the attained profession rank.");
                _test.Eq(member.progression.character_level, rank, "The formal commit publishes one character level.");
                _test.Eq(member.progression.GetProfessionProgress("warrior").promotion_history.Count, rank,
                    "Every published rank retains exactly one sequential growth record.");
                _test.True(member.progression.HasValidPromotionHistory(), "Published history remains valid.");
                _test.False(member.progression.GetSkillProgress("warrior_toughness")?.is_learned == true,
                    "Formal progression never grants the removed toughness skill.");
                _test.Eq(member.current_hp, 7, "A formal promotion raises health capacity without healing current HP.");
                var features = ProfessionRankFeatureRules.Resolve(member.progression, content.Professions)
                    .Where(feature => feature.SourceProfessionId == "warrior").ToArray();
                _test.Eq(features.Length, rank >= 20 ? 5 : rank >= 8 ? 4 : rank >= 4 ? 3 : 2,
                    $"Rank {rank}: the committed owner exposes the designed feature unlocks.");
                _test.True(features.All(feature => feature.Rank == rank), "Features read the actual committed rank.");
                runtime._unit_factory.RefreshBattleUnit(battleUnit);
                _test.Eq(battleUnit.ProfessionFeatures.Count, features.Length,
                    $"Rank {rank}: the real factory refresh publishes every current profession feature.");
                _test.True(battleUnit.ProfessionFeatures.All(feature => feature.Rank == rank),
                    "An existing battle unit reads the newly committed rank through the factory.");
                _test.Eq(battleUnit.ProfessionCoreAssignments.Count, rank,
                    "Factory refresh adds the newly committed core ownership.");
                foreach (StringName id in member.progression.GetProfessionProgress("warrior").core_skill_ids)
                    _test.True(battleUnit.ProfessionCoreAssignments.TryGetValue(id, out StringName owner) && owner == "warrior",
                        "The live battle projection retains the exact committed core assignment.");
                _test.Eq(battleUnit.GetCurrentHp(), 7, "Refreshing increased health capacity never heals the live unit.");
                _test.Eq(battleUnit.GetCurrentStamina(), 7, "Refreshing increased stamina capacity never refills the live unit.");
                if (rank == 1)
                {
                    // Seed a previously consumed per-battle defense budget at the public typed state boundary.
                    battleUnit.ProfessionDefenseNextEligibleTu = 80;
                    battleUnit.ProfessionDeathSequence = 2;
                }
                _test.Eq(battleUnit.ProfessionDefenseNextEligibleTu, 80,
                    "Promotion refresh preserves the consumed defense deadline.");
                _test.Eq(battleUnit.ProfessionDeathSequence, 2L,
                    "Promotion refresh preserves the battle death identity.");
            }, (member, selection) =>
            {
                if (!initialized)
                {
                    party.SetMemberState(member);
                    party.active_member_ids.Add(member.member_id);
                    characters.setup(party, content.Skills, content.Professions, content.Achievements,
                        content.Items, content.Quests, content.Traits, null, content.IdentityCatalog);
                    runtime.setup(characters, content.Skills, item_defs: content.Items, trait_defs: content.Traits,
                        equipment_ability_bindings: content.EquipmentAbilityBindings);
                    battleUnit = runtime._unit_factory.BuildAllyUnits(party, null).Single();
                    _test.Eq(battleUnit.ProfessionFeatures.Count, 0, "The real factory begins with no pre-promotion features.");
                    _test.Eq(battleUnit.ProfessionCoreAssignments.Count, 0, "The real factory begins without phantom cores.");
                    battleUnit.SetCurrentHp(7);
                    battleUnit.SetCurrentStamina(7);
                    initialized = true;
                }
                return characters.PromoteProfession(member.member_id, "warrior", selection);
            });
        _test.Eq(completed.progression.GetProfessionProgress("warrior").rank, 20,
            "The revised production route completes twenty genuine sequential commits.");
        ActiveProfessionFeature recovery = battleUnit.ProfessionFeatures.Single(feature =>
            feature.Effect is ProfessionLowHealthRecoveryEffect);
        StringName spentRecovery = $"{recovery.SourceProfessionId}:{recovery.FeatureId}";
        battleUnit.UsedProfessionRecoveryFeatureIds.Add(spentRecovery);
        StringName removedCore = completed.progression.GetProfessionProgress("warrior").core_skill_ids[0];
        var service = ProfessionRankProgressionTestFixture.CreateService(content, completed.progression);
        _test.True(service.SetSkillCore(removedCore, false), "The formal progression service can remove an old core.");
        runtime._unit_factory.RefreshBattleUnit(battleUnit);
        _test.False(battleUnit.ProfessionCoreAssignments.ContainsKey(removedCore),
            "Factory refresh removes stale core ownership after a core change.");
        var assignments = new ProfessionAssignmentService();
        assignments.Setup(completed.progression, content.Skills, content.Professions);
        _test.True(assignments.PromoteNonCoreToCore(removedCore, "warrior"), "The existing assignment service restores the old core.");
        runtime._unit_factory.RefreshBattleUnit(battleUnit);
        _test.Eq(battleUnit.ProfessionCoreAssignments[removedCore], new StringName("warrior"),
            "Factory refresh reflects the restored current profession ownership.");
        _test.True(battleUnit.UsedProfessionRecoveryFeatureIds.Contains(spentRecovery),
            "Repeated real factory refresh cannot renew an already consumed recovery allowance.");
        _test.Eq(battleUnit.ProfessionDefenseNextEligibleTu, 80, "Core changes cannot renew the defense clock.");
        _test.Eq(battleUnit.GetCurrentHp(), 7, "Core refresh does not heal HP.");
        _test.Eq(battleUnit.GetCurrentStamina(), 7, "Core refresh does not refill stamina.");
    }
}
