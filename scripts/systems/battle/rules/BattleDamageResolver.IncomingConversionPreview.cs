using System;
using System.Collections.Generic;
using Godot;

public partial class BattleDamageResolver
{
    private DamagePreviewCoreResult ResolveTimelineIncomingConversionPreview(
        BattleDamagePreviewWorkingSet workingSet, int rawDamage, StringName damageTag,
        DamageResolutionContext context)
    {
        var pending = new Stack<(BattleIncomingDamageConversionRollSnapshot Rolls, int Probability)>();
        pending.Push((new BattleIncomingDamageConversionRollSnapshot(), 10000));
        var cores = new List<(DamagePreviewCoreResult Core, int Probability)>();
        var continuations = new List<BattleFatalInterceptPreviewBranch>();
        while (pending.Count > 0)
        {
            var (rolls, probability) = pending.Pop();
            if (probability <= 0) continue;
            var branch = BattleDamagePreviewWorkingSet.CreateDetached(
                workingSet.SourcePreview, workingSet.TargetPreview, workingSet.BattleState,
                workingSet.RootDamageState?.Clone());
            var branchContext = context.WithBattleState(branch.BattleState)
                .WithDetachedPreviewMode().WithIncomingConversionRollSnapshot(rolls);
            try
            {
                var outcome = BuildTimelineDamageOutcome(branch.TargetPreview, rawDamage, damageTag,
                    branch.SourcePreview, branch.BattleState, branchContext);
                DamagePreviewCoreResult core;
                if ((outcome.IncomingConversions?.Count ?? 0) > 0)
                    core = ResolveIncomingConversionPreview(branch, null, branchContext, outcome,
                        DamagePreviewSaveEstimate.None(outcome.ResolvedDamage),
                        BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected,
                        hasSequentialEquipmentSource: HasSequentialEquipmentSource(branch.SourcePreview));
                else
                {
                    int preSave = outcome.ResolvedDamage;
                    outcome = WithPostSaveVulnerability(outcome);
                    int shieldBefore = branch.TargetPreview.GetShieldStateTyped().CurrentHp;
                    var damage = ApplyDamageToTargetResult(branch.TargetPreview,
                        outcome.ToDamageApplicationInput(suppressDamageApplicationHook: true),
                        branch.SourcePreview, branchContext);
                    int lethal = ResolveDamagePreviewLethalProbabilityBasisPoints(branch.TargetPreview, damage);
                    core = new DamagePreviewCoreResult(branch.SourcePreview, branch.TargetPreview,
                        BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected,
                        preSave, shieldBefore, branch.TargetPreview.GetShieldStateTyped().CurrentHp,
                        outcome, DamagePreviewSaveEstimate.None(preSave), damage, lethal >= 10000,
                        lethal, damage.FatalInterceptPreview?.InterceptProbabilityBasisPoints ?? 0,
                        damage.FatalInterceptPreview?.ExpectedSurvivalHp ?? branch.TargetPreview.GetCurrentHp(), false);
                    if ((damage.FatalInterceptPreview?.ContinuationBranches?.Count ?? 0) > 0)
                        branch.ReplaceContinuationBranches(
                            BuildSinglePathContinuationBranches(branch, damage)
                        );
                }
                cores.Add((core, probability));
                if (branch.HasContinuationState)
                    AppendScaledContinuationBranches(continuations, branch.ContinuationBranches, probability);
                else
                    continuations.Add(new BattleFatalInterceptPreviewBranch
                    {
                        ProbabilityBasisPoints = probability, BattleState = branch.BattleState,
                        SourceUnit = branch.SourcePreview, TargetUnit = branch.TargetPreview,
                        RootDamageState = branch.RootDamageState,
                    });
            }
            catch (BattleIncomingDamageConversionGateBranchRequest request)
            {
                int success = (int)((long)probability * request.SuccessBasisPoints / 10000);
                pending.Push((rolls.Fork(request.GateKey, false), probability - success));
                pending.Push((rolls.Fork(request.GateKey, true), success));
            }
        }
        return CombineDamagePreviewCores(workingSet, cores, continuations);
    }

