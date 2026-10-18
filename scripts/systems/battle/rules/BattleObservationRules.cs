using System;
using System.Collections.Generic;
using Godot;

/// <summary>Pure observation queries shared by target validation, AI and presentation.</summary>
internal static class BattleObservationRules
{
    /// <summary>Creates an information-limited detached board; never changes the source roster or cells.</summary>
    internal static BattleDetachedPreviewState CreateObservedPreviewState(BattleState source,
        BattleGridService grid, BattleUnitState observer)
    {
        var detached = BattleDetachedPreviewState.Create(source);
        if (source == null || observer == null) return detached;
        detached.State.RestoreObjectiveState(source.ObjectiveRuntimeState, source.FinalDecision);
        var actorCopy = detached.GetUnit(observer.unit_id);
        var removeIds = new HashSet<StringName>();
        var factions = new HashSet<StringName>();
        foreach (var unit in source.Units()) factions.Add(unit.faction_id);
        // Freeze reciprocal knowledge before applying a one-faction roster mask. An unknown
        // enemy observer may still know our actor's position; removing it must not erase that fact.
        foreach (var unit in source.Units())
        {
            var projection = unit.ConcealmentState.FrozenObservationProjection == null
                ? new Dictionary<StringName, BattleObservationResult>()
                : new Dictionary<StringName, BattleObservationResult>(unit.ConcealmentState.FrozenObservationProjection);
            foreach (var faction in factions) projection[faction] = ResolveForFaction(source, grid, faction, unit);
            if (detached.GetUnit(unit.unit_id) is { } copy) copy.ConcealmentState.FrozenObservationProjection = projection;
        }
        foreach (var unit in source.Units())
        {
            if (CanTarget(source, grid, observer, unit)) continue;
            removeIds.Add(unit.unit_id);
            // Terrain remains observable even if its emitter is not. Keep detached copies on the
            // observer solely for board queries after the hidden emitter is removed from this roster.
            if (actorCopy != null)
            {
                foreach (var field in unit.ConcealmentState.SmokeFields) actorCopy.ConcealmentState.SmokeFields.Add(field.Clone());
                foreach (var field in unit.ConcealmentState.DarknessFields) actorCopy.ConcealmentState.DarknessFields.Add(field.Clone());
            }
        }
        foreach (var id in removeIds)
        {
            detached.State.RemoveUnit(id);
            detached.State.ally_unit_ids.Remove(id);
            detached.State.enemy_unit_ids.Remove(id);
        }
        foreach (var cell in detached.State.Cells())
            if (removeIds.Contains(cell.occupant_unit_id)) cell.ClearOccupant();
        return detached;
    }

    internal static IReadOnlyList<BattleObservationClue> CollectClues(BattleState state, StringName faction)
    {
        var clues = new List<BattleObservationClue>();
        if (state == null) return clues;
        foreach (var unit in state.Units())
            if (unit.faction_id != faction && unit.ConcealmentState.Observations.TryGetValue(faction, out var memory)
                && memory.LastKnownCoord.HasValue)
                clues.Add(new(memory.LastKnownCoord.Value, memory.LastKnownTu));
        return clues.AsReadOnly();
    }
    internal static StringName GetPlayerFaction(BattleState state)
    {
        if (state != null)
            foreach (var id in state.GetAllyUnitIdsTyped())
                if (state.GetUnit(id) is { } ally) return ally.faction_id;
        return "player";
    }

    internal static bool IsKnownToPlayer(BattleState state, BattleUnitState target)
    {
        using var grid = new BattleGridService();
        return ResolveForFaction(state, grid, GetPlayerFaction(state), target).CanTarget;
    }
    internal static bool IsKnown(BattleState state, BattleGridService grid, BattleUnitState observer, BattleUnitState target)
        => observer != null && ResolveForFaction(state, grid, observer.faction_id, target).CanTarget;
    internal static bool CanTarget(BattleState state, BattleGridService grid, BattleUnitState observer, BattleUnitState target)
        => IsKnown(state, grid, observer, target);

