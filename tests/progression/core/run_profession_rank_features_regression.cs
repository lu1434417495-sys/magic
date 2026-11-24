using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

public partial class run_profession_rank_features_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            CheckRanksAndAttributes(content);
            CheckInactiveAndDetachedDefinitions(content);
            CheckCharacterRefreshDoesNotHeal(content);
            CheckInvalidAuthoring();
            CheckOmittedAuthoringDefaults();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Profession rank features regression"));
    }

    private void CheckRanksAndAttributes(ContentSnapshot content)
    {
        ProfessionDefinition warrior = content.Professions["warrior"];
        _test.Eq(warrior.RankFeatures.Count, 5, "Five profession features are authored independently from learned skills.");
        _test.False(warrior.GrantedSkills.Any(x => x.SkillId == "warrior_toughness"), "The old toughness skill is not a profession grant.");
        int[] hp = { 0, 2, 4, 6, 8, 12, 16, 20, 24, 30, 36, 42, 48, 56, 64, 72, 80, 92, 104, 116, 128 };
        var progress = new UnitProgress();
        var profession = new UnitProfessionProgress { profession_id = "warrior" };
        progress.SetProfessionProgress(profession);
        profession = progress.GetProfessionProgress("warrior");
        progress.unit_base_attributes.SetAttributeValue("hp_max", 50);
        var context = new AttributeSourceContext { unit_progress = progress, profession_defs = content.Professions };
        var attributes = new AttributeService();
        attributes.SetupContext(context);
        int baseHp = attributes.GetTotalValue("hp_max"), baseStamina = attributes.GetTotalValue("stamina_max");
        int baseRecovery = attributes.GetTotalValue(AttributeService.STAMINA_RECOVERY_PERCENT_BONUS);
        for (int rank = 0; rank <= 20; rank++)
        {
            profession.rank = rank;
            attributes.InvalidateSnapshot();
            var features = ProfessionRankFeatureRules.Resolve(progress, content.Professions);
            _test.Eq(features.Count, rank == 0 ? 0 : rank < 4 ? 2 : rank < 8 ? 3 : rank < 20 ? 4 : 5,
                $"Rank {rank}: feature unlock boundaries.");
            _test.Eq(attributes.GetTotalValue("hp_max"), baseHp + hp[rank], $"Rank {rank}: cumulative fixed HP.");
            _test.Eq(attributes.GetTotalValue("stamina_max"), baseStamina + hp[rank] / 2, $"Rank {rank}: cumulative fixed stamina.");
            _test.Eq(attributes.GetTotalValue(AttributeService.STAMINA_RECOVERY_PERCENT_BONUS), baseRecovery, $"Rank {rank}: no natural recovery bonus.");
            _test.Eq(progress.unit_base_attributes.GetAttributeValue("hp_max"), 50, "Projection does not write permanent base HP.");
            _test.Eq(progress.GetSortedSkillIdsTyped().Count, 0, "Feature projection never learns skills.");
            _test.Eq(profession.core_skill_ids.Count, 0, "Features do not occupy core slots.");
            var entries = new List<GameRuntimeCharacterInfoEntry>();
            ProfessionRankFeatureDisplayText.AppendEntries(entries, features);
            _test.Eq(entries.Count, features.Count, "Every effective feature appears in the shared character presentation.");
            if (rank == 0) continue;
            _test.True(features.All(x => x.SourceProfessionId == "warrior" && x.Rank == rank), "Presentation retains source and effective rank.");
            var defense = (ProfessionPhysicalReductionEffect)features.First(x => x.Effect is ProfessionPhysicalReductionEffect).Effect;
            _test.Eq(defense.Amount, rank < 8 ? 1 : rank < 16 ? 2 : 3, "Physical reduction tier.");
            _test.Eq(defense.IntervalTu, 80, "Physical reduction interval stays 80 TU.");
            if (rank >= 4)
                _test.Eq(((ProfessionStaminaDiscountEffect)features.First(x => x.Effect is ProfessionStaminaDiscountEffect).Effect).Percent,
                    rank / 4 * 5, "Stamina discount tier.");
            if (rank >= 8)
            {
                var save = (ProfessionSaveBonusEffect)features.First(x => x.Effect is ProfessionSaveBonusEffect).Effect;
                _test.Eq(save.Bonus, rank / 4 - 1, "Save bonus tier.");
                _test.True(save.SaveTags.SequenceEqual(new StringName[] { "frightened", "dragon_frightful_presence", "charm" }), "Only the three approved save tags.");
            }
            if (rank == 20)
            {
                var recovery = (ProfessionLowHealthRecoveryEffect)features.Last().Effect;
                _test.Eq(recovery.ThresholdPercent, 35, "Low health threshold.");
                _test.Eq(recovery.Hp, 40, "Raw HP recovery.");
                _test.Eq(recovery.Stamina, 40, "Raw stamina recovery.");
            }
        }
    }

    private void CheckInactiveAndDetachedDefinitions(ContentSnapshot content)
    {
        var progress = new UnitProgress();
        progress.SetProfessionProgress(new UnitProfessionProgress { profession_id = "warrior", rank = 20 });
        var profession = progress.GetProfessionProgress("warrior");
        profession.is_active = false;
        _test.Eq(ProfessionRankFeatureRules.Resolve(progress, content.Professions).Count, 0, "Inactive profession grants no features.");
        profession.is_active = true;
        profession.is_hidden = true;
        _test.Eq(ProfessionRankFeatureRules.Resolve(progress, content.Professions).Count, 0, "Hidden profession grants no features.");
        profession.is_hidden = false;
        profession.rank = 0;
        _test.Eq(ProfessionRankFeatureRules.Resolve(progress, content.Professions).Count, 0, "Rank zero never rounds up to rank one.");
        var tags = new List<StringName> { "charm" };
        var save = new ProfessionSaveBonusEffect(tags, 2);
        tags.Clear();
        _test.Eq(save.SaveTags.Count, 1, "Immutable save projection freezes authored collections.");
    }

    private void CheckCharacterRefreshDoesNotHeal(ContentSnapshot content)
    {
        var party = new PartyState();
        var member = new PartyMemberState { member_id = "feature_projection", progression = new UnitProgress() };
        member.progression.unit_base_attributes.SetAttributeValue("hp_max", 50);
        member.progression.SetProfessionProgress(new UnitProfessionProgress { profession_id = "warrior", rank = 4 });
        member.SetVitals(7, 0, 0);
        party.SetMemberState(member);
        using var manager = new CharacterManagementModule();
        manager.setup(party, content.Skills, content.Professions, progression_identity_catalog: content.IdentityCatalog);
        PartyMemberState actual = manager.GetMemberState(member.member_id);
        int before = manager.GetMemberAttributeSnapshot(member.member_id).GetValue("hp_max");
        actual.progression.GetProfessionProgress("warrior").rank = 5;
        int after = manager.GetMemberAttributeSnapshot(member.member_id).GetValue("hp_max");
        _test.Eq(after - before, 4, "Crossing rank 4 to 5 adds four fixed HP through the formal character attribute owner.");
        _test.Eq(actual.current_hp, 7, "Character refresh after max HP growth does not heal current HP.");
        var passive = manager.BuildPassiveSourceContext(member.member_id);
        _test.Eq(passive.profession_features.Count, 3, "Battle passive context consumes the same effective feature projection.");
        _test.Eq(actual.current_hp, 7, "Building battle passive context does not heal.");
    }

    private void CheckOmittedAuthoringDefaults()
    {
        const string entry = """
            {"profession_id":"fixture","display_name":"Fixture","description":"Fixture profession",
             "max_rank":20,"hit_die_sides":10,"bab_progression":"full","is_initial_profession":true,
             "unlock_knowledge_id":"","unlock_requirement":null,"rank_requirements":[],"granted_skills":[],
             "attribute_modifiers":[],"active_conditions":[],"reactivation_mode":"auto","dependency_visibility_mode":"count_when_hidden"}
            """;
        const string feature = """
            {"feature_id":"defense","display_name":"Defense","description":"Fixture defense",
             "physical_reduction":[{"min_rank":1,"amount":1,"interval_tu":80}]}
            """;
        var omitted = ImportSingle(entry);
        _test.False(omitted.HasErrors, "Omitted rank_features imports through the strict production descriptor.");
        if (!omitted.HasErrors)
            _test.Eq(omitted.Entries.Single().Import.Content.RankFeatures.Count, 0,
                "Omitted rank_features preserves the current-schema empty default.");
        JsonObject configured = JsonNode.Parse(entry).AsObject();
        configured["rank_features"] = new JsonArray(JsonNode.Parse(feature));
        var populated = ImportSingle(configured.ToJsonString());
        _test.False(populated.HasErrors, "Unselected effect families may be omitted.");
        if (!populated.HasErrors)
        {
            var value = populated.Entries.Single().Import.Content.RankFeatures.Single();
            _test.Eq(value.AttributeGrowth.Count + value.StaminaDiscount.Count + value.SaveBonus.Count
                + value.LowHealthRecovery.Count, 0, "All omitted effect-family collections stay nonnull and empty.");
        }
        configured["rank_features"] = null;
        AssertExplicitNullRejected(ImportSingle(configured.ToJsonString()));
        foreach (string key in new[] { "attribute_growth", "physical_reduction", "stamina_discount", "save_bonus", "low_health_recovery" })
        {
            JsonObject explicitNull = JsonNode.Parse(feature).AsObject();
            explicitNull[key] = null;
            configured["rank_features"] = new JsonArray(explicitNull);
            AssertExplicitNullRejected(ImportSingle(configured.ToJsonString()));
        }
    }

    private void AssertExplicitNullRejected(ContentImportBatch<ProfessionImportModel> batch)
    {
        _test.True(batch.Diagnostics.Any(value => value.RuleId == ContentJsonTemplateMerger.NullNotAllowedRule),
            "Explicit null remains rejected instead of being converted into an omitted default.");
        _test.Eq(batch.Entries.Count, 0, "Invalid explicit-null content never publishes an import entry.");
    }

    private static ContentImportBatch<ProfessionImportModel> ImportSingle(string entry)
    {
        string document = "{\"schema\":1,\"domain\":\"professions\",\"family\":\"fixture\",\"templates\":{},\"entries\":[" + entry + "]}";
        return ProfessionIdentityJsonImport.CreateProfessionDescriptor("res://virtual/professions",
            new FeatureSourceReader(new ContentJsonSourceText("features.json", document))).Import();
    }

    private sealed class FeatureSourceReader : IContentJsonSourceReader
    {
        private readonly ContentJsonSourceText _source;
        internal FeatureSourceReader(ContentJsonSourceText source) => _source = source;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => new[] { _source };
    }

    private void CheckInvalidAuthoring()
    {
        var context = new JsonContentEntryContext("professions", "fixture", "fixture", "");
        ProfessionRankFeatureJsonDto Feature(IReadOnlyList<ProfessionAttributeGrowthJsonDto> segments) => new()
        {
            FeatureId = "growth", DisplayName = "Growth", Description = "Growth fixture", AttributeGrowth = segments,
        };
        foreach (var segments in new[]
        {
            new[] { new ProfessionAttributeGrowthJsonDto { FromRank = 2, ToRank = 20, HpPerRank = 1 } },
            new[] { new ProfessionAttributeGrowthJsonDto { FromRank = 1, ToRank = 19, HpPerRank = 1 } },
            new[] { new ProfessionAttributeGrowthJsonDto { FromRank = 1, ToRank = 20, HpPerRank = -1 } },
            new[] { new ProfessionAttributeGrowthJsonDto { FromRank = 1, ToRank = 21, HpPerRank = 1 } },
            new[] { new ProfessionAttributeGrowthJsonDto { FromRank = 1, ToRank = 20, HpPerRank = int.MaxValue } },
            new[] { new ProfessionAttributeGrowthJsonDto { FromRank = 1, ToRank = 10, StaminaPerRank = 200000000 },
                new ProfessionAttributeGrowthJsonDto { FromRank = 11, ToRank = 20, StaminaPerRank = 200000000 } },
        })
            _test.True(ProfessionRankFeatureValidation.Validate(context, new[] { Feature(segments) }, 20).Count > 0,
                "Reject invalid rank coverage, negative increments and cumulative HP/stamina overflow.");
        var unknownSave = new ProfessionRankFeatureJsonDto
        {
            FeatureId = "save", DisplayName = "Save", Description = "Save fixture",
            SaveBonus = new[] { new ProfessionSaveBonusJsonDto { MinRank = 1, Bonus = 1, SaveTags = new[] { "invented_tag" } } },
        };
        _test.True(ProfessionRankFeatureValidation.Validate(context, new[] { unknownSave }, 20).Count > 0,
            "Unknown save tags cannot enter the immutable snapshot.");
    }
}
