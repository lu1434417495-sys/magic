using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleBarrierPreviewSession
{
    private readonly Dictionary<StringName, BattleBarrierInstanceState> _barriers;

    internal BattleBarrierPreviewSession(
        IReadOnlyList<StringName> orderedBarrierKeys,
        Dictionary<StringName, BattleBarrierInstanceState> barriers
    )
    {
        OrderedBarrierKeys = orderedBarrierKeys ?? System.Array.Empty<StringName>();
        _barriers = barriers ?? new Dictionary<StringName, BattleBarrierInstanceState>();
    }

    internal IReadOnlyList<StringName> OrderedBarrierKeys { get; }

    internal bool TryGetBarrier(
        StringName barrierKey,
        out BattleBarrierInstanceState barrier
    ) => _barriers.TryGetValue(barrierKey, out barrier);

    internal void PutBarrier(StringName barrierKey, BattleBarrierInstanceState barrier)
    {
        if (barrierKey != "" && barrier != null)
            _barriers[barrierKey] = barrier;
    }
}

internal readonly record struct BattleBarrierPassageResult(bool Applied, bool Stopped)
{
}

internal readonly record struct BattleLayeredBarrierApplyResult(
    bool Applied,
    StringName BarrierInstanceId,
    IReadOnlyList<string> LogLines,
    StringName ErrorCode
)
{
    internal static BattleLayeredBarrierApplyResult Empty() =>
        new(false, "", System.Array.Empty<string>(), "");

    internal static BattleLayeredBarrierApplyResult Failure(
        StringName errorCode,
        string message
    ) =>
        new(
            false,
            "",
            string.IsNullOrEmpty(message) ? System.Array.Empty<string>() : new[] { message },
            errorCode
        );
}

internal partial class BattleBarrierService
{
    private const int DEFAULT_DURATION_TU = 120;
    private const int DEFAULT_SAVE_DC = 16;
    private static readonly StringName VerticalMeteorSwarmProfileId = "meteor_swarm";

    private readonly record struct BarrierApplyParams(
        StringName ProfileId,
        int RadiusCellsOverride,
        StringName AreaPatternOverride,
        int DurationTuOverride,
        int SaveDcOverride
    )
    {
        public static BarrierApplyParams FromEffect(CombatEffectDefinition effectDefinition)
        {
            LayeredBarrierEffectPayloadDefinition payload =
                effectDefinition?.Payload as LayeredBarrierEffectPayloadDefinition;
            return new BarrierApplyParams(
                payload?.ProfileId ?? new StringName(""),
                payload?.RadiusCells ?? 0,
                payload?.AreaPattern ?? new StringName(""),
                effectDefinition?.DurationTu ?? 0,
                payload?.SaveDc ?? DEFAULT_SAVE_DC
            );
        }
    }

    private WeakReference<BattleRuntimeModule> _runtimeRef;
    private IReadOnlyDictionary<StringName, BarrierProfileDefinition> _profileDefinitions;
    private BattleBarrierOutcomeResolver _outcomeResolver = new();
    private bool _disposed;

    internal void Setup(
        BattleRuntimeModule runtime,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> profileDefinitions
    )
    {
        ArgumentNullException.ThrowIfNull(profileDefinitions);
        _runtimeRef = runtime != null ? new WeakReference<BattleRuntimeModule>(runtime) : null;
        _profileDefinitions = profileDefinitions;
        _outcomeResolver.Setup(runtime);
    }