    internal static BattleObservationResult ResolveForFaction(BattleState state, BattleGridService grid,
        StringName faction, BattleUnitState target)
    {
        if (target == null) return default;
        if (target.ConcealmentState.FrozenObservationProjection?.TryGetValue(faction, out var frozen) == true)
            return frozen;
        target.ConcealmentState.Observations.TryGetValue(faction, out var memory);
        var unknown = new BattleObservationResult(BattleObservationKind.Unknown, memory?.LastKnownCoord, memory?.LastKnownTu ?? -1);
        if (target.faction_id == faction || !target.IsAlive())
            return new(BattleObservationKind.Visible, target.GetAnchorCoord(), Now(state));
        bool invisible = BattleConcealmentRules.IsInvisible(target);
        bool hidden = BattleConcealmentRules.CaptureQualification(target, faction).HiddenUndetected;
        // Preserve the existing fully observable board when no concealment is active.
        if (!invisible && !hidden) return new(BattleObservationKind.Visible, target.GetAnchorCoord(), Now(state));
        if (state == null || grid == null) return unknown;
        foreach (var observer in state.AliveUnits())
        {
            if (observer.faction_id != faction || !HasObservablePath(state, grid, observer, target)) continue;
            int distance = grid.GetDistanceBetweenUnits(observer, target);
            if (invisible && (distance <= 1 || (distance <= 6 && memory?.SearchLocatedUntilTu > Now(state))))
                return new(BattleObservationKind.LocatedInvisible, target.GetAnchorCoord(), Now(state));
        }
        return unknown;
    }

    internal static bool HasObservablePath(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target)
        => state != null && grid != null && observer != null && target != null
            && BattleSkillLineOfSightRules.HasClearTargetLine(state, grid, observer, target);

    internal static int Now(BattleState state) => Math.Max(state?.timeline?.current_tu ?? 0, 0);

    internal static bool IsSmokeCell(BattleState state, Vector2I cell)
    {
        if (state == null) return false;
        foreach (var owner in state.Units())
            foreach (var field in owner.ConcealmentState.SmokeFields)
                if (field.ExpiresAtTu > Now(state) && field.Cells.Contains(cell)) return true;
        return false;
    }

    internal static bool IsUnitInSmoke(BattleState state, BattleUnitState unit)
    {
        if (unit == null) return false;
        foreach (var cell in unit.GetOccupiedCoordsTyped()) if (IsSmokeCell(state, cell)) return true;
        return false;
    }

