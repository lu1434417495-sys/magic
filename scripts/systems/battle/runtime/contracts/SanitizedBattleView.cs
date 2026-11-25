using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Decision-scoped sanitized read view of a battle board for a single observing unit.
/// Exposes read-only queries without leaking a public BattleState escape hatch.
/// </summary>
internal readonly struct SanitizedBattleView
{
    private readonly BattleState _state;
    private readonly StringName _observerUnitId;
    private readonly StringName _observerFactionId;
    private readonly IReadOnlyList<BattleObservationClue> _observationClues;
    private readonly bool _isDetachedObservedCopy;

    private SanitizedBattleView(
        BattleState sanitizedState,
        StringName observerUnitId,
        StringName observerFactionId,
        IReadOnlyList<BattleObservationClue> observationClues,
        bool isDetachedObservedCopy
    )
    {
        _state = sanitizedState;
        _observerUnitId = observerUnitId ?? new StringName("");
        _observerFactionId = observerFactionId ?? new StringName("");
        _observationClues = observationClues ?? Array.Empty<BattleObservationClue>();
        _isDetachedObservedCopy = isDetachedObservedCopy;
    }

    internal static SanitizedBattleView FromSanitizedState(
        BattleState sanitizedState,
        StringName observerUnitId,
        StringName observerFactionId,
        IReadOnlyList<BattleObservationClue> observationClues,
        bool isDetachedObservedCopy
    )
    {
        if (sanitizedState == null)
            return default;
        return new SanitizedBattleView(
            sanitizedState,
            observerUnitId,
            observerFactionId,
            observationClues,
            isDetachedObservedCopy
        );
    }

    // Bridge-only internal unwrap. Future Roslyn guard (MAGICARCH004) restricts callers to
    // scripts/systems/battle/ai/_sanitized_bridge/, composition/, rules/, and tests/.
    internal BattleState UnsafeUnwrapForSanitizedBridge() => _state;

    internal bool IsValid => _state != null;
    internal bool IsDetachedObservedCopy => _isDetachedObservedCopy;
    internal StringName ObserverUnitId => _observerUnitId ?? new StringName("");
    internal StringName ObserverFactionId => _observerFactionId ?? new StringName("");
    internal IReadOnlyList<BattleObservationClue> ObservationClues =>
        _observationClues ?? Array.Empty<BattleObservationClue>();
    internal BattleStateReadView ReadView => new(_state);
    internal StringName BattleId => _state?.battle_id ?? new StringName("");
    internal Vector2I MapSize => _state?.map_size ?? Vector2I.Zero;
    internal int CurrentTu => Math.Max(_state?.timeline?.current_tu ?? 0, 0);
    internal int WorldStep => _state?.GetEnvironmentSnapshot()?.WorldStep ?? -1;
    internal long TerrainTopologyRevision => _state?.TerrainTopologyRevision ?? 0;
    internal long OccupancyRevision => _state?.OccupancyRevision ?? 0;
    internal long MovementGeometryRevision => _state?.MovementGeometryRevision ?? 0;
    internal BattleEnvironmentSnapshot EnvironmentSnapshot => _state?.GetEnvironmentSnapshot();
    internal BattleObjectiveRuntimeState ObjectiveRuntimeState => _state?.ObjectiveRuntimeState;
    internal BattleBonusStepOpportunity BonusStep => _state?.BonusStep?.Copy();
    internal bool BonusStepEndsActivation => _state?.BonusStepEndsActivation ?? false;
    internal BattleObjectiveMode ObjectiveMode =>
        _state?.ObjectiveRuntimeState?.Mode ?? BattleObjectiveMode.Unknown;
    internal BattleObjectiveProgressSnapshot ObjectiveProgress =>
        BattleObjectiveProgressSnapshot.Capture(_state);
    internal bool HasFinalDecision => _state?.FinalDecision != null;
    internal BattlePhaseKind PhaseKind => _state?.PhaseKind ?? BattlePhaseKind.Unknown;
    internal BattleModalStateKind ModalStateKind =>
        _state?.ModalStateKind ?? BattleModalStateKind.None;
    internal StringName ActiveUnitId => _state?.active_unit_id ?? new StringName("");
    internal int UnitCount => _state?.UnitCount ?? 0;
    internal int CellCount => _state?.CellCount ?? 0;
    internal int LayeredBarrierFieldCount => _state?.LayeredBarrierFieldCount ?? 0;

    internal BattleUnitReadView GetObserverUnit() => GetUnit(ObserverUnitId);

    internal BattleUnitReadView GetUnit(StringName unitId) =>
        _state != null ? _state.GetUnitView(unitId) : default;

    internal BattleUnitReadView GetAliveUnit(StringName unitId) =>
        _state != null ? _state.GetAliveUnitView(unitId) : default;

    internal BattleCellReadView GetCell(Vector2I coord) =>
        _state != null ? _state.GetCellView(coord) : default;

    internal bool ContainsUnit(StringName unitId) =>
        _state?.ContainsUnit(unitId) == true;

    internal bool ContainsCell(Vector2I coord) =>
        _state?.ContainsCell(coord) == true;

    internal List<StringName> GetUnitIds(bool sorted = false) =>
        _state != null ? _state.GetUnitIdsTyped(sorted) : new List<StringName>();

    internal List<StringName> GetAllyUnitIds() =>
        _state != null ? _state.GetAllyUnitIdsTyped() : new List<StringName>();

    internal List<StringName> GetEnemyUnitIds() =>
        _state != null ? _state.GetEnemyUnitIdsTyped() : new List<StringName>();

    internal IEnumerable<BattleUnitReadView> Units() => ReadView.Units();

    internal IEnumerable<BattleUnitReadView> AliveUnits() => ReadView.AliveUnits();

    internal IEnumerable<BattleCellReadView> Cells() => ReadView.Cells();
}
