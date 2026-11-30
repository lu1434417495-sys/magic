"""Apply measurement-only post-threat probes to an isolated T1.6 benchmark checkout."""

from __future__ import annotations

import argparse
from pathlib import Path
import re


PROBE_SOURCE = r"""using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;

// Benchmark-only instrumentation applied in isolated checkouts.
internal sealed class BattleAiThreatProbe
{
    internal enum Stage
    {
        PostThreat, Eligibility, CurrentProjection, SameAnchor, MovedProjection,
        ScoreOutput, SuppressionKey, ProjectionBuild, HostileRoster, ProfileLookup,
        ProfileBuild, RoleEffects, UnguardedTarget, TimedMitigationCheck,
        TimedMitigationBuild, MitigationWeapon, EstimateProjection, CanonicalEstimate,
        SpatialReaction, WorkingSet, WorkingFork, BoardFork, DamagePacket, PacketOutput,
        SinglePath, ContinuationPackets, ContinuationMerge, SaveEstimate,
        SaveLethalBranches, ConversionGate, ConversionPreview, EquipmentFollowup,
    }

    internal enum Counter
    {
        Skipped, ProjectionHits, ProjectionMisses, ProfileHits, ProfileMisses,
        RejectedAtDistance, ExtraUnguardedEstimates,
    }

    internal struct Metric
    {
        internal long Calls, Ticks, SelfTicks, MaxTicks, Bytes, SelfBytes;

        internal void Add(long ticks, long bytes, in Frame children)
        {
            Calls++;
            Ticks += ticks;
            SelfTicks += Math.Max(ticks - children.Ticks, 0);
            MaxTicks = Math.Max(MaxTicks, ticks);
            Bytes += bytes;
            SelfBytes += Math.Max(bytes - children.Bytes, 0);
        }
    }

    internal struct Frame { internal long Ticks, Bytes; }

    private readonly Metric[] _metrics = new Metric[Enum.GetValues<Stage>().Length];
    private readonly long[] _counts = new long[Enum.GetValues<Counter>().Length];
    private readonly Frame[] _stack = new Frame[64];
    private readonly Dictionary<StringName, Metric> _skills = new(256);
    private int _depth;

    internal Metric GetMetric(Stage stage) => _metrics[(int)stage];
    internal long GetCount(Counter counter) => _counts[(int)counter];
    internal IReadOnlyDictionary<StringName, Metric> Skills => _skills;

    internal static Sample Begin(Stage stage, StringName skill = null)
    {
        BattleAiThreatProbe probe = BattleAiDecisionProbe.ActiveThreat;
        return probe != null && (stage == Stage.PostThreat || probe._depth > 0)
            ? new Sample(probe, stage, skill)
            : default;
    }

    internal static void Count(Counter counter)
    {
        if (BattleAiDecisionProbe.ActiveThreat is { _depth: > 0 } probe)
            probe._counts[(int)counter]++;
    }

    internal readonly struct Sample : IDisposable
    {
        private readonly BattleAiThreatProbe _probe;
        private readonly Stage _stage;
        private readonly StringName _skill;
        private readonly long _bytes, _ticks;

        internal Sample(BattleAiThreatProbe probe, Stage stage, StringName skill)
        {
            _probe = probe;
            _stage = stage;
            _skill = skill;
            probe._stack[probe._depth++] = default;
            _bytes = GC.GetAllocatedBytesForCurrentThread();
            _ticks = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (_probe == null)
                return;
            long ticks = Stopwatch.GetTimestamp() - _ticks;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - _bytes;
            int index = --_probe._depth;
            Frame children = _probe._stack[index];
            _probe._metrics[(int)_stage].Add(ticks, bytes, children);
            if (index > 0)
            {
                _probe._stack[index - 1].Ticks += ticks;
                _probe._stack[index - 1].Bytes += bytes;
            }
            if (_skill != null)
            {
                _probe._skills.TryGetValue(_skill, out Metric metric);
                metric.Add(ticks, bytes, children);
                _probe._skills[_skill] = metric;
            }
        }
    }
}

"""


def replace(path, old, new):
    text = path.read_text(encoding="utf-8")
    if text.count(old) != 1:
        raise ValueError(f"{path}: expected one anchor for {old[:105]!r}")
    path.write_text(text.replace(old, new), encoding="utf-8")


