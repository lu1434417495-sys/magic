using System;
using System.Collections.Generic;
using Godot;

/// 把 <see cref="IBattleCommandPreviewRuntimePort"/> 实现到 <see cref="BattleRuntimeModule"/> 上。
///
/// 作为 <see cref="BattleRuntimeModuleBorrower"/>，它经基类的 <c>_runtime</c> 访问 hub；
/// 穿透 hub 的行为被限制在本文件内，<see cref="BattleCommandPreviewService"/> 自身不再引用
/// BattleRuntimeModule。与 <see cref="BattleTimelineBridgeService"/> 同一套模式。
///
/// 全部成员为显式接口实现：本类不提供 hub 之外的额外能力面。
internal sealed class BattleCommandPreviewBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleCommandPreviewRuntimePort
{
    bool IBattleCommandPreviewRuntimePort.TryPreviewMovementFollowup(BattleCommand command, BattlePreview preview) =>
        _runtime?.TryPreviewMovementFollowup(command, preview) == true;
    void IBattleCommandPreviewRuntimePort.EnsureSidecarsReady() =>
        _runtime?.AssertRuntimeAvailable();

    BattleStateReadView IBattleCommandPreviewRuntimePort.GetStateView() => _runtime?._state?.AsReadView() ?? default;
    BattleDetachedPreviewState IBattleCommandPreviewRuntimePort.CreateDetachedReactionPreview(StringName sourceId) =>
        BattleDetachedPreviewState.Create(_runtime?._state, _runtime?._state?.GetUnit(sourceId));
    BattleSourceRetreatPlan IBattleCommandPreviewRuntimePort.BuildBonusStepPlan(BattleUnitReadView actor, Vector2I target) =>
        actor.BuildBonusStepPlan(_runtime?._state, _runtime?.GetGridService(), target,
            _runtime?._movement_service?.IsMovementBlocked(actor) == true);
    BattlePreparedMovementPlan IBattleCommandPreviewRuntimePort.BuildPreparedMovementPlan(BattleUnitReadView actor, Vector2I target) =>
        actor.BuildPreparedMovementPlan(_runtime?._state, _runtime?.GetGridService(), target);
    BattleBonusStepPathPreview IBattleCommandPreviewRuntimePort.PreviewBonusStepPath(BattleUnitReadView actor, IReadOnlyList<Vector2I> path)
    {
        var detached = actor.CreateDetachedAttackPreview(_runtime._state, actor);
        var unit = detached.GetUnit(actor.UnitId);
        var saveContext = _runtime.GetDamageResolver().AttachEquipmentSaveModifierPorts(
            BattleSaveContext.Empty, detached.State, isPreview: true);
        return BattleBonusStepTerrainPreview.Project(detached.State, new BattleGridService(), unit, path, saveContext);
    }
    bool IBattleCommandPreviewRuntimePort.IsTemporarySkillPreparationCommand(BattleCommand command) =>
        _runtime?.IsTemporarySkillPreparationCommand(command) == true;
    void IBattleCommandPreviewRuntimePort.PreviewTemporarySkillPreparation(BattleCommand command, BattlePreview preview) =>
        _runtime?.PreviewTemporarySkillPreparation(command, preview);

    void IBattleCommandPreviewRuntimePort.PreviewPredeterminedRoll(
        BattleCommand command, BattlePreview preview
    ) => _runtime?.PreviewPredeterminedRoll(command, preview);

    void IBattleCommandPreviewRuntimePort.PreviewCancelCast(
        BattleCommand command,
        BattlePreview preview
    ) => _runtime?._casting_time_service?.PreviewCancelCast(command, preview);

    void IBattleCommandPreviewRuntimePort.PreviewObjectiveInteraction(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview
    ) => _runtime?.PreviewObjectiveInteraction(activeUnit, command, preview);

    bool IBattleCommandPreviewRuntimePort.IsMovementBlocked(BattleUnitReadView activeUnit) =>
        _runtime?._movement_service?.IsMovementBlocked(activeUnit) == true;

    IReadOnlyList<string> IBattleCommandPreviewRuntimePort.DescribeOpportunityAttacks(BattleUnitReadView actor, IReadOnlyList<Vector2I> path) =>
        _runtime?._movement_service?.BuildOpportunityPreviewLines(actor.DuplicateForPreview(), path) ?? Array.Empty<string>();

    BattleMovePathResult IBattleCommandPreviewRuntimePort.ResolveMovePathResult(
        BattleUnitReadView activeUnit,
        Vector2I targetCoord
    ) => _runtime?._movement_service?.ResolveMovePathResultTyped(activeUnit, targetCoord);

    IReadOnlyList<Vector2I> IBattleCommandPreviewRuntimePort.GetUnitFootprintCoords(
        BattleUnitReadView activeUnit,
        Vector2I anchorCoord
    ) =>
        _runtime?._grid_service?.GetUnitTargetCoords(activeUnit, anchorCoord)
        ?? (IReadOnlyList<Vector2I>)System.Array.Empty<Vector2I>();

