using System.Linq;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal bool ResolveMindReadGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (context?.SourceUnit == null || !EquipmentMindReadRules.HasReadableFacts(context.TargetUnit))
            return false;
        var active = CollectActiveBindings(context.SourceUnit).FirstOrDefault(value => value.Binding.BindingId == context.BindingId);
        var profile = EquipmentMindReadRules.FindProfile(active.Binding, context.SkillId);
        if (profile == null)
            return false;
        // Preview may estimate the save, but never publishes protected author text or rolls live RNG.
        if (context.IsPreview)
            return true;
        var cast = context.SourceUnit.EquipmentSpellCast;
        CombatEffectDefinition effect = cast?.SkillId == context.SkillId
            ? cast.HostilePrimaryEffects.FirstOrDefault() ?? EquipmentMindReadRules.CreateSaveEffect(profile)
            : EquipmentMindReadRules.CreateSaveEffect(profile);
        BattleSaveContext saveContext = _damageResolver.AttachEquipmentSaveModifierPorts(
            BattleSaveContext.ForSkill(context.SkillId), context.BattleState, isPreview: false,
            origin: BattleDamageOriginKind.EquipmentTriggeredSkill);
        BattleSaveResult save = BattleSaveResolver.ResolveSaveResult(context.SourceUnit, context.TargetUnit, effect, saveContext);
        context.Batch?.AddLogLine(EquipmentMindReadRules.ResolveMessage(context.TargetUnit.MindReadFacts, save.Success));
        if (cast?.SkillId == context.SkillId)
        {
            cast.ResolutionCompleted = true;
            BattleEquipmentSpellRules.Complete(this, context.SourceUnit, context.BattleState?.timeline?.current_tu ?? 0);
        }
        return true;
    }
}
