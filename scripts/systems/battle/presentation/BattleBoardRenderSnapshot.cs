using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal sealed class BattleBoardCellSnapshot
{
    private readonly ReadOnlyCollection<StringName> _propIds;
    private readonly ReadOnlyCollection<StringName> _terrainOverlayIds;

    internal BattleBoardCellSnapshot(
        Vector2I coord,
        int height,
        StringName baseTerrain,
        IEnumerable<StringName> propIds,
        IEnumerable<StringName> terrainOverlayIds,
        BattleLocalIlluminationResult localIllumination = default,
        BattleIlluminationKind illuminationKind = BattleIlluminationKind.Unknown
    )
    {
        Coord = coord;
        Height = height;
        BaseTerrain = baseTerrain;
        _propIds = new List<StringName>(propIds ?? Array.Empty<StringName>()).AsReadOnly();
        _terrainOverlayIds = new List<StringName>(
            terrainOverlayIds ?? Array.Empty<StringName>()
        ).AsReadOnly();
        LocalIllumination = localIllumination;
        IlluminationKind = illuminationKind;
    }

    internal Vector2I Coord { get; }
    internal int Height { get; }
    internal StringName BaseTerrain { get; }
    internal IReadOnlyList<StringName> PropIds => _propIds;
    internal IReadOnlyList<StringName> TerrainOverlayIds => _terrainOverlayIds;
    internal BattleLocalIlluminationResult LocalIllumination { get; }
    internal BattleIlluminationKind IlluminationKind { get; }
}

internal sealed class BattleBoardEdgeSnapshot
{
    private readonly ReadOnlyCollection<int> _dropFaceLayerHeights;

    internal BattleBoardEdgeSnapshot(
        Vector2I originCoord,
        Vector2I neighborCoord,
        Vector2I direction,
        IEnumerable<int> dropFaceLayerHeights,
        BattleEdgeRenderKind featureRenderKind,
        int featureLayers,
        int fromHeight,
        bool blocksMovement
    )
    {
        OriginCoord = originCoord;
        NeighborCoord = neighborCoord;
        Direction = direction;
        _dropFaceLayerHeights = new List<int>(
            dropFaceLayerHeights ?? Array.Empty<int>()
        ).AsReadOnly();
        FeatureRenderKind = featureRenderKind;
        FeatureLayers = Math.Max(featureLayers, 0);
        FromHeight = fromHeight;
        BlocksMovement = blocksMovement;
    }

    internal Vector2I OriginCoord { get; }
    internal Vector2I NeighborCoord { get; }
    internal Vector2I Direction { get; }
    internal IReadOnlyList<int> DropFaceLayerHeights => _dropFaceLayerHeights;
    internal BattleEdgeRenderKind FeatureRenderKind { get; }
    internal int FeatureLayers { get; }
    internal int FromHeight { get; }
    internal bool BlocksMovement { get; }
    internal bool HasDropFace => _dropFaceLayerHeights.Count > 0;
    internal bool HasFeatureFace =>
        FeatureRenderKind == BattleEdgeRenderKind.Wall && FeatureLayers > 0;
}

internal sealed class BattleBoardUnitSnapshot
{
    private readonly ReadOnlyCollection<Vector2I> _occupiedCoords;

    internal BattleBoardUnitSnapshot(
        StringName unitId,
        string displayName,
        StringName factionId,
        bool isAlive,
        Vector2I anchorCoord,
        IEnumerable<Vector2I> occupiedCoords,
        StringName battleSpriteAssetId,
        int currentHp,
        int maxHp,
        BattleFacing facing = BattleFacing.East,
        bool facingLocked = false,
        BattleWindupVisualSnapshot windup = null,
        IReadOnlyList<BattleStatusVisualSnapshot> statusVisuals = null,
        bool concealed = false,
        bool locatedInvisible = false,
        int currentShield = 0,
        int maxShield = 0,
        int shieldRemainingTu = -1
    )
    {
        UnitId = unitId;
        DisplayName = displayName ?? "";
        FactionId = factionId;
        IsAlive = isAlive;
        AnchorCoord = anchorCoord;
        _occupiedCoords = new List<Vector2I>(
            occupiedCoords ?? Array.Empty<Vector2I>()
        ).AsReadOnly();
        BattleSpriteAssetId = battleSpriteAssetId;
        CurrentHp = Math.Max(currentHp, 0);
        MaxHp = Math.Max(maxHp, 1);
        Facing = facing;
        FacingLocked = facingLocked;
        Windup = windup;
        StatusVisuals = statusVisuals;
        Concealed = concealed;
        LocatedInvisible = locatedInvisible;
        CurrentShield = Math.Max(currentShield, 0);
        MaxShield = CurrentShield > 0
            ? Math.Max(maxShield, CurrentShield)
            : Math.Max(maxShield, 0);
        ShieldRemainingTu = CurrentShield > 0 ? shieldRemainingTu : -1;
    }

