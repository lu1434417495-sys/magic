using Godot;
using System.Linq;
public partial class BattleDamageResolver
{
    private IBattleEquipmentSaveModifierQuery _equipmentSaveModifierQuery;
    private IBattleEquipmentSaveModifierSink _equipmentSaveModifierSink;
    internal void SetEquipmentSaveModifierPorts(IBattleEquipmentSaveModifierQuery query,
        IBattleEquipmentSaveModifierSink sink)
    { _equipmentSaveModifierQuery = query; _equipmentSaveModifierSink = sink; }
    internal BattleSaveContext AttachEquipmentSaveModifierPorts(BattleSaveContext context,
        BattleState state, bool isPreview, BattleDamageOriginKind origin = BattleDamageOriginKind.MainDirectEffect)
    {
        return context.WithEquipmentSaveModifierPorts(
            state, _equipmentSaveModifierQuery, _equipmentSaveModifierSink, isPreview, origin);
    }
    private BattleSaveContext EquipmentSaveContext(DamageResolutionContext context) =>
        AttachEquipmentSaveModifierPorts((context?.ToBattleSaveContext() ?? BattleSaveContext.Empty)
            .WithRootCommand(context?.AttackAction?.RootDamageState),
            context?.BattleState,context?.IsPreview == true,context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown);

    private static bool HasDamageSaveForcedMoveRider(System.Collections.Generic.IEnumerable<CombatEffectDefinition> effects) =>
        effects?.Any(effect => effect?.TriggerEventKind == CombatEffectTriggerEvent.DamageSaveFailed
            && effect.EffectKind == BattleEffectKind.ForcedMove) == true;

    // Individual damage previews receive one effect rather than the complete skill batch.
    // Scope the rider to that damage check; generic save-port attachment is also used by terrain.
    private BattleSaveContext EquipmentDamagePreviewSaveContext(DamageResolutionContext context,
        CombatEffectDefinition effect) => EquipmentSaveContext(context).WithForcedMoveRider(
            effect?.EffectKind == BattleEffectKind.Damage
            && _skillDefinitionIndex.TryGetValue(context?.SkillId ?? new StringName(""), out var skill)
            && HasDamageSaveForcedMoveRider(skill.CombatProfile?.EffectDefinitions));
}
