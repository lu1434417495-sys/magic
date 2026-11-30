using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Single-frame, read-only render snapshot captured once at the beginning of
/// <see cref="WorldMapView._Draw"/>. Eliminates per-cell faction dictionary lookups
/// and centralizes pre-resolved fog, quest, encounter risk, and settlement state queries.
/// </summary>
internal sealed class WorldMapRenderSnapshot
{
    internal const int CardinalNorth = 1;
    internal const int CardinalEast = 2;
    internal const int CardinalSouth = 4;
    internal const int CardinalWest = 8;

    internal const int DiagonalNorthEast = 1;
    internal const int DiagonalSouthEast = 2;
    internal const int DiagonalSouthWest = 4;
    internal const int DiagonalNorthWest = 8;

    private static readonly IReadOnlySet<Vector2I> EmptyCoordSet = new HashSet<Vector2I>();
    private static readonly IReadOnlySet<StringName> EmptyStringNameSet =
        new HashSet<StringName>();
    private static readonly IReadOnlyDictionary<StringName, SettlementQuestBadgeKind>
        EmptySettlementQuestBadges = new Dictionary<StringName, SettlementQuestBadgeKind>();
    private static readonly IReadOnlyDictionary<StringName, WorldHoverRiskLevel>
        EmptyEncounterRiskLevels = new Dictionary<StringName, WorldHoverRiskLevel>();

    private readonly IReadOnlySet<Vector2I> _visibleCells;
    private readonly IReadOnlySet<Vector2I> _exploredCells;
    private readonly IReadOnlySet<Vector2I> _revealedCells;

    internal Vector2I WorldSizeCells { get; }
    internal WorldRuntimeData WorldData { get; }
    internal Vector2I PlayerCoord { get; }
    internal Vector2I SelectedCoord { get; }
    internal bool PlayerVisibleOnMap { get; }
    internal string PlayerFactionId { get; }
    internal int WorldStep { get; }

    internal IReadOnlySet<Vector2I> VisibleCells => _visibleCells;
    internal IReadOnlySet<Vector2I> ExploredCells => _exploredCells;
    internal IReadOnlySet<Vector2I> RevealedCells => _revealedCells;

    internal IReadOnlySet<StringName> ActiveQuestEncounterAnchorIds { get; }
    internal IReadOnlyDictionary<StringName, SettlementQuestBadgeKind> SettlementQuestBadges { get; }
    internal IReadOnlyDictionary<StringName, WorldHoverRiskLevel> EncounterRiskLevels { get; }

    internal Vector2I? TrackedQuestTargetCoord { get; }
    internal string TrackedQuestLabel { get; }
    internal bool TrackedQuestClaimable { get; }

    private WorldMapRenderSnapshot(
        Vector2I worldSizeCells,
        WorldRuntimeData worldData,
        Vector2I playerCoord,
        Vector2I selectedCoord,
        bool playerVisibleOnMap,
        string playerFactionId,
        int worldStep,
        IReadOnlySet<Vector2I> visibleCells,
        IReadOnlySet<Vector2I> exploredCells,
        IReadOnlySet<Vector2I> revealedCells,
        IReadOnlySet<StringName> activeQuestEncounterAnchorIds,
        IReadOnlyDictionary<StringName, SettlementQuestBadgeKind> settlementQuestBadges,
        IReadOnlyDictionary<StringName, WorldHoverRiskLevel> encounterRiskLevels,
        Vector2I? trackedQuestTargetCoord,
        string trackedQuestLabel,
        bool trackedQuestClaimable
    )
    {
        WorldSizeCells = worldSizeCells;
        WorldData = worldData ?? WorldRuntimeData.Empty();
        PlayerCoord = playerCoord;
        SelectedCoord = selectedCoord;
        PlayerVisibleOnMap = playerVisibleOnMap;
        PlayerFactionId = playerFactionId ?? "";
        WorldStep = Math.Max(worldStep, 0);
        _visibleCells = visibleCells ?? EmptyCoordSet;
        _exploredCells = exploredCells ?? EmptyCoordSet;
        _revealedCells = revealedCells ?? EmptyCoordSet;
        ActiveQuestEncounterAnchorIds = activeQuestEncounterAnchorIds ?? EmptyStringNameSet;
        SettlementQuestBadges = settlementQuestBadges ?? EmptySettlementQuestBadges;
        EncounterRiskLevels = encounterRiskLevels ?? EmptyEncounterRiskLevels;
        TrackedQuestTargetCoord = trackedQuestTargetCoord;
        TrackedQuestLabel = trackedQuestLabel ?? "";
        TrackedQuestClaimable = trackedQuestClaimable;
    }

