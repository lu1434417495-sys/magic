using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

internal class BattleGroundRelocationService
{
    private WeakReference<IBattleGroundEffectRuntimePort> _runtimeRef;
    private BattleGroundEffectService _owner;
    private BattleGroundEffectCoordService _coordService;
    internal Action<BattleUnitState, Vector2I, BattleEventBatch> VoluntaryTeleportLanding { get; set; }
    internal Action<BattleSuccessfulTeleportFact, BattleEventBatch> VoluntaryTeleportCompleted { get; set; }

    private IBattleGroundEffectRuntimePort _runtime
    {
        get => ResolveWeakRef(_runtimeRef);
        set => _runtimeRef = value != null ? new WeakReference<IBattleGroundEffectRuntimePort>(value) : null;
    }

    internal void Setup(
        IBattleGroundEffectRuntimePort runtime,
        BattleGroundEffectService owner,
        BattleGroundEffectCoordService coordService
    )
    {
        _runtime = runtime;
        _owner = owner;
        _coordService = coordService;
    }

    internal int ActiveDependencyCount =>
        (_runtime != null ? 1 : 0)
        + (_owner != null ? 1 : 0)
        + (_coordService != null ? 1 : 0);

    internal void DisposeRuntime()
    {
        VoluntaryTeleportLanding = null;
        VoluntaryTeleportCompleted = null;
        _coordService = null;
        _owner = null;
        _runtime = null;
    }

    private static IBattleGroundEffectRuntimePort ResolveWeakRef(WeakReference<IBattleGroundEffectRuntimePort> weakRef)
    {
        if (weakRef == null || !weakRef.TryGetTarget(out IBattleGroundEffectRuntimePort target))
        {
            return null;
        }
        return target;
    }

    private static readonly StringName Empty = "";

    private IBattleGroundEffectRuntimePort Runtime => _runtime;
    private BattleState State => Runtime?.GetBattleState();
    private BattleGridService GridService => Runtime?.GetGridService();
    private BattleLayeredBarrierService LayeredBarrierService => Runtime?.GetLayeredBarrierService();


    internal bool ApplyGroundPrecastSpecialEffects(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        BattleEventBatch batch
    )
    {
        int skillLevel = ResolveSkillLevel(activeUnit, skillDefinition);
        return _get_ground_relocation_effect_definition(
                skillDefinition,
                castVariantDefinition,
                skillLevel
            ) == null
            || ApplyGroundRelocation(
                activeUnit,
                skillDefinition,
                castVariantDefinition,
                targetCoords,
                batch
            );
    }

    private bool ApplyGroundRelocation(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        BattleEventBatch batch
    )
    {
        if (State == null || activeUnit == null || targetCoords == null || targetCoords.Count == 0)
        {
            return false;
        }
        CombatEffectDefinition effectDefinition =
            _get_ground_relocation_effect_definition(
                skillDefinition,
                castVariantDefinition,
                ResolveSkillLevel(activeUnit, skillDefinition)
            );
        return effectDefinition != null
            && ApplyGroundRelocationWithMode(
                activeUnit,
                targetCoords,
                batch,
                effectDefinition.ForcedMoveModeKind,
                effectDefinition
            );
    }

