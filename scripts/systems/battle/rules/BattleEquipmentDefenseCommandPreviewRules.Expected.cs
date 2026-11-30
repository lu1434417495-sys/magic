using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

internal static partial class BattleEquipmentDefenseCommandPreviewRules
{
    private sealed class ExpectedBranch
    {
        internal BattleState State;
        internal BattleAttackActionContext Action;
        internal Dictionary<StringName, BattleEquipmentDefenseUnitProjection> Rows;
        internal int Weight = 10000;
        internal bool Stopped;
        internal bool Cancelled;
        internal Dictionary<StringName, int> RandomChainSelections = new();
        internal List<AmbushStatusOutcome> AmbushStatusOutcomes = new();
    }

    // Fork at a damage packet, then merge identical continuation states. Each live
    // branch owns a positive integer probability mass; at the canonical 10000-bp
    // precision there can be at most 10000 branches, without replaying prior hits.
    internal static BattleEquipmentDefenseCommandProjection ResolveExpected(BattleState state, BattleUnitState source,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, IReadOnlyList<StringName> targetIds,
        BattleDamageResolver resolver, BattleGridService grid, int repeatStages, bool hasAttackCheck,
        IReadOnlyDictionary<StringName, IReadOnlyList<CombatEffectDefinition>> plannedEffects = null,
        BattleAmbushCommandPlan ambushPlan = null, AttackPreviewData hitProbabilities = null,
        bool resolveRandomChain = false, int randomChainAttempts = 0)
    {
        if (!resolver.RequiresCommandScopedPreview(source, state) && ambushPlan == null && hitProbabilities == null && CanFactorIndependentTargets(state, source, skill, effects, targetIds, resolver))
            return ResolveIndependentTargets(state, source, skill, effects, targetIds, resolver, grid,
                repeatStages, hasAttackCheck, plannedEffects);
        var detached = BattleDetachedPreviewState.Create(state, source);
        var actor = detached.GetUnit(source.unit_id);
        // Commit captures the ambush plan first, then reveals. Dynamic random-chain
        // attack previews must see that committed actor state on every later attempt.
        if (resolveRandomChain) BattleConcealmentRules.Reveal(actor);
        var targets = targetIds.Select(detached.GetUnit).Where(t => t?.IsAlive() == true).ToArray();
        var delivery = BattleAttackDeliveryRules.Resolve(skill, effects, actor);
        if (delivery == BattleAttackDeliveryKind.Unknown) delivery = BattleAttackDeliveryKind.NonWeapon;
        var initial = new ExpectedBranch
        {
            State = detached.State,
            Action = new(new BattleAttackActionId(1), 1, BattleEffectOrigin.PlayerCommand(), delivery,
                BuildPreviewDamageRoot(detached.State, actor, skill, ambushPlan)),
            Rows = detached.State.EnumerateUnitsReadOnly().ToDictionary(u => u.unit_id,
                u => new BattleEquipmentDefenseUnitProjection { UnitId = u.unit_id, HpBefore = u.GetCurrentHp(), HpAfter = u.GetCurrentHp() }),
        };
        BattleEquipmentHuntRules.PreparePreviewRoot(detached.State, actor, initial.Action.RootDamageState);
        var repeat = effects.FirstOrDefault(e => e.EffectKind is BattleEffectKind.FixedRepeatAttack or BattleEffectKind.RepeatAttackUntilFail);
        bool independent = repeat != null || skill.CombatProfile.DirectionalPiercing != null
            || skill.CombatProfile.LineThroughAttack != null || skill.CombatProfile.SequentialLineHit != null
            || skill.CombatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain;
        var plan = BattleSkillTargetPlanRules.BuildUnitEffectTargetPlan(actor, skill, effects, targets);
        if (!independent)
            BattleEquipmentDefenseEventRules.Begin(initial.Action, initial.State, actor,
                targets.Where(t => BattleSkillTargetPlanRules.CollectPlannedEffectsForTarget(effects, plan, t.unit_id)
                    .Any(e => e.EffectKind == BattleEffectKind.Damage)), grid);
        var branches = new List<ExpectedBranch> { initial };
        int peakBranches = 1;
        int packetResolutions = 0;
        if (resolveRandomChain)
            ResolveExpectedRandomChain(ref branches, source.unit_id, skill, effects, targets.Select(t => t.unit_id).ToArray(),
                resolver, grid, repeat, repeatStages, Math.Max(randomChainAttempts, 1), ref peakBranches, ref packetResolutions);
        else foreach (var initialTarget in targets)
        {
            var targetId = initialTarget.unit_id;
            IReadOnlyList<CombatEffectDefinition> targetEffects = plannedEffects != null && plannedEffects.TryGetValue(targetId, out var planned)
                ? planned : BattleSkillTargetPlanRules.CollectPlannedEffectsForTarget(effects, plan, targetId);
            ResolveExpectedStages(ref branches, source.unit_id, targetId, skill, targetEffects, repeat,
                repeatStages, resolver, grid, hasAttackCheck, hitProbabilities, Array.IndexOf(targets, initialTarget),
                independent, ref peakBranches, ref packetResolutions);
        }
        ResolveExpectedAmbushStatusCompletions(ref branches, source.unit_id, resolver, ref peakBranches);
        foreach (var branch in branches)
            BattleProfessionDefenseRules.CompleteRoot(branch.State, branch.Action.RootDamageState);
        var completionStatuses = AggregateAmbushStatusOutcomes(branches);
        var output = new Dictionary<StringName, BattleEquipmentDefenseUnitProjection>();
        foreach (var id in initial.Rows.Keys)
        {
            long statusProbability = 0;
            long direct = 0, redirected = 0, recovery = 0, reduction = 0, hp = 0, cancelled = 0, resolved = 0;
            int lethal = 0;
            foreach (var branch in branches)
            {
                var row = branch.Rows[id];
                int after = branch.State.GetUnitView(id).CurrentHp;
                statusProbability += (long)row.EquipmentHarmfulStatusProbabilityBasisPoints * branch.Weight;
                direct += (long)row.DirectHpDamage * branch.Weight;
                redirected += (long)row.RedirectedHpDamage * branch.Weight;
                reduction += (long)row.DefenseReduction * branch.Weight;
                recovery += (long)Math.Max(after - row.HpBefore + row.DirectHpDamage + row.RedirectedHpDamage, 0) * branch.Weight;
                cancelled += (long)row.CancelledHits * branch.Weight;
                resolved += (long)row.ResolvedAttackOccurrences * branch.Weight;
                hp += (long)after * branch.Weight;
                if (row.HpBefore > 0 && after <= 0) lethal += branch.Weight;
            }
            output[id] = new() { UnitId = id, HpBefore = initial.Rows[id].HpBefore, HpAfter = Mean(hp),
                EquipmentHarmfulStatusProbabilityBasisPoints = Mean(statusProbability),
                DirectHpDamage = Mean(direct), RedirectedHpDamage = Mean(redirected), RecoveryHealing = Mean(recovery),
                DefenseReduction = Mean(reduction), CancelledHits = Mean(cancelled), LethalProbabilityBasisPoints = lethal };
            // This field distinguishes a fully cancelled attack from zero HP damage.
            // Retain positive reach even when its probability rounds below one hit.
            output[id].ResolvedAttackOccurrences = resolved > 0 ? Math.Max(Mean(resolved), 1) : 0;
            output[id].SuppressedByDefense = branches.Any(b => b.Rows[id].SuppressedByDefense);
        }
        int invisibilityProbability = 0, invisibilityDuration = 0;
        foreach (var branch in branches)
        {
            int duration = resolver.GetAmbushCompletionDuration(branch.State, branch.State.GetUnit(source.unit_id),
                branch.Action.RootDamageState.GetAmbushPlan(source.unit_id));
            if (duration > 0)
            {
                invisibilityProbability += branch.Weight;
                invisibilityDuration = Math.Max(invisibilityDuration, duration);
            }
            branch.Action.DefenseEvent?.Dispose();
        }
        return new() { Units = output, PeakBranchCount = peakBranches, PacketResolutionCount = packetResolutions,
            CompletionInvisibilityProbabilityBasisPoints = invisibilityProbability,
            AmbushStatusPreviews = completionStatuses,
            CompletionInvisibilityDurationTu = invisibilityDuration };
    }

