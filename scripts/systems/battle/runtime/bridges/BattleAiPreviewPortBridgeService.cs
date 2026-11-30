/// <summary>
/// Composition bridge implementing <see cref="IBattleAiPreviewPort"/> against
/// <see cref="BattleRuntimeModule"/> using the active decision-scoped
/// <see cref="SanitizedBattleView"/>.
/// </summary>
internal sealed class BattleAiPreviewPortBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleAiPreviewPort
{
    private SanitizedBattleView _activeSanitizedView;
    private readonly BattleSkillPreviewAvailabilityCache _previewAvailabilityCache = new();

    internal bool HasDecisionScope => _activeSanitizedView.IsValid;
    internal SanitizedBattleView ActiveSanitizedView => _activeSanitizedView;

    internal void BindDecisionScope(SanitizedBattleView sanitizedView)
    {
        _activeSanitizedView = sanitizedView;
        _previewAvailabilityCache.Clear();
    }

    internal void ClearDecisionScope()
    {
        _activeSanitizedView = default;
        _previewAvailabilityCache.Clear();
    }

    internal override void DisposeRuntime()
    {
        ClearDecisionScope();
        base.DisposeRuntime();
    }

    BattlePreview IBattleAiPreviewPort.PreviewCommand(BattleCommand command)
    {
        BattleRuntimeModule runtime = _runtime;
        if (runtime == null)
            return null;
        return _activeSanitizedView.IsValid
            ? runtime.PreviewCommandOnSanitizedView(
                _activeSanitizedView,
                command,
                _previewAvailabilityCache
            )
            : runtime.PreviewCommand(command);
    }

    BattlePreview IBattleAiPreviewPort.PreviewDetachedCommand(
        SanitizedBattleView detachedBranch,
        BattleCommand command
    )
    {
        BattleRuntimeModule runtime = _runtime;
        if (runtime == null)
            return null;
        return runtime.PreviewDetachedCommandOnSanitizedView(detachedBranch, command);
    }
}
