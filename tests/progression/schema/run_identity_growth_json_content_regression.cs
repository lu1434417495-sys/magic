using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_identity_growth_json_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        TestProductionSnapshotUsesJsonDefinitions();
        TestRemovedGnomeIdentityCannotBeCreated();
        TestEveryDomainImportsStrictPlainContent();
        TestClosedKindsAndUnknownMembersFailClosed();
        TestRacialGrowthHitDieCountContract();
        TestSchemaAndOfflineRegistrationsAreComplete();
        RequestTestExit(_test.Finish("Identity growth JSON content regression"));
    }

    private void TestProductionSnapshotUsesJsonDefinitions()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        _test.Eq(snapshot.Professions.Count, 7, "production snapshot 应发布 7 个 profession definition。");
        _test.Eq(snapshot.Races.Count, 12, "production snapshot 应发布 12 个 race definition。");
        _test.Eq(snapshot.Subraces.Count, 45, "production snapshot 应发布 45 个 subrace definition。");
        _test.Eq(snapshot.Origins.Count, 6, "production snapshot 应发布六个人类出身。");
        _test.Eq(snapshot.FaithDeities.Count, 2, "production snapshot 应发布 2 个 faith definition。");
        _test.Eq(snapshot.AgeProfiles.Count, 13, "production snapshot 应发布 13 个 age profile definition。");
        _test.Eq(snapshot.RacialGrowthProfiles.Count, 13, "production snapshot 应发布含半巨人的 13 个 racial growth profile definition。");
        _test.Eq(snapshot.Bloodlines.Count, 2, "production snapshot 应发布 2 个 bloodline root definition。");
        _test.Eq(snapshot.BloodlineStages.Count, 1, "production snapshot 应发布 1 个 bloodline stage definition。");
        _test.Eq(snapshot.Ascensions.Count, 2, "production snapshot 应发布 2 个 ascension root definition。");
        _test.Eq(snapshot.AscensionStages.Count, 1, "production snapshot 应发布 1 个 ascension stage definition。");
        _test.Eq(snapshot.StageAdvancements.Count, 1, "production snapshot 应发布 1 个 stage advancement definition。");

        RaceDefinition human = snapshot.Races["human"];
        _test.Eq(human.DefaultSubraceId, new StringName("common_human"), "race 到 subrace 应只保留 ID 关系。");
        _test.Eq(human.AgeProfileId, new StringName("human_age_profile"), "race 到 age profile 应只保留 ID 关系。");
        _test.Eq(snapshot.Bloodlines["titan"].StageIds[0], new StringName("titan_awakened"), "bloodline stage 应通过 ID 连接。");
        _test.Eq(snapshot.AscensionStages["titan_avatar"].AscensionId, new StringName("titan_blood_ascension"), "ascension stage 应通过 ID 连接。");
    }

    private void TestRemovedGnomeIdentityCannotBeCreated()
    {
        ProgressionIdentityCatalogData catalog = GameSessionTestFactory.GetProcessSnapshot().IdentityCatalog;
        _test.False(CharacterCreationIdentityOptionService.CollectCreationRaceIds(catalog)
            .Contains(new StringName("gnome")), "移除的侏儒不得出现在正式建卡候选中。");
        _test.Eq(CharacterCreationIdentityOptionService.CollectSubraceIdsForRace(catalog, "gnome").Count,
            0, "移除的侏儒不得保留任何亚种候选。");
        foreach (string subraceId in new[] { "forest_gnome", "deep_gnome", "rock_gnome" })
        {
            using var payload = new Godot.Collections.Dictionary
            {
                ["display_name"] = "Removed identity probe",
                ["race_id"] = "gnome", ["subrace_id"] = subraceId,
                ["natural_age_stage_id"] = "young_adult", ["age_years"] = 35,
                ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10,
                ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
                ["action_threshold"] = 30, ["reroll_count"] = 0,
            };
            PartyMemberState created = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "removed_identity", payload, catalog);
            _test.True(created == null, $"过期的 {subraceId} 建卡请求应被正式入口拒绝。");
            var staleMember = new PartyMemberState
            {
                member_id = "removed_identity", race_id = "gnome", subrace_id = subraceId,
            };
            _test.True(IdentityPayloadValidator.ValidateMemberIdentityTyped(staleMember, catalog)
                .Any(error => error.Contains("references missing race gnome", StringComparison.Ordinal)),
                "保存身份校验应拒绝缺失的侏儒种族，不静默替换为其他种族。");
        }
    }

    private void TestEveryDomainImportsStrictPlainContent()
    {
        var reader = new GodotContentJsonSourceReader();
        AssertBatch(ProfessionIdentityJsonImport.CreateProfessionDescriptor(ProfessionIdentityJsonDomains.ProfessionDirectory, reader).Import(), 7, "professions");
        AssertBatch(ProfessionIdentityJsonImport.CreateRaceDescriptor(ProfessionIdentityJsonDomains.RaceDirectory, reader).Import(), 12, "races");
        AssertBatch(ProfessionIdentityJsonImport.CreateSubraceDescriptor(ProfessionIdentityJsonDomains.SubraceDirectory, reader).Import(), 45, "subraces");
        AssertBatch(ProfessionIdentityJsonImport.CreateOriginDescriptor(ProfessionIdentityJsonDomains.OriginDirectory, reader).Import(), 6, "origins");
        AssertBatch(ProfessionIdentityJsonImport.CreateFaithDescriptor(ProfessionIdentityJsonDomains.FaithDirectory, reader).Import(), 2, "faith");
        AssertBatch(ProfessionIdentityJsonImport.CreateAgeProfileDescriptor(ProfessionIdentityJsonDomains.AgeProfileDirectory, reader).Import(), 13, "age_profiles");
        AssertBatch(ProfessionIdentityJsonImport.CreateRacialGrowthProfileDescriptor(ProfessionIdentityJsonDomains.RacialGrowthProfileDirectory, reader).Import(), 13, "racial_growth_profiles");
        AssertBatch(ProfessionIdentityJsonImport.CreateBloodlineDescriptor(ProfessionIdentityJsonDomains.BloodlineDirectory, reader).Import(), 3, "bloodlines");
        AssertBatch(ProfessionIdentityJsonImport.CreateAscensionDescriptor(ProfessionIdentityJsonDomains.AscensionDirectory, reader).Import(), 3, "ascensions");
        AssertBatch(ProfessionIdentityJsonImport.CreateStageAdvancementDescriptor(ProfessionIdentityJsonDomains.StageAdvancementDirectory, reader).Import(), 1, "stage_advancements");
    }

    private void TestClosedKindsAndUnknownMembersFailClosed()
    {
        const string unknownRaceField = """
        {"schema":1,"domain":"races","family":"test","templates":{},"entries":[{
          "race_id":"human","display_name":"Human","description":"Human","age_profile_id":"human_age_profile",
          "default_subrace_id":"common_human","subrace_ids":["common_human"],"body_size_category":"medium",
          "base_speed":6,"hit_die_sides":8,"hit_die_count":1,"attribute_modifiers":[],"trait_ids":[],"racial_granted_skills":[],"proficiency_tags":[],
          "vision_tags":[],"save_advantage_tags":[],"save_disadvantage_tags":[],"save_immunity_tags":[],
          "damage_resistances":{},"dialogue_tags":[],"racial_trait_summary":[],"unexpected":true
        }]}
        """;
        ContentImportBatch<RaceImportModel> raceBatch = ProfessionIdentityJsonImport
            .CreateRaceDescriptor("res://fake/races", new FakeReader("race.json", unknownRaceField))
            .Import();
        _test.True(raceBatch.HasErrors, "strict race DTO 应拒绝额外字段。");
        _test.True(raceBatch.Diagnostics.Any(value => value.RuleId == "identity.json.dto.invalid"), "额外字段应给出稳定 strict DTO rule id。");

        const string unknownBloodlineKind = """
        {"schema":1,"domain":"bloodlines","family":"test","templates":{},"entries":[{
          "entry_id":"mystery","kind":"mystery","payload":{}
        }]}
        """;
        ContentImportBatch<BloodlineImportModel> bloodlineBatch = ProfessionIdentityJsonImport
            .CreateBloodlineDescriptor("res://fake/bloodlines", new FakeReader("bloodline.json", unknownBloodlineKind))
            .Import();
        _test.True(bloodlineBatch.HasErrors, "bloodline closed kind 应拒绝未知 kind。");
        _test.True(bloodlineBatch.Diagnostics.Any(value => value.RuleId == "identity.json.kind.unknown" && value.JsonPointer.EndsWith("/kind", StringComparison.Ordinal)), "未知 kind 诊断应定位 discriminator。");
    }

    private void TestRacialGrowthHitDieCountContract()
    {
        const string valid = """
        {"schema":1,"domain":"racial_growth_profiles","family":"test","templates":{},"entries":[{
          "profile_id":"test_growth","race_id":"human","cap":100,"initial_points":0,
          "stages":[
            {"stage_id":"child","display_name":"Child","minimum_points":0,"racial_hit_die_count":2,"attribute_modifiers":[]},
            {"stage_id":"adult","display_name":"Adult","minimum_points":100,"attribute_modifiers":[]}
          ]
        }]}
        """;
        ContentImportBatch<RacialGrowthProfileImportModel> validBatch = ImportGrowth(valid);
        _test.Eq(validBatch.Diagnostics.Count, 0, "阶段生命骰正数和缺省值应通过 strict importer。");
        if (validBatch.Entries.Count == 1)
        {
            RacialGrowthProfileDefinition definition =
                ProfessionIdentityDefinitionProjector.Project(validBatch.Entries[0].Import);
            _test.Eq<int?>(definition.Stages[0].RacialHitDieCount, 2, "显式阶段生命骰数量应进入 definition。");
            _test.Eq<int?>(definition.Stages[1].RacialHitDieCount, null, "缺省阶段生命骰数量应保持 null，由 race 解析。");
        }

        foreach (int count in new[] { 0, -1 })
        {
            ContentImportBatch<RacialGrowthProfileImportModel> batch = ImportGrowth(valid.Replace(
                "\"racial_hit_die_count\":2", $"\"racial_hit_die_count\":{count}",
                StringComparison.Ordinal
            ));
            _test.True(batch.HasErrors, $"阶段生命骰数量 {count} 应被拒绝。");
            _test.True(batch.Diagnostics.Any(value =>
                value.RuleId == "identity.json.value.invalid"
                && value.JsonPointer.EndsWith("/stages/0/racial_hit_die_count", StringComparison.Ordinal)
            ), "非正阶段生命骰数量应定位原字段。");
        }

        ContentImportBatch<RacialGrowthProfileImportModel> decreasing = ImportGrowth(valid.Replace(
            "\"minimum_points\":100,\"attribute_modifiers\":[]",
            "\"minimum_points\":100,\"racial_hit_die_count\":1,\"attribute_modifiers\":[]",
            StringComparison.Ordinal
        ));
        _test.True(decreasing.HasErrors, "同一 profile 的显式阶段生命骰数量下降应被拒绝。");
        _test.True(decreasing.Diagnostics.Any(value =>
            value.RuleId == "identity.json.value.invalid"
            && value.JsonPointer.EndsWith("/stages/1/racial_hit_die_count", StringComparison.Ordinal)
        ), "阶段生命骰数量下降应定位后一个阶段。");
    }

    private static ContentImportBatch<RacialGrowthProfileImportModel> ImportGrowth(string json) =>
        ProfessionIdentityJsonImport
            .CreateRacialGrowthProfileDescriptor(
                "res://fake/racial_growth_profiles", new FakeReader("growth.json", json)
            )
            .Import();

    private void TestSchemaAndOfflineRegistrationsAreComplete()
    {
        _test.Eq(ProfessionIdentityJsonDomains.SchemaRegistrations.Count, 10, "身份/成长切片应暴露十个唯一 schema registration。");
        IReadOnlyList<IContentJsonOfflineValidationDomain> offline = ProfessionIdentityJsonImport.CreateOfflineDomains().ToArray();
        _test.Eq(offline.Count, 10, "身份/成长切片应暴露十个 offline validation domain。");
        _test.Eq(offline.Select(value => value.DomainId).Distinct(StringComparer.Ordinal).Count(), 10, "offline domain id 必须唯一。");
    }

    private void AssertBatch<T>(ContentImportBatch<T> batch, int expectedCount, string domain)
        where T : notnull
    {
        _test.Eq(batch.Diagnostics.Count, 0, $"{domain} production JSON 应通过 strict/import validation。");
        _test.Eq(batch.Entries.Count, expectedCount, $"{domain} 应完整导入 canonical entry。");
    }

    private sealed class FakeReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;

        internal FakeReader(string fileName, string json)
        {
            _sources = new[] { new ContentJsonSourceText(fileName, json) };
        }

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
