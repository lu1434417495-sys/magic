using System;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private static SkillProgressionEligibility ResolveEntryProgressionEligibility(
        BattleUnitState unit, BattleAvailableSkillEntry entry) =>
        entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy
        || entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill
            && !UnitHasLearnedActiveSkill(unit, entry.EntryRef.SkillId)
            ? SkillProgressionEligibility.Ineligible : SkillProgressionEligibility.Eligible;

    private TemporaryCommandScope _temporaryCommand;
    private sealed class TemporaryCommandScope : IDisposable
    {
        private readonly BattleSkillExecutionOrchestrator _owner;
        private readonly TemporaryCommandScope _previous;
        internal readonly BattleUnitState Unit;
        internal readonly BattleTemporarySkillGrant Grant;
        internal readonly bool IsKnownEntry;
        internal bool Committed;
        internal TemporaryCommandScope(BattleSkillExecutionOrchestrator owner, BattleUnitState unit, BattleAvailableSkillEntry entry)
        {
            _owner = owner; _previous = owner._temporaryCommand; Unit = unit;
            IsKnownEntry = entry?.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill;
            Grant = entry?.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy
                ? unit.TemporarySkills.FindGrant(entry.TemporaryGrantId) : null;
            owner._temporaryCommand = this;
        }
        public void Dispose() => _owner._temporaryCommand = _previous;
    }

    internal bool TemporarySkillCostAvailable(BattleUnitState unit, SkillDefinition skill)
    {
        var scope = _temporaryCommand;
        return scope?.Grant == null || scope.Unit != unit || scope.Grant.SkillId != skill.SkillId
            || scope.Committed || unit.TemporarySkills.FindGrant(scope.Grant.GrantId) is { } live
                && BattleTemporarySkillRules.CanUseGrant(unit, live,
                    Runtime.GetEquipmentAbilityBindingIndexTyped(), RtState()?.timeline?.current_tu ?? 0, out _);
    }

    internal BattleTemporarySkillCastOrigin CaptureTemporarySkillOrigin(BattleUnitState unit, SkillDefinition skill) =>
        _temporaryCommand?.Unit == unit && _temporaryCommand.Grant?.SkillId == skill.SkillId
            ? BattleTemporarySkillCastOrigin.FromGrant(_temporaryCommand.Grant) : null;

    internal void CommitTemporarySkillCost(BattleUnitState unit, SkillDefinition skill)
    {
        var scope = _temporaryCommand;
        if (scope?.Grant == null || scope.Unit != unit || scope.Grant.SkillId != skill.SkillId || scope.Committed) return;
        if (!unit.TemporarySkills.Consume(scope.Grant.GrantId))
            throw new InvalidOperationException("Validated temporary skill charge vanished during resource commit.");
        scope.Committed = true;
    }
}
