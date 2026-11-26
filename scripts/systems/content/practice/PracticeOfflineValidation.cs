#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;

internal static class PracticeOfflineValidation
{
    internal static IContentJsonOfflineValidationDomain CreateOfflineDomain() => new Domain();

    private sealed class Domain : IContentJsonOfflineValidationDomain
    {
        public string DomainId => "practice";

        public ContentJsonOfflineValidationReport Validate(
            string sourceDirectory,
            IContentJsonSourceReader sourceReader
        )
        {
            var diagnostics = new List<ContentJsonDiagnostic>();
            int monsterCount = 0;
            int methodCount = 0;
            int identityCount = 0;
            int affixCount = 0;
            foreach (ContentJsonSourceText source in sourceReader.ReadUtf8Documents(sourceDirectory))
            {
                try
                {
                    using JsonDocument document = JsonDocument.Parse(source.Utf8Json);
                    JsonElement root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object || PracticeJsonRules.HasDuplicateKeys(root))
                    {
                        Add(diagnostics, source.FilePath, "", "practice.offline.schema",
                            "A practice document must be an object with unique property names.");
                        continue;
                    }
                    if (source.FilePath.EndsWith("content.json", StringComparison.Ordinal))
                    {
                        ValidateMembers(root, new[] { "methods", "identities", "harmony" }, source.FilePath, "", diagnostics);
                        var catalog = root.Deserialize<PracticeCatalogDocumentDto>();
                        if (catalog?.Harmony?.Tiers == null || catalog.Harmony.AspectMatrix == null)
                            Add(diagnostics, source.FilePath, "/harmony", "practice.offline.schema",
                                "The practice catalog must declare harmony tiers and the aspect matrix.");
                        methodCount = ValidateNamedEntries(root, "methods", "skill_id", source.FilePath, diagnostics);
                        identityCount = ValidateNamedEntries(root, "identities", "subrace_id", source.FilePath, diagnostics);
                        continue;
                    }
                    if (source.FilePath.EndsWith("affixes.json", StringComparison.Ordinal))
                    {
                        ValidateMembers(root, new[] { "affixes" }, source.FilePath, "", diagnostics);
                        _ = root.Deserialize<PracticeCatalogDocumentDto>();
                        affixCount = ValidateNamedEntries(root, "affixes", "id", source.FilePath, diagnostics);
                        continue;
                    }
                    if (!source.FilePath.EndsWith("monster_identities.json", StringComparison.Ordinal))
                        continue;
                    ValidateMembers(root, new[] { "monster_identities" }, source.FilePath, "", diagnostics);
                    if (root.ValueKind != JsonValueKind.Object
                        || !root.TryGetProperty("monster_identities", out JsonElement identities)
                        || identities.ValueKind != JsonValueKind.Array)
                    {
                        Add(diagnostics, source.FilePath, "", "practice.monster_identity.schema", "monster_identities must be an array.");
                        continue;
                    }
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    int index = 0;
                    foreach (JsonElement identity in identities.EnumerateArray())
                    {
                        string pointer = $"/monster_identities/{index++}";
                        if (identity.ValueKind != JsonValueKind.Object)
                        {
                            Add(diagnostics, source.FilePath, pointer, "practice.monster_identity.schema", "Monster identity must be an object.");
                            continue;
                        }
                        ValidateMembers(identity,
                            new[] { "archetype_id", "mp_percent", "aura_percent", "stages" },
                            source.FilePath, pointer, diagnostics);
                        string archetypeId = GetString(identity, "archetype_id");
                        if (string.IsNullOrWhiteSpace(archetypeId) || !seen.Add(archetypeId))
                            Add(diagnostics, source.FilePath, pointer + "/archetype_id", "practice.monster_identity.id", "archetype_id must be nonblank and unique.");
                        ValidatePositive(identity, "mp_percent", source.FilePath, pointer, diagnostics);
                        ValidatePositive(identity, "aura_percent", source.FilePath, pointer, diagnostics);
                        if (!identity.TryGetProperty("stages", out JsonElement stages) || stages.ValueKind != JsonValueKind.Array || stages.GetArrayLength() == 0)
                        {
                            Add(diagnostics, source.FilePath, pointer + "/stages", "practice.monster_identity.stages", "stages must be a non-empty array.");
                            continue;
                        }
                        var stageIds = new HashSet<string>(StringComparer.Ordinal);
                        int stageIndex = 0;
                        foreach (JsonElement stage in stages.EnumerateArray())
                        {
                            string stagePointer = $"{pointer}/stages/{stageIndex++}";
                            string stageId = stage.ValueKind == JsonValueKind.Object ? GetString(stage, "stage_id") : "";
                            if (string.IsNullOrWhiteSpace(stageId) || !stageIds.Add(stageId))
                                Add(diagnostics, source.FilePath, stagePointer + "/stage_id", "practice.monster_identity.stage", "stage_id must be nonblank and unique per archetype.");
                            if (stage.ValueKind == JsonValueKind.Object)
                            {
                                ValidateMembers(stage,
                                    new[] { "stage_id", "mp_percent", "aura_percent" },
                                    source.FilePath, stagePointer, diagnostics);
                                ValidatePositive(stage, "mp_percent", source.FilePath, stagePointer, diagnostics);
                                ValidatePositive(stage, "aura_percent", source.FilePath, stagePointer, diagnostics);
                            }
                            else
                                Add(diagnostics, source.FilePath, stagePointer, "practice.monster_identity.schema", "stage must be an object.");
                        }
                        monsterCount += 1;
                    }
                }
                catch (JsonException exception)
                {
                    Add(diagnostics, source.FilePath, "", "practice.offline.schema", exception.Message);
                }
            }
            RequireCount(methodCount, 16, "methods", sourceDirectory, diagnostics);
            RequireCount(identityCount, 45, "identities", sourceDirectory, diagnostics);
            RequireCount(affixCount, 48, "affixes", sourceDirectory, diagnostics);
            RequireCount(monsterCount, 4, "monster_identities", sourceDirectory, diagnostics);
            return new ContentJsonOfflineValidationReport(
                DomainId, methodCount + identityCount + affixCount + monsterCount, diagnostics);
        }

