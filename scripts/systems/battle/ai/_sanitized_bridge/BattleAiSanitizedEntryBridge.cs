using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

/// <summary>
/// Whitelist entry bridge for battle AI entry/context/query/adapter types.
/// Keeps all BattleState-typed storage, compatibility overloads, and fallback lookups
/// isolated inside scripts/systems/battle/ai/_sanitized_bridge/ so the main AI entry
/// files have zero BattleState references under MAGICARCH004.
/// </summary>
internal static class BattleAiSanitizedEntryBridge
{
    internal static bool EnsureSanitizedViewBound(BattleAiContext context)
    {
        if (context == null || context.grid_service == null)
            return false;

        if (!context.SanitizedView.IsValid)
        {
            if (context.state == null || context.unit_state == null)
                return false;

            SanitizedBattleView sanitizedView = BattleAiSanitizedBridge.CreateSanitizedView(
                context.state,
                context.grid_service,
                context.unit_state
            );
            if (sanitizedView.IsValid)
                context.BindSanitizedView(sanitizedView);
        }

        return context.state != null && context.unit_state != null;
    }

    internal static bool CanTargetUnit(
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState observer,
        BattleUnitState target
    )
    {
        BattleState state = BattleAiSanitizedBridge.UnwrapState(view);
        return state != null && BattleObservationRules.CanTarget(state, grid, observer, target);
    }
}

internal readonly struct BattleAiSkillAvailabilityCacheKey
    : IEquatable<BattleAiSkillAvailabilityCacheKey>
{
    internal readonly BattleUnitState User;
    internal readonly BattleState BattleState;
    internal readonly BattleSkillAvailabilityConsumer Consumer;
    internal readonly bool IncludeKnownSkills;
    internal readonly bool IncludeEquipmentSkills;
    internal readonly bool IncludeScopedAutoCast;
    internal readonly bool IncludeTemporarySkills;
    internal readonly int WorldStep;
    internal readonly long StateStamp;

    internal BattleAiSkillAvailabilityCacheKey(BattleSkillAvailabilityQuery query)
    {
        User = query?.User;
        BattleState = query?.BattleState;
        Consumer = NormalizeConsumer(query?.Consumer ?? BattleSkillAvailabilityConsumer.AiScoring);
        IncludeKnownSkills = query?.IncludeKnownSkills ?? true;
        IncludeEquipmentSkills = query?.IncludeEquipmentSkills ?? false;
        IncludeScopedAutoCast = query?.IncludeScopedAutoCast ?? false;
        IncludeTemporarySkills = query?.IncludeTemporarySkills ?? true;
        WorldStep = query?.WorldStep ?? -1;
        StateStamp = ComputeStateStamp(User, BattleState);
    }

    internal static BattleSkillAvailabilityConsumer NormalizeConsumer(
        BattleSkillAvailabilityConsumer consumer
    ) =>
        consumer == BattleSkillAvailabilityConsumer.AiPlanning
            ? BattleSkillAvailabilityConsumer.AiScoring
            : consumer;

    public bool Equals(BattleAiSkillAvailabilityCacheKey other) =>
        ReferenceEquals(User, other.User)
        && ReferenceEquals(BattleState, other.BattleState)
        && Consumer == other.Consumer
        && IncludeKnownSkills == other.IncludeKnownSkills
        && IncludeEquipmentSkills == other.IncludeEquipmentSkills
        && IncludeScopedAutoCast == other.IncludeScopedAutoCast
        && IncludeTemporarySkills == other.IncludeTemporarySkills
        && WorldStep == other.WorldStep
        && StateStamp == other.StateStamp;

    public override bool Equals(object obj) =>
        obj is BattleAiSkillAvailabilityCacheKey other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(RuntimeHelpers.GetHashCode(User));
        hash.Add(RuntimeHelpers.GetHashCode(BattleState));
        hash.Add((int)Consumer);
        hash.Add(IncludeKnownSkills);
        hash.Add(IncludeEquipmentSkills);
        hash.Add(IncludeScopedAutoCast);
        hash.Add(IncludeTemporarySkills);
        hash.Add(WorldStep);
        hash.Add(StateStamp);
        return hash.ToHashCode();
    }

    private static long ComputeStateStamp(BattleUnitState user, BattleState battleState)
    {
        unchecked
        {
            long hash = 1469598103934665603L;
            if (user != null)
            {
                hash = (hash ^ user.GetCurrentAp()) * 1099511628211L;
                hash = (hash ^ user.GetCurrentMp()) * 1099511628211L;
                hash = (hash ^ user.GetCurrentStamina()) * 1099511628211L;
                hash = (hash ^ user.GetCurrentAura()) * 1099511628211L;
                hash = (hash ^ user.GetCurrentHp()) * 1099511628211L;
                BattleKnownActiveSkillReadView knownSkills = user.GetKnownActiveSkillsViewTyped();
                hash = (hash ^ knownSkills.Count) * 1099511628211L;
                foreach (StringName skillId in knownSkills)
                {
                    hash = (hash ^ (skillId?.GetHashCode() ?? 0)) * 1099511628211L;
                    hash = (hash ^ user.GetKnownSkillLevelTyped(skillId)) * 1099511628211L;
                }
                IReadOnlyList<BattleTemporarySkillGrant> grants = user.TemporarySkills.Grants;
                hash = (hash ^ grants.Count) * 1099511628211L;
                for (int i = 0; i < grants.Count; i++)
                {
                    BattleTemporarySkillGrant grant = grants[i];
                    hash = (hash ^ (grant.GrantId?.GetHashCode() ?? 0)) * 1099511628211L;
                    hash = (hash ^ grant.RemainingUses) * 1099511628211L;
                    hash = (hash ^ grant.SkillLevel) * 1099511628211L;
                }
                hash = (hash ^ user.TemporarySkills.Observations.Count) * 1099511628211L;
                hash = (hash ^ user.GetEquipmentAbilitySourcesReadViewTyped().Count) * 1099511628211L;
            }
            if (battleState != null)
            {
                hash = (hash ^ (battleState.timeline?.current_tu ?? 0)) * 1099511628211L;
                hash = (hash ^ battleState.MovementGeometryRevision) * 1099511628211L;
            }
            return hash;
        }
    }
}

