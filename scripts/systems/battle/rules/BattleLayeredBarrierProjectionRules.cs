using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleLayeredBarrierProjection
{
    internal StringName ProfileId { get; init; } = "";
    internal Vector2I AnchorCoord { get; init; } = new(-1, -1);
    internal int RadiusCells { get; init; }
    internal StringName AreaPattern { get; init; } = "";
    internal int ProjectedLayerCount { get; init; }
    internal int ProjectedDurationTu { get; init; }
    internal int ReplacementThresholdTu { get; init; }
    internal int SameProfileBarrierCount { get; init; }
    internal int SameAnchorBarrierCount { get; init; }
    internal int StrongestSameAnchorActiveLayerCount { get; init; }
    internal int StrongestSameAnchorBrokenLayerCount { get; init; }
    internal int StrongestSameAnchorRemainingTu { get; init; }
    internal int ProtectedAllyCount { get; init; }
    internal int EnemyInsideCount { get; init; }
    internal int NearbyOutsideEnemyCount { get; init; }
    internal int NearestEnemyDistance { get; init; } = -1;
    internal bool RedundantSameAnchor { get; init; }
    internal int UtilityControlCount { get; init; }
    internal string Reason { get; init; } = "";
}

internal static class BattleLayeredBarrierProjectionRules
{
    internal static BattleLayeredBarrierProjection Build(
        BattleState state,
        BattleGridService grid,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        LayeredBarrierEffectPayloadDefinition payload =
            effectDefinition?.Payload as LayeredBarrierEffectPayloadDefinition;
        StringName profileId = payload?.ProfileId ?? new StringName("");
        Vector2I anchorCoord =
            targetUnit?.GetAnchorCoord()
            ?? sourceUnit?.GetAnchorCoord()
            ?? new Vector2I(-1, -1);
        if (
            sourceUnit == null
            || effectDefinition == null
            || profileId == ""
            || barrierProfileDefinitions == null
            || !barrierProfileDefinitions.TryGetValue(
                profileId,
                out BarrierProfileDefinition profile
            )
            || profile == null
        )
        {
            return new BattleLayeredBarrierProjection
            {
                ProfileId = profileId,
                AnchorCoord = anchorCoord,
                Reason = "missing_profile",
            };
        }

        int radius = payload.RadiusCells;
        if (radius <= 0)
            radius = profile.RadiusCells;
        radius = Math.Max(radius, 1);
        StringName areaPattern = payload.AreaPattern;
        if (areaPattern == "")
            areaPattern = profile.AreaPattern;
        int projectedDuration = effectDefinition.DurationTu > 0
            ? effectDefinition.DurationTu
            : profile.DurationTu;
        projectedDuration = Math.Max(projectedDuration, 1);
        int replacementThreshold = Math.Max(projectedDuration / 4, 1);

        var areaCoords = new HashSet<Vector2I>();
        if (state != null && grid != null)
        {
            foreach (
                Vector2I coord in grid.GetAreaCoords(
                    state,
                    anchorCoord,
                    areaPattern,
                    radius,
                    Vector2I.Zero
                )
            )
            {
                areaCoords.Add(coord);
            }
        }
        if (areaCoords.Count == 0)
            areaCoords.Add(anchorCoord);

        int protectedAllyCount = 0;
        int enemyInsideCount = 0;
        int nearbyOutsideEnemyCount = 0;
        int nearestEnemyDistance = int.MaxValue;
        foreach (BattleUnitState unit in state?.Units() ?? Array.Empty<BattleUnitState>())
        {
            if (unit == null || !unit.IsAlive())
                continue;
            bool inside = false;
            foreach (Vector2I occupiedCoord in unit.GetOccupiedCoordsTyped())
            {
                if (areaCoords.Contains(occupiedCoord))
                {
                    inside = true;
                    break;
                }
            }
            if (unit.faction_id == sourceUnit.faction_id)
            {
                if (inside)
                    protectedAllyCount += 1;
                continue;
            }

            int distance = grid != null
                ? grid.GetDistanceFromUnitToCoord(unit, anchorCoord)
                : BattleGridDistanceService.GetDistance(
                    unit.GetAnchorCoord(),
                    anchorCoord
                );
            nearestEnemyDistance = Math.Min(nearestEnemyDistance, Math.Max(distance, 0));
            if (inside)
            {
                enemyInsideCount += 1;
            }
            else if (distance <= radius + 2)
            {
                nearbyOutsideEnemyCount += 1;
            }
        }

        int sameProfileCount = 0;
        int sameAnchorCount = 0;
        int strongestActiveLayers = 0;
        int strongestBrokenLayers = 0;
        int strongestRemainingTu = 0;
        bool redundantSameAnchor = false;
        foreach (
            BattleBarrierInstanceState barrier in state?.LayeredBarrierStore.ValuesSorted()
                ?? Array.Empty<BattleBarrierInstanceState>()
        )
        {
            if (
                barrier == null
                || barrier.IsEmpty
                || barrier.RemainingTu <= 0
                || barrier.ProfileId != profileId
            )
            {
                continue;
            }
            sameProfileCount += 1;
            if (barrier.AnchorCoord != anchorCoord)
                continue;
            sameAnchorCount += 1;

            int activeLayers = 0;
            int brokenLayers = 0;
            foreach (BattleBarrierLayerState layer in barrier.GetLayersTyped())
            {
                if (layer == null)
                    continue;
                if (layer.Broken)
                    brokenLayers += 1;
                else
                    activeLayers += 1;
            }
            if (
                activeLayers > strongestActiveLayers
                || (
                    activeLayers == strongestActiveLayers
                    && barrier.RemainingTu > strongestRemainingTu
                )
            )
            {
                strongestActiveLayers = activeLayers;
                strongestBrokenLayers = brokenLayers;
                strongestRemainingTu = barrier.RemainingTu;
            }
            if (
                activeLayers >= profile.Layers.Count
                && barrier.RemainingTu >= replacementThreshold
            )
            {
                redundantSameAnchor = true;
            }
        }

        bool positionRelevant = nearbyOutsideEnemyCount > 0;
        int utilityControlCount = !redundantSameAnchor && positionRelevant ? 1 : 0;
        string reason = redundantSameAnchor
            ? "redundant_same_anchor"
            : !positionRelevant
                ? "no_nearby_outside_enemy"
                : "tactical_boundary";
        return new BattleLayeredBarrierProjection
        {
            ProfileId = profileId,
            AnchorCoord = anchorCoord,
            RadiusCells = radius,
            AreaPattern = areaPattern,
            ProjectedLayerCount = profile.Layers.Count,
            ProjectedDurationTu = projectedDuration,
            ReplacementThresholdTu = replacementThreshold,
            SameProfileBarrierCount = sameProfileCount,
            SameAnchorBarrierCount = sameAnchorCount,
            StrongestSameAnchorActiveLayerCount = strongestActiveLayers,
            StrongestSameAnchorBrokenLayerCount = strongestBrokenLayers,
            StrongestSameAnchorRemainingTu = strongestRemainingTu,
            ProtectedAllyCount = protectedAllyCount,
            EnemyInsideCount = enemyInsideCount,
            NearbyOutsideEnemyCount = nearbyOutsideEnemyCount,
            NearestEnemyDistance = nearestEnemyDistance == int.MaxValue
                ? -1
                : nearestEnemyDistance,
            RedundantSameAnchor = redundantSameAnchor,
            UtilityControlCount = utilityControlCount,
            Reason = reason,
        };
    }
}
