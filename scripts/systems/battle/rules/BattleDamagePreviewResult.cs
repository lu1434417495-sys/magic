using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleDamagePreviewWorkingSet
{
    private readonly List<BattleFatalInterceptPreviewBranch> _continuationBranches = new();
    private bool _continuationBranchesNeedNormalization;
    private BattleUnitState _sourcePreview;
    private BattleUnitState _targetPreview;
    private BattleState _battleState;
    private BattleRootDamageCommandState _rootDamageState;

    private BattleDamagePreviewWorkingSet(
        BattleUnitState sourcePreview,
        BattleUnitState targetPreview,
        BattleState battleState,
        BattleRootDamageCommandState rootDamageState = null
    )
    {
        _sourcePreview = sourcePreview;
        _targetPreview = targetPreview;
        _battleState = battleState;
        _rootDamageState = rootDamageState ?? new BattleRootDamageCommandState(battleState);
    }

    internal BattleUnitState SourcePreview
    {
        get
        {
            EnsureDeterministicContinuationStateResolved();
            return _sourcePreview;
        }
    }
    internal BattleUnitState TargetPreview
    {
        get
        {
            EnsureDeterministicContinuationStateResolved();
            return _targetPreview;
        }
    }
    internal BattleState BattleState
    {
        get
        {
            EnsureDeterministicContinuationStateResolved();
            return _battleState;
        }
    }
    internal BattleRootDamageCommandState RootDamageState
    {
        get
        {
            EnsureDeterministicContinuationStateResolved();
            return _rootDamageState;
        }
    }
    internal IReadOnlyList<BattleFatalInterceptPreviewBranch> ContinuationBranches
    {
        get
        {
            EnsureContinuationBranchesNormalized();
            return _continuationBranches;
        }
    }
    internal bool HasContinuationState => _continuationBranches.Count > 0;

    internal static BattleDamagePreviewWorkingSet CreateDetached(
        BattleUnitState source,
        BattleUnitState target,
        BattleState battleState = null,
        BattleRootDamageCommandState rootDamageState = null
    )
    {
        if (source == null || target == null)
        {
            return null;
        }

        // Performance contract: create a root-backed CoW preview (or auto-Fork when source
        // state already carries preview backing), cloning each deduplicated required unit once
        // without deep-copying untouched units or cells.
        BattleDetachedPreviewState detached =
            BattleDetachedPreviewState.Create(battleState, source, target);
        BattleUnitState sourcePreview = detached.GetUnit(source.unit_id);
        BattleUnitState targetPreview = detached.GetUnit(target.unit_id);
        return sourcePreview != null && targetPreview != null
            ? new BattleDamagePreviewWorkingSet(
                sourcePreview,
                targetPreview,
                detached.State,
                rootDamageState
            )
            : null;
    }

    internal static BattleDamagePreviewWorkingSet Fork(
        BattleUnitState source,
        BattleUnitState target,
        BattleState sourcePreviewState,
        BattleRootDamageCommandState rootDamageState = null
    )
    {
        if (source == null || target == null)
        {
            return null;
        }

        BattleDetachedPreviewState forked =
            BattleDetachedPreviewState.Fork(sourcePreviewState, source, target);
        BattleUnitState sourcePreview = forked.GetUnit(source.unit_id);
        BattleUnitState targetPreview = forked.GetUnit(target.unit_id);
        return sourcePreview != null && targetPreview != null
            ? new BattleDamagePreviewWorkingSet(
                sourcePreview,
                targetPreview,
                forked.State,
                rootDamageState
            )
            : null;
    }

    internal static BattleDamagePreviewWorkingSet FromDetachedState(
        BattleUnitState sourcePreview,
        BattleUnitState targetPreview,
        BattleState battleState,
        BattleRootDamageCommandState rootDamageState = null
    )
    {
        if (sourcePreview == null || targetPreview == null || battleState == null)
            return null;
#if MAGIC_PREVIEW_BORROW_DIAGNOSTICS
        if (!battleState.HasPreviewBacking)
        {
            throw new InvalidOperationException(
                "BattleDamagePreviewWorkingSet.FromDetachedState requires a detached preview BattleState with preview backing, not a live BattleState."
            );
        }
#endif
        return new BattleDamagePreviewWorkingSet(
            sourcePreview,
            targetPreview,
            battleState,
            rootDamageState
        );
    }

    internal void ReplaceContinuationBranches(
        IEnumerable<BattleFatalInterceptPreviewBranch> branches
    )
    {
        _continuationBranches.Clear();
        _continuationBranchesNeedNormalization = false;
        foreach (
            BattleFatalInterceptPreviewBranch branch
            in branches ?? Array.Empty<BattleFatalInterceptPreviewBranch>()
        )
        {
            int probability = Math.Clamp(branch?.ProbabilityBasisPoints ?? 0, 0, 10000);
            if (probability <= 0 || branch?.TargetUnit == null || branch.BattleState == null)
                continue;
            _continuationBranches.Add(CopyBranchWithProbability(branch, probability));
        }

        if (_continuationBranches.Count <= 1)
        {
            NormalizeContinuationProbabilitiesAndApplyDeterministicState();
            return;
        }

        _continuationBranchesNeedNormalization = true;
    }

    private void EnsureContinuationBranchesNormalized()
    {
        if (!_continuationBranchesNeedNormalization)
            return;

        BattleDamagePreviewBranchSignature.SignatureScope signatureScope =
            BattleDamagePreviewBranchSignature.BuildScope(_continuationBranches);

        var normalizedBranches = new List<BattleFatalInterceptPreviewBranch>(
            _continuationBranches.Count
        );
        var indexBySignature = new Dictionary<UInt128, int>();
        foreach (BattleFatalInterceptPreviewBranch branch in _continuationBranches)
        {
            UInt128 signature = BattleDamagePreviewBranchSignature.BuildHash(branch, signatureScope);
            if (indexBySignature.TryGetValue(signature, out int existingIndex))
            {
                BattleFatalInterceptPreviewBranch existing =
                    normalizedBranches[existingIndex];
                normalizedBranches[existingIndex] = CopyBranchWithProbability(
                    existing,
                    Math.Clamp(
                        existing.ProbabilityBasisPoints + branch.ProbabilityBasisPoints,
                        0,
                        10000
                    )
                );
                continue;
            }

            indexBySignature[signature] = normalizedBranches.Count;
            normalizedBranches.Add(branch);
        }

        NormalizeContinuationProbabilities(normalizedBranches);
        _continuationBranches.Clear();
        _continuationBranches.AddRange(normalizedBranches);
        _continuationBranchesNeedNormalization = false;
        ApplyDeterministicContinuationState();
    }

    private void EnsureDeterministicContinuationStateResolved()
    {
        if (!_continuationBranchesNeedNormalization)
            return;

        BattleFatalInterceptPreviewBranch first = _continuationBranches[0];
        for (int i = 1; i < _continuationBranches.Count; i++)
        {
            BattleFatalInterceptPreviewBranch branch = _continuationBranches[i];
            // These fields are part of the full signature and their reads are side-effect free.
            // A difference proves the branches cannot collapse, so summary owners stay unchanged.
            if (
                first.BattleState.battle_id != branch.BattleState.battle_id
                || UnitStateProvesBranchesDistinct(
                    first.BattleState,
                    branch.BattleState,
                    first.SourceUnit?.unit_id ?? default
                )
                || UnitStateProvesBranchesDistinct(
                    first.BattleState,
                    branch.BattleState,
                    first.TargetUnit?.unit_id ?? default
                )
            )
            {
                return;
            }
        }

        EnsureContinuationBranchesNormalized();
    }

    private static bool UnitStateProvesBranchesDistinct(
        BattleState firstState,
        BattleState otherState,
        StringName unitId
    ) =>
        unitId != default
        && firstState.TryResolveUnitReadOnly(unitId, out BattleUnitState first)
        && otherState.TryResolveUnitReadOnly(unitId, out BattleUnitState other)
        && first != null
        && other != null
        && (
            first.GetCurrentHp() != other.GetCurrentHp()
            || first.IsAlive() != other.IsAlive()
        );

    private void NormalizeContinuationProbabilitiesAndApplyDeterministicState()
    {
        NormalizeContinuationProbabilities(_continuationBranches);
        ApplyDeterministicContinuationState();
    }

    private static void NormalizeContinuationProbabilities(
        List<BattleFatalInterceptPreviewBranch> branches
    )
    {
        int totalProbability = 0;
        foreach (BattleFatalInterceptPreviewBranch branch in branches)
        {
            totalProbability = Math.Clamp(
                totalProbability + branch.ProbabilityBasisPoints,
                0,
                10000
            );
        }
        if (totalProbability < 10000)
        {
            int remainder = 10000 - totalProbability;
            if (branches.Count > 0)
            {
                BattleFatalInterceptPreviewBranch first = branches[0];
                branches[0] = CopyBranchWithProbability(
                    first,
                    Math.Clamp(first.ProbabilityBasisPoints + remainder, 0, 10000)
                );
            }
        }
    }

    private void ApplyDeterministicContinuationState()
    {
        if (
            _continuationBranches.Count == 1
            && _continuationBranches[0].ProbabilityBasisPoints >= 10000
        )
        {
            BattleFatalInterceptPreviewBranch deterministic = _continuationBranches[0];
            _battleState = deterministic.BattleState;
            _sourcePreview = deterministic.SourceUnit ?? _sourcePreview;
            _targetPreview = deterministic.TargetUnit;
            _rootDamageState = deterministic.RootDamageState ?? _rootDamageState;
        }
    }

    private static BattleFatalInterceptPreviewBranch CopyBranchWithProbability(
        BattleFatalInterceptPreviewBranch branch,
        int probabilityBasisPoints
    ) =>
        new()
        {
            ProbabilityBasisPoints = Math.Clamp(probabilityBasisPoints, 0, 10000),
            BattleState = branch.BattleState,
            SourceUnit = branch.SourceUnit,
            TargetUnit = branch.TargetUnit,
            RootDamageState = branch.RootDamageState,
            Intercepted = branch.Intercepted,
            WinningBindingId = branch.WinningBindingId,
            WinningInterceptId = branch.WinningInterceptId,
        };
}