    void IBattleCommandPreviewRuntimePort.PreviewSkillCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview,
        BattleAvailableSkillEntry skillEntry,
        bool includePostPreviewAugments
    ) => _runtime?._preview_skill_command(
        activeUnit,
        command,
        preview,
        skillEntry,
        includePostPreviewAugments
    );

    BattleEquipmentSkillUseOutcomePreview
        IBattleCommandPreviewRuntimePort.PreviewEquipmentGrantedSkillOutcome(
            BattleCommand command,
            BattleAvailableSkillEntry skillEntry,
            BattleDetachedPreviewState detachedState,
            BattlePreview preview
        )
    {
        BattleRuntimeModule runtime = _runtime;
        BattleUnitState source = detachedState?.GetUnit(
            command?.unit_id ?? new StringName("")
        );
        IReadOnlyList<StringName> targetIds = preview?.TargetUnitIdsTyped;
        if (
            runtime == null
            || source == null
            || skillEntry?.SkillDefinition?.CombatProfile == null
            || detachedState?.State == null
        )
        {
            return BattleEquipmentSkillUseOutcomePreview.Unsupported(
                "granted_skill_outcome_preview_context_unavailable"
            );
        }
        if (BattleEquipmentHuntRules.FindDesignateProfile(detachedState.State, source, skillEntry.EntryRef.SkillId) != null)
        {
            var prey = detachedState.State.GetUnit(command.target_unit_id);
            bool designated = BattleEquipmentHuntRules.TryDesignate(detachedState.State, runtime.GetGridService(),
                source, prey, skillEntry.EntryRef.SkillId, out _);
            return designated ? new BattleEquipmentSkillUseOutcomePreview(true, "", new BattleEquipmentSkillUseOutcome
                { TargetUnitIds = new[] { prey.unit_id } })
                : BattleEquipmentSkillUseOutcomePreview.Unsupported("hunt_designation_target_invalid");
        }
        CombatSkillDefinition profile = skillEntry.SkillDefinition.CombatProfile;
        if (
            profile.AttackResolutionModeKind != CombatSkillAttackResolutionMode.DirectEffect
            || profile.TargetSelectionModeKind != BattleTargetSelectionMode.SingleUnit
            || targetIds == null
            || targetIds.Count != 1
            || !detachedState.State.TryGetUnitTyped(targetIds[0], out BattleUnitState target)
            || target == null
        )
        {
            return BattleEquipmentSkillUseOutcomePreview.Unsupported(
                "granted_skill_outcome_preview_requires_single_target_direct_effect"
            );
        }

        BattleSkillResolutionPolicy policy = runtime._skill_resolution_rules
            ?.BuildSkillResolutionPolicy(
                skillEntry.SkillDefinition,
                source,
                command.skill_variant_id,
                targetIds,
                target
            );
        if (
            policy?.OptionAllowed != true
            || policy.EffectDefinitions == null
            || policy.EffectDefinitions.Count == 0
        )
        {
            return BattleEquipmentSkillUseOutcomePreview.Unsupported(
                "granted_skill_outcome_preview_effects_unavailable"
            );
        }
        foreach (CombatEffectDefinition effect in policy.EffectDefinitions)
        {
            if (effect?.EffectKind != BattleEffectKind.Damage)
            {
                return BattleEquipmentSkillUseOutcomePreview.Unsupported(
                    "granted_skill_outcome_preview_requires_damage_only_effects"
                );
            }
        }

        BattleDamageResolver damageResolver = runtime.GetDamageResolver();
        BattleDamagePreviewWorkingSet workingSet =
            BattleDamagePreviewWorkingSet.FromDetachedState(
                source,
                target,
                detachedState.State
            );
        if (damageResolver == null || workingSet == null)
        {
            return BattleEquipmentSkillUseOutcomePreview.Unsupported(
                "granted_skill_outcome_preview_damage_resolver_unavailable"
            );
        }

        DamageResolutionContext damageContext = DamageResolutionContext
            .ForSkill(skillEntry.EntryRef.SkillId)
            .WithBattleState(detachedState.State)
            .WithSourceSkillLevel(Math.Max(skillEntry.SkillLevel, 1))
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
            .WithDetachedPreviewMode();
        if (
            !damageResolver.TryResolveIncomingAttackSpatialReactionPreview(
                workingSet,
                skillEntry.SkillDefinition,
                policy.EffectDefinitions,
                damageContext,
                line => preview?.AddLogLine(line)
            )
        )
        {
            return new BattleEquipmentSkillUseOutcomePreview(
                true,
                "",
                new BattleEquipmentSkillUseOutcome
                {
                    TargetUnitIds = new[] { target.unit_id },
                    DamagedTargetCount = 0,
                    HpDamageDealt = 0,
                }
            );
        }

        long hpDamage = 0;
        foreach (CombatEffectDefinition effect in policy.EffectDefinitions)
        {
            BattleDamagePreviewResult damage =
                damageResolver.PreviewDamageEffectOnWorkingSetTyped(
                    workingSet,
                    effect,
                    damageContext,
                    BattleDamagePreviewRollMode.Average,
                    BattleDamagePreviewSaveMode.Expected
                );
            if (!string.IsNullOrEmpty(damage?.ErrorCode))
            {
                return BattleEquipmentSkillUseOutcomePreview.Unsupported(
                    "granted_skill_outcome_preview_damage_error"
                );
            }
            hpDamage += Math.Max(damage?.HpDamage ?? 0, 0);
        }
        int projectedHpDamage = (int)Math.Min(hpDamage, int.MaxValue);
        return new BattleEquipmentSkillUseOutcomePreview(
            true,
            "",
            new BattleEquipmentSkillUseOutcome
            {
                TargetUnitIds = new[] { target.unit_id },
                DamagedTargetCount = projectedHpDamage > 0 ? 1 : 0,
                HpDamageDealt = projectedHpDamage,
            }
        );
    }

    bool IBattleCommandPreviewRuntimePort.ResolveEquipmentGrantedSkillUsed(
        BattleEquipmentAbilityGrantedSkillUsedContext context
    ) => _runtime?._equipment_ability_runtime_service?.ResolveGrantedSkillUsed(context) == true;

    BattleSkillAccessResult IBattleCommandPreviewRuntimePort.ValidateSkillCommandEntryAccess(
        BattleCommand command,
        BattleSkillAvailabilityConsumer consumer,
        BattleSkillPreviewAvailabilityCache skillAvailabilityCache
    )
    {
        BattleRuntimeModule runtime = _runtime;
        if (runtime == null)
        {
            return BattleSkillAccessResult.Deny("runtime_unbound", "技能或目标无效。");
        }
        BattleSkillAccessResult access;
        if (
            skillAvailabilityCache != null
            && consumer == BattleSkillAvailabilityConsumer.PreviewExecution
        )
        {
            if (command == null)
            {
                return BattleSkillAccessResult.Deny("missing_command", "技能命令无效。");
            }
            if (
                runtime._state == null
                || !runtime._state.TryResolveUnitReadOnly(
                    command.unit_id,
                    out BattleUnitState unit
                )
            )
            {
                return BattleSkillAccessResult.Deny("missing_unit", "当前单位无效。");
            }
            if (
                !BattleSkillAvailabilityService.TryValidateSkillCommandIdentity(
                    command,
                    out StringName normalizedEntryId,
                    out StringName normalizedSkillId,
                    out BattleSkillAccessResult identityFailure
                )
            )
            {
                return identityFailure;
            }
            if (
                !skillAvailabilityCache.TryGet(
                    unit.unit_id,
                    out BattleSkillAvailabilityView availabilityView
                )
            )
            {
                availabilityView = new BattleSkillAvailabilityService(
                    runtime._skillCatalog,
                    runtime._skillDefinitionIndex,
                    runtime._equipmentAbilityBindingIndex,
                    runtime._itemDefIndex
                ).BuildView(
                    new BattleSkillAvailabilityQuery
                    {
                        User = unit,
                        Consumer = consumer,
                        IncludeKnownSkills = true,
                        IncludeEquipmentSkills = true,
                        WorldStep = runtime.GetBattleWorldStep(),
                        BattleState = runtime._state,
                    }
                );
                skillAvailabilityCache.Set(unit.unit_id, availabilityView);
            }
            access = BattleSkillAvailabilityService.ValidateNormalizedSkillCommandEntryAccess(
                availabilityView,
                command,
                consumer,
                normalizedEntryId,
                normalizedSkillId
            );
        }
        else
        {
            access = new BattleSkillAvailabilityService(
                runtime._skillCatalog,
                runtime._skillDefinitionIndex,
                runtime._equipmentAbilityBindingIndex,
                runtime._itemDefIndex
            ).ValidateSkillCommandEntryAccess(
                runtime._state,
                command,
                consumer,
                runtime.GetBattleWorldStep()
            );
        }
        if (
            access.Allowed
            && runtime._state.TryResolveUnitReadOnly(
                command.unit_id,
                out BattleUnitState user
            )
        )
        {
            if (access.Entry?.BattleResourceAction is { } resource && command.GetBattleResourceStamp() == null)
                command.SetBattleResourceStamp(resource.Stamp);
            string reason = runtime._equipment_ability_runtime_service?.GetGrantedTargetBlockReason(user, command, access.Entry) ?? "";
            if (reason != "") return BattleSkillAccessResult.Deny("equipment_target_invalid", reason);
        }
        return access;
    }

    void IBattleCommandPreviewRuntimePort.PreviewChangeEquipmentCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview
    ) => _runtime?._change_equipment_resolver?.PreviewCommand(activeUnit, command, preview);
}