    private bool ApplyGroundRelocationWithMode(
        BattleUnitState active_unit,
        IReadOnlyList<Vector2I> target_coords,
        BattleEventBatch batch,
        BattleForcedMoveMode move_mode,
        CombatEffectDefinition effectDefinition = null
    )
    {
        BattleState state = State;
        BattleGridService gridService = GridService;
        if (
            state == null
            || gridService == null
            || active_unit == null
            || target_coords == null
            || target_coords.Count == 0
        )
        {
            return false;
        }
        Vector2I landingCoord = target_coords[0];
        if (active_unit.GetAnchorCoord() == landingCoord)
        {
            return true;
        }
        Vector2I previousAnchor = active_unit.GetAnchorCoord();
        if (move_mode == BattleForcedMoveMode.Jump && effectDefinition != null
            && !gridService.CanJumpArc(state, active_unit, landingCoord, effectDefinition))
            return false;
        if (move_mode == BattleForcedMoveMode.Blink)
        {
            BattleSuccessfulTeleportFact fact = ExecuteVoluntaryTeleport(state, gridService, active_unit, landingCoord,
                BattleTeleportReason.SelfVoluntary, batch,
                (unit, origin, destination, events) => LayeredBarrierService?.ResolveUnitBoundaryCrossingResult(unit, origin, destination, events).Blocked != true,
                VoluntaryTeleportLanding);
            if (!fact.PositionCommitted) { Runtime.RevealRelocationCollision(active_unit, landingCoord, batch); return false; }
            VoluntaryTeleportCompleted?.Invoke(fact, batch);
            return true;
        }
        using BattleTeleportPresentationCapture teleportPresentation = move_mode == BattleForcedMoveMode.Blink && batch != null
            ? new BattleTeleportPresentationCapture(state, active_unit, batch) : null;
        using BattleJumpPresentationCapture jumpPresentation =
            move_mode == BattleForcedMoveMode.Jump
            && batch != null
            && effectDefinition != null
                ? new BattleJumpPresentationCapture(
                    state,
                    active_unit,
                    batch,
                    gridService.GetJumpArcHeightForTarget(
                        active_unit,
                        landingCoord,
                        effectDefinition
                    )
                )
                : null;
        BattleOccupiedCoordReadView occupiedCoords =
            active_unit.GetOccupiedCoordsReadViewTyped();
        List<Vector2I> previousCoords =
            occupiedCoords.IsPresent
                ? new List<Vector2I>(occupiedCoords)
                : new List<Vector2I>();
        BattleLayeredBarrierService layeredBarrierService = LayeredBarrierService;
        if (layeredBarrierService != null)
        {
            BattleBarrierInteractionResult barrierResult =
                layeredBarrierService.ResolveUnitBoundaryCrossingResult(
                    active_unit,
                    previousAnchor,
                    landingCoord,
                    batch
                );
            if (
                barrierResult.Blocked
                || !active_unit.IsAlive()
                || active_unit.GetAnchorCoord() != previousAnchor
            )
            {
                return false;
            }
        }
        teleportPresentation?.CaptureBoundary();
        jumpPresentation?.CaptureBoundary();
        if (move_mode == BattleForcedMoveMode.Jump && effectDefinition != null
            && !gridService.CanJumpArc(state, active_unit, landingCoord, effectDefinition))
            return false;
        if (!gridService.MoveUnitForce(state, active_unit, landingCoord))
        {
            Runtime.RevealRelocationCollision(active_unit, landingCoord, batch);
            return false;
        }
        _owner.AppendChangedCoords(batch, previousCoords);
        _owner._append_changed_unit_coords(batch, active_unit);
        _owner._append_changed_unit_id(batch, active_unit.unit_id);
        teleportPresentation?.CaptureLanding();
        jumpPresentation?.CaptureLanding();
        string moveLabel = move_mode switch
        {
            BattleForcedMoveMode.Blink => "闪现至",
            BattleForcedMoveMode.GrappleAscent => "攀登至",
            _ => "跳至",
        };
        BattleGroundEffectService.AppendLog(
            batch,
            $"{BattleGroundEffectService.DisplayName(active_unit)} 从 ({previousAnchor.X}, {previousAnchor.Y}) {moveLabel} ({landingCoord.X}, {landingCoord.Y})。"
        );
        return true;
    }

    internal static BattleSuccessfulTeleportFact ExecuteVoluntaryTeleport(BattleState state, BattleGridService grid,
        BattleUnitState unit, Vector2I landing, BattleTeleportReason reason, BattleEventBatch batch,
        Func<BattleUnitState, Vector2I, Vector2I, BattleEventBatch, bool> resolveBoundary,
        Action<BattleUnitState, Vector2I, BattleEventBatch> resolveLanding, Action onPositionCommitted = null)
    {
        if (unit == null || state == null || grid == null) return default;
        Vector2I origin = unit.GetAnchorCoord();
        long id = ++unit.EquipmentSpatialState.NextDisplacementId;
        BattleSuccessfulTeleportFact Result(bool committed) => new(id, unit.unit_id, reason, origin, landing,
            unit.GetAnchorCoord(), committed, unit.IsAlive(), unit.IsAlive());
        if (origin == landing || !BattleEquipmentSpatialRules.AllowsTeleport(unit, reason)
            || BattleTemporalStatusService.HasTimeStasis(unit)) return Result(false);
        using BattleTeleportPresentationCapture presentation = batch != null ? new(state, unit, batch) : null;
        if (resolveBoundary?.Invoke(unit, origin, landing, batch) == false || !unit.IsAlive() || unit.GetAnchorCoord() != origin)
            return Result(false);
        presentation?.CaptureBoundary();
        if (!grid.PlaceUnit(state, unit, landing, true, notifyPosition: false)) return Result(false);
        onPositionCommitted?.Invoke();
        grid.NotifyUnitPositionCommitted(state, unit);
        presentation?.CaptureLanding();
        batch?.AddChangedUnitId(unit.unit_id);
        foreach (var coord in grid.GetUnitTargetCoords(unit, origin)) batch?.AddChangedCoord(coord);
        foreach (var coord in unit.GetOccupiedCoordsTyped()) batch?.AddChangedCoord(coord);
        resolveLanding?.Invoke(unit, origin, batch);
        BattleGroundEffectService.AppendLog(batch, $"{BattleGroundEffectService.DisplayName(unit)} 从 ({origin.X}, {origin.Y}) 闪现至 ({landing.X}, {landing.Y})。");
        return Result(true);
    }

