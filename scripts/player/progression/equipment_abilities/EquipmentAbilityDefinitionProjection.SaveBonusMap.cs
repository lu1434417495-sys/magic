using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static IReadOnlyDictionary<string, int> ProjectSaveBonusByTag(IReadOnlyDictionary<string, int> value) =>
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(value ?? throw new ArgumentNullException(nameof(value)), StringComparer.Ordinal));
}
