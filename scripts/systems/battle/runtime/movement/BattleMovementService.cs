using System;
using System.Collections.Generic;
using Godot;

internal partial class BattleMovementService
{
    private static readonly StringName TraceMovePathGridResolve = "move_path:grid_resolve";
    private static readonly StringName TraceMovePathExtractPath = "move_path:extract_path";
    internal Action<BattleVoluntaryMoveStepPaymentFact, BattleEventBatch> VoluntaryStepPaymentSink { get; set; }
    private IBattleEquipmentMovementQuery _equipmentMovementQuery;

    private static readonly StringName TraceMovePathSemanticCost = "move_path:semantic_cost";

    private WeakReference<IBattleMovementRuntimePort> _runtimeRef;

    private IBattleMovementRuntimePort _runtime
    {
        get => ResolveWeakRef(_runtimeRef);
        set => _runtimeRef = value != null ? new WeakReference<IBattleMovementRuntimePort>(value) : null;
    }

    internal void Setup(IBattleMovementRuntimePort runtime)
    {
        _runtime = runtime;
    }

    internal void SetEquipmentMovementQuery(IBattleEquipmentMovementQuery query)
    {
        _equipmentMovementQuery = query;
    }

    internal void Dispose()
    {
        VoluntaryStepPaymentSink = null;
        _equipmentMovementQuery = null;
        _runtime = null;
    }

    private void RecordActionIssued(BattleUnitState unit_state, StringName command_type, int ap_cost = 0)
    {
        _runtime?.RecordActionIssued(unit_state, command_type, ap_cost);
    }

    private void AppendChangedCoords(BattleEventBatch batch, IEnumerable<Vector2I> coords)
    {
        if (batch == null || coords == null)
        {
            return;
        }
        foreach (Vector2I coord in coords)
        {
            AppendChangedCoord(batch, coord);
        }
    }

