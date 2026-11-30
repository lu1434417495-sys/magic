using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleStealthBenefitPreviewRules
{
    internal static int CheckBonus(BattleState state, BattleGridService grid, BattleUnitState unit, AbilityCheckKind kind,
        BattleUnitState knownTarget = null)
    {
        var tags = new List<StringName>();
        if (unit.GetOccupiedCoordsReadViewTyped().All(cell => BattleObservationRules.GetIllumination(state, grid, cell)
            is BattleIlluminationKind.Dim or BattleIlluminationKind.Dark)) tags.Add("local_dim_or_dark");
        IReadOnlyList<StringName> knownCreatureTags = Array.Empty<StringName>();
        if (knownTarget?.ConcealmentState.Observations.TryGetValue(unit.faction_id, out var memory) == true)
            knownCreatureTags = memory.KnownCreatureTypeTags;
        return AbilityCheckService.GetAppliedEquipmentBonuses(kind, unit.EquipmentStealthState.CheckBonuses, tags,
            knownCreatureTags).Sum(b => b.Bonus);
    }

    internal static int PerceptionPenalty(BattleState state, BattleGridService grid, BattleUnitState observer, BattleUnitState target)
        => target.ConcealmentState.PerceptionObscurities.Where(source => source.ExpiresAtTu > BattleObservationRules.Now(state)
            && grid.GetDistanceBetweenUnits(observer, target) <= source.Radius).Select(source => source.Power).DefaultIfEmpty(0).Max();

    internal static bool DetectsHidden(BattleState state, BattleGridService grid, BattleUnitState observer,
        BattleUnitState target, int hideTotal, int perceptionBonus,
        BattleSkillLineOfSightRules.TargetLineCache targetLineCache = null)
        => BattleObservationRules.HasObservablePath(state, grid, observer, target, targetLineCache)
            && (!BattleObservationRules.IsEnvironmentObscuredForObserver(state, grid, observer, target)
                || hideTotal <= 10 + (observer.attribute_snapshot?.GetValue("perception_modifier") ?? 0)
                    + perceptionBonus - PerceptionPenalty(state, grid, observer, target));

    internal static BattleStealthBenefitPreview ForSkill(BattleState state, BattleGridService grid,
        BattleUnitState actor, StringName skillId)
    {
        if (state == null || grid == null || actor == null || BattleEquipmentStealthRules.GetBlockReason(state, grid, actor, skillId) != "") return default;
        var profiles = BattleEquipmentStealthRules.ForSkill(actor, skillId).Select(s => s.Profile).ToArray();
        var invis = profiles.Where(p => p.Operation == EquipmentStealthOperationKind.Invisibility).ToArray();
        if (invis.Length > 0 && !BattleConcealmentRules.IsInvisible(actor))
            return new(10000, invis.Max(p => p.DurationTu), true);
        var hides = profiles.Where(p => p.Operation is EquipmentStealthOperationKind.Hide or EquipmentStealthOperationKind.SmokeHide).ToArray();
        if (hides.Length == 0 || BattleConcealmentRules.IsHidden(actor) || BattleConcealmentRules.IsInvisible(actor)
            || actor.ConcealmentState.HideAttemptActionSerial == actor.ConcealmentState.AcceptedActionSerial) return default;
        // Simulate committed field placement on an information-limited copy before estimating Hide.
        // This does not roll, refresh discovery, or change the original board/usage ledger.
        if (hides.Any(p => p.Operation == EquipmentStealthOperationKind.SmokeHide))
        {
            var detached = BattleObservationRules.CreateObservedPreviewState(state, grid, actor);
            actor = detached.GetUnit(actor.unit_id);
            state = detached.State;
            foreach (var p in hides.Where(p => p.Operation == EquipmentStealthOperationKind.SmokeHide))
            {
                var field = new BattleConcealmentField
                {
                    CreatorUnitId = actor.unit_id, SmokeGroupId = p.SmokeGroupId,
                    SmokeSubgroupId = p.SmokeSubgroupId,
                    ExpiresAtTu = checked(BattleObservationRules.Now(state) + p.SmokeDurationTu),
                };
                foreach (var cell in state.Cells())
                    if (BattleGridDistanceService.GetDistance(actor.GetAnchorCoord(), cell.coord) <= p.Radius
                        && BattleObservationRules.HasClearCellPath(state, grid, actor.GetAnchorCoord(), cell.coord, blockBarriers: true))
                        field.Cells.Add(cell.coord);
                actor.ConcealmentState.SmokeFields.Add(field);
            }
        }
        // Only known observers may influence tactical estimates. Unknown roster members
        // cannot contribute their perception, position or existence to this query.
        var known = state.AliveUnits().Where(u => u.faction_id != actor.faction_id
            && BattleObservationRules.CanTarget(state, grid, actor, u)).ToArray();
        int successes = 0;
        int bonus = (actor.attribute_snapshot?.GetValue("agility_modifier") ?? 0) + CheckBonus(state, grid, actor, AbilityCheckKind.Stealth);
        var factions = known.GroupBy(observer => observer.faction_id).ToArray();
        for (int roll = 1; roll <= 20; roll++)
            if (factions.Length == 0 || factions.Any(faction => !faction.Any(observer => DetectsHidden(state, grid, observer, actor, roll + bonus,
                CheckBonus(state, grid, observer, AbilityCheckKind.Perception, actor))))) successes++;
        return new(successes * 500, hides.Max(p => p.DurationTu), false);
    }
}
