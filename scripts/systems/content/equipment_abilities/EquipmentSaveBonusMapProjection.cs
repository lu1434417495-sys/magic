using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static IReadOnlyDictionary<string, int> FromSaveBonusByTag(Dictionary<string, int> value) =>
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(value ?? new Dictionary<string, int>(), StringComparer.Ordinal));
    internal static Dictionary<string, int> ToSaveBonusByTag(IReadOnlyDictionary<string, int> value) =>
        new(value ?? throw new ArgumentNullException(nameof(value)), StringComparer.Ordinal);
}
