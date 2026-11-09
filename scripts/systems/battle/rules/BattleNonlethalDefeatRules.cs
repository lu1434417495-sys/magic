using Godot;

internal static class BattleNonlethalDefeatRules
{
    internal static readonly StringName NonlethalDefeatedStatusId =
        "nonlethal_defeated";

    internal static bool TryMarkAfterFatalInterception(BattleUnitState target)
    {
        if (target == null || target.IsAlive() || IsNonlethalDefeated(target))
            return false;
        BattleStatusEffectState eligibility = FindEligibility(target);
        if (eligibility == null)
            return false;
        target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = NonlethalDefeatedStatusId,
            source_unit_id = eligibility.source_unit_id,
            source_profile_id = eligibility.source_profile_id,
            source_layer_id = eligibility.source_layer_id,
            source_skill_id = eligibility.source_skill_id,
            stack_behavior = BattleStatusSemanticTable.STACK_REFRESH,
            stack_limit = 1,
            power = 1,
            stacks = 1,
            duration = -1,
            undispellable = true,
        });
        return true;
    }

    internal static bool IsNonlethalDefeated(BattleUnitState unit) =>
        unit?.GetStatusEffect(NonlethalDefeatedStatusId)?.stacks > 0;

    internal static BattleStatusEffectState FindEligibility(BattleUnitState target)
    {
        if (target == null)
            return null;
        foreach (BattleStatusEffectState status in target.GetStatusEffectsTyped())
        {
            if (
                status?.grants_nonlethal_defeat_eligibility == true
                && status.stacks > 0
                && status.duration != 0
                && status.source_skill_id != ""
            )
            {
                return status;
            }
        }
        return null;
    }
}
