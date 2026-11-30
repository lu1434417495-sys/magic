using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleTerrainAttackDisadvantageResolution(
    BattleAttackRollModifierSpec Spec,
    BattleTerrainAttackDisadvantageContribution Contribution
)
{
    internal bool IsValid => Spec != null && Contribution?.IsValid == true;
}

internal static class BattleTerrainAttackDisadvantageRules
{
    private static readonly StringName TerrainSourceDomain = "terrain";

    private sealed class FieldCoverage
    {
        internal BattleTerrainEffectState State;
        internal BattleAttackRollModifierSpec Spec;
        internal string InstanceId;
        internal Vector2I FirstCoord;
        internal readonly HashSet<Vector2I> Cells = new();
        internal bool IsConsistent = true;
    }

    private static bool IsEmpty(StringName value) => value == null || value.IsEmpty;

    internal static BattleTerrainAttackDisadvantageResolution Resolve(
        BattleAttackCheckPolicyContext context,
        Func<BattleAttackRollModifierSpec, bool> modifierApplies
    )
    {
        BattleState state = context?.battle_state;
        if (
            state == null
            || !context.attacker_view.IsValid
            || !context.target_view.IsValid
            || context.force_hit_no_crit
            || !BattleAttackDeliveryRules.IsRangedAttack(context.delivery_kind)
        )
        {
            return default;
        }

        using var grid = new BattleGridService();
        IReadOnlyList<BattleSkillLineOfSightRay> rays =
            BattleSkillLineOfSightRules.EnumerateClearTargetLines(
                state,
                grid,
                context.attacker_view,
                context.target_view
            );
        if (rays.Count == 0)
            return default;

        List<FieldCoverage> fields = CollectFields(state, modifierApplies);
        var cumulativeCells = new HashSet<Vector2I>();
        foreach (FieldCoverage field in fields)
        {
            if (!field.IsConsistent || field.State.field_creation_sequence <= 0)
                continue;
            foreach (Vector2I cell in field.Cells)
                cumulativeCells.Add(cell);
            if (!AllRaysCrossCoverage(rays, cumulativeCells))
                continue;

            List<Vector2I> affectedRayCells = CollectAffectedRayCells(rays, cumulativeCells);
            BattleAttackRollModifierSpec spec = field.Spec.Clone();
            if (IsEmpty(spec.source_domain))
                spec.source_domain = TerrainSourceDomain;
            if (IsEmpty(spec.source_id))
                spec.source_id = field.State.effect_id;
            if (string.IsNullOrEmpty(spec.source_instance_id))
                spec.source_instance_id = field.InstanceId;
            if (string.IsNullOrWhiteSpace(spec.label))
                spec.label = "沙尘：攻击劣势";
            var contribution = new BattleTerrainAttackDisadvantageContribution(
                field.State.source_unit_id,
                field.State.source_skill_id,
                field.State.source_skill_level,
                field.State.field_instance_id,
                field.State.field_creation_sequence,
                affectedRayCells
            );
            return contribution.IsValid
                ? new BattleTerrainAttackDisadvantageResolution(spec, contribution)
                : default;
        }
        return default;
    }

    private static List<FieldCoverage> CollectFields(
        BattleState state,
        Func<BattleAttackRollModifierSpec, bool> modifierApplies
    )
    {
        int currentTu = Math.Max(state.timeline?.current_tu ?? 0, 0);
        var byInstance = new Dictionary<StringName, FieldCoverage>();
        foreach (BattleState.BattleCellEntry entry in state.EnumerateCellEntriesReadOnly())
        {
            List<BattleTerrainEffectState> effects = entry.Cell?.timed_terrain_effects;
            if (effects == null || effects.Count == 0)
            {
                continue;
            }
            foreach (BattleTerrainEffectState effect in effects)
            {
                BattleAttackRollModifierSpec spec = effect?.accuracy_modifier_spec;
                if (
                    effect == null
                    || !effect.IsActiveAt(currentTu)
                    || IsEmpty(effect.field_instance_id)
                    || spec?.CoverageModeKind != BattleAttackRollModifierCoverageMode.AttackRay
                    || spec.AppliesToKind != BattleAttackRollModifierApplyTarget.AttackDisadvantage
                    || spec.DeliveryFilterKind
                        != BattleAttackRollModifierDeliveryFilter.RangedAttack
                    || modifierApplies?.Invoke(spec) != true
                )
                {
                    continue;
                }

                StringName instanceKey = effect.field_instance_id;
                if (!byInstance.TryGetValue(instanceKey, out FieldCoverage field))
                {
                    field = new FieldCoverage
                    {
                        State = effect,
                        Spec = spec.Clone(),
                        InstanceId = instanceKey.ToString(),
                        FirstCoord = entry.Coord,
                    };
                    byInstance.Add(instanceKey, field);
                }
                else
                {
                    if (!SameFieldMetadata(field.State, effect))
                    {
                        field.IsConsistent = false;
                    }
                    if (CompareCoords(entry.Coord, field.FirstCoord) < 0)
                    {
                        field.FirstCoord = entry.Coord;
                        field.State = effect;
                        field.Spec = spec.Clone();
                    }
                }
                field.Cells.Add(entry.Coord);
            }
        }
        var result = new List<FieldCoverage>(byInstance.Values);
        result.Sort(CompareFields);
        return result;
    }

    private static bool SameFieldMetadata(
        BattleTerrainEffectState left,
        BattleTerrainEffectState right
    ) =>
        left != null
        && right != null
        && left.field_creation_sequence == right.field_creation_sequence
        && left.source_unit_id == right.source_unit_id
        && left.source_skill_id == right.source_skill_id
        && left.source_skill_level == right.source_skill_level;

    private static int CompareFields(FieldCoverage left, FieldCoverage right)
    {
        int sequence = left.State.field_creation_sequence.CompareTo(
            right.State.field_creation_sequence
        );
        return sequence != 0
            ? sequence
            : string.CompareOrdinal(
                left.InstanceId,
                right.InstanceId
            );
    }

    private static bool AllRaysCrossCoverage(
        IReadOnlyList<BattleSkillLineOfSightRay> rays,
        HashSet<Vector2I> coveredCells
    )
    {
        foreach (BattleSkillLineOfSightRay ray in rays)
        {
            bool crossed = false;
            foreach (Vector2I cell in ray.SupercoverCells)
            {
                if (!coveredCells.Contains(cell))
                    continue;
                crossed = true;
                break;
            }
            if (!crossed)
                return false;
        }
        return true;
    }

    private static List<Vector2I> CollectAffectedRayCells(
        IReadOnlyList<BattleSkillLineOfSightRay> rays,
        HashSet<Vector2I> coveredCells
    )
    {
        var cells = new HashSet<Vector2I>();
        foreach (BattleSkillLineOfSightRay ray in rays)
        foreach (Vector2I cell in ray.SupercoverCells)
            if (coveredCells.Contains(cell))
                cells.Add(cell);
        var result = new List<Vector2I>(cells);
        result.Sort(CompareCoords);
        return result;
    }

    private static int CompareCoords(Vector2I left, Vector2I right)
    {
        int y = left.Y.CompareTo(right.Y);
        return y != 0 ? y : left.X.CompareTo(right.X);
    }
}