internal static class BattleDamagePreviewBranchSignature
{
    internal sealed class SignatureScope
    {
        internal bool UseSharedRootDelta;
        internal readonly Dictionary<StringName, string> NameTexts = new();
        internal IReadOnlyList<StringName> UnitIds = Array.Empty<StringName>();
        internal IReadOnlyList<Vector2I> CellCoords = Array.Empty<Vector2I>();
        internal bool IncludeEquipmentTargetMarks;
        internal bool IncludeLayeredBarriers;
        internal bool IncludeTemporaryEdgeFeatures;
    }

    internal static SignatureScope BuildScope(
        IReadOnlyList<BattleFatalInterceptPreviewBranch> branches
    )
    {
        var scope = new SignatureScope();
        if (branches == null || branches.Count == 0)
            return scope;

        BattleState firstState = branches[0]?.BattleState;
        BattleState commonRoot = firstState?.PreviewRootState;
        bool canUseSharedRootDelta = commonRoot != null;
        var unitKeySet = new HashSet<StringName>();
        var cellKeySet = new HashSet<Vector2I>();

        foreach (BattleFatalInterceptPreviewBranch branch in branches)
        {
            BattleState state = branch?.BattleState;
            if (state == null)
            {
                canUseSharedRootDelta = false;
                continue;
            }
            if (
                !ReferenceEquals(state.PreviewRootState, commonRoot)
                || !state.SharesBorrowedObservationProjectionsWith(firstState)
                || state.PreviewUnitsClearedFromRoot
                || state.PreviewCellsClearedFromRoot
            )
            {
                canUseSharedRootDelta = false;
            }
            if (state.PreviewEquipmentTargetMarksPrivatized || !canUseSharedRootDelta)
                scope.IncludeEquipmentTargetMarks = true;
            if (state.PreviewBarriersPrivatized || !canUseSharedRootDelta)
                scope.IncludeLayeredBarriers = true;
            if (state.PreviewTemporaryEdgeFeaturesPrivatized || !canUseSharedRootDelta)
                scope.IncludeTemporaryEdgeFeatures = true;
        }

        if (!canUseSharedRootDelta)
        {
            scope.UseSharedRootDelta = false;
            // Collect modified cells if any branch has cells so differences are never collapsed.
            foreach (BattleFatalInterceptPreviewBranch branch in branches)
            {
                BattleState state = branch?.BattleState;
                if (state == null)
                    continue;
                foreach (Vector2I coord in state.CollectModifiedAndDeletedCellCoords())
                    cellKeySet.Add(coord);
            }
            if (cellKeySet.Count > 0)
            {
                var sortedCoords = new List<Vector2I>(cellKeySet);
                sortedCoords.Sort(CompareCoords);
                scope.CellCoords = sortedCoords;
            }
            return scope;
        }

        foreach (BattleFatalInterceptPreviewBranch branch in branches)
        {
            BattleState state = branch?.BattleState;
            if (state == null)
                continue;
            state.AppendModifiedAndDeletedUnitIdsTo(unitKeySet);
            foreach (Vector2I coord in state.CollectModifiedAndDeletedCellCoords())
                cellKeySet.Add(coord);
        }

        var sortedCellCoords = new List<Vector2I>(cellKeySet);
        sortedCellCoords.Sort(CompareCoords);

        scope.UseSharedRootDelta = true;
        scope.UnitIds = SortUnitIds(unitKeySet, scope.NameTexts);
        scope.CellCoords = sortedCellCoords;
        return scope;
    }