    private static void ResolveExpectedStages(ref List<ExpectedBranch> branches, StringName sourceId, StringName targetId,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> targetEffects, CombatEffectDefinition repeat,
        int repeatStages, BattleDamageResolver resolver, BattleGridService grid, bool hasAttackCheck,
        AttackPreviewData hitProbabilities, int targetIndex, bool independent, ref int peakBranches, ref int packetResolutions)
    {
            int stages = repeat == null ? 1 : Math.Clamp(repeatStages, 1, BattleRepeatAttackEffectRules.StageGuard);
            for (int stage = 0; stage < stages; stage++)
            {
                foreach (var branch in branches)
                {
                    var attacker = branch.State.GetUnit(sourceId);
                    var target = branch.State.GetUnit(targetId);
                    BattleEquipmentHuntRules.BeginWeaponStage(attacker, target, branch.Action, BattleAttackDeliveryRules.IncludesWeaponDamage(targetEffects));
                    if (branch.Stopped) branch.Rows[targetId].SuppressedByDefense = true;
                    branch.Cancelled = branch.Stopped || attacker?.IsAlive() != true || target?.IsAlive() != true;
                }
                if (hitProbabilities != null && hasAttackCheck)
                    branches = ForkExpectedAttackChecks(branches, targetId, skill, repeat,
                        ReadExpectedHitProbability(hitProbabilities, repeat != null ? stage : targetIndex));
                foreach (var branch in branches)
                {
                    var attacker = branch.State.GetUnit(sourceId);
                    var target = branch.State.GetUnit(targetId);
                    if (branch.Cancelled) continue;
                    if (independent)
                    {
                        branch.Action.DefenseEvent?.Dispose();
                        BattleEquipmentDefenseEventRules.Begin(branch.Action, branch.State, attacker, new[] { target }, grid);
                    }
                    if (hasAttackCheck && BattleEquipmentDefenseEventRules.TryCancelHit(branch.State, grid, attacker,
                        target, branch.Action, BattleDamageOriginKind.MainDirectEffect))
                    {
                        branch.Cancelled = true;
                        branch.Rows[targetId].CancelledHits++;
                        branch.Rows[targetId].SuppressedByDefense = true;
                        branch.Stopped = skill.CombatProfile.SequentialLineHit != null
                            || repeat?.EffectKind == BattleEffectKind.RepeatAttackUntilFail
                            || (skill.CombatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain
                                && !skill.CombatProfile.RandomChainContinueOnMiss);
                    }
                    if (!branch.Cancelled) branch.Rows[targetId].ResolvedAttackOccurrences++;
                }
                var stageEffects = repeat == null ? targetEffects : BattleRepeatAttackEffectRules.BuildStageEffects(
                    BattleRepeatAttackEffectRules.CollectBaseEffects(targetEffects),
                    BattleRepeatAttackEffectRules.RuntimeParameters.FromEffect(repeat).GetStageDamagePercent(stage));
                foreach (var effect in stageEffects.Where(e => e.EffectKind == BattleEffectKind.Damage))
                {
                    var next = new List<ExpectedBranch>();
                    foreach (var branch in branches)
                    {
                        if (branch.Cancelled) { next.Add(branch); continue; }
                        var attacker = branch.State.GetUnit(sourceId);
                        var target = branch.State.GetUnit(targetId);
                        if (!attacker.IsAlive() || !target.IsAlive()) { next.Add(branch); continue; }
                        var context = ExpectedContext(branch, skill, hasAttackCheck);
                        var choices = resolver.BuildDefenseSavePreviewBranches(attacker, target, effect, context);
                        int remaining = branch.Weight;
                        for (int index = 0; index < choices.Count; index++)
                        {
                            var choice = choices[index];
                            int weight = index == choices.Count - 1 ? remaining
                                : Math.Clamp((int)Math.Round(branch.Weight * choice.ProbabilityBasisPoints / 10000.0), 0, remaining);
                            remaining -= weight;
                            if (weight <= 0) continue;
                            var fork = choices.Count == 1 ? branch : CloneExpectedBranch(branch);
                            fork.Weight = weight;
                            var forkActor = fork.State.GetUnit(sourceId);
                            var forkTarget = fork.State.GetUnit(targetId);
                            var result = resolver.ResolveEffects(forkActor, forkTarget, new[] { effect },
                                ExpectedContext(fork, skill, hasAttackCheck).WithSaveRollOverrides(choice.Rolls));
                            fork.Action.PreviewEffectOrdinalOffset++;
                            foreach (var actionPreview in result.EquipmentActionPreviews ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>())
                            foreach (var status in actionPreview.StatusApplications)
                                if (status.TargetUnitId == targetId && BattleStatusSemanticTable.IsHarmfulStatus(status.StatusId)
                                    && !fork.Action.RootDamageState.TargetHadStatus(targetId, status.StatusId))
                                    fork.Rows[targetId].EquipmentHarmfulStatusProbabilityBasisPoints += status.ApplicationProbabilityBasisPoints;
                            packetResolutions++;
                            resolver.CommitDefensePreviewReroll(forkActor, forkTarget, fork.State, fork.Action.RootDamageState, choice);
                            BattleEquipmentDefenseRules.RefreshAuraImmunities(fork.State, grid);
                            foreach (var damage in result.DamageEvents ?? Array.Empty<DamageEventResult>())
                            {
                                fork.Rows[targetId].DefenseReduction += Math.Max(damage.DefenseReduction, 0);
                                fork.Rows[targetId].DirectHpDamage += Math.Max(damage.HpDamage, 0);
                                if (damage.RedirectedToUnitId != null && damage.RedirectedToUnitId != ""
                                    && fork.Rows.TryGetValue(damage.RedirectedToUnitId, out var receiver))
                                    receiver.RedirectedHpDamage += Math.Max(damage.RedirectedHpDamage, 0);
                            }
                            next.Add(fork);
                        }
                        if (choices.Count > 1) branch.Action.DefenseEvent?.Dispose();
                    }
                    branches = MergeExpectedBranches(next);
                    peakBranches = Math.Max(peakBranches, branches.Count);
                }
            }
    }

