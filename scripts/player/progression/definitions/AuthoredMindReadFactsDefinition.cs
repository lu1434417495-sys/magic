using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

public sealed class AuthoredMindReadFactsDefinition
{
    public string Emotion { get; }
    public string Intent { get; }
    public IReadOnlyList<string> MemoryFragments { get; }
    public bool HasFacts => !string.IsNullOrWhiteSpace(Emotion) || !string.IsNullOrWhiteSpace(Intent) || MemoryFragments.Count > 0;
    public AuthoredMindReadFactsDefinition(string emotion, string intent, IEnumerable<string> memoryFragments)
    {
        Emotion = emotion ?? ""; Intent = intent ?? "";
        MemoryFragments = new ReadOnlyCollection<string>((memoryFragments ?? Array.Empty<string>()).ToArray());
    }
    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    { ["emotion"] = Emotion, ["intent"] = Intent, ["memory_fragments"] = MemoryFragments.ToArray() };
    internal string FormatForReader() => string.Join("；", new[] { Emotion, Intent }
        .Concat(MemoryFragments).Where(text => !string.IsNullOrWhiteSpace(text)));
}