    internal StringName UnitId { get; }
    internal string DisplayName { get; }
    internal StringName FactionId { get; }
    internal bool IsAlive { get; }
    internal Vector2I AnchorCoord { get; }
    internal IReadOnlyList<Vector2I> OccupiedCoords => _occupiedCoords;
    internal StringName BattleSpriteAssetId { get; }
    internal int CurrentHp { get; }
    internal int MaxHp { get; }
    internal BattleFacing Facing { get; }
    internal bool FacingLocked { get; }
    internal BattleWindupVisualSnapshot Windup { get; }
    internal IReadOnlyList<BattleStatusVisualSnapshot> StatusVisuals { get; }
    internal bool Concealed { get; }
    internal bool LocatedInvisible { get; }
    internal int CurrentShield { get; }
    internal int MaxShield { get; }
    internal int ShieldRemainingTu { get; }

    internal bool OccupiesCoord(Vector2I coord)
    {
        foreach (Vector2I occupiedCoord in _occupiedCoords)
        {
            if (occupiedCoord == coord)
                return true;
        }
        return false;
    }
}

public sealed class BattleBoardUnitUpdateSnapshot
{
    internal IReadOnlyDictionary<Vector2I, BattleLocalIlluminationResult> CellIllumination { get; init; }
        = new Dictionary<Vector2I, BattleLocalIlluminationResult>();
    internal IReadOnlyDictionary<Vector2I, BattleIlluminationKind> CellIlluminationKinds { get; init; }
        = new Dictionary<Vector2I, BattleIlluminationKind>();
    internal IReadOnlyList<BattleEquipmentAreaVisualSnapshot> EquipmentAreas { get; init; } = Array.Empty<BattleEquipmentAreaVisualSnapshot>();
    internal IReadOnlyList<Vector2I> SmokeCells { get; init; } = Array.Empty<Vector2I>();
    internal IReadOnlyList<BattleTerrainFieldVisualSnapshot> TerrainFields { get; init; }
        = Array.Empty<BattleTerrainFieldVisualSnapshot>();
    private readonly ReadOnlyCollection<StringName> _requestedUnitIds;
    private readonly ReadOnlyCollection<StringName> _allyUnitIds;
    private readonly ReadOnlyDictionary<StringName, BattleBoardUnitSnapshot> _units;

    internal BattleBoardUnitUpdateSnapshot(
        StringName battleId,
        StringName activeUnitId,
        bool replacesAllUnits,
        IEnumerable<StringName> requestedUnitIds,
        IEnumerable<StringName> allyUnitIds,
        IDictionary<StringName, BattleBoardUnitSnapshot> units,
        IReadOnlyList<BattleBarrierVisualSnapshot> barriers = null
    )
    {
        BattleId = battleId;
        ActiveUnitId = activeUnitId;
        ReplacesAllUnits = replacesAllUnits;
        Barriers = new List<BattleBarrierVisualSnapshot>(barriers ?? Array.Empty<BattleBarrierVisualSnapshot>()).AsReadOnly();
        _requestedUnitIds = new List<StringName>(
            requestedUnitIds ?? Array.Empty<StringName>()
        ).AsReadOnly();
        _allyUnitIds = new List<StringName>(
            allyUnitIds ?? Array.Empty<StringName>()
        ).AsReadOnly();
        _units = new ReadOnlyDictionary<StringName, BattleBoardUnitSnapshot>(
            new Dictionary<StringName, BattleBoardUnitSnapshot>(
                units ?? new Dictionary<StringName, BattleBoardUnitSnapshot>()
            )
        );
    }

