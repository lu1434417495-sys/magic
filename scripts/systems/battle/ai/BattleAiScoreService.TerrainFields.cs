using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleAiScoreService
{
    private static bool IsMarginalTerrainField(CombatEffectDefinition effect) =>
        effect?.EffectKind == BattleEffectKind.TerrainEffect && effect.DurationTu > 0
            && ((effect.MoveCostDelta > 0 && effect.TerrainRequiresGroundContact)
            || effect.AccuracyModifierSpec?.AppliesToKind == BattleAttackRollModifierApplyTarget.AttackDisadvantage);

    internal int EstimateMarginalTerrainFieldScore(IBattleAiScoreContext context,
        BattleAiScoreInput input, IEnumerable<CombatEffectDefinition> definitions)
    {
        if (input == null || !input.has_ground_terrain_effect_coords || context?.state == null || context.unit_state == null || context.grid_service == null)
            return 0;
        var effects = (definitions ?? Array.Empty<CombatEffectDefinition>()).Where(IsMarginalTerrainField).ToArray();
        if (effects.Length == 0) return 0;
        BattleState before = CloneTerrainComparisonState(context.state);
        BattleState after = CloneTerrainComparisonState(context.state);
        int now = before.timeline?.current_tu ?? 0;
        int duration = 0;
        foreach (var effect in effects)
        {
            var coords = input.ground_terrain_effect_coords.Distinct().Where(c => after.GetCell(c) != null).ToArray();
            if (coords.Length == 0) continue;
            duration = Math.Max(duration, effect.DurationTu);
            if (effect.TerrainReplaceExistingFromSource && effect.TerrainMaxActiveInstancesPerSource == 1)
                foreach (var entry in after.CellEntries())
                    entry.Cell.timed_terrain_effects.RemoveAll(e => e.source_unit_id == context.unit_state.unit_id
                        && e.effect_id == effect.TerrainEffectId);
            long sequence = after.AllocateTerrainFieldCreationSequence();
            foreach (Vector2I coord in coords)
                after.GetCell(coord).timed_terrain_effects.Add(new BattleTerrainEffectState {
                    field_instance_id = new StringName($"ai_candidate_{sequence}"), effect_id = effect.TerrainEffectId,
                    source_unit_id = context.unit_state.unit_id, source_skill_id = input.skill_id,
                    source_skill_level = context.unit_state.GetKnownSkillLevelTyped(input.skill_id),
                    field_created_tu = now, field_lifetime_updated_tu = now, field_creation_sequence = sequence,
                    placement_height = after.GetCell(coord).current_height, remaining_tu = effect.DurationTu,
                    lifetime_policy = effect.LifetimePolicy, move_cost_delta = effect.MoveCostDelta,
                    terrain_requires_ground_contact = effect.TerrainRequiresGroundContact,
                    target_team_filter = effect.EffectTargetTeamFilter == "" ? new StringName("any") : effect.EffectTargetTeamFilter,
                    does_not_stack_with_status_id = effect.DoesNotStackWithStatusId,
                    does_not_stack_with_status_ids = new List<StringName>(effect.DoesNotStackWithStatusIds),
                    accuracy_modifier_spec = effect.AccuracyModifierSpec?.Clone()
                });
        }
        if (duration <= 0) return 0;
        int score = 0;
        if (effects.Any(e => e.MoveCostDelta > 0))
            score += EstimateTerrainApproachCostDelta(context, before, after, duration)
                * Math.Max(_scoreProfile?.TerrainWeight ?? 0, 0);
        if (effects.Any(e => e.AccuracyModifierSpec?.AppliesToKind == BattleAttackRollModifierApplyTarget.AttackDisadvantage))
            score += EstimateTerrainRayDisadvantageDelta(context, before, after, duration);
        return score;
    }

    private static BattleState CloneTerrainComparisonState(BattleState source)
    {
        // Grid/LOS queries may initialize derived edge data. Keep both comparison
        // sides detached so those reads cannot mutate the live decision input.
        BattleState clone = BattleDetachedPreviewState.Create(source).State;
        foreach (var entry in source.LayeredBarrierStore.SnapshotEntries())
            clone.LayeredBarrierStore.Put(entry.Key, entry.Value);
        return clone;
    }

    private int EstimateTerrainApproachCostDelta(IBattleAiScoreContext context,
        BattleState before, BattleState after, int duration)
    {
        int result = 0;
        foreach (BattleUnitState mover in before.GetUnitsTyped())
        {
            if (!mover.IsAlive() || ResolveThreatReadyInTu(before, mover) >= duration) continue;
            var goals = new HashSet<Vector2I>();
            foreach (BattleUnitState opponent in before.GetUnitsTyped())
                if (opponent.IsAlive() && opponent.faction_id != mover.faction_id)
                    foreach (Vector2I occupied in opponent.GetOccupiedCoordsReadViewTyped())
                        foreach (Vector2I neighbor in context.grid_service.GetNeighbors4(before, occupied))
                            goals.Add(neighbor);
            if (goals.Count == 0) continue;
            int oldCost = ApproachCost(before, mover, goals, context.grid_service);
            int newCost = ApproachCost(after, after.GetUnit(mover.unit_id), goals, context.grid_service);
            if (oldCost == int.MaxValue || newCost == int.MaxValue) continue;
            int delta = newCost - oldCost;
            result += mover.faction_id == context.unit_state.faction_id ? -delta : delta;
        }
        return result;
    }

    private static int ApproachCost(BattleState state, BattleUnitState mover,
        HashSet<Vector2I> goals, BattleGridService grid)
    {
        // Canonical pathfinding determines passability and may route around the candidate field.
        var tree = grid.BuildUnitMovePathTreeTyped(state, mover, mover.GetAnchorCoord(), int.MaxValue / 4,
            (unit, _, coord) => grid.GetUnitMoveCost(state, unit, coord)
                + BattleTerrainEffectSystem.GetMoveCostResultForUnitTarget(state, grid, unit, coord).PositiveDelta
                + unit.GetSortedStatusEffectIdsTyped().Sum(id => BattleStatusSemanticTable.GetMoveCostDelta(unit.GetStatusEffect(id))));
        int best = int.MaxValue;
        foreach (Vector2I goal in goals)
            if (tree.Costs.TryGetValue(goal, out int cost)) best = Math.Min(best, cost);
        return best;
    }

    private int EstimateTerrainRayDisadvantageDelta(IBattleAiScoreContext context,
        BattleState before, BattleState after, int duration)
    {
        using var hit = new BattleHitResolver();
        using var resolution = new BattleSkillResolutionRules();
        var policy = new BattleAttackCheckPolicyService();
        policy.Setup(hit);
        int result = 0;
        foreach (BattleUnitState shooter in before.GetUnitsTyped())
        {
            if (!shooter.IsAlive()) continue;
            int ready = ResolveThreatReadyInTu(before, shooter);
            if (ready >= duration) continue;
            BattleUnitState projected = BuildThreatActivationProjection(shooter, ready);
            var skills = new HashSet<StringName>();
            foreach (StringName known in shooter.GetKnownActiveSkillsViewTyped()) skills.Add(known);
            if (context.basic_attack_skill_id != "") skills.Add(context.basic_attack_skill_id);
            int bestOldChance = 0;
            int bestNewChance = 0;
            foreach (BattleUnitState defender in before.GetUnitsTyped())
            foreach (StringName skillId in skills)
            {
                if (!defender.IsAlive() || defender.faction_id == shooter.faction_id) continue;
                SkillDefinition skill = GetSkillDefinition(context.skill_definitions, skillId);
                if (skill?.CombatProfile?.TargetModeKind != BattleTargetMode.Unit
                    || !CanThreatUseSkillAtActivation(context, shooter, projected, skill, ready)
                    || resolution.IsForceHitNoCritSkill(skill, projected)
                    || context.projected_skill_target_allowed_callback?.Invoke(projected, defender, skill) != true)
                    continue;
                var effects = CollectRoleThreatEffectDefinitions(projected, skill, context.skill_catalog);
                if (!resolution.ShouldResolveUnitSkillAsFateAttack(projected, defender, skill, effects)) continue;
                var oldContext = policy.BuildSkillDefinitionAttackContext(before, projected, defender, skill,
                    "skill_attack_preview", "ai_ground_candidate", false, effects);
                var newContext = policy.BuildSkillDefinitionAttackContext(after, projected, after.GetUnit(defender.unit_id), skill,
                    "skill_attack_preview", "ai_ground_candidate", false, effects);
                AttackCheckInput oldCheck = policy.BuildAttackCheck(oldContext, 0, 0);
                AttackCheckInput newCheck = policy.BuildAttackCheck(newContext, 0, 0);
                if (oldCheck.Invalid || newCheck.Invalid) continue;
                // Modifier collection only sets the advantage flags. Use the same
                // fate-aware probability calculation as the canonical HUD preview.
                oldCheck = hit.BuildFateAwareAttackCheckPreview(before,
                    oldContext.attacker_view, oldContext.target_view, oldCheck);
                newCheck = hit.BuildFateAwareAttackCheckPreview(after,
                    newContext.attacker_view, newContext.target_view, newCheck);
                // Rank each side's best legal shot independently: replacing a field can also
                // free a previously obstructed ray. Existing equal disadvantage stays zero.
                bestOldChance = Math.Max(bestOldChance, oldCheck.SuccessRatePercent);
                bestNewChance = Math.Max(bestNewChance, newCheck.SuccessRatePercent);
            }
            int weighted = RoundToInt((bestOldChance - bestNewChance) * (double)Math.Max(_scoreProfile?.TerrainWeight ?? 0, 0) / 100);
            result += shooter.faction_id == context.unit_state.faction_id ? -weighted : weighted;
        }
        policy.Dispose();
        return result;
    }
}
