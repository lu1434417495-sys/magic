"""Install identical preview measurement spans in isolated Godot benchmark copies."""

from __future__ import annotations

import argparse
from pathlib import Path


PROBE_SOURCE = """using System;
using System.Diagnostics;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal sealed class BattleAiPreviewComparisonProbe
{
    internal enum Stage { PreviewSkill, BoardFork, BranchSignature }

    internal struct Metric
    {
        internal long Calls, Ticks, MaxTicks, Bytes;

        internal void Record(long ticks, long bytes)
        {
            Calls++;
            Ticks += ticks;
            MaxTicks = Math.Max(MaxTicks, ticks);
            Bytes += bytes;
        }

        internal readonly GDictionary Describe() => new()
        {
            ["call_count"] = Calls,
            ["total_usec"] = Ticks * (1_000_000.0 / Stopwatch.Frequency),
            ["max_usec"] = MaxTicks * (1_000_000.0 / Stopwatch.Frequency),
            ["total_bytes"] = Bytes,
        };
    }

    private const int OverflowBucket = 512;
    private readonly Metric[] _all = new Metric[3];
    private readonly Metric[] _insideSkill = new Metric[3];
    private readonly long[] _forkInputOwned = new long[OverflowBucket + 1];
    private readonly long[] _forkResultOwned = new long[OverflowBucket + 1];
    private readonly long[] _signatureOwned = new long[OverflowBucket + 1];
    private readonly long[] _signatureSerialized = new long[OverflowBucket + 1];
    private long _forkBackedSamples;
    private long _signatureRootDeltaSamples;
    private int _skillDepth;

    internal static Sample Begin(Stage stage) =>
        new(BattleAiDecisionProbe.ActivePreviewComparison, stage);

    internal GDictionary Describe() => new()
    {
        ["preview:skill"] = _all[(int)Stage.PreviewSkill].Describe(),
        ["BoardFork"] = _all[(int)Stage.BoardFork].Describe(),
        ["BranchSignature"] = _all[(int)Stage.BranchSignature].Describe(),
        ["board_fork_inside_preview_skill"] = _insideSkill[(int)Stage.BoardFork].Describe(),
        ["branch_signature_inside_preview_skill"] = _insideSkill[(int)Stage.BranchSignature].Describe(),
        ["fork_backed_samples"] = _forkBackedSamples,
        ["fork_input_owned_counts"] = Histogram(_forkInputOwned),
        ["fork_result_owned_counts"] = Histogram(_forkResultOwned),
        ["signature_owned_counts"] = Histogram(_signatureOwned),
        ["signature_serialized_counts"] = Histogram(_signatureSerialized),
        ["signature_shared_root_delta_samples"] = _signatureRootDeltaSamples,
    };

    private static GDictionary Histogram(long[] samples)
    {
        var result = new GDictionary();
        for (int count = 0; count < samples.Length; count++)
        {
            if (samples[count] > 0)
                result[count == OverflowBucket ? $"≥{count}" : count.ToString()] = samples[count];
        }
        return result;
    }

    internal readonly struct Sample : IDisposable
    {
        private readonly BattleAiPreviewComparisonProbe _probe;
        private readonly Stage _stage;
        private readonly bool _insideSkill;
        private readonly long _started, _bytesBefore;

        internal Sample(BattleAiPreviewComparisonProbe probe, Stage stage)
        {
            _probe = probe;
            _stage = stage;
            if (probe == null)
                return;
            _insideSkill = probe._skillDepth > 0;
            if (stage == Stage.PreviewSkill)
                probe._skillDepth++;
            _bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            _started = Stopwatch.GetTimestamp();
        }

        internal void RecordFork(BattleState input, BattleState output)
        {
            if (_probe == null || input?.HasPreviewBacking != true)
                return;
            _probe._forkBackedSamples++;
            _probe._forkInputOwned[Math.Min(input.OwnedUnitOverlayCount, OverflowBucket)]++;
            _probe._forkResultOwned[Math.Min(output.OwnedUnitOverlayCount, OverflowBucket)]++;
        }

        internal void RecordSignature(int owned, int serialized, bool sharedRootDelta)
        {
            if (_probe == null)
                return;
            if (sharedRootDelta)
                _probe._signatureRootDeltaSamples++;
            _probe._signatureOwned[Math.Min(owned, OverflowBucket)]++;
            _probe._signatureSerialized[Math.Min(serialized, OverflowBucket)]++;
        }

        public void Dispose()
        {
            if (_probe == null)
                return;
            long ticks = Stopwatch.GetTimestamp() - _started;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - _bytesBefore;
            if (_stage == Stage.PreviewSkill)
            {
                _probe._skillDepth--;
                if (_insideSkill)
                    return;
            }
            _probe._all[(int)_stage].Record(ticks, bytes);
            if (_insideSkill)
                _probe._insideSkill[(int)_stage].Record(ticks, bytes);
        }
    }
}
"""


