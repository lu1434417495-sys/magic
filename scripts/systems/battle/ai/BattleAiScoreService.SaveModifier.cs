using Godot;

public sealed partial class BattleAiScoreService
{
    private BattleSaveContext BuildAiSaveContext(BattleState battleState, StringName skillId)
    {
        BattleSaveContext context = BattleSaveContext.ForSkill(skillId);
        return _damageResolver?.AttachEquipmentSaveModifierPorts(
            context,
            battleState,
            isPreview: true
        ) ?? context;
    }
}
