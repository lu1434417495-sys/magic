using System;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private ResourceCommandScope _resourceCommand;
    private sealed class ResourceCommandScope : IDisposable
    {
        private readonly BattleSkillExecutionOrchestrator _owner;
        private readonly ResourceCommandScope _previous;
        internal readonly BattleUnitState Unit;
        internal readonly BattleCommand Command;
        internal readonly BattleAvailableSkillEntry Entry;
        internal bool Committed;
        internal bool Allowed { get; }
        internal string Reason { get; } = "";
        internal ResourceCommandScope(BattleSkillExecutionOrchestrator owner, BattleUnitState unit,
            BattleCommand command, BattleAvailableSkillEntry entry)
        {
            _owner = owner; _previous = owner._resourceCommand; Unit = unit; Command = command; Entry = entry;
            owner._resourceCommand = this;
            var resource = entry?.BattleResourceAction;
            Allowed = true;
            if (resource == null) return;
            if (entry.SkillDefinition.CombatProfile.GetEffectiveCastingTimeTu(1) > 0)
            { Allowed = false; Reason = "压力动作不支持延迟施放。"; return; }
            Reason = owner.Runtime._equipment_ability_runtime_service.GetGrantedTargetBlockReason(unit, command, entry);
            Allowed = Reason == "" && resource.IsSelectable;
        }
        public void Dispose() => _owner._resourceCommand = _previous;
    }

    internal bool CommitBattleResourceCost(BattleUnitState unit, SkillDefinition skill, BattleEventBatch batch)
    {
        var scope = _resourceCommand;
        var frozen = scope?.Entry?.BattleResourceAction;
        if (frozen == null || scope.Unit != unit || scope.Entry.EntryRef.SkillId != skill.SkillId || scope.Committed) return true;
        var state = RtState();
        var live = BattleEquipmentResourceRules.ResolveAction(state, unit, frozen.Binding, frozen.Action.GrantedActionId);
        if (live == null || !live.IsSelectable || live.Stamp != frozen.Stamp
            || scope.Command.BattleResourceStamp != null && scope.Command.BattleResourceStamp != live.Stamp) return false;
        var target = state.GetUnit(scope.Command.target_unit_id);
        if (BattleEquipmentResourceRules.TargetBlock(state, Runtime.GetGridService(), unit, target, live) != "") return false;
        if (!EquipmentAbilityUsageRuntime.TryCommitUsage(unit, scope.Entry, Runtime.GetBattleWorldStep(), state)) return false;
        BattleEquipmentAbilityRuntimeService.CommitResourceTransition(state, unit, live);
        scope.Committed = true;
        batch?.AddChangedUnitId(unit.unit_id);
        return true;
    }
}
