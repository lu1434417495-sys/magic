using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using Godot;

/// <summary>Pure observation queries shared by target validation, AI and presentation.</summary>
internal static class BattleObservationRules
{
    /// <summary>
    /// Creates a decision-scoped sanitized view for an observer. Wraps the live board zero-copy
    /// when every unit is observable, or allocates a single detached observed CoW copy when any
    /// unit is concealed.
    /// </summary>
    internal static SanitizedBattleView CreateSanitizedView(
        BattleState source,
        BattleGridService grid,
        BattleUnitState observer
    )
    {
        if (source == null || observer == null)
            return default;
        IReadOnlyList<BattleObservationClue> clues = CollectClues(source, observer.faction_id);
        bool hasConcealedUnit = false;
        foreach (BattleUnitState unit in source.EnumerateUnitsReadOnly())
        {
            if (!CanTarget(source, grid, observer, unit))
            {
                hasConcealedUnit = true;
                break;
            }
        }
        if (!hasConcealedUnit)
        {
            return SanitizedBattleView.FromSanitizedState(
                source,
                observer.unit_id,
                observer.faction_id,
                clues,
                isDetachedObservedCopy: false
            );
        }
        BattleDetachedPreviewState detached = CreateObservedPreviewState(source, grid, observer);
        return SanitizedBattleView.FromSanitizedState(
            detached.State,
            observer.unit_id,
            observer.faction_id,
            clues,
            isDetachedObservedCopy: true
        );
    }

    /// <summary>Creates an information-limited detached board; never changes the source roster or cells.</summary>
    internal static BattleDetachedPreviewState CreateObservedPreviewState(BattleState source,
        BattleGridService grid, BattleUnitState observer)
    {
        var detached = BattleDetachedPreviewState.Create(source);
        if (source == null || observer == null) return detached;
        detached.State.RestoreObjectiveState(source.ObjectiveRuntimeState, source.FinalDecision);
        BattleUnitState actorCopy = null;
        bool hasActor = detached.State.ContainsUnit(observer.unit_id);
        var removeIds = new HashSet<StringName>();
        var factions = new HashSet<StringName>();
        var projections = new Dictionary<StringName, FrozenDictionary<StringName, BattleObservationResult>>();
        foreach (var unit in source.EnumerateUnitsReadOnly()) factions.Add(unit.faction_id);
        // Freeze reciprocal knowledge before applying a one-faction roster mask. An unknown
        // enemy observer may still know our actor's position; removing it must not erase that fact.
        foreach (var unit in source.EnumerateUnitsReadOnly())
        {
            if (CanTarget(source, grid, observer, unit))
            {
                var previous = source.GetFrozenObservationProjection(unit);
                var projection = previous == null
                    ? new Dictionary<StringName, BattleObservationResult>(factions.Count)
                    : new Dictionary<StringName, BattleObservationResult>(previous);
                foreach (var faction in factions) projection[faction] = ResolveForFaction(source, grid, faction, unit);
                projections.Add(unit.unit_id, projection.ToFrozenDictionary());
                continue;
            }
            removeIds.Add(unit.unit_id);
            // Terrain remains observable even if its emitter is not. Keep detached copies on the
            // observer solely for board queries after the hidden emitter is removed from this roster.
            if (!hasActor) continue;
            if (unit.ConcealmentState.SmokeFields.Count > 0 || unit.ConcealmentState.DarknessFields.Count > 0)
            {
                actorCopy ??= detached.GetUnit(observer.unit_id);
                foreach (var field in unit.ConcealmentState.SmokeFields) actorCopy.ConcealmentState.SmokeFields.Add(field.Clone());
                foreach (var field in unit.ConcealmentState.DarknessFields) actorCopy.ConcealmentState.DarknessFields.Add(field.Clone());
            }
            foreach (var entry in source.EnumerateCellEntriesReadOnly())
            {
                var light = BattleEquipmentIlluminationRules.ResolveOwnerCell(source, grid, unit, entry.Coord);
                if (!light.IsBright && !light.SuppressesMagicalDarkness) continue;
                actorCopy ??= detached.GetUnit(observer.unit_id);
                actorCopy.ConcealmentState.FrozenIlluminationCells.TryGetValue(entry.Coord, out var previous);
                actorCopy.ConcealmentState.FrozenIlluminationCells[entry.Coord] = new(
                    previous.IsBright || light.IsBright,
                    previous.SuppressesMagicalDarkness || light.SuppressesMagicalDarkness,
                    Math.Max(previous.IsBright ? previous.BrightExpiresAtTu : 0, light.IsBright ? light.BrightExpiresAtTu : 0),
                    Math.Max(previous.SuppressesMagicalDarkness ? previous.SuppressionExpiresAtTu : 0,
                        light.SuppressesMagicalDarkness ? light.SuppressionExpiresAtTu : 0));
            }
        }
        detached.State.SetFrozenObservationProjections(projections);
        foreach (var id in removeIds)
        {
            detached.State.RemoveUnit(id);
            detached.State.ally_unit_ids.Remove(id);
            detached.State.enemy_unit_ids.Remove(id);
        }
        if (removeIds.Count > 0)
        {
            var coordsToClear = new List<Vector2I>();
            foreach (var entry in detached.State.EnumerateCellEntriesReadOnly())
                if (removeIds.Contains(entry.Cell.occupant_unit_id)) coordsToClear.Add(entry.Coord);
            foreach (Vector2I coord in coordsToClear)
                detached.State.GetCellForWrite(coord)?.ClearOccupant();
        }
        return detached;
    }