    private static StringName[] SortUnitIds(ICollection<StringName> unitIds,
        Dictionary<StringName, string> nameTexts)
    {
        var ids = new StringName[unitIds.Count];
        var names = new string[ids.Length];
        unitIds.CopyTo(ids, 0);
        for (int index = 0; index < ids.Length; index++)
        {
            StringName id = ids[index];
            if (!nameTexts.TryGetValue(id, out string name))
                nameTexts.Add(id, name = id.ToString());
            names[index] = name;
        }
        Array.Sort(names, ids, StringComparer.Ordinal);
        return ids;
    }

    internal static string Build(BattleFatalInterceptPreviewBranch branch, SignatureScope scope = null) =>
        BuildHash(branch, scope).ToString("X32");

    internal static UInt128 BuildHash(BattleFatalInterceptPreviewBranch branch, SignatureScope scope = null)
    {
        BattleState state = branch?.BattleState;
        if (state == null)
            return 0;

        var nameTexts = scope?.NameTexts ?? new Dictionary<StringName, string>();
        using var writer = new BattlePreviewSignatureWriter(nameTexts);
        writer.Append(state.battle_id);
        writer.Append(state.GetEnvironmentSnapshot()?.WorldStep ?? -1);
        writer.AppendValue(state.PredeterminedRolls.ToPlainSnapshot());
        writer.AppendValue(state.CaptureTemporarySkillModes());
        writer.AppendValue(state.CaptureEquipmentResourcePlainSnapshot());
        writer.AppendValue(state.EquipmentRetaliationState.ToPlainSnapshot());
        writer.BeginSequence();
        foreach (var usage in state.CaptureEquipmentPeriodUses())
        {
            writer.Append((int)usage.Key.Owner.Kind);
            writer.Append(usage.Key.Owner.PrimaryId);
            writer.Append(usage.Key.Owner.SecondaryId);
            writer.Append(usage.Key.UsageId);
            writer.Append(usage.UsedCount);
            writer.Append(usage.CooldownUntilTu);
        }
        writer.EndSequence();

        writer.BeginSequence();
        if (branch.RootDamageState != null)
            foreach (string reservation in branch.RootDamageState.CaptureReservations())
                writer.Append(reservation);
        writer.EndSequence();

        IReadOnlyList<StringName> unitIds = scope?.UseSharedRootDelta == true
            ? scope.UnitIds
            : SortUnitIds(state.GetUnitIdsTyped(), nameTexts);
        writer.BeginSequence();
        foreach (StringName unitId in unitIds)
        {
            writer.Append(unitId);
            if (!state.TryResolveUnitReadOnly(unitId, out BattleUnitState unit) || unit == null)
            {
                writer.AppendNull();
                continue;
            }

            BattlePreviewCopyDiagnostics.RecordSignatureUnitSerialized();
            writer.BeginSequence();
            unit.AppendDamagePreviewSignature(state, writer);
            writer.EndSequence();
        }
        writer.EndSequence();

        writer.BeginSequence();
        if (scope != null)
        {
            foreach (Vector2I coord in scope.CellCoords)
            {
                writer.Append(coord);
                if (!state.TryResolveCellReadOnly(coord, out BattleCellState cell) || cell == null)
                {
                    writer.AppendNull();
                    continue;
                }

                writer.BeginSequence();
                writer.Append(cell.base_terrain);
                writer.Append(cell.current_height);
                writer.Append(cell.passable);
                writer.Append(cell.occupant_unit_id);
                writer.AppendNames(cell.terrain_effect_ids);
                writer.BeginSequence();
                if (cell.timed_terrain_effects != null)
                {
                    foreach (BattleTerrainEffectState timed in cell.timed_terrain_effects)
                    {
                        if (timed == null)
                            continue;
                        writer.Append(timed.field_instance_id);
                        writer.Append(timed.effect_id);
                        writer.Append(timed.remaining_tu);
                        writer.Append(timed.move_cost_delta);
                    }
                }
                writer.EndSequence();
                writer.EndSequence();
            }
        }
        writer.EndSequence();

        writer.BeginSequence();
        if (scope?.IncludeEquipmentTargetMarks ?? state.EquipmentTargetMarkCount > 0)
        {
            var marks = new List<BattleEquipmentTargetMarkState>(state.GetEquipmentTargetMarksTyped());
            marks.Sort((left, right) =>
            {
                int comparison = CompareNames(left.SourceUnitId, right.SourceUnitId);
                if (comparison != 0) return comparison;
                comparison = CompareNames(left.SourceEquipmentInstanceId, right.SourceEquipmentInstanceId);
                if (comparison != 0) return comparison;
                comparison = CompareNames(left.BindingId, right.BindingId);
                if (comparison != 0) return comparison;
                comparison = CompareNames(left.StateKey, right.StateKey);
                if (comparison != 0) return comparison;
                return CompareNames(left.TargetUnitId, right.TargetUnitId);
            });
            foreach (BattleEquipmentTargetMarkState mark in marks)
            {
                writer.Append(mark.SourceUnitId);
                writer.Append(mark.SourceEquipmentInstanceId);
                writer.Append(mark.BindingId);
                writer.Append(mark.StateKey);
                writer.Append(mark.TargetUnitId);
                writer.Append(mark.ExpiresAtTu);
            }
        }
        writer.EndSequence();

        writer.BeginSequence();
        if (scope?.IncludeLayeredBarriers ?? state.LayeredBarrierFieldCount > 0)
        {
            foreach (var entry in state.SnapshotLayeredBarrierEntriesReadOnly())
            {
                writer.Append(entry.Key);
                writer.Append(entry.Value?.SourceUnitId);
                writer.Append(entry.Value?.RadiusCells ?? 0);
                writer.Append(entry.Value?.AnchorCoord ?? default);
                writer.BeginSequence();
                if (entry.Value != null)
                {
                    foreach (BattleBarrierLayerState layer in entry.Value.GetLayersTyped())
                    {
                        if (layer == null)
                            continue;
                        writer.Append(layer.LayerId);
                        writer.Append(layer.Broken);
                    }
                }
                writer.EndSequence();
            }
        }
        writer.EndSequence();

        writer.BeginSequence();
        if (scope?.IncludeTemporaryEdgeFeatures ?? state.TemporaryEdgeFeatureCount > 0)
        {
            foreach (BattleTemporaryEdgeFeatureState feature in state.GetTemporaryEdgeFeaturesTyped())
            {
                writer.Append(feature.OriginCoord);
                writer.Append(feature.Direction);
                writer.Append(feature.SourceUnitId);
                writer.Append(feature.ExpiresAtTu);
                writer.Append(feature.Feature?.feature_kind);
            }
        }
        writer.EndSequence();
        return writer.Finish();

        int CompareNames(StringName left, StringName right) =>
            string.CompareOrdinal(writer.GetNameText(left), writer.GetNameText(right));
    }

