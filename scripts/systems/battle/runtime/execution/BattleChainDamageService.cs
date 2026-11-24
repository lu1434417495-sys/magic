using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleChainDamageService
{
    private WeakReference<IBattleSkillExecutionRuntimePort> _runtimeRef;
    private BattleSkillExecutionOrchestrator _owner;

    private IBattleSkillExecutionRuntimePort _runtime
    {
        get =>
            _runtimeRef != null
            && _runtimeRef.TryGetTarget(out IBattleSkillExecutionRuntimePort runtime)
                ? runtime
                : null;
        set =>
            _runtimeRef =
                value != null ? new WeakReference<IBattleSkillExecutionRuntimePort>(value) : null;
    }

    private IBattleSkillExecutionRuntimePort Runtime => _runtime;

    internal void Setup(
        IBattleSkillExecutionRuntimePort runtime,
        BattleSkillExecutionOrchestrator owner
    )
    {
        _runtime = runtime;
        _owner = owner;
    }

    internal void DisposeRuntime()
    {
        _runtime = null;
        _owner = null;
    }

    internal BattlePreparedChainDamage BuildPreparedPlan(
        BattleUnitState sourceUnit, BattleUnitState primaryTarget, SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions, bool backlashTriggered
    ) => BattleChainDamagePreparationRules.BuildPreparedPlan(Runtime?.GetState(), sourceUnit, primaryTarget, skillDefinition, effectDefinitions, backlashTriggered);

    internal void _apply_chain_damage_effects(
        BattleUnitState sourceUnit,
        BattleUnitState primaryTarget,
        SkillDefinition skillDefinition,
        BattlePreparedChainDamage preparedChain,
        AttackEffectResolutionResult primaryResolution,
        BattleEventBatch batch,
        string skillSubject,
        CombatCastVariantDefinition castVariantDefinition = null,
        BattleChainPresentationCapture chainPresentation = null,
        BattleAttackActionContext actionContext = null
    )
    {
        if (
            !primaryResolution.Applied
            || preparedChain == null
            || !preparedChain.IsConfigured
            || preparedChain.Plan.Hops.Count == 0
        )
            return;
        ArgumentNullException.ThrowIfNull(skillDefinition);
        if (skillDefinition.SkillId == new StringName(""))
        {
            throw new ArgumentException(
                "applied chain damage requires a non-empty skill id",
                nameof(skillDefinition)
            );
        }
        BattleDamageResolver damageResolver = Runtime?.GetDamageResolver();
        BattleSkillMasteryService skillMasteryService = Runtime?.GetSkillMasteryService();
        BattleRatingSystem ratingSystem = Runtime?.GetBattleRatingSystem();
        BattleState state = _owner.RtState();
        foreach (BattleChainDamageHopPlan hop in preparedChain.Plan.Hops)
        {
            BattleUnitState chainTarget = state?.GetAliveUnit(hop.TargetUnitId);
            if (chainTarget == null)
                break;
            chainPresentation?.BeginHop();
            BattleActionUnitSnapshot originBefore = chainPresentation?.SnapshotOrigin(hop.OriginUnitId);
            BattleActionUnitSnapshot targetBefore = chainPresentation?.Snapshot(chainTarget);
            BattleBarrierInteractionResult barrierResult =
                Runtime?.GetLayeredBarrierService()?.ResolveSkillBarrierInteractionBetweenCoordsResult(
                    sourceUnit,
                    hop.OriginCoord,
                    chainTarget,
                    hop.TargetCoord,
                    skillDefinition,
                    preparedChain.TargetEffects,
                    batch,
                    castVariantDefinition
                ) ?? new BattleBarrierInteractionResult(false, false);
            if (barrierResult.Blocked)
            {
                chainPresentation?.RecordHop(originBefore, targetBefore, chainTarget,
                    hop.OriginCoord, hop.TargetCoord, hop.OriginWasConductive, barrierResult);
                break;
            }

            using var defenseEvent = BattleEquipmentDefenseEventRules.Begin(actionContext, state, sourceUnit,
                new[] { chainTarget }, Runtime.GetGridService());
            AttackEffectResolutionResult chainResolution =
                damageResolver?.ResolveEffects(
                    sourceUnit,
                    chainTarget,
                    preparedChain.TargetEffects,
                    DamageResolutionContext
                        .ForSkill(skillDefinition?.SkillId ?? new StringName(""))
                        .WithBattleState(Runtime?.GetState())
                        .WithAttackAction(actionContext)
                        .WithSourceSkillLevel(
                            Math.Max(
                                sourceUnit.GetKnownSkillLevelTyped(
                                    skillDefinition?.SkillId ?? new StringName(""),
                                    fallback: 1
                                ),
                                1
                            )
                        )
                        .WithDamageOriginKind(
                            BattleDamageOriginContentRules.ResolveProducerOrigin(
                                BattleDamageOriginKind.MainDirectEffect,
                                sourceUnit,
                                chainTarget
                            )
                        )
                        .WithDamageApplicationHookContext(
                            batch,
                            Runtime?.CurrentEffectOriginForContingency
                                ?? BattleEffectOrigin.PlayerCommand()
                        )
                ) ?? new AttackEffectResolutionResult
                {
                    AttackCheck = new AttackCheckInput(
                        skillId: skillDefinition?.SkillId ?? new StringName("")
                    ),
                };
            chainPresentation?.RecordHop(originBefore, targetBefore, chainTarget,
                hop.OriginCoord, hop.TargetCoord, hop.OriginWasConductive, barrierResult, chainResolution);
            skillMasteryService?.RecordTargetResult(
                sourceUnit,
                chainTarget,
                skillDefinition,
                chainResolution
            );
            _owner.MarkAppliedStatusesForTurnTiming(
                chainTarget,
                chainResolution.StatusEffectIds
            );
            if (!chainResolution.Applied)
                continue;

            _owner._append_changed_unit_id(batch, sourceUnit.unit_id);
            _owner._append_changed_unit_id(batch, chainTarget.unit_id);
            _owner._append_changed_unit_coords(batch, chainTarget);
            _owner.append_result_source_status_effects(batch, sourceUnit, chainResolution);
            Runtime?.GetReportFormatter()?.AppendDamageResultLogLines(
                batch,
                $"{skillSubject} 的连锁闪电",
                chainTarget.display_name,
                chainResolution
            );
            foreach (StringName statusId in chainResolution.StatusEffectIds)
                batch.AddLogLine($"{chainTarget.display_name} 获得状态 {statusId}。");

            int chainDamage = chainResolution.Damage;
            int chainHealing = chainResolution.Healing;
            bool causedChainDefeat = !chainTarget.IsAlive();
            if (causedChainDefeat)
            {
                Runtime?.ApplyOnKillGainResourcesEffects(
                    sourceUnit,
                    chainTarget,
                    skillDefinition,
                    preparedChain.TargetEffects,
                    batch
                );
                Runtime?.HandleUnitDefeatedByRuntimeEffect(
                    chainTarget,
                    sourceUnit,
                    batch,
                    $"{chainTarget.display_name} 被击倒。",
                    new BattleDefeatHandlingOptions(
                        recordEnemyDefeatedAchievement: true,
                        killProvenance: BattleSkillExecutionOrchestrator.BuildWeaponAttackKillProvenance(
                            sourceUnit,
                            chainResolution,
                            skillDefinition?.SkillId ?? new StringName("")
                        )
                    )
                );
            }
            _owner._record_effect_metrics(
                sourceUnit,
                chainTarget,
                chainDamage,
                chainHealing,
                causedChainDefeat ? 1 : 0
            );
            ratingSystem?.RecordContributionFromUnits(
                sourceUnit,
                chainTarget,
                chainDamage,
                chainHealing,
                causedChainDefeat,
                new StringName("skill"),
                skillDefinition?.SkillId ?? new StringName("")
            );
        }
    }

}
