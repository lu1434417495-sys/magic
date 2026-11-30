using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleDetachedPreviewState
{
    private BattleDetachedPreviewState(BattleState state)
    {
        State = state;
    }

    internal BattleState State { get; }

    internal BattleUnitState GetUnit(StringName unitId)
    {
        return State != null && State.TryGetUnitTyped(unitId, out BattleUnitState unit)
            ? unit
            : null;
    }

    internal BattleUnitReadView GetUnitView(StringName unitId) =>
        State != null ? State.GetUnitView(unitId) : default;

    internal static BattleDetachedPreviewState Create(
        BattleState sourceState,
        params BattleUnitState[] requiredUnits
    ) => CreateCore(sourceState, borrowCellColumns: false, requiredUnits);

    internal static BattleDetachedPreviewState CreateWithBorrowedColumns(
        BattleState sourceState,
        params BattleUnitState[] requiredUnits
    ) => CreateCore(sourceState, borrowCellColumns: true, requiredUnits);

    private static BattleDetachedPreviewState CreateCore(
        BattleState sourceState,
        bool borrowCellColumns,
        BattleUnitState[] requiredUnits
    )
    {
        if (sourceState == null)
        {
            var empty = new BattleState();
            empty.AttachEmptyPreviewBacking(isFullCopy: false);
            List<BattleUnitState> dedupedEmpty = DeduplicateRequiredUnits(requiredUnits, out _);
            foreach (BattleUnitState required in dedupedEmpty)
            {
                BattleUnitState clone = required.DuplicateForPreview();
                if (clone != null)
                {
                    BattlePreviewCopyDiagnostics.RecordUnitClone();
                    empty.SetUnit(clone);
                }
            }
            return new BattleDetachedPreviewState(empty);
        }

        // Unified root-backing contract: any state that already has preview backing
        // (overlay preview, empty-root preview, forked preview, or CreateFullCopy product)
        // automatically Forks instead of being borrowed as a live root.
        if (sourceState.HasPreviewBacking)
            return Fork(sourceState, requiredUnits);

        var detached = new BattleState();
        CopySharedPreviewMetadata(sourceState, detached);
        detached.AttachRootPreviewBacking(sourceState, borrowCellColumns);

        bool canBorrowRuntimeEdgeFaces =
            !sourceState.runtime_edges_dirty && sourceState.RuntimeEdgeFaceCount > 0;
        bool hasTemporaryEdgeFeatures =
            canBorrowRuntimeEdgeFaces && sourceState.TemporaryEdgeFeatureCount > 0;

        List<BattleUnitState> deduped = DeduplicateRequiredUnits(requiredUnits, out _);
        foreach (BattleUnitState required in deduped)
        {
            BattleUnitState clone = required.DuplicateForPreview();
            if (clone == null)
                continue;
            BattlePreviewCopyDiagnostics.RecordUnitClone();
            if (hasTemporaryEdgeFeatures)
            {
                sourceState.TryResolveUnitReadOnly(clone.unit_id, out BattleUnitState previous);
                if ((previous?.IsAlive() ?? false) != clone.IsAlive())
                {
                    canBorrowRuntimeEdgeFaces = false;
                    hasTemporaryEdgeFeatures = false;
                }
            }
            detached.SetUnit(clone);
        }

        if (canBorrowRuntimeEdgeFaces)
            detached.BorrowReadOnlyRuntimeEdgeFacesFrom(sourceState);

        detached.CopyGeometryRevisionsForPreviewFrom(sourceState);
        return new BattleDetachedPreviewState(detached);
    }

    internal static BattleDetachedPreviewState Fork(
        BattleState sourcePreviewState,
        params BattleUnitState[] requiredUnits
    )
    {
        if (sourcePreviewState == null || !sourcePreviewState.HasPreviewBacking)
            return Create(sourcePreviewState, requiredUnits);

        List<BattleUnitState> deduped = DeduplicateRequiredUnits(
            requiredUnits,
            out HashSet<StringName> requiredIds
        );

        var forked = new BattleState();
        CopySharedPreviewMetadata(sourcePreviewState, forked);
        forked.InitializeForkPreviewBackingFrom(sourcePreviewState, requiredIds);

        bool canBorrowRuntimeEdgeFaces =
            sourcePreviewState.EnsureSharedRuntimeEdgeFacesValid()
            && !sourcePreviewState.runtime_edges_dirty
            && sourcePreviewState.RuntimeEdgeFaceCount > 0;
        bool hasTemporaryEdgeFeatures =
            canBorrowRuntimeEdgeFaces && sourcePreviewState.TemporaryEdgeFeatureCount > 0;

        foreach (BattleUnitState required in deduped)
        {
            BattleUnitState clone = sourcePreviewState.DuplicateUnitForPreview(required);
            if (clone == null)
                continue;
            BattlePreviewCopyDiagnostics.RecordUnitClone();
            if (hasTemporaryEdgeFeatures)
            {
                sourcePreviewState.TryResolveUnitReadOnly(clone.unit_id, out BattleUnitState previous);
                if ((previous?.IsAlive() ?? false) != clone.IsAlive())
                {
                    canBorrowRuntimeEdgeFaces = false;
                    hasTemporaryEdgeFeatures = false;
                }
            }
            forked.SetUnit(clone);
        }

        if (canBorrowRuntimeEdgeFaces)
            forked.BorrowReadOnlyRuntimeEdgeFacesFrom(sourcePreviewState);

        forked.CopyGeometryRevisionsForPreviewFrom(sourcePreviewState);
        return new BattleDetachedPreviewState(forked);
    }

    internal static BattleDetachedPreviewState CreateFullCopy(
        BattleState sourceState,
        params BattleUnitState[] requiredUnits
    )
    {
        List<BattleUnitState> deduped = DeduplicateRequiredUnits(
            requiredUnits,
            out HashSet<StringName> requiredIds
        );

        var copy = new BattleState();
        copy.AttachEmptyPreviewBacking(isFullCopy: true);

        if (sourceState != null)
        {
            sourceState.VerifyPreviewBorrowEpoch();
            CopySharedPreviewMetadata(sourceState, copy);
            copy.party_backpack_view = sourceState.party_backpack_view != null
                || sourceState.HasPreviewBacking
                ? sourceState.DuplicatePartyBackpackViewReadOnly()
                : null;

            // Read source through read-only merged enumerators so preview sources are never privatized.
            var cells = new List<BattleCellState>();
            foreach (BattleState.BattleCellEntry entry in sourceState.EnumerateCellEntriesReadOnly())
            {
                if (entry.Cell == null)
                    continue;
                BattleCellState cellClone = entry.Cell.DuplicateCell();
                if (cellClone != null)
                {
                    BattlePreviewCopyDiagnostics.RecordCellClone();
                    cells.Add(cellClone);
                }
            }
            copy.SetCells(cells, rebuildColumns: false);

            var units = new List<BattleUnitState>();
            foreach (BattleUnitState unit in sourceState.EnumerateUnitsReadOnly())
            {
                if (unit == null)
                    continue;
                StringName normalizedId = ProgressionDataUtils.to_string_name(unit.unit_id);
                if (normalizedId != "" && requiredIds != null && requiredIds.Contains(normalizedId))
                    continue;
                BattleUnitState unitClone = sourceState.DuplicateUnitForPreview(unit);
                if (unitClone != null)
                {
                    BattlePreviewCopyDiagnostics.RecordUnitClone();
                    units.Add(unitClone);
                }
            }
            copy.SetUnits(units);

            copy.ReplaceEquipmentTargetMarksTyped(sourceState.GetEquipmentTargetMarksTyped());
            copy.ReplaceTemporaryEdgeFeaturesTyped(sourceState.GetTemporaryEdgeFeaturesTyped());
            copy.ReplaceLayeredBarrierFieldsTyped(sourceState.SnapshotLayeredBarrierEntriesReadOnly());
        }

        foreach (BattleUnitState required in deduped)
        {
            BattleUnitState clone = sourceState != null
                ? sourceState.DuplicateUnitForPreview(required)
                : required.DuplicateForPreview();
            if (clone != null)
            {
                BattlePreviewCopyDiagnostics.RecordUnitClone();
                copy.SetUnit(clone);
            }
        }

        if (sourceState != null)
            copy.CopyGeometryRevisionsForPreviewFrom(sourceState);

        return new BattleDetachedPreviewState(copy);
    }

    private static void CopySharedPreviewMetadata(BattleState sourceState, BattleState targetState)
    {
        targetState.battle_id = sourceState.battle_id;
        targetState.seed = sourceState.seed;
        targetState.attack_roll_nonce = sourceState.attack_roll_nonce;
        targetState.terrain_field_creation_sequence = sourceState.terrain_field_creation_sequence;
        targetState.CloneComponentsForPreviewFrom(sourceState);
        targetState.RestoreObjectiveState(
            sourceState.ObjectiveRuntimeState,
            sourceState.FinalDecision
        );
        targetState.phase = sourceState.phase;
        targetState.map_size = sourceState.map_size;
        targetState.world_coord = sourceState.world_coord;
        targetState.encounter_anchor_id = sourceState.encounter_anchor_id;
        targetState.terrain_profile_id = sourceState.terrain_profile_id;
        targetState.attack_disadvantage_tags =
            sourceState.attack_disadvantage_tags?.Duplicate() ?? new StringNameList();
        targetState.ally_unit_ids =
            sourceState.ally_unit_ids?.Duplicate() ?? new StringNameList();
        targetState.enemy_unit_ids =
            sourceState.enemy_unit_ids?.Duplicate() ?? new StringNameList();
        targetState.timeline =
            sourceState.timeline?.DuplicateState() ?? new BattleTimelineState();
        targetState.active_unit_id = sourceState.active_unit_id;
        targetState.modal_state = sourceState.modal_state;
        targetState.ReplaceEnvironmentSnapshot(sourceState.GetEnvironmentSnapshot());
    }

    private static List<BattleUnitState> DeduplicateRequiredUnits(
        BattleUnitState[] requiredUnits,
        out HashSet<StringName> requiredIds
    )
    {
        var result = new List<BattleUnitState>();
        requiredIds = null;
        if (requiredUnits == null || requiredUnits.Length == 0)
            return result;

        Dictionary<StringName, int> indexById = null;
        for (int i = 0; i < requiredUnits.Length; i++)
        {
            BattleUnitState unit = requiredUnits[i];
            if (unit == null)
                continue;
            StringName normalizedId = ProgressionDataUtils.to_string_name(unit.unit_id);
            if (normalizedId == "")
                continue;

            indexById ??= new Dictionary<StringName, int>();
            requiredIds ??= new HashSet<StringName>();
            requiredIds.Add(normalizedId);
            if (indexById.TryGetValue(normalizedId, out int existingIndex))
            {
                // Preserve last-wins semantics while cloning each unique unit ID at most once.
                result[existingIndex] = unit;
            }
            else
            {
                indexById[normalizedId] = result.Count;
                result.Add(unit);
            }
        }
        return result;
    }
}