    internal static WorldMapRenderSnapshot Capture(
        WorldMapGridSystem gridSystem,
        WorldMapFogSystem fogSystem,
        WorldRuntimeData worldData,
        Vector2I playerCoord,
        Vector2I selectedCoord,
        bool playerVisibleOnMap,
        string playerFactionId,
        int worldStep,
        IReadOnlySet<StringName> activeQuestEncounterAnchorIds,
        IReadOnlyDictionary<StringName, SettlementQuestBadgeKind> settlementQuestBadges,
        IReadOnlyDictionary<StringName, WorldHoverRiskLevel> encounterRiskLevels,
        Vector2I? trackedQuestTargetCoord,
        string trackedQuestLabel,
        bool trackedQuestClaimable
    )
    {
        IReadOnlySet<Vector2I> visible = EmptyCoordSet;
        IReadOnlySet<Vector2I> explored = EmptyCoordSet;
        IReadOnlySet<Vector2I> revealed = EmptyCoordSet;
        if (fogSystem != null)
        {
            fogSystem.GetFactionFogSets(playerFactionId, out visible, out explored, out revealed);
        }

        Vector2I worldSize =
            gridSystem != null
                ? gridSystem.GetWorldSizeCells()
                : fogSystem?.GetWorldSizeCells() ?? Vector2I.Zero;

        return new WorldMapRenderSnapshot(
            worldSize,
            worldData,
            playerCoord,
            selectedCoord,
            playerVisibleOnMap,
            playerFactionId,
            worldStep,
            visible,
            explored,
            revealed,
            activeQuestEncounterAnchorIds,
            settlementQuestBadges,
            encounterRiskLevels,
            trackedQuestTargetCoord,
            trackedQuestLabel,
            trackedQuestClaimable
        );
    }

    internal bool IsInsideWorld(Vector2I coord) =>
        coord.X >= 0
        && coord.Y >= 0
        && coord.X < WorldSizeCells.X
        && coord.Y < WorldSizeCells.Y;

    internal WorldMapFogStateKind GetFogState(Vector2I coord)
    {
        if (!IsInsideWorld(coord))
            return WorldMapFogStateKind.Unexplored;
        if (_visibleCells.Contains(coord))
            return WorldMapFogStateKind.Visible;
        if (_exploredCells.Contains(coord) || _revealedCells.Contains(coord))
            return WorldMapFogStateKind.Explored;
        return WorldMapFogStateKind.Unexplored;
    }

    internal bool IsVisible(Vector2I coord) =>
        IsInsideWorld(coord) && _visibleCells.Contains(coord);

    internal bool IsDiscovered(Vector2I coord) =>
        IsInsideWorld(coord)
        && (
            _visibleCells.Contains(coord)
            || _exploredCells.Contains(coord)
            || _revealedCells.Contains(coord)
        );

    internal bool IsUnexploredInWorld(Vector2I coord) =>
        IsInsideWorld(coord) && !IsDiscovered(coord);

    internal int GetUnexploredNeighborCardinalMask(Vector2I coord)
    {
        int mask = 0;
        if (IsUnexploredInWorld(new Vector2I(coord.X, coord.Y - 1)))
            mask |= CardinalNorth;
        if (IsUnexploredInWorld(new Vector2I(coord.X + 1, coord.Y)))
            mask |= CardinalEast;
        if (IsUnexploredInWorld(new Vector2I(coord.X, coord.Y + 1)))
            mask |= CardinalSouth;
        if (IsUnexploredInWorld(new Vector2I(coord.X - 1, coord.Y)))
            mask |= CardinalWest;
        return mask;
    }

