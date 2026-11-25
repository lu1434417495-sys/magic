/// <summary>
/// Narrow cross-layer preview port allowing battle AI (domain_runtime) to invoke canonical
/// command preview without referencing battle_runtime_isolated or composition.
/// </summary>
internal interface IBattleAiPreviewPort
{
    BattlePreview PreviewCommand(BattleCommand command);
    BattlePreview PreviewDetachedCommand(SanitizedBattleView detachedBranch, BattleCommand command);
}
