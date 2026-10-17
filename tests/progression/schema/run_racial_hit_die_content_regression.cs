using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_racial_hit_die_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        TestProductionRaceHitDice();
        TestMissingHitDieSidesIsRejected();
        TestNonPositiveHitDieSidesIsRejected();
        TestMissingHitDieCountIsRejected();
        TestNonPositiveHitDieCountIsRejected();
        RequestTestExit(_test.Finish("Racial hit die content regression"));
    }

    private void TestProductionRaceHitDice()
    {
        IReadOnlyDictionary<StringName, RaceDefinition> races =
            GameSessionTestFactory.GetProcessSnapshot().Races;
        var expected = new Dictionary<StringName, int>
        {
            ["dragonborn"] = 12,
            ["drow"] = 6,
            ["dwarf"] = 10,
            ["elf"] = 6,
            ["githyanki"] = 8,
            ["half_elf"] = 8,
            ["half_giant"] = 4,
            ["half_orc"] = 10,
            ["halfling"] = 6,
            ["human"] = 8,
            ["orc"] = 10,
            ["tiefling"] = 8,
        };

        _test.Eq(races.Count, expected.Count, "正式种族表应完整发布所有生命骰配置。");
        foreach ((StringName raceId, int hitDieSides) in expected)
        {
            _test.True(races.TryGetValue(raceId, out RaceDefinition race), $"正式种族表应包含 {raceId}。");
            if (race != null)
            {
                _test.Eq(race.HitDieSides, hitDieSides, $"{raceId} 应发布约定的种族生命骰。");
                _test.Eq(race.HitDieCount, raceId == (StringName)"half_giant" ? 2 : 1,
                    $"{raceId} 应发布约定的种族生命骰数量。");
            }
        }
    }

    private void TestMissingHitDieSidesIsRejected()
    {
        ContentImportBatch<RaceImportModel> batch = ImportRace("""
        {"schema":1,"domain":"races","family":"test","templates":{},"entries":[{
          "race_id":"missing_hit_die","display_name":"Missing","description":"Missing hit die.",
          "age_profile_id":"human_age_profile","default_subrace_id":"common_human",
          "subrace_ids":["common_human"],"body_size_category":"medium","base_speed":6,"hit_die_count":1,
          "attribute_modifiers":[],"trait_ids":[],"racial_granted_skills":[],"proficiency_tags":[],
          "vision_tags":[],"save_advantage_tags":[],"save_disadvantage_tags":[],"save_immunity_tags":[],
          "damage_resistances":{},"dialogue_tags":[],"racial_trait_summary":[]
        }]}
        """);

        _test.True(batch.HasErrors, "缺少 hit_die_sides 的 race JSON 应在 strict import 阶段拒绝。");
        _test.True(
            batch.Diagnostics.Any(value => value.RuleId == "identity.json.dto.invalid"),
            "缺少 required hit_die_sides 应给出稳定的 strict DTO 诊断。"
        );
    }

    private void TestNonPositiveHitDieSidesIsRejected()
    {
        ContentImportBatch<RaceImportModel> batch = ImportRace("""
        {"schema":1,"domain":"races","family":"test","templates":{},"entries":[{
          "race_id":"zero_hit_die","display_name":"Zero","description":"Zero hit die.",
          "age_profile_id":"human_age_profile","default_subrace_id":"common_human",
          "subrace_ids":["common_human"],"body_size_category":"medium","base_speed":6,"hit_die_sides":0,"hit_die_count":1,
          "attribute_modifiers":[],"trait_ids":[],"racial_granted_skills":[],"proficiency_tags":[],
          "vision_tags":[],"save_advantage_tags":[],"save_disadvantage_tags":[],"save_immunity_tags":[],
          "damage_resistances":{},"dialogue_tags":[],"racial_trait_summary":[]
        }]}
        """);

        _test.True(batch.HasErrors, "hit_die_sides 为 0 的 race JSON 应被拒绝。");
        _test.True(
            batch.Diagnostics.Any(value =>
                value.RuleId == "identity.json.value.invalid"
                && value.JsonPointer.EndsWith("/hit_die_sides", StringComparison.Ordinal)
            ),
            "非正 hit_die_sides 应定位字段并给出稳定 value 诊断。"
        );
    }

    private void TestMissingHitDieCountIsRejected()
    {
        ContentImportBatch<RaceImportModel> batch = ImportRace(ValidRaceJson.Replace(
            ",\"hit_die_count\":1", "", StringComparison.Ordinal
        ));
        _test.True(batch.HasErrors, "缺少 hit_die_count 的 race JSON 应被拒绝。");
        _test.True(
            batch.Diagnostics.Any(value => value.RuleId == "identity.json.dto.invalid"),
            "缺少 required hit_die_count 应给出 strict DTO 诊断。"
        );
    }

    private void TestNonPositiveHitDieCountIsRejected()
    {
        foreach (int count in new[] { 0, -1 })
        {
            ContentImportBatch<RaceImportModel> batch = ImportRace(ValidRaceJson.Replace(
                "\"hit_die_count\":1", $"\"hit_die_count\":{count}", StringComparison.Ordinal
            ));
            _test.True(batch.HasErrors, $"hit_die_count 为 {count} 的 race JSON 应被拒绝。");
            _test.True(
                batch.Diagnostics.Any(value =>
                    value.RuleId == "identity.json.value.invalid"
                    && value.JsonPointer.EndsWith("/hit_die_count", StringComparison.Ordinal)
                ),
                "非正 hit_die_count 应定位字段并给出稳定 value 诊断。"
            );
        }
    }

    private const string ValidRaceJson = """
        {"schema":1,"domain":"races","family":"test","templates":{},"entries":[{
          "race_id":"test","display_name":"Test","description":"Test.",
          "age_profile_id":"human_age_profile","default_subrace_id":"common_human",
          "subrace_ids":["common_human"],"body_size_category":"medium","base_speed":6,
          "hit_die_sides":8,"hit_die_count":1,
          "attribute_modifiers":[],"trait_ids":[],"racial_granted_skills":[],"proficiency_tags":[],
          "vision_tags":[],"save_advantage_tags":[],"save_disadvantage_tags":[],"save_immunity_tags":[],
          "damage_resistances":{},"dialogue_tags":[],"racial_trait_summary":[]
        }]}
        """;

    private static ContentImportBatch<RaceImportModel> ImportRace(string json) =>
        ProfessionIdentityJsonImport
            .CreateRaceDescriptor("res://fake/races", new FakeReader(json))
            .Import();

    private sealed class FakeReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;

        internal FakeReader(string json)
        {
            _sources = new[] { new ContentJsonSourceText("race.json", json) };
        }

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            _sources;
    }
}
