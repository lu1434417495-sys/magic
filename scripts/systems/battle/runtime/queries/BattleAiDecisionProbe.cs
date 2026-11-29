using System;
using System.Diagnostics;
using System.Threading;

// Opt-in synchronous battle instrumentation. Samples are accumulated in-place
// so collecting stage timings does not allocate on each AI decision or path query.
internal sealed class BattleAiDecisionProbe
{
    internal enum Stage
    {
        DecisionWall,
        ThreatProjection,
        DistanceBand,
        DistanceBandWithSearch,
        MoveCostSignature,
        ActorGridBake,
        TopologyLookup,
        DistanceFieldLookup,
        EnumerateGoals,
        SortGoals,
        Search,
        Sort,
        Materialize,
    }

    internal enum Cache
    {
        Topology,
        DistanceField,
        PathResult,
    }

    internal enum ThreatCounter
    {
        RangeRejects,
        ProfileBuilds,
        BudgetEstimates,
        GuardEstimates,
        SkillRangeSkips,
        NonDamageSkips,
        FastBudgetEstimates,
    }

    internal struct Timing
    {
        internal long Count;
        internal long Ticks;
        internal long MaxTicks;
    }

    internal struct CacheCounts
    {
        internal long Hits;
        internal long Misses;
        internal long FirstQueryCrossStepHits;
        internal long FirstQueryOtherHits;
        internal long FirstQueryMisses;
    }

    [ThreadStatic]
    private static BattleAiDecisionProbe _active;
    private static long _nextDecisionId;

    private readonly Timing[] _timings = new Timing[Enum.GetValues<Stage>().Length];
    private readonly CacheCounts[] _caches = new CacheCounts[Enum.GetValues<Cache>().Length];
    private readonly long[] _threatCounts = new long[Enum.GetValues<ThreatCounter>().Length];
    private long _decisionId;
    private int _queryDepth;
    private int _decisionQueryCount;
    private int _firstQuerySeenCaches;
    private bool _querySearched;
    private bool _inThreatProjection;

    internal long AllocatedBytes { get; private set; }
    internal long ThreatProjectionAllocatedBytes { get; private set; }
    internal long DecisionsWithDistanceBandQuery { get; private set; }
    internal long ExpandedNodes { get; private set; }
    internal bool ProfilePaths { get; }

    internal static long CurrentDecisionId => _active?._decisionId ?? 0;
    internal Timing GetTiming(Stage stage) => _timings[(int)stage];
    internal CacheCounts GetCacheCounts(Cache cache) => _caches[(int)cache];
    internal long GetThreatCount(ThreatCounter counter) => _threatCounts[(int)counter];

    internal BattleAiDecisionProbe(bool profilePaths = true)
    {
        ProfilePaths = profilePaths;
    }

    internal static Attachment Attach(BattleAiDecisionProbe probe) => new(probe);

    internal static Sample BeginDecision() => new(_active, Stage.DecisionWall);

    internal static Sample BeginThreatProjection() =>
        new(_active is { _decisionId: > 0, _inThreatProjection: false } ? _active : null, Stage.ThreatProjection);

    internal static void CountThreat(ThreatCounter counter)
    {
        if (_active is { _inThreatProjection: true } probe)
            probe._threatCounts[(int)counter]++;
    }

    internal static Sample BeginDistanceBand() =>
        new(_active is { ProfilePaths: true, _decisionId: > 0 } ? _active : null, Stage.DistanceBand);

    internal static Sample BeginStage(Stage stage) =>
        new(_active is { _queryDepth: > 0 } ? _active : null, stage);

    internal static void AddExpandedNodes(int count)
    {
        if (_active is { _queryDepth: > 0 } probe)
            probe.ExpandedNodes += count;
    }

    internal static void RecordCache(Cache cache, bool hit, long builtInDecision = 0)
    {
        if (_active is not { _queryDepth: > 0 } probe)
            return;

        ref CacheCounts counts = ref probe._caches[(int)cache];
        if (hit)
            counts.Hits++;
        else
            counts.Misses++;

        int bit = 1 << (int)cache;
        if (probe._decisionQueryCount != 1 || (probe._firstQuerySeenCaches & bit) != 0)
            return;

        probe._firstQuerySeenCaches |= bit;
        if (!hit)
            counts.FirstQueryMisses++;
        else if (builtInDecision > 0 && builtInDecision < probe._decisionId)
            counts.FirstQueryCrossStepHits++;
        else
            counts.FirstQueryOtherHits++;
    }

    internal readonly struct Attachment : IDisposable
    {
        private readonly BattleAiDecisionProbe _previous;

        internal Attachment(BattleAiDecisionProbe probe)
        {
            _previous = _active;
            _active = probe;
        }

        public void Dispose() => _active = _previous;
    }

    internal readonly struct Sample : IDisposable
    {
        private readonly BattleAiDecisionProbe _probe;
        private readonly Stage _stage;
        private readonly long _started;
        private readonly long _allocatedBefore;

        internal Sample(BattleAiDecisionProbe probe, Stage stage)
        {
            _probe = probe;
            _stage = stage;
            _started = 0;
            _allocatedBefore = 0;
            if (probe == null)
                return;

            if (stage == Stage.DecisionWall)
            {
                probe._decisionId = Interlocked.Increment(ref _nextDecisionId);
                probe._decisionQueryCount = 0;
                probe._firstQuerySeenCaches = 0;
                _allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            }
            else if (stage == Stage.ThreatProjection)
            {
                probe._inThreatProjection = true;
                _allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            }
            else if (stage == Stage.DistanceBand)
            {
                if (probe._queryDepth++ == 0)
                    probe._querySearched = false;
                if (++probe._decisionQueryCount == 1)
                    probe.DecisionsWithDistanceBandQuery++;
            }
            else if (stage == Stage.Search)
            {
                probe._querySearched = true;
            }
            _started = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (_probe == null)
                return;

            long elapsed = Stopwatch.GetTimestamp() - _started;
            if (_stage == Stage.DecisionWall)
            {
                _probe.AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - _allocatedBefore;
                _probe._decisionId = 0;
            }
            else if (_stage == Stage.ThreatProjection)
            {
                _probe.ThreatProjectionAllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - _allocatedBefore;
                _probe._inThreatProjection = false;
            }
            else if (_stage == Stage.DistanceBand)
            {
                if (--_probe._queryDepth == 0 && _probe._querySearched)
                    _probe.RecordTiming(Stage.DistanceBandWithSearch, elapsed);
            }
            _probe.RecordTiming(_stage, elapsed);
        }
    }

    private void RecordTiming(Stage stage, long elapsed)
    {
        ref Timing timing = ref _timings[(int)stage];
        timing.Count++;
        timing.Ticks += elapsed;
        timing.MaxTicks = Math.Max(timing.MaxTicks, elapsed);
    }
}