def insert_method(path, name, stage, skill=False, signature=""):
    text = path.read_text(encoding="utf-8")
    pattern = rf"(^    (?:private|internal) [^\r\n]*\b{name}\([^\{{]*?{signature}[^\{{]*?\)\s*\n    \{{)"
    code = f"\n        using var threatSample = BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.{stage}"
    code += ", skillId);" if skill else ");"
    text, count = re.subn(pattern, lambda match: match[0] + code, text, flags=re.MULTILINE)
    if count != 1:
        raise ValueError(f"{path}: {name} matched {count} methods")
    path.write_text(text, encoding="utf-8")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("project", type=Path)
    parser.add_argument("--detail-only", action="store_true")
    parser.add_argument("--seeded-large", action="store_true")
    parser.add_argument("--deep-prefix", action="store_true")
    args = parser.parse_args()
    if args.deep_prefix and not args.seeded_large:
        parser.error("--deep-prefix requires --seeded-large")
    if args.detail_only:
        extend(args.project, args.seeded_large)
        return
    root = args.project / "scripts" / "systems" / "battle"
    ai, rules = root / "ai", root / "rules"
    benchmarks = args.project / "tests" / "battle_runtime" / "benchmarks"
    probes = root / "runtime" / "queries"

    path = probes / "BattleAiThreatProbe.cs"
    if path.exists():
        raise SystemExit(f"Probe already installed: {path}")
    path.write_text(PROBE_SOURCE, encoding="utf-8")
    replace(probes / "BattleAiDecisionProbe.cs",
        "    internal bool ProfilePaths { get; }",
        """    internal bool ProfilePaths { get; }
    internal BattleAiThreatProbe Threat { get; } = new();
    internal static BattleAiThreatProbe ActiveThreat =>
        _active is { _decisionId: > 0 } probe ? probe.Threat : null;""")
    replace(benchmarks / "AiBenchmarkDecisionEvidence.cs",
        '            ["decision_allocated_bytes"] = probe.AllocatedBytes,',
        """            ["decision_allocated_bytes"] = probe.AllocatedBytes,
            ["threat_projection"] = DescribeThreat(probe.Threat),""")
    replace(benchmarks / "AiBenchmarkDecisionEvidence.cs",
        "    private static GDictionary ToTiming(",
        """    private static GDictionary DescribeThreat(BattleAiThreatProbe probe)
    {
        var stages = new GDictionary();
        foreach (BattleAiThreatProbe.Stage stage in Enum.GetValues<BattleAiThreatProbe.Stage>())
            stages[stage.ToString()] = ToThreatMetric(probe.GetMetric(stage));
        var counts = new GDictionary();
        foreach (BattleAiThreatProbe.Counter counter in Enum.GetValues<BattleAiThreatProbe.Counter>())
            counts[counter.ToString()] = probe.GetCount(counter);
        var skills = new GDictionary();
        foreach (var pair in probe.Skills)
            skills[pair.Key.ToString()] = ToThreatMetric(pair.Value);
        return new GDictionary { ["stages"] = stages, ["counts"] = counts, ["damage_by_skill"] = skills };
    }

    private static GDictionary ToThreatMetric(BattleAiThreatProbe.Metric metric) =>
        new()
        {
            ["calls"] = metric.Calls,
            ["total_usec"] = metric.Ticks * (1_000_000.0 / Stopwatch.Frequency),
            ["self_usec"] = metric.SelfTicks * (1_000_000.0 / Stopwatch.Frequency),
            ["max_usec"] = metric.MaxTicks * (1_000_000.0 / Stopwatch.Frequency),
            ["total_bytes"] = metric.Bytes,
            ["self_bytes"] = metric.SelfBytes,
        };

    private static GDictionary ToTiming(""")
    position = ai / "BattleAiScoreService.Position.cs"
    insert_method(position, "PopulatePostActionThreatProjection", "PostThreat")
    replace(position,
        """        if (!ShouldPopulateSurvivalProjection(scoreInput, context))
        {
            return;
        }""",
        """        bool shouldProject;
        using (BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.Eligibility))
            shouldProject = ShouldPopulateSurvivalProjection(scoreInput, context);
        if (!shouldProject)
        {
            BattleAiThreatProbe.Count(BattleAiThreatProbe.Counter.Skipped);
            return;
        }""")
    replace(position,
        "        scoreInput.has_post_action_threat_projection = true;",
        """        using var projectionOutput = BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.ScoreOutput);
        scoreInput.has_post_action_threat_projection = true;""")

    projection = ai / "BattleAiScoreService.Projection.cs"
    for method, stage in {
        "GetCurrentActorThreatProjection": "CurrentProjection",
        "SubtractSuppressedThreatsFromProjection": "SameAnchor",
        "GetHostileThreatUnitsForActor": "HostileRoster",
        "GetUnitThreatProfile": "ProfileLookup",
        "BuildUnitThreatProfile": "ProfileBuild",
        "BuildProjectionSuppressionSignature": "SuppressionKey",
    }.items():
        insert_method(projection, method, stage)
    replace(projection,
        """        return CollectActorThreatProjection(
            context,
            projectedCoord,
            suppressedThreatIds
        );""",
        """        using var moved = BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.MovedProjection);
        return CollectActorThreatProjection(
            context,
            projectedCoord,
            suppressedThreatIds
        );""")
    replace(projection,
        """            return cachedProjection;
        }
        var projection = new ThreatProjection();""",
        """            BattleAiThreatProbe.Count(BattleAiThreatProbe.Counter.ProjectionHits);
            return cachedProjection;
        }
        BattleAiThreatProbe.Count(BattleAiThreatProbe.Counter.ProjectionMisses);
        using var rebuild = BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.ProjectionBuild);
        var projection = new ThreatProjection();""")
    replace(projection,
        """            return cachedProfile;
        }
        ThreatProfile profile = BuildUnitThreatProfile""",
        """            BattleAiThreatProbe.Count(BattleAiThreatProbe.Counter.ProfileHits);
            return cachedProfile;
        }
        BattleAiThreatProbe.Count(BattleAiThreatProbe.Counter.ProfileMisses);
        ThreatProfile profile = BuildUnitThreatProfile""")
    replace(projection,
        """            int distanceToActor = DistanceFromAnchorToUnitCached(context, actorCoord, threatUnit);
            if (distanceToActor < 0 || distanceToActor > threatProfile.Range)
            {
                continue;
            }""",
        """            int distanceToActor = DistanceFromAnchorToUnitCached(context, actorCoord, threatUnit);
            if (distanceToActor < 0 || distanceToActor > threatProfile.Range)
            {
                BattleAiThreatProbe.Count(BattleAiThreatProbe.Counter.RejectedAtDistance);
                continue;
            }""")
    replace(projection,
        "            DamageEstimateResult unguardedDamageEstimate =",
        """            if (!ReferenceEquals(unguardedDefender, targetDefender))
                BattleAiThreatProbe.Count(BattleAiThreatProbe.Counter.ExtraUnguardedEstimates);
            DamageEstimateResult unguardedDamageEstimate =""")
    insert_method(position, "CollectRoleThreatEffectDefinitions", "RoleEffects")
    guard = ai / "BattleAiScoreService.Guard.cs"
    for method, stage in {
        "BuildUnguardedThreatProjectionTarget": "UnguardedTarget",
        "ApplyTimedPhysicalMitigationProjection": "TimedMitigationCheck",
        "BuildTimedMitigationThreatProjection": "TimedMitigationBuild",
        "PopulateGuardAwareWeaponThreat": "MitigationWeapon",
    }.items():
        insert_method(guard, method, stage)
    insert_method(ai / "BattleAiScoreService.Scoring.cs", "EstimateDamageForTargetResult", "EstimateProjection")

    calculator = rules / "BattleSkillExpectedOutcomeCalculator.TargetMetrics.cs"
    insert_method(calculator, "EstimateDamageForTargetWithResolver", "CanonicalEstimate", skill=True)
    insert_method(calculator, "NormalizeDamageScorePreview", "PacketOutput")
    insert_method(rules / "BattleDamageResolver.SpatialReactions.cs",
        "TryResolveIncomingAttackSpatialReactionPreview", "SpatialReaction", signature="SkillDefinition skill")
    insert_method(rules / "BattleDamageResolver.cs", "PreviewDamageScoreOnWorkingSetTyped", "DamagePacket")
    working = rules / "BattleDamagePreviewResult.cs"
    insert_method(working, "CreateDetached", "WorkingSet")
    insert_method(working, "Fork", "WorkingFork")
    insert_method(working, "ReplaceContinuationBranches", "ContinuationMerge")
    insert_method(rules / "BattleDetachedPreviewState.cs", "Fork", "BoardFork")
    preview = rules / "BattleDamageResolver.Preview.cs"
    for method, stage in {
        "ResolveDamagePreviewCoreSinglePathResolved": "SinglePath",
        "ResolveDamagePreviewCoreAcrossContinuationBranches": "ContinuationPackets",
        "BuildSaveBranchLethalEstimate": "SaveLethalBranches",
        "BuildDamagePreviewSaveEstimate": "SaveEstimate",
    }.items():
        insert_method(preview, method, stage)
    conversion = rules / "BattleDamageResolver.IncomingConversionPreview.cs"
    for method, stage in {
        "ResolveIncomingConversionGateBranches": "ConversionGate",
        "ResolveIncomingConversionPreview": "ConversionPreview",
    }.items():
        insert_method(conversion, method, stage)
    insert_method(rules / "BattleDamageResolver.Charges.cs", "MergeEquipmentFollowupPreview", "EquipmentFollowup")

    extend(args.project, args.seeded_large)
    seed_benchmarks(args.project, args.seeded_large)
    if args.deep_prefix:
        deep_prefix(args.project)


