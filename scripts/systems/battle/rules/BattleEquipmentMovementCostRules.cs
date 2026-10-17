using System;
using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentMovementCostRules
{
    internal static HashSet<StringName> CollectIgnoredTerrainSurchargeIds(
        IBattleEquipmentMovementQuery query,
        BattleEquipmentTerrainMoveCostSurchargeContext context
    )
    {
        var result = new HashSet<StringName>();
        if (query == null || context?.BattleState == null || context.TargetUnit == null)
            return result;

        foreach (
            BattleEquipmentTerrainMoveCostSurchargeExemptionResult exemption
                in query.CollectTerrainMoveCostSurchargeExemptions(context)
                    ?? Array.Empty<BattleEquipmentTerrainMoveCostSurchargeExemptionResult>()
        )
        {
            foreach (StringName terrainId in exemption?.TerrainIds ?? Array.Empty<StringName>())
            {
                StringName normalized = BattleTerrainRules.NormalizeTerrainId(terrainId);
                if (BattleTerrainRules.IsMoveCostSurchargeExemptible(normalized))
                    result.Add(normalized);
            }
        }
        return result;
    }

    internal static int ResolveStatusAndAuraDelta(
        BattleUnitState unit,
        IReadOnlyList<BattleEquipmentMovementCostAuraResult> auraResults
    )
    {
        if (unit == null)
            return 0;

        var statusDeltas = new Dictionary<StringName, int>();
        int independentStatusDelta = 0;
        foreach (StringName statusId in unit.GetSortedStatusEffectIdsTyped())
        {
            int delta = Math.Max(
                BattleStatusSemanticTable.GetMoveCostDelta(unit.GetStatusEffect(statusId)),
                0
            );
            if (delta <= 0)
                continue;
            statusDeltas[statusId] = delta;
            independentStatusDelta = checked(independentStatusDelta + delta);
        }

        var groups = new List<MovementPenaltyGroup>();
        int independentAuraDelta = 0;
        foreach (
            BattleEquipmentMovementCostAuraResult aura
                in auraResults ?? Array.Empty<BattleEquipmentMovementCostAuraResult>()
        )
        {
            int auraDelta = Math.Max(aura?.MoveCostDelta ?? 0, 0);
            if (auraDelta <= 0)
                continue;

            List<StringName> statusIds = NormalizeStatusIds(aura.DoesNotStackWithStatusIds);
            if (statusIds.Count == 0)
            {
                independentAuraDelta = checked(independentAuraDelta + auraDelta);
                continue;
            }

            MovementPenaltyGroup group = null;
            for (int index = groups.Count - 1; index >= 0; index--)
            {
                MovementPenaltyGroup candidate = groups[index];
                if (!candidate.Overlaps(statusIds))
                    continue;
                if (group == null)
                {
                    group = candidate;
                    continue;
                }
                group.Merge(candidate);
                groups.RemoveAt(index);
            }
            if (group == null)
            {
                group = new MovementPenaltyGroup(statusIds);
                groups.Add(group);
            }
            else
                group.AddStatusIds(statusIds);
            group.AuraDelta = Math.Max(group.AuraDelta, auraDelta);
        }

        var groupedStatusIds = new HashSet<StringName>();
        int groupedDelta = 0;
        foreach (MovementPenaltyGroup group in groups)
        {
            int statusDelta = 0;
            foreach (StringName statusId in group.StatusIds)
            {
                if (!statusDeltas.TryGetValue(statusId, out int candidateDelta))
                    continue;
                groupedStatusIds.Add(statusId);
                statusDelta = Math.Max(statusDelta, candidateDelta);
            }
            groupedDelta = checked(groupedDelta + Math.Max(statusDelta, group.AuraDelta));
        }

        foreach (StringName groupedStatusId in groupedStatusIds)
            independentStatusDelta -= statusDeltas[groupedStatusId];

        return Math.Max(
            checked(independentStatusDelta + groupedDelta + independentAuraDelta),
            0
        );
    }

    private static List<StringName> NormalizeStatusIds(IEnumerable<StringName> values)
    {
        var result = new List<StringName>();
        var seen = new HashSet<StringName>();
        foreach (StringName value in values ?? Array.Empty<StringName>())
        {
            StringName normalized = ProgressionDataUtils.to_string_name(value);
            if (normalized != "" && seen.Add(normalized))
                result.Add(normalized);
        }
        result.Sort(static (left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));
        return result;
    }

    private sealed class MovementPenaltyGroup
    {
        internal MovementPenaltyGroup(IReadOnlyList<StringName> statusIds)
        {
            StatusIds = new HashSet<StringName>(statusIds);
        }

        internal HashSet<StringName> StatusIds { get; }
        internal int AuraDelta { get; set; }

        internal bool Overlaps(IEnumerable<StringName> statusIds)
        {
            foreach (StringName statusId in statusIds)
                if (StatusIds.Contains(statusId))
                    return true;
            return false;
        }

        internal void AddStatusIds(IEnumerable<StringName> statusIds) =>
            StatusIds.UnionWith(statusIds);

        internal void Merge(MovementPenaltyGroup other)
        {
            if (other == null)
                return;
            StatusIds.UnionWith(other.StatusIds);
            AuraDelta = Math.Max(AuraDelta, other.AuraDelta);
        }
    }
}
