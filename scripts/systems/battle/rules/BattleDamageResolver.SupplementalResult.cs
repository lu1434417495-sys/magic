public partial class BattleDamageResolver
{
    internal static AttackEffectResolutionResult MergeSupplementalResult(AttackEffectResolutionResult parent,
        BattleUnitState target, AttackEffectResolutionResult child) =>
        MergeTriggeredSkillResults(parent, target, new[]
        {
            new BattleEquipmentAbilityTriggeredSkillResult
            { TargetUnitId = target.unit_id, MergeIntoParentResult = true, Resolution = child },
        });
}
