using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Whitelist bridge for non-ScoreService battle AI evaluators, policies, assemblers,
/// runtime action plans, and state resolution taking SanitizedBattleView.
/// Also hosts partial-class BattleState forwarding overloads for external/test callers.
/// </summary>
internal static class BattleAiSanitizedEvalBridge
{
    internal static SanitizedBattleView ResolveSanitizedView(BattleAiContext context)
    {
        if (context == null)
            return default;
        return context.SanitizedView.IsValid
            ? context.SanitizedView
            : ((IBattleAiScoreContext)context).SanitizedView;
    }

    internal static SanitizedBattleView CreateSanitizedViewForTemporaryPreparation(
        BattleAiContext context
    )
    {
        if (context == null)
            return default;
        return context.SanitizedView.IsValid
            ? context.SanitizedView
            : BattleAiSanitizedBridge.CreateSanitizedView(
                context.state,
                context.grid_service,
                context.unit_state
            );
    }

    internal static bool HasDetachedPreviewSupport(BattleAiContext context) =>
        context != null
        && (context.PreviewPort != null || context.detached_preview_command_callback != null);

    internal static BattleUnitState GetUnit(SanitizedBattleView view, StringName unitId) =>
        BattleAiSanitizedBridge.TryGetUnit(view, unitId, out BattleUnitState unit) ? unit : null;

    internal static bool TryGetUnit(
        SanitizedBattleView view,
        StringName unitId,
        out BattleUnitState unit
    ) => BattleAiSanitizedBridge.TryGetUnit(view, unitId, out unit);

    internal static IReadOnlyList<BattleUnitState> GetUnits(SanitizedBattleView view) =>
        BattleAiSanitizedBridge.GetUnitsReadOnly(view);

    internal static bool IsInside(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I coord
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null && grid.IsInside(state, coord);
    }

    internal static bool CanGrappleAscent(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        Vector2I landingCoord,
        CombatEffectDefinition effect
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && grid.CanGrappleAscent(state, actor, landingCoord, effect);
    }

    internal static int GetCellCurrentHeight(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I coord,
        int fallback
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? (grid.GetCellState(state, coord)?.current_height ?? fallback)
            : fallback;
    }

    internal static List<Vector2I> GetAreaCoords(
        SanitizedBattleView view,
        BattleGridService grid,
        Vector2I origin,
        StringName areaPattern,
        int areaValue,
        Vector2I direction
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? grid.GetAreaCoords(state, origin, areaPattern, areaValue, direction)
            : new List<Vector2I>();
    }

    internal static IReadOnlyList<BattleEquipmentMeleeOptionSnapshot> QueryEquipmentMeleeOptions(
        BattleUnitState unit,
        SanitizedBattleView view,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            ? BattleEquipmentMeleeOptionRules.Query(unit, state, bindings)
            : Array.Empty<BattleEquipmentMeleeOptionSnapshot>();
    }

    internal static IReadOnlyList<BattleHuntCaptureQuote> GetHuntCaptureOptions(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        BattleUnitState target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? BattleEquipmentHuntRules.GetCaptureOptions(state, grid, actor, target)
            : Array.Empty<BattleHuntCaptureQuote>();
    }

    internal static bool TryGetSideStepOpportunity(
        SanitizedBattleView view,
        BattleUnitState actor,
        StringName skillId,
        out BattleMovementFollowupToken token
    )
    {
        token = null;
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && BattleEquipmentMovementFollowupRules.TryGetSideStepOpportunity(
                state,
                actor,
                skillId,
                out token
            );
    }

    internal static bool CanTarget(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        BattleUnitState target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && grid != null
            && BattleObservationRules.CanTarget(state, grid, actor, target);
    }

    internal static BattleObservationResult ResolveObservationForFaction(
        SanitizedBattleView view,
        BattleGridService grid,
        StringName factionId,
        BattleUnitState target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? BattleObservationRules.ResolveForFaction(state, grid, factionId, target)
            : default;
    }

    internal static bool TryGetPreparedMovement(
        SanitizedBattleView view,
        BattleUnitState actor,
        out BattlePreparedMovementPreparation preparation
    )
    {
        preparation = default;
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            && BattlePreparedMovementRules.TryGetPreparation(state, actor, out preparation);
    }

    internal static IEnumerable<BattleCommand> GetPreparedMovementCandidates(
        SanitizedBattleView view,
        BattleUnitState actor
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            ? BattlePreparedMovementRules.Candidates(state, actor)
            : Array.Empty<BattleCommand>();
    }

