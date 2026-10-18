using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Player log projection; canonical records remain available to diagnostics.</summary>
internal static class BattleObservedLogProjection
{
    internal static IReadOnlyList<string> Build(BattleState state)
    {
        if (state == null) return Array.Empty<string>();
        // Existing log entries are formatted text. Suppress the complete entry if it
        // identifies an unobserved unit, so damage values or action text cannot leak
        // the same unit after merely replacing its name.
        var hiddenLabels = state.GetUnitsTyped()
            .Where(unit => !BattleObservationRules.IsKnownToPlayer(state, unit))
            .SelectMany(unit => new[] { unit.display_name, unit.unit_id.ToString() })
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Distinct(StringComparer.Ordinal).ToArray();
        var result = new List<string>();
        foreach (string entry in state.log_entries)
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            if (hiddenLabels.Any(label => entry.Contains(label, StringComparison.Ordinal))) continue;
            result.Add(entry);
        }
        return result.AsReadOnly();
    }
}