    private static int Mean(long weighted) => (int)Math.Round(weighted / 10000.0, MidpointRounding.AwayFromZero);

    private static DamageResolutionContext ExpectedContext(ExpectedBranch branch, SkillDefinition skill, bool attack)
    {
        var context = DamageResolutionContext.Create(false, true, true, skillId: skill.SkillId,
            damageRollMode: "average", dispatchEvents: false).WithBattleState(branch.State)
            .WithAttackAction(branch.Action).WithDamageCommandState(branch.Action.RootDamageState)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithDetachedPreviewMode();
        return attack ? context.WithAttackCheck() : context;
    }

    private static ExpectedBranch CloneExpectedBranch(ExpectedBranch original)
    {
        var detached = BattleDetachedPreviewState.Create(original.State);
        var action = original.Action.CloneForDetachedPreview();
        var result = new ExpectedBranch { State = detached.State, Action = action, Weight = original.Weight,
            Stopped = original.Stopped, Cancelled = original.Cancelled,
            RandomChainSelections = new(original.RandomChainSelections),
            AmbushStatusOutcomes = new(original.AmbushStatusOutcomes),
            Rows = original.Rows.ToDictionary(p => p.Key, p => new BattleEquipmentDefenseUnitProjection {
                UnitId = p.Key, HpBefore = p.Value.HpBefore, HpAfter = p.Value.HpAfter,
                EquipmentHarmfulStatusProbabilityBasisPoints = p.Value.EquipmentHarmfulStatusProbabilityBasisPoints,
                DirectHpDamage = p.Value.DirectHpDamage, RedirectedHpDamage = p.Value.RedirectedHpDamage,
                DefenseReduction = p.Value.DefenseReduction, CancelledHits = p.Value.CancelledHits,
                ResolvedAttackOccurrences = p.Value.ResolvedAttackOccurrences,
                SuppressedByDefense = p.Value.SuppressedByDefense }) };
        if (original.Action.DefenseEvent is { } originalEvent)
        {
            var scope = new BattleEquipmentDefenseEvent(action, originalEvent.Id, result.State,
                detached.GetUnit(originalEvent.Attacker.unit_id), originalEvent.Targets.Select(t => detached.GetUnit(t.unit_id)).ToArray());
            foreach (var candidate in originalEvent.Candidates)
            {
                var clone = new BattleEquipmentGuardCandidate { Protector = detached.GetUnit(candidate.Protector.unit_id),
                    Source = candidate.Source, ReductionBasisPoints = candidate.ReductionBasisPoints,
                    BudgetKey = candidate.BudgetKey, OpportunityGroup = candidate.OpportunityGroup,
                    CooldownTu = candidate.CooldownTu, Automatic = candidate.Automatic };
                scope.Candidates.Add(clone);
                if (originalEvent.CommittedCandidates.Contains(candidate)) scope.CommittedCandidates.Add(clone);
            }
            scope.CancelledTargetIds.UnionWith(originalEvent.CancelledTargetIds);
        }
        return result;
    }