    internal static bool HasVisualAttackDisadvantage(BattleState state, BattleGridService grid,
        BattleUnitState attacker, BattleUnitState target)
    {
        if (BattleConcealmentRules.IsInvisible(target) || IsUnitInSmoke(state, attacker) || IsUnitInSmoke(state, target)) return true;
        var rays = BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, attacker, target);
        if (rays.Count == 0) return false;
        // At least one unobscured ray is sufficient; overlapping fields remain one disadvantage.
        foreach (var ray in rays)
        {
            bool obscured = false;
            foreach (var cell in ray.SupercoverCells) if (IsSmokeCell(state, cell)) { obscured = true; break; }
            if (!obscured) return false;
        }
        return true;
    }

    internal static bool IsEnvironmentObscuredForObserver(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target)
    {
        bool darkvision = observer?.HasVisionTag("darkvision") == true || observer?.HasVisionTag("superior_darkvision") == true;
        foreach (var cell in target.GetOccupiedCoordsTyped())
        {
            if (IsSmokeCell(state, cell)) continue;
            var light = GetIllumination(state, grid, cell);
            if (light != BattleIlluminationKind.Dark && (light != BattleIlluminationKind.Dim || darkvision)) return false;
        }
        return true;
    }

    internal static BattleIlluminationKind GetIllumination(BattleState state, BattleGridService grid, Vector2I cell)
    {
        if (state == null || grid == null || state.GetCell(cell) == null) return BattleIlluminationKind.Unknown;
        // Explicit magical darkness overrides local illumination; smoke is orthogonal to light.
        foreach (var owner in state.Units())
            foreach (var field in owner.ConcealmentState.DarknessFields)
                if (field.ExpiresAtTu > Now(state) && field.Cells.Contains(cell)) return BattleIlluminationKind.Dark;
        if (BattleLocalIlluminationRules.IsCellMoonlit(state, grid, cell)) return BattleIlluminationKind.Bright;
        var environment = state.GetEnvironmentSnapshot();
        if (environment.HasGlobalTag("night")) return BattleIlluminationKind.Dim;
        if (environment.WorldStep >= 0 || environment.HasGlobalTag("day") || environment.HasGlobalTag("dawn"))
            return BattleIlluminationKind.Bright;
        return BattleIlluminationKind.Unknown;
    }

    internal static bool HasEnvironmentalConcealment(BattleState state, BattleGridService grid, BattleUnitState actor)
    {
        bool allObscured = true;
        foreach (var cell in actor.GetOccupiedCoordsTyped())
        {
            var light = GetIllumination(state, grid, cell);
            if (!IsSmokeCell(state, cell) && light != BattleIlluminationKind.Dim && light != BattleIlluminationKind.Dark)
                allObscured = false;
        }
        if (allObscured) return true;
        foreach (var observer in state.AliveUnits())
            if (observer.faction_id != actor.faction_id && HasObservablePath(state, grid, observer, actor)) return false;
        return true;
    }

    internal static bool CanFactionObserveCell(BattleState state, BattleGridService grid, StringName faction, Vector2I cell)
    {
        if (state?.GetCell(cell) == null) return false;
        foreach (var observer in state.AliveUnits())
        {
            if (observer.faction_id != faction) continue;
            foreach (var origin in observer.GetOccupiedCoordsTyped())
                if (HasClearCellPath(state, grid, origin, cell)) return true;
        }
        return false;
    }

    internal static int GetLandingFootprintDistance(BattleGridService grid, BattleUnitState actor, Vector2I landing)
    {
        int distance = int.MaxValue;
        foreach (var origin in actor.GetOccupiedCoordsTyped())
        foreach (var destination in grid.GetFootprintCoords(landing, actor.GetFootprintSize()))
            distance = Math.Min(distance, Math.Abs(origin.X - destination.X) + Math.Abs(origin.Y - destination.Y));
        return distance;
    }

    internal static bool HasSoundPropagationPath(BattleState state, BattleGridService grid,
        BattleUnitState source, BattleUnitState listener)
    {
        if (source == null || listener == null) return false;
        foreach (var origin in source.GetOccupiedCoordsTyped())
        foreach (var destination in listener.GetOccupiedCoordsTyped())
            if (HasClearCellPath(state, grid, origin, destination, blockBarriers: true)) return true;
        return false;
    }

    internal static string GetObservedLandingBlockReason(BattleState state, BattleGridService grid,
        BattleUnitState actor, Vector2I landing, int maximumDistance)
    {
        if (state == null || grid == null || actor == null || landing == actor.GetAnchorCoord())
            return "位移落点无效。";
        if (maximumDistance > 0 && GetLandingFootprintDistance(grid, actor, landing) > maximumDistance)
            return "目标地格超出技能施放距离。";
        foreach (var destination in grid.GetFootprintCoords(landing, actor.GetFootprintSize()))
        {
            bool observed = false;
            foreach (var origin in actor.GetOccupiedCoordsTyped())
                if (HasClearCellPath(state, grid, origin, destination, blockBarriers: true))
                { observed = true; break; }
            if (!observed) return "目标落点不可见，或被墙体、屏障阻挡。";
        }
        // Only known occupancy participates in command legality. Actual collision is resolved
        // by the committed relocation and records faction-local observation evidence.
        var observedState = CreateObservedPreviewState(state, grid, actor);
        return grid.CanPlaceUnit(observedState.State, observedState.GetUnit(actor.unit_id), landing, true)
            ? "" : "目标地格无法作为位移落点。";
    }

    // Supercover wall clipping also serves sound and fixed-area placement. Units do not block these rays.
    internal static bool HasClearCellPath(BattleState state, BattleGridService grid, Vector2I from, Vector2I to,
        bool blockBarriers = false)
    {
        if (state == null || grid == null) return false;
        int dx = Math.Abs(to.X - from.X), dy = Math.Abs(to.Y - from.Y), ix = 0, iy = 0;
        Vector2I x = new(Math.Sign(to.X - from.X), 0), y = new(0, Math.Sign(to.Y - from.Y));
        var current = from;
        bool Clear(Vector2I a, Vector2I b) => state.GetCell(b)?.passable == true
            && grid.GetEdgeFace(state, a, b)?.feature_blocks_los != true
            && grid.CanCrossEdgeBetween(state, a, b)
            && (!blockBarriers || !BattleBarrierBoundaryRules.HasActiveBarrierBoundaryBetween(state, grid, a, b));
        while (ix < dx || iy < dy)
        {
            long decision = (1L + 2L * ix) * dy - (1L + 2L * iy) * dx;
            if (decision == 0)
            {
                if (!Clear(current, current + x) || !Clear(current, current + y)
                    || !Clear(current + x, current + x + y) || !Clear(current + y, current + x + y)) return false;
                current += x + y; ix++; iy++;
            }
            else
            {
                var next = current + (decision < 0 ? x : y);
                if (!Clear(current, next)) return false;
                current = next;
                if (decision < 0) ix++; else iy++;
            }
        }
        return true;
    }
}