public partial class BattleAiContext
{
    public BattleState state { get; set; }
    internal Func<BattleState, BattleCommand, BattlePreview> detached_preview_command_callback { get; set; }

    internal SanitizedBattleView ResolveEffectiveSanitizedView() =>
        SanitizedView.IsValid
            ? SanitizedView
            : (state != null ? BattleAiSanitizedBridge.WrapUncheckedForFallback(state, unit_state) : default);

    private void SyncRawStateFromSanitizedView(SanitizedBattleView view)
    {
        BattleState sanitizedState = BattleAiSanitizedBridge.UnwrapState(view);
        if (sanitizedState != null)
        {
            state = sanitizedState;
            BattleUnitState sanitizedActor = BattleAiSanitizedBridge.GetActorUnit(view);
            if (sanitizedActor != null)
                unit_state = sanitizedActor;
        }
    }

    internal void ResetForDecision(
        BattleState battleState,
        BattleUnitState actorUnitState,
        BattleGridService battleGridService,
        BattleAiRuntimeActionPlan actionPlan,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        bool traceEnabled,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        StringName basicAttackSkillId = default
    )
    {
        state = battleState;
        ResetForDecisionCore(
            actorUnitState,
            battleGridService,
            actionPlan,
            skillDefinitions,
            traceEnabled,
            skillCatalog,
            barrierProfileDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            basicAttackSkillId
        );
    }

    private void ClearRawStateOnly()
    {
        state = null;
    }

    private void ClearRawStateBindings()
    {
        state = null;
        detached_preview_command_callback = null;
    }

    private bool HasRawStateBindings() =>
        state != null || detached_preview_command_callback != null;

