using System;
using System.Collections.Generic;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

internal sealed partial class BattleSkillTargetValidationService
{
    private GStringNameArray CollectNearbyUnitTargetIds(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        bool requireAp,
        int skillLevel
    )
    {
        var result = new GStringNameArray();
        BattleState state = Runtime?.GetState();
        BattleGridService grid = Runtime?.GetGridService();
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (state == null || grid == null || activeUnit == null || combatProfile == null)
            return result;

        IReadOnlyList<CombatEffectDefinition> effects = Runtime.GetSkillResolutionRules()
            .CollectUnitSkillEffectDefinitions(skillDefinition, castVariant, activeUnit);
        var candidates = new List<BattleUnitState>();
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
        {
            if (
                candidate == null
                || !_can_skill_target_unit(
                    activeUnit,
                    candidate,
                    skillDefinition,
                    requireAp,
                    castVariant
                )
                || !IsNearbyUnitLineAndBarrierEligible(
                    activeUnit,
                    candidate,
                    skillDefinition,
                    castVariant,
                    effects
                )
            )
            {
                continue;
            }
            candidates.Add(candidate);
        }
        candidates.Sort(
            (left, right) =>
            {
                int distanceCompare = grid.GetDistanceBetweenUnits(activeUnit, left)
                    .CompareTo(grid.GetDistanceBetweenUnits(activeUnit, right));
                return distanceCompare != 0
                    ? distanceCompare
                    : string.CompareOrdinal(left.unit_id.ToString(), right.unit_id.ToString());
            }
        );
        int maxTargetCount = Math.Max(
            combatProfile.GetEffectiveMaxTargetCount(skillLevel),
            1
        );
        for (int index = 0; index < candidates.Count && index < maxTargetCount; index++)
            result.Add(candidates[index].unit_id);
        return result;
    }

    private GStringNameArray CollectNearbyUnitTargetIds(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        bool requireAp,
        int skillLevel
    )
    {
        var result = new GStringNameArray();
        BattleState state = Runtime?.GetState();
        BattleGridService grid = Runtime?.GetGridService();
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (state == null || grid == null || !activeUnit.IsValid || combatProfile == null)
            return result;

        IReadOnlyList<CombatEffectDefinition> effects = Runtime.GetSkillResolutionRules()
            .CollectUnitSkillEffectDefinitions(skillDefinition, castVariant, activeUnit);
        var candidates = new List<BattleUnitReadView>();
        foreach (BattleUnitState candidateState in state.GetUnitsTyped())
        {
            BattleUnitReadView candidate = new(candidateState);
            if (
                !candidate.IsValid
                || !_can_skill_target_unit(
                    activeUnit,
                    candidate,
                    skillDefinition,
                    requireAp,
                    castVariant
                )
                || !IsNearbyUnitLineAndBarrierEligible(
                    activeUnit,
                    candidate,
                    skillDefinition,
                    castVariant,
                    effects
                )
            )
            {
                continue;
            }
            candidates.Add(candidate);
        }
        candidates.Sort(
            (left, right) =>
            {
                int distanceCompare = grid.GetDistanceBetweenUnits(activeUnit, left)
                    .CompareTo(grid.GetDistanceBetweenUnits(activeUnit, right));
                return distanceCompare != 0
                    ? distanceCompare
                    : string.CompareOrdinal(left.UnitId.ToString(), right.UnitId.ToString());
            }
        );
        int maxTargetCount = Math.Max(
            combatProfile.GetEffectiveMaxTargetCount(skillLevel),
            1
        );
        for (int index = 0; index < candidates.Count && index < maxTargetCount; index++)
            result.Add(candidates[index].UnitId);
        return result;
    }

    private bool IsNearbyUnitLineAndBarrierEligible(
        BattleUnitState source,
        BattleUnitState target,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IReadOnlyList<CombatEffectDefinition> effects
    ) => IsNearbyUnitLineAndBarrierEligible(
        new BattleUnitReadView(source),
        new BattleUnitReadView(target),
        skillDefinition,
        castVariant,
        effects
    );

    private bool IsNearbyUnitLineAndBarrierEligible(
        BattleUnitReadView source,
        BattleUnitReadView target,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        BattleState state = Runtime?.GetState();
        BattleGridService grid = Runtime?.GetGridService();
        if (combatProfile == null || state == null || grid == null)
            return false;
        if (
            combatProfile.RequiresLos
            && !BattleSkillLineOfSightRules.HasClearTargetLine(state, grid, source, target)
        )
        {
            return false;
        }
        BattleBarrierInteractionResult barrier = Runtime.GetLayeredBarrierService()
            ?.PreviewSkillBarrierInteractionResult(
                source,
                target,
                skillDefinition,
                effects,
                castVariantDefinition: castVariant
            ) ?? new BattleBarrierInteractionResult(false, false);
        return !barrier.Blocked;
    }
}