        private static int ValidateNamedEntries(
            JsonElement root,
            string arrayName,
            string idName,
            string source,
            ICollection<ContentJsonDiagnostic> diagnostics
        )
        {
            if (!root.TryGetProperty(arrayName, out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array)
            {
                Add(diagnostics, source, "/" + arrayName, "practice.offline.schema", arrayName + " must be an array.");
                return 0;
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                string pointer = $"/{arrayName}/{index++}";
                string id = entry.ValueKind == JsonValueKind.Object ? GetString(entry, idName) : "";
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                    Add(diagnostics, source, pointer + "/" + idName, "practice.offline.id", idName + " must be nonblank and unique.");
            }
            return index;
        }

        private static void RequireCount(
            int actual,
            int expected,
            string label,
            string source,
            ICollection<ContentJsonDiagnostic> diagnostics
        )
        {
            if (actual != expected)
            {
                Add(diagnostics, source, "", "practice.offline.count",
                    label + " must contain exactly " + expected + " entries.");
            }
        }

        private static string GetString(JsonElement element, string name) =>
            element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? "" : "";

        private static void ValidateMembers(
            JsonElement element,
            string[] allowed,
            string source,
            string pointer,
            ICollection<ContentJsonDiagnostic> diagnostics
        )
        {
            if (element.ValueKind != JsonValueKind.Object)
                return;
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (Array.IndexOf(allowed, property.Name) < 0)
                {
                    Add(diagnostics, source, pointer + "/" + property.Name,
                        "practice.monster_identity.unknown_member", "Unknown member.");
                }
            }
        }

        private static void ValidatePositive(JsonElement element, string name, string source, string pointer, ICollection<ContentJsonDiagnostic> diagnostics)
        {
            if (!element.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number) || number <= 0)
                Add(diagnostics, source, pointer + "/" + name, "practice.monster_identity.range", name + " must be a positive integer.");
        }

        private static void Add(ICollection<ContentJsonDiagnostic> target, string source, string pointer, string rule, string message) =>
            target.Add(new ContentJsonDiagnostic(rule, message, source, pointer));
    }
}