    private bool TryGetMoveCostFromRawState(
        BattleUnitState targetUnitState,
        Vector2I targetCoord,
        out int moveCost
    )
    {
        if (grid_service != null && state != null)
        {
            moveCost = grid_service.GetUnitMoveCost(state, targetUnitState, targetCoord);
            return true;
        }
        moveCost = 1;
        return false;
    }

    private BattlePreview TryInvokeDetachedPreviewCallback(
        SanitizedBattleView detachedBranch,
        BattleCommand command
    )
    {
        if (detached_preview_command_callback == null)
            return null;

        BattleState detachedState = BattleAiSanitizedBridge.UnwrapState(detachedBranch);
        return detachedState != null
            ? detached_preview_command_callback.Invoke(detachedState, command)
            : null;
    }

    private BattlePreparedSpellOptionSnapshot QueryPreparedSpellOption(
        BattleUnitState actor,
        BattleEquipmentSpellCast cast,
        int normalMpCost
    ) => BattlePreparedSpellRules.Query(state, actor, cast, normalMpCost);

    private BattleSkillAvailabilityQuery BuildActorSkillAvailabilityQuery(
        BattleSkillAvailabilityConsumer consumer,
        bool includeKnownSkills,
        bool includeEquipmentSkills,
        bool includeScopedAutoCast,
        bool includeTemporarySkills
    ) =>
        new()
        {
            User = unit_state,
            Consumer = consumer,
            IncludeKnownSkills = includeKnownSkills,
            IncludeEquipmentSkills = includeEquipmentSkills,
            IncludeScopedAutoCast = includeScopedAutoCast,
            IncludeTemporarySkills = includeTemporarySkills,
            WorldStep = state?.GetEnvironmentSnapshot()?.WorldStep ?? -1,
            BattleState = state,
        };
}

internal sealed partial class BattleAiQueryService
{
    private BattleState _state;

    private void SyncRawStateFromSanitizedView(SanitizedBattleView sanitizedView)
    {
        _state = BattleAiSanitizedBridge.UnwrapState(sanitizedView);
    }

    private void ClearRawStateBinding()
    {
        _state = null;
    }

    private bool HasRawStateBinding() => _state != null;

    internal void Setup(
        BattleState state,
        BattleGridService gridService,
        StringName actorUnitId,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        Func<
            BattleAiQueryService,
            StringName,
            string,
            StringName,
            BattleCommand,
            BattlePreview,
            IReadOnlyDictionary<string, object>,
            BattleAiScoreInput
        > actionScoreInputCallback,
        BattleMovementQueryService movementQueryService,
        Func<StringName, bool> movementBlockedCallback = null,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null
    )
    {
        _state = state;
        SetupCore(
            default,
            gridService,
            actorUnitId,
            skillDefinitions,
            actionScoreInputCallback,
            movementQueryService,
            movementBlockedCallback,
            skillCatalog,
            equipmentAbilityBindings,
            itemDefinitions
        );
    }

    internal void SetupReadOnly(
        BattleState state,
        BattleGridService gridService,
        StringName actorUnitId,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null
    )
    {
        Setup(
            state,
            gridService,
            actorUnitId,
            skillDefinitions,
            null,
            null,
            null,
            skillCatalog,
            equipmentAbilityBindings,
            itemDefinitions
        );
    }

    private bool TryGetVisibleUnit(StringName normalizedUnitId, out BattleUnitState unitState)
    {
        if (!TryGetUnit(_state, normalizedUnitId, out unitState))
            return false;

        if (
            !_sanitizedView.IsValid
            && normalizedUnitId != _actorUnitId
            && !BattleObservationRules.CanTarget(
                _state,
                _gridService,
                _state.GetUnit(_actorUnitId),
                unitState
            )
        )
        {
            unitState = null;
            return false;
        }
        return true;
    }

    private bool TryGetSortedUnitIds(out List<StringName> sortedIds)
    {
        if (_state == null)
        {
            sortedIds = null;
            return false;
        }
        sortedIds = _state.GetUnitIdsTyped(sorted: true);
        return true;
    }