    private static List<ExpectedBranch> MergeExpectedBranches(List<ExpectedBranch> branches)
    {
        if (branches.Count < 2) return branches;
        var signatureBranches = new BattleFatalInterceptPreviewBranch[branches.Count];
        for (int index = 0; index < branches.Count; index++)
        {
            ExpectedBranch branch = branches[index];
            signatureBranches[index] = new BattleFatalInterceptPreviewBranch
            {
                BattleState = branch.State,
                RootDamageState = branch.Action.RootDamageState,
            };
        }
        BattleDamagePreviewBranchSignature.SignatureScope signatureScope =
            BattleDamagePreviewBranchSignature.BuildScope(signatureBranches);
        // Expected-branch merging historically ignores cell state. The shared continuation
        // signature scope intentionally includes modified cells, so only reuse its unit delta
        // when doing so preserves this caller's existing key contract.
        if (!signatureScope.UseSharedRootDelta || signatureScope.CellCoords.Count != 0)
            signatureScope = null;
        var merged = new Dictionary<string, ExpectedBranch>(StringComparer.Ordinal);
        for (int branchIndex = 0; branchIndex < branches.Count; branchIndex++)
        {
            ExpectedBranch branch = branches[branchIndex];
            var key = new StringBuilder(BattleDamagePreviewBranchSignature.Build(
                signatureBranches[branchIndex], signatureScope));
            key.Append('|').Append(branch.Stopped).Append('|').Append(branch.Cancelled);
            key.Append('|').Append(branch.Action.PreviewEffectOrdinalOffset);
            foreach (var barrier in branch.State.LayeredBarrierStore.ValuesSorted())
            {
                key.Append("|barrier:").Append(barrier.BarrierInstanceId);
                foreach (var layer in barrier.Layers) key.Append(':').Append(layer.LayerId).Append('=').Append(layer.Broken);
            }
            foreach (var selection in branch.RandomChainSelections.OrderBy(p => p.Key.ToString(), StringComparer.Ordinal))
                key.Append("|selection:").Append(selection.Key).Append(':').Append(selection.Value);
            foreach (var candidate in branch.Action.DefenseEvent?.Candidates ?? new List<BattleEquipmentGuardCandidate>())
            {
                key.Append('|').Append(candidate.Protector.unit_id).Append(':').Append(candidate.Source.Key)
                    .Append(':').Append(branch.Action.DefenseEvent.CommittedCandidates.Contains(candidate));
                foreach (var reduction in candidate.ReductionBasisPoints)
                    key.Append(':').Append(reduction.Key).Append('=').Append(reduction.Value);
            }
            foreach (var row in branch.Rows.Values)
                key.Append('|').Append(row.UnitId).Append(':').Append(row.EquipmentHarmfulStatusProbabilityBasisPoints).Append(':').Append(row.DirectHpDamage).Append(':')
                    .Append(row.RedirectedHpDamage).Append(':').Append(row.DefenseReduction).Append(':').Append(row.CancelledHits)
                    .Append(':').Append(row.ResolvedAttackOccurrences).Append(':').Append(row.SuppressedByDefense);
            string signature = key.ToString();
            if (merged.TryGetValue(signature, out var existing))
            {
                existing.Weight += branch.Weight;
                branch.Action.DefenseEvent?.Dispose();
            }
            else merged.Add(signature, branch);
        }
        return merged.Values.ToList();
    }