    internal StringName BattleId { get; }
    internal StringName ActiveUnitId { get; }
    internal bool ReplacesAllUnits { get; }
    internal IReadOnlyList<BattleBarrierVisualSnapshot> Barriers { get; }
    internal IReadOnlyList<StringName> RequestedUnitIds => _requestedUnitIds;
    internal IReadOnlyList<StringName> AllyUnitIds => _allyUnitIds;
    internal IReadOnlyDictionary<StringName, BattleBoardUnitSnapshot> Units => _units;
}

public sealed class BattleBoardRenderSnapshot
{
    internal IReadOnlyList<BattleEquipmentAreaVisualSnapshot> EquipmentAreas { get; init; } = Array.Empty<BattleEquipmentAreaVisualSnapshot>();
    internal IReadOnlyList<Vector2I> SmokeCells { get; init; } = Array.Empty<Vector2I>();
    internal IReadOnlyList<BattleTerrainFieldVisualSnapshot> TerrainFields { get; init; }
        = Array.Empty<BattleTerrainFieldVisualSnapshot>();
    private readonly ReadOnlyDictionary<Vector2I, BattleBoardCellSnapshot> _cells;
    private readonly ReadOnlyDictionary<StringName, BattleBoardUnitSnapshot> _units;
    private readonly ReadOnlyCollection<BattleBoardEdgeSnapshot> _edges;
    private readonly ReadOnlyCollection<Vector2I> _objectiveMarkerCoords;
    private readonly ReadOnlyCollection<StringName> _allyUnitIds;

    internal BattleBoardRenderSnapshot(
        StringName battleId,
        Vector2I mapSize,
        StringName terrainProfileId,
        StringName activeUnitId,
        IDictionary<Vector2I, BattleBoardCellSnapshot> cells,
        IDictionary<StringName, BattleBoardUnitSnapshot> units,
        IEnumerable<BattleBoardEdgeSnapshot> edges,
        IEnumerable<Vector2I> objectiveMarkerCoords,
        IEnumerable<StringName> allyUnitIds,
        IReadOnlyList<BattleBarrierVisualSnapshot> barriers = null
    )
    {
        Barriers = new List<BattleBarrierVisualSnapshot>(barriers ?? Array.Empty<BattleBarrierVisualSnapshot>()).AsReadOnly();
        BattleId = battleId;
        MapSize = mapSize;
        TerrainProfileId = terrainProfileId;
        ActiveUnitId = activeUnitId;
        _cells = new ReadOnlyDictionary<Vector2I, BattleBoardCellSnapshot>(
            new Dictionary<Vector2I, BattleBoardCellSnapshot>(
                cells ?? new Dictionary<Vector2I, BattleBoardCellSnapshot>()
            )
        );
        _units = new ReadOnlyDictionary<StringName, BattleBoardUnitSnapshot>(
            new Dictionary<StringName, BattleBoardUnitSnapshot>(
                units ?? new Dictionary<StringName, BattleBoardUnitSnapshot>()
            )
        );
        _edges = new List<BattleBoardEdgeSnapshot>(
            edges ?? Array.Empty<BattleBoardEdgeSnapshot>()
        ).AsReadOnly();
        _objectiveMarkerCoords = new List<Vector2I>(
            objectiveMarkerCoords ?? Array.Empty<Vector2I>()
        ).AsReadOnly();
        _allyUnitIds = new List<StringName>(
            allyUnitIds ?? Array.Empty<StringName>()
        ).AsReadOnly();
    }

    private BattleBoardRenderSnapshot(
        StringName battleId,
        Vector2I mapSize,
        StringName terrainProfileId,
        StringName activeUnitId,
        ReadOnlyDictionary<Vector2I, BattleBoardCellSnapshot> cells,
        IDictionary<StringName, BattleBoardUnitSnapshot> units,
        ReadOnlyCollection<BattleBoardEdgeSnapshot> edges,
        ReadOnlyCollection<Vector2I> objectiveMarkerCoords,
        IEnumerable<StringName> allyUnitIds,
        IReadOnlyList<BattleBarrierVisualSnapshot> barriers
    )
    {
        Barriers = barriers;
        BattleId = battleId;
        MapSize = mapSize;
        TerrainProfileId = terrainProfileId;
        ActiveUnitId = activeUnitId;
        _cells = cells;
        _units = new ReadOnlyDictionary<StringName, BattleBoardUnitSnapshot>(
            new Dictionary<StringName, BattleBoardUnitSnapshot>(units)
        );
        _edges = edges;
        _objectiveMarkerCoords = objectiveMarkerCoords;
        _allyUnitIds = new List<StringName>(
            allyUnitIds ?? Array.Empty<StringName>()
        ).AsReadOnly();
    }

