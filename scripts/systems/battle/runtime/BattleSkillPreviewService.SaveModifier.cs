using Godot;

internal sealed partial class BattleSkillPreviewService
{
    private BattleSaveContext BuildPreviewSaveContext(StringName skillId)
    {
        IBattleSkillPreviewRuntimePort runtime = Runtime;
        return BattleSaveContext.ForSkill(skillId)
            .WithEquipmentSaveModifierPorts(
                runtime?.GetStateForReadOnlyRules(),
                runtime?.GetEquipmentSaveModifierQuery(),
                null,
                isPreview: true
            );
    }
}