    internal static IReadOnlyList<BattleObservationClue> CollectClues(BattleState state, StringName faction)
    {
        var clues = new List<BattleObservationClue>();
        if (state == null) return clues;
        foreach (var unit in state.EnumerateUnitsReadOnly())
            if (unit.faction_id != faction && unit.ConcealmentState.Observations.TryGetValue(faction, out var memory)
                && memory.LastKnownCoord.HasValue)
                clues.Add(new(memory.LastKnownCoord.Value, memory.LastKnownTu));
        return clues.AsReadOnly();
    }
    internal static StringName GetPlayerFaction(BattleState state)
    {
        if (state != null)
            foreach (var id in state.GetAllyUnitIdsTyped())
                if (state.TryResolveUnitReadOnly(id, out var ally) && ally != null) return ally.faction_id;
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
        StringName faction, BattleUnitState target, bool revealDefeated = true)
        => ResolveForFaction(state, grid, faction, target, null, revealDefeated);

    internal static BattleObservationResult ResolveForFaction(BattleState state, BattleGridService grid,
        StringName faction, BattleUnitState target, BattleSkillLineOfSightRules.TargetLineCache targetLineCache,
        bool revealDefeated = true)
    {
        if (target == null) return default;
        var projection = state != null
            ? state.GetFrozenObservationProjection(target)
            : target.ConcealmentState.FrozenObservationProjection;
        if (projection?.TryGetValue(faction, out var frozen) == true)
            return frozen;
        target.ConcealmentState.Observations.TryGetValue(faction, out var memory);
        var unknown = new BattleObservationResult(BattleObservationKind.Unknown, memory?.LastKnownCoord, memory?.LastKnownTu ?? -1);
        if (target.faction_id == faction || (revealDefeated && !target.IsAlive()))
            return new(BattleObservationKind.Visible, target.GetAnchorCoord(), Now(state));
        // Death qualification queries run after HP reaches zero but before
        // concealment cleanup. Preserve those facts instead of revealing a corpse.
        bool invisible = BattleConcealmentRules.IsInvisible(target, includeDefeated: !revealDefeated);
        bool hidden = BattleConcealmentRules.CaptureQualification(target, faction,
            includeDefeated: !revealDefeated).HiddenUndetected;
        // Preserve the existing fully observable board when no concealment is active.
        if (!invisible && !hidden) return new(BattleObservationKind.Visible, target.GetAnchorCoord(), Now(state));
        if (state == null || grid == null) return unknown;
        foreach (var observer in state.EnumerateAliveUnitsReadOnly())
        {
            if (observer.faction_id != faction
                || !HasObservablePath(state, grid, observer, target, targetLineCache)) continue;
            int distance = grid.GetDistanceBetweenUnits(observer, target);
            if (BattleEquipmentSpatialRules.HasTrueSight(observer, Now(state), distance)
                && HasUnobscuredObservationPath(state, grid, observer, target))
                return new(BattleObservationKind.Visible, target.GetAnchorCoord(), Now(state));
            if (invisible && !hidden && CanSeeInvisibleWithObservationSense(state, grid, observer, target))
                return new(BattleObservationKind.Visible, target.GetAnchorCoord(), Now(state));
            if (invisible && (distance <= 1 || (distance <= 6 && memory?.SearchLocatedUntilTu > Now(state))))
                return new(BattleObservationKind.LocatedInvisible, target.GetAnchorCoord(), Now(state));
        }
        return unknown;
    }