    internal StringName BattleId { get; }
    internal Vector2I MapSize { get; }
    internal StringName TerrainProfileId { get; }
    internal StringName ActiveUnitId { get; }
    internal IReadOnlyDictionary<Vector2I, BattleBoardCellSnapshot> Cells => _cells;
    internal IReadOnlyDictionary<StringName, BattleBoardUnitSnapshot> Units => _units;
    internal IReadOnlyList<BattleBoardEdgeSnapshot> Edges => _edges;
    internal IReadOnlyList<Vector2I> ObjectiveMarkerCoords => _objectiveMarkerCoords;
    internal IReadOnlyList<StringName> AllyUnitIds => _allyUnitIds;
    internal IReadOnlyList<BattleBarrierVisualSnapshot> Barriers { get; }
    internal bool IsEmpty => _cells.Count == 0;

    internal bool ContainsCell(Vector2I coord) => _cells.ContainsKey(coord);

    internal BattleBoardCellSnapshot GetCell(Vector2I coord) =>
        _cells.TryGetValue(coord, out BattleBoardCellSnapshot cell) ? cell : null;

    internal BattleBoardUnitSnapshot GetUnit(StringName unitId) =>
        _units.TryGetValue(unitId, out BattleBoardUnitSnapshot unit) ? unit : null;

    internal BattleBoardRenderSnapshot ApplyUnitUpdate(
        BattleBoardUnitUpdateSnapshot update
    )
    {
        if (update == null)
            return this;
        if (update.BattleId != BattleId)
        {
            throw new InvalidOperationException(
                $"Battle board unit update belongs to '{update.BattleId}', expected '{BattleId}'."
            );
        }

        var nextUnits = update.ReplacesAllUnits
            ? new Dictionary<StringName, BattleBoardUnitSnapshot>()
            : new Dictionary<StringName, BattleBoardUnitSnapshot>(_units);
        foreach (StringName unitId in update.RequestedUnitIds)
            nextUnits.Remove(unitId);
        foreach (
            (StringName unitId, BattleBoardUnitSnapshot unit) in update.Units
        )
            nextUnits[unitId] = unit;

        var nextCells = new Dictionary<Vector2I, BattleBoardCellSnapshot>(_cells);
        foreach (var entry in update.CellIllumination)
        {
            if (nextCells.TryGetValue(entry.Key, out var cell))
            {
                BattleIlluminationKind kind =
                    update.CellIlluminationKinds.TryGetValue(entry.Key, out var updatedKind)
                        ? updatedKind
                        : cell.IlluminationKind;
                nextCells[entry.Key] = new(
                    cell.Coord,
                    cell.Height,
                    cell.BaseTerrain,
                    cell.PropIds,
                    cell.TerrainOverlayIds,
                    entry.Value,
                    kind
                );
            }
        }
        foreach (var entry in update.CellIlluminationKinds)
        {
            if (
                !update.CellIllumination.ContainsKey(entry.Key)
                && nextCells.TryGetValue(entry.Key, out var cell)
                && cell.IlluminationKind != entry.Value
            )
            {
                nextCells[entry.Key] = new(
                    cell.Coord,
                    cell.Height,
                    cell.BaseTerrain,
                    cell.PropIds,
                    cell.TerrainOverlayIds,
                    cell.LocalIllumination,
                    entry.Value
                );
            }
        }

        return new BattleBoardRenderSnapshot(
            BattleId,
            MapSize,
            TerrainProfileId,
            update.ActiveUnitId,
            nextCells,
            nextUnits,
            _edges,
            _objectiveMarkerCoords,
            update.AllyUnitIds,
            update.Barriers
        ) { TerrainFields = update.TerrainFields, SmokeCells = update.SmokeCells, EquipmentAreas = update.EquipmentAreas };
    }
}

internal sealed class BattleBoardSnapshotBuilder
{
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> EquipmentAbilityBindings { get; set; }
    private static readonly StringName HpMaxAttributeId = "hp_max";
    private readonly BattleEdgeService _edgeService = new();

