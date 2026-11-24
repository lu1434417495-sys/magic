using System;
using System.Diagnostics;

// Opt-in synchronous diagnostics. The normal save path does not read clocks or allocation counters.
internal static class RuntimeSaveTiming
{
    [ThreadStatic]
    internal static Action<Sample> Observer;

    internal enum Stage
    {
        QuestRollbackCapture,
        QuestRewardMutation,
        PartyStage,
        WorldStage,
        PlayerCoordStage,
        SavePayloadBuild,
        PartySaveSnapshot,
        SavePayloadProjection,
        SavePayloadDispose,
        SavePayloadWrite,
        SaveIndexUpdate,
    }

    internal readonly record struct Sample(Stage Stage, long ElapsedTicks, long AllocatedBytes);

    internal static Scope Measure(Stage stage) => Observer is { } observer
        ? new Scope(stage, observer)
        : default;

    internal readonly struct Scope : IDisposable
    {
        private readonly Stage _stage;
        private readonly Action<Sample> _observer;
        private readonly long _started;
        private readonly long _allocated;

        internal Scope(Stage stage, Action<Sample> observer)
        {
            _stage = stage;
            _observer = observer;
            _allocated = GC.GetAllocatedBytesForCurrentThread();
            _started = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (_observer == null) return;
            long elapsed = Stopwatch.GetTimestamp() - _started;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - _allocated;
            _observer(new Sample(_stage, elapsed, allocated));
        }
    }
}
