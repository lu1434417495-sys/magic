#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_skill_ground_presentation_pipeline_scenario_regression
    : LifecycleTestSceneTree
{
    private const string ProductionSkillDirectory = "res://data/configs/json/skills";
    private const string ArrowRainId = "archer_arrow_rain";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentJsonSourceText source = ReadArrowRainProductionDocument();
            TestValidGroundPresentationPublishesProjectedDefinition(source);
            TestSchemaValidCrossFieldViolationsStopPublication(source);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected ground presentation content pipeline exception: {exception}");
        }

        RequestTestExit(_test.Finish("Skill ground presentation pipeline scenario regression"));
    }

    private void TestValidGroundPresentationPublishesProjectedDefinition(ContentJsonSourceText source)
    {
        ContentImportBatch<SkillImportModel> batch = Import(source);
        _test.False(batch.HasErrors, $"production arrow-rain document must pass strict DTO import: {Format(batch.Diagnostics)}");

        ContentImportEntry<SkillImportModel>? entry = batch.Entries.SingleOrDefault(
            value => value.Import.SkillId.Value == ArrowRainId
        );
        _test.True(entry != null, "production source must provide the arrow-rain skill entry");
        if (entry == null)
            return;

        IReadOnlyList<string> domainErrors = new SkillImportModelValidator().ValidateMessages(entry.Import);
        _test.Eq(domainErrors.Count, 0, $"arrow-rain import must satisfy definition validation: {string.Join(" | ", domainErrors)}");

        SkillDefinition projected = SkillDefinitionProjector.Project(entry.Import);
        CombatSkillDefinition? profile = projected.CombatProfile;
        _test.True(profile != null, "projected active skill must retain its combat profile");
        if (profile == null)
            return;

        _test.Eq(profile.GroundPresentationStyle, BattleGroundPresentationStyle.ArrowRain, "projection must retain the ground presentation family");
        _test.Eq(profile.GetEffectiveAreaPattern(0), "radius", "projection must retain the radius settlement footprint");
        _test.True(profile.CastVariants.Count >= 4, "projection must retain the authored corner variants");
        _test.True(
            profile.EffectDefinitions.Any(effect => effect.EffectKind == BattleEffectKind.Damage && effect.ResolveAsWeaponAttack),
            "projection must retain the authoritative weapon damage effect"
        );
        _test.True(
            profile.EffectDefinitions.Any(effect => effect.EffectKind == BattleEffectKind.TerrainEffect),
            "projection must retain optional terrain effects beside the weapon damage"
        );

        using var progression = new ProgressionContentRegistry(loadDefaultContent: false);
        progression.ReplaceDefinitionsForValidation(new ProgressionDefinitionSources
        {
            SkillDefinitions = new Dictionary<StringName, SkillDefinition>
            {
                [projected.SkillId] = projected,
            },
        });
        IReadOnlyList<string> publicationErrors = progression.ValidateTyped();
        _test.Eq(publicationErrors.Count, 0, $"valid projected ground skill must be accepted by downstream definition publication: {string.Join(" | ", publicationErrors)}");
        IReadOnlyDictionary<StringName, SkillDefinition> published = progression.GetSkillDefinitionsTyped();
        _test.True(published.TryGetValue(ArrowRainId, out SkillDefinition? publishedDefinition), "downstream publication must expose arrow rain by its authored id");
        _test.True(
            publishedDefinition?.CombatProfile?.GroundPresentationStyle == BattleGroundPresentationStyle.ArrowRain,
            "downstream publication must preserve the projected ground-presentation contract"
        );
    }

    private void TestSchemaValidCrossFieldViolationsStopPublication(ContentJsonSourceText source)
    {
        const string arrowRainArea = "\"range_value\": 0,\n        \"area_pattern\": \"radius\",\n        \"cooldown_tu\": 90";
        const string invalidArrowRainArea = "\"range_value\": 0,\n        \"area_pattern\": \"single\",\n        \"cooldown_tu\": 90";
        const string arrowRainWeaponDamage = "\"effect_type\": \"damage\",\n            \"payload\": {},\n            \"add_weapon_dice\": true,\n            \"use_weapon_physical_damage_tag\": true,\n            \"resolve_as_weapon_attack\": true";
        const string limitedArrowRainWeaponDamage = "\"effect_type\": \"damage\",\n            \"payload\": {},\n            \"add_weapon_dice\": true,\n            \"use_weapon_physical_damage_tag\": true,\n            \"resolve_as_weapon_attack\": true,\n            \"max_affected_targets\": 2";
        string invalidJson = ReplaceOnce(source.Utf8Json, arrowRainArea, invalidArrowRainArea);
        invalidJson = ReplaceOnce(invalidJson, arrowRainWeaponDamage, limitedArrowRainWeaponDamage);
        ContentJsonSourceText invalidSource = new(source.FilePath, invalidJson);

        ContentImportBatch<SkillImportModel> batch = Import(invalidSource);
        _test.True(
            batch.HasErrors,
            "schema-valid cross-field violations must fail closed at the production import boundary"
        );
        _test.True(
            batch.Diagnostics.Any(diagnostic =>
                diagnostic.RuleId == SkillImportModelValidator.DomainRuleId
                && diagnostic.JsonPointer == "/entries/2"
                && diagnostic.Message.Contains("arrow rain requires a radius", StringComparison.Ordinal)
            ),
            "ground presentation rejection must preserve its domain-rule diagnostic and entry pointer"
        );
        _test.True(
            batch.Diagnostics.Any(diagnostic =>
                diagnostic.RuleId == SkillImportModelValidator.DomainRuleId
                && diagnostic.JsonPointer == "/entries/2"
                && diagnostic.Message.Contains("max_affected_targets requires target_order", StringComparison.Ordinal)
            ),
            "effect validation rejection must preserve its domain-rule diagnostic and entry pointer"
        );
        _test.False(
            batch.Entries.Any(entry => entry.Import.SkillId.Value == ArrowRainId),
            "a rejected entry must be excluded from the finalized import batch and cannot be published"
        );
    }

    private static ContentImportBatch<SkillImportModel> Import(ContentJsonSourceText source) =>
        SkillContentJsonAuthoringDomain.CreateImportDescriptor(
            "res://tests/runtime/validation/ground_presentation_scenario",
            new SingleDocumentReader(source)
        ).Import();

    private static ContentJsonSourceText ReadArrowRainProductionDocument()
    {
        ContentJsonSourceText? source = new GodotContentJsonSourceReader()
            .ReadUtf8Documents(ProductionSkillDirectory)
            .SingleOrDefault(document => document.FilePath.EndsWith("/archer_01.json", StringComparison.Ordinal));
        return source ?? throw new InvalidOperationException("Could not load production archer_01.json.");
    }

    private static string ReplaceOnce(string source, string oldValue, string newValue)
    {
        int index = source.IndexOf(oldValue, StringComparison.Ordinal);
        if (index < 0)
            throw new InvalidOperationException($"Fixture token not found: {oldValue}");
        if (source.IndexOf(oldValue, index + oldValue.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException($"Fixture token was not unique: {oldValue}");
        return source[..index] + newValue + source[(index + oldValue.Length)..];
    }

    private static string Format(IReadOnlyList<ContentJsonDiagnostic> diagnostics) => string.Join(
        " | ",
        diagnostics.Select(value => $"{value.RuleId}@{value.JsonPointer}:{value.Message}")
    );

    private sealed class SingleDocumentReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;

        internal SingleDocumentReader(ContentJsonSourceText source)
        {
            _sources = new[] { source };
        }

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
