using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Whitelist rule forwarding helpers taking SanitizedBattleView.
/// </summary>
internal static class BattleAiSanitizedRulesBridge
{
    internal static BattlePreparedSpellOptionSnapshot QueryPreparedSpell(
        SanitizedBattleView view,
        BattleUnitState unit,
        BattleEquipmentSpellCast cast,
        int normalMpCost
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            ? BattlePreparedSpellRules.Query(state, unit, cast, normalMpCost)
            : BattlePreparedSpellOptionSnapshot.None;
    }

    internal static bool TryPrepareTemporarySkill(
        SanitizedBattleView view,
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        out BattleTemporarySkillGrant grant,
        bool commitAllowance = false
    )
    {
        grant = null;
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        if (state == null)
            return false;
        return BattleTemporarySkillRules.TryPrepare(
            unit,
            entry,
            bindings,
            view.CurrentTu,
            out grant,
            state,
            view.WorldStep,
            commitAllowance
        );
    }

    internal static bool IsSmokeCell(SanitizedBattleView view, Vector2I cell)
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && BattleObservationRules.IsSmokeCell(state, cell);
    }

    internal static bool IsSmokeCellForObserver(
        SanitizedBattleView view,
        Vector2I cell,
        BattleUnitState observer
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && BattleObservationRules.IsSmokeCellForObserver(state, cell, observer);
    }

    internal static BattleIlluminationKind GetIllumination(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I cell
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? BattleObservationRules.GetIllumination(state, grid, cell)
            : BattleIlluminationKind.Unknown;
    }

    internal static bool HasVisualAttackDisadvantage(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState attacker,
        BattleUnitState target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleObservationRules.HasVisualAttackDisadvantage(state, grid, attacker, target);
    }

    internal static bool CanFactionObserveCell(
        SanitizedBattleView view,
        BattleGridService grid,
        StringName faction,
        Vector2I cell
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleObservationRules.CanFactionObserveCell(state, grid, faction, cell);
    }

    internal static bool HasClearCellPath(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I from,
        Vector2I to,
        bool blockBarriers = false
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleObservationRules.HasClearCellPath(state, grid, from, to, blockBarriers);
    }

    internal static bool HasUnitBoundaryBarrier(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState unitState,
        Vector2I fromCoord,
        Vector2I toCoord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(
                state,
                grid,
                unitState,
                fromCoord,
                toCoord
            );
    }

    internal static bool HasActiveBarrierBoundaryBetween(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I fromCoord,
        Vector2I toCoord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleBarrierBoundaryRules.HasActiveBarrierBoundaryBetween(
                state,
                grid,
                fromCoord,
                toCoord
            );
    }

    internal static bool BlocksProjectedEffectBetween(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I from,
        Vector2I to,
        IEnumerable<StringName> categories
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(
                state,
                grid,
                from,
                to,
                categories
            );
    }

    internal static bool HasClearTargetLine(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitReadView source,
        BattleUnitReadView target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleSkillLineOfSightRules.HasClearTargetLine(state, grid, source, target);
    }

    internal static bool HasClearLineFromCellToUnit(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitReadView source,
        Vector2I from,
        BattleUnitReadView target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleSkillLineOfSightRules.HasClearLineFromCellToUnit(
                state,
                grid,
                source,
                from,
                target
            );
    }

    internal static IReadOnlyList<BattleSkillLineOfSightRay> EnumerateClearTargetLines(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitReadView source,
        BattleUnitReadView target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, source, target)
            : Array.Empty<BattleSkillLineOfSightRay>();
    }

    internal static DamageResolutionContext WithSanitizedBattleState(
        DamageResolutionContext damageContext,
        SanitizedBattleView view
    )
    {
        DamageResolutionContext resolved = damageContext ?? DamageResolutionContext.Empty();
        return resolved.WithBattleState(BattleAiSanitizedBridge.UnwrapState(view));
    }

    internal static BattleDamagePreviewWorkingSet CreateDamagePreviewWorkingSet(
        SanitizedBattleView view,
        BattleUnitState source,
        BattleUnitState target,
        BattleRootDamageCommandState rootDamageState = null
    ) =>
        BattleDamagePreviewWorkingSet.CreateDetached(
            source,
            target,
            BattleAiSanitizedBridge.UnwrapState(view),
            rootDamageState
        );

    internal static BattleDamagePreviewResult PreviewDamageEffect(
        BattleDamageResolver resolver,
        SanitizedBattleView view,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext,
        BattleDamagePreviewRollMode rollMode = BattleDamagePreviewRollMode.Average,
        BattleDamagePreviewSaveMode saveMode = BattleDamagePreviewSaveMode.Expected
    )
    {
        if (resolver == null)
            return BattleDamagePreviewResult.Empty();
        return resolver.PreviewDamageEffectTyped(
            sourceUnit,
            targetUnit,
            effectDefinition,
            WithSanitizedBattleState(damageContext, view),
            rollMode,
            saveMode
        );
    }
}
