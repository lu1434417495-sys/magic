using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Godot;
using GDictionary = Godot.Collections.Dictionary;
using AiProbe = BattleAiDecisionProbe;

internal static class AiBenchmarkDecisionEvidence
{
    internal const string FullMode = "decision_and_distance_band";
    internal const string AllocationMode = "decision_allocation_only";

    internal static GDictionary DescribeAssembly(string probeMode)
    {
        Assembly assembly = typeof(BattleRuntimeModule).Assembly;
        string path = assembly.Location;
        if (string.IsNullOrEmpty(path))
        {
            // Godot's stream loader sets the application base directory to the project assembly directory.
            path = Path.Combine(AppContext.BaseDirectory, assembly.GetName().Name + ".dll");
        }
        using FileStream dll = File.OpenRead(path);
        Guid moduleId = assembly.ManifestModule.ModuleVersionId;
        using (var pe = new PEReader(dll, PEStreamOptions.LeaveOpen))
        {
            MetadataReader metadata = pe.GetMetadataReader();
            if (metadata.GetGuid(metadata.GetModuleDefinition().Mvid) != moduleId)
                throw new InvalidOperationException($"Loaded benchmark assembly does not match {path}.");
        }
        dll.Position = 0;
        return new GDictionary
        {
            ["assembly_path"] = path,
            ["assembly_sha256"] = Convert.ToHexString(SHA256.HashData(dll)).ToLowerInvariant(),
            ["assembly_mvid"] = moduleId.ToString(),
            ["configuration"] = assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration ?? "",
            ["runtime"] = RuntimeInformation.FrameworkDescription,
            ["os"] = RuntimeInformation.OSDescription,
            ["architecture"] = RuntimeInformation.ProcessArchitecture.ToString(),
            ["processor_count"] = System.Environment.ProcessorCount,
            ["probe_schema"] = 1,
            ["probe_mode"] = probeMode,
#if MAGIC_AI_MUTATION_DIAGNOSTICS
            ["mutation_diagnostics"] = true,
#else
            ["mutation_diagnostics"] = false,
#endif
#if MAGIC_PREVIEW_BORROW_DIAGNOSTICS
            ["preview_borrow_diagnostics"] = true,
#else
            ["preview_borrow_diagnostics"] = false,
#endif
#if MAGIC_PREVIEW_COPY_DIAGNOSTICS
            ["preview_copy_diagnostics"] = true,
#else
            ["preview_copy_diagnostics"] = false,
#endif
        };
    }

