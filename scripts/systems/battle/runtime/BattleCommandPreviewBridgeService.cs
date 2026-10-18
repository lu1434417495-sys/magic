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
    void IBattleCommandPreviewRuntimePort.EnsureSidecarsReady() =>
        _runtime?.AssertRuntimeAvailable();

    BattleState IBattleCommandPreviewRuntimePort.GetBattleState() => _runtime?._state;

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
        _runtime?._movement_service?.BuildOpportunityPreviewLines(actor.UnsafeUnitForReadOnlyRules, path) ?? Array.Empty<string>();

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
        BattleAvailableSkillEntry skillEntry
    ) => _runtime?._preview_skill_command(activeUnit, command, preview, skillEntry);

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

        long hpDamage = 0;
        foreach (CombatEffectDefinition effect in policy.EffectDefinitions)
        {
            BattleDamagePreviewResult damage =
                damageResolver.PreviewDamageEffectOnWorkingSetTyped(
                    workingSet,
                    effect,
                    DamageResolutionContext
                        .ForSkill(skillEntry.EntryRef.SkillId)
                        .WithBattleState(detachedState.State)
                        .WithSourceSkillLevel(Math.Max(skillEntry.SkillLevel, 1))
                        .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                        .WithDetachedPreviewMode(),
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
        BattleSkillAvailabilityConsumer consumer
    )
    {
        BattleRuntimeModule runtime = _runtime;
        if (runtime == null)
        {
            return BattleSkillAccessResult.Deny("runtime_unbound", "技能或目标无效。");
        }
        BattleSkillAvailabilityService service = new(
            runtime._skillCatalog,
            runtime._skillDefinitionIndex,
            runtime._equipmentAbilityBindingIndex,
            runtime._itemDefIndex
        );
        return service.ValidateSkillCommandEntryAccess(
            runtime._state,
            command,
            consumer,
            runtime.GetBattleWorldStep()
        );
    }

    void IBattleCommandPreviewRuntimePort.PreviewChangeEquipmentCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview
    ) => _runtime?._change_equipment_resolver?.PreviewCommand(activeUnit, command, preview);
}