    internal int GetUnexploredNeighborDiagonalMask(Vector2I coord)
    {
        int mask = 0;
        if (IsUnexploredInWorld(new Vector2I(coord.X + 1, coord.Y - 1)))
            mask |= DiagonalNorthEast;
        if (IsUnexploredInWorld(new Vector2I(coord.X + 1, coord.Y + 1)))
            mask |= DiagonalSouthEast;
        if (IsUnexploredInWorld(new Vector2I(coord.X - 1, coord.Y + 1)))
            mask |= DiagonalSouthWest;
        if (IsUnexploredInWorld(new Vector2I(coord.X - 1, coord.Y - 1)))
            mask |= DiagonalNorthWest;
        return mask;
    }

    internal int GetVisibleNeighborCardinalMask(Vector2I coord)
    {
        int mask = 0;
        if (IsVisible(new Vector2I(coord.X, coord.Y - 1)))
            mask |= CardinalNorth;
        if (IsVisible(new Vector2I(coord.X + 1, coord.Y)))
            mask |= CardinalEast;
        if (IsVisible(new Vector2I(coord.X, coord.Y + 1)))
            mask |= CardinalSouth;
        if (IsVisible(new Vector2I(coord.X - 1, coord.Y)))
            mask |= CardinalWest;
        return mask;
    }

    internal int GetVisibleNeighborDiagonalMask(Vector2I coord)
    {
        int mask = 0;
        if (IsVisible(new Vector2I(coord.X + 1, coord.Y - 1)))
            mask |= DiagonalNorthEast;
        if (IsVisible(new Vector2I(coord.X + 1, coord.Y + 1)))
            mask |= DiagonalSouthEast;
        if (IsVisible(new Vector2I(coord.X - 1, coord.Y + 1)))
            mask |= DiagonalSouthWest;
        if (IsVisible(new Vector2I(coord.X - 1, coord.Y - 1)))
            mask |= DiagonalNorthWest;
        return mask;
    }

    internal int GetNonVisibleNeighborCardinalMask(Vector2I coord)
    {
        int mask = 0;
        if (!IsVisible(new Vector2I(coord.X, coord.Y - 1)))
            mask |= CardinalNorth;
        if (!IsVisible(new Vector2I(coord.X + 1, coord.Y)))
            mask |= CardinalEast;
        if (!IsVisible(new Vector2I(coord.X, coord.Y + 1)))
            mask |= CardinalSouth;
        if (!IsVisible(new Vector2I(coord.X - 1, coord.Y)))
            mask |= CardinalWest;
        return mask;
    }

    internal int GetNonVisibleNeighborDiagonalMask(Vector2I coord)
    {
        int mask = 0;
        if (!IsVisible(new Vector2I(coord.X + 1, coord.Y - 1)))
            mask |= DiagonalNorthEast;
        if (!IsVisible(new Vector2I(coord.X + 1, coord.Y + 1)))
            mask |= DiagonalSouthEast;
        if (!IsVisible(new Vector2I(coord.X - 1, coord.Y + 1)))
            mask |= DiagonalSouthWest;
        if (!IsVisible(new Vector2I(coord.X - 1, coord.Y - 1)))
            mask |= DiagonalNorthWest;
        return mask;
    }

    internal bool IsEncounterQuestTarget(StringName entityId) =>
        entityId != "" && ActiveQuestEncounterAnchorIds.Contains(entityId);

    internal bool IsEncounterSuppressed(EncounterAnchorData anchor) =>
        anchor != null && anchor.suppressed_until_step > WorldStep;

    internal WorldHoverRiskLevel GetEncounterRiskLevel(StringName entityId) =>
        entityId != "" && EncounterRiskLevels.TryGetValue(entityId, out WorldHoverRiskLevel risk)
            ? risk
            : WorldHoverRiskLevel.None;

    internal SettlementQuestBadgeKind GetSettlementQuestBadge(string settlementId)
    {
        if (string.IsNullOrEmpty(settlementId) || SettlementQuestBadges.Count == 0)
            return SettlementQuestBadgeKind.None;
        return SettlementQuestBadges.TryGetValue(
            new StringName(settlementId),
            out SettlementQuestBadgeKind badgeKind
        )
            ? badgeKind
            : SettlementQuestBadgeKind.None;
    }

    internal bool IsSettlementVisited(WorldMapSettlementRecordData settlement) =>
        settlement?.SettlementState?.Visited == true;
}
