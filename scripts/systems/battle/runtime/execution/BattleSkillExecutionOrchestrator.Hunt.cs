using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private BattleCommand _huntCommand;
    private sealed class HuntCommandScope : IDisposable
    {
        private readonly BattleSkillExecutionOrchestrator _owner;
        private readonly BattleCommand _previous;
        internal HuntCommandScope(BattleSkillExecutionOrchestrator owner, BattleCommand command)
        { _owner = owner; _previous = owner._huntCommand; owner._huntCommand = command; }
        public void Dispose() => _owner._huntCommand = _previous;
    }

    internal bool ValidateHuntCost(BattleUnitState actor, SkillDefinition skill, BattleEventBatch batch)
    {
        if (_huntCommand == null || _huntCommand.HuntCaptureMode == EquipmentHuntCaptureMode.None
            && _huntCommand.HuntCaptureQuote == null) return true;
        var policy = Runtime._skill_resolution_rules.BuildSkillResolutionPolicy(skill, actor,
            _huntCommand.skill_variant_id, _normalize_target_unit_ids(_huntCommand, skill.CombatProfile.AllowRepeatTarget));
        bool valid = BattleEquipmentHuntRules.IsCaptureCommand(_huntCommand, skill, policy.EffectDefinitions)
            && BattleEquipmentHuntRules.TryQuoteCapture(Runtime._state, Runtime.GetGridService(), actor, _huntCommand, out _);
        if (!valid) batch?.AddLogLine("收网选择不可用或报价已过期；未消费进度与次数。");
        return valid;
    }

    internal void CommitHuntCost(BattleUnitState actor)
    {
        BattleHuntCaptureQuote quote = null;
        if (_huntCommand?.HuntCaptureMode != null && _huntCommand.HuntCaptureMode != EquipmentHuntCaptureMode.None)
            if (!BattleEquipmentHuntRules.TryQuoteCapture(Runtime._state, Runtime.GetGridService(), actor, _huntCommand, out quote))
                throw new InvalidOperationException("validated hunt capture quote changed during synchronous cost commit");
        BattleEquipmentHuntRules.AcceptRoot(Runtime._state, actor, Runtime._attackActionCoordinator.CurrentRootDamageState, quote);
    }

    private void RestoreHuntRoot(SkillCostTransaction transaction)
    {
        var root = Runtime._attackActionCoordinator.CurrentRootDamageState;
        if (root == null || transaction == null) return;
        foreach (var plan in transaction.HuntPlans)
        {
            root.HuntPlans[(plan.OwnerId, plan.GroupId)] = plan.Clone();
            root.HuntCaptureRoot |= plan.Capture != null;
        }
        foreach (var pair in transaction.HuntAcceptedCharacterLevels) root.AcceptedCharacterLevels[pair.Key] = pair.Value;
    }
}