    internal BattleBoardRenderSnapshot Build(BattleState battleState,
        Func<StringName, SkillDefinition> resolveSkill = null)
    {
        if (battleState == null)
            return null;

        using var grid = new BattleGridService();
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        foreach (BattleCellState cell in battleState.Cells())
        {
            if (cell == null)
                continue;
            cells[cell.coord] = BuildCell(battleState, grid, cell);
        }

        var units = new Dictionary<StringName, BattleBoardUnitSnapshot>();
        foreach ((StringName unitId, BattleUnitState unit) in battleState.UnitEntries())
        {
            if (unitId == "" || unit == null)
                continue;
            var observation = BattleObservationRules.ResolveForFaction(battleState, grid,
                BattleObservationRules.GetPlayerFaction(battleState), unit);
            if (observation.CanTarget) units[unitId] = BuildUnit(unit, resolveSkill, observation);
        }

        var edges = new List<BattleBoardEdgeSnapshot>();
        foreach (BattleEdgeFaceState edge in _edgeService.GetAllEdgeFaces(battleState))
        {
            if (edge == null)
                continue;
            // Include rising, camera-facing-away cliffs and non-rendering barriers too.
            // Movement boundaries come from the same edge service as pathfinding.
            bool blocksMovement = cells.ContainsKey(edge.neighbor_coord)
                && !_edgeService.IsTraversableBetween(battleState, edge.origin_coord, edge.neighbor_coord);
            if (!edge.HasAnyFace() && !blocksMovement)
                continue;
            edges.Add(
                new BattleBoardEdgeSnapshot(
                    edge.origin_coord,
                    edge.neighbor_coord,
                    edge.direction,
                    edge.drop_face_layer_heights,
                    edge.FeatureRenderKind,
                    edge.feature_layers,
                    edge.from_height,
                    blocksMovement
                )
            );
        }

        return new BattleBoardRenderSnapshot(
            battleState.battle_id,
            battleState.map_size,
            battleState.terrain_profile_id,
            battleState.active_unit_id,
            cells,
            units,
            edges,
            BuildObjectiveMarkerCoords(new BattleStateReadView(battleState).ObjectiveProgress),
            battleState.GetAllyUnitIdsTyped(),
            BattleBarrierVisualSnapshotCapture.CaptureAll(battleState)
        ) { TerrainFields = BattleTerrainFieldVisualSnapshotCapture.CaptureAll(battleState), SmokeCells = BuildSmokeCells(battleState), EquipmentAreas = BattleEquipmentAreaVisualSnapshotCapture.Capture(battleState, EquipmentAbilityBindings) };
    }

    internal BattleBoardUnitUpdateSnapshot BuildUnitUpdate(
        BattleState battleState,
        IEnumerable<StringName> changedUnitIds,
        Func<StringName, SkillDefinition> resolveSkill = null
    )
    {
        if (battleState == null)
            return null;

        var requestedUnitIds = new HashSet<StringName>();
        if (changedUnitIds != null)
        {
            foreach (StringName unitId in changedUnitIds)
            {
                if (unitId != "")
                    requestedUnitIds.Add(unitId);
            }
        }
        bool replacesAllUnits = requestedUnitIds.Count == 0;
        if (replacesAllUnits)
        {
            foreach ((StringName unitId, BattleUnitState _) in battleState.UnitEntries())
            {
                if (unitId != "")
                    requestedUnitIds.Add(unitId);
            }
        }
        // Any observer move can reveal/hide a different unit, so rebuild this projection atomically.
        replacesAllUnits = true;
        foreach (var id in battleState.GetUnitIdsTyped()) requestedUnitIds.Add(id);
        using var observationGrid = new BattleGridService();
        var units = new Dictionary<StringName, BattleBoardUnitSnapshot>();
        foreach (StringName unitId in requestedUnitIds)
        {
            BattleUnitState unit = battleState.GetUnit(unitId);
            if (unit == null) continue;
            var observation = BattleObservationRules.ResolveForFaction(battleState, observationGrid,
                BattleObservationRules.GetPlayerFaction(battleState), unit);
            if (observation.CanTarget) units[unitId] = BuildUnit(unit, resolveSkill, observation);
        }
        return new BattleBoardUnitUpdateSnapshot(
            battleState.battle_id,
            battleState.active_unit_id,
            replacesAllUnits,
            requestedUnitIds,
            battleState.GetAllyUnitIdsTyped(),
            units,
            BattleBarrierVisualSnapshotCapture.CaptureAll(battleState)
        )
        {
            TerrainFields = BattleTerrainFieldVisualSnapshotCapture.CaptureAll(battleState),
            SmokeCells = BuildSmokeCells(battleState),
            EquipmentAreas = BattleEquipmentAreaVisualSnapshotCapture.Capture(battleState, EquipmentAbilityBindings),
            CellIllumination = BuildCellIllumination(battleState, observationGrid),
            CellIlluminationKinds = BuildCellIlluminationKinds(battleState, observationGrid),
        };
    }