    private void AppendChangedUnitCoords(BattleEventBatch batch, BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return;
        }
        AppendChangedCoords(
            batch,
            unit_state.GetOccupiedCoordsReadViewTyped()
        );
    }

    internal IReadOnlyList<Vector2I> SortCoords(IEnumerable<Vector2I> target_coords)
    {
        var coords = CloneCoords(target_coords);
        coords.Sort(CompareCoordsYThenX);
        return coords;
    }

    internal bool IsMovementBlocked(BattleUnitState unit_state)
    {
        return _runtime != null && _runtime.IsMovementBlocked(unit_state);
    }

    internal bool IsMovementBlocked(BattleUnitReadView unitView)
    {
        return unitView.IsValid
            && (
                unitView.HasStatusEffect(BattleStatusSemanticTable.STATUS_PINNED)
                || unitView.HasStatusEffect(BattleStatusSemanticTable.STATUS_ROOTED)
                || unitView.HasStatusEffect(BattleStatusSemanticTable.STATUS_TENDON_CUT)
                || unitView.HasStatusEffect(BattleStatusSemanticTable.STATUS_PETRIFIED)
                || unitView.HasStatusEffect(BattleStatusSemanticTable.STATUS_PARALYZED)
                || unitView.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS)
            );
    }

    internal BattleSourceRetreatPlan BuildSourceRetreatPlan(
        BattleUnitState sourceUnit,
        Vector2I targetCoord,
        Vector2I direction,
        int distance
    )
    {
        return BattleSourceRetreatRules.BuildPlan(
            State,
            GridService,
            sourceUnit,
            targetCoord,
            direction,
            distance,
            IsMovementBlocked(sourceUnit)
        );
    }

    internal BattleSourceRetreatPlan BuildSourceRetreatPlan(
        BattleUnitReadView sourceUnit,
        Vector2I targetCoord,
        Vector2I direction,
        int distance
    )
    {
        return BattleSourceRetreatRules.BuildPlan(
            State,
            GridService,
            sourceUnit,
            targetCoord,
            direction,
            distance,
            IsMovementBlocked(sourceUnit)
        );
    }

    internal BattleApproachAttackPlan BuildApproachAttackPlan(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition
    )
    {
        return BattleApproachAttackRules.BuildPlan(
            State,
            GridService,
            sourceUnit,
            targetUnit,
            skillDefinition,
            IsMovementBlocked(sourceUnit)
        );
    }

    internal BattleApproachAttackPlan BuildApproachAttackPlan(
        BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition
    )
    {
        return BattleApproachAttackRules.BuildPlan(
            State,
            GridService,
            sourceUnit,
            targetUnit,
            skillDefinition,
            IsMovementBlocked(sourceUnit)
        );
    }

    internal BattleValidatedMoveExecutionResult ExecuteApproachAttackAdvance(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    )
    {
        BattleApproachAttackPlan plan = BuildApproachAttackPlan(
            sourceUnit,
            targetUnit,
            skillDefinition
        );
        if (plan?.Allowed != true)
        {
            AppendLog(
                batch,
                plan?.Message ?? "当前无法完成踏步推进，攻击取消。"
            );
            return new BattleValidatedMoveExecutionResult();
        }

        Vector2I previousAnchor = sourceUnit.GetAnchorCoord();
        List<Vector2I> previousCoords = CloneCoords(
            sourceUnit.GetOccupiedCoordsReadViewTyped()
        );
        BattleValidatedMoveExecutionResult executionResult =
            MoveUnitAlongValidatedPathTyped(
                sourceUnit,
                plan.Path,
                plan.FinalCoord,
                batch
            );
        if (executionResult.Executed || executionResult.MovementAttemptCommitted)
        {
            batch?.AddChangedUnitId(sourceUnit.unit_id);
            AppendChangedCoords(batch, previousCoords);
            AppendChangedUnitCoords(batch, sourceUnit);
            Vector2I finalAnchor = sourceUnit.GetAnchorCoord();
            if (
                sourceUnit.IsAlive()
                && !WasDisplacedFromCommittedPath(executionResult, plan.Path)
            )
            {
                _runtime?.EmitContingencyPositionChanged(
                    sourceUnit,
                    previousAnchor,
                    finalAnchor,
                    _runtime.AllocateContingencySourceEventId("position_changed")
                );
            }
        }

        int movedSteps = Math.Max(executionResult.ExecutedPath.Count - 1, 0);
        if (
            !executionResult.ReachedTarget
            || !BattleApproachAttackRules.IsAtPlanHeight(
                State,
                sourceUnit,
                plan,
                skillDefinition
            )
        )
        {
            AppendLog(
                batch,
                $"{sourceUnit.display_name} 的推进在 {movedSteps} 格后中断，后续攻击取消；已支付费用与冷却不返还。"
            );
            return executionResult;
        }

        AppendLog(
            batch,
            $"{sourceUnit.display_name} 沿直线踏步推进 {movedSteps} 格，不消耗移动力。"
        );
        return executionResult;
    }

    internal bool ExecuteLineThroughAttackLanding(
        BattleUnitState sourceUnit,
        BattleLineThroughAttackPlan plan,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    )
    {
        if (
            !BattleLineThroughAttackRules.CanCommitLanding(
                State,
                GridService,
                sourceUnit,
                plan
            )
        )
        {
            AppendLog(batch, "终点攻击命中，但敌后落点已经失效，施术者留在原地。");
            return false;
        }

        Vector2I previousAnchor = sourceUnit.GetAnchorCoord();
        List<Vector2I> previousCoords = CloneCoords(
            sourceUnit.GetOccupiedCoordsReadViewTyped()
        );
        if (!GridService.MoveUnit(State, sourceUnit, plan.Destination))
        {
            AppendLog(batch, "终点攻击命中，但敌后位移执行失败，施术者留在原地。");
            return false;
        }

        batch?.AddChangedUnitId(sourceUnit.unit_id);
        AppendChangedCoords(batch, previousCoords);
        AppendChangedUnitCoords(batch, sourceUnit);
        if (!sourceUnit.IsAlive())
        {
            AppendLog(
                batch,
                $"{sourceUnit.display_name} 已落到 ({plan.Destination.X}, {plan.Destination.Y})，但在落点反应中倒下，后续位移效果中断。"
            );
            return true;
        }
        if (sourceUnit.GetAnchorCoord() != plan.Destination)
        {
            Vector2I actualAnchor = sourceUnit.GetAnchorCoord();
            AppendLog(
                batch,
                $"{sourceUnit.display_name} 在落点反应中转移至 ({actualAnchor.X}, {actualAnchor.Y})，后续位移效果中断。"
            );
            return true;
        }
        _runtime?.ResolveEquipmentUnitEnterRadius(
            sourceUnit,
            previousAnchor,
            batch
        );
        if (!sourceUnit.IsAlive())
        {
            AppendLog(
                batch,
                $"{sourceUnit.display_name} 在进入反应中倒下，后续位移效果中断。"
            );
            return true;
        }
        _runtime?.ApplyEquipmentMovementTrails(
            sourceUnit,
            plan.AnchorPath,
            skillDefinition?.SkillId ?? new StringName(""),
            batch
        );
        _runtime?.EmitContingencyPositionChanged(
            sourceUnit,
            previousAnchor,
            sourceUnit.GetAnchorCoord(),
            _runtime.AllocateContingencySourceEventId("position_changed")
        );
        AppendLog(
            batch,
            $"{sourceUnit.display_name} 穿过终点目标，落到 ({plan.Destination.X}, {plan.Destination.Y})。"
        );
        return true;
    }

    internal int ExecuteSourceRetreat(
        BattleUnitState sourceUnit,
        Vector2I targetCoord,
        Vector2I direction,
        int distance,
        BattleEventBatch batch
    )
    {
        BattleSourceRetreatPlan plan = BuildSourceRetreatPlan(
            sourceUnit,
            targetCoord,
            direction,
            distance
        );
        if (!plan.Allowed)
        {
            AppendLog(
                batch,
                string.IsNullOrEmpty(plan.Message)
                    ? "当前无法完成后撤。"
                    : plan.Message
            );
            return 0;
        }
        if (plan.Path.Count <= 1)
        {
            AppendLog(batch, $"{sourceUnit.display_name} 的后撤路径起点即被阻挡，停在原地。");
            return 0;
        }

        Vector2I previousAnchor = sourceUnit.GetAnchorCoord();
        List<Vector2I> previousCoords = CloneCoords(
            sourceUnit.GetOccupiedCoordsReadViewTyped()
        );
        BattleValidatedMoveExecutionResult executionResult =
            MoveUnitAlongValidatedPathTyped(
                sourceUnit,
                plan.Path,
                plan.FinalCoord,
                batch,
                BattleMovementFacingPolicy.Preserve
            );
        int movedSteps = Math.Max(executionResult.ExecutedPath.Count - 1, 0);
        if (movedSteps <= 0)
        {
            AppendLog(batch, $"{sourceUnit.display_name} 的后撤落点已经失效，停在原地。");
            return 0;
        }

        batch?.AddChangedUnitId(sourceUnit.unit_id);
        AppendChangedCoords(batch, previousCoords);
        AppendChangedUnitCoords(batch, sourceUnit);
        if (!sourceUnit.IsAlive())
        {
            return movedSteps;
        }
        if (WasDisplacedFromCommittedPath(executionResult, plan.Path))
        {
            return movedSteps;
        }
        Vector2I finalAnchor = sourceUnit.GetAnchorCoord();
        AppendLog(
            batch,
            movedSteps < Math.Max(distance, 0)
                ? $"{sourceUnit.display_name} 沿选定方向后撤 {movedSteps} 格，并在阻挡前停下。"
                : $"{sourceUnit.display_name} 沿选定方向后撤 {movedSteps} 格。"
        );
        _runtime?.EmitContingencyPositionChanged(
            sourceUnit,
            previousAnchor,
            finalAnchor,
            _runtime.AllocateContingencySourceEventId("position_changed")
        );
        return movedSteps;
    }

    private bool HasStatus(BattleUnitState unit_state, StringName status_id)
    {
        return _runtime != null && _runtime.HasStatus(unit_state, status_id);
    }

    internal IReadOnlyList<Vector2I> GetUnitReachableMoveCoords(BattleUnitState unit_state)
    {
        BattleState state = State;
        BattleGridService gridService = GridService;
        if (state == null || gridService == null || unit_state == null || !unit_state.IsAlive())
        {
            return Array.Empty<Vector2I>();
        }
        if (IsMovementBlocked(unit_state))
        {
            return Array.Empty<Vector2I>();
        }

        if (HasConcealedUnitForObserver(state, gridService, unit_state))
        {
            var observed = BattleObservationRules.CreateObservedPreviewState(state, gridService, unit_state);
            unit_state = observed.GetUnit(unit_state.unit_id);
            state = observed.State;
            if (unit_state == null || state == null)
            {
                return Array.Empty<Vector2I>();
            }
        }
        Vector2I origin = unit_state.GetAnchorCoord();
        int maxMovePoints = GetAvailableMovePoints(unit_state);
        if (BattleEquipmentSpatialRules.IsPhaseActive(unit_state, BattleObservationRules.Now(state)))
        {
            var phaseCoords = new List<Vector2I>();
            foreach (var cell in state.Cells())
                if (cell.coord != origin && gridService.ResolveUnitMovePathTyped(state, unit_state, origin, cell.coord,
                    maxMovePoints, GetMoveCostForUnitStep).Allowed) phaseCoords.Add(cell.coord);
            phaseCoords.Sort(CompareCoordsYThenX);
            return phaseCoords;
        }
        var bestCoordCosts = new Dictionary<Vector2I, int>
        {
            [origin] = 0,
        };
        List<List<ReachableFrontierEntry>> buckets = BuildReachableBuckets(maxMovePoints);
        buckets[0].Add(new ReachableFrontierEntry(origin, 0));

        for (int currentCost = 0; currentCost <= maxMovePoints; currentCost++)
        {
            int bucketIndex = 0;
            while (bucketIndex < buckets[currentCost].Count)
            {
                ReachableFrontierEntry frontierEntry = buckets[currentCost][bucketIndex];
                bucketIndex++;
                Vector2I currentCoord = frontierEntry.Coord;
                int spentCost = frontierEntry.SpentCost;
                if (spentCost != currentCost)
                {
                    continue;
                }
                if (!bestCoordCosts.TryGetValue(currentCoord, out int bestCost) || spentCost != bestCost)
                {
                    continue;
                }
                foreach (Vector2I neighborCoord in GetNeighbors4(state, gridService, currentCoord))
                {
                    if (!CanUnitStepBetweenAnchors(state, gridService, unit_state, currentCoord, neighborCoord))
                    {
                        continue;
                    }
                    int moveCost = GetMoveCostForUnitStep(
                        unit_state,
                        currentCoord,
                        neighborCoord
                    );
                    int nextCost = spentCost + moveCost;
                    if (nextCost > maxMovePoints)
                    {
                        continue;
                    }
                    if (bestCoordCosts.TryGetValue(neighborCoord, out int existingCost) && nextCost >= existingCost)
                    {
                        continue;
                    }
                    bestCoordCosts[neighborCoord] = nextCost;
                    buckets[nextCost].Add(new ReachableFrontierEntry(neighborCoord, nextCost));
                }
            }
        }

        bestCoordCosts.Remove(origin);
        var coords = new List<Vector2I>();
        foreach (Vector2I candidate in bestCoordCosts.Keys)
            if (gridService.CanPlaceUnit(state, unit_state, candidate, ignore_height: true)) coords.Add(candidate);
        coords.Sort(CompareCoordsYThenX);
        return coords;
    }

    internal int GetMoveCostForUnitTarget(BattleUnitState unit_state, Vector2I target_coord)
    {
        return GetMoveCostForUnitStep(
            unit_state,
            unit_state?.GetAnchorCoord() ?? target_coord,
            target_coord
        );
    }

    internal int GetMoveCostForUnitStep(
        BattleUnitState unitState,
        Vector2I fromCoord,
        Vector2I targetCoord
    )
    {
        BattleState state = State;
        BattleGridService gridService = GridService;
        if (state == null || gridService == null || unitState == null)
        {
            return 1;
        }

        var surchargeContext = new BattleEquipmentTerrainMoveCostSurchargeContext
        {
            BattleState = state,
            TargetUnit = unitState,
            TargetCell = fromCoord,
            DestinationCell = targetCoord,
        };
        HashSet<StringName> ignoredTerrainSurchargeIds =
            BattleEquipmentMovementCostRules.CollectIgnoredTerrainSurchargeIds(
                _equipmentMovementQuery,
                surchargeContext
            );
        int moveCost = GetTerrainBaseMoveCost(
            state,
            gridService,
            unitState,
            targetCoord,
            ignoredTerrainSurchargeIds
        );
        BattleTerrainEffectSystem terrainEffectSystem = TerrainEffectSystem;
        if (terrainEffectSystem != null)
        {
            moveCost += terrainEffectSystem.GetMoveCostResultForUnitTarget(
                unitState,
                targetCoord,
                ignoredTerrainSurchargeIds
            ).PositiveDelta;
        }
        IReadOnlyList<BattleEquipmentMovementCostAuraResult> auraResults =
            _equipmentMovementQuery?.CollectMovementCostAuras(
                new BattleEquipmentMovementCostAuraContext
                {
                    BattleState = state,
                    TargetUnit = unitState,
                    TargetCell = fromCoord,
                    DestinationCell = targetCoord,
                }
            ) ?? Array.Empty<BattleEquipmentMovementCostAuraResult>();
        moveCost += BattleEquipmentMovementCostRules.ResolveStatusAndAuraDelta(
            unitState,
            auraResults
        );
        return Math.Max(moveCost, 1);
    }

    internal int GetMoveCostForUnitTarget(BattleUnitReadView unitView, Vector2I target_coord)
    {
        return GetMoveCostForUnitStep(unitView, unitView.Coord, target_coord);
    }

    internal int GetMoveCostForUnitStep(
        BattleUnitReadView unitView,
        Vector2I fromCoord,
        Vector2I targetCoord
    )
    {
        BattleState state = State;
        BattleGridService gridService = GridService;
        if (state == null || gridService == null || !unitView.IsValid)
        {
            return 1;
        }
        BattleUnitState unitState = state.GetUnit(unitView.UnitId);
        var surchargeContext = new BattleEquipmentTerrainMoveCostSurchargeContext
        {
            BattleState = state,
            TargetUnit = unitState,
            TargetCell = fromCoord,
            DestinationCell = targetCoord,
        };
        HashSet<StringName> ignoredTerrainSurchargeIds =
            BattleEquipmentMovementCostRules.CollectIgnoredTerrainSurchargeIds(
                _equipmentMovementQuery,
                surchargeContext
            );
        int moveCost = GetTerrainBaseMoveCost(
            state,
            gridService,
            unitView,
            targetCoord,
            ignoredTerrainSurchargeIds
        );
        BattleTerrainEffectSystem terrainEffectSystem = TerrainEffectSystem;
        if (terrainEffectSystem != null)
        {
            moveCost += terrainEffectSystem.GetMoveCostResultForUnitTarget(
                unitView,
                targetCoord,
                ignoredTerrainSurchargeIds
            ).PositiveDelta;
        }
        if (unitState == null)
            return Math.Max(moveCost + unitView.GetStatusMoveCostDelta(), 1);

        IReadOnlyList<BattleEquipmentMovementCostAuraResult> auraResults =
            _equipmentMovementQuery?.CollectMovementCostAuras(
                new BattleEquipmentMovementCostAuraContext
                {
                    BattleState = state,
                    TargetUnit = unitState,
                    TargetCell = fromCoord,
                    DestinationCell = targetCoord,
                }
            ) ?? Array.Empty<BattleEquipmentMovementCostAuraResult>();
        moveCost += BattleEquipmentMovementCostRules.ResolveStatusAndAuraDelta(
            unitState,
            auraResults
        );
        return Math.Max(moveCost, 1);
    }

    private int GetMoveCostForUnitId(StringName unit_id, Vector2I _from_coord, Vector2I target_coord)
    {
        BattleState state = State;
        BattleUnitState unitState = state?.GetUnit(unit_id);
        return unitState == null
            ? 1
            : GetMoveCostForUnitStep(unitState, _from_coord, target_coord);
    }

    internal int GetMovePathCost(BattleUnitState unit_state, IReadOnlyList<Vector2I> anchor_path)
    {
        if (unit_state == null || anchor_path == null || anchor_path.Count <= 1)
        {
            return 0;
        }
        int totalCost = 0;
        for (int pathIndex = 1; pathIndex < anchor_path.Count; pathIndex++)
        {
            totalCost += GetMoveCostForUnitStep(
                unit_state,
                anchor_path[pathIndex - 1],
                anchor_path[pathIndex]
            );
        }
        return totalCost;
    }

    internal int GetMovePathCost(BattleUnitReadView unitView, IReadOnlyList<Vector2I> anchor_path)
    {
        if (!unitView.IsValid || anchor_path == null || anchor_path.Count <= 1)
        {
            return 0;
        }
        int totalCost = 0;
        for (int pathIndex = 1; pathIndex < anchor_path.Count; pathIndex++)
        {
            totalCost += GetMoveCostForUnitStep(
                unitView,
                anchor_path[pathIndex - 1],
                anchor_path[pathIndex]
            );
        }
        return totalCost;
    }

    private static int GetTerrainBaseMoveCost(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState unitState,
        Vector2I targetCoord,
        IReadOnlySet<StringName> ignoredTerrainSurchargeIds
    )
    {
        int moveCost = 1;
        foreach (Vector2I occupiedCoord in gridService.GetUnitTargetCoords(unitState, targetCoord))
        {
            BattleCellState cell = gridService.GetCellState(state, occupiedCoord);
            if (cell == null)
                continue;
            moveCost = Math.Max(
                moveCost,
                BattleTerrainRules.GetUnitMoveCostWithSurchargeExemptions(
                    cell.base_terrain,
                    unitState.GetMovementTagsReadViewTyped().Tags,
                    ignoredTerrainSurchargeIds
                )
            );
        }
        return moveCost;
    }

    private static int GetTerrainBaseMoveCost(
        BattleState state,
        BattleGridService gridService,
        BattleUnitReadView unitView,
        Vector2I targetCoord,
        IReadOnlySet<StringName> ignoredTerrainSurchargeIds
    )
    {
        int moveCost = 1;
        foreach (Vector2I occupiedCoord in unitView.GetTargetCoords(targetCoord))
        {
            BattleCellState cell = gridService.GetCellState(state, occupiedCoord);
            if (cell == null)
                continue;
            moveCost = Math.Max(
                moveCost,
                BattleTerrainRules.GetUnitMoveCostWithSurchargeExemptions(
                    cell.base_terrain,
                    unitView.GetMovementTags(),
                    ignoredTerrainSurchargeIds
                )
            );
        }
        return moveCost;
    }

    internal int GetStatusMoveCostDelta(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return 0;
        }
        int totalDelta = 0;
        foreach (StringName statusId in unit_state.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState statusEntry = unit_state.GetStatusEffect(statusId);
            totalDelta += BattleStatusSemanticTable.GetMoveCostDelta(statusEntry);
        }
        return Math.Max(totalDelta, 0);
    }

    internal BattleMovePathResult ResolveMovePathResultTyped(BattleUnitState active_unit, Vector2I target_coord)
    {
        BattleState state = State;
        BattleGridService gridService = GridService;
        if (state == null || gridService == null || active_unit == null)
        {
            return new BattleMovePathResult
            {
                Allowed = false,
                Cost = 0,
                Path = System.Array.Empty<Vector2I>(),
                Message = "当前单位数据不可用。",
            };
        }

        int availableMovePoints = GetAvailableMovePoints(active_unit);
        if (availableMovePoints <= 0)
        {
            return new BattleMovePathResult
            {
                Allowed = false,
                Cost = 0,
                Path = System.Array.Empty<Vector2I>(),
                Message = IsNormalMovementLocked(active_unit) ? "已行动，移动力被锁定。" : "移动力不足，无法移动。",
            };
        }

        BattleMovePathResult moveResult;
        TraceEnter(TraceMovePathGridResolve);
        try
        {
            BattleState planningState = state;
            BattleUnitState planningUnit = active_unit;
            if (HasConcealedUnitForObserver(state, gridService, active_unit))
            {
                BattleDetachedPreviewState observed = BattleObservationRules.CreateObservedPreviewState(state, gridService, active_unit);
                planningState = observed.State;
                planningUnit = observed.GetUnit(active_unit.unit_id);
            }
            moveResult = gridService.ResolveUnitMovePathTyped(
                planningState,
                planningUnit,
                active_unit.GetAnchorCoord(),
                target_coord,
                availableMovePoints,
                GetMoveCostForUnitStep);
        }
        finally
        {
            TraceExit(TraceMovePathGridResolve);
        }

        if (moveResult.Path.Count > 1)
        {
            TraceEnter(TraceMovePathSemanticCost);
            try
            {
                int semanticCost = GetMovePathCost(active_unit, moveResult.Path);
                if (semanticCost > availableMovePoints)
                {
                    moveResult = new BattleMovePathResult
                    {
                        Allowed = false,
                        Cost = semanticCost,
                        Path = moveResult.Path,
                        Message = "移动力不足，无法移动。",
                    };
                }
                else if (semanticCost != moveResult.Cost)
                {
                    moveResult = new BattleMovePathResult
                    {
                        Allowed = moveResult.Allowed,
                        Cost = semanticCost,
                        Path = moveResult.Path,
                        Message = moveResult.Message,
                    };
                }
            }
            finally
            {
                TraceExit(TraceMovePathSemanticCost);
            }
        }
        return moveResult;
    }

    internal BattleMovePathResult ResolveMovePathResultTyped(
        BattleUnitReadView activeUnit,
        Vector2I target_coord
    )
    {
        BattleState state = State;
        BattleGridService gridService = GridService;
        if (state == null || gridService == null || !activeUnit.IsValid)
        {
            return new BattleMovePathResult
            {
                Allowed = false,
                Cost = 0,
                Path = System.Array.Empty<Vector2I>(),
                Message = "当前单位数据不可用。",
            };
        }

        int availableMovePoints = GetAvailableMovePoints(activeUnit);
        if (availableMovePoints <= 0)
        {
            return new BattleMovePathResult
            {
                Allowed = false,
                Cost = 0,
                Path = System.Array.Empty<Vector2I>(),
                Message = IsNormalMovementLocked(activeUnit) ? "已行动，移动力被锁定。" : "移动力不足，无法移动。",
            };
        }

        BattleMovePathResult moveResult;
        TraceEnter(TraceMovePathGridResolve);
        try
        {
            moveResult = gridService.ResolveUnitMovePathTyped(
                state,
                activeUnit,
                activeUnit.Coord,
                target_coord,
                availableMovePoints,
                GetMoveCostForUnitStep);
        }
        finally
        {
            TraceExit(TraceMovePathGridResolve);
        }

        if (moveResult.Path.Count > 1)
        {
            TraceEnter(TraceMovePathSemanticCost);
            try
            {
                int semanticCost = GetMovePathCost(activeUnit, moveResult.Path);
                if (semanticCost > availableMovePoints)
                {
                    moveResult = new BattleMovePathResult
                    {
                        Allowed = false,
                        Cost = semanticCost,
                        Path = moveResult.Path,
                        Message = "移动力不足，无法移动。",
                    };
                }
                else if (semanticCost != moveResult.Cost)
                {
                    moveResult = new BattleMovePathResult
                    {
                        Allowed = moveResult.Allowed,
                        Cost = semanticCost,
                        Path = moveResult.Path,
                        Message = moveResult.Message,
                    };
                }
            }
            finally
            {
                TraceExit(TraceMovePathSemanticCost);
            }
        }
        return moveResult;
    }

    internal int GetAvailableMovePoints(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return 0;
        }
        int normalMovePoints = Math.Max(unit_state.GetCurrentMovePoints(), 0);
        if (normalMovePoints <= 0)
        {
            return 0;
        }
        if (BattleStatusSemanticTable.HasSkipTurnControl(unit_state))
            return 0;
        if (!IsNormalMovementLocked(unit_state))
        {
            return normalMovePoints;
        }
        return unit_state.CanUseLockedMovePointsThisTurnTyped() || BattleEquipmentMovementAttackRules.AllowsLockedMovement(unit_state) ? normalMovePoints : 0;
    }

    internal int GetAvailableMovePoints(BattleUnitReadView unitView)
    {
        if (!unitView.IsValid)
        {
            return 0;
        }
        int normalMovePoints = Math.Max(unitView.CurrentMovePoints, 0);
        if (normalMovePoints <= 0)
        {
            return 0;
        }
        if (BattleStatusSemanticTable.HasSkipTurnControl(unitView))
            return 0;
        if (!IsNormalMovementLocked(unitView))
        {
            return normalMovePoints;
        }
        return unitView.CanUseLockedMovePointsThisTurn || unitView.HasMovementAttackLockedMovePermission ? normalMovePoints : 0;
    }

    internal bool IsNormalMovementLocked(BattleUnitState unit_state)
    {
        return unit_state?.IsNormalMovementLockedThisTurnTyped() ?? false;
    }

    internal bool IsNormalMovementLocked(BattleUnitReadView unitView)
    {
        return unitView.IsValid && (unitView.HasTakenActionThisTurn || unitView.HasMovedThisTurn);
    }

    internal void HandleMoveCommand(BattleUnitState active_unit, BattleCommand command, BattleEventBatch batch)
    {
        if (active_unit == null || command == null)
        {
            return;
        }
        if (IsMovementBlocked(active_unit))
        {
            AppendLog(batch, $"{active_unit.display_name} 当前被限制移动。");
            return;
        }

        Vector2I targetCoord = command.target_coord;
        BattleMovePathResult moveResult = ResolveMovePathResultTyped(active_unit, targetCoord);
        if (!moveResult.Allowed)
        {
            AppendLog(batch, string.IsNullOrEmpty(moveResult.Message) ? "该移动不可执行。" : moveResult.Message);
            return;
        }

        BattleCellState targetCell = GetCell(targetCoord);
        if (targetCell == null)
        {
            return;
        }

        int moveCost = moveResult.Cost;
        IReadOnlyList<Vector2I> anchorPath = moveResult.Path;

        bool equipmentMoveUnlocked = !active_unit.HasTakenActionThisTurnTyped() && !active_unit.HasMovedThisTurnTyped();
        IReadOnlySet<string> equipmentMoveSources = _runtime?.CaptureEquipmentMoveSources(active_unit);
        Vector2I previousAnchor = active_unit.GetAnchorCoord();
        List<Vector2I> previousCoords = CloneCoords(
            active_unit.GetOccupiedCoordsReadViewTyped()
        );
        BattleValidatedMoveExecutionResult executionResult =
            MoveUnitAlongValidatedPathTyped(active_unit, anchorPath, targetCoord, batch, captureVoluntaryPayments: true);
        batch?.AddMovement(active_unit.unit_id, executionResult.ExecutedPath,
            executionResult.ExecutedFacings, executionResult.ExecutedFacingLocks, executionResult.BarrierPassages);
        if (executionResult.Executed || executionResult.MovementAttemptCommitted)
        {
            moveCost = executionResult.StoppedByTerrainContact
                ? moveResult.Cost
                : executionResult.VerifiedMoveCost;
            int pointsBeforePayment = active_unit.GetCurrentMovePoints();
            active_unit.SetCurrentMovePoints(pointsBeforePayment - moveCost);
            int remainingPaid = Math.Max(pointsBeforePayment - active_unit.GetCurrentMovePoints(), 0);
            foreach (BattleVoluntaryMoveStepPaymentFact fact in executionResult.VerifiedStepPayments)
            {
                int stepPaid = Math.Min(remainingPaid, fact.TotalPaidCost);
                remainingPaid -= stepPaid;
                int terrainPaid = Math.Max(stepPaid - (fact.TotalPaidCost - fact.TerrainCost.PositiveDelta), 0);
                if (terrainPaid > 0)
                    VoluntaryStepPaymentSink?.Invoke(fact with {
                        TotalPaidCost = stepPaid,
                        TerrainCost = fact.TerrainCost with { PositiveDelta = terrainPaid }
                    }, batch);
            }
            RecordActionIssued(active_unit, BattleTypedNames.ToStringName(BattleCommandKind.Move));
            if (batch != null)
            {
                batch.AddChangedUnitId(active_unit.unit_id);
            }
            AppendChangedCoords(batch, previousCoords);
            AppendChangedUnitCoords(batch, active_unit);
            if (
                !active_unit.IsAlive()
                || WasDisplacedFromCommittedPath(executionResult, anchorPath)
            )
            {
                return;
            }
            if (executionResult.ExecutedPath.Count > 0)
                _runtime?.OnEquipmentOrdinaryMoveEnded(active_unit, previousAnchor,
                    executionResult.ExecutedPath[executionResult.ExecutedPath.Count - 1], equipmentMoveUnlocked, equipmentMoveSources);
            _runtime?.ApplyEquipmentMovementTrails(
                active_unit,
                executionResult.ExecutedPath,
                new StringName(""),
                batch
            );

            targetCell = GetCell(active_unit.GetAnchorCoord());
            string terrainName = targetCell != null
                ? GridService.GetTerrainDisplayName(targetCell.base_terrain.ToString())
                : "地格";
            AppendLog(
                batch,
                $"{active_unit.display_name} 从 ({previousAnchor.X}, {previousAnchor.Y}) 移动到 ({active_unit.GetAnchorCoord().X}, {active_unit.GetAnchorCoord().Y})，移动距离消耗 {moveCost} 点，剩余移动力 {active_unit.GetCurrentMovePoints()} 点并锁定。{terrainName}。");
            _runtime?.EmitContingencyPositionChanged(
                active_unit,
                previousAnchor,
                active_unit.GetAnchorCoord(),
                _runtime.AllocateContingencySourceEventId("position_changed")
            );
            if (executionResult.StoppedByBarrier)
            {
                AppendLog(batch, $"{active_unit.display_name} 的移动被屏障拦下，停在当前可达位置。");
            }
            if (executionResult.StoppedByTerrainContact)
            {
                AppendLog(
                    batch,
                    $"{active_unit.display_name} 的移动被地格效果拦停，并支付原选定路径的全部 {moveCost} 点移动力。"
                );
            }
        }
        else
        {
            AppendLog(batch, $"{active_unit.display_name} 的移动落点已失效，无法执行。");
        }
    }

    internal BattleValidatedMoveExecutionResult MoveUnitAlongValidatedPathTyped(BattleUnitState active_unit, IReadOnlyList<Vector2I> anchor_path, Vector2I target_coord, BattleEventBatch batch,
        BattleMovementFacingPolicy facingPolicy = BattleMovementFacingPolicy.FollowPath,
        bool captureVoluntaryPayments = false, BattleSpecialStepKind specialStep = BattleSpecialStepKind.None)
    {
        var result = new BattleValidatedMoveExecutionResult();
        if (active_unit == null || anchor_path == null || anchor_path.Count == 0)
        {
            return result;
        }

        List<Vector2I> path = CloneCoords(anchor_path);
        if (
            path.Count == 0
            || path[0] != active_unit.GetAnchorCoord()
            || path[^1] != target_coord
        )
        {
            return result;
        }

        List<Vector2I> executedPath = result.ExecutedPath;
        executedPath.Add(active_unit.GetAnchorCoord());
        result.ExecutedFacings.Add(active_unit.Facing);
        result.ExecutedFacingLocks.Add(BattleFacingRules.IsFacingLocked(active_unit));
        if (path.Count == 1)
        {
            bool reachedCurrentTarget =
                active_unit.GetAnchorCoord() == target_coord;
            result.Executed = reachedCurrentTarget;
            result.ReachedTarget = reachedCurrentTarget;
            return result;
        }

        BattleState state = State;
        BattleGridService gridService = GridService;
        if (state == null || gridService == null)
        {
            return result;
        }

        using var unitTransit = new BattleGridService.UnitTransitScope(gridService, state, active_unit,
            specialStep != BattleSpecialStepKind.PreparedMovement && (BattleEquipmentStealthRules.IgnoreUnitObstacles(active_unit)
                || BattleEquipmentSpatialRules.IsPhaseActive(active_unit, BattleObservationRules.Now(state))));
        var processedTerrainContactKeys = new HashSet<string>();
        BattleTerrainMovementContactResult startingContact = TerrainEffectSystem
            ?.ResolveMovementContactForUnit(
                active_unit,
                BattleSaveContext.Empty,
                batch,
                processedTerrainContactKeys,
                startingInsideCheck: true
            ) ?? BattleTerrainMovementContactResult.None;
        result.ExecutedFacings[0] = active_unit.Facing;
        result.ExecutedFacingLocks[0] = BattleFacingRules.IsFacingLocked(active_unit);
        if (startingContact.MovementBlocked)
        {
            result.StoppedByTerrainContact = true;
            result.MovementAttemptCommitted = true;
            return result;
        }
        for (int pathIndex = 1; pathIndex < path.Count; pathIndex++)
        {
            if (specialStep != BattleSpecialStepKind.None && (IsMovementBlocked(active_unit) || BattleStatusSemanticTable.HasSkipTurnControl(active_unit)))
                return result;
            Vector2I nextCoord = path[pathIndex];
            if (!unitTransit.ValidateSegment(path, pathIndex)) return result;
            if ((!unitTransit.Enabled || pathIndex == path.Count - 1)
                && RevealMovementCollision(active_unit, nextCoord, batch))
            {
                result.MovementAttemptCommitted = true;
                return result;
            }
            if (
                !gridService.CanUnitStepBetweenAnchors(
                    state,
                    active_unit,
                    active_unit.GetAnchorCoord(),
                    nextCoord,
                    unitTransit.Enabled
                )
            )
            {
                AppendLog(batch, $"{active_unit.display_name} 的移动路径第 {pathIndex} 步已不可通行。");
                return result;
            }

            if (specialStep == BattleSpecialStepKind.None && !ResolveOpportunityAttacksBeforeStep(active_unit, nextCoord, batch))
            {
                result.MovementAttemptCommitted = true;
                return result;
            }
            BattleBarrierInteractionResult barrierResult = new(false, false);
            BattleLayeredBarrierService layeredBarrierService = LayeredBarrierService;
            if (layeredBarrierService != null)
            {
                barrierResult = layeredBarrierService.ResolveUnitBoundaryCrossingResult(
                    active_unit,
                    active_unit.GetAnchorCoord(),
                    nextCoord,
                    batch
                );
            }
            if (barrierResult.Passages != null) result.BarrierPassages.AddRange(barrierResult.Passages);
            if (
                barrierResult.Blocked
                || !active_unit.IsAlive()
                || active_unit.GetAnchorCoord() != path[pathIndex - 1]
            )
            {
                result.Executed = executedPath.Count > 1;
                result.StoppedByBarrier = barrierResult.Blocked;
                return result;
            }

            // Freeze after boundary reactions, before movement/contact can replace or expire fields.
            BattleEquipmentTerrainMoveCostSurchargeContext surchargeContext = new()
            {
                BattleState = state,
                TargetUnit = active_unit,
                TargetCell = active_unit.GetAnchorCoord(),
                DestinationCell = nextCoord,
            };
            HashSet<StringName> ignoredTerrainSurchargeIds =
                BattleEquipmentMovementCostRules.CollectIgnoredTerrainSurchargeIds(
                    _equipmentMovementQuery,
                    surchargeContext
                );
            BattleTerrainMoveCostResult terrainCost = TerrainEffectSystem
                ?.GetMoveCostResultForUnitTarget(
                    active_unit,
                    nextCoord,
                    ignoredTerrainSurchargeIds
                ) ?? BattleTerrainMoveCostResult.None;
            int stepCost = GetMoveCostForUnitStep(
                active_unit,
                active_unit.GetAnchorCoord(),
                nextCoord
            );
            if (captureVoluntaryPayments && result.VerifiedMoveCost + stepCost > active_unit.GetCurrentMovePoints())
                return result;
            var payment = new BattleVoluntaryMoveStepPaymentFact(active_unit.unit_id,
                captureVoluntaryPayments ? state.GetTerrainMoveActivationSequence(active_unit.unit_id) : 0,
                active_unit.GetAnchorCoord(), nextCoord, stepCost, terrainCost);
            var pendingBonusStep = specialStep == BattleSpecialStepKind.BonusStep && executedPath.Count == 1 ? state.BonusStep : null;
            // PositionCommitted observers see a spent opportunity on the first actual
            // step. A failed placement publishes no position callback and restores it.
            if (pendingBonusStep != null) state.BonusStep = null;
            if (captureVoluntaryPayments) active_unit.MovementAttackState.ExpectOrdinaryStep(active_unit.GetAnchorCoord(), nextCoord);
            if (!unitTransit.Move(nextCoord, mustLand: pathIndex == path.Count - 1))
            {
                active_unit.MovementAttackState.CancelExpectedStep();
                if (pendingBonusStep != null) state.BonusStep = pendingBonusStep;
                AppendLog(batch, $"{active_unit.display_name} 的移动路径第 {pathIndex} 步执行失败。");
                return result;
            }
            active_unit.MovementAttackState.CancelExpectedStep();
            _runtime?.GetConcealmentService()?.OnPositionChanged(active_unit, true);
            result.VerifiedMoveCost += stepCost;
            if (captureVoluntaryPayments) result.VerifiedStepPayments.Add(payment);
            result.Executed = true;
            if (facingPolicy == BattleMovementFacingPolicy.FollowPath)
                active_unit.SetFacing(BattleFacingRules.ResolveRequestedFacing(active_unit,
                    BattleFacingRules.FaceVector(nextCoord - path[pathIndex - 1], active_unit.Facing)));
            Vector2I actualAnchor = active_unit.GetAnchorCoord();
            executedPath.Add(actualAnchor);
            result.ExecutedFacings.Add(active_unit.Facing);
            result.ExecutedFacingLocks.Add(BattleFacingRules.IsFacingLocked(active_unit));
            if (!active_unit.IsAlive())
            {
                AppendLog(
                    batch,
                    $"{active_unit.display_name} 已进入 ({nextCoord.X}, {nextCoord.Y})，但在落点反应中倒下，移动在已提交位置中断。"
                );
                return result;
            }
            if (actualAnchor != nextCoord)
            {
                AppendLog(
                    batch,
                    $"{active_unit.display_name} 在落点反应中转移至 ({actualAnchor.X}, {actualAnchor.Y})，原移动路径中断。"
                );
                return result;
            }
            _runtime?.ResolveEquipmentUnitEnterRadius(
                active_unit,
                executedPath.Count >= 2
                    ? executedPath[executedPath.Count - 2]
                    : active_unit.GetAnchorCoord(),
                batch
            );
            if (!active_unit.IsAlive())
            {
                AppendLog(
                    batch,
                    $"{active_unit.display_name} 在进入反应中倒下，移动在已提交位置中断。"
                );
                return result;
            }
            TerrainEffectSystem?.ApplyContactEffectsForUnit(
                active_unit,
                BattleSaveContext.Empty,
                batch,
                processedTerrainContactKeys
            );
            BattleTerrainMovementContactResult movementContact = TerrainEffectSystem
                ?.ResolveMovementContactForUnit(
                    active_unit,
                    BattleSaveContext.Empty,
                    batch,
                    processedTerrainContactKeys
                ) ?? BattleTerrainMovementContactResult.None;
            if (movementContact.MovementBlocked)
            {
                result.StoppedByTerrainContact = true;
                result.MovementAttemptCommitted = true;
                return result;
            }
            if (!active_unit.IsAlive())
            {
                return result;
            }
        }

        result.ReachedTarget =
            active_unit.GetAnchorCoord() == target_coord;
        return result;
    }

    private readonly record struct ReachableFrontierEntry(Vector2I Coord, int SpentCost);

    private BattleState State => _runtime?.GetState();
    private BattleGridService GridService => _runtime?.GetGridService();
    private BattleTerrainEffectSystem TerrainEffectSystem => _runtime?.GetTerrainEffectSystem();
    private BattleLayeredBarrierService LayeredBarrierService => _runtime?.GetLayeredBarrierService();

    private BattleCellState GetCell(Vector2I coord)
    {
        BattleGridService gridService = GridService;
        BattleState state = State;
        return gridService == null || state == null ? null : gridService.GetCellState(state, coord);
    }

    private static bool HasConcealedUnitForObserver(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState observer
    )
    {
        if (state == null || gridService == null || observer == null)
        {
            return false;
        }
        foreach (BattleUnitState unit in state.EnumerateUnitsReadOnly())
        {
            if (!BattleObservationRules.CanTarget(state, gridService, observer, unit))
            {
                return true;
            }
        }
        return false;
    }

    private static bool CanUnitStepBetweenAnchors(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState unitState,
        Vector2I fromCoord,
        Vector2I toCoord)
    {
        return gridService != null
            && state != null
            && unitState != null
            && gridService.CanUnitStepBetweenAnchors(state, unitState, fromCoord, toCoord);
    }

    private static IEnumerable<Vector2I> GetNeighbors4(BattleState state, BattleGridService gridService, Vector2I coord)
    {
        if (state == null || gridService == null)
        {
            yield break;
        }
        foreach (Vector2I rawCoord in gridService.GetNeighbors4(state, coord))
        {
            yield return rawCoord;
        }
    }

    private static List<List<ReachableFrontierEntry>> BuildReachableBuckets(int maxMovePoints)
    {
        int bucketCount = Math.Max(maxMovePoints, 0) + 1;
        var buckets = new List<List<ReachableFrontierEntry>>(bucketCount);
        for (int bucketIndex = 0; bucketIndex < bucketCount; bucketIndex++)
        {
            buckets.Add(new List<ReachableFrontierEntry>());
        }
        return buckets;
    }

    private static List<Vector2I> CloneCoords(IEnumerable<Vector2I> source)
    {
        var result = new List<Vector2I>();
        if (source == null)
        {
            return result;
        }
        foreach (Vector2I coord in source)
        {
            result.Add(coord);
        }
        return result;
    }

    private static bool WasDisplacedFromCommittedPath(
        BattleValidatedMoveExecutionResult executionResult,
        IReadOnlyList<Vector2I> plannedPath
    )
    {
        if (
            executionResult == null
            || plannedPath == null
            || executionResult.ExecutedPath.Count <= 1
            || executionResult.ExecutedPath.Count > plannedPath.Count
        )
        {
            return false;
        }
        int lastStepIndex = executionResult.ExecutedPath.Count - 1;
        return executionResult.ExecutedPath[lastStepIndex] != plannedPath[lastStepIndex];
    }

    private static int CompareCoordsYThenX(Vector2I left, Vector2I right)
    {
        int yCompare = left.Y.CompareTo(right.Y);
        return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
    }

    private static void AppendChangedCoord(BattleEventBatch batch, Vector2I coord)
    {
        if (!batch.ContainsChangedCoord(coord))
        {
            batch.AddChangedCoord(coord);
        }
    }

    private static void AppendLog(BattleEventBatch batch, string line)
    {
        if (batch == null || string.IsNullOrEmpty(line))
        {
            return;
        }
        batch.AddLogLine(line);
    }

    private static void TraceEnter(StringName name)
    {
        AiTraceRecorder.Enter(name);
    }

    private static void TraceExit(StringName name)
    {
        AiTraceRecorder.Exit(name);
    }

    private static IBattleMovementRuntimePort ResolveWeakRef(WeakReference<IBattleMovementRuntimePort> weakRef)
    {
        if (weakRef == null || !weakRef.TryGetTarget(out IBattleMovementRuntimePort target))
        {
            return null;
        }
        return target;
    }
}
