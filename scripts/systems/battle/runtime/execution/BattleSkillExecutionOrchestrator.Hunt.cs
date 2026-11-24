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
        if (_huntCommand == null || _huntCommand.GetHuntCaptureAugment()?.IsActive != true) return true;
        var policy = Runtime.GetSkillResolutionRules().BuildSkillResolutionPolicy(skill, actor,
            _huntCommand.skill_variant_id, _normalize_target_unit_ids(_huntCommand, skill.CombatProfile.AllowRepeatTarget));
        bool valid = BattleEquipmentHuntRules.IsCaptureCommand(_huntCommand, skill, policy.EffectDefinitions)
            && BattleEquipmentHuntRules.TryQuoteCapture(Runtime.GetState(), Runtime.GetGridService(), actor, _huntCommand, out _);
        if (!valid) batch?.AddLogLine("收网选择不可用或报价已过期；未消费进度与次数。");
        return valid;
    }

    internal void CommitHuntCost(BattleUnitState actor)
    {
        BattleHuntCaptureQuote quote = null;
        if (_huntCommand != null && _huntCommand.GetHuntCaptureMode() != EquipmentHuntCaptureMode.None)
            if (!BattleEquipmentHuntRules.TryQuoteCapture(Runtime.GetState(), Runtime.GetGridService(), actor, _huntCommand, out quote))
                throw new InvalidOperationException("validated hunt capture quote changed during synchronous cost commit");
        BattleEquipmentHuntRules.AcceptRoot(Runtime.GetState(), actor, Runtime.GetAttackActionCoordinator().CurrentRootDamageState, quote);
    }

    private void RestoreHuntRoot(SkillCostTransaction transaction)
    {
        var root = Runtime.GetAttackActionCoordinator().CurrentRootDamageState;
        if (root == null || transaction == null) return;
        foreach (var plan in transaction.HuntPlans)
        {
            root.HuntPlans[(plan.OwnerId, plan.GroupId)] = plan.Clone();
            root.HuntCaptureRoot |= plan.Capture != null;
        }
        foreach (var pair in transaction.HuntAcceptedCharacterLevels) root.AcceptedCharacterLevels[pair.Key] = pair.Value;
    }
}
