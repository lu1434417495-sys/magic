using System;

internal interface IBattleActionPresentationPlayer : IDisposable
{
    bool IsPlaying { get; }
    BattleActionPresentationStage Stage { get; }
    bool ImpactApplied { get; }
    void Advance(double delta);
}
