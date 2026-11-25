using System;
using Godot;

/// <summary>
/// Whitelist bridge for battle AI to obtain sanitized board views and detached CoW branches
/// without exposing raw BattleState access across scripts/systems/battle/ai/.
/// </summary>
internal static class BattleAiSanitizedBridge
{
    internal static SanitizedBattleView CreateSanitizedView(
        BattleState source,
        BattleGridService grid,
        BattleUnitState observer
    ) => BattleObservationRules.CreateSanitizedView(source, grid, observer);

    internal static SanitizedBattleView WrapUncheckedForFallback(
        BattleState source,
        BattleUnitState observer
    )
    {
        if (source == null)
            return default;
        return SanitizedBattleView.FromSanitizedState(
            source,
            observer?.unit_id ?? new StringName(""),
            observer?.faction_id ?? new StringName(""),
            Array.Empty<BattleObservationClue>(),
            isDetachedObservedCopy: source.HasPreviewBacking
        );
    }

    // Transitional internal helper for BattleAiContext / BattleAiQueryService /
    // BattleAiScoreContextAdapter until T1.3 sweeps remaining AI files and enables MAGICARCH004.
    internal static BattleState UnwrapState(SanitizedBattleView view) =>
        view.IsValid ? view.UnsafeUnwrapForSanitizedBridge() : null;

    internal static BattleUnitState GetActorUnit(SanitizedBattleView view)
    {
        BattleState state = UnwrapState(view);
        if (state == null || IsEmpty(view.ObserverUnitId))
            return null;
        return state.TryResolveUnitReadOnly(view.ObserverUnitId, out BattleUnitState actor)
            ? actor
            : null;
    }

    internal static bool TryGetUnit(
        SanitizedBattleView view,
        StringName unitId,
        out BattleUnitState unit
    )
    {
        unit = null;
        BattleState state = UnwrapState(view);
        if (state == null || IsEmpty(unitId))
            return false;
        return state.TryResolveUnitReadOnly(unitId, out unit) && unit != null;
    }

    internal static System.Collections.Generic.IReadOnlyList<BattleUnitState> GetUnitsReadOnly(
        SanitizedBattleView view
    )
    {
        BattleState state = UnwrapState(view);
        if (state == null)
            return Array.Empty<BattleUnitState>();
        if (!state.HasPreviewBacking)
            return state.GetUnitsTyped();
        var units = new System.Collections.Generic.List<BattleUnitState>(state.UnitCount);
        foreach (BattleUnitState unit in state.EnumerateUnitsReadOnly())
        {
            if (unit != null)
                units.Add(unit);
        }
        return units;
    }

    internal static (SanitizedBattleView BranchView, BattleUnitState Actor) CreateDetachedBranch(
        SanitizedBattleView view,
        params BattleUnitState[] requiredUnits
    )
    {
        BattleState sanitizedState = UnwrapState(view);
        if (sanitizedState == null)
            return (default, null);
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(
            sanitizedState,
            requiredUnits
        );
        SanitizedBattleView branchView = SanitizedBattleView.FromSanitizedState(
            detached.State,
            view.ObserverUnitId,
            view.ObserverFactionId,
            view.ObservationClues,
            isDetachedObservedCopy: true
        );
        BattleUnitState actor = !IsEmpty(view.ObserverUnitId)
            ? detached.GetUnit(view.ObserverUnitId)
            : null;
        return (branchView, actor);
    }

    internal static BattleSkillAvailabilityQuery BuildSkillAvailabilityQuery(
        SanitizedBattleView view,
        BattleUnitState user,
        BattleSkillAvailabilityConsumer consumer,
        bool includeKnownSkills = true,
        bool includeEquipmentSkills = false,
        bool includeScopedAutoCast = false,
        bool includeTemporarySkills = true
    ) =>
        new()
        {
            User = user,
            Consumer = consumer,
            IncludeKnownSkills = includeKnownSkills,
            IncludeEquipmentSkills = includeEquipmentSkills,
            IncludeScopedAutoCast = includeScopedAutoCast,
            IncludeTemporarySkills = includeTemporarySkills,
            WorldStep = view.WorldStep,
            BattleState = UnwrapState(view),
        };

    internal static BattleObjectiveProgressSnapshot CaptureObjectiveProgress(
        SanitizedBattleView view
    ) => view.IsValid ? view.ObjectiveProgress : BattleObjectiveProgressSnapshot.Empty;

    private static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());
}
