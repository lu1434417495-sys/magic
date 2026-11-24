using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

// A filtered, privately owned index shared by services for one content binding.
internal sealed class ProgressionContentCatalog
{
    internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }
    internal IReadOnlyDictionary<StringName, ProfessionDefinition> Professions { get; }
    private ProgressionContentCatalog(IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professions)
    {
        Skills = Freeze(skills);
        Professions = Freeze(professions);
    }
    internal static ProgressionContentCatalog Create(IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professions) => new(skills, professions);
    private static IReadOnlyDictionary<StringName, T> Freeze<T>(IReadOnlyDictionary<StringName, T> source) where T : class
    {
        var copy = new Dictionary<StringName, T>();
        if (source != null)
            foreach (var pair in source)
                if (pair.Key != "" && pair.Value != null) copy[pair.Key] = pair.Value;
        return new ReadOnlyDictionary<StringName, T>(copy);
    }
}