    private static IReadOnlyDictionary<Vector2I, BattleLocalIlluminationResult> BuildCellIllumination(
        BattleState state, BattleGridService grid)
    {
        var result = new Dictionary<Vector2I, BattleLocalIlluminationResult>();
        foreach (var cell in state.Cells())
            result[cell.coord] = BattleLocalIlluminationRules.ResolveCellLight(state, grid, cell.coord);
        return new ReadOnlyDictionary<Vector2I, BattleLocalIlluminationResult>(result);
    }

    private static IReadOnlyDictionary<Vector2I, BattleIlluminationKind> BuildCellIlluminationKinds(
        BattleState state, BattleGridService grid)
    {
        var result = new Dictionary<Vector2I, BattleIlluminationKind>();
        foreach (var cell in state.Cells())
            result[cell.coord] = BattleObservationRules.GetIllumination(state, grid, cell.coord);
        return new ReadOnlyDictionary<Vector2I, BattleIlluminationKind>(result);
    }

    private static IReadOnlyList<Vector2I> BuildSmokeCells(BattleState state)
    {
        var cells = new List<Vector2I>();
        foreach (var cell in state.Cells()) if (BattleObservationRules.IsSmokeCell(state, cell.coord)) cells.Add(cell.coord);
        return cells.AsReadOnly();
    }

    private static BattleBoardCellSnapshot BuildCell(
        BattleState battleState,
        BattleGridService grid,
        BattleCellState cell
    ) =>
        new(
            cell.coord,
            cell.current_height,
            cell.base_terrain,
            cell.prop_ids,
            ResolveTerrainOverlayIds(cell),
            BattleLocalIlluminationRules.ResolveCellLight(
                battleState,
                grid,
                cell.coord
            ),
            BattleObservationRules.GetIllumination(battleState, grid, cell.coord)
        );

    private static BattleBoardUnitSnapshot BuildUnit(BattleUnitState unit,
        Func<StringName, SkillDefinition> resolveSkill, BattleObservationResult observation)
    {
        BattleUnitGeometryReadView geometry = unit.GetGeometryReadViewTyped();
        int currentHp = unit.GetCurrentHp();
        int maxHp =
            unit.attribute_snapshot != null
                ? unit.attribute_snapshot.GetValue(HpMaxAttributeId)
                : 0;
        BattleUnitShieldSnapshot shield = unit.GetShieldStateTyped();
        bool hasShield = shield.CurrentHp > 0 && shield.Duration > 0;
        int currentShield = hasShield ? shield.CurrentHp : 0;
        int maxShield = hasShield ? Math.Max(shield.MaxHp, currentShield) : 0;
        int shieldRemainingTu = hasShield ? shield.Duration : -1;
        return new BattleBoardUnitSnapshot(
            unit.unit_id,
            unit.display_name,
            unit.faction_id,
            unit.IsAlive(),
            geometry.AnchorCoord,
            geometry.OccupiedCoords,
            ResolveUnitSpriteAssetId(unit),
            currentHp,
            Math.Max(Math.Max(maxHp, currentHp), 1),
            unit.Facing,
            BattleFacingRules.IsFacingLocked(unit),
            BuildWindup(unit, resolveSkill),
            BattleActionUnitSnapshotCapture.StatusVisuals(unit),
            BattleConcealmentRules.IsHidden(unit) || BattleConcealmentRules.IsInvisible(unit),
            observation.Kind == BattleObservationKind.LocatedInvisible,
            currentShield,
            maxShield,
            shieldRemainingTu
        );
    }

