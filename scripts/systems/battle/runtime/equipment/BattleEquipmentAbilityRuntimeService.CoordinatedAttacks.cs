using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal bool CanExecuteCoordinatedGrantedSkill(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        StringName bindingId,
        StringName grantedActionId,
        StringName skillId,
        BattleState state = null
    )
    {
        BattleState resolvedState = state ?? _runtime?.GetState();
        if (sourceUnit == null || !CanExecutePreparedMovementGrantedSkill(sourceUnit, targetUnit, bindingId, grantedActionId, skillId, resolvedState))
            return false;
        foreach (ActiveEquipmentAbilityBinding active in CollectActiveBindings(sourceUnit))
        {
            EquipmentAbilityBindingDefinition binding = active.Binding;
            if (
                binding?.BindingId != bindingId
                || !BindingHasGrantedAction(binding, grantedActionId, skillId)
            )
            {
                continue;
            }
            foreach (
                EquipmentAbilityReactionDefinition reaction
                in binding.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>()
            )
            {
                if (
                    reaction?.Trigger != EquipmentAbilityTriggerKind.OnGrantedSkillUsed
                    || reaction.Timing != EquipmentAbilityTimingKind.AfterSkill
                )
                {
                    continue;
                }
                foreach (
                    EquipmentAbilityActionDefinition action
                    in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>()
                )
                {
                    if (
                        action?.Kind
                            != EquipmentAbilityActionKind.CoordinatedWeaponAttacks
                        || action.PayloadDefinition
                            is not CoordinatedWeaponAttacksActionPayloadDefinition payload
                    )
                    {
                        continue;
                    }
                    if (targetUnit == null)
                        return false;
                    if (
                        CollectCoordinatedAttackActors(
                            sourceUnit,
                            targetUnit,
                            active,
                            action,
                            payload,
                            resolvedState
                        ).Count < payload.MinActors
                    )
                    {
                        return false;
                    }
                }
            }
            return true;
        }
        return false;
    }

    private bool ResolveCoordinatedWeaponAttacksAction(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        CoordinatedWeaponAttacksActionPayloadDefinition payload,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        BattleState state = context?.BattleState ?? _runtime?.GetState();
        BattleUnitState commander = context?.SourceUnit;
        BattleUnitState target = context?.TargetUnit;
        if (
            state == null
            || commander?.IsAlive() != true
            || target?.IsAlive() != true
            || commander.faction_id == ""
            || target.faction_id == ""
            || commander.faction_id == target.faction_id
        )
        {
            EmitCoordinatedPreview(
                context,
                binding,
                action,
                applied: false,
                Array.Empty<BattleCoordinatedWeaponAttackPreview>()
            );
            return false;
        }

        IReadOnlyList<BattleUnitState> actors = CollectCoordinatedAttackActors(
            commander,
            target,
            activeBinding,
            action,
            payload,
            state
        );
        bool minimumSatisfied = actors.Count >= payload.MinActors;
        if (context.IsPreview)
        {
            IReadOnlyList<BattleCoordinatedWeaponAttackPreview> attacks =
                minimumSatisfied
                    ? BuildCoordinatedAttackPreviews(
                        actors,
                        target,
                        activeBinding,
                        binding,
                        action,
                        payload,
                        state
                    )
                    : Array.Empty<BattleCoordinatedWeaponAttackPreview>();
            EmitCoordinatedPreview(
                context,
                binding,
                action,
                minimumSatisfied,
                attacks
            );
            return minimumSatisfied;
        }
        if (!minimumSatisfied || context.Batch == null)
            return false;

        bool attempted = false;
        foreach (BattleUnitState frozenActor in actors)
        {
            if (!TryResolveCurrentCoordinatedSource(
                    commander,
                    activeBinding,
                    binding,
                    payload,
                    out ActiveEquipmentAbilityBinding currentSource))
            {
                break;
            }
            if (
                !state.TryGetUnitTyped(target.unit_id, out BattleUnitState currentTarget)
                || currentTarget?.IsAlive() != true
                || currentTarget.faction_id == commander.faction_id
            )
            {
                break;
            }
            if (
                !state.TryGetUnitTyped(frozenActor.unit_id, out BattleUnitState currentActor)
                || !IsCoordinatedActorBaseLegal(
                    currentActor,
                    commander,
                    currentTarget,
                    payload,
                    state
                )
            )
            {
                continue;
            }
            BattleImmediateWeaponAttackPlan plan = PrepareCoordinatedAttackPlan(
                currentActor,
                currentTarget,
                currentSource,
                binding,
                action,
                state
            );
            if (!IsCoordinatedAttackPlanLegal(plan, payload, state, formal: true))
                continue;

            using (_runtime.EffectExecutionContext.Push(BattleEffectOrigin.EquipmentAbility()))
            {
                _runtime.GetImmediateWeaponAttackService().Execute(
                    plan,
                    context.Batch
                );
            }
            attempted = true;
        }
        return attempted || payload.MinActors == 0;
    }

    private IReadOnlyList<BattleUnitState> CollectCoordinatedAttackActors(
        BattleUnitState commander,
        BattleUnitState target,
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityActionDefinition action,
        CoordinatedWeaponAttacksActionPayloadDefinition payload,
        BattleState state
    )
    {
        var candidates = new List<BattleUnitState>();
        if (
            state == null
            || commander == null
            || target == null
            || payload == null
            || payload.ActorSelector != new StringName("other_allies_near_source")
            || payload.TargetSelector != new StringName("selected_target")
        )
        {
            return candidates;
        }
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
        {
            if (
                !IsCoordinatedActorBaseLegal(candidate, commander, target, payload, state)
                || BattleGridDistanceService.GetDistanceBetweenUnits(commander, candidate)
                    > payload.ActorRadius
            )
            {
                continue;
            }
            BattleImmediateWeaponAttackPlan plan = PrepareCoordinatedAttackPlan(
                candidate,
                target,
                activeBinding,
                activeBinding.Binding,
                action,
                state
            );
            if (IsCoordinatedAttackPlanLegal(plan, payload, state, formal: false))
                candidates.Add(candidate);
        }
        candidates.Sort((left, right) =>
        {
            int distance = BattleGridDistanceService
                .GetDistanceBetweenUnits(commander, left)
                .CompareTo(BattleGridDistanceService.GetDistanceBetweenUnits(commander, right));
            return distance != 0
                ? distance
                : string.CompareOrdinal(left.unit_id.ToString(), right.unit_id.ToString());
        });
        int maximum = Math.Max(payload.MaxActors, 0);
        if (candidates.Count > maximum)
            candidates.RemoveRange(maximum, candidates.Count - maximum);
        return candidates.AsReadOnly();
    }

    private bool IsCoordinatedActorBaseLegal(
        BattleUnitState actor,
        BattleUnitState commander,
        BattleUnitState target,
        CoordinatedWeaponAttacksActionPayloadDefinition payload,
        BattleState state
    ) =>
        actor?.IsAlive() == true
        && commander?.IsAlive() == true
        && target?.IsAlive() == true
        && actor.unit_id != commander.unit_id
        && actor.faction_id != ""
        && actor.faction_id == commander.faction_id
        && target.faction_id != ""
        && target.faction_id != actor.faction_id
        && !BattleStatusSemanticTable.IsHardControlled(actor)
        && !BattleStatusSemanticTable.HasSkipTurnControl(actor)
        && !actor.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS);

    private BattleImmediateWeaponAttackPlan PrepareCoordinatedAttackPlan(
        BattleUnitState actor,
        BattleUnitState target,
        ActiveEquipmentAbilityBinding source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        BattleState state
    ) => _runtime.GetImmediateWeaponAttackService()
        .PrepareCoordinatedWeaponAttack(
            state,
            actor,
            target,
            new BattleImmediateWeaponAttackEquipmentAttribution(
                binding?.TraitId ?? new StringName(""),
                binding?.BindingId ?? new StringName(""),
                action?.ActionId ?? new StringName(""),
                source.Source?.SourceEquipmentInstanceId ?? new StringName("")
            )
        );

    private bool IsCoordinatedAttackPlanLegal(
        BattleImmediateWeaponAttackPlan plan,
        CoordinatedWeaponAttacksActionPayloadDefinition payload,
        BattleState state,
        bool formal
    )
    {
        if (plan?.DefinitionAvailable != true)
            return false;
        if (
            payload.RequireActorWeaponRange
            && BattleGridDistanceService.GetDistanceBetweenUnits(
                plan.SourceUnit,
                plan.TargetUnit
            ) > BattleRangeService.GetEffectiveSkillRange(
                plan.SourceUnit,
                plan.SkillDefinition
            )
        )
        {
            return false;
        }
        if (
            payload.RequireActorLineOfSight
            && !BattleSkillLineOfSightRules.HasClearTargetLine(
                state,
                _runtime.GetGridService(),
                plan.SourceUnit,
                plan.TargetUnit
            )
        )
        {
            return false;
        }
        if (
            _runtime.GetLayeredBarrierService()
                .PreviewSkillBarrierInteractionResult(
                    plan.SourceUnit,
                    plan.TargetUnit,
                    plan.SkillDefinition,
                    plan.EffectDefinitions
                )
                .Blocked
        )
        {
            return false;
        }
        return !formal
            || _runtime.GetImmediateWeaponAttackService().Query(plan).IsAllowed;
    }

    private bool TryResolveCurrentCoordinatedSource(
        BattleUnitState commander,
        ActiveEquipmentAbilityBinding frozen,
        EquipmentAbilityBindingDefinition binding,
        CoordinatedWeaponAttacksActionPayloadDefinition payload,
        out ActiveEquipmentAbilityBinding current
    )
    {
        current = default;
        foreach (ActiveEquipmentAbilityBinding candidate in CollectActiveBindings(commander))
        {
            if (
                candidate.Binding?.BindingId != binding?.BindingId
                || candidate.Source?.EffectiveInstanceKey
                    != frozen.Source?.EffectiveInstanceKey
                || candidate.Source?.SourceKind != frozen.Source?.SourceKind
                || candidate.Source?.GearSetId != frozen.Source?.GearSetId
            )
            {
                continue;
            }
            if (payload.RequiredSourceStatusId != "")
            {
                BattleStatusEffectState status = commander.GetStatusEffect(
                    payload.RequiredSourceStatusId
                );
                if (
                    status == null
                    || status.stacks <= 0
                    || status.source_provenance_binding_id != binding.BindingId
                    || status.source_provenance_effective_key
                        != candidate.Source.EffectiveInstanceKey
                )
                {
                    return false;
                }
            }
            current = candidate;
            return true;
        }
        return false;
    }

    private IReadOnlyList<BattleCoordinatedWeaponAttackPreview>
        BuildCoordinatedAttackPreviews(
            IReadOnlyList<BattleUnitState> actors,
            BattleUnitState target,
            ActiveEquipmentAbilityBinding source,
            EquipmentAbilityBindingDefinition binding,
            EquipmentAbilityActionDefinition action,
            CoordinatedWeaponAttacksActionPayloadDefinition payload,
            BattleState state
        )
    {
        var result = new List<BattleCoordinatedWeaponAttackPreview>();
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(state);
        BattleState sequenceState = detached.State;
        BattleRootDamageCommandState sequenceRoot = new(sequenceState);
        bool priorReactionBranchUnknown = false;
        for (int actorIndex = 0; actorIndex < actors.Count; actorIndex++)
        {
            BattleUnitState actor = actors[actorIndex];
            sequenceState.TryGetUnitTyped(
                actor.unit_id,
                out BattleUnitState actorPreview
            );
            sequenceState.TryGetUnitTyped(
                target.unit_id,
                out BattleUnitState targetPreview
            );
            bool continuationConditional = actorIndex > 0;
            string continuationReason = continuationConditional
                ? "depends_on_prior_coordinated_attack_outcome"
                : "";
            if (actorPreview == null || targetPreview == null)
                continue;
            BattleImmediateWeaponAttackPlan plan = PrepareCoordinatedAttackPlan(
                actorPreview,
                targetPreview,
                source,
                binding,
                action,
                sequenceState
            );
            if (!IsCoordinatedAttackPlanLegal(
                    plan,
                    payload,
                    sequenceState,
                    formal: false
                ))
                continue;
            BattleAttackCheckPolicyService policy =
                _runtime.GetAttackCheckPolicyService();
            AttackPreviewData attackPreview = policy.BuildAttackPreview(
                policy.BuildSkillDefinitionAttackContext(
                    sequenceState,
                    actorPreview,
                    targetPreview,
                    plan.SkillDefinition,
                    new StringName("skill_attack_check"),
                    new StringName("coordinated_weapon_attack"),
                    force_hit_no_crit: false,
                    effective_effect_definitions: plan.EffectDefinitions
                )
            );
            var damages = new List<BattleDamagePreviewResult>();
            BattleDamagePreviewWorkingSet working = null;
            if (targetPreview.IsAlive() && !priorReactionBranchUnknown)
            {
                working = BattleDamagePreviewWorkingSet.FromDetachedState(
                    actorPreview,
                    targetPreview,
                    sequenceState,
                    sequenceRoot
                );
                foreach (CombatEffectDefinition effect in plan.EffectDefinitions)
                {
                    if (
                        effect?.EffectKind != BattleEffectKind.Damage
                        || working?.TargetPreview?.IsAlive() != true
                    )
                    {
                        continue;
                    }
                    damages.Add(
                        _runtime.GetDamageResolver().PreviewDamageEffectOnWorkingSetTyped(
                            working,
                            effect,
                            DamageResolutionContext
                                .Create(
                                    criticalHit: false,
                                    attackSuccess: true,
                                    secondaryHitSuccess: true,
                                    skillId: plan.SkillDefinition.SkillId,
                                    sourceSkillLevel: Math.Max(
                                        actorPreview.GetKnownSkillLevelTyped(
                                            plan.SkillDefinition.SkillId,
                                            fallback: 1
                                        ),
                                        1
                                    )
                                )
                                .WithBattleState(working.BattleState)
                                .WithDamageOriginKind(
                                    BattleDamageOriginKind.EquipmentTriggeredSkill
                                )
                                .WithDamageApplicationHookContext(
                                    null,
                                    BattleEffectOrigin.EquipmentAbility()
                                )
                                .WithAttackCheck()
                                .WithDetachedPreviewMode(),
                            BattleDamagePreviewRollMode.Average,
                            BattleDamagePreviewSaveMode.Expected
                        )
                    );
                }

                // Reuse one detached battle state across actors so HP, shields and
                // deterministic reactions consumed by an earlier strike constrain the
                // next strike. A branched reaction has no declared probability for
                // reaching a later actor, so later previews stay explicit conditionals
                // without selecting an invented branch.
                sequenceState = working.BattleState;
                sequenceRoot = working.RootDamageState;
                priorReactionBranchUnknown = working.HasContinuationState;
            }
            else if (priorReactionBranchUnknown)
            {
                continuationReason =
                    "depends_on_prior_coordinated_attack_reaction_branch";
            }
            else
            {
                continuationReason = "depends_on_prior_target_survival";
            }
            result.Add(
                new BattleCoordinatedWeaponAttackPreview(
                    actor.unit_id,
                    target.unit_id,
                    Math.Clamp(attackPreview?.HitRatePercent ?? 0, 0, 100) * 100,
                    continuationConditional,
                    continuationReason,
                    damages.AsReadOnly()
                )
            );
        }
        return result.AsReadOnly();
    }

    private static void EmitCoordinatedPreview(
        BattleEquipmentAbilityGrantedSkillUsedContext context,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        bool applied,
        IReadOnlyList<BattleCoordinatedWeaponAttackPreview> attacks
    )
    {
        context?.PreviewActionSink?.Invoke(
            new BattleEquipmentAbilityActionPreviewResult
            {
                BindingId = binding?.BindingId ?? new StringName(""),
                ActionId = action?.ActionId ?? new StringName(""),
                ActionKind = EquipmentAbilityKindWire.ToWireId(
                    EquipmentAbilityActionKind.CoordinatedWeaponAttacks
                ),
                TriggerProbabilityBasisPoints = 10000,
                Guaranteed = true,
                Applied = applied,
                Supported = true,
                Conditional = attacks?.Count > 1,
                CoordinatedWeaponAttacks = attacks
                    ?? Array.Empty<BattleCoordinatedWeaponAttackPreview>(),
            }
        );
    }
}