    // Personal observation never borrows an ally's senses, search memory or corpse reveal.
    internal static bool CanPersonallyObserve(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target, bool revealDefeated = false)
    {
        if (observer?.IsAlive() != true || target == null
            || !HasObservablePath(state, grid, observer, target)
            || !HasUnobscuredObservationPath(state, grid, observer, target)) return false;
        if (revealDefeated && !target.IsAlive()) return true;
        int distance = grid.GetDistanceBetweenUnits(observer, target);
        if (BattleEquipmentSpatialRules.HasTrueSight(observer, Now(state), distance)) return true;
        if (BattleConcealmentRules.CaptureQualification(target, observer.faction_id,
            includeDefeated: !revealDefeated).HiddenUndetected) return false;
        if (BattleConcealmentRules.IsInvisible(target, includeDefeated: !revealDefeated)
            && !CanSeeInvisibleWithObservationSense(state, grid, observer, target)) return false;
        bool darkvision = observer.HasVisionTag("darkvision") || observer.HasVisionTag("superior_darkvision");
        bool ignoreDarkness = CanIgnoreMagicalDarknessWithObservationSense(state, grid, observer, target);
        foreach (var cell in target.GetOccupiedCoordsTyped())
        {
            if (IsSmokeCellForObserver(state, cell, observer)) continue;
            var light = GetIllumination(state, grid, cell, ignoreDarkness);
            if (light != BattleIlluminationKind.Dark && (light != BattleIlluminationKind.Dim || darkvision)) return true;
        }
        return false;
    }

    internal static bool HasObservablePath(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target)
        => HasObservablePath(state, grid, observer, target, null);

    internal static bool HasObservablePath(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target,
        BattleSkillLineOfSightRules.TargetLineCache targetLineCache)
        => state != null && grid != null && observer != null && target != null
            && (targetLineCache?.HasClearTargetLine(state, grid, observer, target)
                ?? BattleSkillLineOfSightRules.HasClearTargetLine(state, grid, observer, target));

    internal static int Now(BattleState state) => Math.Max(state?.timeline?.current_tu ?? 0, 0);

    internal static bool IsSmokeCell(BattleState state, Vector2I cell)
    {
        if (state == null) return false;
        foreach (var owner in state.EnumerateUnitsReadOnly())
            foreach (var field in owner.ConcealmentState.SmokeFields)
                if (field.ExpiresAtTu > Now(state) && field.Cells.Contains(cell)) return true;
        return false;
    }

    // The field retains its original creator even in detached boards and after equipment transfer.
    // Recognition only removes this field's visual obstruction; concealment/discovery is independent.
    internal static bool IsSmokeCellForObserver(BattleState state, Vector2I cell, BattleUnitState observer)
    {
        if (state == null) return false;
        foreach (var owner in state.EnumerateUnitsReadOnly())
            foreach (var field in owner.ConcealmentState.SmokeFields)
            {
                if (field.ExpiresAtTu <= Now(state) || !field.Cells.Contains(cell)) continue;
                bool recognized = observer != null && field.CreatorUnitId == observer.unit_id
                    && field.SmokeGroupId != "";
                if (recognized)
                {
                    recognized = false;
                    foreach (var source in BattleEquipmentStealthRules.ActiveSources(observer))
                        if (source.Profile.IgnoreOwnSmokeGroupId == field.SmokeGroupId)
                        { recognized = true; break; }
                }
                if (!recognized) return true;
            }
        return false;
    }

    internal static bool IsUnitInSmoke(BattleState state, BattleUnitState unit)
    {
        if (unit == null) return false;
        foreach (var cell in unit.GetOccupiedCoordsTyped()) if (IsSmokeCell(state, cell)) return true;
        return false;
    }

