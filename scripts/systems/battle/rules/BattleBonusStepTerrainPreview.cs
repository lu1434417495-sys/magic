using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleBonusStepEndpoint(Vector2I Coord, int ProbabilityBasisPoints);
internal sealed record BattleBonusStepPathPreview(IReadOnlyList<BattleBonusStepEndpoint> Endpoints,
    int ExpectedContactDamage)
{
    internal int ExpectedDistanceBasisPoints(IReadOnlyList<Vector2I> target) => Endpoints.Sum(e =>
        BattleBonusStepRules.Distance(new[] { e.Coord }, target) * e.ProbabilityBasisPoints);
}

internal static class BattleBonusStepTerrainPreview
{
    internal static BattleBonusStepPathPreview Project(BattleState state, BattleGridService grid,
        BattleUnitState actor, IReadOnlyList<Vector2I> path, BattleSaveContext saveContext)
    {
        var endpoints = new List<BattleBonusStepEndpoint>();
        var checkedStops = new HashSet<StringName>();
        var checkedDamage = new HashSet<StringName>();
        int reach = 10000, expectedDamageBasisPoints = 0;
        for (int step = 0; step < path.Count && reach > 0; step++)
        {
            foreach (var coord in grid.GetUnitTargetCoords(actor, path[step]))
            foreach (var field in state.GetCell(coord)?.timed_terrain_effects ?? new List<BattleTerrainEffectState>())
            {
                if (field == null || !field.IsActiveAt(state.timeline?.current_tu ?? 0)) continue;
                var source = state.GetUnit(field.source_unit_id);
                if (!BattleTargetTeamRules.IsUnitValidForFilter(source, actor, field.target_team_filter)) continue;
                if (step > 0 && field.contact_damage_dice_count > 0 && field.contact_damage_dice_sides > 0
                    && field.contact_damage_tag != "" && checkedDamage.Add(field.field_instance_id)
                    && (field.contact_blocked_by_trait_id == "" || !actor.HasEffectiveTrait(field.contact_blocked_by_trait_id)))
                {
                    // Tactical estimate only; canonical execution retains mitigation, saves,
                    // and reactions. It never changes a player's legal landing choices.
                    int damage = field.contact_damage_dice_count * (field.contact_damage_dice_sides + 1) / 2
                        + field.contact_damage_flat_bonus;
                    StringName resistance = actor.GetDamageResistanceTyped(field.contact_damage_tag);
                    if (resistance == "immune") damage = 0;
                    else if (resistance == "half") damage /= 2;
                    else if (resistance == "double") damage *= 2;
                    expectedDamageBasisPoints += Math.Max(damage, 0) * reach;
                }
                if (!BattleTerrainEffectSystem.IsMovementInterruptContactEligible(state, actor, field, step == 0)
                    || !checkedStops.Add(field.field_instance_id)) continue;
                var save = BattleRuntimeEffectDefinitions.StaticSave(field.contact_save_dc,
                    field.contact_save_ability, field.contact_save_tag);
                int success = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(source, actor, save, saveContext)
                    .SuccessProbabilityBasisPoints;
                int nextReach = (int)((long)reach * success / 10000);
                if (reach > nextReach) endpoints.Add(new(path[step], reach - nextReach));
                reach = nextReach;
            }
        }
        if (path.Count > 0 && reach > 0) endpoints.Add(new(path[^1], reach));
        return new(endpoints.AsReadOnly(), expectedDamageBasisPoints / 10000);
    }
}