    internal void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _outcomeResolver?.Dispose();
        _profileDefinitions = null;
        _outcomeResolver = null;
        _runtimeRef = null;
    }

    internal BattleLayeredBarrierApplyResult ApplyLayeredBarrierEffectResult(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatEffectDefinition effectDefinition,
        BattleEventBatch batch
    )
    {
        var runtime = _ResolveRuntime();
        if (
            runtime == null
            || runtime._state == null
            || sourceUnit == null
            || effectDefinition == null
        )
            return BattleLayeredBarrierApplyResult.Empty();
        BarrierApplyParams effectParams = BarrierApplyParams.FromEffect(effectDefinition);
        var profileId = effectParams.ProfileId;
        if (
            _profileDefinitions == null
            || !_profileDefinitions.TryGetValue(
                profileId,
                out BarrierProfileDefinition profile
            )
        )
        {
            string profileLabel = profileId != "" ? profileId.ToString() : "<empty>";
            string message =
                $"Layered barrier profile '{profileLabel}' is unavailable; the effect cannot be applied.";
            GameLog.Error(message, "battle.barrier.profile_missing", "battle");
            _AppendLog(batch, message);
            return BattleLayeredBarrierApplyResult.Failure(
                "barrier_profile_missing",
                message
            );
        }

        var anchorUnit = targetUnit != null ? targetUnit : sourceUnit;
        var radiusCells = Mathf.Max(
            effectParams.RadiusCellsOverride > 0
                ? effectParams.RadiusCellsOverride
                : profile.RadiusCells,
            1
        );
        var areaPattern =
            effectParams.AreaPatternOverride != ""
                ? effectParams.AreaPatternOverride
                : profile.AreaPattern;
        if (areaPattern == "")
            areaPattern = profile.AreaPattern;
        var durationTu = effectDefinition.DurationTu;
        if (durationTu <= 0)
            durationTu = Mathf.Max(
                effectParams.DurationTuOverride > 0
                    ? effectParams.DurationTuOverride
                    : profile.DurationTu,
                0
            );
        if (durationTu <= 0)
            durationTu = DEFAULT_DURATION_TU;
        var saveDc = _ResolveBarrierSaveDc(sourceUnit, effectDefinition, effectParams);
        var instanceId = _BuildBarrierInstanceId(sourceUnit, skillDefinition, profile);
        var instance = new BattleBarrierInstanceState();
        instance.BarrierInstanceId = instanceId;
        instance.ProfileId = profile.ProfileId;
        instance.DisplayName = profile.DisplayName;
        instance.SourceUnitId = sourceUnit.unit_id;
        instance.SourceSkillId = skillDefinition != null ? skillDefinition.SkillId : "";
        instance.AnchorMode = profile.AnchorModeKind;
        instance.AnchorCoord = anchorUnit.GetAnchorCoord();
        instance.RadiusCells = radiusCells;
        instance.AreaPattern = areaPattern;
        instance.RemainingTu = durationTu;
        instance.CreatedTu = _GetCurrentTu();
        instance.SaveDc = saveDc;
        instance.CatchAllProjectedEffects = profile.CatchAllProjectedEffects;
        instance.SetLayers(_BuildLayers(profile, saveDc));

        var previousVisual = TryReadBarrier(instanceId, out var previous) ? CaptureVisual(previous) : null;
        _PutBarrier(instanceId, instance);
        var visual = CaptureVisual(instance);
        batch?.AddActionPresentation(new BattleBarrierPresentation(BattleBarrierPresentationKind.Created,
            previousVisual, visual, "", instance.AnchorCoord, visual.AnchorHeight,
            BattleActionUnitSnapshotCapture.Snapshot(runtime._state, sourceUnit),
            BattleActionUnitSnapshotCapture.Snapshot(runtime._state, sourceUnit)));
        _AppendChangedCoords(batch, _GetBarrierCoords(instance));
        string areaLabel = BattleTypedNames.ToAreaPattern(areaPattern) == BattleAreaPattern.Square
            ? $"{radiusCells * 2 + 1}×{radiusCells * 2 + 1} 格正方形" : $"半径 {radiusCells} 格";
        var line =
            $"{sourceUnit.display_name} 创造{_GetBarrierLabel(instance)}，固定在 ({anchorUnit.GetAnchorCoord().X}, {anchorUnit.GetAnchorCoord().Y})，{areaLabel}。";
        _AppendLog(batch, line);
        return new BattleLayeredBarrierApplyResult(true, instanceId, new[] { line }, "");
    }

    internal void AdvanceBarrierDurations(int elapsedTu, BattleEventBatch batch)
    {
        var runtime = _ResolveRuntime();
        if (runtime == null || runtime._state == null || elapsedTu <= 0)
            return;
        var expiredIds = new StringNameList();
        foreach (StringName barrierKey in _SortedBarrierKeys())
        {
            if (!TryReadBarrier(barrierKey, out BattleBarrierInstanceState barrier))
                continue;
            var remaining = barrier.RemainingTu - elapsedTu;
            barrier.RemainingTu = remaining;
            _PutBarrier(barrierKey, barrier);
            if (remaining <= 0)
                expiredIds.Add(barrierKey);
        }
        foreach (StringName barrierId in expiredIds)
        {
            TryReadBarrier(barrierId, out BattleBarrierInstanceState barrier);
            _AppendChangedCoords(batch, _GetBarrierCoords(barrier));
            _RemoveBarrier(barrierId);
            var visual = CaptureVisual(barrier);
            if (visual.ActiveLayerCount > 0)
                batch?.AddActionPresentation(new BattleBarrierPresentation(BattleBarrierPresentationKind.Expired,
                    visual, null, "", visual.Anchor, visual.AnchorHeight));
            _AppendLog(batch, $"{_GetBarrierLabel(barrier)} {barrierId} 消散。");
        }
    }

    internal BattleBarrierInteractionResult ResolveUnitBoundaryCrossingResult(
        BattleUnitState unitState,
        Vector2I fromCoord,
        Vector2I toCoord,
        BattleEventBatch batch
    )
    {
        bool applied = false;
        var passages = new List<BattleBarrierPresentation>();
        var runtime = _ResolveRuntime();
        if (
            runtime == null
            || runtime._state == null
            || unitState == null
            || !unitState.IsAlive()
        )
            return new BattleBarrierInteractionResult(false, false);
        foreach (StringName barrierKey in _SortedBarrierKeys())
        {
            if (!TryReadBarrier(barrierKey, out BattleBarrierInstanceState barrier))
                continue;
            var barrierCoords = _GetBarrierCoords(barrier);
            var fromFootprint = runtime._grid_service.GetFootprintCoords(
                fromCoord,
                unitState.GetFootprintSize()
            );
            var toFootprint = runtime._grid_service.GetFootprintCoords(
                toCoord,
                unitState.GetFootprintSize()
            );
            var transition = BattleBarrierGeometryService.ClassifyFootprintTransition(
                fromFootprint,
                toFootprint,
                barrierCoords
            );
            if (!transition.CrossesBoundary)
                continue;
            Vector2 point = PassagePoint(fromFootprint, toCoord - fromCoord, barrierCoords);
            if (_IsBarrierCreator(unitState, barrier))
            {
                if (batch != null && _GetActiveLayer(barrier) != null)
                    passages.Add(RecordPassage(unitState, barrier, "", point, fromCoord, toCoord, false,
                        BattleActionUnitSnapshotCapture.Snapshot(runtime._state, unitState), batch, creator: true));
                continue;
            }
            var passageResult = _ApplyBarrierPassage(unitState, barrier, batch, fromCoord, toCoord, point, passages);
            applied = applied || passageResult.Applied;
            if (passageResult.Stopped)
            {
                return new BattleBarrierInteractionResult(true, applied, Passages: passages.AsReadOnly());
            }
        }
        return new BattleBarrierInteractionResult(false, applied, Passages: passages.AsReadOnly());
    }

    internal bool HasUnitBoundaryBarrier(
        BattleUnitState unitState,
        Vector2I fromCoord,
        Vector2I toCoord
    ) =>
        BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(
            _GetBattleState(),
            _ResolveRuntime()?._grid_service,
            unitState,
            fromCoord,
            toCoord
        );

    internal bool HasActiveBarrierBoundaryBetween(
        Vector2I fromCoord,
        Vector2I toCoord
    ) =>
        BattleBarrierBoundaryRules.HasActiveBarrierBoundaryBetween(
            _GetBattleState(),
            _ResolveRuntime()?._grid_service,
            fromCoord,
            toCoord
        );

    internal BattleBarrierInteractionResult ResolveSkillBarrierInteractionResult(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        if (sourceUnit == null || targetUnit == null)
            return new BattleBarrierInteractionResult(false, false);
        return _ResolveProjectedEffectBarrierInteractionResult(
            sourceUnit,
            sourceUnit.GetAnchorCoord(),
            targetUnit.GetAnchorCoord(),
            targetUnit.display_name,
            skillDefinition,
            effectDefinitions,
            batch,
            commit: true,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleBarrierInteractionResult PreviewSkillBarrierInteractionResult(
        BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleBarrierPreviewSession previewSession = null,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        if (!sourceUnit.IsValid || !targetUnit.IsValid)
            return new BattleBarrierInteractionResult(false, false);
        return _ResolveProjectedEffectBarrierInteractionResult(
            sourceUnit.UnsafeUnitForReadOnlyRules,
            sourceUnit.Coord,
            targetUnit.Coord,
            targetUnit.DisplayName,
            skillDefinition,
            effectDefinitions,
            batch: null,
            commit: false,
            previewSession: previewSession,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleBarrierInteractionResult PreviewSkillBarrierInteractionBetweenCoordsResult(
        BattleUnitReadView sourceUnit,
        Vector2I effectOriginCoord,
        BattleUnitReadView targetUnit,
        Vector2I effectTargetCoord,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleBarrierPreviewSession previewSession = null,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        if (!sourceUnit.IsValid || !targetUnit.IsValid)
            return new BattleBarrierInteractionResult(false, false);
        return _ResolveProjectedEffectBarrierInteractionResult(
            sourceUnit.UnsafeUnitForReadOnlyRules,
            effectOriginCoord,
            effectTargetCoord,
            targetUnit.DisplayName,
            skillDefinition,
            effectDefinitions,
            batch: null,
            commit: false,
            previewSession: previewSession,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleBarrierPreviewSession BeginSkillBarrierPreviewSession()
    {
        IReadOnlyList<StringName> orderedBarrierKeys = _SortedBarrierKeys();
        var barriers = new Dictionary<StringName, BattleBarrierInstanceState>();
        foreach (StringName barrierKey in orderedBarrierKeys)
        {
            if (TryReadBarrier(barrierKey, out BattleBarrierInstanceState barrier))
                barriers[barrierKey] = barrier;
        }
        return new BattleBarrierPreviewSession(orderedBarrierKeys, barriers);
    }

    // The caller owns a detached command branch. Reuse the normal barrier preview
    // resolver, then carry only its layer changes into that branch's next random hop.
    internal bool ResolveDetachedPreviewBarrier(BattleState state, BattleUnitState actor, BattleUnitState target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects)
    {
        if (state == null || state.LayeredBarrierStore.Count == 0) return false;
        if (ReferenceEquals(state, _ResolveRuntime()?._state))
            throw new InvalidOperationException("Expected damage must own a detached barrier state.");
        var keys = state.LayeredBarrierStore.SortedKeys();
        var barriers = new Dictionary<StringName, BattleBarrierInstanceState>();
        foreach (var key in keys)
            if (state.LayeredBarrierStore.TryGet(key, out var barrier)) barriers[key] = barrier;
        var session = new BattleBarrierPreviewSession(keys, barriers);
        var result = _ResolveProjectedEffectBarrierInteractionResult(actor, actor.GetAnchorCoord(), target.GetAnchorCoord(),
            target.display_name, skill, effects, null, false, session, previewState: state);
        foreach (var key in keys)
            if (session.TryGetBarrier(key, out var barrier)) state.LayeredBarrierStore.Put(key, barrier);
        return result.Blocked;
    }

    internal BattleBarrierInteractionResult ResolveSkillBarrierInteractionFromCoordResult(
        BattleUnitState sourceUnit,
        Vector2I effectOriginCoord,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        if (sourceUnit == null || targetUnit == null)
            return new BattleBarrierInteractionResult(false, false);
        return _ResolveProjectedEffectBarrierInteractionResult(
            sourceUnit,
            effectOriginCoord,
            targetUnit.GetAnchorCoord(),
            targetUnit.display_name,
            skillDefinition,
            effectDefinitions,
            batch,
            commit: true,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleBarrierInteractionResult ResolveSkillBarrierInteractionBetweenCoordsResult(
        BattleUnitState sourceUnit,
        Vector2I effectOriginCoord,
        BattleUnitState targetUnit,
        Vector2I effectTargetCoord,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        if (sourceUnit == null || targetUnit == null)
            return new BattleBarrierInteractionResult(false, false);
        return _ResolveProjectedEffectBarrierInteractionResult(
            sourceUnit,
            effectOriginCoord,
            effectTargetCoord,
            targetUnit.display_name,
            skillDefinition,
            effectDefinitions,
            batch,
            commit: true,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleBarrierInteractionResult ResolveGroundBarrierInteractionResult(
        BattleUnitState sourceUnit,
        Vector2I targetCoord,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        return _ResolveProjectedEffectBarrierInteractionResult(
            sourceUnit,
            sourceUnit?.GetAnchorCoord() ?? new Vector2I(-1, -1),
            targetCoord,
            $"({targetCoord.X}, {targetCoord.Y})",
            skillDefinition,
            effectDefinitions,
            batch,
            commit: true,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleGroundEffectBarrierClipResult ResolveGroundEffectBarrierClipResult(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> unitEffectDefinitions,
        IReadOnlyList<CombatEffectDefinition> terrainEffectDefinitions,
        IReadOnlyList<Vector2I> effectCoords,
        BattleEventBatch batch,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        return _ResolveGroundEffectBarrierClipResult(
            sourceUnit,
            sourceUnit?.GetAnchorCoord() ?? new Vector2I(-1, -1),
            sourceUnit?.display_name ?? "",
            skillDefinition,
            unitEffectDefinitions,
            terrainEffectDefinitions,
            effectCoords,
            batch,
            commit: true,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleGroundEffectBarrierClipResult PreviewGroundEffectBarrierClipResult(
        BattleUnitReadView sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> unitEffectDefinitions,
        IReadOnlyList<CombatEffectDefinition> terrainEffectDefinitions,
        IReadOnlyList<Vector2I> effectCoords,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        return _ResolveGroundEffectBarrierClipResult(
            sourceUnit.IsValid ? sourceUnit.UnsafeUnitForReadOnlyRules : null,
            sourceUnit.IsValid ? sourceUnit.Coord : new Vector2I(-1, -1),
            sourceUnit.DisplayName,
            skillDefinition,
            unitEffectDefinitions,
            terrainEffectDefinitions,
            effectCoords,
            batch: null,
            commit: false,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleGroundEffectBarrierClipResult PreviewGroundEffectBarrierClipResultAtCoord(
        BattleUnitState sourceUnit,
        Vector2I effectOriginCoord,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> unitEffectDefinitions,
        IReadOnlyList<CombatEffectDefinition> terrainEffectDefinitions,
        IReadOnlyList<Vector2I> effectCoords,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        return _ResolveGroundEffectBarrierClipResult(
            sourceUnit,
            effectOriginCoord,
            sourceUnit?.display_name ?? "",
            skillDefinition,
            unitEffectDefinitions,
            terrainEffectDefinitions,
            effectCoords,
            batch: null,
            commit: false,
            castVariantDefinition: castVariantDefinition
        );
    }

    internal BattleGroundEffectBarrierClipResult PreviewGroundEffectBarrierClipResultAtCoord(
        BattleUnitReadView sourceUnit,
        Vector2I effectOriginCoord,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> unitEffectDefinitions,
        IReadOnlyList<CombatEffectDefinition> terrainEffectDefinitions,
        IReadOnlyList<Vector2I> effectCoords,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        return _ResolveGroundEffectBarrierClipResult(
            sourceUnit.IsValid ? sourceUnit.UnsafeUnitForReadOnlyRules : null,
            effectOriginCoord,
            sourceUnit.DisplayName,
            skillDefinition,
            unitEffectDefinitions,
            terrainEffectDefinitions,
            effectCoords,
            batch: null,
            commit: false,
            castVariantDefinition: castVariantDefinition
        );
    }

    private BattleGroundEffectBarrierClipResult _ResolveGroundEffectBarrierClipResult(
        BattleUnitState sourceUnit,
        Vector2I sourceCoord,
        string sourceDisplayName,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> unitEffectDefinitions,
        IReadOnlyList<CombatEffectDefinition> terrainEffectDefinitions,
        IReadOnlyList<Vector2I> effectCoords,
        BattleEventBatch batch,
        bool commit,
        CombatCastVariantDefinition castVariantDefinition
    )
    {
        IReadOnlyList<CombatEffectDefinition> normalizedUnitEffects =
            unitEffectDefinitions ?? System.Array.Empty<CombatEffectDefinition>();
        IReadOnlyList<CombatEffectDefinition> normalizedTerrainEffects =
            terrainEffectDefinitions ?? System.Array.Empty<CombatEffectDefinition>();
        List<Vector2I> normalizedEffectCoords = _SortUniqueCoords(effectCoords);
        bool hasUnitEffects = normalizedUnitEffects.Count > 0;
        bool hasTerrainEffects = normalizedTerrainEffects.Count > 0;
        var unitAllowedCoords = hasUnitEffects
            ? new List<Vector2I>(normalizedEffectCoords)
            : new List<Vector2I>();
        var terrainAllowedCoords = hasTerrainEffects
            ? new List<Vector2I>(normalizedEffectCoords)
            : new List<Vector2I>();
        var unitBlockedCoords = new HashSet<Vector2I>();
        var terrainBlockedCoords = new HashSet<Vector2I>();
        var barrierContacts = new List<BattleGroundBarrierContact>();
        bool applied = false;

        BattleRuntimeModule runtime = _ResolveRuntime();
        if (
            runtime != null
            && runtime._state != null
            && sourceUnit != null
            && !_IsProjectedBarrierExempt(skillDefinition)
        )
        {
            IReadOnlyList<StringName> projectedWeaponCategories = hasUnitEffects
                ? runtime
                    .GetEquipmentAbilityRuntimeService()
                    .CollectProjectedWeaponEffectCategories(
                        sourceUnit,
                        normalizedUnitEffects,
                        skillDefinition,
                        castVariantDefinition
                    )
                : System.Array.Empty<StringName>();
            IReadOnlyList<StringName> unitCategories = hasUnitEffects
                ? BattleEffectCategoryResolver.ResolveCategories(
                    skillDefinition,
                    normalizedUnitEffects,
                    projectedWeaponCategories,
                    castVariantDefinition
                )
                : System.Array.Empty<StringName>();
            IReadOnlyList<StringName> terrainCategories = hasTerrainEffects
                ? BattleEffectCategoryResolver.ResolveCategories(
                    skillDefinition,
                    normalizedTerrainEffects,
                    castVariantDefinition: castVariantDefinition
                )
                : System.Array.Empty<StringName>();

            foreach (StringName barrierKey in _SortedBarrierKeys())
            {
                if (!TryReadBarrier(barrierKey, out BattleBarrierInstanceState barrier))
                    continue;
                BattleBarrierLayerState activeLayer = _GetActiveLayer(barrier);
                if (activeLayer == null)
                    continue;

                IReadOnlyList<Vector2I> barrierCoords = _GetBarrierCoords(barrier);
                List<Vector2I> crossingUnitCoords = _CollectCrossingCoords(
                    sourceCoord,
                    unitAllowedCoords,
                    barrierCoords
                );
                List<Vector2I> crossingTerrainCoords = _CollectCrossingCoords(
                    sourceCoord,
                    terrainAllowedCoords,
                    barrierCoords
                );
                if (crossingUnitCoords.Count == 0 && crossingTerrainCoords.Count == 0)
                    continue;

                bool breaksActiveLayer = _SkillBreaksLayer(skillDefinition, activeLayer, normalizedUnitEffects);
                bool breaksDeeperLayer =
                    !breaksActiveLayer && _SkillBreaksAnyRemainingLayer(skillDefinition, barrier, normalizedUnitEffects);
                BattleBarrierLayerState unitBlockingLayer = null;
                BattleBarrierLayerState terrainBlockingLayer = null;
                List<Vector2I> blockedUnitCoords = new();
                List<Vector2I> blockedTerrainCoords = new();

                if (breaksActiveLayer || breaksDeeperLayer)
                {
                    blockedUnitCoords.AddRange(crossingUnitCoords);
                    blockedTerrainCoords.AddRange(crossingTerrainCoords);
                }
                else
                {
                    if (crossingUnitCoords.Count > 0)
                    {
                        unitBlockingLayer = _FindFirstBlockingLayer(barrier, unitCategories);
                        if (unitBlockingLayer == null && barrier.CatchAllProjectedEffects)
                            unitBlockingLayer = activeLayer;
                        if (unitBlockingLayer != null)
                            blockedUnitCoords.AddRange(crossingUnitCoords);
                    }
                    if (crossingTerrainCoords.Count > 0)
                    {
                        terrainBlockingLayer = _FindFirstBlockingLayer(barrier, terrainCategories);
                        if (terrainBlockingLayer == null && barrier.CatchAllProjectedEffects)
                            terrainBlockingLayer = activeLayer;
                        if (terrainBlockingLayer != null)
                            blockedTerrainCoords.AddRange(crossingTerrainCoords);
                    }
                }

                if (blockedUnitCoords.Count == 0 && blockedTerrainCoords.Count == 0)
                    continue;

                int firstContact = barrierContacts.Count;
                var visualBefore = commit ? CaptureVisual(barrier) : null;
                if (commit)
                {
                    // Preserve the layer and raster crossing selected by this exact
                    // clip, before breaking a layer or running any downstream effect.
                    var recorded = new HashSet<Vector2I>();
                    foreach (Vector2I coord in blockedUnitCoords)
                    {
                        RecordGroundBarrierContact(runtime._state, barrierContacts, recorded,
                            barrierKey, (unitBlockingLayer ?? activeLayer).LayerId,
                            sourceCoord, coord, barrierCoords);
                    }
                    foreach (Vector2I coord in blockedTerrainCoords)
                    {
                        RecordGroundBarrierContact(runtime._state, barrierContacts, recorded,
                            barrierKey, (terrainBlockingLayer ?? activeLayer).LayerId,
                            sourceCoord, coord, barrierCoords);
                    }
                }
                _RemoveCoords(unitAllowedCoords, blockedUnitCoords);
                _RemoveCoords(terrainAllowedCoords, blockedTerrainCoords);
                _AddCoords(unitBlockedCoords, blockedUnitCoords);
                _AddCoords(terrainBlockedCoords, blockedTerrainCoords);
                applied = true;

                if (!commit)
                    continue;

                int blockedCoordCount = _CountUniqueCoords(
                    blockedUnitCoords,
                    blockedTerrainCoords
                );
                string sourceLabel = string.IsNullOrEmpty(sourceDisplayName)
                    ? "施法者"
                    : sourceDisplayName;
                string skillLabel = skillDefinition != null
                    ? skillDefinition.DisplayName
                    : "效果";
                if (breaksActiveLayer)
                {
                    _BreakActiveLayer(barrierKey, barrier, activeLayer, batch);
                    PublishGroundContacts(barrier, visualBefore, barrierContacts, firstContact, true, batch);
                    _AppendLog(
                        batch,
                        $"{sourceLabel} 的 {skillLabel} 破解了{_GetBarrierLabel(barrier)}，但本次跨界的 {blockedCoordCount} 个地格仍被阻挡。"
                    );
                    continue;
                }
                PublishGroundContacts(barrier, visualBefore, barrierContacts, firstContact, false, batch);
                if (breaksDeeperLayer)
                {
                    _AppendLog(
                        batch,
                        $"{sourceLabel} 试图破解{_GetBarrierLabel(barrier)}，但必须先处理外层 {_GetLayerLabel(activeLayer)}；本次跨界的 {blockedCoordCount} 个地格被阻挡。"
                    );
                    continue;
                }

                _AppendGroundEffectBlockLogs(
                    batch,
                    sourceLabel,
                    skillLabel,
                    barrier,
                    unitBlockingLayer,
                    blockedUnitCoords,
                    terrainBlockingLayer,
                    blockedTerrainCoords
                );
            }
        }

        var visibleCoords = new List<Vector2I>();
        if (hasUnitEffects || hasTerrainEffects)
        {
            visibleCoords.AddRange(unitAllowedCoords);
            visibleCoords.AddRange(terrainAllowedCoords);
        }
        else
        {
            visibleCoords.AddRange(normalizedEffectCoords);
        }
        return new BattleGroundEffectBarrierClipResult(
            new BattleBarrierCoordClipResult(
                _SortUniqueCoords(unitAllowedCoords),
                _SortUniqueCoords(unitBlockedCoords)
            ),
            new BattleBarrierCoordClipResult(
                _SortUniqueCoords(terrainAllowedCoords),
                _SortUniqueCoords(terrainBlockedCoords)
            ),
            _SortUniqueCoords(visibleCoords),
            applied,
            barrierContacts.AsReadOnly()
        );
    }

    private static void RecordGroundBarrierContact(BattleState state,
        List<BattleGroundBarrierContact> contacts, HashSet<Vector2I> recorded,
        StringName barrierId, StringName layerId, Vector2I sourceCoord,
        Vector2I targetCoord, IReadOnlyList<Vector2I> barrierCoords)
    {
        if (!recorded.Add(targetCoord)) return;
        Vector2? point = BattleBarrierGeometryService.FirstBoundaryCrossingPoint(
            sourceCoord, targetCoord, barrierCoords);
        if (!point.HasValue) return;
        int height = state.GetCell((Vector2I)point.Value.Round())?.current_height ?? 0;
        contacts.Add(new BattleGroundBarrierContact(barrierId, layerId,
            targetCoord, point.Value, height));
    }

    private BattleBarrierInteractionResult _ResolveProjectedEffectBarrierInteractionResult(
        BattleUnitState sourceUnit,
        Vector2I effectOriginCoord,
        Vector2I targetCoord,
        string targetLabel,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        bool commit,
        BattleBarrierPreviewSession previewSession = null,
        CombatCastVariantDefinition castVariantDefinition = null,
        BattleState previewState = null
    )
    {
        if (_IsProjectedBarrierExempt(skillDefinition))
            return new BattleBarrierInteractionResult(false, false);
        var runtime = _ResolveRuntime();
        if (
            runtime == null
            || runtime._state == null
            || sourceUnit == null
        )
            return new BattleBarrierInteractionResult(false, false);
        IReadOnlyList<CombatEffectDefinition> normalizedEffects =
            effectDefinitions as IReadOnlyList<CombatEffectDefinition>
            ?? new List<CombatEffectDefinition>(
                effectDefinitions ?? System.Array.Empty<CombatEffectDefinition>()
            );
        IReadOnlyList<StringName> projectedWeaponCategories = runtime
            .GetEquipmentAbilityRuntimeService()
            .CollectProjectedWeaponEffectCategories(
                sourceUnit,
                normalizedEffects,
                skillDefinition,
                castVariantDefinition
            );
        IReadOnlyList<StringName> categories = BattleEffectCategoryResolver.ResolveCategories(
            skillDefinition,
            normalizedEffects,
            projectedWeaponCategories,
            castVariantDefinition
        );
        IReadOnlyList<StringName> barrierKeys =
            previewSession?.OrderedBarrierKeys ?? _SortedBarrierKeys();
        foreach (StringName barrierKey in barrierKeys)
        {
            BattleBarrierInstanceState barrier;
            if (previewSession != null)
            {
                if (!previewSession.TryGetBarrier(barrierKey, out barrier))
                    continue;
            }
            else if (!TryReadBarrier(barrierKey, out barrier))
            {
                continue;
            }
            var barrierCoords = BattleBarrierBoundaryRules.GetBarrierCoords(previewState ?? runtime._state,
                runtime.GetGridService(), barrier);
            if (!BattleBarrierGeometryService.LineCrossesBarrierArea(effectOriginCoord, targetCoord, barrierCoords))
                continue;
            Vector2? blockedCoord = BattleBarrierGeometryService.FirstBoundaryCrossingPoint(
                effectOriginCoord, targetCoord, barrierCoords);
            var activeLayer = _GetActiveLayer(barrier);
            if (activeLayer == null)
                continue;
            var visualBefore = commit ? CaptureVisual(barrier) : null;
            if (_SkillBreaksLayer(skillDefinition, activeLayer, normalizedEffects))
            {
                string activeBreakerPreviewText =
                    $"{sourceUnit.display_name} 的 {(skillDefinition != null ? skillDefinition.DisplayName : "效果")} 会破解{_GetBarrierLabel(barrier)}的 {_GetLayerLabel(activeLayer)}，但本次跨界效果仍被阻挡。";
                if (commit)
                    _BreakActiveLayer(barrierKey, barrier, activeLayer, batch);
                else if (previewSession != null)
                {
                    List<BattleBarrierLayerState> previewLayers = barrier.GetLayersTyped();
                    foreach (BattleBarrierLayerState previewLayer in previewLayers)
                    {
                        if (previewLayer?.LayerId != activeLayer.LayerId)
                            continue;
                        previewLayer.Broken = true;
                        break;
                    }
                    barrier.SetLayers(previewLayers);
                    previewSession.PutBarrier(barrierKey, barrier);
                }
                return new BattleBarrierInteractionResult(
                    true,
                    commit,
                    activeBreakerPreviewText,
                    WouldBreakLayer: true,
                    BlockedCoord: blockedCoord,
                    Contact: commit && blockedCoord.HasValue ? RecordContact(barrier, visualBefore,
                        BattleBarrierPresentationKind.LayerBroken, activeLayer.LayerId, blockedCoord.Value, batch) : null
                );
            }
            if (_SkillBreaksAnyRemainingLayer(skillDefinition, barrier, normalizedEffects))
            {
                string deeperBreakerPreviewText =
                    $"{sourceUnit.display_name} 试图破解{_GetBarrierLabel(barrier)}，但必须先处理外层 {_GetLayerLabel(activeLayer)}。";
                if (commit)
                    _AppendLog(batch, deeperBreakerPreviewText);
                return new BattleBarrierInteractionResult(
                    true,
                    commit,
                    deeperBreakerPreviewText,
                    BlockedCoord: blockedCoord,
                    Contact: commit && blockedCoord.HasValue ? RecordContact(barrier, visualBefore,
                        BattleBarrierPresentationKind.Blocked, activeLayer.LayerId, blockedCoord.Value, batch) : null
                );
            }
            var blockingLayer = _FindFirstBlockingLayer(barrier, categories);
            if (
                blockingLayer == null
                && barrier.CatchAllProjectedEffects
            )
                blockingLayer = activeLayer;
            if (blockingLayer == null)
                continue;
            string blockingPreviewText =
                $"{sourceUnit.display_name} 的 {(skillDefinition != null ? skillDefinition.DisplayName : "效果")} 被{_GetBarrierLabel(barrier)}的 {_GetLayerLabel(blockingLayer)} 阻挡，无法影响 {targetLabel}。";
            if (commit)
                _AppendLog(batch, blockingPreviewText);
            return new BattleBarrierInteractionResult(true, commit, blockingPreviewText,
                BlockedCoord: blockedCoord,
                Contact: commit && blockedCoord.HasValue ? RecordContact(barrier, visualBefore,
                    BattleBarrierPresentationKind.Blocked, blockingLayer.LayerId, blockedCoord.Value, batch) : null);
        }
        return new BattleBarrierInteractionResult(false, false);
    }

    private static bool _IsProjectedBarrierExempt(SkillDefinition skillDefinition)
    {
        // meteor_swarm is a vertically falling disaster resolved by its dedicated profile,
        // so a horizontal projected-effect barrier does not clip its impact plan.
        return skillDefinition?.CombatProfile?.SpecialResolutionProfileId
            == VerticalMeteorSwarmProfileId;
    }

    private BattleBarrierPassageResult _ApplyBarrierPassage(
        BattleUnitState unitState,
        BattleBarrierInstanceState barrier,
        BattleEventBatch batch, Vector2I from, Vector2I to, Vector2 point,
        List<BattleBarrierPresentation> passages
    )
    {
        if (unitState == null || barrier == null || barrier.IsEmpty)
            return new BattleBarrierPassageResult(false, false);
        _AppendLog(
            batch,
            $"{unitState.display_name} 穿过{_GetBarrierLabel(barrier)}，依次承受未破除的色层。"
        );
        bool applied = false;
        foreach (BattleBarrierLayerState layer in barrier.GetLayersTyped())
        {
            if (layer == null || layer.Broken)
                continue;
            var before = batch == null ? null : BattleActionUnitSnapshotCapture.Snapshot(_GetBattleState(), unitState);
            var layerResult = _outcomeResolver.ApplyPassageOutcomesResult(
                unitState,
                barrier,
                layer,
                batch
            );
            applied = true;
            if (batch != null)
                passages.Add(RecordPassage(unitState, barrier, layer.LayerId, point, from, to,
                    layerResult.Stopped || !unitState.IsAlive(), before, batch));
            if (layerResult.Stopped || !unitState.IsAlive())
            {
                return new BattleBarrierPassageResult(applied, true);
            }
        }
        return new BattleBarrierPassageResult(applied, false);
    }

    private void _BreakActiveLayer(
        StringName barrierKey,
        BattleBarrierInstanceState barrier,
        BattleBarrierLayerState activeLayer,
        BattleEventBatch batch
    )
    {
        if (barrier == null || activeLayer == null)
            return;
        var layerId = activeLayer.LayerId;
        List<BattleBarrierLayerState> layers = barrier.GetLayersTyped();
        foreach (BattleBarrierLayerState layer in layers)
        {
            if (layer == null || layer.LayerId != layerId)
                continue;
            layer.Broken = true;
            break;
        }
        barrier.SetLayers(layers);
        _PutBarrier(barrierKey, barrier);
        _AppendChangedCoords(batch, _GetBarrierCoords(barrier));
        _AppendLog(batch, $"{_GetBarrierLabel(barrier)} 的 {_GetLayerLabel(activeLayer)} 被破解。");
    }

    private int _ResolveBarrierSaveDc(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition,
        BarrierApplyParams effectParams
    )
    {
        var resolvedDc = BattleSaveResolver.ResolveSaveDc(sourceUnit, effectDefinition);
        if (resolvedDc > 0)
            return resolvedDc;
        var paramDc = effectParams.SaveDcOverride;
        return Mathf.Max(paramDc, 1);
    }

    private StringName _BuildBarrierInstanceId(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        BarrierProfileDefinition profile
    )
    {
        var sourceId = sourceUnit != null ? sourceUnit.unit_id.ToString() : "unknown";
        var skillId =
            skillDefinition != null
                ? skillDefinition.SkillId.ToString()
                : profile.ProfileId.ToString();
        return new StringName(
            $"{skillId}:{sourceId}:{_GetCurrentTu()}:{_GetBarrierStoreCount() + 1}"
        );
    }

    private List<BattleBarrierLayerState> _BuildLayers(
        BarrierProfileDefinition profile,
        int saveDc
    )
    {
        var layers = new List<BattleBarrierLayerState>();
        foreach (var layerDef in profile.GetOrderedLayers())
        {
            if (layerDef == null)
                continue;
            layers.Add(_BuildLayerState(layerDef, saveDc));
        }
        return layers;
    }

    private static BattleBarrierLayerState _BuildLayerState(
        BarrierLayerDefinition layerDef,
        int saveDc
    )
    {
        var layer = new BattleBarrierLayerState
        {
            LayerId = layerDef.LayerId,
            DisplayName = layerDef.DisplayName,
            Order = layerDef.Order,
            Broken = false,
        };
        layer.SetBlockedCategories(layerDef.BlockedCategories);
        layer.SetBreakerSkillIds(layerDef.BreakerSkillIds);

        var outcomes = new List<BattleBarrierOutcomeState>();
        foreach (BarrierOutcomeDefinition outcomeDef in layerDef.PassageOutcomes)
        {
            if (outcomeDef == null)
                continue;
            outcomes.Add(BattleBarrierOutcomeState.FromDefinition(outcomeDef, saveDc));
        }
        layer.SetPassageOutcomes(outcomes);
        return layer;
    }

    private bool _SkillBreaksLayer(SkillDefinition skillDefinition, BattleBarrierLayerState layer,
        IEnumerable<CombatEffectDefinition> effects = null)
    {
        if (skillDefinition == null || layer == null)
            return false;
        foreach (var effect in effects ?? System.Array.Empty<CombatEffectDefinition>())
            if (effect?.Payload is DispelMagicEffectPayloadDefinition dispel && dispel.BreaksBarrierLayer == layer.LayerId)
                return true;
        foreach (StringName breakerSkillId in layer.BreakerSkillIds)
        {
            if (breakerSkillId == skillDefinition.SkillId)
                return true;
        }
        return false;
    }

    private bool _SkillBreaksAnyRemainingLayer(
        SkillDefinition skillDefinition,
        BattleBarrierInstanceState barrier,
        IEnumerable<CombatEffectDefinition> effects = null
    )
    {
        if (skillDefinition == null || barrier == null)
            return false;
        foreach (BattleBarrierLayerState layer in barrier.GetLayersTyped())
        {
            if (layer == null || layer.Broken)
                continue;
            if (_SkillBreaksLayer(skillDefinition, layer, effects))
                return true;
        }
        return false;
    }

    private static List<Vector2I> _CollectCrossingCoords(
        Vector2I sourceCoord,
        IEnumerable<Vector2I> candidateCoords,
        IReadOnlyList<Vector2I> barrierCoords
    )
    {
        var result = new List<Vector2I>();
        foreach (Vector2I coord in candidateCoords ?? System.Array.Empty<Vector2I>())
        {
            if (
                BattleBarrierGeometryService.LineCrossesBarrierArea(
                    sourceCoord,
                    coord,
                    barrierCoords
                )
            )
            {
                result.Add(coord);
            }
        }
        return result;
    }

    private static void _RemoveCoords(
        List<Vector2I> sourceCoords,
        IEnumerable<Vector2I> removedCoords
    )
    {
        if (sourceCoords == null || sourceCoords.Count == 0)
            return;
        var removedLookup = new HashSet<Vector2I>(
            removedCoords ?? System.Array.Empty<Vector2I>()
        );
        if (removedLookup.Count == 0)
            return;
        sourceCoords.RemoveAll(removedLookup.Contains);
    }

    private static void _AddCoords(
        HashSet<Vector2I> destination,
        IEnumerable<Vector2I> sourceCoords
    )
    {
        if (destination == null)
            return;
        foreach (Vector2I coord in sourceCoords ?? System.Array.Empty<Vector2I>())
        {
            destination.Add(coord);
        }
    }

    private static int _CountUniqueCoords(
        IEnumerable<Vector2I> firstCoords,
        IEnumerable<Vector2I> secondCoords
    )
    {
        var result = new HashSet<Vector2I>();
        _AddCoords(result, firstCoords);
        _AddCoords(result, secondCoords);
        return result.Count;
    }

    private static List<Vector2I> _SortUniqueCoords(IEnumerable<Vector2I> coords)
    {
        var seen = new HashSet<Vector2I>();
        var result = new List<Vector2I>();
        foreach (Vector2I coord in coords ?? System.Array.Empty<Vector2I>())
        {
            if (seen.Add(coord))
                result.Add(coord);
        }
        result.Sort((left, right) =>
            left.Y != right.Y ? left.Y.CompareTo(right.Y) : left.X.CompareTo(right.X)
        );
        return result;
    }

    private void _AppendGroundEffectBlockLogs(
        BattleEventBatch batch,
        string sourceLabel,
        string skillLabel,
        BattleBarrierInstanceState barrier,
        BattleBarrierLayerState unitBlockingLayer,
        IReadOnlyList<Vector2I> blockedUnitCoords,
        BattleBarrierLayerState terrainBlockingLayer,
        IReadOnlyList<Vector2I> blockedTerrainCoords
    )
    {
        bool sameBlockingLayer =
            unitBlockingLayer != null
            && terrainBlockingLayer != null
            && unitBlockingLayer.LayerId == terrainBlockingLayer.LayerId;
        if (sameBlockingLayer)
        {
            _AppendGroundEffectBlockLog(
                batch,
                sourceLabel,
                skillLabel,
                barrier,
                unitBlockingLayer,
                _CountUniqueCoords(blockedUnitCoords, blockedTerrainCoords),
                ""
            );
            return;
        }
        if (unitBlockingLayer != null && blockedUnitCoords.Count > 0)
        {
            _AppendGroundEffectBlockLog(
                batch,
                sourceLabel,
                skillLabel,
                barrier,
                unitBlockingLayer,
                _CountUniqueCoords(blockedUnitCoords, System.Array.Empty<Vector2I>()),
                "单位效果"
            );
        }
        if (terrainBlockingLayer != null && blockedTerrainCoords.Count > 0)
        {
            _AppendGroundEffectBlockLog(
                batch,
                sourceLabel,
                skillLabel,
                barrier,
                terrainBlockingLayer,
                _CountUniqueCoords(blockedTerrainCoords, System.Array.Empty<Vector2I>()),
                "地形效果"
            );
        }
    }

    private void _AppendGroundEffectBlockLog(
        BattleEventBatch batch,
        string sourceLabel,
        string skillLabel,
        BattleBarrierInstanceState barrier,
        BattleBarrierLayerState blockingLayer,
        int blockedCoordCount,
        string effectScope
    )
    {
        if (blockingLayer == null || blockedCoordCount <= 0)
            return;
        string scopeLabel = string.IsNullOrEmpty(effectScope) ? "" : $"上的{effectScope}";
        _AppendLog(
            batch,
            $"{_GetBarrierLabel(barrier)}的 {_GetLayerLabel(blockingLayer)} 阻挡了 {blockedCoordCount} 个地格{scopeLabel}，{sourceLabel} 的 {skillLabel} 只能影响其余区域。"
        );
    }

    private BattleBarrierLayerState _FindFirstBlockingLayer(
        BattleBarrierInstanceState barrier,
        IEnumerable<StringName> categories
    ) => BattleBarrierBoundaryRules.FindFirstBlockingLayer(barrier, categories);

    private static BattleBarrierLayerState _GetActiveLayer(BattleBarrierInstanceState barrier) =>
        BattleBarrierBoundaryRules.GetActiveLayer(barrier);

    private bool _ProjectedEffectCrossesBarrier(
        Vector2I sourceCoord,
        Vector2I targetCoord,
        BattleBarrierInstanceState barrier
    )
    {
        return BattleBarrierGeometryService.LineCrossesBarrierArea(
            sourceCoord,
            targetCoord,
            _GetBarrierCoords(barrier)
        );
    }

    private bool _IsCoordInsideBarrier(Vector2I coord, BattleBarrierInstanceState barrier)
    {
        return BattleBarrierGeometryService.CoordInsideBarrier(coord, _GetBarrierCoords(barrier));
    }

    private List<Vector2I> _GetBarrierCoords(BattleBarrierInstanceState barrier) =>
        BattleBarrierBoundaryRules.GetBarrierCoords(
            _GetBattleState(),
            _ResolveRuntime()?._grid_service,
            barrier
        );

    private static bool _IsBarrierCreator(
        BattleUnitState unitState,
        BattleBarrierInstanceState barrier
    ) => BattleBarrierBoundaryRules.IsBarrierCreator(unitState, barrier);

    private bool TryReadBarrier(StringName barrierKey, out BattleBarrierInstanceState barrier)
    {
        barrier = null;
        if (barrierKey == "")
        {
            return false;
        }

        return _GetBattleState()?.TryGetLayeredBarrierField(barrierKey, out barrier) == true;
    }

    private BattleState _GetBattleState()
    {
        var runtime = _ResolveRuntime();
        if (runtime == null || runtime._state == null)
            return null;
        return runtime._state;
    }

    private int _GetBarrierStoreCount()
    {
        return _GetBattleState()?.LayeredBarrierFieldCount ?? 0;
    }

    private void _PutBarrier(StringName barrierKey, BattleBarrierInstanceState barrier)
    {
        _GetBattleState()?.PutLayeredBarrierField(barrierKey, barrier);
    }

    private void _RemoveBarrier(StringName barrierKey)
    {
        BattleState state = _GetBattleState();
        state?.RemoveLayeredBarrierFieldPayload(barrierKey);
    }

    private IReadOnlyList<StringName> _SortedBarrierKeys()
    {
        return _GetBattleState()?.LayeredBarrierStore.SortedKeys() ?? System.Array.Empty<StringName>();
    }

    private int _GetCurrentTu()
    {
        var runtime = _ResolveRuntime();
        if (
            runtime == null
            || runtime._state == null
            || runtime._state.timeline == null
        )
            return 0;
        return runtime._state.timeline.current_tu;
    }

    private string _GetBarrierLabel(BattleBarrierInstanceState barrier)
    {
        if (barrier == null)
            return "屏障";
        if (!string.IsNullOrEmpty(barrier.DisplayName))
            return barrier.DisplayName;
        string profileId = barrier.ProfileId.ToString();
        return !string.IsNullOrEmpty(profileId) ? profileId : "屏障";
    }

    private string _GetLayerLabel(BattleBarrierLayerState layer)
    {
        if (layer == null)
            return "屏障层";
        if (!string.IsNullOrEmpty(layer.DisplayName))
            return layer.DisplayName;
        string layerId = layer.LayerId.ToString();
        return !string.IsNullOrEmpty(layerId) ? layerId : "屏障层";
    }

    private void _AppendChangedCoords(BattleEventBatch batch, IEnumerable<Vector2I> coords)
    {
        var runtime = _ResolveRuntime();
        if (runtime == null || batch == null)
            return;
        runtime._append_changed_coords_typed(batch, coords);
    }

    private void _AppendLog(BattleEventBatch batch, string line)
    {
        if (batch == null || string.IsNullOrEmpty(line))
            return;
        batch.AddLogLine(line);
    }

    private BattleRuntimeModule _ResolveRuntime()
    {
        if (
            _runtimeRef == null
            || !_runtimeRef.TryGetTarget(out BattleRuntimeModule target)
        )
            return null;
        return target;
    }

}
