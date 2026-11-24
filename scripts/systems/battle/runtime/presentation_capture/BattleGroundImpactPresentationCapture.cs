using System;
using System.Collections.Generic;
using Godot;

// Passed explicitly down the synchronous ground call. Direct damage stays separate
// from nested reactions, whose already-applied visual state is aggregated once.
internal interface IBattleGroundImpactPresentationSink
{
    void BeginTargets(IReadOnlyList<BattleUnitState> targets);
    void BeginTarget(BattleUnitState target) { }
    void EndTarget() { }
    void RecordTarget(BattleUnitState target, AttackEffectResolutionResult result);
}

internal interface IBattleGroundPresentationCapture : IBattleGroundImpactPresentationSink, IDisposable
{
    void SetSpellControl(BattleSpellControlResult control);
    void Released(IReadOnlyList<Vector2I> targetCoords, BattleGroundEffectBarrierClipContext clip);
}

internal sealed class BattleGroundImpactPresentationCapture : IBattleGroundPresentationCapture
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleEventBatch _batch;
    private readonly BattleGroundPresentationStyle _style;
    private readonly string _animationProfileId;
    private readonly int _skillLevel;
    private readonly BattleActionUnitSnapshot _sourceBefore;
    private readonly Vector2I _originalTarget;
    private readonly int _entryIndex;
    private readonly BattleEventBatch.ActionPresentationAggregationScope _aggregate;
    private readonly List<BattleUnitState> _units = new();
    private readonly List<BattleActionUnitSnapshot> _unitsBefore = new();
    private readonly Dictionary<StringName, BattleActionUnitSnapshot> _beforeById = new();
    private readonly Dictionary<StringName, BattleActionUnitSnapshot> _initialById = new();
    private readonly Dictionary<StringName, BattleUnitState> _knownUnits = new();
    private readonly List<BattleGroundImpactTarget> _targets = new();
    private IReadOnlyList<BattleGroundImpactCell> _rawCells = Array.Empty<BattleGroundImpactCell>();
    private IReadOnlyList<BattleGroundImpactCell> _allowedCells = Array.Empty<BattleGroundImpactCell>();
    private IReadOnlyList<BattleGroundImpactCell> _blockedCells = Array.Empty<BattleGroundImpactCell>();
    private IReadOnlyList<BattleGroundBarrierContact> _barrierContacts = Array.Empty<BattleGroundBarrierContact>();
    private Vector2I _target;
    private int _targetHeight;
    private BattleGroundImpactOutcome _outcome = BattleGroundImpactOutcome.Interrupted;
    private BattleSpellControlResult _control;
    private bool _disposed;

    internal static IBattleGroundPresentationCapture Begin(BattleState state,
        BattleUnitState source, SkillDefinition skill, IReadOnlyList<Vector2I> targetCoords,
        BattleEventBatch batch)
    {
        if (state == null || source == null || batch == null || targetCoords?.Count != 1)
            return null;
        BattleGroundPresentationStyle? style = skill?.CombatProfile?.GroundPresentationStyle;
        if (style == BattleGroundPresentationStyle.DirectionalBeam)
            return new BattleDirectionalBeamPresentationCapture(state, source, skill, targetCoords[0], batch);
        if (!(style == BattleGroundPresentationStyle.Fireball
            || style == BattleGroundPresentationStyle.FrostCollapse
            || style == BattleGroundPresentationStyle.RadialWave
            || style == BattleGroundPresentationStyle.FrostCone
            || style == BattleGroundPresentationStyle.FlameCone
            || style == BattleGroundPresentationStyle.ArrowRain
            || style == BattleGroundPresentationStyle.MeteorFall
            || style == BattleGroundPresentationStyle.HailStorm
            || style == BattleGroundPresentationStyle.CrystalPike
            || style == BattleGroundPresentationStyle.GravitySink
            || style == BattleGroundPresentationStyle.StormCall
            || style == BattleGroundPresentationStyle.ObsidianShards
            || style == BattleGroundPresentationStyle.RimeBurst
            || style == BattleGroundPresentationStyle.Sandstorm
            || style == BattleGroundPresentationStyle.ArcaneCataclysm
            || style == BattleGroundPresentationStyle.GraveMist
            || style == BattleGroundPresentationStyle.TempestRing
            || style == BattleGroundPresentationStyle.SunflareBomb
            || style == BattleGroundPresentationStyle.TerraPulse
            || style == BattleGroundPresentationStyle.Thunderclap
            || style == BattleGroundPresentationStyle.BallLightning
            || style == BattleGroundPresentationStyle.Whiteout
            || style == BattleGroundPresentationStyle.GlitterDust
            || style == BattleGroundPresentationStyle.ApocalypseWord
            || style == BattleGroundPresentationStyle.HallucinatoryField
            || style == BattleGroundPresentationStyle.LivingMeteor
            || style == BattleGroundPresentationStyle.Quicksand
            || style == BattleGroundPresentationStyle.SilenceOrb
            || style == BattleGroundPresentationStyle.Skybreaker
            || style == BattleGroundPresentationStyle.StarfallGate
            || style == BattleGroundPresentationStyle.StaticField
            || style == BattleGroundPresentationStyle.StormNexus
            || style == BattleGroundPresentationStyle.WitherField
            || style == BattleGroundPresentationStyle.ColdSnap
            || style == BattleGroundPresentationStyle.DispelWave
            || style == BattleGroundPresentationStyle.PermafrostField
            || style == BattleGroundPresentationStyle.ArcaneAegis
            || style == BattleGroundPresentationStyle.ManaFont
            || style == BattleGroundPresentationStyle.MassHypnosis
            || style == BattleGroundPresentationStyle.NullZone
            || style == BattleGroundPresentationStyle.SleepDust
            || style == BattleGroundPresentationStyle.SpellTotem
            || style == BattleGroundPresentationStyle.Spellward
            || style == BattleGroundPresentationStyle.ArcNet
            || style == BattleGroundPresentationStyle.FaultLine
            || style == BattleGroundPresentationStyle.FlameSpear
            || style == BattleGroundPresentationStyle.GlacierEdge
            || style == BattleGroundPresentationStyle.PhaseBeam
            || style == BattleGroundPresentationStyle.SoulChain
            || style == BattleGroundPresentationStyle.ConfusionWave
            || style == BattleGroundPresentationStyle.PrismSpray
            || style == BattleGroundPresentationStyle.ScorchWave
            || style == BattleGroundPresentationStyle.InfernoPillar
            || style == BattleGroundPresentationStyle.MudWave
            || style == BattleGroundPresentationStyle.PhoenixArc
            || style == BattleGroundPresentationStyle.PlasmaBeam
            || style == BattleGroundPresentationStyle.StoneSpike
            || style == BattleGroundPresentationStyle.ThunderLance
            || style == BattleGroundPresentationStyle.VoidSpike
            || style == BattleGroundPresentationStyle.ArcaneTurret
            || style == BattleGroundPresentationStyle.CrystalSentinel
            || style == BattleGroundPresentationStyle.EmberWisp
            || style == BattleGroundPresentationStyle.FrostSprite
            || style == BattleGroundPresentationStyle.EmberMine
            || style == BattleGroundPresentationStyle.RunicTrap
            || style == BattleGroundPresentationStyle.ManaLeech
            || style == BattleGroundPresentationStyle.Snowblind)) return null;
        return new BattleGroundImpactPresentationCapture(state, source,
            skill.CombatProfile.GroundPresentationStyle, targetCoords[0], batch, skill.CombatProfile.AnimationProfileId, source.GetKnownSkillLevelTyped(skill.SkillId));
    }

    private BattleGroundImpactPresentationCapture(BattleState state, BattleUnitState source,
        BattleGroundPresentationStyle style, Vector2I target, BattleEventBatch batch, string animationProfileId, int skillLevel)
    {
        _state = state;
        _source = source;
        _batch = batch;
        _style = style;
        _animationProfileId = animationProfileId;
        _skillLevel = skillLevel;
        _originalTarget = _target = target;
        _targetHeight = state.GetCell(target)?.current_height ?? 0;
        _sourceBefore = Snapshot(source);
        // A changed notification arrives after mutation. Freeze the small visual
        // projection before any synchronous reaction; publish only participants.
        foreach (BattleUnitState unit in state.UnitIndex.Values)
        {
            _knownUnits[unit.unit_id] = unit;
            _initialById[unit.unit_id] = Snapshot(unit);
        }
        AddParticipant(source);
        _entryIndex = batch.ReserveActionPresentation();
        _aggregate = batch.BeginActionPresentationAggregation(ObserveChangedUnit);
    }

    public void SetSpellControl(BattleSpellControlResult control)
    {
        _control = control;
        if (control.FumbleProtected) _outcome = BattleGroundImpactOutcome.ProtectedFumble;
    }

    public void Released(IReadOnlyList<Vector2I> targetCoords, BattleGroundEffectBarrierClipContext clip)
    {
        _outcome = BattleGroundImpactOutcome.Released;
        _target = targetCoords[0];
        _targetHeight = _state.GetCell(_target)?.current_height ?? 0;
        _rawCells = Cells(clip.RawEffectCoords);
        _allowedCells = Cells(clip.VisibleEffectCoords);
        var blocked = new HashSet<Vector2I>(clip.UnitBlockedCoords ?? Array.Empty<Vector2I>());
        foreach (Vector2I coord in clip.TerrainBlockedCoords ?? Array.Empty<Vector2I>()) blocked.Add(coord);
        _blockedCells = Cells(blocked);
        _barrierContacts = Array.AsReadOnly(new List<BattleGroundBarrierContact>(
            clip.BarrierContacts ?? Array.Empty<BattleGroundBarrierContact>()).ToArray());
    }

    public void BeginTargets(IReadOnlyList<BattleUnitState> targets)
    {
        // Select the planned units from the scope-entry snapshots before emitting
        // SpellAffected. Later targets keep their pre-reaction visual state.
        foreach (BattleUnitState unit in targets ?? Array.Empty<BattleUnitState>())
            AddParticipant(unit);
    }

    private void ObserveChangedUnit(StringName id)
    {
        BattleUnitState unit = _state.GetUnit(id);
        if (unit == null) _knownUnits.TryGetValue(id, out unit);
        AddParticipant(unit);
    }

    private void AddParticipant(BattleUnitState unit)
    {
        if (unit == null) return;
        _knownUnits[unit.unit_id] = unit;
        if (_beforeById.ContainsKey(unit.unit_id)) return;
        if (!_initialById.TryGetValue(unit.unit_id, out BattleActionUnitSnapshot before))
        {
            // A reaction-created unit did not exist at scope entry. Prepare its
            // token hidden, then reveal it with the aggregate impact state.
            before = Snapshot(unit) with { Hp = 0, Shield = 0, IsAlive = false };
        }
        _units.Add(unit);
        _unitsBefore.Add(before);
        _beforeById.Add(unit.unit_id, before);
    }

    public void RecordTarget(BattleUnitState target, AttackEffectResolutionResult result)
    {
        if (target == null || !_beforeById.TryGetValue(target.unit_id, out var before)) return;
        bool saved = false;
        bool bonusConditionMet = false;
        bool immune = result.AnyImmune;
        foreach (DamageEventResult damage in result.DamageEvents ?? Array.Empty<DamageEventResult>())
        {
            saved |= damage.SaveSuccess;
            immune |= damage.SaveImmune;
            bonusConditionMet |= damage.BonusConditionMet;
        }
        bool burning = false;
        foreach (StringName statusId in result.StatusEffectIds ?? new StringNameList())
            burning |= statusId == (StringName)"burning";
        var saves = new List<BattleGroundImpactSave>();
        foreach (SaveResolutionResult save in result.SaveResults ?? Array.Empty<SaveResolutionResult>())
            saves.Add(new BattleGroundImpactSave(save.HasSave, save.Success, save.Immune,
                save.NaturalRoll, save.RollTotal, save.Dc, save.Ability, save.SaveTag));
        BattleActionUnitSnapshot afterResolution = Snapshot(target);
        _targets.Add(new BattleGroundImpactTarget(before, afterResolution,
            result.HpDamage, result.ShieldAbsorbed, saved, burning, immune,
            saves.AsReadOnly(), afterResolution)
        { DamagePresentation = BattleDamagePresentation.From(result),
            HasAttackRoll = result.AttackResolution != AttackResolutionKind.None || result.AttackSuccess
                || result.CriticalHit || result.CriticalFail,
            Hit = result.AttackSuccess, Critical = result.CriticalHit,
            BonusConditionMet = bonusConditionMet,
            AppliedStatusIds = Array.AsReadOnly(new List<StringName>(result.StatusEffectIds ?? new StringNameList()).ToArray()) });
    }

    private IReadOnlyList<BattleGroundImpactCell> Cells(IEnumerable<Vector2I> coords)
    {
        var cells = new List<BattleGroundImpactCell>();
        foreach (Vector2I coord in coords ?? Array.Empty<Vector2I>())
            cells.Add(new BattleGroundImpactCell(coord, _state.GetCell(coord)?.current_height ?? 0));
        cells.Sort((a, b) => a.Coord.Y != b.Coord.Y
            ? a.Coord.Y.CompareTo(b.Coord.Y) : a.Coord.X.CompareTo(b.Coord.X));
        return cells.AsReadOnly();
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit) =>
        BattleActionUnitSnapshotCapture.Snapshot(_state, unit);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (StringName id in _aggregate.ChangedUnitIds) ObserveChangedUnit(id);
        var after = new List<BattleActionUnitSnapshot>(_units.Count);
        var impactById = new Dictionary<StringName, BattleActionUnitSnapshot>();
        foreach (BattleUnitState unit in _units)
        {
            BattleUnitState current = _state.GetUnit(unit.unit_id);
            BattleActionUnitSnapshot snapshot = Snapshot(current ?? unit);
            if (current == null) snapshot = snapshot with { IsAlive = false };
            after.Add(snapshot);
            impactById[unit.unit_id] = snapshot;
        }
        var targets = new List<BattleGroundImpactTarget>(_targets.Count);
        foreach (BattleGroundImpactTarget target in _targets)
            targets.Add(target with { TargetAtImpact = impactById[target.TargetBefore.UnitId] });
        IReadOnlyList<BattleActionUnitSnapshot> frozenAfter = Array.AsReadOnly(after.ToArray());
        // The aggregate already contains all synchronous reaction changes. Replay
        // only the outer visual, never a child that would restore an older HP frame.
        _aggregate.Dispose();
        _batch.AddActionPresentation(new BattleGroundImpactPresentation(
            _style, _sourceBefore, impactById[_source.unit_id], _originalTarget, _target, _targetHeight,
            _outcome, _rawCells, _allowedCells, _blockedCells, _barrierContacts,
            Array.AsReadOnly(_unitsBefore.ToArray()), frozenAfter, targets.AsReadOnly(),
            _control.MpRefund, _control.ExtraMpDrained, _control.BacklashTriggered,
            frozenAfter) { AnimationProfileId = _animationProfileId, SkillLevel = _skillLevel,
                TerrainFieldsAfter = BattleTerrainFieldVisualSnapshotCapture.CaptureAll(_state),
                BarrierInteractions = BattleBarrierPresentation.FromGround(_barrierContacts) }, _entryIndex);
    }
}