    internal bool ApplyGroundJumpRelocation(
        BattleUnitState active_unit,
        IReadOnlyList<Vector2I> target_coords,
        BattleEventBatch batch
    )
    {
        return ApplyGroundRelocationWithMode(
            active_unit,
            target_coords,
            batch,
            BattleForcedMoveMode.Jump
        );
    }

    internal CombatEffectDefinition _get_ground_relocation_effect_definition(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        int skillLevel = -1
    )
    {
        if (castVariantDefinition != null)
        {
            foreach (
                CombatEffectDefinition effectDefinition in castVariantDefinition.EffectDefinitions
                    ?? Array.Empty<CombatEffectDefinition>()
            )
            {
                if (
                    _is_ground_relocation_effect(effectDefinition)
                    && (skillLevel < 0 || effectDefinition.IsUnlockedAtSkillLevel(skillLevel))
                )
                {
                    return effectDefinition;
                }
            }
        }
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile != null)
        {
            foreach (
                CombatEffectDefinition effectDefinition in combatProfile.EffectDefinitions
                    ?? Array.Empty<CombatEffectDefinition>()
            )
            {
                if (
                    _is_ground_relocation_effect(effectDefinition)
                    && (skillLevel < 0 || effectDefinition.IsUnlockedAtSkillLevel(skillLevel))
                )
                {
                    return effectDefinition;
                }
            }
        }
        return null;
    }

    internal bool _is_ground_relocation_effect(CombatEffectDefinition effectDefinition)
    {
        return effectDefinition != null
            && effectDefinition.EffectKind == BattleEffectKind.ForcedMove
            && _is_ground_relocation_mode(effectDefinition.ForcedMoveModeKind);
    }

    internal bool _is_ground_relocation_mode(BattleForcedMoveMode mode)
    {
        return mode is BattleForcedMoveMode.Jump
            or BattleForcedMoveMode.Blink
            or BattleForcedMoveMode.GrappleAscent;
    }

    internal bool _can_use_ground_relocation(
        BattleUnitState active_unit,
        Vector2I landing_coord,
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition == null || GridService == null)
        {
            return false;
        }
        BattleForcedMoveMode mode = effectDefinition.ForcedMoveModeKind;
        if (mode == BattleForcedMoveMode.Jump)
        {
            return GridService.CanJumpArc(
                State,
                active_unit,
                landing_coord,
                effectDefinition
            );
        }
        if (mode == BattleForcedMoveMode.Blink)
        {
            return GridService.CanBlinkToCoord(
                State,
                active_unit,
                landing_coord,
                effectDefinition
            );
        }
        if (mode == BattleForcedMoveMode.GrappleAscent)
        {
            return GridService.CanGrappleAscent(
                State,
                active_unit,
                landing_coord,
                effectDefinition
            );
        }
        return false;
    }

    internal bool _can_use_ground_relocation(
        BattleUnitReadView active_unit,
        Vector2I landing_coord,
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition == null || GridService == null)
        {
            return false;
        }
        BattleForcedMoveMode mode = effectDefinition.ForcedMoveModeKind;
        if (mode == BattleForcedMoveMode.Jump)
        {
            return GridService.CanJumpArc(
                State,
                active_unit,
                landing_coord,
                effectDefinition
            );
        }
        if (mode == BattleForcedMoveMode.Blink)
        {
            return GridService.CanBlinkToCoord(
                State,
                active_unit,
                landing_coord,
                effectDefinition
            );
        }
        if (mode == BattleForcedMoveMode.GrappleAscent)
        {
            return GridService.CanGrappleAscent(
                State,
                active_unit,
                landing_coord,
                effectDefinition
            );
        }
        return false;
    }

    internal int ResolveSkillLevel(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    )
    {
        if (activeUnit == null || skillDefinition == null)
        {
            return 0;
        }
        int runtimeLevel = Runtime?.GetUnitSkillLevel(
            activeUnit,
            skillDefinition.SkillId
        ) ?? 0;
        return runtimeLevel > 0
            ? runtimeLevel
            : Math.Max(activeUnit.GetKnownSkillLevelTyped(skillDefinition.SkillId), 1);
    }

    internal int ResolveSkillLevel(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition
    )
    {
        if (!activeUnit.IsValid || skillDefinition == null)
        {
            return 0;
        }
        BattleUnitState mutableUnit = State?.GetUnit(activeUnit.UnitId);
        return mutableUnit != null
            ? ResolveSkillLevel(mutableUnit, skillDefinition)
            : 1;
    }

    internal static BattleForcedMoveContext BuildGroundForcedMoveContext(
        BattleUnitState sourceUnit,
        IReadOnlyList<Vector2I> targetCoords
    )
    {
        if (sourceUnit == null || targetCoords == null || targetCoords.Count == 0)
        {
            return BattleForcedMoveContext.Empty;
        }
        return BattleForcedMoveContext.FromDirection(
            targetCoords[0] - sourceUnit.GetAnchorCoord()
        );
    }

    internal Vector2I _normalize_axis_direction(Vector2I direction)
    {
        if (direction == Vector2I.Zero)
        {
            return Vector2I.Zero;
        }
        int absX = Math.Abs(direction.X);
        int absY = Math.Abs(direction.Y);
        if (absX >= absY && absX > 0)
        {
            return new Vector2I(direction.X > 0 ? 1 : -1, 0);
        }
        if (absY > 0)
        {
            return new Vector2I(0, direction.Y > 0 ? 1 : -1);
        }
        return Vector2I.Zero;
    }

    internal static IReadOnlyList<CombatEffectDefinition> CollectWindPushEffectDefinitions(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        var windPushEffects = new List<CombatEffectDefinition>();
        var seen = new HashSet<int>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition == null
                || effectDefinition.EffectKind != BattleEffectKind.ForcedMove
                || effectDefinition.ForcedMoveModeKind != BattleForcedMoveMode.WindPush
            )
            {
                continue;
            }
            int instanceId = RuntimeHelpers.GetHashCode(effectDefinition);
            if (seen.Add(instanceId))
            {
                windPushEffects.Add(effectDefinition);
            }
        }
        return windPushEffects;
    }

    internal int _dot_coord(Vector2I coord, Vector2I direction) =>
        coord.X * direction.X + coord.Y * direction.Y;

    internal int _perpendicular_coord(Vector2I coord, Vector2I direction) =>
        direction.X != 0 ? coord.Y : coord.X;

    private List<BattleUnitState> SortWindPushUnitsFarToNear(
        IReadOnlyList<BattleUnitState> units,
        Vector2I direction
    )
    {
        var sorted = new List<BattleUnitState>();
        foreach (BattleUnitState unitState in units ?? Array.Empty<BattleUnitState>())
        {
            if (unitState != null && unitState.IsAlive())
            {
                sorted.Add(unitState);
            }
        }
        sorted.Sort(
            (left, right) =>
            {
                int leftProjection = _dot_coord(
                    left.GetAnchorCoord(),
                    direction
                );
                int rightProjection = _dot_coord(
                    right.GetAnchorCoord(),
                    direction
                );
                if (leftProjection != rightProjection)
                {
                    return rightProjection.CompareTo(leftProjection);
                }
                int leftSide = _perpendicular_coord(
                    left.GetAnchorCoord(),
                    direction
                );
                int rightSide = _perpendicular_coord(
                    right.GetAnchorCoord(),
                    direction
                );
                if (leftSide != rightSide)
                {
                    return leftSide.CompareTo(rightSide);
                }
                return string.Compare(
                    left.unit_id.ToString(),
                    right.unit_id.ToString(),
                    StringComparison.Ordinal
                );
            }
        );
        return sorted;
    }

    internal static void AppendAffectedUnitId(
        HashSet<StringName> affectedUnitIds,
        BattleUnitState unitState
    )
    {
        if (unitState != null)
        {
            affectedUnitIds?.Add(unitState.unit_id);
        }
    }

    private List<BattleUnitState> CollectWindPushTargetUnits(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        CombatEffectDefinition effectDefinition,
        IReadOnlyList<Vector2I> effectCoords
    )
    {
        var units = new List<BattleUnitState>();
        if (effectDefinition == null)
        {
            return units;
        }
        StringName targetFilter = _owner.ResolveEffectTargetFilter(skillDefinition, effectDefinition);
        foreach (BattleUnitState targetUnit in _coordService.CollectUnitsInCoords(effectCoords))
        {
            if (targetUnit == null || !targetUnit.IsAlive())
            {
                continue;
            }
            if (!_owner._is_unit_valid_for_effect(sourceUnit, targetUnit, targetFilter))
            {
                continue;
            }
            units.Add(targetUnit);
        }
        return units;
    }

    internal BattleGroundWindPushResult _apply_ground_wind_push_effects_result(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> windPushEffects,
        IReadOnlyList<Vector2I> effectCoords,
        IReadOnlyList<Vector2I> targetCoords,
        BattleEventBatch batch,
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>>
            effectTargetPlan = null
    )
    {
        bool applied = false;
        if (sourceUnit == null || windPushEffects == null || windPushEffects.Count == 0)
        {
            return new BattleGroundWindPushResult(false, System.Array.Empty<StringName>());
        }
        BattleForcedMoveContext forcedMoveContext = BuildGroundForcedMoveContext(
            sourceUnit,
            targetCoords
        );
        Vector2I direction = forcedMoveContext.Direction;
        if (direction == Vector2I.Zero)
        {
            return new BattleGroundWindPushResult(false, System.Array.Empty<StringName>());
        }
        var affectedUnitIds = new HashSet<StringName>();
        foreach (CombatEffectDefinition effectDefinition in windPushEffects)
        {
            if (effectDefinition == null)
            {
                continue;
            }
            List<BattleUnitState> targetUnits =
                effectTargetPlan != null
                && effectTargetPlan.TryGetValue(
                    effectDefinition,
                    out IReadOnlyList<BattleUnitState> plannedTargets
                )
                    ? new List<BattleUnitState>(plannedTargets)
                    : CollectWindPushTargetUnits(
                        sourceUnit,
                        skillDefinition,
                        effectDefinition,
                        effectCoords
                    );
            if (targetUnits.Count == 0)
            {
                continue;
            }
            List<BattleUnitState> orderedUnits = SortWindPushUnitsFarToNear(
                targetUnits,
                direction
            );
            foreach (BattleUnitState targetUnit in orderedUnits)
            {
                if (targetUnit == null || !targetUnit.IsAlive())
                {
                    continue;
                }
                int movedSteps = Runtime?.ApplyForcedMoveEffect(
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    batch,
                    BattleForcedMoveContext.FromDirection(direction),
                    BattleSaveContext.ForSkill(skillDefinition?.SkillId ?? Empty)
                ) ?? 0;
                if (movedSteps <= 0)
                {
                    continue;
                }
                applied = true;
                AppendAffectedUnitId(affectedUnitIds, targetUnit);
            }
        }
        BattleSkillMasteryService masteryService = Runtime?.GetSkillMasteryService();
        if (masteryService != null && skillDefinition != null)
        {
            foreach (StringName targetUnitId in affectedUnitIds)
            {
                if (
                    State?.TryGetUnitTyped(targetUnitId, out BattleUnitState targetUnit) == true
                    && targetUnit != null
                )
                {
                    masteryService.RecordTargetResult(
                        sourceUnit,
                        targetUnit,
                        skillDefinition,
                        BattleDamageResolver.BuildEmptyResolutionResult(skillDefinition.SkillId),
                        windPushEffects,
                        additionalEffectApplied: true
                    );
                }
            }
        }
        return new BattleGroundWindPushResult(applied, BattleGroundEffectService.KeysStringNameList(affectedUnitIds));
    }
}