    private static bool HasUnobscuredObservationPath(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target)
    {
        foreach (var ray in BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, observer, target))
        {
            bool smoke = false;
            foreach (var cell in ray.SupercoverCells) if (IsSmokeCellForObserver(state, cell, observer)) { smoke = true; break; }
            if (!smoke) return true;
        }
        return false;
    }

    private static bool HasObservationSense(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target, Func<BattleObservationSenseSource, bool> capability)
    {
        if (state == null || grid == null || observer?.IsAlive() != true || target == null || capability == null)
            return false;
        int distance = grid.GetDistanceBetweenUnits(observer, target);
        foreach (var source in observer.ConcealmentState.ObservationSenses)
            if (source.OwnerUnitId == observer.unit_id && source.ExpiresAtTu > Now(state)
                && source.Radius >= distance && capability(source)
                && HasObservablePath(state, grid, observer, target)
                && HasUnobscuredObservationPath(state, grid, observer, target)) return true;
        return false;
    }

    internal static bool CanSeeInvisibleWithObservationSense(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target) =>
        HasObservationSense(state, grid, observer, target, source => source.SeeInvisible);

    private static bool CanIgnoreMagicalDarknessWithObservationSense(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target) =>
        HasObservationSense(state, grid, observer, target, source => source.IgnoreMagicalDarkness);

    internal static bool HasVisualAttackDisadvantage(BattleState state, BattleGridService grid,
        BattleUnitState attacker, BattleUnitState target)
    {
        if (state == null || grid == null || attacker == null || target == null) return false;
        bool invisible = BattleConcealmentRules.IsInvisible(target);
        if (invisible && CanSeeInvisibleWithObservationSense(state, grid, attacker, target)) invisible = false;
        if (invisible && state != null)
            foreach (var observer in state.EnumerateAliveUnitsReadOnly())
                if (observer.faction_id == attacker.faction_id
                    && BattleEquipmentSpatialRules.HasTrueSight(observer, Now(state), grid.GetDistanceBetweenUnits(observer, target))
                    && HasUnobscuredObservationPath(state, grid, observer, target)) { invisible = false; break; }
        if (invisible) return true;
        foreach (var cell in attacker.GetOccupiedCoordsTyped())
            if (IsSmokeCellForObserver(state, cell, attacker)) return true;
        foreach (var cell in target.GetOccupiedCoordsTyped())
            if (IsSmokeCellForObserver(state, cell, attacker)) return true;
        var rays = BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, attacker, target);
        if (rays.Count == 0) return false;
        // At least one unobscured ray is sufficient; overlapping fields remain one disadvantage.
        foreach (var ray in rays)
        {
            bool obscured = false;
            foreach (var cell in ray.SupercoverCells) if (IsSmokeCellForObserver(state, cell, attacker)) { obscured = true; break; }
            if (!obscured) return false;
        }
        return true;
    }

    internal static bool IsEnvironmentObscuredForObserver(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target)
    {
        foreach (var cell in target.GetOccupiedCoordsTyped())
        {
            if (!IsCellObscuredForObserver(state, grid, observer, target, cell)) return false;
        }
        return true;
    }

    internal static bool IsCellObscuredForObserver(BattleState state, BattleGridService grid,
        BattleUnitState observer, BattleUnitState target, Vector2I cell)
    {
        if (IsSmokeCell(state, cell)) return true;
        bool darkvision = observer?.HasVisionTag("darkvision") == true
            || observer?.HasVisionTag("superior_darkvision") == true;
        bool ignoreMagicalDarkness = CanIgnoreMagicalDarknessWithObservationSense(state, grid, observer, target);
        var light = GetIllumination(state, grid, cell, ignoreMagicalDarkness);
        return light == BattleIlluminationKind.Dark || light == BattleIlluminationKind.Dim && !darkvision;
    }

    internal static BattleIlluminationKind GetIllumination(BattleState state, BattleGridService grid, Vector2I cell) =>
        GetIllumination(state, grid, cell, ignoreMagicalDarkness: false);

    private static BattleIlluminationKind GetIllumination(BattleState state, BattleGridService grid,
        Vector2I cell, bool ignoreMagicalDarkness)
    {
        if (state == null || grid == null || !state.ContainsCell(cell)) return BattleIlluminationKind.Unknown;
        // Suppression is a cell query; the original darkness field remains intact.
        var equipmentLight = BattleEquipmentIlluminationRules.ResolveCell(state, grid, cell);
        if (!ignoreMagicalDarkness && !equipmentLight.SuppressesMagicalDarkness)
            foreach (var owner in state.EnumerateUnitsReadOnly())
                foreach (var field in owner.ConcealmentState.DarknessFields)
                    if (field.ExpiresAtTu > Now(state) && field.Cells.Contains(cell)) return BattleIlluminationKind.Dark;
        if (equipmentLight.IsBright || BattleLocalIlluminationRules.IsCellMoonlit(state, grid, cell)) return BattleIlluminationKind.Bright;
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
        foreach (var observer in state.EnumerateAliveUnitsReadOnly())
            if (observer.faction_id != actor.faction_id && HasObservablePath(state, grid, observer, actor)) return false;
        return true;
    }

    internal static bool CanFactionObserveCell(BattleState state, BattleGridService grid, StringName faction, Vector2I cell)
    {
        if (state == null || !state.ContainsCell(cell)) return false;
        foreach (var observer in state.EnumerateAliveUnitsReadOnly())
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
        bool Clear(Vector2I a, Vector2I b) => state.GetCellView(b).Passable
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