    private static bool CanFactorIndependentTargets(BattleState state, BattleUnitState source,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects,
        IReadOnlyList<StringName> targetIds, BattleDamageResolver resolver)
    {
        if (targetIds.Count < 2 || targetIds.Distinct().Count() != targetIds.Count
            || targetIds.Contains(source.unit_id) || effects.Any(e => e.SourceStatusGrantOnHit != null)
            || skill.CombatProfile.DirectionalPiercing != null || skill.CombatProfile.LineThroughAttack != null
            || skill.CombatProfile.SequentialLineHit != null
            || skill.CombatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain)
            return false;
        // Cross-unit equipment reactions, shared guard plans and transfers can make
        // one target's outcome observable by a later target. Keep those commands joint.
        var recoveryBudgetOwners = new Dictionary<string, StringName>(StringComparer.Ordinal);
        foreach (var unit in state.EnumerateUnitsReadOnly())
        {
            if (!resolver.SupportsIndependentDefensePreview(unit)) return false;
            foreach (var defense in unit.EquipmentDefenseState.Sources)
            {
                if (defense.Profile is EquipmentDamageRedirectDefenseDefinition
                    or EquipmentCoverInterceptionDefenseDefinition or EquipmentFortressFormDefenseDefinition
                    || defense.Profile is EquipmentPreparedGuardDefenseDefinition guard && guard.AllyReductionBasisPoints > 0)
                    return false;
                if (defense.Profile is EquipmentLowHpRecoveryDefenseDefinition recovery
                    && defense.SourceEquipmentInstanceId != "")
                {
                    string key = defense.SourceEquipmentInstanceId + ":" + recovery.UsageKey;
                    if (recoveryBudgetOwners.TryGetValue(key, out var owner) && owner != unit.unit_id) return false;
                    recoveryBudgetOwners[key] = unit.unit_id;
                }
            }
        }
        if (!resolver.SupportsIndependentDefensePreview(source)) return false;
        var saveBudgetOwners = new Dictionary<string, StringName>(StringComparer.Ordinal);
        var context = DamageResolutionContext.ForSkill(skill.SkillId).WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithDetachedPreviewMode();
        foreach (var id in targetIds)
        {
            state.TryResolveUnitReadOnly(id, out BattleUnitState target);
            foreach (var effect in effects.Where(e => e.EffectKind == BattleEffectKind.Damage))
            foreach (var choice in resolver.BuildDefenseSavePreviewBranches(source, target, effect, context))
            foreach (var candidate in new[] { choice.ConsumedAdvantage, choice.ConsumedReroll })
            {
                if (candidate == null) continue;
                string key = candidate.EquipmentInstanceId + ":" + candidate.Definition.ModifierId;
                if (saveBudgetOwners.TryGetValue(key, out var owner) && owner != id) return false;
                saveBudgetOwners[key] = id;
            }
        }
        return true;
    }

