using System;
using System.Collections.Generic;
using Godot;

public sealed class BattleAiLayeredBarrierProjection
{
    public StringName profile_id { get; init; } = "";
    public Vector2I anchor_coord { get; init; } = new(-1, -1);
    public int radius_cells { get; init; }
    public StringName area_pattern { get; init; } = "";
    public int projected_layer_count { get; init; }
    public int projected_duration_tu { get; init; }
    public int replacement_threshold_tu { get; init; }
    public int same_profile_barrier_count { get; init; }
    public int same_anchor_barrier_count { get; init; }
    public int strongest_same_anchor_active_layer_count { get; init; }
    public int strongest_same_anchor_broken_layer_count { get; init; }
    public int strongest_same_anchor_remaining_tu { get; init; }
    public int protected_ally_count { get; init; }
    public int enemy_inside_count { get; init; }
    public int nearby_outside_enemy_count { get; init; }
    public int nearest_enemy_distance { get; init; } = -1;
    public bool redundant_same_anchor { get; init; }
    public int utility_control_count { get; init; }
    public string reason { get; init; } = "";

    internal static BattleAiLayeredBarrierProjection Build(
        IBattleAiScoreContext context,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    ) => Build(
        context?.SanitizedView ?? default,
        context?.grid_service,
        context?.barrier_profile_definitions,
        sourceUnit,
        targetUnit,
        effectDefinition
    );

    internal static BattleAiLayeredBarrierProjection Build(
        SanitizedBattleView view,
        BattleGridService grid,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    ) => FromProjection(
        BattleAiSanitizedScoreBridge.BuildLayeredBarrierProjection(
            view,
            grid,
            barrierProfileDefinitions,
            sourceUnit,
            targetUnit,
            effectDefinition
        )
    );

    private static BattleAiLayeredBarrierProjection FromProjection(
        BattleLayeredBarrierProjection projection
    ) =>
        new()
        {
            profile_id = projection.ProfileId,
            anchor_coord = projection.AnchorCoord,
            radius_cells = projection.RadiusCells,
            area_pattern = projection.AreaPattern,
            projected_layer_count = projection.ProjectedLayerCount,
            projected_duration_tu = projection.ProjectedDurationTu,
            replacement_threshold_tu = projection.ReplacementThresholdTu,
            same_profile_barrier_count = projection.SameProfileBarrierCount,
            same_anchor_barrier_count = projection.SameAnchorBarrierCount,
            strongest_same_anchor_active_layer_count =
                projection.StrongestSameAnchorActiveLayerCount,
            strongest_same_anchor_broken_layer_count =
                projection.StrongestSameAnchorBrokenLayerCount,
            strongest_same_anchor_remaining_tu = projection.StrongestSameAnchorRemainingTu,
            protected_ally_count = projection.ProtectedAllyCount,
            enemy_inside_count = projection.EnemyInsideCount,
            nearby_outside_enemy_count = projection.NearbyOutsideEnemyCount,
            nearest_enemy_distance = projection.NearestEnemyDistance,
            redundant_same_anchor = projection.RedundantSameAnchor,
            utility_control_count = projection.UtilityControlCount,
            reason = projection.Reason ?? "",
        };

    internal BattleAiLayeredBarrierProjection Clone() =>
        new()
        {
            profile_id = profile_id,
            anchor_coord = anchor_coord,
            radius_cells = radius_cells,
            area_pattern = area_pattern,
            projected_layer_count = projected_layer_count,
            projected_duration_tu = projected_duration_tu,
            replacement_threshold_tu = replacement_threshold_tu,
            same_profile_barrier_count = same_profile_barrier_count,
            same_anchor_barrier_count = same_anchor_barrier_count,
            strongest_same_anchor_active_layer_count = strongest_same_anchor_active_layer_count,
            strongest_same_anchor_broken_layer_count = strongest_same_anchor_broken_layer_count,
            strongest_same_anchor_remaining_tu = strongest_same_anchor_remaining_tu,
            protected_ally_count = protected_ally_count,
            enemy_inside_count = enemy_inside_count,
            nearby_outside_enemy_count = nearby_outside_enemy_count,
            nearest_enemy_distance = nearest_enemy_distance,
            redundant_same_anchor = redundant_same_anchor,
            utility_control_count = utility_control_count,
            reason = reason ?? "",
        };

    internal Dictionary<string, object> ToTraceDictionary() =>
        new(StringComparer.Ordinal)
        {
            ["profile_id"] = profile_id.ToString(),
            ["anchor_coord"] = anchor_coord,
            ["radius_cells"] = radius_cells,
            ["area_pattern"] = area_pattern.ToString(),
            ["projected_layer_count"] = projected_layer_count,
            ["projected_duration_tu"] = projected_duration_tu,
            ["replacement_threshold_tu"] = replacement_threshold_tu,
            ["same_profile_barrier_count"] = same_profile_barrier_count,
            ["same_anchor_barrier_count"] = same_anchor_barrier_count,
            ["strongest_same_anchor_active_layer_count"] =
                strongest_same_anchor_active_layer_count,
            ["strongest_same_anchor_broken_layer_count"] =
                strongest_same_anchor_broken_layer_count,
            ["strongest_same_anchor_remaining_tu"] = strongest_same_anchor_remaining_tu,
            ["protected_ally_count"] = protected_ally_count,
            ["enemy_inside_count"] = enemy_inside_count,
            ["nearby_outside_enemy_count"] = nearby_outside_enemy_count,
            ["nearest_enemy_distance"] = nearest_enemy_distance,
            ["redundant_same_anchor"] = redundant_same_anchor,
            ["utility_control_count"] = utility_control_count,
            ["reason"] = reason ?? "",
        };
}
