using static BattleSkillTargetPlanRules;
using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringArray = Godot.Collections.Array<string>;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

// Partial slice of BattleSkillExecutionOrchestrator — unit/coord collection + ground cast target-shape validation.
// Pure physical split: same class, no behavior change. See BattleSkillExecutionOrchestrator.cs.
internal sealed partial class BattleSkillExecutionOrchestrator
{

    internal List<CombatEffectDefinition> CollectUnitSkillEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleUnitState active_unit = null
    )
    {
        return Runtime?.GetSkillResolutionRules() != null
            ? Runtime.GetSkillResolutionRules().CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariant,
                active_unit
            )
            : new List<CombatEffectDefinition>();
    }

    internal IReadOnlyList<BattleUnitState> CollectUnitsInCoords(
        IReadOnlyList<Vector2I> effectCoords
    )
    {
        var units = new List<BattleUnitState>();
        HashSet<StringName> seenUnitIds = new();
        BattleGridService gridService = Runtime?.GetGridService();
        foreach (Vector2I effectCoord in effectCoords ?? Array.Empty<Vector2I>())
        {
            BattleUnitState targetUnit = gridService?.GetUnitAtCoord(
                Runtime?.GetState(),
                effectCoord
            );
            if (
                targetUnit == null
                || !targetUnit.IsAlive()
                || seenUnitIds.Contains(targetUnit.unit_id)
            )
            {
                continue;
            }
            seenUnitIds.Add(targetUnit.unit_id);
            units.Add(targetUnit);
        }
        return units;
    }

    internal IReadOnlyList<BattleUnitState> _collect_units_in_coords_typed(GVector2IArray effect_coords)
    {
        return CollectUnitsInCoords(ToVector2IList(effect_coords));
    }

    private static BattleTargetMode ResolveGroundCastTargetMode(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition
    )
    {
        if (castVariantDefinition == null)
        {
            return BattleTargetMode.Unknown;
        }
        BattleTargetMode targetMode = castVariantDefinition.TargetModeKind;
        return targetMode != BattleTargetMode.Unknown
            ? targetMode
            : skillDefinition?.CombatProfile?.TargetModeKind ?? BattleTargetMode.Unknown;
    }

    private static int ResolveGroundRequiredCoordCount(
        CombatCastVariantDefinition castVariantDefinition
    )
    {
        return Math.Max(castVariantDefinition?.RequiredCoordCount ?? 0, 0);
    }

    private static CombatCastFootprintPattern ResolveGroundFootprintPattern(
        CombatCastVariantDefinition castVariantDefinition
    )
    {
        return castVariantDefinition?.FootprintPatternKind ?? CombatCastFootprintPattern.Unknown;
    }

    private static bool ValidateTargetCoordsShapeTyped(
        CombatCastFootprintPattern footprintPattern,
        IReadOnlyList<Vector2I> targetCoords
    )
    {
        if (footprintPattern == CombatCastFootprintPattern.Single)
        {
            return targetCoords != null && targetCoords.Count == 1;
        }
        if (footprintPattern == CombatCastFootprintPattern.Line2)
        {
            if (targetCoords == null || targetCoords.Count != 2)
            {
                return false;
            }
            Vector2I first = targetCoords[0];
            Vector2I second = targetCoords[1];
            return (first.X == second.X && Math.Abs(first.Y - second.Y) == 1)
                || (first.Y == second.Y && Math.Abs(first.X - second.X) == 1);
        }
        if (footprintPattern == CombatCastFootprintPattern.Square2)
        {
            if (targetCoords == null || targetCoords.Count != 4)
            {
                return false;
            }
            Vector2I firstCoord = targetCoords[0];
            int minX = firstCoord.X;
            int maxX = firstCoord.X;
            int minY = firstCoord.Y;
            int maxY = firstCoord.Y;
            var coordSet = new HashSet<Vector2I>();
            foreach (Vector2I coord in targetCoords)
            {
                minX = Math.Min(minX, coord.X);
                maxX = Math.Max(maxX, coord.X);
                minY = Math.Min(minY, coord.Y);
                maxY = Math.Max(maxY, coord.Y);
                coordSet.Add(coord);
            }
            if (maxX - minX != 1 || maxY - minY != 1)
            {
                return false;
            }
            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (!coordSet.Contains(new Vector2I(x, y)))
                    {
                        return false;
                    }
                }
            }
            return true;
        }
        if (footprintPattern == CombatCastFootprintPattern.Unordered)
        {
            return targetCoords != null && targetCoords.Count > 0;
        }
        return false;
    }

    internal int _get_unit_skill_level(BattleUnitState unit_state, StringName skill_id)
    {
        if (unit_state == null || StringNameIsEmpty(skill_id))
        {
            return 0;
        }
        if (
            unit_state.unit_id == _scopedAutoCastUnitId
            && skill_id == _scopedAutoCastSkillId
            && _scopedAutoCastSkillLevel > 0
        )
        {
            return _scopedAutoCastSkillLevel;
        }
        if (
            unit_state.unit_id == _scopedCommandSkillUnitId
            && skill_id == _scopedCommandSkillId
            && _scopedCommandSkillLevel > 0
        )
        {
            return _scopedCommandSkillLevel;
        }
        if (unit_state.HasKnownSkillLevelTyped(skill_id))
        {
            return unit_state.GetKnownSkillLevelTyped(skill_id);
        }
        if (_runtime != null)
        {
            SkillDefinition skillDefinition = Runtime?.GetSkillDefinitionTyped(skill_id);
            if (
                skillDefinition != null
                && skillDefinition.MaxLevel == 0
                && StringNameIsEmpty(skillDefinition.DynamicMaxLevelStatId)
            )
            {
                return 0;
            }
        }
        return unit_state.KnowsActiveSkill(skill_id) ? 1 : 0;
    }

}