    private static int CompareCoords(Vector2I left, Vector2I right)
    {
        int yCompare = left.Y.CompareTo(right.Y);
        return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
    }
}

internal sealed class BattleDamagePreviewScoreResult
{
    internal IReadOnlyList<BattleEquipmentAbilityActionPreviewResult> EquipmentActionPreviews { get; private set; } = Array.Empty<BattleEquipmentAbilityActionPreviewResult>();
    internal bool Applied { get; private set; }
    internal StringName RollMode { get; private set; }
    internal StringName SaveMode { get; private set; }
    internal int PreSaveDamage { get; private set; }
    internal int PostSaveDamage { get; private set; }
    internal int HpDamage { get; private set; }
    internal int Damage { get; private set; }
    internal int IncomingBudgetDamage { get; private set; }
    internal int ShieldAbsorbed { get; private set; }
    internal int TemporaryHpAbsorbed { get; private set; }
    internal StringName ResourceTransferKind { get; private set; }
    internal int ResourceDrained { get; private set; }
    internal int ResourceRestored { get; private set; }
    internal bool ShieldBroken { get; private set; }
    internal int ShieldHpBefore { get; private set; }
    internal int ShieldHpAfter { get; private set; }
    internal bool StableLethal { get; private set; }
    internal int LethalProbabilityBasisPoints { get; private set; }
    internal int FatalInterceptProbabilityBasisPoints { get; private set; }
    internal int ExpectedSurvivalHp { get; private set; }
    internal string ErrorCode { get; private set; } = "";
    internal BattleDamagePreviewSaveEstimate SaveEstimate { get; private set; } =
        BattleDamagePreviewSaveEstimate.None(0);
    internal IReadOnlyList<object> Diagnostics { get; private set; } = Array.Empty<object>();

