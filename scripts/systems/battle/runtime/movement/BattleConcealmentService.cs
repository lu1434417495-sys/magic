using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleHideResult(bool Attempted, int Total, int UndetectedFactions);
internal readonly record struct BattleSearchResult(bool Executed, int Total, int LocatedCount);

/// <summary>Mutations occur only on committed actions/events. Queries never roll or update observations.</summary>
internal sealed class BattleConcealmentService
{
    private readonly BattleState _state;
    private readonly BattleGridService _grid;
    private readonly Func<int> _rollD20;
    private readonly Func<BattleUnitState, AbilityCheckKind, int> _checkBonus;
    private readonly Action<BattleUnitState> _changed;
    private readonly BattleSkillLineOfSightRules.TargetLineCache _targetLineCache = new();
    private ulong _observationWriteVersion;

    // One synchronous position commit, spanning its position hook and timed hooks.
    internal sealed class PositionObservationRefresh
    {
        private readonly record struct UnitFacts(
            BattleUnitState Unit, BattleConcealmentState Concealment, StringName Faction,
            Vector2I Anchor, bool Alive, int OccupiedCoords, int MovementTags, int CreatureTags
        );

        private BattleConcealmentService _owner;
        private int _tu;
        private long _terrainRevision;
        private long _occupancyRevision;
        private Vector2I _mapSize;
        private ulong _observationVersion;
        private List<UnitFacts> _units;
        private List<Vector2I> _coords;
        private List<StringName> _tags;

        internal void Capture(BattleConcealmentService owner)
        {
            _owner = null;
            BattleState state = owner._state;
            if (state.IsDetachedPreview) return;

            _units = new List<UnitFacts>(state.UnitIndex.Count);
            _coords = new List<Vector2I>(state.UnitIndex.Count);
            _tags = new List<StringName>(state.UnitIndex.Count);
            foreach (BattleUnitState unit in state.Units())
            {
                if (!HasPlainObservation(unit.ConcealmentState)) return;
                var coords = unit.GetOccupiedCoordsReadViewTyped();
                var movementTags = unit.GetMovementTagsReadViewTyped().Tags;
                var creatureTags = unit.GetCreatureTypeTagsReadViewTyped().Tags;
                _units.Add(CaptureUnit(unit, coords.Count, movementTags.Count, creatureTags.Count));
                foreach (Vector2I coord in coords) _coords.Add(coord);
                foreach (StringName tag in movementTags) _tags.Add(tag);
                foreach (StringName tag in creatureTags) _tags.Add(tag);
            }

            _owner = owner;
            _tu = owner.Now;
            _terrainRevision = state.TerrainTopologyRevision;
            _occupancyRevision = state.OccupancyRevision;
            _mapSize = state.map_size;
            _observationVersion = owner._observationWriteVersion;
        }

        internal bool Matches(BattleConcealmentService owner)
        {
            BattleState state = owner._state;
            if (!ReferenceEquals(_owner, owner)
                || _tu != owner.Now
                || _terrainRevision != state.TerrainTopologyRevision
                || _occupancyRevision != state.OccupancyRevision
                || _mapSize != state.map_size
                || _observationVersion != owner._observationWriteVersion)
                return false;

            int unitIndex = 0;
            int coordIndex = 0;
            int tagIndex = 0;
            foreach (BattleUnitState unit in state.Units())
            {
                var coords = unit.GetOccupiedCoordsReadViewTyped();
                var movementTags = unit.GetMovementTagsReadViewTyped().Tags;
                var creatureTags = unit.GetCreatureTypeTagsReadViewTyped().Tags;
                if (unitIndex == _units.Count || !HasPlainObservation(unit.ConcealmentState)
                    || _units[unitIndex++] != CaptureUnit(unit, coords.Count, movementTags.Count, creatureTags.Count))
                    return false;
                foreach (Vector2I coord in coords)
                    if (_coords[coordIndex++] != coord) return false;
                foreach (StringName tag in movementTags)
                    if (_tags[tagIndex++] != tag) return false;
                foreach (StringName tag in creatureTags)
                    if (_tags[tagIndex++] != tag) return false;
            }
            return unitIndex == _units.Count;
        }

