#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Godot;

public partial class run_skill_definition_projector_parity_regression
    : LifecycleTestSceneTree
{
    // Production content is checked for loss-free import/projection only; its
    // totals are derived from the source files instead of being pinned. Projector
    // behaviour is pinned field-by-field on a frozen fixture subset instead of a
    // whole-catalog hash, so adding or editing production skills never needs a
    // golden update. Set MAGIC_WRITE_SKILL_PROJECTION_GOLDEN=1 to rewrite the
    // fixture golden after an intentional projector change; that run always fails.
    private const string ProductionSkillDirectory = "res://data/configs/json/skills";
    private const string FixtureSourceDirectory =
        "res://tests/runtime/validation/fixtures/skill_projection_golden/source";
    private const string FixtureGoldenPath =
        "res://tests/runtime/validation/fixtures/skill_projection_golden/expected_definitions.json";
    private const string WriteGoldenEnvironmentVariable = "MAGIC_WRITE_SKILL_PROJECTION_GOLDEN";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var validator = new SkillImportModelValidator();
            var observedPayloadKinds = new HashSet<CombatEffectPayloadKind>();
            ContentImportBatch<SkillImportModel> batch =
                SkillContentJsonAuthoringDomain.CreateImportDescriptor(
                    ProductionSkillDirectory,
                    new GodotContentJsonSourceReader()
                ).Import();
            _test.False(batch.HasErrors, $"skill JSON catalog should import: {FormatDiagnostics(batch.Diagnostics)}");
            foreach (ContentImportEntry<SkillImportModel> entry in batch.Entries)
            {
                SkillImportModel import = entry.Import;
                string skillId = import.SkillId.Value;
                IReadOnlyList<string> jsonValidation = validator.ValidateMessages(import);
                _test.Eq(
                    jsonValidation.Count,
                    0,
                    $"{skillId} JSON import should satisfy the migrated validator: {string.Join(" | ", jsonValidation)}"
                );

                SkillDefinition jsonDefinition = SkillDefinitionProjector.Project(import);
                AssertTypedPayloadGraph(skillId, jsonDefinition, observedPayloadKinds);
            }
            foreach (CombatEffectPayloadKind payloadKind in Enum.GetValues<CombatEffectPayloadKind>())
            {
                _test.True(
                    observedPayloadKinds.Contains(payloadKind),
                    $"production skill catalog should exercise typed payload kind {payloadKind}"
                );
            }
            _test.Eq(
                batch.Entries.Count,
                ContentJsonSourceEntryCounter.CountEntries(ProductionSkillDirectory),
                "skill JSON import must keep every authored source entry"
            );
            TestProductionProjectionPaths(batch.Entries.Count);
            TestFixtureProjectionGolden();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Skill definition projector parity regression"));
    }

    private void AssertTypedPayloadGraph(
        string skillId,
        SkillDefinition definition,
        ISet<CombatEffectPayloadKind> observedPayloadKinds
    )
    {
        CombatSkillDefinition? profile = definition?.CombatProfile;
        if (profile == null)
            return;
        AssertTypedPayloads(skillId, "effects", profile.EffectDefinitions, observedPayloadKinds);
        AssertTypedPayloads(
            skillId,
            "passive_effects",
            profile.PassiveEffectDefinitions,
            observedPayloadKinds
        );
        foreach (CombatCastVariantDefinition variant in profile.CastVariants)
        {
            AssertTypedPayloads(
                skillId,
                $"cast_variant[{variant.VariantId}]",
                variant.EffectDefinitions,
                observedPayloadKinds
            );
        }
    }

    private void AssertTypedPayloads(
        string skillId,
        string owner,
        IReadOnlyList<CombatEffectDefinition> effects,
        ISet<CombatEffectPayloadKind> observedPayloadKinds
    )
    {
        for (int index = 0; index < effects.Count; index += 1)
        {
            CombatEffectDefinition effect = effects[index];
            _test.True(
                PayloadMatchesEffectKind(effect),
                $"{skillId} {owner}[{index}] {effect.EffectType} should own its closed typed payload"
            );
            observedPayloadKinds.Add(effect.Payload.Kind);
            foreach (CombatWeightedStatusOutcomeDefinition outcome in effect.SaveFailureStatusOutcomes)
            {
                AssertTypedPayloads(
                    skillId,
                    $"{owner}[{index}].save_failure_status_outcomes[{outcome.OutcomeId}]",
                    new[] { outcome.StatusEffect },
                    observedPayloadKinds
                );
            }
        }
    }

    private static bool PayloadMatchesEffectKind(CombatEffectDefinition effect) =>
        effect.EffectKind switch
        {
            BattleEffectKind.Status or BattleEffectKind.ApplyStatus =>
                effect.Payload is StatusEffectPayloadDefinition,
            BattleEffectKind.Heal => effect.Payload is HealEffectPayloadDefinition,
            BattleEffectKind.AdvanceStatusTicks =>
                effect.Payload is AdvanceStatusTicksEffectPayloadDefinition,
            BattleEffectKind.EquipmentDurabilityDamage =>
                effect.Payload is EquipmentDurabilityDamageEffectPayloadDefinition,
            BattleEffectKind.RepeatAttackUntilFail =>
                effect.Payload is RepeatAttackUntilFailEffectPayloadDefinition,
            BattleEffectKind.LayeredBarrier =>
                effect.Payload is LayeredBarrierEffectPayloadDefinition,
            BattleEffectKind.GradedSaveExecute =>
                effect.Payload is GradedSaveExecuteEffectPayloadDefinition,
            BattleEffectKind.DispelMagic =>
                effect.Payload is DispelMagicEffectPayloadDefinition,
            BattleEffectKind.OnKillGainResources =>
                effect.Payload is OnKillGainResourcesEffectPayloadDefinition,
            _ => effect.Payload is EmptyCombatEffectPayloadDefinition,
        };

    private void TestProductionProjectionPaths(int importedSkillCount)
    {
        using var registry = new SkillContentRegistry();
        IReadOnlyDictionary<StringName, SkillDefinition> snapshotDefinitions =
            registry.GetSkillDefinitionsTyped();
        _test.Eq(
            snapshotDefinitions.Count,
            importedSkillCount,
            "skill snapshot publication must expose every imported skill"
        );
        using var validationRegistry = new ProgressionContentRegistry(loadDefaultContent: false);
        validationRegistry.ReplaceDefinitionsForValidation(
            new ProgressionDefinitionSources { SkillDefinitions = snapshotDefinitions }
        );
        IReadOnlyDictionary<StringName, SkillDefinition> reprojectionDefinitions =
            validationRegistry.GetSkillDefinitionsTyped();
        _test.Eq(
            snapshotDefinitions.Count,
            reprojectionDefinitions.Count,
            "snapshot publication and validation replacement re-projection must expose the same skill count"
        );
        foreach ((StringName skillId, SkillDefinition snapshotDefinition) in snapshotDefinitions)
        {
            _test.True(
                reprojectionDefinitions.TryGetValue(
                    skillId,
                    out SkillDefinition? reprojectionDefinition
                ),
                $"re-projection path should contain {skillId}"
            );
            if (reprojectionDefinition == null)
                continue;
            string? difference = FindFirstDifference(
                ToCanonicalValue(snapshotDefinition),
                ToCanonicalValue(reprojectionDefinition),
                ""
            );
            _test.True(
                difference == null,
                $"snapshot and validation replacement re-projection must agree for {skillId}"
                    + (difference == null ? "" : $": {difference}")
            );
        }
    }

    private void TestFixtureProjectionGolden()
    {
        ContentImportBatch<SkillImportModel> fixtureBatch =
            SkillContentJsonAuthoringDomain.CreateImportDescriptor(
                FixtureSourceDirectory,
                new GodotContentJsonSourceReader()
            ).Import();
        _test.False(
            fixtureBatch.HasErrors,
            $"frozen projector fixture should import: {FormatDiagnostics(fixtureBatch.Diagnostics)}"
        );
        var actual = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        var fixturePayloadKinds = new HashSet<CombatEffectPayloadKind>();
        foreach (ContentImportEntry<SkillImportModel> entry in fixtureBatch.Entries)
        {
            SkillDefinition definition = SkillDefinitionProjector.Project(entry.Import);
            AssertTypedPayloadGraph(entry.Import.SkillId.Value, definition, fixturePayloadKinds);
            actual[entry.Import.SkillId.Value] = PruneDefaults(ToCanonicalValue(definition));
        }
        string actualJson = JsonSerializer.Serialize(
            actual,
            new JsonSerializerOptions { WriteIndented = true }
        ).Replace("\r\n", "\n") + "\n";

        if (System.Environment.GetEnvironmentVariable(WriteGoldenEnvironmentVariable) == "1")
        {
            System.IO.File.WriteAllText(
                ProjectSettings.GlobalizePath(FixtureGoldenPath),
                HalveIndentation(actualJson),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            );
            _test.Fail(
                $"{WriteGoldenEnvironmentVariable}=1 rewrote {FixtureGoldenPath}; review the diff and rerun without it."
            );
            return;
        }

        object? expectedValue = ParseCanonicalJson(ReadUtf8(FixtureGoldenPath));
        object? actualValue = ParseCanonicalJson(actualJson);
        if (
            expectedValue is not IReadOnlyDictionary<string, object?> expectedSkills
            || actualValue is not IReadOnlyDictionary<string, object?> actualSkills
        )
        {
            _test.Fail("projector fixture golden must be a JSON object keyed by skill id");
            return;
        }
        _test.Eq(
            string.Join(",", actualSkills.Keys),
            string.Join(",", expectedSkills.Keys),
            "projector fixture golden must cover exactly the frozen fixture skills"
        );
        foreach ((string skillId, object? expectedDefinition) in expectedSkills)
        {
            if (!actualSkills.TryGetValue(skillId, out object? actualDefinition))
                continue;
            string? difference = FindFirstDifference(expectedDefinition, actualDefinition, "");
            _test.True(
                difference == null,
                $"projector output for fixture skill {skillId} changed"
                    + (difference == null ? "" : $": {difference}")
            );
        }
    }

    // Drops default-valued members so the golden only lists authored state; a
    // member that moves to or from its default still shows up as missing/unexpected.
    private static object? PruneDefaults(object? value)
    {
        if (value is IReadOnlyDictionary<string, object?> map)
        {
            var result = new SortedDictionary<string, object?>(StringComparer.Ordinal);
            foreach ((string key, object? member) in map)
            {
                object? pruned = PruneDefaults(member);
                if (!IsDefaultValue(pruned))
                    result[key] = pruned;
            }
            return result;
        }
        if (value is IReadOnlyList<object?> list)
            return list.Select(PruneDefaults).ToList();
        return value;
    }

    private static bool IsDefaultValue(object? value) => value switch
    {
        null => true,
        string text => text.Length == 0 || text == "None" || text == "Unknown",
        bool flag => !flag,
        int number => number == 0,
        long number => number == 0,
        float number => number == 0f,
        double number => number == 0d,
        decimal number => number == 0m,
        IReadOnlyDictionary<string, object?> map => map.Count == 0,
        IReadOnlyList<object?> list => list.Count == 0,
        _ => false,
    };

    private static string HalveIndentation(string json) => string.Join(
        "\n",
        json.Split('\n').Select(line =>
        {
            int indent = line.Length - line.TrimStart(' ').Length;
            return new string(' ', indent / 2) + line.TrimStart(' ');
        })
    );

    private static object? ParseCanonicalJson(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return FromJsonElement(document.RootElement);
    }

    private static object? FromJsonElement(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => new SortedDictionary<string, object?>(
            element.EnumerateObject().ToDictionary(
                property => property.Name,
                property => FromJsonElement(property.Value),
                StringComparer.Ordinal
            ),
            StringComparer.Ordinal
        ),
        JsonValueKind.Array => element.EnumerateArray().Select(FromJsonElement).ToList(),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    private static string ReadUtf8(string path)
    {
        using FileAccess file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file == null)
            throw new InvalidOperationException($"Could not open projector fixture golden {path}.");
        return file.GetAsText(skipCr: false);
    }

    private static string? FindFirstDifference(
        object? expected,
        object? actual,
        string pointer
    )
    {
        if (expected == null || actual == null)
        {
            return Equals(expected, actual)
                ? null
                : $"{Pointer(pointer)} expected={Serialize(expected)} actual={Serialize(actual)}";
        }
        if (
            expected is IReadOnlyDictionary<string, object?> expectedMap
            && actual is IReadOnlyDictionary<string, object?> actualMap
        )
        {
            foreach (string key in expectedMap.Keys.Union(actualMap.Keys).OrderBy(
                value => value,
                StringComparer.Ordinal
            ))
            {
                if (!expectedMap.TryGetValue(key, out object? expectedValue))
                    return $"{Pointer(pointer)}/{EscapePointerToken(key)} is unexpected";
                if (!actualMap.TryGetValue(key, out object? actualValue))
                    return $"{Pointer(pointer)}/{EscapePointerToken(key)} is missing";
                string? difference = FindFirstDifference(
                    expectedValue,
                    actualValue,
                    $"{pointer}/{EscapePointerToken(key)}"
                );
                if (difference != null)
                    return difference;
            }
            return null;
        }
        if (expected is IReadOnlyList<object?> expectedList && actual is IReadOnlyList<object?> actualList)
        {
            if (expectedList.Count != actualList.Count)
                return $"{Pointer(pointer)} expected_count={expectedList.Count} actual_count={actualList.Count}";
            for (int index = 0; index < expectedList.Count; index++)
            {
                string? difference = FindFirstDifference(
                    expectedList[index],
                    actualList[index],
                    $"{pointer}/{index}"
                );
                if (difference != null)
                    return difference;
            }
            return null;
        }
        return Equals(expected, actual)
            ? null
            : $"{Pointer(pointer)} expected={Serialize(expected)} actual={Serialize(actual)}";
    }

    private static string Pointer(string value) => value.Length == 0 ? "/" : value;

    private static string EscapePointerToken(string value) => value.Replace("~", "~0").Replace("/", "~1");

    private static string Serialize(object? value) => JsonSerializer.Serialize(value);

    private static object? ToCanonicalValue(object? value)
    {
        if (value == null)
            return null;
        if (value is StringName stringName)
            return stringName.ToString();
        Type type = value.GetType();
        if (
            value is string
            || value is bool
            || value is byte
            || value is short
            || value is int
            || value is long
            || value is float
            || value is double
            || value is decimal
        )
            return value;
        if (type.IsEnum)
            return value.ToString();

        Type? dictionaryInterface = type.GetInterfaces()
            .FirstOrDefault(candidate =>
                candidate.IsGenericType
                && candidate.GetGenericTypeDefinition()
                    == typeof(IReadOnlyDictionary<,>)
            );
        if (dictionaryInterface != null)
        {
            var result = new SortedDictionary<string, object?>(StringComparer.Ordinal);
            foreach (object entry in (IEnumerable)value)
            {
                PropertyInfo keyProperty = entry.GetType().GetProperty("Key")!;
                PropertyInfo valueProperty = entry.GetType().GetProperty("Value")!;
                object? key = keyProperty.GetValue(entry);
                result[CanonicalKey(key)] = ToCanonicalValue(
                    valueProperty.GetValue(entry)
                );
            }
            return result;
        }

        if (value is IEnumerable enumerable)
        {
            var result = new List<object?>();
            foreach (object? item in enumerable)
                result.Add(ToCanonicalValue(item));
            return result;
        }

        var objectResult = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (
            PropertyInfo property in type.GetProperties(
                BindingFlags.Instance | BindingFlags.Public
            ).OrderBy(property => property.Name, StringComparer.Ordinal)
        )
        {
            if (property.GetIndexParameters().Length == 0 && property.CanRead)
                objectResult[property.Name] = ToCanonicalValue(property.GetValue(value));
        }
        return objectResult;
    }

    private static string CanonicalKey(object? key) => key switch
    {
        null => "",
        StringName stringName => stringName.ToString(),
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => key.ToString() ?? "",
    };

    private static string FormatDiagnostics(
        IReadOnlyList<ContentJsonDiagnostic> diagnostics
    ) => string.Join(
        " | ",
        diagnostics.Select(value => $"{value.RuleId}@{value.JsonPointer}:{value.Message}")
    );
}
