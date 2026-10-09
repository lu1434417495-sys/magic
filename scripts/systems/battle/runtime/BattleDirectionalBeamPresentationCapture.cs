using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleDirectionalBeamPresentationCapture : IBattleGroundPresentationCapture
{
    private readonly BattleState _state;
    private readonly BattleUnitState _source;
    private readonly BattleActionUnitSnapshot _before;
    private readonly BattlePresentationParticipantCapture _participants;
    private readonly List<BattleDirectionalBeamContact> _contacts = new();
    private readonly Dictionary<StringName, int> _targetPathIndices = new();
    private readonly int _level;
    private readonly string _profile;
    private Vector2I _target;
    private int _targetHeight;
    private BattleActionUnitSnapshot _targetBefore;
    private IReadOnlyList<BattleGroundImpactCell> _path = Array.Empty<BattleGroundImpactCell>();
    private IReadOnlyList<BattleGroundImpactCell> _allowed = Array.Empty<BattleGroundImpactCell>();
    private IReadOnlyList<BattleGroundBarrierContact> _barriers = Array.Empty<BattleGroundBarrierContact>();
    private bool _released, _disposed;

    internal BattleDirectionalBeamPresentationCapture(BattleState state, BattleUnitState source,
        SkillDefinition skill, Vector2I target, BattleEventBatch batch)
    {
        _state = state; _source = source; _target = target;
        _targetHeight = state.GetCell(target)?.current_height ?? 0;
        _before = Snapshot(source); _level = source.GetKnownSkillLevelTyped(skill.SkillId);
        _profile = skill.CombatProfile.AnimationProfileId;
        _participants = new(state, batch, source);
    }

    private BattleActionUnitSnapshot Snapshot(BattleUnitState unit)
    {
        var result = BattleActionUnitSnapshotCapture.Snapshot(_state, unit);
        return _state.GetUnit(unit.unit_id) == null ? result with { IsAlive = false } : result;
    }

    public void SetSpellControl(BattleSpellControlResult control) { }

    public void Released(IReadOnlyList<Vector2I> targetCoords, BattleGroundEffectBarrierClipContext clip)
    {
        _released = true; _target = targetCoords[0];
        _targetHeight = _state.GetCell(_target)?.current_height ?? 0;
        _path = Cells(clip.RawEffectCoords); _allowed = Cells(clip.VisibleEffectCoords);
        _barriers = Array.AsReadOnly((clip.BarrierContacts ?? Array.Empty<BattleGroundBarrierContact>()).ToArray());
    }

    private IReadOnlyList<BattleGroundImpactCell> Cells(IEnumerable<Vector2I> coords) =>
        Array.AsReadOnly((coords ?? Array.Empty<Vector2I>())
            .OrderBy(c => (c - _before.Anchor).LengthSquared()).ThenBy(c => c.Y).ThenBy(c => c.X)
            .Select(c => new BattleGroundImpactCell(c, _state.GetCell(c)?.current_height ?? 0)).ToArray());

    public void BeginTargets(IReadOnlyList<BattleUnitState> targets)
    {
        // Capture selection geometry before spell-affected reactions can move a target.
        foreach (var target in targets)
        {
            var occupied = new HashSet<Vector2I>(target.GetOccupiedCoordsReadViewTyped());
            _targetPathIndices.Add(target.unit_id,
                Enumerable.Range(0, _path.Count).First(i => occupied.Contains(_path[i].Coord)));
        }
    }
    public void BeginTarget(BattleUnitState target)
    {
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Checkpoint(BattlePresentationCheckpointKind.BeforeContact, _contacts.Count);
        _targetBefore = Snapshot(target);
    }

    public void RecordTarget(BattleUnitState target, AttackEffectResolutionResult result)
    {
        _contacts.Add(new(_targetBefore, Snapshot(target), result.HpDamage,
            result.ShieldAbsorbed, result.AnyImmune, _targetPathIndices[target.unit_id])
            { DamagePresentation = BattleDamagePresentation.From(result) });
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact, _contacts.Count - 1);
    }

    public void EndTarget() => _participants.Checkpoint(BattlePresentationCheckpointKind.Landing, _contacts.Count - 1);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
        _participants.Complete(new BattleDirectionalBeamPresentation(_before, Snapshot(_source),
            BattleFacingRules.FaceVector(_target - _before.Anchor, _before.Facing), _target,
            _targetHeight, _path, _allowed, _barriers,
            Array.AsReadOnly(_contacts.ToArray()), _level, _released, _profile)
            { BarrierInteractions = BattleBarrierPresentation.FromGround(_barriers) });
    }
}
