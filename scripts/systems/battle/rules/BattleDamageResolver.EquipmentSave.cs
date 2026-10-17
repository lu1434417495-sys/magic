using Godot;
public partial class BattleDamageResolver
{
    private IBattleEquipmentSaveModifierQuery _equipmentSaveModifierQuery;
    private IBattleEquipmentSaveModifierSink _equipmentSaveModifierSink;
    internal void SetEquipmentSaveModifierPorts(IBattleEquipmentSaveModifierQuery query,
        IBattleEquipmentSaveModifierSink sink)
    { _equipmentSaveModifierQuery = query; _equipmentSaveModifierSink = sink; }
    internal BattleSaveContext AttachEquipmentSaveModifierPorts(BattleSaveContext context,
        BattleState state, bool isPreview, BattleDamageOriginKind origin = BattleDamageOriginKind.MainDirectEffect) => context.WithEquipmentSaveModifierPorts(
            state,_equipmentSaveModifierQuery,_equipmentSaveModifierSink,isPreview,origin);
    private BattleSaveContext EquipmentSaveContext(DamageResolutionContext context) =>
        AttachEquipmentSaveModifierPorts(context?.ToBattleSaveContext() ?? BattleSaveContext.Empty,
            context?.BattleState,context?.IsPreview == true,context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown);
}
