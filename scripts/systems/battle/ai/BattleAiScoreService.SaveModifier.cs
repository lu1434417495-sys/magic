using Godot;

public sealed partial class BattleAiScoreService
{
    private BattleSaveContext BuildAiSaveContext(
        SanitizedBattleView view,
        StringName skillId,
        BattleUnitState sourceUnit = null
    )
    {
        BattleSaveContext context = BattleSaveContext.ForSkill(skillId);
        return BattleAiSanitizedScoreBridge.AttachEquipmentSaveModifierPorts(
            _damageResolver,
            context,
            view,
            isPreview: true,
            origin: sourceUnit?.EquipmentSpellCast?.IsEquipmentTriggered == true
                ? BattleDamageOriginKind.EquipmentTriggeredSkill
                : BattleDamageOriginKind.MainDirectEffect
        );
    }
}