    private bool HasIncomingDamageConversionSource(BattleUnitState target) =>
        (_equipment_ability_damage_query is IBattleEquipmentIncomingDamageConversionQuery query
        && query.HasIncomingDamageConversionSource(target))
        || (_equipment_ability_damage_query is IBattleEquipmentChargeDamagePort charge && charge.HasAbsorptionSource(target));

    private DamagePreviewCoreResult ResolveIncomingConversionGateBranches(
        BattleDamagePreviewWorkingSet workingSet, CombatEffectDefinition effect,
        DamageResolutionContext context, BattleDamagePreviewRollMode rollMode,
        BattleDamagePreviewSaveMode saveMode, bool conditionalBonusOnly,
        bool hasIncomingDamageConversionSource, bool hasSequentialEquipmentSource)
    {
        var pending = new Stack<(BattleIncomingDamageConversionRollSnapshot Rolls, int Probability)>();
        pending.Push((new BattleIncomingDamageConversionRollSnapshot(), 10000));
        var cores = new List<(DamagePreviewCoreResult Core, int Probability)>();
        var continuations = new List<BattleFatalInterceptPreviewBranch>();
        while (pending.Count > 0)
        {
            var (rolls, probability) = pending.Pop();
            if (probability <= 0) continue;
            // Start every trial from the same immutable parent defense state.
            // A gate request may arise after a consumable guard-ignore modifier.
            var branch = BattleDamagePreviewWorkingSet.CreateDetached(
                workingSet.SourcePreview, workingSet.TargetPreview, workingSet.BattleState,
                workingSet.RootDamageState?.Clone());
            try
            {
                var core = ResolveDamagePreviewCoreSinglePathResolved(branch, effect,
                    (context ?? DamageResolutionContext.Empty()).WithBattleState(branch.BattleState)
                        .WithDetachedPreviewMode().WithIncomingConversionRollSnapshot(rolls),
                    rollMode, saveMode, conditionalBonusOnly,
                    hasIncomingDamageConversionSource, hasSequentialEquipmentSource);
                cores.Add((core, probability));
                if (branch.HasContinuationState)
                    AppendScaledContinuationBranches(continuations, branch.ContinuationBranches, probability);
                else
                    continuations.Add(new BattleFatalInterceptPreviewBranch
                    {
                        ProbabilityBasisPoints = probability, BattleState = branch.BattleState,
                        SourceUnit = branch.SourcePreview, TargetUnit = branch.TargetPreview,
                        RootDamageState = branch.RootDamageState,
                    });
            }
            catch (BattleIncomingDamageConversionGateBranchRequest request)
            {
                int success = (int)((long)probability * request.SuccessBasisPoints / 10000);
                pending.Push((rolls.Fork(request.GateKey, false), probability - success));
                pending.Push((rolls.Fork(request.GateKey, true), success));
            }
        }
        return CombineDamagePreviewCores(workingSet, cores, continuations);
    }

