internal sealed class ApplicationShutdownStateMachine
{
    internal ApplicationShutdownPhase Phase { get; private set; } =
        ApplicationShutdownPhase.Running;

    internal bool TryAdvance(ApplicationShutdownPhase nextPhase)
    {
        if (!IsLegalTransition(Phase, nextPhase))
            return false;

        Phase = nextPhase;
        return true;
    }

    private static bool IsLegalTransition(
        ApplicationShutdownPhase currentPhase,
        ApplicationShutdownPhase nextPhase
    )
    {
        // A failed drain or content release stops the phase chain where it is, but
        // the finalizer barrier still runs from that phase.
        return currentPhase switch
        {
            ApplicationShutdownPhase.Running =>
                nextPhase == ApplicationShutdownPhase.Quiescing,
            ApplicationShutdownPhase.Quiescing =>
                nextPhase == ApplicationShutdownPhase.RuntimeDrained
                || IsBarrierOutcome(nextPhase),
            ApplicationShutdownPhase.RuntimeDrained =>
                nextPhase == ApplicationShutdownPhase.SceneDrained
                || IsBarrierOutcome(nextPhase),
            ApplicationShutdownPhase.SceneDrained =>
                nextPhase == ApplicationShutdownPhase.ContentReleased
                || IsBarrierOutcome(nextPhase),
            ApplicationShutdownPhase.ContentReleased => IsBarrierOutcome(nextPhase),
            ApplicationShutdownPhase.FinalizersDrained =>
                nextPhase == ApplicationShutdownPhase.QuitRequested,
            ApplicationShutdownPhase.FinalizerBarrierSkipped =>
                nextPhase == ApplicationShutdownPhase.QuitRequested,
            _ => false,
        };
    }

    private static bool IsBarrierOutcome(ApplicationShutdownPhase phase) =>
        phase
            is ApplicationShutdownPhase.FinalizersDrained
                or ApplicationShutdownPhase.FinalizerBarrierSkipped;
}
