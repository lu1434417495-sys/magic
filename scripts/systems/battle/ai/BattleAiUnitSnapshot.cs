using System;
using Godot;
using System.Collections.Generic;

public sealed class BattleAiUnitBlackboardSnapshot
{
    public bool madness_ai_control;
    public bool madness_target_any_team;
    public bool meteor_protected_ally;
    public bool protected_ally;

    internal static BattleAiUnitBlackboardSnapshot FromBlackboard(BattleAiBlackboard blackboard) => new()
    {
        madness_ai_control = blackboard?.madness_ai_control ?? false,
        madness_target_any_team = blackboard?.madness_target_any_team ?? false,
        meteor_protected_ally = blackboard?.meteor_protected_ally ?? false,
        protected_ally = blackboard?.protected_ally ?? false,
    };

    internal IReadOnlyDictionary<string, object> BuildPayloadPlain()
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (madness_ai_control) result["madness_ai_control"] = true;
        if (madness_target_any_team) result["madness_target_any_team"] = true;
        if (meteor_protected_ally) result["meteor_protected_ally"] = true;
        if (protected_ally) result["protected_ally"] = true;
        return result;
    }
}

public sealed class BattleAiUnitSnapshot
{
    public StringName unit_id = "";

    public string display_name = "";

    public StringName faction_id = "";

    public Vector2I coord = new(-1, -1);
    public BattleFacing Facing { get; private set; }

    public Vector2I footprint_size = Vector2I.One;

    public List<Vector2I> occupied_coords = new();

    public bool is_alive;

    public int current_hp;

    public int current_ap;

    public int current_mp;

    public int current_stamina;

    public int current_aura;

    public int current_move_points;

    public bool has_taken_action_this_turn;

    public bool has_moved_this_turn;

    public bool can_use_locked_move_points_this_turn;

    public List<StringName> known_active_skill_ids = new();

    public Dictionary<StringName, int> known_skill_level_map = new();

    public Dictionary<StringName, int> cooldowns = new();

    public BattleAiUnitBlackboardSnapshot ai_blackboard = new();

    public BattleRelicUsageState RelicUsage { get; private set; } = new();
    public BattleSummonState SummonState { get; private set; } = new();

    public List<StringName> status_ids = new();

    public static BattleAiUnitSnapshot FromUnit(BattleUnitState unitState)
    {
        if (unitState == null)
        {
            BattleAiPayloadGuard.FailLoud(
                "BattleAiUnitSnapshot.FromUnit requires BattleUnitState.",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["source"] = "BattleAiUnitSnapshot",
                }
            );

            return null;
        }

        var snapshot = new BattleAiUnitSnapshot();

        snapshot.unit_id = ProgressionDataUtils.to_string_name(unitState.unit_id);

        snapshot.display_name = unitState.display_name;

        snapshot.faction_id = ProgressionDataUtils.to_string_name(unitState.faction_id);

        BattleUnitGeometryReadView geometry =
            unitState.GetGeometryReadViewTyped();
        snapshot.coord = geometry.AnchorCoord;
        snapshot.Facing = unitState.Facing;

        snapshot.footprint_size = geometry.FootprintSize;

        snapshot.occupied_coords =
            CopyVector2IArray(geometry.OccupiedCoords);

        BattleUnitCombatResourceValues combatResources =
            unitState.GetCombatResourcesReadViewTyped().Values;
        snapshot.is_alive = combatResources.IsAlive;

        snapshot.current_hp = combatResources.Hp;

        snapshot.current_ap = combatResources.Ap;

        snapshot.current_mp = combatResources.Mp;

        snapshot.current_stamina = combatResources.Stamina;

        snapshot.current_aura = combatResources.Aura;

        snapshot.current_move_points = combatResources.MovePoints;

        snapshot.has_taken_action_this_turn =
            unitState.HasTakenActionThisTurnTyped();

        snapshot.has_moved_this_turn =
            unitState.HasMovedThisTurnTyped();

        snapshot.can_use_locked_move_points_this_turn =
            unitState.CanUseLockedMovePointsThisTurnTyped();

        snapshot.known_active_skill_ids = CopyStringNameArray(
            unitState.GetKnownActiveSkillsViewTyped()
        );

        snapshot.known_skill_level_map = unitState.GetKnownSkillLevelsTyped();

        snapshot.cooldowns = unitState.GetCooldownsTyped();

        snapshot.ai_blackboard = BattleAiUnitBlackboardSnapshot.FromBlackboard(unitState.ai_blackboard);
        snapshot.RelicUsage = unitState.RelicUsage.Clone();
        snapshot.SummonState = unitState.SummonState.Clone();

        snapshot.status_ids = CopyStringNameList(unitState.GetSortedStatusEffectIdsTyped());

        return snapshot;
    }

    internal IReadOnlyDictionary<string, object> BuildPayloadPlain()
    {
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["unit_id"] = unit_id,
            ["display_name"] = display_name,
            ["faction_id"] = faction_id,
            ["coord"] = coord,
            ["facing"] = (int)Facing,
            ["footprint_size"] = footprint_size,
            ["occupied_coords"] = new List<Vector2I>(occupied_coords),
            ["is_alive"] = is_alive,
            ["current_hp"] = current_hp,
            ["current_ap"] = current_ap,
            ["current_mp"] = current_mp,
            ["current_stamina"] = current_stamina,
            ["current_aura"] = current_aura,
            ["current_move_points"] = current_move_points,
            ["has_taken_action_this_turn"] = has_taken_action_this_turn,
            ["has_moved_this_turn"] = has_moved_this_turn,
            ["can_use_locked_move_points_this_turn"] = can_use_locked_move_points_this_turn,
            ["known_active_skill_ids"] = new List<StringName>(known_active_skill_ids),
            ["known_skill_level_map"] = new Dictionary<StringName, int>(known_skill_level_map),
            ["cooldowns"] = new Dictionary<StringName, int>(cooldowns),
            ["ai_blackboard"] = ai_blackboard?.BuildPayloadPlain()
                ?? new Dictionary<string, object>(StringComparer.Ordinal),
            ["relic_usage"] = RelicUsage.ToPlainSnapshot(),
            ["summon_state"] = SummonState.ToPlainSnapshot(),
            ["status_ids"] = new List<StringName>(status_ids),
        };
    }

    private static List<Vector2I> CopyVector2IArray(IEnumerable<Vector2I> source)
    {
        var result = new List<Vector2I>();
        foreach (Vector2I value in source ?? System.Array.Empty<Vector2I>())
        {
            result.Add(value);
        }
        return result;
    }

    private static List<StringName> CopyStringNameArray(
        BattleKnownActiveSkillReadView source
    )
    {
        var result = new List<StringName>();
        foreach (StringName value in source)
        {
            var normalized = ProgressionDataUtils.to_string_name(value);
            if (normalized != "")
                result.Add(normalized);
        }
        return result;
    }

    private static List<StringName> CopyStringNameList(
        IEnumerable<StringName> source
    )
    {
        var result = new List<StringName>();
        foreach (StringName value in source ?? System.Array.Empty<StringName>())
        {
            var statusId = ProgressionDataUtils.to_string_name(value);

            if (statusId != "")
                result.Add(statusId);
        }
        return result;
    }

}
