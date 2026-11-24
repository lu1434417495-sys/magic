using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleSkillPreviewBridgeService
{
    private sealed class EquipmentRangedPreviewScope : IDisposable
    {
        private readonly BattleEquipmentRangedRuntimeService _service;
        private BattleUnitState _source;

        internal EquipmentRangedPreviewScope(
            BattleEquipmentRangedRuntimeService service,
            BattleUnitState source
        )
        {
            _service = service;
            _source = source;
        }

        public void Dispose()
        {
            BattleUnitState source = _source;
            _source = null;
            if (source != null)
            {
                _service?.SealCommand(source);
            }
        }
    }

    bool IBattleSkillPreviewRuntimePort.TryBeginMeleePreview(
        BattleUnitState detachedActor,
        BattleCommand command,
        out StringName blockReason
    )
    {
        blockReason = "";
        BattleEquipmentAbilityRuntimeService service = _runtime?.GetEquipmentAbilityRuntimeService();
        if (service == null)
        {
            return true;
        }
        return service.BeginMeleeCommand(detachedActor, command, _runtime._state, out blockReason) != 0;
    }

    bool IBattleSkillPreviewRuntimePort.TryQuoteHuntCapturePreview(
        BattleUnitState detachedActor,
        BattleCommand command,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> policyEffects,
        out BattleHuntCaptureQuote quote
    )
    {
        quote = null;
        if (_runtime == null)
        {
            return false;
        }
        return BattleEquipmentHuntRules.IsCaptureCommand(command, skill, policyEffects)
            && BattleEquipmentHuntRules.TryQuoteCapture(
                _runtime._state,
                _runtime.GetGridService(),
                detachedActor,
                command,
                out quote
            );
    }

    BattleEquipmentSpellCast IBattleSkillPreviewRuntimePort.CaptureEquipmentSpellPreviewCast(
        BattleUnitState detachedActor,
        BattleCommand command,
        SkillDefinition skill,
        BattleSkillResolutionPolicy policy
    ) => _runtime?._skill_orchestrator?.CaptureEquipmentInsightCommandCast(
        detachedActor,
        command,
        skill,
        policy
    );

    bool IBattleSkillPreviewRuntimePort.IsEquipmentSpellOptionalAvailable(
        BattleEquipmentSpellCast cast,
        BattleUnitState detachedActor
    ) => BattleEquipmentSpellRules.OptionalAvailable(
        cast,
        detachedActor,
        _runtime?._state?.GetEnvironmentSnapshot()?.WorldStep ?? -1,
        _runtime?._state
    );

    bool IBattleSkillPreviewRuntimePort.TryBeginEquipmentRangedPreview(
        BattleUnitState detachedActor,
        BattleCommand command,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> policyEffects,
        out IDisposable scope
    )
    {
        scope = null;
        BattleEquipmentRangedRuntimeService service = _runtime?._equipmentRangedRuntimeService;
        if (service == null)
        {
            return true;
        }
        if (!service.BeginCommand(detachedActor, command, skill, policyEffects, null, preview: true))
        {
            return false;
        }
        scope = new EquipmentRangedPreviewScope(service, detachedActor);
        return true;
    }

    void IBattleSkillPreviewRuntimePort.ApplyEquipmentRangedPreview(
        BattleUnitState detachedActor,
        IReadOnlyList<CombatEffectDefinition> effectiveEffects,
        BattlePreview preview
    ) => _runtime?._equipmentRangedRuntimeService?.ApplyPreview(
        detachedActor,
        effectiveEffects,
        preview
    );

    bool IBattleSkillPreviewRuntimePort.HasEquipmentDamageBindings(BattleUnitState detachedActor)
    {
        BattleEquipmentAbilityRuntimeService service = _runtime?.GetEquipmentAbilityRuntimeService();
        if (service == null || detachedActor == null)
        {
            return false;
        }
        return service.CollectActiveBindings(detachedActor).Any(active =>
            active.Binding.GetProfiles<EquipmentDamageResonanceDefinition>().Count > 0
            || active.Binding.Reactions.Any(reaction =>
                reaction.Actions.Any(action =>
                    action.PayloadDefinition is AddDamageDiceActionPayloadDefinition dice
                    && !dice.Subtract
                )
            )
        );
    }

    bool IBattleSkillPreviewRuntimePort.RequiresCommandScopedDamagePreview(
        BattleUnitState detachedActor,
        IReadOnlyList<StringName> targetIds
    )
    {
        BattleDamageResolver resolver = _runtime?.GetDamageResolver();
        BattleState state = _runtime?._state;
        if (resolver == null || state == null)
        {
            return false;
        }
        bool hasImmunityRecovery = targetIds == null
            ? resolver.HasImmunityRecoveryPreview(state)
            : resolver.HasImmunityRecoveryPreview(state, targetIds);
        return resolver.RequiresCommandScopedPreview(detachedActor, state)
            || hasImmunityRecovery;
    }

    bool IBattleSkillPreviewRuntimePort.HasRelevantDefensePreview(IReadOnlyList<StringName> targetIds) =>
        _runtime?._state != null
        && (
            targetIds == null
                ? BattleEquipmentDefenseCommandPreviewRules.HasRelevantDefense(_runtime._state)
                : BattleEquipmentDefenseCommandPreviewRules.HasRelevantDefense(_runtime._state, targetIds)
        );

    int IBattleSkillPreviewRuntimePort.ResolveRepeatAttackPreviewStageCount(
        BattleUnitState detachedActor,
        SkillDefinition skill,
        CombatEffectDefinition repeatEffect
    ) => BattleRepeatAttackResolver.resolve_repeat_attack_preview_stage_count(
        detachedActor,
        skill,
        repeatEffect
    );

    bool IBattleSkillPreviewRuntimePort.IsBonusStepEligibleCommand(BattleCommand command) =>
        _runtime?.IsBonusStepEligibleCommand(command) == true;

    BattleAmbushCommandPlan IBattleSkillPreviewRuntimePort.CaptureAmbushPreviewPlan(
        BattleUnitState detachedActor,
        SkillDefinition skill,
        bool ordinaryMeleeCommand
    ) => CaptureAmbushPreviewPlanInternal(detachedActor, skill, ordinaryMeleeCommand);

    BattleAttackActionContext IBattleSkillPreviewRuntimePort.BuildAmbushPreviewAction(
        BattleUnitState detachedActor,
        BattleCommand command,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        if (_runtime == null || detachedActor == null)
        {
            return null;
        }
        SkillDefinition skill = _runtime.GetSkillDefinitionTyped(command?.skill_id ?? new StringName(""));
        BattleAttackDeliveryKind delivery = BattleAttackDeliveryRules.Resolve(skill, effects, detachedActor);
        if (delivery == BattleAttackDeliveryKind.Unknown)
        {
            delivery = BattleAttackDeliveryKind.NonWeapon;
        }
        bool ordinary = _runtime.IsBonusStepEligibleCommand(command);
        var root = new BattleRootDamageCommandState(
            ambushActorId: detachedActor.unit_id,
            ambushPlan: CaptureAmbushPreviewPlanInternal(detachedActor, skill, ordinary)
        )
        {
            OrdinaryMeleeCommand = ordinary,
        };
        root.RegisterMovementAttackPlan(
            detachedActor.unit_id,
            BattleEquipmentMovementAttackRules.CapturePlan(
                _runtime._state,
                detachedActor,
                ordinary && !BattleEquipmentSpellRules.IsNormalSpell(skill)
            )
        );
        return new BattleAttackActionContext(
            new BattleAttackActionId(1),
            1,
            BattleEffectOrigin.PlayerCommand(),
            delivery,
            root
        );
    }

    BattleDetachedPreviewState IBattleSkillPreviewRuntimePort.CreateDetachedPreviewState(
        BattleUnitState actorOverride
    ) => _runtime?._state == null
        ? null
        : BattleDetachedPreviewState.Create(_runtime._state, actorOverride);

    BattleDamagePreviewResult IBattleSkillPreviewRuntimePort.PreviewDamageEffectOnWorkingSet(
        BattleDamagePreviewWorkingSet workingSet,
        CombatEffectDefinition effect,
        DamageResolutionContext context,
        BattleDamagePreviewRollMode rollMode,
        BattleDamagePreviewSaveMode saveMode
    ) => _runtime?.GetDamageResolver()?.PreviewDamageEffectOnWorkingSetTyped(
        workingSet,
        effect,
        context,
        rollMode,
        saveMode
    );

    BattleEquipmentDefenseCommandProjection IBattleSkillPreviewRuntimePort.ResolveDefenseScenarioPreview(
        BattleUnitState detachedActor,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        IReadOnlyList<StringName> targetIds,
        BattleDamagePreviewRollMode rollMode,
        int fixedSaveRoll,
        int stages,
        bool hasAttackCheck,
        BattleAmbushCommandPlan ambushPlan
    ) => _runtime == null
        ? null
        : BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(
            _runtime._state,
            detachedActor,
            skill,
            effects,
            targetIds,
            _runtime.GetDamageResolver(),
            _runtime.GetGridService(),
            rollMode,
            fixedSaveRoll,
            stages,
            hasAttackCheck,
            ambushPlan: ambushPlan
        );

    BattleEquipmentDefenseCommandProjection IBattleSkillPreviewRuntimePort.ResolveDefenseExpectedPreview(
        BattleUnitState detachedActor,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        IReadOnlyList<StringName> targetIds,
        int stages,
        bool hasAttackCheck,
        BattleAmbushCommandPlan ambushPlan,
        AttackPreviewData hitProbabilities,
        bool resolveRandomChain,
        int randomChainAttempts,
        IReadOnlyDictionary<StringName, IReadOnlyList<CombatEffectDefinition>> plannedEffects
    ) => _runtime == null
        ? null
        : BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(
            _runtime._state,
            detachedActor,
            skill,
            effects,
            targetIds,
            _runtime.GetDamageResolver(),
            _runtime.GetGridService(),
            stages,
            hasAttackCheck,
            ambushPlan: ambushPlan,
            hitProbabilities: hitProbabilities,
            resolveRandomChain: resolveRandomChain,
            randomChainAttempts: randomChainAttempts,
            plannedEffects: plannedEffects
        );

    BattleStealthBenefitPreview IBattleSkillPreviewRuntimePort.BuildStealthBenefitPreview(
        BattleUnitState detachedActor,
        StringName skillId
    ) => _runtime == null
        ? default
        : BattleStealthBenefitPreviewRules.ForSkill(
            _runtime._state,
            _runtime.GetGridService(),
            detachedActor,
            skillId
        );

    BattleAmbushPreparationPreview IBattleSkillPreviewRuntimePort.BuildAmbushPreparationPreview(
        BattleUnitState detachedActor,
        SkillDefinition skill
    ) => _runtime == null
        ? default
        : BattleAmbushPreparationPreviewRules.Build(
            _runtime._state,
            _runtime.GetGridService(),
            _runtime.GetDamageResolver(),
            _runtime.GetEquipmentAbilityRuntimeService(),
            _runtime.GetSkillDefinitionTyped,
            detachedActor,
            skill
        );

    BattleEquipmentRitualAttackEffects IBattleSkillPreviewRuntimePort.CaptureRitualAttackPreview(
        BattleUnitState detachedActor,
        StringName targetUnitId,
        StringName skillId
    ) => _runtime?._state == null
        ? default
        : BattleEquipmentRitualAttackPreviewRules.Capture(
            _runtime._state,
            detachedActor,
            _runtime._state.GetUnit(targetUnitId),
            _runtime._state.timeline?.current_tu ?? 0,
            skillId
        );

    BattleRitualPreviewSequenceResult IBattleSkillPreviewRuntimePort.ResolveRitualPreviewSequence(
        BattleUnitState detachedActor,
        StringName targetUnitId,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleEquipmentRitualAttackEffects riders,
        BattleDamagePreviewRollMode mode
    )
    {
        BattleState state = _runtime?._state;
        BattleUnitState target = state?.GetUnit(targetUnitId);
        BattleDamagePreviewWorkingSet working = BattleDamagePreviewWorkingSet.CreateDetached(
            detachedActor,
            target,
            state
        );
        if (working == null)
        {
            return default;
        }
        BattleUnitState source = working.SourcePreview;
        BattleUnitState victim = working.TargetPreview;
        BattleAttackDeliveryKind delivery = BattleAttackDeliveryRules.Resolve(skill, effects, source);
        if (delivery == BattleAttackDeliveryKind.Unknown)
        {
            delivery = BattleAttackDeliveryKind.NonWeapon;
        }
        var action = new BattleAttackActionContext(
            new BattleAttackActionId(1),
            1,
            BattleEffectOrigin.PlayerCommand(),
            delivery,
            working.RootDamageState
        );
        DamageResolutionContext context = DamageResolutionContext.ForSkill(skill.SkillId)
            .WithBattleState(working.BattleState)
            .WithAttackAction(action)
            .WithAttackCheck()
            .WithDetachedPreviewMode()
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        BattleDamageResolver resolver = _runtime.GetDamageResolver();
        if (!resolver.TryResolveIncomingAttackSpatialReactionPreview(working, skill, effects, context))
        {
            return default;
        }
        using var defense = BattleEquipmentDefenseEventRules.Begin(
            action,
            working.BattleState,
            source,
            new[] { victim },
            _runtime.GetGridService()
        );
        if (
            BattleEquipmentDefenseEventRules.TryCancelHit(
                working.BattleState,
                _runtime.GetGridService(),
                source,
                victim,
                action,
                BattleDamageOriginKind.MainDirectEffect
            )
        )
        {
            return default;
        }
        int primaryDamage = 0;
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
        {
            if (effect?.EffectKind == BattleEffectKind.Damage)
            {
                primaryDamage += resolver.PreviewDamageEffectOnWorkingSetTyped(
                    working,
                    effect,
                    context,
                    mode,
                    BattleDamagePreviewSaveMode.Expected
                )?.HpDamage ?? 0;
            }
        }
        int damage = 0;
        if (riders.Preparation != null)
        {
            damage = resolver.PreviewDamageEffectOnWorkingSetTyped(
                working,
                riders.Preparation,
                DamageResolutionContext.ForSkill(skill.SkillId)
                    .WithBattleState(working.BattleState)
                    .WithAttackAction(action)
                    .WithDetachedPreviewMode()
                    .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus),
                mode,
                BattleDamagePreviewSaveMode.Expected
            )?.HpDamage ?? 0;
        }
        int StatusProbability(
            BattleUnitState branchSource,
            BattleUnitState branchTarget,
            BattleState branchState
        )
        {
            if (
                riders.OnHitStatus == null
                || branchSource?.IsAlive() != true
                || branchTarget?.IsAlive() != true
            )
            {
                return 0;
            }
            BattleSaveProbabilityResult save = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                branchSource,
                branchTarget,
                riders.OnHitStatus,
                resolver.AttachEquipmentSaveModifierPorts(
                    BattleSaveContext.ForSkill(skill.SkillId),
                    branchState,
                    isPreview: true,
                    origin: BattleDamageOriginKind.EquipmentBonus
                )
            );
            return save.Immune || !save.HasSave ? 0 : 10000 - save.SuccessProbabilityBasisPoints;
        }
        long probability = working.HasContinuationState
            ? working.ContinuationBranches.Sum(branch =>
                (long)branch.ProbabilityBasisPoints
                * StatusProbability(branch.SourceUnit, branch.TargetUnit, branch.BattleState)
            ) / 10000L
            : StatusProbability(working.SourcePreview, working.TargetPreview, working.BattleState);
        return new BattleRitualPreviewSequenceResult(
            damage,
            (int)Math.Clamp(probability, 0, 10000),
            primaryDamage + damage
        );
    }

    BattleSkillExpectedOutcomePreview IBattleSkillPreviewRuntimePort.BuildExpectedOutcomePreview(
        BattleUnitState detachedActor,
        SkillDefinition skill,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int skillLevel,
        BattleAmbushCommandPlan ambushPlan
    )
    {
        if (_runtime?._state == null || detachedActor == null || preview == null)
        {
            return null;
        }
        return BattleSkillExpectedOutcomeCalculator.Build(
            new BattleSkillExpectedOutcomeRequest
            {
                State = _runtime._state,
                GridService = _runtime.GetGridService(),
                DamageResolver = _runtime.GetDamageResolver(),
                SourceUnit = detachedActor,
                SkillDefinition = skill,
                Command = command,
                Preview = preview,
                EffectDefinitions = effectDefinitions,
                SkillLevel = skillLevel,
                SkillDefinitions = _runtime._skillDefinitionIndex,
                ItemDefinitions = _runtime.GetItemDefIndexTyped(),
                BarrierProfileDefinitions = _runtime._barrierProfileIndex,
                EquipmentAbilityBindings = _runtime.GetEquipmentAbilityBindingIndexTyped(),
                ActorAlreadyHasActiveAugmentScope = true,
                AmbushPlanOverride = ambushPlan,
            }
        );
    }

    private BattleAmbushCommandPlan CaptureAmbushPreviewPlanInternal(
        BattleUnitState detachedActor,
        SkillDefinition skill,
        bool ordinaryMeleeCommand
    )
    {
        if (_runtime?._state == null || detachedActor == null)
        {
            return null;
        }
        var unseen = new Dictionary<StringName, bool>();
        BattleGridService grid = _runtime.GetGridService();
        foreach (BattleUnitState unit in _runtime._state.GetUnitsTyped())
        {
            if (unit.faction_id != "" && unit.faction_id != detachedActor.faction_id)
            {
                unseen[unit.unit_id] = BattleConcealmentRules.CaptureQualification(
                    _runtime._state,
                    grid,
                    detachedActor,
                    unit
                ).HasUnseenQualification;
            }
        }
        return _runtime.GetEquipmentAbilityRuntimeService().CaptureAmbushPlan(
            _runtime._state,
            detachedActor,
            unseen,
            _runtime._state.active_unit_id == detachedActor.unit_id
                && skill?.LearnSourceKind != SkillLearnSourceKind.Internal
                && !BattleEquipmentSpellRules.IsNormalSpell(skill),
            ordinaryMeleeCommand
        );
    }
}