    private DamagePreviewCoreResult ResolveIncomingConversionPreview(
        BattleDamagePreviewWorkingSet workingSet, CombatEffectDefinition effect,
        DamageResolutionContext context, DamageOutcomeResult original,
        DamagePreviewSaveEstimate saveEstimate, BattleDamagePreviewRollMode rollMode,
        BattleDamagePreviewSaveMode saveMode,
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> equipmentBaseRolls = null,
        bool conditionalBonusOnly = false,
        bool hasSequentialEquipmentSource = false)
    {
        var cores = new List<(DamagePreviewCoreResult Core, int Probability)>();
        var continuations = new List<BattleFatalInterceptPreviewBranch>();
        int successProbability = saveMode == BattleDamagePreviewSaveMode.Worst
            ? (saveEstimate.Immune ? 10000 : 0)
            : saveEstimate.SaveSuccessProbabilityBasisPoints;
        if (!saveEstimate.HasSave) successProbability = 0;
        var saveBranches = new List<(bool Success, int Probability, bool ConsumeReroll)>();
        if (
            saveMode != BattleDamagePreviewSaveMode.Worst
            && saveEstimate.RerollCandidate != null
        )
        {
            int initialSuccess = Math.Clamp(
                saveEstimate.SingleRollSuccessProbabilityBasisPoints,
                0,
                10000
            );
            int initialFailure = 10000 - initialSuccess;
            int rerollSuccess = ScaleBasisPoints(
                initialFailure,
                Math.Clamp(saveEstimate.RerollSuccessProbabilityBasisPoints, 0, 10000)
            );
            saveBranches.Add((true, initialSuccess, false));
            saveBranches.Add((true, rerollSuccess, true));
            saveBranches.Add((false, initialFailure - rerollSuccess, true));
        }
        else
        {
            if (saveEstimate.RerollCandidate == null
                && saveEstimate.DamageOnSaveSuccess == saveEstimate.DamageOnSaveFailure
                // A save can still change the follow-up packets or recovery when
                // the primary packet deals no damage in either branch.
                && (original.Event.ImmunityRecoveryTiers?.Count ?? 0) == 0
                && (original.IncomingConversions?.Count ?? 0) == 0
                && (effect?.SavePartialOnSuccess == true
                    || (!hasSequentialEquipmentSource && (equipmentBaseRolls?.Count ?? 0) == 0
                        && (conditionalBonusOnly || _equipment_ability_damage_query is not IBattleEquipmentNormalWeaponHitPort))))
            {
                // Keep the representative save result aligned with the old
                // success-first branch ordering while avoiding the duplicate trial.
                saveBranches.Add((successProbability > 0, 10000, false));
            }
            else
            {
                saveBranches.Add((true, successProbability, false));
                saveBranches.Add((false, 10000 - successProbability, false));
            }
        }
        foreach ((bool saveSuccess, int saveProbability, bool consumeReroll) in saveBranches)
        {
            if (saveProbability <= 0) continue;
            var save = new BattleSaveResult(saveEstimate.HasSave, saveEstimate.Immune, saveSuccess,
                0, 0, saveEstimate.Dc, new StringName(saveEstimate.Ability ?? ""),
                new StringName(saveEstimate.SaveTag ?? ""), new StringName(saveEstimate.AdvantageState ?? ""),
                saveEstimate.AbilityValue, saveEstimate.AbilityModifier, saveEstimate.Bonus, saveEstimate.Sources);
            var plan = SelectBeneficialIncomingConversion(original, saveSuccess,
                effect?.SavePartialOnSuccess == true && !saveEstimate.Immune);
            int conversionProbability = plan?.Candidate.Definition.ChanceBasisPoints ?? 0;
            // Worst preview keeps probabilistic conversion's failure branch.
            if (saveMode == BattleDamagePreviewSaveMode.Worst && conversionProbability < 10000)
                conversionProbability = 0;
            int convertedProbability = (int)((long)saveProbability * conversionProbability / 10000);
            for (int conversionBranch = 0; conversionBranch < 2; conversionBranch++)
            {
                bool converted = conversionBranch == 1;
                int probability = converted ? convertedProbability : saveProbability - convertedProbability;
                if (probability <= 0) continue;
                var branch = BattleDamagePreviewWorkingSet.CreateDetached(
                    workingSet.SourcePreview, workingSet.TargetPreview, workingSet.BattleState,
                    workingSet.RootDamageState?.Clone());
                if (consumeReroll)
                    CommitPreviewRerollUse(branch, saveEstimate.RerollCandidate);
                var branchContext = context.WithBattleState(branch.BattleState)
                    .WithDamageCommandState(branch.RootDamageState)
                    .WithAttackAction(context.AttackAction?.CloneForDetachedPreview(branch.RootDamageState))
                    .WithDetachedPreviewMode();
                if (converted)
                {
                    var usageContext = new BattleIncomingDamageConversionContext
                    {
                        SourceUnit = branch.SourcePreview, TargetUnit = branch.TargetPreview,
                        BattleState = branch.BattleState, SkillId = context.SkillId,
                        DamageTag = original.DamageTag, DamageOriginKind = context.DamageOriginKind,
                        IsPreview = true,
                    };
                    converted = _equipment_ability_damage_query is IBattleEquipmentIncomingDamageConversionSink sink
                        && sink.ApplyIncomingDamageConversionPreviewUsage(usageContext, plan.Candidate);
                }
                var outcome = converted
                    ? FinalizeConvertedIncomingDamage(original, plan, save, effect)
                    : FinalizeOriginalIncomingDamage(original, save, effect);
                int preSave = converted ? plan.PreSaveDamage : original.ResolvedDamage;
                int postSave = saveSuccess ? (effect?.SavePartialOnSuccess == true && !saveEstimate.Immune
                    ? preSave / 2 : 0) : preSave;
                var branchEstimate = saveEstimate with
                {
                    DamageBeforeSave = preSave,
                    DamageAfterSave = postSave,
                    DamageAfterSaveEstimate = postSave,
                    DamageAfterSaveWorst = preSave,
                };
                int shieldBefore = branch.TargetPreview.GetShieldStateTyped().CurrentHp;
                using var commandDamageScope = new CommandDamageReactionScope(this);
                var normalBonuses = conditionalBonusOnly ? Array.Empty<BattleNormalWeaponHitPacket>()
                    : ConsumeNormalWeaponHitBonuses(branch.SourcePreview, branch.TargetPreview, effect, branchContext);
                var damage = ApplyDamageToTargetResult(branch.TargetPreview,
                    outcome.ToDamageApplicationInput(suppressDamageApplicationHook: true),
                    branch.SourcePreview, branchContext);
                damage = MergeEquipmentFollowupPreview(branch.SourcePreview,branch.TargetPreview,effect,branchContext,damage,equipmentBaseRolls,out int followupBudget,normalBonuses,hasSequentialEquipmentSource);
                commandDamageScope.Dispose();
                outcome = outcome.WithResolvedDamage(outcome.ResolvedDamage + followupBudget);
                branchEstimate = AddEquipmentFollowupPreviewBudget(branchEstimate,followupBudget);
                int lethal = ResolveDamagePreviewLethalProbabilityBasisPoints(branch.TargetPreview, damage);
                cores.Add((new DamagePreviewCoreResult(branch.SourcePreview, branch.TargetPreview,
                    rollMode, saveMode, (converted ? plan.PreSaveDamage : original.ResolvedDamage) + followupBudget,
                    shieldBefore, branch.TargetPreview.GetShieldStateTyped().CurrentHp,
                    outcome, branchEstimate, damage, lethal >= 10000, lethal,
                    damage.FatalInterceptPreview?.InterceptProbabilityBasisPoints ?? 0,
                    damage.FatalInterceptPreview?.ExpectedSurvivalHp ?? branch.TargetPreview.GetCurrentHp(), false), probability));
                if ((damage.FatalInterceptPreview?.ContinuationBranches?.Count ?? 0) > 0)
                    AppendScaledContinuationBranches(continuations,
                        BuildSinglePathContinuationBranches(branch, damage), probability);
                else
                    continuations.Add(new BattleFatalInterceptPreviewBranch
                    {
                        ProbabilityBasisPoints = probability, BattleState = branch.BattleState,
                        SourceUnit = branch.SourcePreview, TargetUnit = branch.TargetPreview,
                        RootDamageState = branch.RootDamageState,
                    });
            }
        }
        return CombineDamagePreviewCores(workingSet, cores, continuations);
    }
}
