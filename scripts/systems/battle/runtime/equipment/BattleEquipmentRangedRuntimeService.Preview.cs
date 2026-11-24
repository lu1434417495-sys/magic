using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentRangedRuntimeService
{
    private readonly record struct RangedPreviewDamageTotals(
        int Expected,
        int Minimum,
        int Maximum
    );

    private BattleEquipmentRangedDamagePreview BuildCanonicalSupplementPreview(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command,
        IReadOnlyList<CombatEffectDefinition> effects,
        IReadOnlyList<StringName> originalTargetIds,
        BattlePreview preview
    )
    {
        if (
            source == null
            || command?.Qualified != true
            || _damageResolver == null
            || _runtime?.GetState() == null
        )
        {
            return new BattleEquipmentRangedDamagePreview();
        }

        int nativeMultiplierPercent = 100;
        foreach (BattleEquipmentRangedModifierSource modifierSource in command.Sources)
        {
            if (IsSourceActive(source, modifierSource))
            {
                nativeMultiplierPercent = Math.Max(
                    nativeMultiplierPercent,
                    modifierSource.Modifier?.MainDirectDamageMultiplierPercent ?? 100
                );
            }
        }

        var originalTargets = new HashSet<StringName>(
            originalTargetIds ?? Array.Empty<StringName>()
        );
        var targetIds = new List<StringName>();
        var seen = new HashSet<StringName>();
        foreach (StringName targetId in originalTargetIds ?? Array.Empty<StringName>())
        {
            if (targetId != "" && seen.Add(targetId))
                targetIds.Add(targetId);
        }
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Scatter)
        {
            foreach (StringName targetId in command.ScatterTargetUnitIds)
            {
                if (targetId != "" && seen.Add(targetId))
                    targetIds.Add(targetId);
            }
        }

        int previewStageCount = Math.Max(preview?.hit_preview?.StageCount ?? 0, 1);
        var targets = new List<BattleEquipmentRangedTargetDamagePreview>();
        int totalExpected = 0;
        int totalMinimum = 0;
        int totalMaximum = 0;
        foreach (StringName targetId in targetIds)
        {
            if (
                !_runtime.GetState().TryGetUnitTyped(targetId, out BattleUnitState target)
                || !IsLegalEnemy(source, target)
            )
            {
                continue;
            }

            bool receivesMainDamage = originalTargets.Contains(targetId);
            RangedPreviewDamageTotals baseline = ResolveTargetPreviewSequence(
                source,
                target,
                command,
                effects,
                receivesMainDamage,
                includeEquipmentRangedEffects: false,
                previewStageCount: previewStageCount
            );
            RangedPreviewDamageTotals augmented = ResolveTargetPreviewSequence(
                source,
                target,
                command,
                effects,
                receivesMainDamage,
                includeEquipmentRangedEffects: true,
                previewStageCount: previewStageCount
            );

            int onHitExpected = Math.Max(augmented.Expected - baseline.Expected, 0);
            int onHitMinimum = Math.Max(augmented.Minimum - baseline.Minimum, 0);
            int onHitMaximum = Math.Max(augmented.Maximum - baseline.Maximum, 0);
            targets.Add(
                new BattleEquipmentRangedTargetDamagePreview(
                    targetId,
                    onHitExpected,
                    onHitMinimum,
                    onHitMaximum
                )
            );
            totalExpected = SaturatingAdd(totalExpected, onHitExpected);
            totalMinimum = SaturatingAdd(totalMinimum, onHitMinimum);
            totalMaximum = SaturatingAdd(totalMaximum, onHitMaximum);
        }

        return new BattleEquipmentRangedDamagePreview
        {
            NativeMainDamageMultiplierPercent = Math.Max(nativeMultiplierPercent, 100),
            Targets = targets.AsReadOnly(),
            IncrementalExpectedHpDamage = totalExpected,
            IncrementalMinimumHpDamage = totalMinimum,
            IncrementalMaximumHpDamage = totalMaximum,
        };
    }

    private RangedPreviewDamageTotals ResolveTargetPreviewSequence(
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentRangedCommandState command,
        IReadOnlyList<CombatEffectDefinition> effects,
        bool receivesMainDamage,
        bool includeEquipmentRangedEffects,
        int previewStageCount
    )
    {
        int expected = ResolveTargetPreviewSequence(
            source,
            target,
            command,
            effects,
            receivesMainDamage,
            includeEquipmentRangedEffects,
            previewStageCount,
            BattleDamagePreviewRollMode.Average
        );
        int minimum = ResolveTargetPreviewSequence(
            source,
            target,
            command,
            effects,
            receivesMainDamage,
            includeEquipmentRangedEffects,
            previewStageCount,
            BattleDamagePreviewRollMode.Minimum
        );
        int maximum = ResolveTargetPreviewSequence(
            source,
            target,
            command,
            effects,
            receivesMainDamage,
            includeEquipmentRangedEffects,
            previewStageCount,
            BattleDamagePreviewRollMode.Maximum
        );
        return new RangedPreviewDamageTotals(expected, minimum, maximum);
    }

    private int ResolveTargetPreviewSequence(
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentRangedCommandState command,
        IReadOnlyList<CombatEffectDefinition> effects,
        bool receivesMainDamage,
        bool includeEquipmentRangedEffects,
        int previewStageCount,
        BattleDamagePreviewRollMode rollMode
    )
    {
        BattleDamagePreviewWorkingSet workingSet =
            BattleDamagePreviewWorkingSet.CreateDetached(source, target, _runtime?.GetState());
        BattleUnitState workingSource = workingSet?.SourcePreview;
        BattleUnitState workingTarget = workingSet?.TargetPreview;
        if (workingSource == null || workingTarget == null)
            return 0;

        if (!includeEquipmentRangedEffects)
            workingSource.EquipmentRangedCommandState = null;
        BattleEquipmentRangedCommandState workingCommand =
            workingSource.EquipmentRangedCommandState;
        int startingHp = Math.Max(workingTarget.GetCurrentHp(), 0);

        if (receivesMainDamage && HasAnyLivingPreviewTarget(workingSet))
        {
            DamageResolutionContext mainContext = DamageResolutionContext
                .ForSkill(command.SkillId)
                .WithBattleState(workingSet.BattleState)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
            IReadOnlyList<IReadOnlyList<CombatEffectDefinition>> mainDamageGroups =
                BuildMainPreviewDamageEffectGroups(effects, previewStageCount);
            for (int groupIndex = 0; groupIndex < mainDamageGroups.Count; groupIndex++)
            {
                if (!HasAnyLivingPreviewTarget(workingSet))
                    break;
                foreach (CombatEffectDefinition effect in mainDamageGroups[groupIndex])
                {
                    if (!HasAnyLivingPreviewTarget(workingSet))
                        break;
                    // A damage effect and its conditional weapon-dice event are one native
                    // segment. Equipment supplements run only after the whole first group.
                    PreviewDamageEffect(workingSet, effect, mainContext, rollMode);
                }
                if (
                    groupIndex == 0
                    && includeEquipmentRangedEffects
                    && workingCommand?.Qualified == true
                    && HasAnyLivingPreviewSource(workingSet)
                    && WeaponSourceStillValid(workingSource, workingCommand)
                )
                {
                    ApplyMarkPreview(
                        workingSet,
                        workingSource,
                        workingSet.TargetPreview,
                        workingCommand,
                        mainDamageGroups[groupIndex],
                        rollMode
                    );
                    ApplyFirstHitBonusPreview(
                        workingSet,
                        workingSource,
                        workingSet.TargetPreview,
                        workingCommand,
                        rollMode
                    );
                }
            }
        }

        if (
            includeEquipmentRangedEffects
            && workingCommand?.Qualified == true
            && HasAnyLivingPreviewSource(workingSet)
            && HasAnyLivingPreviewTarget(workingSet)
            && WeaponSourceStillValid(workingSource, workingCommand)
            && TargetReceivesVolley(workingCommand, workingSet.TargetPreview.unit_id)
        )
        {
            ApplyVolleyPreview(
                workingSet,
                workingSource,
                workingSet.TargetPreview,
                workingCommand,
                rollMode
            );
        }

        return Math.Max(startingHp - ResolveWeightedPreviewTargetHp(workingSet), 0);
    }

    private static IReadOnlyList<IReadOnlyList<CombatEffectDefinition>>
        BuildMainPreviewDamageEffectGroups(
        IReadOnlyList<CombatEffectDefinition> effects,
        int previewStageCount
    )
    {
        CombatEffectDefinition repeatEffect = null;
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
        {
            if (
                effect?.EffectKind is BattleEffectKind.RepeatAttackUntilFail
                    or BattleEffectKind.FixedRepeatAttack
            )
            {
                repeatEffect = effect;
                break;
            }
        }

        if (repeatEffect == null)
        {
            return new[]
            {
                (IReadOnlyList<CombatEffectDefinition>)(effects
                    ?? Array.Empty<CombatEffectDefinition>())
                    .Where(static effect => effect?.EffectKind == BattleEffectKind.Damage)
                    .ToArray(),
            };
        }

        List<CombatEffectDefinition> baseEffects =
            BattleRepeatAttackEffectRules.CollectBaseEffects(effects);
        BattleRepeatAttackEffectRules.RuntimeParameters parameters =
            BattleRepeatAttackEffectRules.RuntimeParameters.FromEffect(repeatEffect);
        int stageCount = Math.Clamp(
            previewStageCount,
            1,
            BattleRepeatAttackEffectRules.StageGuard
        );
        var result = new List<IReadOnlyList<CombatEffectDefinition>>(stageCount);
        for (int stageIndex = 0; stageIndex < stageCount; stageIndex++)
        {
            result.Add(
                BattleRepeatAttackEffectRules
                    .BuildStageEffects(
                        baseEffects,
                        parameters.GetStageDamagePercent(stageIndex)
                    )
                    .Where(static effect => effect?.EffectKind == BattleEffectKind.Damage)
                    .ToArray()
            );
        }
        return result;
    }

    private void PreviewDamageEffect(
        BattleDamagePreviewWorkingSet workingSet,
        CombatEffectDefinition effect,
        DamageResolutionContext context,
        BattleDamagePreviewRollMode rollMode
    )
    {
        if (effect == null || !HasAnyLivingPreviewTarget(workingSet))
            return;
        _damageResolver.PreviewDamageEffectOnWorkingSetTyped(
            workingSet,
            effect,
            context,
            rollMode,
            BattleDamagePreviewSaveMode.Expected
        );
        if (
            HasAnyLivingPreviewTarget(workingSet)
            && (effect.BonusWeaponDiceMultiplier > 0 || effect.BonusDamageSeparateEvent)
        )
        {
            _damageResolver.PreviewDamageEffectOnWorkingSetTyped(
                workingSet,
                effect,
                context,
                rollMode,
                BattleDamagePreviewSaveMode.Expected,
                conditionalBonusOnly: true
            );
        }
    }

    private void ApplyMarkPreview(
        BattleDamagePreviewWorkingSet workingSet,
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentRangedCommandState command,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleDamagePreviewRollMode rollMode
    )
    {
        DamageResolutionContext markContext = DamageResolutionContext
            .ForSkill(MarkSkillId)
            .WithBattleState(workingSet.BattleState)
            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus)
            .WithDamageMultiplierPolicy(BattleDamageMultiplierPolicy.Normal);
        BattleEquipmentRangedMarkSnapshot mark = ResolveConsumableMark(
            source,
            target,
            command,
            markContext
        );
        if (mark == null)
            return;

        EquipmentRangedModifierDefinition modifier = mark.Source.Modifier;
        CombatEffectDefinition markEffect = BuildDiceDamageEffect(
            modifier.MarkBonusDice,
            modifier.MarkDamageTag,
            ResolveMarkFlatBonus(source, command)
        ).WithPreResistanceDamageMultiplier(
            Math.Max(FirstDamageEffect(effects)?.PreResistanceDamageMultiplier ?? 1.0, 0.0)
        );
        PreviewDamageEffect(workingSet, markEffect, markContext, rollMode);
        CommitPreviewMarkConsumption(source, command, mark);
    }

    private void ApplyFirstHitBonusPreview(
        BattleDamagePreviewWorkingSet workingSet,
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentRangedCommandState command,
        BattleDamagePreviewRollMode rollMode
    )
    {
        if (!command.TryCommitFirstHitBonus(target.unit_id))
            return;
        BattleEquipmentRangedModifierSource bonusSource =
            ResolveBestFirstHitBonusSource(source, command);
        if (bonusSource?.Modifier?.FirstHitBonusDice == null)
            return;

        DamageResolutionContext context = DamageResolutionContext
            .ForSkill(EchoSkillId)
            .WithBattleState(workingSet.BattleState)
            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus)
            .WithDamageMultiplierPolicy(BattleDamageMultiplierPolicy.FixedEquipmentSupplement);
        PreviewDamageEffect(
            workingSet,
            BuildDiceDamageEffect(
                bonusSource.Modifier.FirstHitBonusDice,
                bonusSource.Modifier.BonusDamageTag,
                0
            ),
            context,
            rollMode
        );
    }

    private static void CommitPreviewMarkConsumption(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command,
        BattleEquipmentRangedMarkSnapshot mark
    )
    {
        // The command clone still carries the live EventBatch reference. Preview must only
        // advance its detached combat state, without logging or invalidating live owners.
        command.CommitConsumedMark(mark.SourceStateKey);
        if (
            source.EquipmentRangedRuntimeState.TryGet(
                mark.SourceStateKey,
                out BattleEquipmentRangedSourceRuntimeState state
            )
            && state.MarkTargetUnitId == mark.TargetUnitId
            && state.MarkExpiresAtTu == mark.ExpiresAtTu
        )
        {
            state.MarkTargetUnitId = "";
            state.MarkExpiresAtTu = 0;
        }
    }

    private void ApplyVolleyPreview(
        BattleDamagePreviewWorkingSet workingSet,
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentRangedCommandState command,
        BattleDamagePreviewRollMode rollMode
    )
    {
        BattleEquipmentRangedModifierSource selected =
            ResolveSelectedAugmentSource(source, command);
        if (selected?.Modifier == null)
            return;
        bool enhanced = IsEnhanced(source);
        DiceExpressionDefinition dice = command.AugmentMode switch
        {
            BattleEquipmentRangedAugmentMode.Focus when enhanced =>
                selected.Modifier.EnhancedFocusDice ?? selected.Modifier.FocusDice,
            BattleEquipmentRangedAugmentMode.Focus => selected.Modifier.FocusDice,
            BattleEquipmentRangedAugmentMode.Scatter when enhanced =>
                selected.Modifier.EnhancedScatterDice ?? selected.Modifier.ScatterDice,
            BattleEquipmentRangedAugmentMode.Scatter => selected.Modifier.ScatterDice,
            _ => null,
        };
        if (dice == null)
            return;

        DamageResolutionContext context = DamageResolutionContext
            .ForSkill(VolleySkillId)
            .WithBattleState(workingSet.BattleState)
            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus)
            .WithDamageMultiplierPolicy(BattleDamageMultiplierPolicy.FixedEquipmentSupplement);
        PreviewDamageEffect(
            workingSet,
            BuildDiceDamageEffect(dice, selected.Modifier.BonusDamageTag, 0),
            context,
            rollMode
        );
    }

    private static bool TargetReceivesVolley(
        BattleEquipmentRangedCommandState command,
        StringName targetId
    )
    {
        if (command == null || targetId == "" || command.AnchorTargetUnitId == "")
            return false;
        return command.AugmentMode switch
        {
            BattleEquipmentRangedAugmentMode.Focus => targetId == command.AnchorTargetUnitId,
            BattleEquipmentRangedAugmentMode.Scatter =>
                targetId == command.AnchorTargetUnitId
                || command.ScatterTargetUnitIds.Contains(targetId),
            _ => false,
        };
    }

    private static bool HasAnyLivingPreviewSource(BattleDamagePreviewWorkingSet workingSet)
    {
        if (workingSet == null)
            return false;
        if (!workingSet.HasContinuationState)
            return workingSet.SourcePreview?.IsAlive() == true;
        foreach (BattleFatalInterceptPreviewBranch branch in workingSet.ContinuationBranches)
        {
            if (branch?.ProbabilityBasisPoints > 0 && branch.SourceUnit?.IsAlive() == true)
                return true;
        }
        return false;
    }

    private static bool HasAnyLivingPreviewTarget(BattleDamagePreviewWorkingSet workingSet)
    {
        if (workingSet == null)
            return false;
        if (!workingSet.HasContinuationState)
            return workingSet.TargetPreview?.IsAlive() == true;
        foreach (BattleFatalInterceptPreviewBranch branch in workingSet.ContinuationBranches)
        {
            if (branch?.ProbabilityBasisPoints > 0 && branch.TargetUnit?.IsAlive() == true)
                return true;
        }
        return false;
    }

    private static int ResolveWeightedPreviewTargetHp(
        BattleDamagePreviewWorkingSet workingSet
    )
    {
        if (workingSet == null)
            return 0;
        if (!workingSet.HasContinuationState)
            return Math.Max(workingSet.TargetPreview?.GetCurrentHp() ?? 0, 0);

        long weightedHp = 0;
        foreach (BattleFatalInterceptPreviewBranch branch in workingSet.ContinuationBranches)
        {
            weightedHp += (long)Math.Max(branch?.TargetUnit?.GetCurrentHp() ?? 0, 0)
                * Math.Clamp(branch?.ProbabilityBasisPoints ?? 0, 0, 10000);
        }
        return (int)Math.Clamp(
            Math.Round(weightedHp / 10000.0),
            0.0,
            int.MaxValue
        );
    }

    private static int SaturatingAdd(int left, int right) =>
        (int)Math.Min((long)Math.Max(left, 0) + Math.Max(right, 0), int.MaxValue);
}