        // Without concealed or frozen targets, faction resolution is visible.
        // Last-known writes then depend on the same sight geometry and unit facts.
        private static bool HasPlainObservation(BattleConcealmentState state) =>
            state.Hidden == null && state.Invisible == null && state.FrozenObservationProjection == null;

        private static UnitFacts CaptureUnit(BattleUnitState unit, int coords, int movementTags, int creatureTags) =>
            new(unit, unit.ConcealmentState, unit.faction_id, unit.GetAnchorCoord(),
                unit.IsAlive(), coords, movementTags, creatureTags);
    }

    internal BattleConcealmentService(BattleState state, BattleGridService grid, Func<int> rollD20,
        Func<BattleUnitState, AbilityCheckKind, int> checkBonus = null, Action<BattleUnitState> changed = null)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _grid = grid ?? throw new ArgumentNullException(nameof(grid));
        _rollD20 = rollD20 ?? throw new ArgumentNullException(nameof(rollD20));
        _checkBonus = checkBonus;
        _changed = changed;
    }

    private int Now => BattleObservationRules.Now(_state);
    private int Bonus(BattleUnitState unit, AbilityCheckKind kind) => _checkBonus?.Invoke(unit, kind) ?? 0;
    private static int Attribute(BattleUnitState unit, string id) => unit.attribute_snapshot?.GetValue(id) ?? 0;
    private int Roll() => Math.Clamp(_rollD20(), 1, 20);
    private static BattleConcealmentSource Source(string key, int now, int duration, int radius = 0, int power = 0)
    {
        if (string.IsNullOrWhiteSpace(key) || duration <= 0 || radius < 0)
            throw new ArgumentException("Concealment requires a source key, positive duration and nonnegative radius.");
        return new() { SourceKey = key, ExpiresAtTu = checked(now + duration), Radius = radius, Power = power };
    }

    internal bool CanHide(BattleUnitState actor) => actor?.IsAlive() == true
        && actor.ConcealmentState.HideAttemptActionSerial != actor.ConcealmentState.AcceptedActionSerial
        && BattleObservationRules.HasEnvironmentalConcealment(_state, _grid, actor);

    // The canonical skill/command owner commits AP before calling; failed rolls consume the attempt.
    internal BattleHideResult TryHide(BattleUnitState actor, string sourceKey, int durationTu = 120)
    {
        if (!CanHide(actor)) return default;
        RefreshObservations();
        var source = Source(sourceKey, Now, durationTu);
        var concealment = actor.ConcealmentState;
        concealment.CurrentTu = Now;
        concealment.HideAttemptActionSerial = concealment.AcceptedActionSerial;
        concealment.HideTotal = Roll() + Attribute(actor, "agility_modifier") + Bonus(actor, AbilityCheckKind.Stealth);
        concealment.Hidden = source;
        foreach (var observation in concealment.Observations.Values) observation.DiscoveredHidden = false;
        RefreshObservations();
        var factions = new HashSet<StringName>();
        foreach (var observer in _state.AliveUnits())
            if (observer.faction_id != actor.faction_id
                && !concealment.ForFaction(observer.faction_id).DiscoveredHidden) factions.Add(observer.faction_id);
        _changed?.Invoke(actor);
        return new(true, concealment.HideTotal, factions.Count);
    }

    internal BattleHideResult TrySmokeHide(BattleUnitState actor, string sourceKey, int radius,
        int smokeDurationTu, int hideDurationTu, StringName smokeGroupId = default,
        StringName smokeSubgroupId = default)
    {
        if (actor?.IsAlive() != true
            || actor.ConcealmentState.HideAttemptActionSerial == actor.ConcealmentState.AcceptedActionSerial
            || _state.GetCell(actor.GetAnchorCoord())?.passable != true) return default;
        if (PlaceSmoke(actor, sourceKey, actor.GetAnchorCoord(), radius, smokeDurationTu,
            smokeGroupId, smokeSubgroupId).Count == 0) return default;
        return TryHide(actor, sourceKey, hideDurationTu);
    }

    internal void GrantInvisibility(BattleUnitState actor, string sourceKey, int durationTu = 60,
        int? stealthModifier = null)
    {
        if (actor?.IsAlive() != true) return;
        RefreshObservations();
        var source = Source(sourceKey, Now, durationTu);
        var concealment = actor.ConcealmentState;
        concealment.CurrentTu = Now;
        concealment.Invisible = source;
        concealment.InvisibleSearchDc = 10 + Math.Max(Attribute(actor, "agility_modifier"), 0)
            + (stealthModifier ?? Bonus(actor, AbilityCheckKind.Stealth));
        // Deliberately retain search expiry, discoveries and last-known positions.
        RefreshObservations();
        _changed?.Invoke(actor);
    }

    internal void GrantSoundSuppression(BattleUnitState actor, string sourceKey, int durationTu,
        int radius, bool untilNextAcceptedActionEnd = false)
    {
        if (actor?.IsAlive() != true) return;
        if (string.IsNullOrWhiteSpace(sourceKey) || radius < 0 || durationTu < 0)
            throw new ArgumentException("Sound suppression requires a source key and nonnegative duration/radius.");
        var source = untilNextAcceptedActionEnd
            ? new BattleConcealmentSource { SourceKey = sourceKey, Radius = radius, UntilNextAcceptedActionEnd = true }
            : Source(sourceKey, Now, durationTu, radius);
        source.EndAfterActionSerial = actor.ConcealmentState.AcceptedActionSerial + 1;
        actor.ConcealmentState.SoundSuppressions.RemoveAll(x => x.SourceKey == sourceKey);
        actor.ConcealmentState.SoundSuppressions.Add(source);
        _changed?.Invoke(actor);
    }

    internal void GrantPerceptionObscurity(BattleUnitState actor, string sourceKey, int durationTu, int radius, int penalty)
    {
        if (actor?.IsAlive() != true) return;
        if (penalty < 0) throw new ArgumentOutOfRangeException(nameof(penalty));
        var source = Source(sourceKey, Now, durationTu, radius, penalty);
        actor.ConcealmentState.PerceptionObscurities.RemoveAll(x => x.SourceKey == sourceKey);
        actor.ConcealmentState.PerceptionObscurities.Add(source);
        _changed?.Invoke(actor);
    }

    internal bool GrantObservationSense(BattleUnitState owner, string sourceKey, int expiresAtTu,
        int radius, bool seeInvisible, bool ignoreMagicalDarkness)
    {
        if (owner?.IsAlive() != true) return false;
        if (string.IsNullOrWhiteSpace(sourceKey) || owner.unit_id == "" || expiresAtTu <= Now
            || radius < 0 || (!seeInvisible && !ignoreMagicalDarkness))
            throw new ArgumentException("Observation sense requires a source key, living owner, future expiry, nonnegative radius and at least one capability.");
        var source = new BattleObservationSenseSource(sourceKey, owner.unit_id, expiresAtTu, radius,
            seeInvisible, ignoreMagicalDarkness);
        owner.ConcealmentState.ObservationSenses.RemoveAll(value => value.SourceKey == sourceKey);
        owner.ConcealmentState.ObservationSenses.Add(source);
        RefreshObservations();
        _changed?.Invoke(owner);
        return true;
    }

    internal bool RemoveObservationSense(BattleUnitState owner, string sourceKey)
    {
        if (owner == null || string.IsNullOrWhiteSpace(sourceKey)) return false;
        bool removed = owner.ConcealmentState.ObservationSenses.RemoveAll(value => value.SourceKey == sourceKey) > 0;
        if (!removed) return false;
        RefreshObservations();
        _changed?.Invoke(owner);
        return true;
    }

    internal IReadOnlyList<Vector2I> PlaceSmoke(BattleUnitState actor, string sourceKey,
        Vector2I center, int radius = 3, int durationTu = 60,
        StringName smokeGroupId = default, StringName smokeSubgroupId = default,
        bool replaceSameSubgroup = false)
    {
        if (replaceSameSubgroup && (smokeGroupId == "" || smokeSubgroupId == ""))
            throw new ArgumentException("Smoke subgroup replacement requires explicit group and subgroup identifiers.");
        var source = Source(sourceKey, Now, durationTu, radius);
        if (actor?.IsAlive() != true || _state.GetCell(center)?.passable != true) return Array.Empty<Vector2I>();
        var field = new BattleConcealmentField
        {
            SourceKey = sourceKey, ExpiresAtTu = source.ExpiresAtTu,
            CreatorUnitId = actor.unit_id, SmokeGroupId = smokeGroupId,
            SmokeSubgroupId = smokeSubgroupId,
        };
        foreach (var cell in _state.Cells())
            if (BattleGridDistanceService.GetDistance(center, cell.coord) <= radius
                && BattleObservationRules.HasClearCellPath(_state, _grid, center, cell.coord, blockBarriers: true)) field.Cells.Add(cell.coord);
        if (field.Cells.Count == 0) return Array.Empty<Vector2I>();
        if (replaceSameSubgroup)
            foreach (var owner in _state.Units())
                if (owner.ConcealmentState.SmokeFields.RemoveAll(old => old.CreatorUnitId == actor.unit_id
                    && old.SmokeGroupId == smokeGroupId && old.SmokeSubgroupId == smokeSubgroupId) > 0)
                    _changed?.Invoke(owner);
        actor.ConcealmentState.SmokeFields.Add(field);
        RefreshObservations();
        _changed?.Invoke(actor);
        return field.Cells.AsReadOnly();
    }

    internal BattleSearchResult Search(BattleUnitState observer, bool consumeAp = true)
    {
        if (observer?.IsAlive() != true || (consumeAp && observer.GetCurrentAp() < 1)) return default;
        if (consumeAp) observer.SetCurrentAp(observer.GetCurrentAp() - 1);
        int total = Roll() + Attribute(observer, "perception_modifier") + Bonus(observer, AbilityCheckKind.Perception);
        int located = 0;
        foreach (var target in _state.AliveUnits())
        {
            if (target.faction_id == observer.faction_id || _grid.GetDistanceBetweenUnits(observer, target) > 6
                || !BattleObservationRules.HasObservablePath(_state, _grid, observer, target)) continue;
            bool invisible = BattleConcealmentRules.IsInvisible(target);
            bool hidden = BattleConcealmentRules.IsHidden(target);
            if (!invisible && !hidden) continue;
            var concealment = target.ConcealmentState;
            int targetedBonus = BattleStealthBenefitPreviewRules.CheckBonus(_state, _grid, observer, AbilityCheckKind.Perception, target)
                - BattleStealthBenefitPreviewRules.CheckBonus(_state, _grid, observer, AbilityCheckKind.Perception);
            int adjustedTotal = total + targetedBonus - PerceptionPenalty(observer, target);
            bool found = false;
            var observation = concealment.ForFaction(observer.faction_id);
            if (invisible && adjustedTotal >= concealment.InvisibleSearchDc)
            {
                observation.SearchLocatedUntilTu = checked(Now + 60);
                found = true;
            }
            if (hidden && adjustedTotal >= concealment.HideTotal)
            {
                observation.DiscoveredHidden = true;
                found = true;
            }
            if (!found) continue;
            Remember(observation, target.GetAnchorCoord());
            located++;
            _changed?.Invoke(target);
        }
        _changed?.Invoke(observer);
        return new(true, total, located);
    }

    internal void OnAcceptedActionStart(BattleUnitState actor)
    {
        if (actor == null) return;
        actor.ConcealmentState.AcceptedActionSerial++;
    }

    internal void OnAcceptedActionEnd(BattleUnitState actor)
    {
        if (actor == null) return;
        if (actor.ConcealmentState.SoundSuppressions.RemoveAll(x => x.UntilNextAcceptedActionEnd
            && actor.ConcealmentState.AcceptedActionSerial >= x.EndAfterActionSerial) > 0) _changed?.Invoke(actor);
    }

    internal void OnHpDamage(BattleUnitState actor, int hpLoss)
    {
        if (hpLoss <= 0 || actor == null) return;
        Reveal(actor);
    }

    internal void Reveal(BattleUnitState actor)
    {
        BattleConcealmentRules.Reveal(actor);
        RefreshObservations();
        if (actor != null) _changed?.Invoke(actor);
    }

    internal bool DispelInvisibility(BattleUnitState actor)
    {
        if (!BattleConcealmentRules.IsInvisible(actor)) return false;
        actor.ConcealmentState.Invisible = null;
        RefreshObservations();
        _changed?.Invoke(actor);
        return true;
    }

    internal void RemoveSource(BattleUnitState actor, string sourceKey)
    {
        if (actor == null) return;
        var c = actor.ConcealmentState;
        if (c.Hidden?.SourceKey == sourceKey) c.Hidden = null;
        if (c.Invisible?.SourceKey == sourceKey) c.Invisible = null;
        c.SoundSuppressions.RemoveAll(x => x.SourceKey == sourceKey);
        c.PerceptionObscurities.RemoveAll(x => x.SourceKey == sourceKey);
        c.ObservationSenses.RemoveAll(x => x.SourceKey == sourceKey);
        // Thrown fields have their own absolute lifetime and survive equipment/source removal.
        c.DarknessFields.RemoveAll(x => x.SourceKey == sourceKey);
        RefreshObservations();
        _changed?.Invoke(actor);
    }

    internal void OnDeath(BattleUnitState actor)
    {
        if (actor == null) return;
        BattleConcealmentRules.Reveal(actor);
        actor.ConcealmentState.SoundSuppressions.Clear();
        actor.ConcealmentState.PerceptionObscurities.Clear();
        actor.ConcealmentState.ObservationSenses.Clear();
        // Already placed smoke remains on the board after the thrower's death.
        actor.ConcealmentState.DarknessFields.Clear();
        RefreshObservations();
        _changed?.Invoke(actor);
    }

    internal void OnPositionChanged(BattleUnitState actor, bool ordinaryFootstep = true,
        PositionObservationRefresh positionRefresh = null)
    {
        if (ordinaryFootstep) EmitSound(actor, BattleSoundKind.Footstep);
        RefreshObservations();
        positionRefresh?.Capture(this);
    }

    internal void OnCollision(BattleUnitState observer, BattleUnitState blocker)
    {
        if (observer == null || blocker == null) return;
        _observationWriteVersion++;
        var memory = blocker.ConcealmentState.ForFaction(observer.faction_id);
        memory.DiscoveredHidden = true;
        if (BattleConcealmentRules.IsInvisible(blocker)) memory.SearchLocatedUntilTu = checked(Now + 60);
        Remember(memory, blocker.GetAnchorCoord());
        _changed?.Invoke(blocker);
    }

    internal void AdvanceTime(PositionObservationRefresh positionRefresh = null)
    {
        bool expired = false;
        foreach (var actor in _state.Units())
        {
            var c = actor.ConcealmentState;
            c.CurrentTu = Now;
            bool changed = false;
            if (c.Hidden?.ExpiresAtTu <= Now) { c.Hidden = null; changed = true; }
            if (c.Invisible?.ExpiresAtTu <= Now) { c.Invisible = null; changed = true; }
            changed |= c.SoundSuppressions.RemoveAll(x => !x.UntilNextAcceptedActionEnd && x.ExpiresAtTu <= Now) > 0;
            changed |= c.PerceptionObscurities.RemoveAll(x => x.ExpiresAtTu <= Now) > 0;
            changed |= c.ObservationSenses.RemoveAll(x => x.ExpiresAtTu <= Now) > 0;
            changed |= c.SmokeFields.RemoveAll(x => x.ExpiresAtTu <= Now) > 0;
            changed |= c.DarknessFields.RemoveAll(x => x.ExpiresAtTu <= Now) > 0;
            if (changed)
            {
                expired = true;
                _changed?.Invoke(actor);
            }
        }
        if (expired || positionRefresh?.Matches(this) != true) RefreshObservations();
    }

    internal void EmitSound(BattleUnitState actor, BattleSoundKind kind)
    {
        if (actor == null || (kind != BattleSoundKind.ExplicitLoud && IsSoundSuppressed(actor))) return;
        _observationWriteVersion++;
        int radius = kind == BattleSoundKind.Footstep ? 2 : 6;
        foreach (var observer in _state.AliveUnits())
            if (observer.faction_id != actor.faction_id && _grid.GetDistanceBetweenUnits(observer, actor) <= radius
                && BattleObservationRules.HasSoundPropagationPath(_state, _grid, actor, observer))
                Remember(actor.ConcealmentState.ForFaction(observer.faction_id), actor.GetAnchorCoord());
    }

    private bool IsSoundSuppressed(BattleUnitState actor)
    {
        foreach (var owner in _state.AliveUnits())
            foreach (var source in owner.ConcealmentState.SoundSuppressions)
                if ((source.UntilNextAcceptedActionEnd || source.ExpiresAtTu > Now)
                    && (owner == actor || (source.Radius > 0 && _grid.GetDistanceBetweenUnits(owner, actor) <= source.Radius))) return true;
        return false;
    }

    private int PerceptionPenalty(BattleUnitState observer, BattleUnitState target)
        => BattleStealthBenefitPreviewRules.PerceptionPenalty(_state, _grid, observer, target);

    internal void RefreshObservations()
    {
        _observationWriteVersion++;
        foreach (var target in _state.Units())
        {
            target.ConcealmentState.CurrentTu = Now;
            bool hidden = BattleConcealmentRules.IsHidden(target);
            foreach (var observer in _state.AliveUnits())
            {
                if (observer.faction_id == target.faction_id) continue;
                bool path = BattleObservationRules.HasObservablePath(
                    _state,
                    _grid,
                    observer,
                    target,
                    _targetLineCache
                );
                var memory = target.ConcealmentState.ForFaction(observer.faction_id);
                if (hidden && !memory.DiscoveredHidden
                    && BattleStealthBenefitPreviewRules.DetectsHidden(_state, _grid, observer, target,
                        target.ConcealmentState.HideTotal, Bonus(observer, AbilityCheckKind.Perception)
                            + BattleStealthBenefitPreviewRules.CheckBonus(_state, _grid, observer, AbilityCheckKind.Perception, target)
                            - BattleStealthBenefitPreviewRules.CheckBonus(_state, _grid, observer, AbilityCheckKind.Perception),
                        _targetLineCache))
                {
                    memory.DiscoveredHidden = true;
                    _changed?.Invoke(target);
                }
                var observed = BattleObservationRules.ResolveForFaction(
                    _state,
                    _grid,
                    observer.faction_id,
                    target,
                    _targetLineCache
                );
                if (path && observed.CanTarget) Remember(memory, target.GetAnchorCoord());
                if (path && observed.IsVisible)
                    UpdateKnownCreatureTypeTags(memory, target.GetCreatureTypeTagsReadViewTyped().Tags);
            }
        }
    }

    private static void UpdateKnownCreatureTypeTags(
        BattleFactionObservationState memory,
        IReadOnlyList<StringName> currentTags
    )
    {
        IReadOnlyList<StringName> knownTags = memory.KnownCreatureTypeTags;
        if (knownTags.Count == currentTags.Count)
        {
            int index = 0;
            while (index < currentTags.Count && knownTags[index] == currentTags[index])
                index++;
            if (index == currentTags.Count) return;
        }
        memory.KnownCreatureTypeTags = new List<StringName>(currentTags).AsReadOnly();
    }

    private void Remember(BattleFactionObservationState memory, Vector2I coord)
    { memory.LastKnownCoord = coord; memory.LastKnownTu = Now; }
}
