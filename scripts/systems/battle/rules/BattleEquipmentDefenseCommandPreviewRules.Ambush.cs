using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static partial class BattleEquipmentDefenseCommandPreviewRules
{
    private static int ReadExpectedHitProbability(AttackPreviewData preview, int stage)
    {
        if (preview.ForceHitNoCrit) return 10000;
        return Math.Clamp(stage >= 0 && stage < preview.Stages.Count
            ? preview.Stages[stage].HitRatePercent : preview.SuccessRatePercent, 0, 100) * 100;
    }

    private static List<ExpectedBranch> ForkExpectedAttackChecks(List<ExpectedBranch> branches, StringName targetId,
        SkillDefinition skill, CombatEffectDefinition repeat, int hitBasisPoints)
    {
        var result = new List<ExpectedBranch>();
        foreach (var branch in branches)
        {
            if (branch.Cancelled) { result.Add(branch); continue; }
            int hitWeight = (int)Math.Clamp((long)branch.Weight * hitBasisPoints / 10000, 0, branch.Weight);
            int missWeight = branch.Weight - hitWeight;
            if (missWeight > 0)
            {
                var miss = hitWeight > 0 ? CloneExpectedBranch(branch) : branch;
                miss.Weight = missWeight;
                miss.Cancelled = true;
                miss.Stopped = skill.CombatProfile.SequentialLineHit != null || repeat?.EffectKind == BattleEffectKind.RepeatAttackUntilFail
                    || (skill.CombatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain
                        && !skill.CombatProfile.RandomChainContinueOnMiss);
                result.Add(miss);
            }
            if (hitWeight > 0)
            {
                branch.Weight = hitWeight;
                result.Add(branch);
            }
        }
        return result;
    }

    private static void ResolveExpectedRandomChain(ref List<ExpectedBranch> branches, StringName sourceId,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, IReadOnlyList<StringName> targetIds,
        BattleDamageResolver resolver, BattleGridService grid, CombatEffectDefinition repeat, int repeatStages,
        int attempts, ref int peakBranches, ref int packetResolutions)
    {
        int limit = Math.Max(skill.CombatProfile.MaxHitsPerTarget, 1);
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            var next = new List<ExpectedBranch>();
            bool advanced = false;
            foreach (var branch in branches)
            {
                if (branch.Stopped || branch.State.GetUnit(sourceId)?.IsAlive() != true) { next.Add(branch); continue; }
                var pool = targetIds.Where(id => branch.State.GetUnit(id)?.IsAlive() == true
                    && branch.RandomChainSelections.GetValueOrDefault(id) < limit).ToArray();
                if (pool.Length == 0) { next.Add(branch); continue; }
                advanced = true;
                int remaining = branch.Weight;
                for (int index = 0; index < pool.Length; index++)
                {
                    int weight = index == pool.Length - 1 ? remaining : branch.Weight / pool.Length;
                    remaining -= weight;
                    if (weight == 0) continue;
                    var selected = CloneExpectedBranch(branch);
                    selected.Weight = weight;
                    var targetId = pool[index];
                    selected.RandomChainSelections[targetId] = selected.RandomChainSelections.GetValueOrDefault(targetId) + 1;
                    var actor = selected.State.GetUnit(sourceId);
                    var target = selected.State.GetUnit(targetId);
                    var targetPlan = BattleSkillTargetPlanRules.BuildUnitEffectTargetPlan(actor, skill, effects, new[] { target });
                    var targetEffects = BattleSkillTargetPlanRules.CollectPlannedEffectsForTarget(effects, targetPlan, targetId);
                    if (resolver.ResolveDetachedPreviewBarrier(selected.State, actor, target, skill, targetEffects))
                    {
                        selected.Stopped = !skill.CombatProfile.RandomChainContinueOnMiss;
                        next.Add(selected);
                        continue;
                    }
                    var preview = resolver.BuildAmbushAttackPreview(selected.State, actor, target, skill, targetEffects, grid);
                    var selectedBranches = new List<ExpectedBranch> { selected };
                    ResolveExpectedStages(ref selectedBranches, sourceId, targetId, skill, targetEffects, repeat,
                        repeatStages, resolver, grid, true, preview, 0, true, ref peakBranches, ref packetResolutions);
                    next.AddRange(selectedBranches);
                }
                branch.Action.DefenseEvent?.Dispose();
            }
            branches = MergeExpectedBranches(next, sourceId, targetIds.FirstOrDefault());
            peakBranches = Math.Max(peakBranches, branches.Count);
            if (!advanced) break;
        }
    }
}
