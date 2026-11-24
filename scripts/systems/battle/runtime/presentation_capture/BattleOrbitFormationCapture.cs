using System;
using System.Linq;

internal sealed class BattleOrbitFormationCapture : IDisposable
{
    private readonly BattleState _state;
    private readonly BattleUnitState _unit;
    private readonly SkillDefinition _skill;
    private readonly BattleActionUnitSnapshot _before;
    private readonly BattlePresentationParticipantCapture _participants;
    private bool _applied, _disposed;

    internal static BattleOrbitFormationCapture TryCreate(BattleState state, BattleUnitState source,
        BattleUnitState target, SkillDefinition skill, BattleEventBatch batch) =>
        source == target && BattleOrbitContentRules.Supports(skill) ? new(state, source, skill, batch) : null;

    private BattleOrbitFormationCapture(BattleState state, BattleUnitState unit, SkillDefinition skill, BattleEventBatch batch)
    {
        _state = state; _unit = unit; _skill = skill;
        _before = BattleActionUnitSnapshotCapture.Snapshot(state, unit);
        _participants = new(state, batch, unit);
        _participants.Checkpoint(BattlePresentationCheckpointKind.Prelude);
    }

    internal void Record(AttackEffectResolutionResult result)
    {
        _applied = result.StatusEffectIds?.Contains(_skill.CombatProfile.RangedWeaponReaction.ReadinessStatusId) == true;
        _participants.Checkpoint(BattlePresentationCheckpointKind.Contact);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_applied) { _participants.Dispose(); return; }
        _participants.Complete(new BattleOrbitFormationPresentation(_before,
            BattleActionUnitSnapshotCapture.Snapshot(_state, _unit), _skill.CombatProfile.AnimationProfileId));
    }
}