    internal static BattleDamagePreviewScoreResult Empty() => Create();

    internal static BattleDamagePreviewScoreResult Create(
        bool applied = false,
        StringName rollMode = default,
        StringName saveMode = default,
        int preSaveDamage = 0,
        int postSaveDamage = 0,
        int hpDamage = 0,
        int damage = 0,
        int incomingBudgetDamage = 0,
        int shieldAbsorbed = 0,
        int temporaryHpAbsorbed = 0,
        StringName resourceTransferKind = default,
        int resourceDrained = 0,
        int resourceRestored = 0,
        bool shieldBroken = false,
        int shieldHpBefore = 0,
        int shieldHpAfter = 0,
        bool stableLethal = false,
        int lethalProbabilityBasisPoints = 0,
        int fatalInterceptProbabilityBasisPoints = 0,
        int expectedSurvivalHp = 0,
        string errorCode = "",
        BattleDamagePreviewSaveEstimate saveEstimate = null,
        IReadOnlyList<object> diagnostics = null,
        IReadOnlyList<BattleEquipmentAbilityActionPreviewResult> equipmentActionPreviews = null
    )
    {
        return new BattleDamagePreviewScoreResult
        {
            Applied = applied,
            RollMode = rollMode,
            SaveMode = saveMode,
            PreSaveDamage = Math.Max(preSaveDamage, 0),
            PostSaveDamage = Math.Max(postSaveDamage, 0),
            HpDamage = Math.Max(hpDamage, 0),
            Damage = Math.Max(damage, 0),
            IncomingBudgetDamage = Math.Max(incomingBudgetDamage, 0),
            ShieldAbsorbed = Math.Max(shieldAbsorbed, 0),
            TemporaryHpAbsorbed = Math.Max(temporaryHpAbsorbed, 0),
            ResourceTransferKind = resourceTransferKind,
            ResourceDrained = Math.Max(resourceDrained, 0),
            ResourceRestored = Math.Max(resourceRestored, 0),
            ShieldBroken = shieldBroken,
            ShieldHpBefore = Math.Max(shieldHpBefore, 0),
            ShieldHpAfter = Math.Max(shieldHpAfter, 0),
            StableLethal = stableLethal,
            LethalProbabilityBasisPoints = Math.Clamp(
                lethalProbabilityBasisPoints,
                0,
                10000
            ),
            FatalInterceptProbabilityBasisPoints = Math.Clamp(
                fatalInterceptProbabilityBasisPoints,
                0,
                10000
            ),
            ExpectedSurvivalHp = Math.Max(expectedSurvivalHp, 0),
            ErrorCode = errorCode ?? "",
            SaveEstimate = saveEstimate ?? BattleDamagePreviewSaveEstimate.None(preSaveDamage),
            Diagnostics = diagnostics ?? Array.Empty<object>(),
            EquipmentActionPreviews = equipmentActionPreviews ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>(),
        };
    }
}

public sealed record BattleWeightedStatusOutcomePreviewData(
    StringName OutcomeId,
    StringName StatusId,
    string DisplayName,
    int Weight,
    int TotalWeight,
    int ConditionalProbabilityBasisPoints,
    int ApplicationProbabilityBasisPoints,
    int DurationTu,
    int Power,
    int AttackRollPenalty,
    bool LockCounterattack,
    bool LockGuard,
    bool LockDodgeBonus,
    bool LockCrit
);