    private Vector2I GetRawMapSizeFallback() =>
        _state != null ? _state.map_size : Vector2I.Zero;

    private BattleObjectiveProgressSnapshot CaptureRawObjectiveProgressFallback() =>
        BattleObjectiveProgressSnapshot.Capture(_state);

    private BattleUnitState GetLiveUnit(StringName unitId)
    {
        if (_state == null)
            return null;
        StringName normalized = ProgressionDataUtils.to_string_name(unitId);
        return TryGetUnit(_state, normalized, out BattleUnitState unitState) ? unitState : null;
    }

    private BattleSkillAvailabilityQuery BuildActorAvailabilityQuery(BattleUnitState actor) =>
        new()
        {
            User = actor,
            Consumer = BattleSkillAvailabilityConsumer.AiScoring,
            IncludeKnownSkills = true,
            IncludeEquipmentSkills = true,
            IncludeScopedAutoCast = false,
            WorldStep = _state?.GetEnvironmentSnapshot()?.WorldStep ?? -1,
            BattleState = _state,
        };

    private static bool TryGetUnit(
        BattleState state,
        StringName unitId,
        out BattleUnitState unitState
    )
    {
        unitState = null;
        StringName normalized = ProgressionDataUtils.to_string_name(unitId);
        if (state == null || IsEmpty(normalized))
            return false;
        return state.TryGetUnitTyped(normalized, out unitState);
    }
}

internal sealed partial class BattleAiScoreContextAdapter
{
    private BattleState _state;

    private SanitizedBattleView ResolveEffectiveSanitizedView() =>
        _sanitizedView.IsValid
            ? _sanitizedView
            : (_state != null ? BattleAiSanitizedBridge.WrapUncheckedForFallback(_state, _unitState) : default);

    private bool HasRawStateBinding() => _state != null;

    private void SyncRawStateFromSanitizedView(SanitizedBattleView sanitizedView)
    {
        _state = BattleAiSanitizedBridge.UnwrapState(sanitizedView);
    }

    private void ClearRawStateBinding()
    {
        _state = null;
    }

    internal void Setup(
        BattleAiScoreService scoreService,
        BattleState battleState,
        BattleUnitState actorUnitState,
        BattleGridService battleGridService,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = null,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions = null,
        Func<
            BattleUnitState,
            SkillDefinition,
            BattleSkillCastBlockReasonKind
        > skillCastBlockReasonCallback = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        StringName basicAttackSkillId = default,
        Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> projectedSkillTargetAllowedCallback = null,
        BattleMovementQueryService movementQueryService = null
    )
    {
        ClearRuntimeBindings();

        if (scoreService == null)
        {
            Fail("BattleAiScoreContextAdapter requires BattleAiScoreService.");
            return;
        }
        if (battleState == null)
        {
            Fail("BattleAiScoreContextAdapter requires non-null battle_state.");
            return;
        }
        if (actorUnitState == null)
        {
            Fail("BattleAiScoreContextAdapter requires non-null actor_unit_state.");
            return;
        }
        if (battleGridService == null)
        {
            Fail("BattleAiScoreContextAdapter requires non-null battle_grid_service.");
            return;
        }

        StringName actorId = ProgressionDataUtils.to_string_name(actorUnitState.unit_id);
        if (IsEmpty(actorId) || !battleState.ContainsUnit(actorId))
        {
            Fail(
                $"BattleAiScoreContextAdapter actor_unit_state.unit_id {actorId} not present in battle state."
            );
            return;
        }

        _state = battleState;
        ApplySetupBindings(
            scoreService,
            default,
            actorUnitState,
            battleGridService,
            skillCatalog,
            skillDefinitions,
            barrierProfileDefinitions,
            skillCastBlockReasonCallback,
            equipmentAbilityBindings,
            itemDefinitions,
            basicAttackSkillId,
            projectedSkillTargetAllowedCallback,
            movementQueryService
        );
    }
}