    internal static GDictionary DescribeSamples(AiProbe probe)
    {
        var timings = new GDictionary
        {
            ["decision_wall"] = ToTiming(probe.GetTiming(AiProbe.Stage.DecisionWall)),
        };
        var result = new GDictionary
        {
            ["timings"] = timings,
            ["decision_allocated_bytes"] = probe.AllocatedBytes,
        };
        GDictionary projection = ToTiming(probe.GetTiming(AiProbe.Stage.ThreatProjection));
        projection["allocated_bytes"] = probe.ThreatProjectionAllocatedBytes;
        projection["range_rejects"] = probe.GetThreatCount(AiProbe.ThreatCounter.RangeRejects);
        projection["profile_builds"] = probe.GetThreatCount(AiProbe.ThreatCounter.ProfileBuilds);
        projection["budget_estimates"] = probe.GetThreatCount(AiProbe.ThreatCounter.BudgetEstimates);
        projection["guard_estimates"] = probe.GetThreatCount(AiProbe.ThreatCounter.GuardEstimates);
        projection["skill_range_skips"] = probe.GetThreatCount(AiProbe.ThreatCounter.SkillRangeSkips);
        projection["non_damage_skips"] = probe.GetThreatCount(AiProbe.ThreatCounter.NonDamageSkips);
        projection["fast_budget_estimates"] = probe.GetThreatCount(AiProbe.ThreatCounter.FastBudgetEstimates);
        result["threat_projection"] = projection;
        if (probe.ProfileDetails)
        {
            var stages = new GDictionary();
            foreach (AiProbe.Detail stage in Enum.GetValues<AiProbe.Detail>())
                stages[System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(stage.ToString())] =
                    ToDetail(probe.GetDetail(stage));
            var actions = new GDictionary();
            foreach (EnemyAiActionKind kind in Enum.GetValues<EnemyAiActionKind>())
            {
                AiProbe.DetailMetric metric = probe.GetAction(kind);
                GDictionary action = ToDetail(metric);
                action["candidates"] = metric.Candidates;
                action["selected"] = metric.Selected;
                action["projection_usec"] = metric.ProjectionTicks * (1_000_000.0 / Stopwatch.Frequency);
                action["projection_bytes"] = metric.ProjectionBytes;
                actions[kind.ToString()] = action;
            }
            result["detail_stages"] = stages;
            result["action_buckets"] = actions;
        }
        if (!probe.ProfilePaths)
            return result;

        timings["distance_band"] = ToTiming(probe.GetTiming(AiProbe.Stage.DistanceBand));
        timings["distance_band_with_search"] = ToTiming(probe.GetTiming(AiProbe.Stage.DistanceBandWithSearch));
        timings["move_cost_signature"] = ToTiming(probe.GetTiming(AiProbe.Stage.MoveCostSignature));
        timings["actor_grid_bake"] = ToTiming(probe.GetTiming(AiProbe.Stage.ActorGridBake));
        timings["topology_lookup"] = ToTiming(probe.GetTiming(AiProbe.Stage.TopologyLookup));
        timings["distance_field_lookup"] = ToTiming(probe.GetTiming(AiProbe.Stage.DistanceFieldLookup));
        timings["enumerate_goals"] = ToTiming(probe.GetTiming(AiProbe.Stage.EnumerateGoals));
        timings["search"] = ToTiming(probe.GetTiming(AiProbe.Stage.Search));
        timings["sort_goals"] = ToTiming(probe.GetTiming(AiProbe.Stage.SortGoals));
        timings["sort_candidates"] = ToTiming(probe.GetTiming(AiProbe.Stage.Sort));
        timings["materialize"] = ToTiming(probe.GetTiming(AiProbe.Stage.Materialize));
        result["settled_search_nodes"] = probe.ExpandedNodes;
        result["decisions_with_distance_band_query"] = probe.DecisionsWithDistanceBandQuery;
        result["caches"] = new GDictionary
        {
            ["topology"] = ToCacheCounts(probe.GetCacheCounts(AiProbe.Cache.Topology)),
            ["distance_field"] = ToCacheCounts(probe.GetCacheCounts(AiProbe.Cache.DistanceField)),
            ["path_result"] = ToCacheCounts(probe.GetCacheCounts(AiProbe.Cache.PathResult)),
        };
        return result;
    }

    private static GDictionary ToTiming(AiProbe.Timing timing) =>
        new()
        {
            ["call_count"] = timing.Count,
            ["total_usec"] = timing.Ticks * (1_000_000.0 / Stopwatch.Frequency),
            ["max_usec"] = timing.MaxTicks * (1_000_000.0 / Stopwatch.Frequency),
        };

    private static GDictionary ToDetail(AiProbe.DetailMetric metric) =>
        new()
        {
            ["calls"] = metric.Calls,
            ["total_usec"] = metric.TotalTicks * (1_000_000.0 / Stopwatch.Frequency),
            ["self_usec"] = metric.SelfTicks * (1_000_000.0 / Stopwatch.Frequency),
            ["total_bytes"] = metric.TotalBytes,
            ["self_bytes"] = metric.SelfBytes,
        };

    private static GDictionary ToCacheCounts(AiProbe.CacheCounts counts) =>
        new()
        {
            ["hits"] = counts.Hits,
            ["misses"] = counts.Misses,
            ["first_query_cross_step_hits"] = counts.FirstQueryCrossStepHits,
            ["first_query_other_hits"] = counts.FirstQueryOtherHits,
            ["first_query_misses"] = counts.FirstQueryMisses,
        };
}
