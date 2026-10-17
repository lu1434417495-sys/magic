#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

// Counts authored entries straight from the JSON source files of a content
// directory, independently of the domain importer. Content regressions compare
// importer / registry / snapshot totals against this count, so adding content
// never requires editing a hard-coded total while silently dropped entries
// still fail. Mirrors GodotContentJsonSourceReader: top-level *.json only.
internal static class ContentJsonSourceEntryCounter
{
    internal static int CountEntries(
        string resDirectory,
        Func<JsonElement, bool>? predicate = null
    )
    {
        string directory = ProjectSettings.GlobalizePath(resDirectory);
        if (!Directory.Exists(directory))
            throw new InvalidOperationException($"Content directory {resDirectory} does not exist.");
        int count = 0;
        foreach (
            string path in Directory
                .GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(value => value, StringComparer.Ordinal)
        )
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            if (
                !document.RootElement.TryGetProperty("entries", out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array
            )
            {
                throw new InvalidOperationException($"{path} has no entries array.");
            }
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (predicate == null || predicate(entry))
                    count++;
            }
        }
        return count;
    }

    internal static int CountNestedArrayItems(string resDirectory, string arrayProperty)
    {
        int count = 0;
        CountEntries(
            resDirectory,
            entry =>
            {
                if (
                    entry.TryGetProperty(arrayProperty, out JsonElement values)
                    && values.ValueKind == JsonValueKind.Array
                )
                {
                    count += values.GetArrayLength();
                }
                return false;
            }
        );
        return count;
    }

    internal static bool HasNonEmptyString(JsonElement entry, string property) =>
        entry.TryGetProperty(property, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrEmpty(value.GetString());
}