def replace(path: Path, old: str, new: str) -> None:
    content = path.read_text(encoding="utf-8-sig")
    hits = content.count(old)
    if hits != 1:
        raise ValueError(f"{path}: expected one anchor, found {hits}: {old[:100]}")
    path.write_text(content.replace(old, new), encoding="utf-8", newline="\n")


def install(project: Path) -> None:
    battle = project / "scripts" / "systems" / "battle"
    rules = battle / "rules"
    probes = battle / "runtime" / "queries"
    bench = project / "tests" / "battle_runtime" / "benchmarks"
    with (probes / "BattleAiPreviewComparisonProbe.cs").open("x", encoding="utf-8", newline="\n") as file:
        file.write(PROBE_SOURCE)
    replace(probes / "BattleAiDecisionProbe.cs", "    internal bool ProfilePaths { get; }", """    internal bool ProfilePaths { get; }
    internal BattleAiPreviewComparisonProbe PreviewComparison { get; } = new();
    internal static BattleAiPreviewComparisonProbe ActivePreviewComparison =>
        _active is { _decisionId: > 0 } probe ? probe.PreviewComparison : null;""")
    replace(bench / "AiBenchmarkDecisionEvidence.cs",
        '            ["decision_allocated_bytes"] = probe.AllocatedBytes,',
        """            ["decision_allocated_bytes"] = probe.AllocatedBytes,
            ["preview_comparison"] = probe.PreviewComparison.Describe(),""")
    replace(battle / "runtime" / "preview" / "BattleCommandPreviewService.cs",
        '        using BattleAiTraceSpan trace = new("preview:skill");',
        """        using var comparisonSample = BattleAiPreviewComparisonProbe.Begin(
            BattleAiPreviewComparisonProbe.Stage.PreviewSkill);
        using BattleAiTraceSpan trace = new("preview:skill");""")
    fork = rules / "BattleDetachedPreviewState.cs"
    replace(fork, """        if (sourcePreviewState == null || !sourcePreviewState.HasPreviewBacking)
            return Create(sourcePreviewState, requiredUnits);""",
        """        using var comparisonSample = BattleAiPreviewComparisonProbe.Begin(
            BattleAiPreviewComparisonProbe.Stage.BoardFork);
        if (sourcePreviewState == null || !sourcePreviewState.HasPreviewBacking)
            return Create(sourcePreviewState, requiredUnits);""")
    replace(fork, "        forked.CopyGeometryRevisionsForPreviewFrom(sourcePreviewState);",
        """        forked.CopyGeometryRevisionsForPreviewFrom(sourcePreviewState);
        comparisonSample.RecordFork(sourcePreviewState, forked);""")
    sig = rules / "BattleDamagePreviewResult.cs"
    replace(sig, """        var builder = new StringBuilder(512);
        BattleState state = branch?.BattleState;""",
        """        using var comparisonSample = BattleAiPreviewComparisonProbe.Begin(
            BattleAiPreviewComparisonProbe.Stage.BranchSignature);
        var builder = new StringBuilder(512);
        BattleState state = branch?.BattleState;""")
    replace(sig, "        foreach (StringName unitId in unitIds)\n        {",
        "        int serializedUnits = 0;\n        foreach (StringName unitId in unitIds)\n        {")
    replace(sig, "            BattlePreviewCopyDiagnostics.RecordSignatureUnitSerialized();",
        """            serializedUnits++;
            BattlePreviewCopyDiagnostics.RecordSignatureUnitSerialized();""")
    replace(sig, "        if (scope != null && scope.CellCoords.Count > 0)",
        """        comparisonSample.RecordSignature(
            state.OwnedUnitOverlayCount, serializedUnits, scope?.UseSharedRootDelta == true);

        if (scope != null && scope.CellCoords.Count > 0)""")

    baseline = bench / "run_battle_ai_performance_baseline.cs"
    replace(baseline, """            if (_decisionAllocationOnly)
                GD.Seed(AllocationSeedBase + (ulong)runIndex);""",
        """            if (_decisionAllocationOnly)
            {
                GD.Seed(AllocationSeedBase + (ulong)runIndex);
                TrueRandomSeedService.ConfigureDeterministicForTests((long)AllocationSeedBase + runIndex);
            }""")
    replace(baseline, "Godot global seed {AllocationSeedBase} + zero-based run index",
        "Godot + TrueRandomSeedService seed {AllocationSeedBase} + zero-based run index")
    replace(baseline, '            RequestTestExit(_test.Finish("AI performance baseline", exitCode));',
        """            TrueRandomSeedService.ClearDeterministicForTests();
            RequestTestExit(_test.Finish("AI performance baseline", exitCode));""")

    large = bench / "run_battle_ai_large_scale_50x50_benchmark.cs"
    replace(large, "            using var probeAttachment = BattleAiDecisionProbe.Attach(probe);",
        """            GD.Seed(16810UL + (ulong)runIndex);
            TrueRandomSeedService.ConfigureDeterministicForTests(16810L + runIndex);
            using var probeAttachment = BattleAiDecisionProbe.Attach(probe);""")
    replace(large, '            RequestTestExit(_test.Finish("AI large-scale 50x50 benchmark", exitCode));',
        """            TrueRandomSeedService.ClearDeterministicForTests();
            RequestTestExit(_test.Finish("AI large-scale 50x50 benchmark", exitCode));""")
    replace(large, '        doc["fixture_version"] = FixtureVersion;',
        """        doc["fixture_version"] = FixtureVersion;
        doc["seed_policy"] = "Godot + TrueRandomSeedService seed 16810 + zero-based measured run index";
        doc["preview_comparison_seeded_prefix"] = maxAiTurns <= 12;""")
    replace(large,
        "        if (aggregate.RegularChooseStats.CallCount <= 0 || aggregate.ComplexChooseStats.CallCount <= 0)",
        """        bool emptyTier = aggregate.RegularChooseStats.CallCount <= 0 || aggregate.ComplexChooseStats.CallCount <= 0;
        if (aggregate.RegularChooseStats.CallCount + aggregate.ComplexChooseStats.CallCount == 0
            || (maxAiTurns > 12 && emptyTier))""")
    replace(large, '                        aiDecisions++;\n                        if (activeTier == UnitTier.Complex)',
        """                        aiDecisions++;
                        if (aiDecisions % 3 == 0)
                            ConsoleProcessOutput.WriteStandard($"[AiLargeBench] progress decisions={aiDecisions}/{maxAiTurns}");
                        if (activeTier == UnitTier.Complex)""")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("isolated_project", type=Path)
    args = parser.parse_args()
    project = args.isolated_project.resolve(strict=True)
    source_project = Path(__file__).resolve().parents[4]
    if project == source_project:
        parser.error("instrument an isolated project copy")
    install(project)