public sealed class BattleDamagePreviewSaveEstimate
{
    public bool HasSave { get; private set; }
    public int DamageBeforeSave { get; private set; }
    public int DamageAfterSave { get; private set; }
    public int DamageAfterSaveEstimate { get; private set; }
    public int DamageAfterSaveWorst { get; private set; }
    public int DamageOnSaveFailure { get; private set; }
    public int DamageOnSaveSuccess { get; private set; }
    public bool SavePartialOnSuccess { get; private set; }
    public int SaveSuccessProbabilityBasisPoints { get; private set; }
    public int SaveSuccessRatePercent { get; private set; }
    public int SaveFailureProbabilityBasisPoints { get; private set; }
    public int Dc { get; private set; }
    public string Ability { get; private set; } = "";
    public string SaveTag { get; private set; } = "";
    public string AdvantageState { get; private set; } = "";
    public int AbilityValue { get; private set; }
    public int AbilityModifier { get; private set; }
    public int Bonus { get; private set; }
    public bool Immune { get; private set; }
    public int PredeterminedNaturalRoll { get; private set; }
    public bool RerollLockedByPredetermined => PredeterminedNaturalRoll > 0;
    public IReadOnlyList<BattleSaveSource> Sources { get; private set; } =
        Array.Empty<BattleSaveSource>();
    public IReadOnlyList<BattleWeightedStatusOutcomePreviewData> SaveFailureStatusOutcomes
    {
        get;
        private set;
    } = Array.Empty<BattleWeightedStatusOutcomePreviewData>();

    public static BattleDamagePreviewSaveEstimate Create(
        bool hasSave,
        int damageBeforeSave,
        int damageAfterSave,
        int damageAfterSaveEstimate,
        int damageAfterSaveWorst,
        int damageOnSaveFailure,
        int damageOnSaveSuccess,
        bool savePartialOnSuccess,
        int saveSuccessProbabilityBasisPoints,
        int saveSuccessRatePercent,
        int saveFailureProbabilityBasisPoints,
        int dc,
        string ability,
        string saveTag,
        string advantageState,
        int abilityValue,
        int abilityModifier,
        int bonus,
        bool immune,
        IReadOnlyList<BattleSaveSource> sources,
        IReadOnlyList<BattleWeightedStatusOutcomePreviewData> saveFailureStatusOutcomes = null,
        int predeterminedNaturalRoll = 0
    )
    {
        return new BattleDamagePreviewSaveEstimate
        {
            HasSave = hasSave,
            DamageBeforeSave = Math.Max(damageBeforeSave, 0),
            DamageAfterSave = Math.Max(damageAfterSave, 0),
            DamageAfterSaveEstimate = Math.Max(damageAfterSaveEstimate, 0),
            DamageAfterSaveWorst = Math.Max(damageAfterSaveWorst, 0),
            DamageOnSaveFailure = Math.Max(damageOnSaveFailure, 0),
            DamageOnSaveSuccess = Math.Max(damageOnSaveSuccess, 0),
            SavePartialOnSuccess = savePartialOnSuccess,
            SaveSuccessProbabilityBasisPoints = Math.Max(saveSuccessProbabilityBasisPoints, 0),
            SaveSuccessRatePercent = Math.Max(saveSuccessRatePercent, 0),
            SaveFailureProbabilityBasisPoints = Math.Max(saveFailureProbabilityBasisPoints, 0),
            Dc = dc,
            Ability = ability ?? "",
            SaveTag = saveTag ?? "",
            AdvantageState = advantageState ?? "",
            AbilityValue = abilityValue,
            AbilityModifier = abilityModifier,
            Bonus = bonus,
            Immune = immune,
            PredeterminedNaturalRoll = Math.Clamp(predeterminedNaturalRoll, 0, 20),
            Sources = sources ?? Array.Empty<BattleSaveSource>(),
            SaveFailureStatusOutcomes = saveFailureStatusOutcomes != null
                ? new List<BattleWeightedStatusOutcomePreviewData>(
                    saveFailureStatusOutcomes
                ).AsReadOnly()
                : Array.Empty<BattleWeightedStatusOutcomePreviewData>(),
        };
    }

    public static BattleDamagePreviewSaveEstimate None(int damageBeforeSave)
    {
        int normalizedDamage = Math.Max(damageBeforeSave, 0);
        return Create(
            false,
            normalizedDamage,
            normalizedDamage,
            normalizedDamage,
            normalizedDamage,
            normalizedDamage,
            normalizedDamage,
            false,
            0,
            0,
            10000,
            0,
            "",
            "",
            "",
            0,
            0,
            0,
            false,
            Array.Empty<BattleSaveSource>()
        );
    }

