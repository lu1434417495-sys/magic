using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class StartingBoonRules
{
    internal const int CandidatesPerTier = 3;
    internal static readonly StringName LegendaryTierId = "legendary";
    internal static readonly StringName ExtraordinaryTierId = "extraordinary";
    internal static readonly StringName FortunateTierId = "fortunate";
    internal static readonly StringName TurningPointTierId = "turning_point";
    internal static readonly StringName OrdinaryTierId = "ordinary";

    internal static IReadOnlyList<StringName> TierIds { get; } = Array.AsReadOnly(
        new[]
        {
            LegendaryTierId,
            ExtraordinaryTierId,
            FortunateTierId,
            TurningPointTierId,
            OrdinaryTierId,
        }
    );

    internal static StringName ResolveTierId(int birthLuck) => birthLuck switch
    {
        2 => LegendaryTierId,
        1 => ExtraordinaryTierId,
        0 => FortunateTierId,
        -1 => TurningPointTierId,
        >= -6 and <= -2 => OrdinaryTierId,
        _ => new StringName(""),
    };

    internal static IReadOnlyList<StartingBoonDefinition> GetCandidates(
        IReadOnlyDictionary<StringName, StartingBoonDefinition> definitions,
        StringName raceId,
        int birthLuck
    )
    {
        if (definitions == null || raceId == "")
            return Array.Empty<StartingBoonDefinition>();
        StringName tierId = ResolveTierId(birthLuck);
        if (tierId == "")
            return Array.Empty<StartingBoonDefinition>();
        return Array.AsReadOnly(
            definitions.Values
                .Where(definition => definition.RaceId == raceId && definition.TierId == tierId)
                .OrderBy(definition => definition.Id.ToString(), StringComparer.Ordinal)
                .ToArray()
        );
    }
}