def extend(project, seeded_large):
    rules = project / "scripts" / "systems" / "battle" / "rules"
    probe = project / "scripts" / "systems" / "battle" / "runtime" / "queries" / "BattleAiThreatProbe.cs"
    replace(probe, "        SaveLethalBranches, ConversionGate, ConversionPreview, EquipmentFollowup,",
        """        SaveLethalBranches, ConversionGate, ConversionPreview, EquipmentFollowup,
        SignatureScope, BranchSignature, NestedEquipmentFollowup, SaveOutcome, ApplyDamage,""")
    preview = rules / "BattleDamagePreviewResult.cs"
    insert_method(preview, "BuildScope", "SignatureScope")
    insert_method(preview, "Build", "BranchSignature", signature="SignatureScope scope")
    insert_method(rules / "BattleDamageResolver.ChargesPreview.cs",
        "ResolveEquipmentFollowupPreviewBranches", "NestedEquipmentFollowup")
    insert_method(rules / "BattleDamageResolver.Preview.cs", "AddSavePreviewOutcome", "SaveOutcome")
    insert_method(rules / "BattleDamageResolver.cs",
        "ApplyDamageToTargetResult", "ApplyDamage", signature="DamageApplicationInput damageInput,")
    if seeded_large:
        benchmark = project / "tests" / "battle_runtime" / "benchmarks" / "run_battle_ai_large_scale_50x50_benchmark.cs"
        replace(benchmark,
            "            using var probeAttachment = BattleAiDecisionProbe.Attach(probe);",
            """            GD.Seed(16810UL + (ulong)runIndex);
            using var probeAttachment = BattleAiDecisionProbe.Attach(probe);""")
        replace(benchmark,
            '        doc["fixture_version"] = FixtureVersion;',
            """        doc["fixture_version"] = FixtureVersion;
        doc["seed_policy"] = "Godot global seed 16810 + zero-based measured run index";""")



