using System;
using System.Collections.Generic;
using Godot;

public static class ProfessionRankFeatureRules
{
    public static IReadOnlyList<ActiveProfessionFeature> Resolve(UnitProgress progress,
        IReadOnlyDictionary<StringName, ProfessionDefinition> definitions)
    {
        var result = new List<ActiveProfessionFeature>();
        if (progress == null || definitions == null) return result.AsReadOnly();
        foreach (StringName id in progress.GetSortedProfessionIdsTyped())
        {
            UnitProfessionProgress profession = progress.GetProfessionProgress(id);
            if (profession == null || !profession.is_active || profession.is_hidden || profession.rank <= 0
                || !definitions.TryGetValue(id, out ProfessionDefinition definition)) continue;
            foreach (var feature in definition.RankFeatures)
            {
                int rank = Math.Min(profession.rank, definition.MaxRank);
                ProfessionFeatureEffect effect = feature.Resolve(rank);
                if (effect != null)
                    result.Add(new ActiveProfessionFeature(id, feature.FeatureId, feature.DisplayName,
                        feature.Description, rank, effect));
            }
        }
        return result.AsReadOnly();
    }
}
