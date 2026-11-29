using System;
using System.Diagnostics;
using System.Threading;

// Opt-in synchronous battle instrumentation. Samples are accumulated in-place
// so collecting stage timings does not allocate on each AI decision or path query.
internal sealed class BattleAiDecisionProbe
{
    internal enum Detail
    {
        DecisionWall,
        EnsureAiActionPlan,
        CreateSanitizedView,
        CreateAiContext,
        BindAiHelpers,
        ChooseCommand,
        IssueAiCommand,
        ThreatProjection,
        BuildScreeningContext,
        PreviewSkill,
        ValidateSkillAccess,
        DetachedUnitScope,
        UnitSkill,
        HitPreview,
        GroundSkill,
        PostPreviewAugments,
        ExpectedOutcome,
    }

    internal struct DetailMetric
    {
        internal long Calls;
        internal long TotalTicks;
        internal long SelfTicks;
        internal long TotalBytes;
        internal long SelfBytes;
        internal long ProjectionTicks;
        internal long ProjectionBytes;
        internal long Candidates;
        internal long Selected;
    }

    private struct ChildCosts
    {
        internal long Ticks;
        internal long Bytes;
    }

    private static readonly int ActionOffset = Enum.GetValues<Detail>().Length;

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
    private readonly DetailMetric[] _details;
    private readonly ChildCosts[] _detailStack;
    private int _detailDepth;
    private int _activeActionMetric = -1;

    internal long AllocatedBytes { get; private set; }
    internal long ThreatProjectionAllocatedBytes { get; private set; }
    internal long DecisionsWithDistanceBandQuery { get; private set; }
    internal long ExpandedNodes { get; private set; }
    internal bool ProfilePaths { get; }
    internal bool ProfileDetails => _details != null;

    internal static long CurrentDecisionId => _active?._decisionId ?? 0;
    internal Timing GetTiming(Stage stage) => _timings[(int)stage];
    internal CacheCounts GetCacheCounts(Cache cache) => _caches[(int)cache];
    internal long GetThreatCount(ThreatCounter counter) => _threatCounts[(int)counter];

    internal BattleAiDecisionProbe(bool profilePaths = true, bool profileDetails = false)
    {
        ProfilePaths = profilePaths;
        if (profileDetails)
        {
            _details = new DetailMetric[ActionOffset + Enum.GetValues<EnemyAiActionKind>().Length];
            _detailStack = new ChildCosts[32];
        }
    }

    internal DetailMetric GetDetail(Detail detail) => _details[(int)detail];
    internal DetailMetric GetAction(EnemyAiActionKind kind) => _details[ActionOffset + (int)kind];

    internal static DetailSample BeginDetail(Detail detail) =>
        _active is { ProfileDetails: true } probe
        && (probe._decisionId != 0 || detail == Detail.IssueAiCommand)
            ? new DetailSample(probe, (int)detail)
            : default;

    internal static DetailSample BeginAction(EnemyAiActionKind kind) =>
        _active is { _detailDepth: > 0 } probe
            ? new DetailSample(probe, ActionOffset + (int)kind)
            : default;

    internal static void RecordActionCandidate(EnemyAiActionKind kind)
    {
        if (_active is { _detailDepth: > 0 } probe)
            probe._details[ActionOffset + (int)kind].Candidates++;
    }

    internal static void RecordActionSelection(EnemyAiActionKind? kind)
    {
        if (kind is { } actionKind && _active is { _detailDepth: > 0 } probe)
            probe._details[ActionOffset + (int)actionKind].Selected++;
    }

    internal readonly struct DetailSample : IDisposable
    {
        private readonly BattleAiDecisionProbe _probe;
        private readonly int _metric;
        private readonly long _started;
        private readonly long _allocatedBefore;
        private readonly int _previousActionMetric;

        internal DetailSample(BattleAiDecisionProbe probe, int metric)
        {
            _probe = probe;
            _metric = metric;
            _previousActionMetric = probe._activeActionMetric;
            if (metric >= ActionOffset)
                probe._activeActionMetric = metric;
            probe._detailStack[probe._detailDepth++] = default;
            _allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            _started = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (_probe == null)
                return;

            long ticks = Stopwatch.GetTimestamp() - _started;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - _allocatedBefore;
            int depth = --_probe._detailDepth;
            ChildCosts children = _probe._detailStack[depth];
            ref DetailMetric metric = ref _probe._details[_metric];
            metric.Calls++;
            metric.TotalTicks += ticks;
            metric.SelfTicks += ticks - children.Ticks;
            metric.TotalBytes += bytes;
            metric.SelfBytes += bytes - children.Bytes;
            if (_metric == (int)Detail.ThreatProjection && _previousActionMetric >= 0)
            {
                ref DetailMetric action = ref _probe._details[_previousActionMetric];
                action.ProjectionTicks += ticks;
                action.ProjectionBytes += bytes;
            }
            _probe._activeActionMetric = _previousActionMetric;
            if (depth > 0)
            {
                _probe._detailStack[depth - 1].Ticks += ticks;
                _probe._detailStack[depth - 1].Bytes += bytes;
            }
        }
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
        private readonly DetailSample _detailSample;

        internal Sample(BattleAiDecisionProbe probe, Stage stage)
        {
            _probe = probe;
            _stage = stage;
            _started = 0;
            _allocatedBefore = 0;
            _detailSample = default;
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
                _detailSample = BeginDetail(Detail.ThreatProjection);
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
            _detailSample.Dispose();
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