def seed_benchmarks(project, seeded_large):
    benchmarks = project / "tests" / "battle_runtime" / "benchmarks"
    baseline = benchmarks / "run_battle_ai_performance_baseline.cs"
    replace(baseline,
        """            if (_decisionAllocationOnly)
                GD.Seed(AllocationSeedBase + (ulong)runIndex);""",
        """            if (_decisionAllocationOnly)
            {
                GD.Seed(AllocationSeedBase + (ulong)runIndex);
                TrueRandomSeedService.ConfigureDeterministicForTests((long)AllocationSeedBase + runIndex);
            }""")
    replace(baseline, "Godot global seed {AllocationSeedBase} + zero-based run index",
        "Godot + TrueRandomSeedService seed {AllocationSeedBase} + zero-based run index")
    replace(baseline,
        '            RequestTestExit(_test.Finish("AI performance baseline", exitCode));',
        """            if (_decisionAllocationOnly)
                TrueRandomSeedService.ClearDeterministicForTests();
            RequestTestExit(_test.Finish("AI performance baseline", exitCode));""")
    if seeded_large:
        large = benchmarks / "run_battle_ai_large_scale_50x50_benchmark.cs"
        replace(large, "            GD.Seed(16810UL + (ulong)runIndex);",
            """            GD.Seed(16810UL + (ulong)runIndex);
            TrueRandomSeedService.ConfigureDeterministicForTests(16810L + runIndex);""")
        replace(large, "Godot global seed 16810 + zero-based measured run index",
            "Godot + TrueRandomSeedService seed 16810 + zero-based measured run index")
        replace(large,
            '            RequestTestExit(_test.Finish("AI large-scale 50x50 benchmark", exitCode));',
            """            TrueRandomSeedService.ClearDeterministicForTests();
            RequestTestExit(_test.Finish("AI large-scale 50x50 benchmark", exitCode));""")