    private static BattleEquipmentDefenseCommandProjection ResolveIndependentTargets(BattleState state, BattleUnitState source,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, IReadOnlyList<StringName> targetIds,
        BattleDamageResolver resolver, BattleGridService grid, int repeatStages, bool hasAttackCheck,
        IReadOnlyDictionary<StringName, IReadOnlyList<CombatEffectDefinition>> plannedEffects)
    {
        var targets = new List<BattleUnitState>();
        foreach (StringName id in targetIds)
            if (state.TryResolveUnitReadOnly(id, out BattleUnitState target) && target?.IsAlive() == true)
                targets.Add(target);
        var plan = BattleSkillTargetPlanRules.BuildUnitEffectTargetPlan(source, skill, effects, targets);
        var rows = state.EnumerateUnitsReadOnly().ToDictionary(u => u.unit_id,
            u => new BattleEquipmentDefenseUnitProjection { UnitId = u.unit_id, HpBefore = u.GetCurrentHp(), HpAfter = u.GetCurrentHp() });
        int peak = 1, packets = 0;
        foreach (var target in targets)
        {
            var selected = plannedEffects != null && plannedEffects.TryGetValue(target.unit_id, out var authored)
                ? authored : BattleSkillTargetPlanRules.CollectPlannedEffectsForTarget(effects, plan, target.unit_id);
            var scoped = new Dictionary<StringName, IReadOnlyList<CombatEffectDefinition>> { [target.unit_id] = selected };
            var result = ResolveExpected(state, source, skill, effects, new[] { target.unit_id }, resolver, grid,
                repeatStages, hasAttackCheck, scoped);
            rows[target.unit_id] = result.Units[target.unit_id];
            peak = Math.Max(peak, result.PeakBranchCount);
            packets += result.PacketResolutionCount;
        }
        return new() { Units = rows, PeakBranchCount = peak, PacketResolutionCount = packets };
    }
}