    private static BattleWindupVisualSnapshot BuildWindup(BattleUnitState unit,
        Func<StringName, SkillDefinition> resolveSkill)
    {
        BattlePendingCastState pending = unit.pending_cast;
        if (!unit.IsAlive() || pending?.IsWindup != true)
            return null;
        BattleWindupPresentationStyle style = resolveSkill?.Invoke(pending.SkillId)
            ?.CombatProfile?.Windup?.PresentationStyle ?? BattleWindupPresentationStyle.None;
        if (style == BattleWindupPresentationStyle.None)
            return null;
        // Do not query GetCastProgressRatePercent here: equipment temporal modifiers
        // can roll a save. A view must never consume gameplay randomness.
        bool isPaused = BattleTemporalStatusService.HasTimeStasis(unit);
        return new BattleWindupVisualSnapshot(style, pending.CastSequence, pending.WindupSnapshot.Tier,
            (int)Math.Clamp((long)pending.BaseCastingTimeTu * 100, 0, int.MaxValue),
            Math.Max(pending.RemainingCastProgress, 0), isPaused,
            !isPaused && BattleTemporalStatusService.HasTimeSlow(unit));
    }

    private static StringName ResolveUnitSpriteAssetId(BattleUnitState unit)
    {
        // Authored sprites always win. Generic party artwork is presentation
        // only; it must not write an inferred appearance into battle/save state.
        if (unit.battle_sprite_asset_id != "" || unit.source_member_id == "")
            return unit.battle_sprite_asset_id;
        BattleWeaponProjectionValues weapon = unit.GetWeaponProjectionReadViewTyped().Values;
        if (weapon.ProfileTypeId == "greatsword")
            return "battle.unit.player.greatsword_warrior";
        StringName family = weapon.Family;
        if (family == "bow" || family == "crossbow")
            return "battle.unit.player.archer";
        if (family == "staff")
            return "battle.unit.player.mage";
        return "battle.unit.player.warrior";
    }

    private static IReadOnlyList<StringName> ResolveTerrainOverlayIds(BattleCellState cell)
    {
        var candidates = new List<(StringName OverlayId, int Priority)>();
        foreach (BattleTerrainEffectState effect in cell.timed_terrain_effects)
        {
            if (
                effect == null
                || !BattleTerrainEffectSystem.IsTerrainEffectActive(effect)
                || effect.render_overlay_id == ""
            )
            {
                continue;
            }
            candidates.Add((effect.render_overlay_id, effect.overlay_priority));
        }
        candidates.Sort(
            (left, right) =>
            {
                int priorityOrder = right.Priority.CompareTo(left.Priority);
                return priorityOrder != 0
                    ? priorityOrder
                    : string.CompareOrdinal(
                        left.OverlayId.ToString(),
                        right.OverlayId.ToString()
                    );
            }
        );
        var result = new List<StringName>();
        foreach ((StringName overlayId, int _) in candidates)
        {
            if (!result.Contains(overlayId))
                result.Add(overlayId);
        }
        return result.AsReadOnly();
    }

    private static IReadOnlyList<Vector2I> BuildObjectiveMarkerCoords(
        BattleObjectiveProgressSnapshot progress
    )
    {
        var result = new List<Vector2I>();
        if (progress == null || !progress.IsValid)
            return result.AsReadOnly();

        switch (progress.Mode)
        {
            case BattleObjectiveMode.Escape:
            case BattleObjectiveMode.Escort:
            case BattleObjectiveMode.Intercept:
                AddUniqueCoords(result, progress.ExitCoords);
                break;
            case BattleObjectiveMode.NodeOperation:
                foreach (BattleObjectiveNodeProgressSnapshot node in progress.OperationNodes)
                {
                    if (!node.IsCompleted && !result.Contains(node.Coord))
                        result.Add(node.Coord);
                }
                break;
            case BattleObjectiveMode.Control:
                foreach (
                    BattleObjectiveControlZoneProgressSnapshot zone in progress.ControlZones
                )
                    AddUniqueCoords(result, zone.Coords);
                break;
        }
        return result.AsReadOnly();
    }

    private static void AddUniqueCoords(
        List<Vector2I> destination,
        IEnumerable<Vector2I> coords
    )
    {
        foreach (Vector2I coord in coords ?? Array.Empty<Vector2I>())
        {
            if (!destination.Contains(coord))
                destination.Add(coord);
        }
    }
}