    internal static IEnumerable<BattleCommand> GetBonusStepCandidates(
        SanitizedBattleView view,
        BattleUnitState actor
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            ? BattleBonusStepRules.Candidates(state, actor)
            : Array.Empty<BattleCommand>();
    }

    internal static IReadOnlyList<Vector2I> CollectAirbornePullLegalDestinations(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        BattleUnitState target,
        CombatEffectDefinition effect
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && grid != null
            ? BattleAirbornePullRules.CollectLegalDestinations(state, grid, actor, target, effect)
            : Array.Empty<Vector2I>();
    }

    internal static BattleDirectionalPiercingPlan BuildDirectionalPiercingPlan(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        SkillDefinition skillDefinition,
        Vector2I selectedCoord,
        int effectiveRange
    ) =>
        BattleDirectionalPiercingRules.BuildPlan(
            BattleAiSanitizedBridge.UnwrapState(view),
            grid,
            actor,
            skillDefinition,
            selectedCoord,
            effectiveRange
        );

    internal static BattleControlZoneOccupancyKind ResolveControlZoneOccupancy(
        SanitizedBattleView view,
        BattleControlZoneRuntimeState zone
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null
            ? BattleControlObjectiveRules.ResolveOccupancy(state, zone)
            : BattleControlZoneOccupancyKind.Neutral;
    }

    internal static BattleSkillAvailabilityQuery BuildSkillAvailabilityQuery(
        SanitizedBattleView view,
        BattleUnitState user,
        BattleSkillAvailabilityConsumer consumer,
        bool includeKnownSkills,
        bool includeEquipmentSkills,
        bool includeScopedAutoCast,
        int worldStep
    ) =>
        new()
        {
            User = user,
            Consumer = consumer,
            IncludeKnownSkills = includeKnownSkills,
            IncludeEquipmentSkills = includeEquipmentSkills,
            IncludeScopedAutoCast = includeScopedAutoCast,
            WorldStep = worldStep,
            BattleState = BattleAiSanitizedBridge.UnwrapState(view),
        };
}

internal static partial class BattleAiBonusStepPolicy
{
    internal static BattleCommand Choose(
        BattleState state,
        BattleUnitState actor,
        Func<BattleCommand, BattlePreview> preview
    ) => Choose(BattleAiSanitizedBridge.WrapUncheckedForFallback(state, actor), actor, preview);
}

internal sealed partial class BattleAiRuntimeActionPlan
{
    public void SetSource(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        BattleState battleState = null,
        int worldStep = -1
    ) =>
        SetSource(
            unitState,
            brain,
            skillCatalog,
            skillDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView: null
        );

    internal void SetSource(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        BattleState battleState,
        int worldStep,
        BattleSkillAvailabilityView availabilityView
    ) =>
        SetSource(
            unitState,
            brain,
            skillCatalog,
            skillDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView
        );

    public bool IsStaleFor(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        BattleState battleState = null,
        int worldStep = -1
    ) =>
        IsStaleFor(
            unitState,
            brain,
            skillCatalog,
            skillDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView: null
        );

    internal bool IsStaleFor(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        BattleState battleState,
        int worldStep,
        BattleSkillAvailabilityView availabilityView
    ) =>
        IsStaleFor(
            unitState,
            brain,
            skillCatalog,
            skillDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView
        );

    public static string BuildFingerprint(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        BattleState battleState = null,
        int worldStep = -1
    ) =>
        BuildFingerprint(
            unitState,
            brain,
            skillCatalog,
            skillDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView: null
        );

    internal static string BuildFingerprint(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        BattleState battleState,
        int worldStep,
        BattleSkillAvailabilityView availabilityView
    ) =>
        BuildFingerprint(
            unitState,
            brain,
            skillCatalog,
            skillDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView
        );
}

internal sealed partial class BattleAiActionAssembler
{
    public BattleAiRuntimeActionPlan BuildUnitActionPlan(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        BattleState battleState = null,
        int worldStep = -1
    ) =>
        BuildUnitActionPlan(
            unitState,
            brain,
            skillDefinitions,
            skillCatalog,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView: null
        );

    internal BattleAiRuntimeActionPlan BuildUnitActionPlan(
        BattleUnitState unitState,
        EnemyAiBrainDefinition brain,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        BattleState battleState,
        int worldStep,
        BattleSkillAvailabilityView availabilityView
    ) =>
        BuildUnitActionPlan(
            unitState,
            brain,
            skillDefinitions,
            skillCatalog,
            equipmentAbilityBindings,
            itemDefinitions,
            BattleAiSanitizedBridge.WrapUncheckedForFallback(battleState, unitState),
            worldStep,
            availabilityView
        );
}
