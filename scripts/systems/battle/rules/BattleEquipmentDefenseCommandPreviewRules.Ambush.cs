using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static partial class BattleEquipmentDefenseCommandPreviewRules
{
    private sealed record AmbushStatusOutcome(BattleAmbushHitCompletion Hit, bool Applied, bool AdditionalApplied);

    private static void ResolveExpectedAmbushStatusCompletions(ref List<ExpectedBranch> branches,
        StringName sourceId, BattleDamageResolver resolver, ref int peakBranches)
    {
        int count = branches.Select(b => resolver.GetAmbushStatusCompletions(b.State,
            b.State.GetUnit(sourceId), b.Action.RootDamageState.GetAmbushPlan(sourceId)).Count).DefaultIfEmpty(0).Max();
        for (int index = 0; index < count; index++)
        {
            var next = new List<ExpectedBranch>();
            foreach (var branch in branches)
            {
                var hits = resolver.GetAmbushStatusCompletions(branch.State, branch.State.GetUnit(sourceId),
                    branch.Action.RootDamageState.GetAmbushPlan(sourceId));
                if (index >= hits.Count) { next.Add(branch); continue; }
                var hit = hits[index];
                var effect = BattleAmbushCompletionRules.BuildEffect(hit.Candidate);
                var context = DamageResolutionContext.Empty().WithBattleState(branch.State)
                    .WithDamageCommandState(branch.Action.RootDamageState)
                    .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction).WithDetachedPreviewMode();
                var choices = resolver.BuildDefenseSavePreviewBranches(branch.State.GetUnit(sourceId),
                    branch.State.GetUnit(hit.TargetUnitId), effect, context);
                int remaining = branch.Weight;
                for (int choiceIndex = 0; choiceIndex < choices.Count; choiceIndex++)
                {
                    var choice = choices[choiceIndex];
                    int weight = choiceIndex == choices.Count - 1 ? remaining
                        : Math.Clamp((int)Math.Round(branch.Weight * choice.ProbabilityBasisPoints / 10000.0), 0, remaining);
                    remaining -= weight;
                    if (weight <= 0) continue;
                    var fork = choices.Count == 1 ? branch : CloneExpectedBranch(branch);
                    fork.Weight = weight;
                    var actor = fork.State.GetUnit(sourceId);
                    var target = fork.State.GetUnit(hit.TargetUnitId);
                    var result = resolver.ResolveEffects(actor, target, new[] { effect },
                        context.WithBattleState(fork.State).WithDamageCommandState(fork.Action.RootDamageState)
                            .WithSaveRollOverrides(choice.Rolls));
                    resolver.CommitDefensePreviewReroll(actor, target, fork.State, fork.Action.RootDamageState, choice);
                    fork.AmbushStatusOutcomes.Add(new(hit,
                        result.StatusEffectIds.Contains((StringName)hit.Candidate.Ambush.CompletionStatusId),
                        !string.IsNullOrEmpty(hit.Candidate.Ambush.CompletionAdditionalStatusId)
                            && result.StatusEffectIds.Contains((StringName)hit.Candidate.Ambush.CompletionAdditionalStatusId)));
                    next.Add(fork);
                }
                if (choices.Count > 1) branch.Action.DefenseEvent?.Dispose();
            }
            branches = next;
            peakBranches = Math.Max(peakBranches, branches.Count);
        }
    }

    private static IReadOnlyList<BattleAmbushStatusPreview> AggregateAmbushStatusOutcomes(List<ExpectedBranch> branches)
    {
        var result = new List<BattleAmbushStatusPreview>();
        var weighted = branches.SelectMany(branch => branch.AmbushStatusOutcomes.Select(outcome => (branch.Weight, Outcome: outcome)));
        foreach (var group in weighted.GroupBy(entry => (entry.Outcome.Hit.TargetUnitId,
            entry.Outcome.Hit.Candidate.BindingId, entry.Outcome.Hit.Candidate.ActionId)))
        {
            var candidate = group.First().Outcome.Hit.Candidate;
            var profile = candidate.Ambush;
            result.Add(new(group.Key.TargetUnitId, candidate.BindingId, candidate.ActionId,
                profile.CompletionStatusId, profile.CompletionDurationTu,
                Math.Clamp(group.Where(e => e.Outcome.Applied).Sum(e => e.Weight), 0, 10000),
                profile.CompletionAdditionalStatusId, profile.CompletionAdditionalDurationTu,
                Math.Clamp(group.Where(e => e.Outcome.AdditionalApplied).Sum(e => e.Weight), 0, 10000),
                Math.Clamp(group.Sum(e => e.Weight), 0, 10000), candidate.CompletionSaveDc,
                profile.CompletionSaveAbility, profile.CompletionSaveTag));
        }
        return result.AsReadOnly();
    }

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
