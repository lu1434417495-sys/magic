using Godot;

internal sealed partial class BattleSkillPreviewService
{
    // The bridge binds live save-query dependencies only while evaluating a result.
    private static BattleSaveContext BuildPreviewSaveContext(StringName skillId) => BattleSaveContext.ForSkill(skillId);
}
