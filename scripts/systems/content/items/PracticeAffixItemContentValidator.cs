#nullable enable

using System.Collections.Generic;
using Godot;

internal static class PracticeAffixItemContentValidator
{
    internal static IReadOnlyList<string> Validate(
        IReadOnlyDictionary<StringName, ItemDefinition>? itemDefinitions,
        PracticeCatalogDefinition? practiceCatalog
    )
    {
        var errors = new List<string>();
        if (itemDefinitions == null)
            return errors.AsReadOnly();

        foreach ((StringName itemId, ItemDefinition? item) in itemDefinitions)
        {
            if (item == null || item.GrantedPracticeAffixId == "")
                continue;

            if (
                practiceCatalog == null
                || !practiceCatalog.Affixes.TryGetValue(
                    item.GrantedPracticeAffixId,
                    out PracticeAffixDefinition? affix
                )
                || affix == null
            )
            {
                errors.Add(
                    $"Practice affix scroll {itemId} references missing affix {item.GrantedPracticeAffixId}."
                );
                continue;
            }

            if (!affix.IsWorldSecret)
            {
                errors.Add(
                    $"Practice affix scroll {itemId} can only grant a world_secret affix, got {item.GrantedPracticeAffixId}."
                );
            }
        }

        errors.Sort(System.StringComparer.Ordinal);
        return errors.AsReadOnly();
    }
}
