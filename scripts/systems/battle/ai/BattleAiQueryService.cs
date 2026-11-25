using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleAiQueryService
{
    private SanitizedBattleView _sanitizedView;
    private BattleGridService _gridService;
    private StringName _actorUnitId = "";
    private Func<
        BattleAiQueryService,
        StringName,
        string,
        StringName,
        BattleCommand,
        BattlePreview,
        IReadOnlyDictionary<string, object>,
        BattleAiScoreInput
    > _actionScoreInputCallback;
    private BattleMovementQueryService _movementQueryService;
    private Func<StringName, bool> _movementBlockedCallback;
    private readonly Dictionary<StringName, BattleAiUnitSnapshot> _snapshotCache = new();
    private readonly Dictionary<StringName, List<BattleAiUnitSnapshot>> _livingSnapshotCache = new();
    private Dictionary<StringName, SkillRecord> _skillRecords;
    private IReadOnlyDictionary<StringName, SkillDefinition> _cachedSkillDefinitions;
    private int _cachedSkillDefinitionsCount = -1;
    private IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        _equipmentAbilityBindings;
    private IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        _cachedEquipmentAbilityBindings;
    private int _cachedEquipmentAbilityBindingsCount = -1;
    private IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions;
    private IReadOnlyDictionary<StringName, ItemDefinition> _cachedItemDefinitions;
    private int _cachedItemDefinitionsCount = -1;
    private ISkillCatalog _skillCatalog;
    private ISkillCatalog _cachedSkillCatalog;
    private long _cachedSkillCatalogRevision = long.MinValue;
    private readonly Dictionary<DistanceFromAnchorToTargetKey, int> _distanceFromAnchorToTargetCache =
        new();
    private readonly Dictionary<SkillRecordCacheKey, Dictionary<StringName, SkillRecord>> _skillRecordCache =
        new();
    private readonly BattleAiSkillAvailabilityCache _availabilityViewCache = new();
    private int _skillRecordExtractCount;

    private readonly record struct DistanceFromAnchorToTargetKey(
        Vector2I AnchorCoord,
        Vector2I AnchorFootprintSize,
        StringName TargetUnitId
    );

    private readonly record struct SkillRecordCacheKey(long ActorSignature, int SkillDefinitionCount);

    internal SanitizedBattleView SanitizedView => _sanitizedView;

    internal void Setup(
        SanitizedBattleView sanitizedView,
        BattleGridService gridService,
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
        SyncRawStateFromSanitizedView(sanitizedView);
        SetupCore(
            sanitizedView,
            gridService,
            sanitizedView.ObserverUnitId,
            skillDefinitions,
            actionScoreInputCallback,
            movementQueryService,
            movementBlockedCallback,
            skillCatalog,
            equipmentAbilityBindings,
            itemDefinitions
        );
    }

    private void SetupCore(
        SanitizedBattleView sanitizedView,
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
        Func<StringName, bool> movementBlockedCallback,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        _sanitizedView = sanitizedView;
        _gridService = gridService;
        _actorUnitId = ProgressionDataUtils.to_string_name(actorUnitId);
        _actionScoreInputCallback = actionScoreInputCallback;
        _skillCatalog = skillCatalog;
        _equipmentAbilityBindings = equipmentAbilityBindings;
        _itemDefinitions = itemDefinitions;

        _movementQueryService = movementQueryService;
        _movementBlockedCallback = movementBlockedCallback;

        using (new BattleAiTraceSpan("query_setup:clear_decision_caches"))
        {
            _snapshotCache.Clear();
            _livingSnapshotCache.Clear();
            _distanceFromAnchorToTargetCache.Clear();
            _availabilityViewCache.Clear();
        }
        int skillDefinitionsCount = skillDefinitions?.Count ?? -1;
        if (
            !ReferenceEquals(_cachedSkillDefinitions, skillDefinitions)
            || _cachedSkillDefinitionsCount != skillDefinitionsCount
        )
        {
            _cachedSkillDefinitions = skillDefinitions;
            _cachedSkillDefinitionsCount = skillDefinitionsCount;
            _skillRecordCache.Clear();
        }
        int equipmentBindingsCount = equipmentAbilityBindings?.Count ?? -1;
        if (
            !ReferenceEquals(_cachedEquipmentAbilityBindings, equipmentAbilityBindings)
            || _cachedEquipmentAbilityBindingsCount != equipmentBindingsCount
        )
        {
            _cachedEquipmentAbilityBindings = equipmentAbilityBindings;
            _cachedEquipmentAbilityBindingsCount = equipmentBindingsCount;
            _skillRecordCache.Clear();
        }
        int itemDefinitionsCount = itemDefinitions?.Count ?? -1;
        if (
            !ReferenceEquals(_cachedItemDefinitions, itemDefinitions)
            || _cachedItemDefinitionsCount != itemDefinitionsCount
        )
        {
            _cachedItemDefinitions = itemDefinitions;
            _cachedItemDefinitionsCount = itemDefinitionsCount;
            _skillRecordCache.Clear();
        }
        long skillCatalogRevision = skillCatalog?.GetRevision() ?? long.MinValue;
        if (
            !ReferenceEquals(_cachedSkillCatalog, skillCatalog)
            || _cachedSkillCatalogRevision != skillCatalogRevision
        )
        {
            _cachedSkillCatalog = skillCatalog;
            _cachedSkillCatalogRevision = skillCatalogRevision;
            _skillRecordCache.Clear();
        }
        using (new BattleAiTraceSpan("query_setup:skill_records"))
            _skillRecords = GetCachedSkillRecords(skillDefinitions);
    }

    internal void ClearRuntimeBindings()
    {
        _sanitizedView = default;
        ClearRawStateBinding();
        _gridService = null;
        _actorUnitId = "";
        _actionScoreInputCallback = null;
        _movementQueryService = null;
        _movementBlockedCallback = null;
        _snapshotCache.Clear();
        _livingSnapshotCache.Clear();
        _skillRecords = null;
        _equipmentAbilityBindings = null;
        _itemDefinitions = null;
        _skillCatalog = null;
        _distanceFromAnchorToTargetCache.Clear();
        _availabilityViewCache.Clear();
    }

    internal void ClearCatalogBindings()
    {
        _availabilityViewCache.Clear();
        _skillRecords = null;
        _cachedSkillDefinitions = null;
        _cachedSkillDefinitionsCount = -1;
        _equipmentAbilityBindings = null;
        _cachedEquipmentAbilityBindings = null;
        _cachedEquipmentAbilityBindingsCount = -1;
        _itemDefinitions = null;
        _cachedItemDefinitions = null;
        _cachedItemDefinitionsCount = -1;
        _skillCatalog = null;
        _cachedSkillCatalog = null;
        _cachedSkillCatalogRevision = long.MinValue;
        _skillRecordCache.Clear();
    }

    internal void DisposeRuntime()
    {
        ClearRuntimeBindings();
        ClearCatalogBindings();
    }

    internal bool HasRuntimeBindings =>
        _sanitizedView.IsValid
        || HasRawStateBinding()
        || _gridService != null
        || !IsEmpty(_actorUnitId)
        || _actionScoreInputCallback != null
        || _movementQueryService != null
        || _movementBlockedCallback != null
        || _snapshotCache.Count != 0
        || _livingSnapshotCache.Count != 0
        || _distanceFromAnchorToTargetCache.Count != 0
        || _availabilityViewCache.Count != 0;

    internal bool HasCatalogBindings =>
        _cachedSkillDefinitions != null
        || _cachedEquipmentAbilityBindings != null
        || _cachedItemDefinitions != null
        || _cachedSkillCatalog != null
        || _skillRecordCache.Count != 0;

    internal int CachedSkillRecordBucketCount => _skillRecordCache.Count;

    internal int SkillRecordExtractCount => _skillRecordExtractCount;

    internal int AvailabilityViewBuildCount => _availabilityViewCache.BuildCount;

    internal bool TryGetCachedSkillAvailabilityView(
        BattleAiSkillAvailabilityCacheKey key,
        out BattleSkillAvailabilityView view
    ) => _availabilityViewCache.TryGet(key, out view);

    internal bool MatchesAvailabilityCatalog(
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitionsSource,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (!ReferenceEquals(_skillCatalog, skillCatalog))
        {
            return false;
        }
        long incomingCatalogRevision = skillCatalog?.GetRevision() ?? long.MinValue;
        if (_cachedSkillCatalogRevision != incomingCatalogRevision)
        {
            return false;
        }
        if (
            !MatchesDictionarySource(
                _cachedSkillDefinitions,
                _cachedSkillDefinitionsCount,
                skillDefinitionsSource
            )
        )
        {
            return false;
        }
        if (
            !MatchesDictionarySource(
                _cachedEquipmentAbilityBindings,
                _cachedEquipmentAbilityBindingsCount,
                equipmentAbilityBindings
            )
        )
        {
            return false;
        }
        return MatchesDictionarySource(
            _cachedItemDefinitions,
            _cachedItemDefinitionsCount,
            itemDefinitions
        );
    }

    private static bool MatchesDictionarySource<TValue>(
        IReadOnlyDictionary<StringName, TValue> cachedSource,
        int cachedCount,
        IReadOnlyDictionary<StringName, TValue> incomingSource
    )
    {
        if (ReferenceEquals(cachedSource, incomingSource))
        {
            return (incomingSource?.Count ?? -1) == cachedCount;
        }
        return (cachedSource == null || cachedSource.Count == 0)
            && (incomingSource == null || incomingSource.Count == 0);
    }

    internal StringName GetActorId() => _actorUnitId;

    internal BattleAiUnitSnapshot GetActorSnapshot()
    {
        return GetUnitSnapshot(_actorUnitId);
    }

    internal BattleAiUnitSnapshot GetUnitSnapshot(StringName unitId)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(unitId);
        if (IsEmpty(normalized))
        {
            return null;
        }
        if (_snapshotCache.TryGetValue(normalized, out BattleAiUnitSnapshot cachedSnapshot))
        {
            return cachedSnapshot;
        }
        if (!TryGetVisibleUnit(normalized, out BattleUnitState unitState))
        {
            return null;
        }
        BattleAiUnitSnapshot snapshot = BattleAiUnitSnapshot.FromUnit(unitState);
        if (snapshot != null)
        {
            _snapshotCache[normalized] = snapshot;
        }
        return snapshot;
    }

    internal IReadOnlyList<BattleAiUnitSnapshot> GetLivingUnitSnapshotsTyped(
        StringName targetFilter
    )
    {
        BattleTargetFilter filterKind = BattleTypedNames.ToTargetFilter(targetFilter);
        StringName normalizedFilter = BattleTypedNames.ToStringName(filterKind);
        if (_livingSnapshotCache.TryGetValue(normalizedFilter, out List<BattleAiUnitSnapshot> cached))
        {
            return cached;
        }

        var results = new List<BattleAiUnitSnapshot>();
        if (filterKind == BattleTargetFilter.Unknown)
        {
            BattleAiPayloadGuard.FailLoud(
                $"Unsupported AI target_filter {targetFilter}.",
                new Dictionary<string, string> { ["source"] = "BattleAiQueryService" }
            );
            return results;
        }

        BattleAiUnitSnapshot actorSnapshot = GetActorSnapshot();
        if (actorSnapshot == null || !TryGetSortedUnitIds(out List<StringName> sortedIds))
        {
            return results;
        }

        foreach (StringName unitId in sortedIds)
        {
            BattleAiUnitSnapshot snapshot = GetUnitSnapshot(unitId);
            if (snapshot == null || !snapshot.is_alive)
            {
                continue;
            }

            if (filterKind == BattleTargetFilter.Self)
            {
                if (snapshot.unit_id == actorSnapshot.unit_id)
                {
                    results.Add(snapshot);
                }
            }
            else if (filterKind == BattleTargetFilter.Ally)
            {
                if (
                    snapshot.unit_id != actorSnapshot.unit_id
                    && snapshot.faction_id == actorSnapshot.faction_id
                )
                {
                    results.Add(snapshot);
                }
            }
            else if (filterKind == BattleTargetFilter.Enemy)
            {
                if (snapshot.faction_id != actorSnapshot.faction_id)
                {
                    results.Add(snapshot);
                }
            }
            else
            {
                results.Add(snapshot);
            }
        }
        _livingSnapshotCache[normalizedFilter] = results;
        return results;
    }

    internal bool TryGetSkillRecordTyped(StringName skillId, out SkillRecord record)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(skillId);
        if (IsEmpty(normalized) || _skillRecords == null)
        {
            record = null;
            return false;
        }
        if (_skillRecords.TryGetValue(normalized, out record))
        {
            return record != null;
        }
        if (
            _cachedSkillDefinitions == null
            || !_cachedSkillDefinitions.TryGetValue(
                normalized,
                out SkillDefinition skillDefinition
            )
        )
        {
            record = null;
            return false;
        }
        if (skillDefinition == null)
        {
            FailLoud($"BattleAiQueryService received invalid SkillDefinition for {normalized}.");
            record = null;
            return false;
        }
        record = ExtractSkillRecord(skillDefinition);
        _skillRecords[normalized] = record;
        return record != null;
    }

    internal bool IsUnitMovementBlocked(StringName unitId)
    {
        return _movementBlockedCallback?.Invoke(ProgressionDataUtils.to_string_name(unitId))
            == true;
    }

    internal Vector2I GetMapSize()
    {
        if (_sanitizedView.IsValid)
            return _sanitizedView.MapSize;
        return GetRawMapSizeFallback();
    }

    internal BattleObjectiveProgressSnapshot GetObjectiveProgress() =>
        _sanitizedView.IsValid
            ? _sanitizedView.ObjectiveProgress
            : CaptureRawObjectiveProgressFallback();

    internal MovementReachabilityResult GetCurrentTurnPathToBestAnchor(
        IEnumerable<Vector2I> destinationAnchors,
        int maxCost
    )
    {
        if (_movementQueryService == null || !HasRawStateBinding() || IsEmpty(_actorUnitId))
        {
            return MovementReachabilityResult.Failure(
                "objective_path_target",
                "missing_runtime_binding"
            );
        }
        BattleUnitState actor = GetLiveUnit(_actorUnitId);
        if (actor == null)
        {
            return MovementReachabilityResult.Failure(
                "objective_path_target",
                "missing_unit"
            );
        }

        var destinations = new List<Vector2I>();
        var seenDestinations = new HashSet<Vector2I>();
        foreach (Vector2I destination in destinationAnchors ?? Array.Empty<Vector2I>())
        {
            if (seenDestinations.Add(destination))
                destinations.Add(destination);
        }
        destinations.Sort(CompareCoords);

        MovementReachabilityResult bestResult = null;
        Vector2I bestDestination = new(-1, -1);
        foreach (Vector2I destination in destinations)
        {
            MovementReachabilityResult candidate =
                _movementQueryService.resolve_current_turn_path_target(
                    _actorUnitId,
                    actor.GetAnchorCoord(),
                    destination,
                    Math.Max(maxCost, 0),
                    options: BattleMovementQueryService.MovementQueryOptions.ForPathSearchBudget(
                        maxCandidateCount: 0,
                        includeOrigin: false,
                        preferProgress: true
                    )
                );
            if (
                candidate?.Ok != true
                || !candidate.TargetCoordValid
                || candidate.TargetCoord == actor.GetAnchorCoord()
            )
            {
                continue;
            }
            if (
                bestResult != null
                && (
                    candidate.Cost > bestResult.Cost
                    || (
                        candidate.Cost == bestResult.Cost
                        && candidate.Path.Count > bestResult.Path.Count
                    )
                    || (
                        candidate.Cost == bestResult.Cost
                        && candidate.Path.Count == bestResult.Path.Count
                        && CompareCoords(destination, bestDestination) >= 0
                    )
                )
            )
            {
                continue;
            }
            bestResult = candidate;
            bestDestination = destination;
        }
        return bestResult
            ?? MovementReachabilityResult.Failure(
                "objective_path_target",
                "unreachable"
            );
    }

    internal int DistanceFromAnchorToTarget(
        Vector2I anchorCoord,
        Vector2I anchorFootprintSize,
        StringName targetUnitId
    )
    {
        if (_gridService == null)
        {
            return -1;
        }
        StringName normalizedTargetId = ProgressionDataUtils.to_string_name(targetUnitId);
        Vector2I normalizedFootprint = NormalizeFootprint(anchorFootprintSize);
        var cacheKey = new DistanceFromAnchorToTargetKey(
            anchorCoord,
            normalizedFootprint,
            normalizedTargetId
        );
        if (_distanceFromAnchorToTargetCache.TryGetValue(cacheKey, out int cachedDistance))
        {
            return cachedDistance;
        }

        BattleAiUnitSnapshot target = GetUnitSnapshot(normalizedTargetId);
        if (target == null)
        {
            GameLog.Error("DistanceFromAnchorToTarget received missing target.", "ai.query.missing_target", "ai");
            return -1;
        }

        int bestDistance = int.MaxValue;
        for (int y = 0; y < normalizedFootprint.Y; y++)
        {
            for (int x = 0; x < normalizedFootprint.X; x++)
            {
                Vector2I sourceCoord = anchorCoord + new Vector2I(x, y);
                foreach (Vector2I targetCoord in target.occupied_coords)
                {
                    bestDistance = Mathf.Min(
                        bestDistance,
                        _gridService.GetDistance(sourceCoord, targetCoord)
                    );
                }
            }
        }
        int distance = bestDistance < int.MaxValue ? bestDistance : -1;
        _distanceFromAnchorToTargetCache[cacheKey] = distance;
        return distance;
    }

    internal BattleAiScoreInput BuildActionScoreInput(
        StringName actionKind,
        string actionLabel,
        StringName scoreBucketId,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyDictionary<string, object> metadata = null
    )
    {
        if (_actionScoreInputCallback == null)
        {
            return null;
        }
        return _actionScoreInputCallback.Invoke(
            this,
            actionKind,
            actionLabel,
            scoreBucketId,
            command,
            preview,
            metadata
        );
    }

    internal BattleMovementQueryService GetMovementQueryService()
    {
        return _movementQueryService;
    }

    internal ISkillCatalog GetSkillCatalogTyped() => _skillCatalog;

    private Dictionary<StringName, SkillRecord> GetCachedSkillRecords(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        SkillRecordCacheKey cacheKey;
        using (new BattleAiTraceSpan("query_setup:skill_record_key"))
            cacheKey = BuildSkillRecordCacheKey(skillDefinitions);
        if (_skillRecordCache.TryGetValue(cacheKey, out Dictionary<StringName, SkillRecord> cached))
        {
            return cached;
        }

        Dictionary<StringName, SkillRecord> records = new();
        if (_skillRecordCache.Count > 128)
        {
            _skillRecordCache.Clear();
        }
        _skillRecordCache[cacheKey] = records;
        return records;
    }

    private SkillRecordCacheKey BuildSkillRecordCacheKey(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        BattleUnitState actor = GetLiveUnit(_actorUnitId);
        if (actor == null)
        {
            return new SkillRecordCacheKey(0, skillDefinitions?.Count ?? 0);
        }
        BattleWeaponProjectionValues weaponProjection =
            actor.GetWeaponProjectionReadViewTyped().Values;

        unchecked
        {
            long hash = 1469598103934665603;
            hash = Mix(hash, HashStringName(actor.unit_id));
            hash = Mix(hash, HashStringName(weaponProjection.ProfileKind));
            hash = Mix(hash, HashStringName(weaponProjection.Family));
            hash = Mix(hash, HashStringName(weaponProjection.PhysicalDamageTag));
            hash = Mix(hash, weaponProjection.AttackRange);

            BattleSkillAvailabilityView availabilityView = GetActorAvailabilityView(
                actor,
                skillDefinitions
            );
            var activeSkillEntries = new List<BattleAvailableSkillEntry>(
                availabilityView.SkillEntries.Count
            );
            foreach (BattleAvailableSkillEntry entry in availabilityView.SkillEntries)
            {
                if (entry?.IsSelectable == true)
                    activeSkillEntries.Add(entry);
            }
            activeSkillEntries.Sort(
                (left, right) => string.CompareOrdinal(
                    left.EntryRef.SkillEntryId.ToString(),
                    right.EntryRef.SkillEntryId.ToString()
                )
            );
            foreach (BattleAvailableSkillEntry entry in activeSkillEntries)
            {
                hash = Mix(hash, HashStringName(entry.EntryRef.SkillEntryId));
                hash = Mix(hash, HashStringName(entry.EntryRef.SkillId));
                hash = Mix(hash, entry.SkillLevel);
            }

            var skillLevels = new List<KeyValuePair<StringName, int>>();
            actor.CopyKnownSkillLevelEntriesTo(skillLevels);
            skillLevels.Sort(
                (left, right) =>
                    string.CompareOrdinal(
                        left.Key.ToString(),
                        right.Key.ToString()
                    )
            );
            foreach (KeyValuePair<StringName, int> entry in skillLevels)
            {
                StringName skillId =
                    ProgressionDataUtils.to_string_name(entry.Key);
                if (IsEmpty(skillId))
                    continue;
                hash = Mix(hash, HashStringName(skillId));
                hash = Mix(hash, entry.Value);
            }

            var statusParts = new List<(StringName StatusId, int Power, int RangeBonus)>();
            foreach (BattleStatusEffectState status in actor.GetStatusEffectsTyped())
            {
                StringName statusId = status?.status_id ?? new StringName("");
                if (IsEmpty(statusId))
                    continue;
                statusParts.Add((statusId, status.power, status.range_bonus));
            }
            statusParts.Sort(
                (left, right) => string.CompareOrdinal(left.StatusId.ToString(), right.StatusId.ToString())
            );
            foreach ((StringName statusId, int power, int rangeBonus) in statusParts)
            {
                hash = Mix(hash, HashStringName(statusId));
                hash = Mix(hash, power);
                hash = Mix(hash, rangeBonus);
            }

            return new SkillRecordCacheKey(hash, skillDefinitions?.Count ?? 0);
        }
    }

    private BattleSkillAvailabilityView GetActorAvailabilityView(
        BattleUnitState actor,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        BattleSkillAvailabilityQuery query = BuildActorAvailabilityQuery(actor);
        var key = new BattleAiSkillAvailabilityCacheKey(query);
        return _availabilityViewCache.GetOrBuild(
            key,
            query,
            _skillCatalog,
            skillDefinitions,
            _equipmentAbilityBindings,
            _itemDefinitions
        );
    }

    private static long Mix(long hash, int value)
    {
        unchecked
        {
            return (hash ^ value) * 1099511628211;
        }
    }

    private static int HashStringName(StringName value)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(value);
        return IsEmpty(normalized) ? 0 : normalized.GetHashCode();
    }

    private SkillEffectiveCombatDefinition ResolveEffectiveDefinition(
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        if (
            _skillCatalog != null
            && skillDefinition != null
            && !IsEmpty(skillDefinition.SkillId)
        )
        {
            return _skillCatalog.GetEffectiveCombatDefinition(skillDefinition.SkillId, skillLevel);
        }
        return SkillEffectiveCombatDefinition.BuildUncached(skillDefinition, skillLevel);
    }

    private SkillRecord ExtractSkillRecord(SkillDefinition skillDefinition)
    {
        _skillRecordExtractCount++;
        CombatSkillDefinition combat = skillDefinition.CombatProfile;
        BattleUnitState actor = GetLiveUnit(_actorUnitId);
        int skillLevel = actor != null ? GetUnitSkillLevel(actor, skillDefinition.SkillId) : 0;
        SkillEffectiveCombatDefinition effectiveDefinition =
            ResolveEffectiveDefinition(skillDefinition, skillLevel);
        var record = new SkillRecord
        {
            skill_id = ProgressionDataUtils.to_string_name(skillDefinition.SkillId),
            display_name = skillDefinition.DisplayName,
            skill_type = ProgressionDataUtils.to_string_name(skillDefinition.SkillType),
            icon_id = ProgressionDataUtils.to_string_name(skillDefinition.IconId),
            target_mode = combat != null ? combat.TargetModeKind : BattleTargetMode.Unknown,
            target_team_filter =
                combat != null ? combat.TargetFilterKind : BattleTargetFilter.Unknown,
            range_pattern = ProgressionDataUtils.to_string_name(
                combat != null ? combat.RangePattern : new StringName("")
            ),
            range_value = effectiveDefinition.RangeValue,
            actor_effective_cast_range =
                actor != null
                    ? BattleRangeService.GetEffectiveSkillRange(
                        actor,
                        skillDefinition,
                        _skillCatalog
                    )
                    : 0,
            actor_effective_range =
                actor != null
                    ? BattleRangeService.GetEffectiveSkillThreatRange(
                        actor,
                        skillDefinition,
                        _skillCatalog
                    )
                    : 0,
            area_pattern = BattleTypedNames.ToAreaPattern(
                effectiveDefinition.AreaPattern
            ),
            area_value = effectiveDefinition.AreaValue,
            target_selection_mode =
                combat != null
                    ? combat.TargetSelectionModeKind
                    : BattleTargetSelectionMode.Unknown,
            min_target_count = combat != null ? combat.MinTargetCount : 0,
            max_target_count = effectiveDefinition.MaxTargetCount,
            ai_tags = CopyStringNameList(combat?.AiTags),
            delivery_categories = CopyStringNameList(combat?.DeliveryCategories),
            required_weapon_families = CopyStringNameList(combat?.RequiredWeaponFamilies),
            allows_natural_weapon = combat?.AllowsNaturalWeapon ?? false,
            required_weapon_type_ids = CopyStringNameList(combat?.RequiredWeaponTypeIds),
            excluded_weapon_families = CopyStringNameList(combat?.ExcludedWeaponFamilies),
            excluded_weapon_type_ids = CopyStringNameList(combat?.ExcludedWeaponTypeIds),
        };
        return record;
    }

    private int GetUnitSkillLevel(BattleUnitState unitState, StringName skillId)
    {
        if (unitState == null || IsEmpty(skillId))
        {
            return 0;
        }
        int resolvedLevel = 0;
        BattleSkillAvailabilityView availabilityView = GetActorAvailabilityView(
            unitState,
            _cachedSkillDefinitions
        );
        foreach (BattleAvailableSkillEntry entry in availabilityView.SkillEntries)
        {
            if (entry?.IsSelectable == true && entry.EntryRef.SkillId == skillId)
                resolvedLevel = Mathf.Max(resolvedLevel, entry.SkillLevel);
        }
        return resolvedLevel;
    }

    private static Vector2I NormalizeFootprint(Vector2I footprintSize)
    {
        return new Vector2I(Mathf.Max(footprintSize.X, 1), Mathf.Max(footprintSize.Y, 1));
    }

    private static List<StringName> CopyStringNameList(IEnumerable<StringName> source)
    {
        var result = new List<StringName>();
        if (source == null)
        {
            return result;
        }
        foreach (StringName value in source)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(value);
            if (!IsEmpty(normalized))
            {
                result.Add(normalized);
            }
        }
        return result;
    }

    internal sealed class SkillRecord
    {
        public StringName skill_id = "";
        public string display_name = "";
        public StringName skill_type = "";
        public StringName icon_id = "";
        public BattleTargetMode target_mode = BattleTargetMode.Unknown;
        public BattleTargetFilter target_team_filter = BattleTargetFilter.Unknown;
        public StringName range_pattern = "";
        public int range_value;
        public int actor_effective_cast_range;
        public int actor_effective_range;
        public BattleAreaPattern area_pattern = BattleAreaPattern.Unknown;
        public int area_value;
        public BattleTargetSelectionMode target_selection_mode = BattleTargetSelectionMode.Unknown;
        public int min_target_count;
        public int max_target_count;
        public List<StringName> ai_tags = new();
        public List<StringName> delivery_categories = new();
        public List<StringName> required_weapon_families = new();
        public bool allows_natural_weapon;
        public List<StringName> required_weapon_type_ids = new();
        public List<StringName> excluded_weapon_families = new();
        public List<StringName> excluded_weapon_type_ids = new();
    }

    private static bool FailLoud(string message)
    {
        return BattleAiPayloadGuard.FailLoud(
            message,
            new Dictionary<string, string> { ["source"] = "BattleAiQueryService" }
        );
    }

    private static bool IsEmpty(StringName value)
    {
        return value == null || string.IsNullOrEmpty(value.ToString());
    }

    private static int CompareCoords(Vector2I left, Vector2I right)
    {
        int yCompare = left.Y.CompareTo(right.Y);
        return yCompare != 0 ? yCompare : left.X.CompareTo(right.X);
    }
}