def deep_prefix(project):
    rules = project / "scripts" / "systems" / "battle" / "rules"
    probe = project / "scripts" / "systems" / "battle" / "runtime" / "queries" / "BattleAiThreatProbe.cs"
    replace(probe, "        SignatureScope, BranchSignature, NestedEquipmentFollowup, SaveOutcome, ApplyDamage,",
        """        SignatureScope, BranchSignature, NestedEquipmentFollowup, SaveOutcome, ApplyDamage,
        PrepareAttackContext, PrepareRootHooks, PrepareDamageHooks, BaseDamageOutcome,
        OpenDefensePacket, CompleteDefensePacket, FindRedirect, FindGuard, ReserveSpellAbsorption,
        PracticeIncoming, PracticeFinalize, FinalizedDamageReactions, FatalPreview,""")
    preview = rules / "BattleDamageResolver.Preview.cs"
    text = preview.read_text(encoding="utf-8")
    start = text.index("        BattleAttackActionContext previewAction =")
    end = text.index("        _equipmentDamageHooks.OnPreparePreviewRoot(", start)
    setup = text[start:end].replace("BattleAttackActionContext previewAction =", "previewAction =", 1)
    text = (text[:start]
        + "        BattleAttackActionContext previewAction;\n"
        + "        using (BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.PrepareAttackContext))\n"
        + "        {\n"
        + "".join("    " + line if line.strip() else line for line in setup.splitlines(keepends=True))
        + "        }\n" + text[end:])
    preview.write_text(text, encoding="utf-8")
    replace(preview, "        _equipmentDamageHooks.OnPreparePreviewRoot(",
        """        using (BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.PrepareRootHooks))
            _equipmentDamageHooks.OnPreparePreviewRoot(""")
    replace(preview, "        previewContextFlags = _equipmentDamageHooks.OnPrepareDamageContext(",
        """        using (BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.PrepareDamageHooks))
            previewContextFlags = _equipmentDamageHooks.OnPrepareDamageContext(""")
    insert_method(rules / "BattleDamageResolver.DamageOutcome.cs", "ResolveDamageOutcome",
        "BaseDamageOutcome", signature="extraEquipmentBonusRolls")
    defense = rules / "BattleDamageResolver.DefensePacket.cs"
    for method, stage in {
        "BeginDefensePacket": "OpenDefensePacket",
        "CompleteDefensePacket": "CompleteDefensePacket",
        "FindRedirect": "FindRedirect",
    }.items():
        insert_method(defense, method, stage)
    replace(defense,
        """        BattlePreShieldSpellAbsorptionReservation spellAbsorption =
            _equipmentSpellAbsorptionPort?.TryReserveSpellAbsorption(absorptionContext);""",
        """        BattlePreShieldSpellAbsorptionReservation spellAbsorption;
        using (BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.ReserveSpellAbsorption))
            spellAbsorption = _equipmentSpellAbsorptionPort?.TryReserveSpellAbsorption(absorptionContext);""")
    insert_method(rules / "BattleEquipmentCommandSupportRules.cs", "TryFindGuard", "FindGuard")
    practice = rules / "BattleDamageResolver.Practice.cs"
    insert_method(practice, "ApplyPracticeIncomingDamageRules", "PracticeIncoming")
    insert_method(practice, "ResolveFinalizedPracticeDamage", "PracticeFinalize")
    resolver = rules / "BattleDamageResolver.cs"
    insert_method(resolver, "ResolveFinalizedEquipmentDamageReactions", "FinalizedDamageReactions")
    replace(resolver,
        """                            if (damageContext?.IsPreview == true)
                            {
                                BattleFatalInterceptPreviewResult preview =""",
        """                            if (damageContext?.IsPreview == true)
                            {
                                using var threatFatal = BattleAiThreatProbe.Begin(BattleAiThreatProbe.Stage.FatalPreview);
                                BattleFatalInterceptPreviewResult preview =""")
    runner = project / "tests" / "battle_runtime" / "benchmarks" / "run_battle_ai_large_scale_50x50_benchmark.cs"
    replace(runner,
        "        if (aggregate.RegularChooseStats.CallCount <= 0 || aggregate.ComplexChooseStats.CallCount <= 0)",
        """        // This diagnostic labels and reports a seeded prefix even when it only covers one unit tier.
        if (aggregate.RegularChooseStats.CallCount + aggregate.ComplexChooseStats.CallCount <= 0)""")
    replace(runner, '        doc["fixture_version"] = FixtureVersion;',
        """        doc["fixture_version"] = FixtureVersion;
        doc["threat_profile_seeded_prefix"] = true;""")


if __name__ == "__main__":
    main()