    internal Dictionary<string, object> ToTraceDictionary()
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["has_save"] = HasSave,
            ["damage_before_save"] = DamageBeforeSave,
            ["damage_after_save"] = DamageAfterSave,
            ["damage_after_save_estimate"] = DamageAfterSaveEstimate,
            ["damage_after_save_worst"] = DamageAfterSaveWorst,
        };
        if (!HasSave)
        {
            return result;
        }
        result["damage_on_save_failure"] = DamageOnSaveFailure;
        result["damage_on_save_success"] = DamageOnSaveSuccess;
        result["save_partial_on_success"] = SavePartialOnSuccess;
        result["save_success_probability_basis_points"] = SaveSuccessProbabilityBasisPoints;
        result["save_success_rate_percent"] = SaveSuccessRatePercent;
        result["save_failure_probability_basis_points"] = SaveFailureProbabilityBasisPoints;
        result["dc"] = Dc;
        result["ability"] = Ability ?? "";
        result["save_tag"] = SaveTag ?? "";
        result["advantage_state"] = AdvantageState ?? "";
        result["ability_value"] = AbilityValue;
        result["ability_modifier"] = AbilityModifier;
        result["bonus"] = Bonus;
        result["immune"] = Immune;
        result["predetermined_natural_roll"] = PredeterminedNaturalRoll;
        result["reroll_locked_by_predetermined"] = RerollLockedByPredetermined;
        result["sources"] = BuildTraceSaveSourceList(Sources);
        result["save_failure_status_outcomes"] =
            BuildTraceWeightedStatusOutcomeList(SaveFailureStatusOutcomes);
        return result;
    }

    private static List<object> BuildTraceWeightedStatusOutcomeList(
        IReadOnlyList<BattleWeightedStatusOutcomePreviewData> outcomes
    )
    {
        var result = new List<object>();
        foreach (
            BattleWeightedStatusOutcomePreviewData outcome in
                outcomes ?? Array.Empty<BattleWeightedStatusOutcomePreviewData>()
        )
        {
            if (outcome == null)
                continue;
            result.Add(
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["outcome_id"] = outcome.OutcomeId,
                    ["status_id"] = outcome.StatusId,
                    ["display_name"] = outcome.DisplayName ?? "",
                    ["weight"] = outcome.Weight,
                    ["total_weight"] = outcome.TotalWeight,
                    ["conditional_probability_basis_points"] =
                        outcome.ConditionalProbabilityBasisPoints,
                    ["application_probability_basis_points"] =
                        outcome.ApplicationProbabilityBasisPoints,
                    ["duration_tu"] = outcome.DurationTu,
                    ["power"] = outcome.Power,
                    ["attack_roll_penalty"] = outcome.AttackRollPenalty,
                    ["lock_counterattack"] = outcome.LockCounterattack,
                    ["lock_guard"] = outcome.LockGuard,
                    ["lock_dodge_bonus"] = outcome.LockDodgeBonus,
                    ["lock_crit"] = outcome.LockCrit,
                }
            );
        }
        return result;
    }

    private static List<object> BuildTraceSaveSourceList(IReadOnlyList<BattleSaveSource> sources)
    {
        var result = new List<object>();
        if (sources == null)
        {
            return result;
        }
        foreach (BattleSaveSource source in sources)
        {
            result.Add(source.ToTraceDictionary());
        }
        return result;
    }
}

public sealed class BattleDamagePreviewResult
{
    public bool Applied { get; private set; }
    public StringName RollMode { get; private set; }
    public StringName SaveMode { get; private set; }
    public int PreSaveDamage { get; private set; }
    public int PostSaveDamage { get; private set; }
    public int HpDamage { get; private set; }
    public int Damage { get; private set; }
    public int IncomingBudgetDamage { get; private set; }
    public int ShieldAbsorbed { get; private set; }
    public int TemporaryHpAbsorbed { get; private set; }
    public StringName ResourceTransferKind { get; private set; }
    public int ResourceDrained { get; private set; }
    public int ResourceRestored { get; private set; }
    public bool ShieldBroken { get; private set; }
    public int ShieldHpBefore { get; private set; }
    public int ShieldHpAfter { get; private set; }
    public bool StableLethal { get; private set; }
    public int LethalProbabilityBasisPoints { get; private set; }
    public int FatalInterceptProbabilityBasisPoints { get; private set; }
    public int ExpectedSurvivalHp { get; private set; }
    public string ErrorCode { get; private set; } = "";
    public IReadOnlyDictionary<string, object> DamageOutcome { get; private set; } =
        new Dictionary<string, object>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, object> DamageResult { get; private set; } =
        new Dictionary<string, object>(StringComparer.Ordinal);
    public BattleDamagePreviewSaveEstimate SaveEstimate { get; private set; } =
        BattleDamagePreviewSaveEstimate.None(0);
    public IReadOnlyList<BattleDamagePreviewSaveEstimate> SaveEstimates { get; private set; } =
        Array.Empty<BattleDamagePreviewSaveEstimate>();
    public IReadOnlyList<object> DamageEvents { get; private set; } = Array.Empty<object>();
    public IReadOnlyList<object> Diagnostics { get; private set; } = Array.Empty<object>();
    public IReadOnlyList<StringName> RemovedStatusEffectIds { get; private set; } =
        Array.Empty<StringName>();
    public BattleUnitState SourcePreviewAfter { get; private set; }
    public BattleUnitState TargetPreviewAfter { get; private set; }
    internal BattleFatalInterceptPreviewResult FatalInterceptPreview { get; private set; }
    internal IReadOnlyList<BattleEquipmentAbilityActionPreviewResult> EquipmentActionPreviews
    {
        get;
        private set;
    } = Array.Empty<BattleEquipmentAbilityActionPreviewResult>();

    public static BattleDamagePreviewResult Empty() => Create();

