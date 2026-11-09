using Godot;

public sealed partial class BattleAiScoreService
{
    private BattleSaveContext BuildAiSaveContext(
        BattleState battleState,
        StringName skillId,
        BattleUnitState sourceUnit = null
    )
    {
        BattleSaveContext context = BattleSaveContext.ForSkill(skillId);
        return _damageResolver?.AttachEquipmentSaveModifierPorts(
            context,
            battleState,
            isPreview: true,
            origin: sourceUnit?.EquipmentSpellCast?.IsEquipmentTriggered == true
                ? BattleDamageOriginKind.EquipmentTriggeredSkill
                : BattleDamageOriginKind.MainDirectEffect
        ) ?? context;
    }
}