    public static BattleDamagePreviewResult Create(
        bool applied = false,
        StringName rollMode = default,
        StringName saveMode = default,
        int preSaveDamage = 0,
        int postSaveDamage = 0,
        int hpDamage = 0,
        int damage = 0,
        int incomingBudgetDamage = 0,
        int shieldAbsorbed = 0,
        int temporaryHpAbsorbed = 0,
        StringName resourceTransferKind = default,
        int resourceDrained = 0,
        int resourceRestored = 0,
        bool shieldBroken = false,
        int shieldHpBefore = 0,
        int shieldHpAfter = 0,
        bool stableLethal = false,
        int lethalProbabilityBasisPoints = 0,
        int fatalInterceptProbabilityBasisPoints = 0,
        int expectedSurvivalHp = 0,
        string errorCode = "",
        IReadOnlyDictionary<string, object> damageOutcome = null,
        IReadOnlyDictionary<string, object> damageResult = null,
        BattleDamagePreviewSaveEstimate saveEstimate = null,
        IReadOnlyList<BattleDamagePreviewSaveEstimate> saveEstimates = null,
        IReadOnlyList<object> damageEvents = null,
        IReadOnlyList<object> diagnostics = null,
        IReadOnlyList<StringName> removedStatusEffectIds = null,
        BattleUnitState sourcePreviewAfter = null,
        BattleUnitState targetPreviewAfter = null,
        BattleFatalInterceptPreviewResult fatalInterceptPreview = null,
        IReadOnlyList<BattleEquipmentAbilityActionPreviewResult> equipmentActionPreviews = null
    )
    {
        return new BattleDamagePreviewResult
        {
            Applied = applied,
            RollMode = rollMode,
            SaveMode = saveMode,
            PreSaveDamage = Math.Max(preSaveDamage, 0),
            PostSaveDamage = Math.Max(postSaveDamage, 0),
            HpDamage = Math.Max(hpDamage, 0),
            Damage = Math.Max(damage, 0),
            IncomingBudgetDamage = Math.Max(incomingBudgetDamage, 0),
            ShieldAbsorbed = Math.Max(shieldAbsorbed, 0),
            TemporaryHpAbsorbed = Math.Max(temporaryHpAbsorbed, 0),
            ResourceTransferKind = resourceTransferKind,
            ResourceDrained = Math.Max(resourceDrained, 0),
            ResourceRestored = Math.Max(resourceRestored, 0),
            ShieldBroken = shieldBroken,
            ShieldHpBefore = Math.Max(shieldHpBefore, 0),
            ShieldHpAfter = Math.Max(shieldHpAfter, 0),
            StableLethal = stableLethal,
            LethalProbabilityBasisPoints = Math.Clamp(
                lethalProbabilityBasisPoints,
                0,
                10000
            ),
            FatalInterceptProbabilityBasisPoints = Math.Clamp(
                fatalInterceptProbabilityBasisPoints,
                0,
                10000
            ),
            ExpectedSurvivalHp = Math.Max(expectedSurvivalHp, 0),
            ErrorCode = errorCode ?? "",
            DamageOutcome = CloneTraceDictionary(damageOutcome),
            DamageResult = CloneTraceDictionary(damageResult),
            SaveEstimate = saveEstimate ?? BattleDamagePreviewSaveEstimate.None(preSaveDamage),
            SaveEstimates = saveEstimates ?? Array.Empty<BattleDamagePreviewSaveEstimate>(),
            DamageEvents = CloneTraceObjectList(damageEvents),
            Diagnostics = CloneTraceObjectList(diagnostics),
            RemovedStatusEffectIds = removedStatusEffectIds == null
                ? Array.Empty<StringName>()
                : new List<StringName>(removedStatusEffectIds).AsReadOnly(),
            SourcePreviewAfter = sourcePreviewAfter,
            TargetPreviewAfter = targetPreviewAfter,
            FatalInterceptPreview = fatalInterceptPreview,
            EquipmentActionPreviews = equipmentActionPreviews
                ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>(),
        };
    }

    private static List<object> CloneTraceObjectList(IEnumerable<object> values)
    {
        var result = new List<object>();
        if (values == null)
        {
            return result;
        }
        foreach (object value in values)
        {
            result.Add(CloneTraceObject(value));
        }
        return result;
    }

    private static object CloneTraceObject(object value)
    {
        return value switch
        {
            null => "",
            string text => text,
            StringName name => name,
            bool flag => flag,
            int intValue => intValue,
            long longValue => longValue,
            float floatValue => floatValue,
            double doubleValue => doubleValue,
            Vector2I coord => coord,
            IReadOnlyDictionary<string, object> dictionary => CloneTraceDictionary(dictionary),
            System.Collections.IDictionary dictionary => CloneUntypedTraceDictionary(dictionary),
            IEnumerable<object> values => CloneTraceObjectList(values),
            System.Collections.IEnumerable values when value is not string => CloneTraceEnumerable(values),
            _ => value,
        };
    }

    private static Dictionary<string, object> CloneTraceDictionary(
        IReadOnlyDictionary<string, object> source
    )
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (source == null)
        {
            return result;
        }
        foreach (KeyValuePair<string, object> entry in source)
        {
            if (!string.IsNullOrEmpty(entry.Key))
            {
                result[entry.Key] = CloneTraceObject(entry.Value);
            }
        }
        return result;
    }

    private static Dictionary<string, object> CloneUntypedTraceDictionary(
        System.Collections.IDictionary source
    )
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (source == null)
        {
            return result;
        }
        foreach (System.Collections.DictionaryEntry entry in source)
        {
            string key = entry.Key switch
            {
                null => "",
                StringName name => name.ToString(),
                _ => entry.Key.ToString(),
            };
            if (!string.IsNullOrEmpty(key))
            {
                result[key] = CloneTraceObject(entry.Value);
            }
        }
        return result;
    }

    private static List<object> CloneTraceEnumerable(System.Collections.IEnumerable values)
    {
        var result = new List<object>();
        if (values == null)
        {
            return result;
        }
        foreach (object value in values)
        {
            result.Add(CloneTraceObject(value));
        }
        return result;
    }
}
