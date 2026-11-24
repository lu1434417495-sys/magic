using static BattleSkillTargetPlanRules;
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringArray = Godot.Collections.Array<string>;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

// 翻译自 battle_skill_execution_orchestrator.gd（2026-05-26，技能执行编排器 C# 迁移）。
// runtime 强耦合：执行编排器只直连 BattleRuntimeModule，不走 Godot 动态调用。
internal sealed partial class BattleSkillExecutionOrchestrator
{
    private static readonly StringName STATUS_GUARDING = "guarding";
    private StringName _scopedCommandSkillUnitId = "";
    private StringName _scopedCommandSkillId = "";
    private int _scopedCommandSkillLevel;
    private WeakReference<BattleRuntimeModule> _runtimeRef;
    private readonly BattleSkillPreviewService _skillPreviewService = new();
    private BattleWeaponAttackOutcomeCommitter _weaponAttackOutcomeCommitter;
    private BattleEquipmentDurabilityResultProjector _durabilityResultProjector;
    private readonly BattleSkillTargetValidationService _targetValidationService = new();
    private readonly BattleChainDamageService _chainDamageService = new();
    private readonly BattleRandomChainSkillService _randomChainSkillService = new();

    internal BattleSkillExecutionOrchestrator()
    {
    }

    private BattleRuntimeModule _runtime
    {
        get => ResolveWeakRef(_runtimeRef);
        set => _runtimeRef = value != null ? new WeakReference<BattleRuntimeModule>(value) : null;
    }

    private BattleRuntimeModule Runtime => _runtime;

    internal void Setup(
        BattleRuntimeModule runtime,
        IBattleSkillPreviewRuntimePort previewRuntimePort,
        BattleWeaponAttackOutcomeCommitter weaponAttackOutcomeCommitter,
        BattleEquipmentDurabilityResultProjector durabilityResultProjector
    )
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(previewRuntimePort);
        ArgumentNullException.ThrowIfNull(weaponAttackOutcomeCommitter);
        ArgumentNullException.ThrowIfNull(durabilityResultProjector);
        _runtime = runtime;
        _weaponAttackOutcomeCommitter = weaponAttackOutcomeCommitter;
        _durabilityResultProjector = durabilityResultProjector;
        _skillPreviewService.Setup(previewRuntimePort, _targetValidationService);
        _targetValidationService.Setup(runtime, _get_unit_skill_level);
        _chainDamageService.Setup(runtime, this);
        _randomChainSkillService.Setup(runtime, this, _targetValidationService);
    }

    internal void DisposeRuntime()
    {
        _chainDamageService.DisposeRuntime();
        _skillPreviewService.DisposeRuntime();
        _randomChainSkillService.DisposeRuntime();
        _targetValidationService.DisposeRuntime();
        _weaponAttackOutcomeCommitter = null;
        _durabilityResultProjector = null;
        _runtime = null;
    }

    internal void _preview_skill_command(
        BattleUnitReadView active_unit,
        BattleCommand command,
        BattlePreview preview,
        BattleAvailableSkillEntry skillEntry = null
    )
    {
        using var previewScope = new BattleDetachedUnitPreviewScope(active_unit);
        BattleUnitState detached = previewScope.Actor;
        // This detached actor is the command's effective-level projection, never the learned-skill owner.
        if (skillEntry != null && detached != null)
        {
            detached.CurrentSkillProgressionEligibility = ResolveEntryProgressionEligibility(
                detached, skillEntry);
            detached.SetKnownSkillLevelTyped(skillEntry.EntryRef.SkillId, skillEntry.SkillLevel);
        }
        bool hasMeleeOptions = command.equipment_discharge_pool_id != ""
            || command.equipment_melee_burst_modifier_id != ""
            || command.equipment_melee_burst_segments != 0;
        if (hasMeleeOptions
            && Runtime.GetEquipmentAbilityRuntimeService().BeginMeleeCommand(
                detached, command, Runtime._state, out StringName reason) == 0)
        {
            preview.AddLogLine($"装备附伤选项不可用：{reason}。");
            return;
        }
        SkillDefinition skill = Runtime?.GetSkillDefinitionTyped(command?.skill_id ?? new StringName(""));
        BattleSkillResolutionPolicy policy = skill == null ? null : Runtime?._skill_resolution_rules?.BuildSkillResolutionPolicy(
            skill, detached, command?.skill_variant_id ?? new StringName(""),
            _normalize_target_unit_ids(command, skill.CombatProfile.AllowRepeatTarget));
        if (command.HuntCaptureMode != EquipmentHuntCaptureMode.None || command.HuntCaptureQuote != null)
        {
            if (!BattleEquipmentHuntRules.IsCaptureCommand(command, skill, policy?.EffectDefinitions)
                || !BattleEquipmentHuntRules.TryQuoteCapture(Runtime._state, Runtime.GetGridService(), detached, command, out var huntQuote))
            {
                preview.AddLogLine("收网选择不可用或报价已过期。");
                return;
            }
            detached.EquipmentTemporalState.HuntPreviewQuote = huntQuote;
        }
        using EquipmentSpellScope scope = BeginEquipmentSpell(detached, command, skill, policy);
        using EquipmentRangedCommandScope rangedScope = BeginEquipmentRangedCommand(
            detached,
            command,
            skill,
            policy?.EffectDefinitions,
            null,
            preview: true
        );
        if (!rangedScope.Allowed)
        {
            preview.AddLogLine("本次远程装备强化选择无效或次数已耗尽。");
            return;
        }
        if (!BattleEquipmentSpellRules.OptionalAvailable(detached?.EquipmentSpellCast, detached,
            RtState()?.GetEnvironmentSnapshot()?.WorldStep ?? -1, RtState()))
        {
            preview.AddLogLine("本次法术强化不可用或每日次数已用尽。");
            return;
        }
        _skillPreviewService._preview_skill_command(previewScope, command, preview, skillEntry);
        // Damage projection belongs to the command scope: spell options and prepared
        // bonuses must remain frozen until every projection has finished. The generic
        // projection includes the frozen ranged main multiplier but not its post-hit
        // supplements; ApplyPreview appends those once, after this base projection.
        IReadOnlyList<CombatEffectDefinition> effectivePreviewEffects = policy?.EffectDefinitions;
        if (preview.allowed)
        {
            // Reprojection must use the same effective level, costs and W quote as
            // the initial preview, while leaving the resolution policy unchanged.
            if (skill?.CombatProfile?.Windup != null)
            {
                if (!BattleWindupRules.TryBuildQuote(detached, skill, command.windup_tier,
                    out BattleWindupQuote windupQuote, out string windupBlockReason))
                {
                    preview.allowed = false;
                    preview.AddLogLine(windupBlockReason);
                    return;
                }
                effectivePreviewEffects = BattleWindupRules.ApplyWeaponDiceMultiplier(
                    effectivePreviewEffects, windupQuote.WeaponDiceMultiplier);
            }
            bool hasEquipmentDamage = hasMeleeOptions
                || Runtime.GetEquipmentAbilityRuntimeService().CollectActiveBindings(detached)
                    .Any(active => active.Binding.DamageResonances.Count > 0
                        || active.Binding.Reactions.Any(reaction => reaction.Actions.Any(action =>
                            action.PayloadDefinition is AddDamageDiceActionPayloadDefinition dice
                                && !dice.Subtract)));
            bool defenseProjected = (
                    BattleEquipmentDefenseCommandPreviewRules.HasRelevantDefense(Runtime._state)
                    || Runtime.GetDamageResolver().RequiresCommandScopedPreview(detached)
                    || Runtime.GetDamageResolver().HasImmunityRecoveryPreview(Runtime._state)
                )
                && ProjectDefenseDamageRange(detached, command, effectivePreviewEffects, preview);
            if (!defenseProjected && hasEquipmentDamage)
                ProjectEquipmentDamageRange(detached, command, effectivePreviewEffects, preview);
            ProjectHuntCaptureExpectedDamage(detached, command, skill, effectivePreviewEffects, preview);
            ProjectRitualAttackPreview(detached, command, skill, effectivePreviewEffects, preview);
            ProjectStealthBenefits(detached, skill, effectivePreviewEffects, preview,
                Runtime.IsBonusStepEligibleCommand(command));
            if (detached?.EquipmentSpellCast is { InsightTargetId: var insightTarget, InsightProfile: not null } insightCast
                && insightTarget != "")
            {
                string name = Runtime._state.GetUnit(insightTarget)?.display_name ?? insightTarget.ToString();
                preview.AddLogLine($"洞见：{name} 本次第一次符合条件的意志豁免 -{insightCast.InsightProfile.InsightSavePenalty}；免疫不消耗。");
            }
            else if (command.equipment_insight_target_id != "")
                preview.AddLogLine("所选洞见目标不在本次可作用目标中，本次不消耗洞见。");
        }
        Runtime?._equipmentRangedRuntimeService?.ApplyPreview(
            detached,
            effectivePreviewEffects,
            preview
        );
    }

    private void ProjectEquipmentDamageRange(
        BattleUnitState actor,
        BattleCommand command,
        IReadOnlyList<CombatEffectDefinition> commandEffects,
        BattlePreview preview
    )
    {
        if (preview.TargetUnitIdsTyped.Count == 0)
            return;
        IReadOnlyList<CombatEffectDefinition> effects = commandEffects
            ?? Array.Empty<CombatEffectDefinition>();
        CombatEffectDefinition repeat = effects.FirstOrDefault(effect =>
            effect.EffectKind is BattleEffectKind.RepeatAttackUntilFail
                or BattleEffectKind.FixedRepeatAttack);
        if (repeat != null)
            effects = BattleRepeatAttackEffectRules.BuildPreviewEffects(
                effects, repeat, BattleRepeatAttackResolver.resolve_repeat_attack_preview_stage_count(
                    actor, Runtime.GetSkillDefinitionTyped(command.skill_id), repeat));
        if (!effects.Any(effect => effect.EffectKind == BattleEffectKind.Damage))
            return;

        (int Damage, int Drained, int Restored, StringName Kind) Estimate(
            BattleDamagePreviewRollMode mode
        )
        {
            var detached = BattleDetachedPreviewState.Create(Runtime._state, actor);
            BattleUnitState source = detached.GetUnit(actor.unit_id);
            var ambushAction = BuildAmbushPreviewAction(source, command, effects);
            int total = 0;
            int totalDrained = 0;
            int totalRestored = 0;
            StringName resourceKind = "";
            foreach (StringName id in preview.TargetUnitIdsTyped)
            {
                BattleUnitState target = detached.GetUnit(id);
                if (target?.IsAlive() != true)
                    continue;
                var working = BattleDamagePreviewWorkingSet.FromDetachedState(
                    source, target, detached.State);
                var context = DamageResolutionContext.Create(
                        false, true, true, skillId: command.skill_id)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithBattleState(detached.State).WithAttackCheck().WithAttackAction(ambushAction)
                    .WithDetachedPreviewMode();
                BattleDamageResolver damageResolver = Runtime.GetDamageResolver();
                SkillDefinition previewSkill = Runtime.GetSkillDefinitionTyped(command.skill_id);
                if (
                    !damageResolver.TryResolveIncomingAttackSpatialReactionPreview(
                        working,
                        previewSkill,
                        effects,
                        context,
                        line => preview.AddLogLine(line)
                    )
                )
                    continue;
                foreach (CombatEffectDefinition effect in effects)
                {
                    if (effect.EffectKind != BattleEffectKind.Damage)
                        continue;
                    if (!working.TargetPreview.IsAlive() || !working.SourcePreview.IsAlive())
                        break;
                    BattleDamagePreviewResult effectPreview =
                        damageResolver.PreviewDamageEffectOnWorkingSetTyped(
                            working,
                            effect,
                            context,
                            mode
                        );
                    total += effectPreview.HpDamage;
                    totalDrained += effectPreview.ResourceDrained;
                    totalRestored += effectPreview.ResourceRestored;
                    if (effectPreview.ResourceTransferKind != "")
                        resourceKind = effectPreview.ResourceTransferKind;
                }
                source = working.SourcePreview;
            }
            return (total, totalDrained, totalRestored, resourceKind);
        }

        var minimum = Estimate(BattleDamagePreviewRollMode.Minimum);
        var maximum = Estimate(BattleDamagePreviewRollMode.Maximum);
        StringName resourceKind = maximum.Kind != "" ? maximum.Kind : minimum.Kind;
        preview.SetDamagePreview(new BattleSkillDamagePreview(
            minimum.Damage > 0 || maximum.Damage > 0,
            minimum.Damage,
            Math.Max(minimum.Damage, maximum.Damage),
            Array.Empty<BattleDamageEffectRange>(),
            resourceKind,
            minimum.Drained,
            Math.Max(minimum.Drained, maximum.Drained),
            minimum.Restored,
            Math.Max(minimum.Restored, maximum.Restored)
        ));
    }

    internal void AppendDamageResultLogLines(
        BattleEventBatch batch,
        string subject_label,
        string target_display_name,
        AttackEffectResolutionResult result
    ) =>
        Runtime?._report_formatter?.AppendDamageResultLogLines(
            batch,
            subject_label,
            target_display_name,
            result
        );

    internal GStringNameArray _normalize_target_unit_ids(
        BattleCommand command,
        bool allow_repeat = false
    ) => _targetValidationService._normalize_target_unit_ids(command, allow_repeat);

    internal GStringNameArray _sort_target_unit_ids_for_execution(GStringNameArray target_unit_ids) =>
        _targetValidationService._sort_target_unit_ids_for_execution(target_unit_ids);

    internal BattleUnitSkillTargetAffordance GetUnitSkillTargetAffordance(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null,
        bool requireAp = true
    ) =>
        _targetValidationService.GetUnitSkillTargetAffordance(
            activeUnit,
            targetUnit,
            skillDefinition,
            castVariant,
            requireAp
        );

    internal string _get_unit_skill_target_validation_message(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null
    ) =>
        _targetValidationService._get_unit_skill_target_validation_message(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );

    internal string _get_unit_skill_target_validation_message(
        BattleUnitReadView active_unit,
        BattleUnitReadView target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null
    ) =>
        _targetValidationService._get_unit_skill_target_validation_message(
            active_unit,
            target_unit,
            skillDefinition,
            cast_variant
        );

    internal BattleUnitSkillValidationResult _validate_unit_skill_targets_result(
        BattleUnitState active_unit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition cast_variant = null,
        bool requireAp = true
    ) =>
        _targetValidationService._validate_unit_skill_targets_result(
            active_unit,
            command,
            skillDefinition,
            cast_variant,
            requireAp
        );

    internal void _apply_chain_damage_effects(
        BattleUnitState source_unit,
        BattleUnitState primary_target,
        SkillDefinition skillDefinition,
        BattlePreparedChainDamage preparedChain,
        AttackEffectResolutionResult primaryResolution,
        BattleEventBatch batch,
        string skill_subject,
        CombatCastVariantDefinition castVariantDefinition = null,
        BattleChainPresentationCapture chainPresentation = null,
        BattleAttackActionContext actionContext = null
    ) =>
        _chainDamageService._apply_chain_damage_effects(
            source_unit,
            primary_target,
            skillDefinition,
            preparedChain,
            primaryResolution,
            batch,
            skill_subject,
            castVariantDefinition,
            chainPresentation,
            actionContext
        );

    // ============================================================
    // 委托 _runtime 的薄包装
    // ============================================================

    internal void append_result_report_entry(
        BattleEventBatch batch,
        AttackEffectResolutionResult result
    )
    {
        Runtime?.AppendResultReportEntry(batch, result);
    }

    internal void MarkAppliedStatusesForTurnTiming(
        BattleUnitState target_unit,
        GArray status_effect_ids
    )
    {
        Runtime?.MarkAppliedStatusesForTurnTiming(target_unit, status_effect_ids);
    }

    internal void MarkAppliedStatusesForTurnTiming(
        BattleUnitState target_unit,
        GStringNameArray status_effect_ids
    )
    {
        Runtime?.MarkAppliedStatusesForTurnTiming(target_unit, status_effect_ids);
    }

    internal void MarkAppliedStatusesForTurnTiming(
        BattleUnitState target_unit,
        IReadOnlyList<StringName> status_effect_ids
    )
    {
        var typedStatusIds = new GStringNameArray();
        foreach (StringName statusId in status_effect_ids ?? Array.Empty<StringName>())
        {
            typedStatusIds.Add(statusId);
        }
        MarkAppliedStatusesForTurnTiming(target_unit, typedStatusIds);
    }

    internal void append_result_source_status_effects(
        BattleEventBatch batch,
        BattleUnitState source_unit,
        AttackEffectResolutionResult result
    )
    {
        Runtime?.AppendResultSourceStatusEffects(batch, source_unit, result);
    }

    internal void _record_action_issued(
        BattleUnitState unit_state,
        StringName command_type,
        int ap_cost = 0
    )
    {
        Runtime?._record_action_issued(unit_state, command_type, ap_cost);
    }

    internal void _record_skill_attempt(BattleUnitState unit_state, StringName skill_id)
    {
        Runtime?._record_skill_attempt(unit_state, skill_id);
    }

    internal void _record_effect_metrics(
        BattleUnitState source_unit,
        BattleUnitState target_unit,
        int damage,
        int healing,
        int kill_count
    )
    {
        Runtime?._record_effect_metrics(source_unit, target_unit, damage, healing, kill_count);
    }

    internal void _record_unit_defeated(BattleUnitState unit_state)
    {
        Runtime?._record_unit_defeated(unit_state);
    }

    internal void _apply_on_kill_gain_resources_effects(
        BattleUnitState source_unit,
        BattleUnitState defeated_unit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch
    )
    {
        Runtime?._apply_on_kill_gain_resources_effects(
            source_unit,
            defeated_unit,
            skillDefinition,
            effectDefinitions ?? Array.Empty<CombatEffectDefinition>(),
            batch
        );
    }

    internal BattleSpecialSkillResult ApplyUnitSkillSpecialEffectsResult(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skill_definition,
        CombatCastVariantDefinition cast_variant,
        IEnumerable<CombatEffectDefinition> effect_definitions,
        BattleEventBatch batch,
        BattleForcedMoveContext forced_move_context,
        bool attack_succeeded = false,
        bool damage_save_failed = false
    )
    {
        return Runtime?.ApplyUnitSkillSpecialEffectsResult(
                active_unit,
                target_unit,
                skill_definition,
                cast_variant,
                effect_definitions ?? Array.Empty<CombatEffectDefinition>(),
                batch,
                forced_move_context,
                attack_succeeded,
                damage_save_failed
            ) ?? BattleSpecialSkillResult.Empty();
    }

    internal bool _is_doom_shift_skill(StringName skill_id)
    {
        return Runtime?._is_doom_shift_skill(skill_id) == true;
    }

    internal bool _is_black_crown_seal_skill(StringName skill_id)
    {
        return Runtime?._is_black_crown_seal_skill(skill_id) == true;
    }

    internal bool _is_crown_break_target_eligible(
        BattleUnitState active_unit,
        BattleUnitState target_unit
    )
    {
        return Runtime?._is_crown_break_target_eligible(active_unit, target_unit) == true;
    }

    internal bool _is_crown_break_skill(StringName skill_id)
    {
        return Runtime?._is_crown_break_skill(skill_id) == true;
    }

    internal bool _is_doom_sentence_target_eligible(
        BattleUnitState active_unit,
        BattleUnitState target_unit
    )
    {
        return Runtime?._is_doom_sentence_target_eligible(active_unit, target_unit) == true;
    }

    internal bool _is_black_crown_seal_target_eligible(
        BattleUnitState active_unit,
        BattleUnitState target_unit
    )
    {
        return Runtime?._is_black_crown_seal_target_eligible(active_unit, target_unit) == true;
    }

    internal bool _is_doom_sentence_skill(StringName skill_id)
    {
        return Runtime?._is_doom_sentence_skill(skill_id) == true;
    }

    internal void RecordVajraBodyMasteryFromIncomingDamageTyped(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        AttackEffectResolutionResult result,
        BattleEventBatch batch = null
    )
    {
        Runtime?.RecordVajraBodyMasteryFromIncomingDamageTyped(
            sourceUnit,
            targetUnit,
            skillDefinition,
            result,
            batch
        );
    }

    internal BattleSpellControlResult _resolve_ground_spell_control_after_cost_result(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        int spent_mp,
        BattleEventBatch batch
    )
    {
        return Runtime?._resolve_ground_spell_control_after_cost_result(
                active_unit,
                skillDefinition,
                spent_mp,
                batch
            ) ?? BattleSpellControlResult.None();
    }

    internal BattleSpellControlResult _resolve_unit_spell_control_after_cost_result(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    )
    {
        return Runtime?._resolve_unit_spell_control_after_cost_result(
            active_unit,
            skillDefinition,
            batch
        ) ?? BattleSpellControlResult.None();
    }

    internal BattleShieldApplyResult _apply_unit_shield_effects_result(
        BattleUnitState source_unit,
        BattleUnitState target_unit,
        SkillDefinition skill_definition,
        IEnumerable<CombatEffectDefinition> effect_definitions,
        Dictionary<long, int> shield_roll_context = null
    )
    {
        shield_roll_context ??= new Dictionary<long, int>();
        if (Runtime == null)
            return new BattleShieldApplyResult(false, 0, 0, -1, new StringName(""));
        return Runtime.ApplyUnitShieldEffectsResult(
            source_unit,
            target_unit,
            skill_definition,
            effect_definitions ?? Array.Empty<CombatEffectDefinition>(),
            shield_roll_context
        );
    }

    internal void _grant_skill_mastery_if_needed(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    )
    {
        if (Runtime == null)
            return;
        Runtime._grant_skill_mastery_if_needed(active_unit, skillDefinition, batch);
    }

    internal void _apply_skill_mastery_grant(
        BattleUnitState unit_state,
        GDictionary grant,
        BattleEventBatch batch
    )
    {
        if (Runtime == null)
            return;
        Runtime._apply_skill_mastery_grant(unit_state, grant, batch);
    }

    internal void ApplySkillMasteryGrantTyped(
        BattleUnitState unit_state,
        BattleSkillMasteryGrant grant,
        BattleEventBatch batch
    )
    {
        if (Runtime == null)
            return;
        Runtime.ApplySkillMasteryGrantTyped(unit_state, grant, batch);
    }

    internal void _flush_last_stand_mastery_records(BattleEventBatch batch)
    {
        if (Runtime == null)
            return;
        Runtime._flush_last_stand_mastery_records(batch);
    }

    internal void _append_changed_coord(BattleEventBatch batch, Vector2I coord)
    {
        Runtime?._append_changed_coord(batch, coord);
    }

    internal void _append_changed_unit_id(BattleEventBatch batch, StringName unit_id)
    {
        Runtime?._append_changed_unit_id(batch, unit_id);
    }

    internal void _append_changed_unit_coords(BattleEventBatch batch, BattleUnitState unit_state)
    {
        Runtime?._append_changed_unit_coords(batch, unit_state);
    }

    internal void _collect_defeated_unit_loot(
        BattleUnitState unit_state,
        BattleUnitState killer_unit = null,
        BattleEventBatch batch = null
    )
    {
        Runtime?._collect_defeated_unit_loot(unit_state, killer_unit, batch);
    }

    internal void _clear_defeated_unit(BattleUnitState unit_state, BattleEventBatch batch = null)
    {
        Runtime?._clear_defeated_unit(unit_state, batch);
    }

    internal GVector2IArray _sort_coords(GArray target_coords)
    {
        if (Runtime == null)
            return new GVector2IArray();
        return Runtime._sort_coords(target_coords);
    }

    internal GVector2IArray _sort_coords(GVector2IArray target_coords)
    {
        if (Runtime == null)
            return new GVector2IArray();
        return Runtime._sort_coords(target_coords);
    }

    internal string _get_skill_command_block_reason(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (Runtime == null)
            return "";
        return Runtime._get_skill_command_block_reason(
            active_unit,
            skillDefinition,
            castVariant
        );
    }

    internal string _get_skill_command_block_reason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (Runtime == null)
            return "";
        return Runtime._get_skill_command_block_reason(
            active_unit,
            skillDefinition,
            castVariant
        );
    }

    internal bool _consume_skill_costs(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null,
        BattleEventBatch batch = null,
        int targetSlotCount = 1
    )
    {
        if (!TemporarySkillCostAvailable(active_unit, skillDefinition)) return false;
        bool paid = Runtime?._consume_skill_costs(
            active_unit,
            skillDefinition,
            castVariant,
            batch,
            targetSlotCount
        ) == true;
        if (paid)
        {
            CommitTemporarySkillCost(active_unit, skillDefinition);
            CaptureCommittedTemporarySkillObservations(active_unit, skillDefinition);
        }
        return paid;
    }

    internal CombatSkillResourceCosts _get_effective_skill_resource_costs(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        int targetSlotCount = 1
    )
    {
        return Runtime?._get_effective_skill_resource_costs(
                active_unit,
                skillDefinition,
                targetSlotCount
            )
            ?? CombatSkillResourceCosts.Zero;
    }

    internal CombatSkillResourceCosts _get_effective_skill_resource_costs(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        int targetSlotCount = 1
    )
    {
        return Runtime?._skill_turn_resolver?.GetEffectiveSkillResourceCosts(
                active_unit,
                skillDefinition,
                targetSlotCount
            ) ?? CombatSkillResourceCosts.Zero;
    }

    internal string _get_target_slot_cost_block_reason(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        int targetSlotCount
    ) =>
        Runtime?._get_target_slot_cost_block_reason(
            activeUnit,
            skillDefinition,
            targetSlotCount
        ) ?? "";

    internal int _get_effective_skill_range(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition
    )
    {
        return Runtime?._get_effective_skill_range(active_unit, skillDefinition) ?? 0;
    }

    internal int _get_effective_skill_range(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition
    )
    {
        return BattleRangeService.GetEffectiveSkillRange(active_unit, skillDefinition);
    }

    private BattleSkillAvailabilityService CreateSkillAvailabilityService()
    {
        BattleRuntimeModule runtime = Runtime;
        return new BattleSkillAvailabilityService(
            runtime?._skillCatalog,
            runtime?._skillDefinitionIndex,
            runtime?._equipmentAbilityBindingIndex,
            runtime?._itemDefIndex
        );
    }

    private int ResolveSkillCommandEntryLevel(
        BattleUnitState activeUnit,
        BattleCommand command,
        StringName skillId
    )
    {
        int fallbackSkillLevel = _get_unit_skill_level(activeUnit, skillId);
        BattleRuntimeModule runtime = Runtime;
        return runtime == null
            ? fallbackSkillLevel
            : CreateSkillAvailabilityService().ResolveSkillCommandEntryLevel(
                runtime._state,
                command,
                BattleSkillAvailabilityConsumer.PreviewExecution,
                runtime.GetBattleWorldStep(),
                fallbackSkillLevel
            );
    }

    // ============================================================
    // 主流程
    // ============================================================

    internal void _handle_skill_command(
        BattleUnitState active_unit,
        BattleCommand command,
        BattleEventBatch batch
    )
    {
        SkillDefinition skillDefinition = Runtime?.GetSkillDefinitionTyped(command.skill_id);
        if (skillDefinition?.CombatProfile == null)
        {
            return;
        }
        var commandAccess = CreateSkillAvailabilityService().ValidateSkillCommandEntryAccess(
            RtState(), command, BattleSkillAvailabilityConsumer.PreviewExecution, Runtime.GetBattleWorldStep());
        if (!commandAccess.Allowed) { batch?.AddLogLine(commandAccess.Message); return; }
        using var huntCommand = new HuntCommandScope(this, command);
        if (!ValidateHuntCost(active_unit, skillDefinition, batch)) return;
        using var resourceCommand = new ResourceCommandScope(this, active_unit, command, commandAccess.Entry);
        if (!resourceCommand.Allowed) { batch?.AddLogLine(resourceCommand.Reason); return; }
        using var temporaryCommand = new TemporaryCommandScope(this, active_unit, commandAccess.Entry);
        using var progressionScope = active_unit.EnterSkillProgressionScope(
            ResolveEntryProgressionEligibility(active_unit, commandAccess.Entry));
        int commandSkillLevel = ResolveSkillCommandEntryLevel(
            active_unit,
            command,
            skillDefinition.SkillId
        );
        using IDisposable scopedCommandLevel = PushScopedCommandSkillLevel(
            active_unit,
            skillDefinition.SkillId,
            commandSkillLevel
        );
        using IDisposable scopedResolutionLevel = Runtime?._skill_resolution_rules?.PushScopedSkillLevel(
            active_unit,
            skillDefinition.SkillId,
            commandSkillLevel
        );
        bool allowRepeat = skillDefinition.CombatProfile.AllowRepeatTarget;
        BattleSkillResolutionPolicy policy = Runtime?._skill_resolution_rules
            ?.BuildSkillResolutionPolicy(
                skillDefinition,
                active_unit,
                command != null ? command.skill_variant_id : new StringName(""),
                _normalize_target_unit_ids(command, allowRepeat)
            );
        using EquipmentSpellScope equipmentSpellScope = BeginEquipmentSpell(active_unit, command, skillDefinition, policy);
        if (!BattleEquipmentSpellRules.OptionalAvailable(active_unit.EquipmentSpellCast, active_unit, RtState()?.GetEnvironmentSnapshot()?.WorldStep ?? -1, RtState()))
        {
            batch?.AddLogLine("本次法术强化不可用或每日次数已用尽。");
            return;
        }
        bool routesToUnitTargeting = policy?.RoutesToUnitTargeting == true;
        string optionBlockReason = policy?.OptionErrorMessage ?? "技能或目标无效。";
        if (!string.IsNullOrEmpty(optionBlockReason))
        {
            batch?.AddLogLine(optionBlockReason);
            return;
        }
        string blockReason = _get_skill_command_block_reason(
            active_unit,
            skillDefinition,
            policy?.CommandCastVariantDefinition
        );
        if (!string.IsNullOrEmpty(blockReason))
        {
            batch?.AddLogLine(blockReason);
            return;
        }

        using EquipmentRangedCommandScope equipmentRangedScope =
            BeginEquipmentRangedCommand(
                active_unit,
                command,
                skillDefinition,
                policy?.EffectDefinitions,
                batch
            );
        if (!equipmentRangedScope.Allowed)
        {
            batch?.AddLogLine("本次远程装备强化选择无效或次数已耗尽。");
            return;
        }

        if (
            Runtime?._casting_time_service.TryHandleCastingSkillStart(
                active_unit,
                command,
                skillDefinition,
                policy?.UnitExecutionCastVariantDefinition,
                policy?.GroundCastVariantDefinition,
                routesToUnitTargeting,
                batch
            ) == true
        )
        {
            equipmentRangedScope.TransferToPending(active_unit.pending_cast?.CostTransaction);
            Runtime?._skill_mastery_service.Clear();
            return;
        }

        bool isMeteorSwarm =
            skillDefinition.CombatProfile.SpecialResolutionProfileId
            == new StringName("meteor_swarm");
        bool routesToGroundTargeting = !routesToUnitTargeting
            && policy?.GroundCastVariantDefinition != null;
        bool isGrantedActionOnlyEquipmentSkill =
            IsGrantedActionOnlyEquipmentSkillCommand(
                active_unit,
                command,
                policy,
                out BattleAvailableSkillEntry grantedActionEntry
            );
        if (isGrantedActionOnlyEquipmentSkill)
        {
            string targetBlock = Runtime._equipment_ability_runtime_service.GetGrantedTargetBlockReason(active_unit, command, grantedActionEntry);
            if (targetBlock != "") { batch?.AddLogLine(targetBlock); return; }
            if (routesToGroundTargeting)
            {
                var validation = Runtime.ValidateGroundSkillCommandResultTyped(active_unit, skillDefinition, policy.GroundCastVariantDefinition, command);
                if (!validation.Allowed || !_consume_skill_costs(active_unit, skillDefinition, policy.GroundCastVariantDefinition, batch)) return;
                Runtime.FaceCommittedSkill(active_unit, command, batch, skillDefinition, policy.GroundCastVariantDefinition);
                _record_action_issued(active_unit, BattleTypedNames.ToStringName(BattleCommandKind.Skill),
                    _get_effective_skill_resource_costs(active_unit, skillDefinition).ApCost);
                if (active_unit.EquipmentSpellCast != null) active_unit.EquipmentSpellCast.ResolutionCompleted = true;
                CommitEquipmentSkillUsageIfNeeded(active_unit, command, batch);
                CompleteEquipmentSpell(active_unit);
                Runtime._skill_mastery_service.Clear();
                return;
            }
        }
        if (
            isGrantedActionOnlyEquipmentSkill
            && Runtime?._equipment_ability_runtime_service
                ?.CanExecuteCoordinatedGrantedSkill(
                    active_unit,
                    ResolveCommandPrimaryTargetUnit(Runtime._state, command),
                    grantedActionEntry.EquipmentBindingId,
                    grantedActionEntry.EquipmentGrantedActionId,
                    grantedActionEntry.EntryRef.SkillId
                ) == false
        )
        {
            batch?.AddLogLine("没有可执行号令的友军。 ");
            Runtime?._skill_mastery_service.Clear();
            return;
        }
        if (
            CanHandleUnitSkillCommandFromDefinitions(
                skillDefinition,
                policy,
                isGrantedActionOnlyEquipmentSkill
            )
        )
        {
            _record_skill_attempt(active_unit, command?.skill_id ?? new StringName(""));
            Runtime?._skill_mastery_service.Clear();
            BattleSkillUseOutcomeSnapshot outcomeSnapshot =
                CaptureSkillUseOutcomeSnapshot(command, allowRepeat);
            bool definitionApplied = _handle_unit_skill_command(
                active_unit,
                command,
                skillDefinition,
                policy?.UnitExecutionCastVariantDefinition,
                policy?.EffectDefinitions,
                batch,
                isGrantedActionOnlyEquipmentSkill
            );
            CompleteEquipmentSpell(active_unit);
            if (definitionApplied || IsEquipmentSkillCommand(command))
            {
                CommitEquipmentSkillUsageIfNeeded(
                    active_unit,
                    command,
                    batch,
                    BuildEquipmentSkillUseOutcome(outcomeSnapshot)
                );
            }
            if (definitionApplied && ShouldGrantSkillMasteryForCommand(command, active_unit, skillDefinition))
            {
                _grant_skill_mastery_if_needed(active_unit, skillDefinition, batch);
            }
            Runtime?._skill_mastery_service.Clear();
            return;
        }

        if (isMeteorSwarm)
        {
            BattleSpecialProfileGateResult gateResult =
                Runtime._special_profile_gate != null
                    ? Runtime._special_profile_gate.CanExecuteSkill(
                        skillDefinition,
                        command,
                        active_unit,
                        Runtime._state
                    )
                    : null;
            if (gateResult == null || !gateResult.Allowed)
            {
                Runtime._append_special_profile_gate_block(batch, gateResult);
                return;
            }
            Runtime._skill_mastery_service.Clear();
            bool meteorApplied = _handle_meteor_swarm_skill_command(
                active_unit,
                command,
                skillDefinition,
                policy?.GroundCastVariantDefinition,
                batch
            );
            if (meteorApplied)
            {
                if (active_unit.EquipmentSpellCast != null) active_unit.EquipmentSpellCast.ResolutionCompleted = true;
                CompleteEquipmentSpell(active_unit);
                CommitEquipmentSkillUsageIfNeeded(active_unit, command, batch);
                if (ShouldGrantSkillMasteryForCommand(command, active_unit, skillDefinition))
                {
                    _grant_skill_mastery_if_needed(active_unit, skillDefinition, batch);
                }
            }
            Runtime._skill_mastery_service.Clear();
            return;
        }

        if (!routesToUnitTargeting && policy?.GroundCastVariantDefinition != null)
        {
            if (
                Runtime?._casting_time_service.TryHandleCastingSkillStart(
                    active_unit,
                    command,
                    skillDefinition,
                    null,
                    policy.GroundCastVariantDefinition,
                    routesToUnitTargeting,
                    batch
                ) == true
            )
            {
                equipmentRangedScope.TransferToPending(active_unit.pending_cast?.CostTransaction);
                Runtime?._skill_mastery_service.Clear();
                return;
            }
            _record_skill_attempt(active_unit, command?.skill_id ?? new StringName(""));
            Runtime?._skill_mastery_service.Clear();
            BattleSkillUseOutcomeSnapshot outcomeSnapshot =
                IsEquipmentSkillCommand(command)
                    ? CaptureGroundSkillUseOutcomeSnapshot(
                        active_unit,
                        skillDefinition,
                        policy.GroundCastVariantDefinition,
                        command
                    )
                    : BattleSkillUseOutcomeSnapshot.Empty;
            Vector2I sourceBeforeGroundEffect = active_unit.GetAnchorCoord();
            bool requiresSourceRelocation = IsEquipmentSkillCommand(command)
                && Runtime._skill_resolution_rules.CollectUnitSkillEffectDefinitions(
                    skillDefinition, policy.GroundCastVariantDefinition, active_unit)
                    .Any(effect => effect?.EffectKind == BattleEffectKind.ForcedMove
                    && (effect.ForcedMoveModeKind == BattleForcedMoveMode.Jump
                        || effect.ForcedMoveModeKind == BattleForcedMoveMode.Blink
                        || effect.ForcedMoveModeKind == BattleForcedMoveMode.GrappleAscent));
            bool definitionApplied =
                BattleDirectionalPiercingRules.IsDirectionalPiercingSkill(skillDefinition)
                    ? _handle_directional_piercing_skill_command(
                        active_unit,
                        command,
                        skillDefinition,
                        policy.GroundCastVariantDefinition,
                        batch
                    )
                    : _handle_ground_skill_command(
                        active_unit,
                        command,
                        skillDefinition,
                        policy.GroundCastVariantDefinition,
                        batch
                    );
            CompleteEquipmentSpell(active_unit);
            if (requiresSourceRelocation
                ? active_unit.GetAnchorCoord() != sourceBeforeGroundEffect
                : definitionApplied || IsEquipmentSkillCommand(command))
            {
                CommitEquipmentSkillUsageIfNeeded(
                    active_unit,
                    command,
                    batch,
                    BuildEquipmentSkillUseOutcome(outcomeSnapshot)
                );
            }
            if (definitionApplied && ShouldGrantSkillMasteryForCommand(command, active_unit, skillDefinition))
            {
                _grant_skill_mastery_if_needed(active_unit, skillDefinition, batch);
            }
            Runtime?._skill_mastery_service.Clear();
            return;
        }

        Runtime?._skill_mastery_service.Clear();
        return;
    }

    private static bool IsEquipmentSkillCommand(BattleCommand command)
    {
        StringName skillEntryId = ProgressionDataUtils.to_string_name(
            command?.skill_entry_id ?? new StringName("")
        );
        return skillEntryId.ToString().StartsWith("equipment_skill:", StringComparison.Ordinal);
    }

    private bool IsGrantedActionOnlyEquipmentSkillCommand(
        BattleUnitState unit,
        BattleCommand command,
        BattleSkillResolutionPolicy policy,
        out BattleAvailableSkillEntry entry
    )
    {
        entry = null;
        BattleRuntimeModule runtime = Runtime;
        if (
            runtime == null
            || unit == null
            || command == null
            || policy == null
            || (policy.EffectDefinitions?.Count ?? 0) != 0
        )
        {
            return false;
        }

        // This collector keeps every effective kind, including ground terrain and precast movement.
        if (
            CollectUnitSkillEffectDefinitions(
                runtime.GetSkillDefinitionTyped(command.skill_id),
                policy.ExecutionCastVariantDefinition,
                unit
            ).Count > 0
        )
        {
            return false;
        }

        BattleSkillAccessResult accessResult = CreateSkillAvailabilityService()
            .ValidateSkillEntryAccess(
                new BattleSkillAvailabilityQuery
                {
                    User = unit,
                    Consumer = BattleSkillAvailabilityConsumer.PreviewExecution,
                    IncludeKnownSkills = false,
                    IncludeEquipmentSkills = true,
                    WorldStep = runtime.GetBattleWorldStep(),
                    BattleState = runtime._state,
                },
                command.skill_entry_id,
                command.skill_id
            );
        entry = accessResult.Entry;
        return accessResult.Allowed
            && entry != null
            && entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill
            && entry.EquipmentBindingId != ""
            && entry.EquipmentGrantedActionId != "";
    }

    internal bool CommitEquipmentSkillUsageIfNeeded(
        BattleUnitState unit,
        BattleCommand command,
        BattleEventBatch batch = null,
        BattleEquipmentSkillUseOutcome skillOutcome = null
    )
    {
        BattleRuntimeModule runtime = Runtime;
        if (runtime == null || unit == null || command == null)
            return false;
        if (_resourceCommand?.Entry?.BattleResourceAction != null && _resourceCommand.Unit == unit
            && !_resourceCommand.Committed) return false;
        BattleSkillAvailabilityService service = CreateSkillAvailabilityService();
        var query = new BattleSkillAvailabilityQuery
        {
            User = unit,
            Consumer = BattleSkillAvailabilityConsumer.PreviewExecution,
            IncludeKnownSkills = false,
            IncludeEquipmentSkills = true,
            WorldStep = runtime.GetBattleWorldStep(),
            BattleState = runtime._state,
        };
        if (
            !service.TryResolveSkillEntry(
                query,
                command.skill_entry_id,
                out BattleAvailableSkillEntry committedEntry
            )
            || committedEntry?.EntryRef.SkillId != command.skill_id
            || committedEntry.EntryRef.SourceKind
                != BattleSkillEntrySourceKind.EquipmentSkill
        )
            return false;

        bool committed = _resourceCommand?.Committed == true && _resourceCommand.Unit == unit
            || EquipmentAbilityUsageRuntime.TryCommitUsage(
            unit,
            committedEntry,
            runtime.GetBattleWorldStep(),
            runtime._state
        );
        if (!committed) return false;
        bool temporaryPrepared = runtime.ApplyTemporarySkillPreparation(unit, committedEntry, batch);
        bool stealthApplied = runtime.ApplyEquipmentStealthSkill(unit, command, batch);
        bool triggered = runtime._equipment_ability_runtime_service?.ResolveGrantedSkillUsed(
            new BattleEquipmentAbilityGrantedSkillUsedContext
            {
                SourceUnit = unit,
                TargetUnit = ResolveCommandPrimaryTargetUnit(runtime._state, command),
                TargetCoord = command.target_coord == new Vector2I(-1, -1) ? null : command.target_coord,
                BattleState = runtime._state,
                Batch = batch,
                BindingId = committedEntry.EquipmentBindingId,
                GrantedActionId = committedEntry.EquipmentGrantedActionId,
                SkillId = committedEntry.EntryRef.SkillId,
                SkillEntryId = committedEntry.EntryRef.SkillEntryId,
                SkillOutcome = skillOutcome ?? BattleEquipmentSkillUseOutcome.Empty,
            }
        ) == true;
        if (committed || triggered || stealthApplied || temporaryPrepared)
            batch?.AddChangedUnitId(unit.unit_id);
        return committed || triggered || stealthApplied || temporaryPrepared;
    }

    private static BattleUnitState ResolveCommandPrimaryTargetUnit(
        BattleState state,
        BattleCommand command
    )
    {
        if (state == null || command == null)
            return null;
        StringName targetUnitId = ProgressionDataUtils.to_string_name(command.target_unit_id);
        if (targetUnitId != "" && state.TryGetUnitTyped(targetUnitId, out BattleUnitState target))
            return target;
        foreach (StringName candidateId in command.TargetUnitIdsTyped ?? Array.Empty<StringName>())
        {
            targetUnitId = ProgressionDataUtils.to_string_name(candidateId);
            if (targetUnitId != "" && state.TryGetUnitTyped(targetUnitId, out target))
                return target;
        }
        return null;
    }

    private static bool ShouldGrantSkillMasteryForCommand(
        BattleCommand command,
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    )
    {
        if (activeUnit.CurrentSkillProgressionEligibility == SkillProgressionEligibility.Ineligible) return false;
        if (!IsEquipmentSkillCommand(command))
        {
            return true;
        }

        StringName skillId = ProgressionDataUtils.to_string_name(
            skillDefinition?.SkillId ?? command?.skill_id ?? new StringName("")
        );
        return UnitHasLearnedActiveSkill(activeUnit, skillId);
    }

    private static bool UnitHasLearnedActiveSkill(BattleUnitState unit, StringName skillId)
    {
        if (unit == null || skillId == "")
        {
            return false;
        }
        if (unit.KnowsActiveSkill(skillId))
        {
            return true;
        }
        return unit.GetKnownSkillLevelTyped(skillId, 0) > 0;
    }

    private IDisposable PushScopedCommandSkillLevel(
        BattleUnitState unitState,
        StringName skillId,
        int skillLevel
    )
    {
        StringName previousUnitId = _scopedCommandSkillUnitId;
        StringName previousSkillId = _scopedCommandSkillId;
        int previousSkillLevel = _scopedCommandSkillLevel;
        _scopedCommandSkillUnitId = ProgressionDataUtils.to_string_name(unitState?.unit_id ?? "");
        _scopedCommandSkillId = ProgressionDataUtils.to_string_name(skillId);
        _scopedCommandSkillLevel = Math.Max(skillLevel, 0);
        return new ScopedCommandSkillLevelScope(
            this,
            previousUnitId,
            previousSkillId,
            previousSkillLevel
        );
    }

    private void RestoreScopedCommandSkillLevel(
        StringName unitId,
        StringName skillId,
        int skillLevel
    )
    {
        _scopedCommandSkillUnitId = ProgressionDataUtils.to_string_name(unitId);
        _scopedCommandSkillId = ProgressionDataUtils.to_string_name(skillId);
        _scopedCommandSkillLevel = Math.Max(skillLevel, 0);
    }

    private sealed class ScopedCommandSkillLevelScope : IDisposable
    {
        private BattleSkillExecutionOrchestrator _owner;
        private readonly StringName _previousUnitId;
        private readonly StringName _previousSkillId;
        private readonly int _previousSkillLevel;

        internal ScopedCommandSkillLevelScope(
            BattleSkillExecutionOrchestrator owner,
            StringName previousUnitId,
            StringName previousSkillId,
            int previousSkillLevel
        )
        {
            _owner = owner;
            _previousUnitId = previousUnitId;
            _previousSkillId = previousSkillId;
            _previousSkillLevel = previousSkillLevel;
        }

        public void Dispose()
        {
            BattleSkillExecutionOrchestrator owner = _owner;
            _owner = null;
            owner?.RestoreScopedCommandSkillLevel(
                _previousUnitId,
                _previousSkillId,
                _previousSkillLevel
            );
        }
    }

    private BattleSkillUseOutcomeSnapshot CaptureSkillUseOutcomeSnapshot(
        BattleCommand command,
        bool allowRepeat
    )
    {
        BattleState state = RtState();
        if (state == null || command == null)
            return BattleSkillUseOutcomeSnapshot.Empty;
        GStringNameArray targetUnitIds = _normalize_target_unit_ids(command, allowRepeat);
        return CaptureSkillUseOutcomeSnapshot(targetUnitIds);
    }

    private BattleSkillUseOutcomeSnapshot CaptureGroundSkillUseOutcomeSnapshot(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleCommand command
    )
    {
        BattleState state = RtState();
        if (
            state == null
            || Runtime == null
            || activeUnit == null
            || skillDefinition == null
            || castVariantDefinition == null
            || command == null
        )
        {
            return BattleSkillUseOutcomeSnapshot.Empty;
        }

        BattleGroundSkillValidationResult validation =
            Runtime.ValidateGroundSkillCommandResultTyped(
                activeUnit,
                skillDefinition,
                castVariantDefinition,
                command
            );
        if (!validation.Allowed)
        {
            return BattleSkillUseOutcomeSnapshot.Empty;
        }

        IReadOnlyList<Vector2I> targetCoords = validation.TargetCoords ?? Array.Empty<Vector2I>();
        BattleGroundEffectBarrierClipContext barrierClip = _skillPreviewService.PreviewGroundEffectBarrierClipContext(
            new BattleUnitReadView(activeUnit),
            skillDefinition,
            castVariantDefinition,
            targetCoords
        );
        IReadOnlyList<StringName> targetUnitIds = Runtime.CollectGroundPreviewUnitIdsTyped(
            activeUnit,
            skillDefinition,
            barrierClip.UnitEffectDefinitions,
            barrierClip.UnitEffectCoords
        );
        return CaptureSkillUseOutcomeSnapshot(targetUnitIds);
    }

    private BattleSkillUseOutcomeSnapshot CaptureSkillUseOutcomeSnapshot(
        IEnumerable<StringName> targetUnitIds
    )
    {
        BattleState state = RtState();
        if (state == null)
            return BattleSkillUseOutcomeSnapshot.Empty;
        var snapshots = new Dictionary<StringName, BattleSkillTargetBeforeState>();
        foreach (StringName rawId in targetUnitIds)
        {
            StringName unitId = ProgressionDataUtils.to_string_name(rawId);
            if (unitId == "" || snapshots.ContainsKey(unitId))
                continue;
            if (!state.TryGetUnitTyped(unitId, out BattleUnitState targetUnit) || targetUnit == null)
                continue;
            snapshots[unitId] = new BattleSkillTargetBeforeState(
                targetUnit.GetCurrentHp(),
                targetUnit.IsAlive(),
                targetUnit.GetAnchorCoord()
            );
        }
        return snapshots.Count == 0
            ? BattleSkillUseOutcomeSnapshot.Empty
            : new BattleSkillUseOutcomeSnapshot(snapshots);
    }

    private BattleEquipmentSkillUseOutcome BuildEquipmentSkillUseOutcome(
        BattleSkillUseOutcomeSnapshot snapshot
    )
    {
        if (snapshot == null || snapshot.Targets.Count == 0)
            return BattleEquipmentSkillUseOutcome.Empty;
        BattleState state = RtState();
        if (state == null)
            return BattleEquipmentSkillUseOutcome.Empty;

        var targetUnitIds = new List<StringName>();
        int damagedTargetCount = 0;
        int killedTargetCount = 0;
        int hpDamageDealt = 0;
        int movedTargetCount = 0;
        int unmovedTargetCount = 0;
        foreach (KeyValuePair<StringName, BattleSkillTargetBeforeState> entry in snapshot.Targets)
        {
            StringName unitId = entry.Key;
            if (unitId == "")
                continue;
            targetUnitIds.Add(unitId);
            if (!state.TryGetUnitTyped(unitId, out BattleUnitState targetUnit) || targetUnit == null)
                continue;
            int hpDamage = Math.Max(entry.Value.HpBefore - targetUnit.GetCurrentHp(), 0);
            if (hpDamage > 0)
            {
                damagedTargetCount++;
                hpDamageDealt += hpDamage;
            }
            if (targetUnit.GetAnchorCoord() != entry.Value.CoordBefore)
                movedTargetCount++;
            else
                unmovedTargetCount++;
            if (entry.Value.WasAlive && !targetUnit.IsAlive())
                killedTargetCount++;
        }

        return new BattleEquipmentSkillUseOutcome
        {
            TargetUnitIds = targetUnitIds,
            DamagedTargetCount = damagedTargetCount,
            KilledTargetCount = killedTargetCount,
            HpDamageDealt = hpDamageDealt,
            MovedTargetCount = movedTargetCount,
            UnmovedTargetCount = unmovedTargetCount,
        };
    }

    internal static BattleKillProvenance BuildWeaponAttackKillProvenance(
        BattleUnitState sourceUnit,
        AttackEffectResolutionResult result,
        StringName sourceActionId
    )
    {
        return BattleKillProvenance.FromWeaponAttackResult(
            sourceUnit,
            result,
            BattleWeaponAttackOutcomeKind.StandardWeaponSkillAttack,
            sourceActionId
        );
    }

    private static bool ResultIncludesWeaponDamage(AttackEffectResolutionResult result)
    {
        foreach (DamageEventResult damageEvent in result.DamageEvents ?? Array.Empty<DamageEventResult>())
        {
            if (
                damageEvent.AddWeaponDice
                && damageEvent.WeaponDamageDice.Count > 0
                && damageEvent.WeaponDamageDice.Sides > 0
            )
            {
                return true;
            }
        }
        return false;
    }

    private sealed class BattleSkillUseOutcomeSnapshot
    {
        internal static readonly BattleSkillUseOutcomeSnapshot Empty = new(
            new Dictionary<StringName, BattleSkillTargetBeforeState>()
        );

        internal BattleSkillUseOutcomeSnapshot(
            IReadOnlyDictionary<StringName, BattleSkillTargetBeforeState> targets
        )
        {
            Targets = targets ?? new Dictionary<StringName, BattleSkillTargetBeforeState>();
        }

        internal IReadOnlyDictionary<StringName, BattleSkillTargetBeforeState> Targets { get; }
    }

    private readonly struct BattleSkillTargetBeforeState
    {
        internal BattleSkillTargetBeforeState(int hpBefore, bool wasAlive, Vector2I coordBefore)
        {
            HpBefore = Math.Max(hpBefore, 0);
            WasAlive = wasAlive;
            CoordBefore = coordBefore;
        }

        internal int HpBefore { get; }
        internal bool WasAlive { get; }
        internal Vector2I CoordBefore { get; }
    }

    internal bool ResolvePendingCast(
        BattleUnitState active_unit,
        BattlePendingCastState pending_cast,
        BattleEventBatch batch
    )
    {
        if (active_unit == null || pending_cast == null || Runtime == null)
        {
            return false;
        }
        SkillDefinition skillDefinition = Runtime.GetSkillDefinitionTyped(pending_cast.SkillId);
        int paidSkillLevel = pending_cast.CostTransaction?.SkillLevel ?? _get_unit_skill_level(active_unit, pending_cast.SkillId);
        RestoreHuntRoot(pending_cast.CostTransaction);
        using IDisposable resumedCommandLevel = PushScopedCommandSkillLevel(active_unit, pending_cast.SkillId, paidSkillLevel);
        using IDisposable resumedResolutionLevel = Runtime._skill_resolution_rules.PushScopedSkillLevel(active_unit, pending_cast.SkillId, paidSkillLevel);
        Runtime._attackActionCoordinator.CurrentRootDamageState?.RegisterAmbushPlan(active_unit.unit_id,
            pending_cast.CostTransaction?.AmbushPlan);
        using EquipmentRangedCommandScope equipmentRangedScope =
            ResumeEquipmentRangedCommand(active_unit, pending_cast.CostTransaction, batch);
        using EquipmentSpellScope equipmentSpellScope = new(active_unit, pending_cast.CostTransaction?.EquipmentSpellCast?.Clone());
        using IDisposable resumedProgression = active_unit.EnterSkillProgressionScope(
            pending_cast.CostTransaction?.TemporarySkillOrigin != null ? SkillProgressionEligibility.Ineligible : SkillProgressionEligibility.Eligible);
        // Completion is scheduled by the timeline, but the damage still belongs to the
        // command that paid for this cast. Keep the frozen command origin inside this
        // scope so status ticks and other timeline work remain excluded.
        BattleEquipmentSpellCast resumedSpell = active_unit.EquipmentSpellCast;
        using IDisposable resumedEffectOrigin = pending_cast.CostTransaction?.TemporarySkillOrigin != null
            ? Runtime.EffectExecutionContext.Push(BattleEffectOrigin.ReproducedSpell())
            : resumedSpell?.IsEquipmentTriggered == true
            ? Runtime.EffectExecutionContext.Push(BattleEffectOrigin.EquipmentAbility())
            : resumedSpell?.IsSpell == true || pending_cast.CostTransaction?.EquipmentMeleeCommandId is > 0
                || pending_cast.CostTransaction?.AmbushPlan != null
                ? Runtime.EffectExecutionContext.Push(BattleEffectOrigin.PlayerCommand())
                : null;
        using BattleWindupPresentationCapture windupPresentation =
            BattleWindupPresentationCapture.Begin(Runtime.GetState(), skillDefinition, active_unit, pending_cast, batch);
        if (pending_cast.IsWindup)
        {
            var validationCommand = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = active_unit.unit_id,
                skill_id = pending_cast.SkillId,
                skill_variant_id = pending_cast.VariantId,
                windup_tier = pending_cast.WindupSnapshot?.Tier ?? 0,
            };
            validationCommand.SetTargetUnitIds(pending_cast.TargetUnitIds);
            if (pending_cast.TargetUnitIds.Count > 0)
            {
                validationCommand.target_unit_id = pending_cast.TargetUnitIds[0];
            }
            BattleUnitSkillValidationResult completionValidation =
                _validate_unit_skill_targets_result(
                    active_unit,
                    validationCommand,
                    skillDefinition,
                    null,
                    requireAp: false
                );
            if (!completionValidation.Allowed)
            {
                windupPresentation?.Stop(BattleWindupStopReason.CompletionInvalid,
                    completionValidation.Message);
                batch?.AddLogLine(
                    $"{active_unit.display_name} 的 {skillDefinition?.DisplayName ?? pending_cast.SkillId.ToString()} 蓄力完成，但目标已不在有效攻击范围或视线内，攻击落空。"
                );
                return false;
            }
        }
        CombatCastVariantDefinition castVariantDefinition =
            pending_cast.TargetMode == BattleTargetMode.Ground
                ? Runtime?._skill_resolution_rules?.ResolveGroundCastVariantDefinition(
                    skillDefinition,
                    active_unit,
                    pending_cast.VariantId
                )
                : Runtime?._skill_resolution_rules?.ResolveUnitCastVariantDefinition(
                    skillDefinition,
                    active_unit,
                    pending_cast.VariantId
                );
        BattleSpellControlResult spellControlContext = BattleSpellControlResult.None(
            pending_cast.SpellControlMetadata ?? BattleSpellControlMetadata.Empty()
        );
        if (
            pending_cast.TargetMode != BattleTargetMode.Ground
            && CanApplyPendingUnitCastFromDefinitions(skillDefinition, castVariantDefinition, active_unit)
        )
        {
            Runtime._skill_mastery_service.Clear();
            List<CombatEffectDefinition> effectDefinitions = CollectUnitSkillEffectDefinitions(
                skillDefinition,
                castVariantDefinition,
                active_unit
            );
            if (pending_cast.WindupSnapshot is BattleWindupSnapshot windupSnapshot)
            {
                effectDefinitions = new List<CombatEffectDefinition>(
                    BattleWindupRules.ApplyWeaponDiceMultiplier(
                        effectDefinitions,
                        windupSnapshot.WeaponDiceMultiplier
                    )
                );
            }
            BattleEquipmentInsightRules.RebindEffects(active_unit.EquipmentSpellCast, skillDefinition, effectDefinitions);
            bool definitionApplied = ResolvePendingUnitCast(
                active_unit,
                pending_cast,
                skillDefinition,
                castVariantDefinition,
                effectDefinitions,
                batch,
                spellControlContext,
                windupPresentation
            );
            if (definitionApplied)
            {
                _grant_skill_mastery_if_needed(active_unit, skillDefinition, batch);
            }
            Runtime._skill_mastery_service.Clear();
            CompleteEquipmentSpell(active_unit);
            return definitionApplied;
        }
        if (
            pending_cast.TargetMode == BattleTargetMode.Ground
            && skillDefinition?.CombatProfile != null
            && castVariantDefinition != null
        )
        {
            Runtime._skill_mastery_service.Clear();
            bool definitionApplied = ResolvePendingGroundCast(
                active_unit,
                pending_cast,
                skillDefinition,
                castVariantDefinition,
                batch
            );
            if (definitionApplied)
            {
                _grant_skill_mastery_if_needed(active_unit, skillDefinition, batch);
            }
            Runtime._skill_mastery_service.Clear();
            CompleteEquipmentSpell(active_unit);
            return definitionApplied;
        }

        Runtime._skill_mastery_service.Clear();
        return false;
    }

    private bool ResolvePendingUnitCast(
        BattleUnitState activeUnit,
        BattlePendingCastState pendingCast,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        BattleSpellControlResult spellControlContext,
        BattleWindupPresentationCapture windupPresentation = null
    )
    {
        BattleState state = RtState();
        if (state == null)
        {
            return false;
        }
        using BattleLogicalAttackScope logicalAttack =
            BeginLogicalAttackForEffects(
                activeUnit,
                effectDefinitions,
                skillDefinition
            );
        try
        {
        BattleAttackActionContext actionContext =
            logicalAttack.Context;
        BattleRepeatAttackResolver repeatAttackResolver = Runtime?._repeat_attack_resolver;
        bool allowDeadTargets = BattleEffectTargetRequirementRules.AllowsDeadUnitTarget(
            effectDefinitions
        );
        var candidateUnits = new List<BattleUnitState>();
        foreach (StringName targetUnitId in pendingCast.TargetUnitIds)
        {
            if (
                state.TryGetUnitTyped(targetUnitId, out BattleUnitState candidateUnit)
                && (candidateUnit.IsAlive() || allowDeadTargets)
            )
            {
                candidateUnits.Add(candidateUnit);
            }
        }
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>> targetPlan =
            BuildUnitEffectTargetPlan(
                activeUnit,
                skillDefinition,
                effectDefinitions,
                candidateUnits
            );
        IReadOnlyList<BattleUnitState> plannedTargets = CollectPlannedTargetsOrValidatedTargets(
            effectDefinitions,
            targetPlan,
            candidateUnits
        );
        using BattleEquipmentDefenseEvent defenseEvent = BattleEquipmentDefenseEventRules.Begin(actionContext, state, activeUnit,
            plannedTargets.Where(t => CollectPlannedEffectsForTarget(effectDefinitions, targetPlan, t.unit_id)
                .Any(e => e.EffectKind == BattleEffectKind.Damage)), Runtime?.GetGridService());
        bool applied = false;
        foreach (BattleUnitState targetUnit in plannedTargets)
        {
            if (activeUnit?.IsAlive() != true || !ReferenceEquals(state.GetUnit(activeUnit.unit_id), activeUnit)) break;
            if (targetUnit == null || (!targetUnit.IsAlive() && !allowDeadTargets))
            {
                continue;
            }
            IReadOnlyList<CombatEffectDefinition> targetEffects =
                CollectPlannedEffectsForTarget(
                    effectDefinitions,
                    targetPlan,
                    targetUnit.unit_id
                );
            CombatEffectDefinition repeatAttackEffect =
                repeatAttackResolver?.get_repeat_attack_effect_def(targetEffects);
            if (repeatAttackEffect != null)
            {
                if (
                    repeatAttackResolver != null
                    && repeatAttackResolver.ApplyRepeatAttackSkillResult(
                        activeUnit,
                        targetUnit,
                        skillDefinition,
                        targetEffects,
                        repeatAttackEffect,
                        batch,
                        actionContext,
                        castVariantDefinition
                    )
                )
                {
                    applied = true;
                }
                continue;
            }
            if (
                _apply_unit_skill_result(
                    activeUnit,
                    targetUnit,
                    skillDefinition,
                    castVariantDefinition,
                    targetEffects,
                    batch,
                    actionContext,
                    spellControlContext,
                    resolution_sink: windupPresentation == null ? null : windupPresentation.CaptureAttack
                )
            )
            {
                applied = true;
            }
        }
        logicalAttack.Complete();
        if (activeUnit.EquipmentSpellCast != null) activeUnit.EquipmentSpellCast.ResolutionCompleted = true;
        return applied;
        }
        catch
        {
            Runtime?.AbortActiveReactionBoundary();
            throw;
        }
    }

    private BattleLogicalAttackScope BeginLogicalAttackForEffects(
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        SkillDefinition skillDefinition = null
    )
    {
        ArgumentNullException.ThrowIfNull(sourceUnit);
        BattleRuntimeModule runtime = Runtime
            ?? throw new InvalidOperationException(
                "battle runtime is not bound"
            );
        BattleAttackDeliveryKind deliveryKind = BattleAttackDeliveryRules.Resolve(
            skillDefinition,
            effectDefinitions ?? Array.Empty<CombatEffectDefinition>(),
            sourceUnit
        );
        return runtime.BeginLogicalAttack(deliveryKind);
    }

    private bool ResolvePendingGroundCast(
        BattleUnitState activeUnit,
        BattlePendingCastState pendingCast,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleEventBatch batch
    )
    {
        IReadOnlyList<Vector2I> targetCoords = pendingCast.TargetCoords;
        if (targetCoords == null || targetCoords.Count == 0)
        {
            return false;
        }
        using IBattleGroundPresentationCapture groundPresentation =
            BattleGroundImpactPresentationCapture.Begin(Runtime.GetState(), activeUnit,
                skillDefinition, targetCoords, batch);
        if (
            Runtime?.ApplyGroundPrecastSpecialEffectsTyped(
                activeUnit,
                skillDefinition,
                castVariantDefinition,
                targetCoords,
                batch
            ) != true
        )
        {
            return false;
        }
        BattleGroundEffectBarrierClipContext barrierClip = ResolveGroundEffectBarrierClipContext(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            targetCoords,
            batch
        );
        BattleEquipmentInsightRules.RebindEffects(activeUnit.EquipmentSpellCast, skillDefinition, barrierClip.UnitEffectDefinitions);
        groundPresentation?.Released(targetCoords, barrierClip);
        BattleGroundUnitEffectsResult unitResult = Runtime.ApplyGroundUnitEffectsResultTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            barrierClip.UnitEffectDefinitions,
            barrierClip.UnitEffectCoords,
            batch,
            targetCoords,
            barrierClip.VisibleEffectCoords,
            groundPresentation
        );
        BattleGroundTerrainEffectsResult terrainResult =
            Runtime.ApplyGroundTerrainEffectsResultTyped(
                activeUnit,
                skillDefinition,
                barrierClip.TerrainEffectDefinitions,
                barrierClip.TerrainEffectCoords,
                batch
            );
        RecordBarrierOnlyGroundMastery(
            activeUnit,
            skillDefinition,
            barrierClip,
            unitResult,
            terrainResult
        );
        bool applied =
            barrierClip.BarrierApplied || unitResult.Applied || terrainResult.Applied;
        if (applied)
        {
            batch?.AddLogLine(
                $"{activeUnit.display_name} 使用 {_format_skill_variant_label(skillDefinition, castVariantDefinition)}，影响了 {barrierClip.VisibleEffectCoords.Count} 个地格、{unitResult.AffectedUnitCount} 个单位。"
            );
        }
        if (activeUnit.EquipmentSpellCast != null) activeUnit.EquipmentSpellCast.ResolutionCompleted = true;
        return applied;
    }

    internal bool _handle_meteor_swarm_skill_command(
        BattleUnitState active_unit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleEventBatch batch
    )
    {
        BattleMeteorSwarmResolver meteorResolver = Runtime?._meteor_swarm_resolver;
        BattleSkillOutcomeCommitter outcomeCommitter = Runtime?._skill_outcome_committer;
        if (_runtime == null || meteorResolver == null || outcomeCommitter == null)
        {
            batch?.AddLogLine("该禁咒结算尚未接入。");
            return false;
        }
        BattleGroundSkillValidationResult validation =
            Runtime?.ValidateGroundSkillCommandResultTyped(
                active_unit,
                skillDefinition,
                castVariantDefinition,
                command
            ) ?? BattleGroundSkillValidationResult.Denied("地面技能目标无效。");
        if (!validation.Allowed)
        {
            batch?.AddLogLine(
                string.IsNullOrEmpty(validation.Message) ? "技能或目标无效。" : validation.Message
            );
            return false;
        }
        IReadOnlyList<Vector2I> targetCoords = validation.TargetCoords ?? Array.Empty<Vector2I>();
        if (targetCoords.Count == 0)
        {
            batch?.AddLogLine("技能或目标无效。");
            return false;
        }

        int mpBeforeCost = active_unit?.GetCurrentMp() ?? 0;
        if (!_consume_skill_costs(active_unit, skillDefinition, castVariantDefinition, batch))
        {
            return false;
        }
        Runtime?.FaceCommittedSkill(active_unit, command, batch, skillDefinition, castVariantDefinition);
        _record_skill_attempt(active_unit, command?.skill_id ?? new StringName(""));
        int spentMp = Math.Max(mpBeforeCost - (active_unit?.GetCurrentMp() ?? 0), 0);
        CombatSkillResourceCosts costs = _get_effective_skill_resource_costs(
            active_unit,
            skillDefinition
        );
        _record_action_issued(
            active_unit,
            BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            costs.ApCost
        );
        _append_changed_unit_id(batch, active_unit?.unit_id ?? new StringName(""));

        if (ResolveSpellReactionsAfterCost(active_unit, skillDefinition, batch).Interrupted)
            return false;

        BattleSpellControlResult spellControlContext = _resolve_ground_spell_control_after_cost_result(
            active_unit,
            skillDefinition,
            spentMp,
            batch
        );
        if (spellControlContext.SkipEffects)
        {
            return false;
        }

        BattleGroundBacklashTargetResult driftContext =
            Runtime
                ?._magic_backlash_resolver.BuildGroundBacklashTargetCoordsResult(
                    skillDefinition,
                    targetCoords,
                    Runtime.GetState(),
                    Runtime.GetGridService(),
                    spellControlContext
                ) ?? BattleGroundBacklashTargetResult.None(targetCoords);
        IReadOnlyList<Vector2I> finalTargetCoords =
            driftContext.TargetCoords ?? Array.Empty<Vector2I>();
        if (finalTargetCoords.Count == 0)
        {
            finalTargetCoords = targetCoords;
        }
        if (driftContext.BacklashTriggered)
        {
            Runtime?._magic_backlash_resolver.AppendGroundBacklashLog(
                active_unit,
                skillDefinition,
                driftContext,
                batch as BattleEventBatch
            );
        }

        MeteorSwarmCastContext context = meteorResolver.BuildCastContextTyped(
            active_unit,
            command,
            skillDefinition,
            castVariantDefinition,
            targetCoords[0],
            finalTargetCoords[0],
            spellControlContext,
            driftContext
        );
        MeteorSwarmTargetPlan plan = meteorResolver.BuildTargetPlanTyped(context);
        using var logicalAttack = Runtime.BeginLogicalAttack(BattleAttackDeliveryKind.NonWeapon);
        MeteorSwarmCommitResult result = meteorResolver.ResolveTyped(plan, logicalAttack.Context);
        logicalAttack.Complete();
        return outcomeCommitter.CommitMeteorSwarmResult(result, batch);
    }

    internal string _build_skill_log_subject_label(
        BattleUnitState source_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        string actorLabel =
            source_unit != null
            && !string.IsNullOrEmpty(source_unit.display_name)
                ? source_unit.display_name
                : "未知单位";
        string skillLabel = _format_skill_variant_label(skillDefinition, castVariantDefinition);
        if (string.IsNullOrEmpty(skillLabel) && skillDefinition != null)
        {
            skillLabel = skillDefinition.DisplayName;
        }
        if (string.IsNullOrEmpty(skillLabel))
        {
            skillLabel = "技能";
        }
        return $"{actorLabel} 使用 {skillLabel}";
    }

    internal bool _handle_unit_skill_command(
        BattleUnitState active_unit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        bool allowGrantedActionOnly = false
    )
    {
        if (BattleSequentialLineHitRules.IsSequentialLineHitSkill(skillDefinition))
        {
            return _handle_sequential_line_hit_skill_command(
                active_unit,
                command,
                skillDefinition,
                castVariantDefinition,
                effectDefinitions,
                batch
            );
        }
        if (BattleLineThroughAttackRules.IsLineThroughAttackSkill(skillDefinition))
        {
            return _handle_line_through_attack_skill_command(
                active_unit,
                command,
                skillDefinition,
                castVariantDefinition,
                effectDefinitions,
                batch
            );
        }
        if (BattleTargetSlotCostRules.UsesOrderedTargetSlots(skillDefinition))
        {
            return _handle_ordered_unit_target_slots_skill_command(
                active_unit,
                command,
                skillDefinition,
                castVariantDefinition,
                effectDefinitions,
                batch
            );
        }
        BattleUnitSkillValidationResult validation = _validate_unit_skill_targets_result(
            active_unit,
            command,
            skillDefinition,
            castVariantDefinition
        );
        bool isRandomChain = IsRandomChainSkill(skillDefinition);
        if (!validation.Allowed || (!isRandomChain && validation.TargetUnits.Count == 0))
        {
            return false;
        }

        IReadOnlyList<CombatEffectDefinition> resolvedEffectDefinitions =
            effectDefinitions
            ?? CollectUnitSkillEffectDefinitions(skillDefinition, castVariantDefinition, active_unit);
        CombatEffectDefinition sourceRetreatEffect =
            BattleSourceRetreatRules.FindEffect(resolvedEffectDefinitions);
        if (!CanApplyUnitSkillOrRepeatResultFromDefinitions(resolvedEffectDefinitions))
        {
            return allowGrantedActionOnly
                && _consume_skill_costs(
                    active_unit,
                    skillDefinition,
                    castVariantDefinition,
                    batch
                );
        }
        if (sourceRetreatEffect != null && isRandomChain)
        {
            return false;
        }

        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>> targetPlan =
            isRandomChain
                ? null
                : BuildUnitEffectTargetPlan(
                    active_unit,
                    skillDefinition,
                    resolvedEffectDefinitions,
                    validation.TargetUnits
                );
        IReadOnlyList<BattleUnitState> plannedTargets =
            isRandomChain
                ? validation.TargetUnits
                : CollectPlannedTargetsOrValidatedTargets(
                    resolvedEffectDefinitions,
                    targetPlan,
                    validation.TargetUnits
                );
        if (!isRandomChain && plannedTargets.Count == 0)
        {
            return false;
        }

        Vector2I sourceRetreatTargetCoord =
            sourceRetreatEffect != null && plannedTargets.Count == 1
                ? plannedTargets[0].GetAnchorCoord()
                : new Vector2I(-1, -1);
        BattleUnitState approachAttackTarget =
            BattleApproachAttackRules.IsApproachAttackSkill(skillDefinition)
            && plannedTargets.Count == 1
                ? plannedTargets[0]
                : null;

        BattleUnitState rearAttackTarget = skillDefinition?.CombatProfile?.RearAttack != null
            && plannedTargets.Count == 1 ? plannedTargets[0] : null;
        BattleRearAttackPlan rearAttackPlan = rearAttackTarget == null ? null
            : Runtime?._movement_service.BuildRearAttackPlan(active_unit, rearAttackTarget, skillDefinition);
        if (rearAttackTarget != null && rearAttackPlan?.Allowed != true) return false;

        BattleBlinkStrikePresentationStyle blinkStyle = skillDefinition?.CombatProfile?.RearAttack?.PresentationStyle
            ?? BattleBlinkStrikePresentationStyle.None;
        BattleActionUnitSnapshot blinkSourceBefore = blinkStyle == BattleBlinkStrikePresentationStyle.None
            ? null : BattleActionUnitSnapshotCapture.Snapshot(Runtime._state, active_unit);
        BattleActionUnitSnapshot blinkTargetBefore = blinkStyle == BattleBlinkStrikePresentationStyle.None
            ? null : BattleActionUnitSnapshotCapture.Snapshot(Runtime._state, rearAttackTarget);
        bool presentsChain = BattleChainPresentationCapture.IsLightningChain(resolvedEffectDefinitions);
        BattleActionUnitSnapshot chainSourceBefore = presentsChain
            ? BattleActionUnitSnapshotCapture.Snapshot(Runtime._state, active_unit) : null;

        if (!_consume_skill_costs(active_unit, skillDefinition, castVariantDefinition, batch))
        {
            return false;
        }
        using BattleBlinkStrikePresentationCapture blinkPresentation = blinkStyle == BattleBlinkStrikePresentationStyle.None
            ? null : new BattleBlinkStrikePresentationCapture(Runtime._state, active_unit, rearAttackTarget,
                batch, rearAttackPlan, blinkStyle, blinkSourceBefore, blinkTargetBefore);
        using BattleChainPresentationCapture chainPresentation = presentsChain
            ? new BattleChainPresentationCapture(Runtime._state, active_unit, batch, chainSourceBefore,
                skillDefinition.CombatProfile.AnimationProfileId) : null;
        using BattleRangedShotPresentationCapture rangedPresentation = plannedTargets.Count == 1
            && BattleRangedShotContentRules.Enabled(skillDefinition)
                ? new(Runtime._state, active_unit, plannedTargets[0], batch,
                    skillDefinition.CombatProfile.AnimationProfileId) : null;
        using BattleEnergySlashPresentationCapture energySlashPresentation = plannedTargets.Count == 1
            && BattleEnergySlashContentRules.Enabled(skillDefinition)
                ? new(Runtime._state, active_unit, plannedTargets[0], batch,
                    skillDefinition.CombatProfile.AnimationProfileId) : null;
        using BattleUnitSpellPresentationCapture unitSpellPresentation = plannedTargets.Count == 1
            && BattleUnitSpellContentRules.Enabled(skillDefinition)
                ? new(Runtime._state, active_unit, plannedTargets[0], batch,
                    skillDefinition.CombatProfile.AnimationProfileId) : null;
        Runtime?.FaceCommittedSkill(active_unit, command, batch, skillDefinition, castVariantDefinition);
        CombatSkillResourceCosts costs = _get_effective_skill_resource_costs(
            active_unit,
            skillDefinition
        );
        _record_action_issued(
            active_unit,
            BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            costs.ApCost
        );
        _append_changed_unit_id(batch, active_unit.unit_id);

        if (ResolveSpellReactionsAfterCost(active_unit, skillDefinition, batch).Interrupted)
            return false;

        BattleSpellControlResult spellControlContext = _resolve_unit_spell_control_after_cost_result(
            active_unit,
            skillDefinition,
            batch
        );
        chainPresentation?.SetSpellControl(spellControlContext);
        blinkPresentation?.CapturePrelude();
        if (spellControlContext.SkipEffects)
        {
            return true;
        }

        if (rearAttackTarget != null)
        {
            bool landingReady = Runtime?._movement_service.ExecuteRearAttackLanding(
                active_unit, rearAttackTarget, skillDefinition, rearAttackPlan, batch,
                blinkPresentation == null ? null : blinkPresentation.CaptureLanding) == true;
            blinkPresentation?.CaptureLandingReactions();
            if (!landingReady)
                return true;
            Runtime.FaceCommittedSkill(active_unit, command, batch, skillDefinition, castVariantDefinition);
        }

        if (approachAttackTarget != null)
        {
            BattleValidatedMoveExecutionResult advanceResult =
                Runtime?._movement_service.ExecuteApproachAttackAdvance(
                    active_unit,
                    approachAttackTarget,
                    skillDefinition,
                    batch
                ) ?? new BattleValidatedMoveExecutionResult();
            if (
                !advanceResult.ReachedTarget
                || !BattleApproachAttackRules.IsAttackReadyAfterAdvance(
                    Runtime?.GetGridService(),
                    active_unit,
                    approachAttackTarget,
                    skillDefinition
                )
            )
            {
                batch?.AddLogLine(
                    "踏步推进后目标、武器或攻击距离已失效，后续攻击取消；已支付费用与冷却不返还。"
                );
                return true;
            }
            Runtime?.FaceCommittedSkill(active_unit, command, batch, skillDefinition, castVariantDefinition);
        }

        using BattleLogicalAttackScope logicalAttack =
            BeginLogicalAttackForEffects(
                active_unit,
                resolvedEffectDefinitions,
                skillDefinition
            );
        try
        {
        BattleAttackActionContext actionContext =
            logicalAttack.Context;
        BattleRepeatAttackResolver repeatAttackResolver = Runtime?._repeat_attack_resolver;
        CombatEffectDefinition repeatAttackEffect =
            repeatAttackResolver?.get_repeat_attack_effect_def(resolvedEffectDefinitions);
        if (isRandomChain)
        {
            bool randomChainApplied =
                _randomChainSkillService._handle_random_chain_unit_skill_command(
                active_unit,
                skillDefinition,
                castVariantDefinition,
                batch,
                actionContext,
                resolvedEffectDefinitions,
                repeatAttackEffect,
                spellControlContext
            );
            logicalAttack.Complete();
            if (active_unit.EquipmentSpellCast != null) active_unit.EquipmentSpellCast.ResolutionCompleted = true;
            return randomChainApplied;
        }
        using BattleEquipmentDefenseEvent defenseEvent = BattleEquipmentDefenseEventRules.Begin(actionContext, RtState(), active_unit,
            plannedTargets.Where(t => CollectPlannedEffectsForTarget(resolvedEffectDefinitions, targetPlan, t.unit_id)
                .Any(e => e.EffectKind == BattleEffectKind.Damage)), Runtime?.GetGridService());
        bool applied = false;
        foreach (BattleUnitState targetUnit in plannedTargets)
        {
            if (active_unit?.IsAlive() != true || !ReferenceEquals(RtState()?.GetUnit(active_unit.unit_id), active_unit)) break;
            if (targetUnit == null || !ReferenceEquals(RtState()?.GetUnit(targetUnit.unit_id), targetUnit))
            {
                continue;
            }
            IReadOnlyList<CombatEffectDefinition> targetEffects =
                CollectPlannedEffectsForTarget(
                    resolvedEffectDefinitions,
                    targetPlan,
                    targetUnit.unit_id
                );
            CombatEffectDefinition targetRepeatAttackEffect =
                repeatAttackResolver?.get_repeat_attack_effect_def(targetEffects);
            if (targetRepeatAttackEffect != null)
            {
                if (
                    repeatAttackResolver != null
                    && repeatAttackResolver.ApplyRepeatAttackSkillResult(
                        active_unit,
                        targetUnit,
                        skillDefinition,
                        targetEffects,
                        targetRepeatAttackEffect,
                        batch,
                        actionContext,
                        castVariantDefinition
                    )
                )
                {
                    applied = true;
                }
                continue;
            }
            if (
                _apply_unit_skill_result(
                    active_unit,
                    targetUnit,
                    skillDefinition,
                    castVariantDefinition,
                    targetEffects,
                    batch,
                    actionContext,
                    spellControlContext,
                    resolution_sink: blinkPresentation == null ? null : blinkPresentation.CaptureAttack,
                    forced_move_context: BattleForcedMoveContext.FromDestination(
                        command.forced_move_destination_coord
                    ),
                    chain_presentation: chainPresentation,
                    ranged_presentation: rangedPresentation,
                    energy_slash_presentation: energySlashPresentation,
                    unit_spell_presentation: unitSpellPresentation
                )
            )
            {
                applied = true;
            }
        }
        if (sourceRetreatEffect != null)
        {
            Runtime?._movement_service.ExecuteSourceRetreat(
                active_unit,
                sourceRetreatTargetCoord,
                command.source_retreat_direction,
                sourceRetreatEffect.SourceRetreatDistance,
                batch
            );
            applied = true;
        }
        logicalAttack.Complete();
        if (active_unit.EquipmentSpellCast != null) active_unit.EquipmentSpellCast.ResolutionCompleted = true;
        return applied;
        }
        catch
        {
            Runtime?.AbortActiveReactionBoundary();
            throw;
        }
    }

    internal bool _handle_ground_skill_command(
        BattleUnitState active_unit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleEventBatch batch
    )
    {
        BattleGroundSkillValidationResult validation =
            Runtime?.ValidateGroundSkillCommandResultTyped(
                active_unit,
                skillDefinition,
                castVariantDefinition,
                command
            ) ?? BattleGroundSkillValidationResult.Denied("地面技能目标无效。");
        if (!validation.Allowed)
        {
            return false;
        }

        IReadOnlyList<Vector2I> targetCoords = validation.TargetCoords ?? Array.Empty<Vector2I>();
        string precastValidationMessage =
            Runtime?.GetGroundSpecialEffectValidationMessageTyped(
                active_unit,
                skillDefinition,
                castVariantDefinition,
                targetCoords
            ) ?? "";
        if (!string.IsNullOrEmpty(precastValidationMessage))
        {
            batch?.AddLogLine(precastValidationMessage);
            return false;
        }

        int mpBeforeCost = active_unit?.GetCurrentMp() ?? 0;
        if (!_consume_skill_costs(active_unit, skillDefinition, castVariantDefinition, batch))
        {
            return false;
        }
        Runtime?.FaceCommittedSkill(active_unit, command, batch, skillDefinition, castVariantDefinition);
        int spentMp = Math.Max(mpBeforeCost - (active_unit?.GetCurrentMp() ?? 0), 0);
        CombatSkillResourceCosts costs = _get_effective_skill_resource_costs(
            active_unit,
            skillDefinition
        );
        _record_action_issued(
            active_unit,
            BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            costs.ApCost
        );
        _append_changed_unit_id(batch, active_unit?.unit_id ?? new StringName(""));
        using IBattleGroundPresentationCapture groundPresentation =
            BattleGroundImpactPresentationCapture.Begin(Runtime.GetState(), active_unit,
                skillDefinition, targetCoords, batch);
        if (ResolveSpellReactionsAfterCost(active_unit, skillDefinition, batch).Interrupted)
            return false;
        BattleChargeResolver chargeResolver = Runtime?._charge_resolver;
        if (chargeResolver != null && chargeResolver.IsChargeOption(castVariantDefinition))
        {
            return chargeResolver.handle_charge_skill_command_result(
                active_unit,
                skillDefinition,
                castVariantDefinition,
                validation,
                batch
            );
        }
        BattleSpellControlResult spellControlContext =
            _resolve_ground_spell_control_after_cost_result(
                active_unit,
                skillDefinition,
                spentMp,
                batch
            );
        groundPresentation?.SetSpellControl(spellControlContext);
        if (spellControlContext.SkipEffects)
        {
            return false;
        }
        if (
            Runtime?.ApplyGroundPrecastSpecialEffectsTyped(
                active_unit,
                skillDefinition,
                castVariantDefinition,
                targetCoords,
                batch
            ) != true
        )
        {
            return false;
        }

        BattleGroundBacklashTargetResult driftContext =
            Runtime
                ?._magic_backlash_resolver.BuildGroundBacklashTargetCoordsResult(
                    skillDefinition,
                    targetCoords,
                    Runtime.GetState(),
                    Runtime.GetGridService(),
                    spellControlContext
                ) ?? BattleGroundBacklashTargetResult.None(targetCoords);
        if (driftContext.BacklashTriggered)
        {
            if (driftContext.TargetCoords.Count != 0)
            {
                targetCoords = driftContext.TargetCoords;
            }
            Runtime?._magic_backlash_resolver.AppendGroundBacklashLog(
                active_unit,
                skillDefinition,
                driftContext,
                batch
            );
        }
        BattleGroundEffectBarrierClipContext barrierClip = ResolveGroundEffectBarrierClipContext(
            active_unit,
            skillDefinition,
            castVariantDefinition,
            targetCoords,
            batch
        );
        BattleEquipmentInsightRules.RebindEffects(active_unit.EquipmentSpellCast, skillDefinition, barrierClip.UnitEffectDefinitions);
        groundPresentation?.Released(targetCoords, barrierClip);
        BattleGroundUnitEffectsResult unitResult = Runtime.ApplyGroundUnitEffectsResultTyped(
            active_unit,
            skillDefinition,
            castVariantDefinition,
            barrierClip.UnitEffectDefinitions,
            barrierClip.UnitEffectCoords,
            batch,
            targetCoords,
            barrierClip.VisibleEffectCoords,
            groundPresentation
        );
        BattleGroundTerrainEffectsResult terrainResult =
            Runtime.ApplyGroundTerrainEffectsResultTyped(
                active_unit,
                skillDefinition,
                barrierClip.TerrainEffectDefinitions,
                barrierClip.TerrainEffectCoords,
                batch
            );
        RecordBarrierOnlyGroundMastery(
            active_unit,
            skillDefinition,
            barrierClip,
            unitResult,
            terrainResult
        );
        bool applied =
            barrierClip.BarrierApplied || unitResult.Applied || terrainResult.Applied;

        if (applied)
        {
            batch?.AddLogLine(
                $"{active_unit.display_name} 使用 {_format_skill_variant_label(skillDefinition, castVariantDefinition)}，影响了 {barrierClip.VisibleEffectCoords.Count} 个地格、{unitResult.AffectedUnitCount} 个单位。"
            );
        }
        if (active_unit.EquipmentSpellCast != null) active_unit.EquipmentSpellCast.ResolutionCompleted = true;
        return applied;
    }

    internal UnitSkillEffectResolution ResolveUnitSkillEffectResult(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        BattleAttackActionContext actionContext,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        return _resolve_unit_skill_effect_resolution(
            active_unit,
            target_unit,
            skillDefinition,
            castVariantDefinition,
            effectDefinitions,
            batch,
            actionContext
        );
    }

    private UnitSkillEffectResolution _resolve_unit_skill_effect_resolution(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        BattleAttackActionContext actionContext,
        bool forceHitAllowCrit = false,
        int flatAttackBonus = 0,
        bool forceWeaponAttackResolution = false
    )
    {
        BattleSkillResolutionRules skillResolutionRules = Runtime?._skill_resolution_rules;
        BattleDamageResolver damageResolver = Runtime?._damage_resolver;
        if (damageResolver == null)
            return UnitSkillEffectResolution.FromResult(
                BattleDamageResolver.BuildEmptyResolutionResult(
                    skillDefinition?.SkillId ?? new StringName("")
                )
            );
        IReadOnlyList<CombatEffectDefinition> runtimeEffectDefinitions =
            effectDefinitions as IReadOnlyList<CombatEffectDefinition>
            ?? (effectDefinitions != null
                ? new List<CombatEffectDefinition>(effectDefinitions)
                : Array.Empty<CombatEffectDefinition>());
        if (
            forceWeaponAttackResolution
            || skillResolutionRules?.ShouldResolveUnitSkillAsFateAttack(
                    active_unit,
                    target_unit,
                    skillDefinition,
                    effectDefinitions
                ) == true
        )
        {
            bool forceHitNoCrit =
                skillResolutionRules?.IsForceHitNoCritSkill(skillDefinition, active_unit) == true;
            BattleAttackCheckPolicyService attackPolicy = Runtime?.GetAttackCheckPolicyService();
            BattleAttackCheckPolicyContext policyContext =
                attackPolicy?.BuildSkillDefinitionAttackContext(
                    RtState(),
                    active_unit,
                    target_unit,
                    skillDefinition,
                    new StringName("skill_attack_check"),
                    new StringName("execute"),
                    forceHitNoCrit,
                    runtimeEffectDefinitions
                );
            if (policyContext != null)
                policyContext.attack_action = actionContext;
            AttackCheckInput attackCheck =
                attackPolicy != null
                    ? attackPolicy.BuildAttackCheck(policyContext, flatAttackBonus, 0)
                    : new AttackCheckInput(invalid: true);
            if (forceHitNoCrit)
            {
                attackCheck = NormalizeForceHitNoCritAttackCheck(attackCheck);
            }
            var attackContext = new AttackContext
            {
                BattleState = RtState(),
                SkillId = skillDefinition?.SkillId ?? new StringName(""),
                EventBatch = batch,
                ForceHitAllowCrit = forceHitAllowCrit,
                DamageOriginKind = active_unit?.EquipmentSpellCast?.IsEquipmentTriggered == true
                    ? BattleDamageOriginKind.EquipmentTriggeredSkill : BattleDamageOriginKind.MainDirectEffect,
                Action = actionContext,
            };
            if (forceHitNoCrit)
            {
                attackContext.ForceHitNoCrit = true;
            }
            CombatEffectDefinition ritualPreparation = CommitRitualPreparation(active_unit, skillDefinition, attackCheck, actionContext);
            AttackEffectResolutionResult result = damageResolver.ResolveAttackEffects(
                active_unit,
                target_unit,
                runtimeEffectDefinitions,
                attackCheck,
                attackContext
            );
            result = ResolveRitualAttackRiders(active_unit, target_unit, skillDefinition, actionContext, batch, ritualPreparation, result);
            if (forceHitNoCrit)
            {
                return UnitSkillEffectResolution.FromResult(
                    result,
                    new[]
                    {
                        $"{skillDefinition?.DisplayName ?? "技能"}必定命中，且不会触发暴击。",
                    }
                );
            }
            return UnitSkillEffectResolution.FromResult(result);
        }
        if (runtimeEffectDefinitions.Count != 0)
        {
            AttackEffectResolutionResult result = damageResolver.ResolveEffects(
                active_unit,
                target_unit,
                runtimeEffectDefinitions,
                DamageResolutionContext
                    .ForSkill(skillDefinition?.SkillId ?? new StringName(""))
                    .WithBattleState(RtState())
                    .WithAttackAction(actionContext)
                    .WithSourceSkillLevel(
                        Math.Max(
                            _get_unit_skill_level(
                                active_unit,
                                skillDefinition?.SkillId ?? new StringName("")
                            ),
                            1
                        )
                    )
                    .WithDamageOriginKind(
                        BattleDamageOriginContentRules.ResolveProducerOrigin(
                            active_unit?.EquipmentSpellCast?.IsEquipmentTriggered == true
                                ? BattleDamageOriginKind.EquipmentTriggeredSkill : BattleDamageOriginKind.MainDirectEffect,
                            active_unit,
                            target_unit
                        )
                    )
                    .WithDamageApplicationHookContext(
                        batch,
                        Runtime?.CurrentEffectOriginForContingency
                            ?? BattleEffectOrigin.PlayerCommand()
                    )
            );
            return UnitSkillEffectResolution.FromResult(result);
        }
        return UnitSkillEffectResolution.FromResult(
            damageResolver.ResolveSkillResult(
                active_unit,
                target_unit,
                skillDefinition,
                RtState()
            )
        );
    }

    private static AttackCheckInput NormalizeForceHitNoCritAttackCheck(AttackCheckInput source)
    {
        return new AttackCheckInput(
            attackerBaseAttackBonus: source.AttackerBaseAttackBonus,
            attackerAttackBonus: source.AttackerAttackBonus,
            attackerBab: source.AttackerBab,
            targetArmorClass: source.TargetArmorClass,
            skillAttackBonus: source.SkillAttackBonus,
            lockedSkillHitBonus: source.LockedSkillHitBonus,
            situationalAttackBonus: source.SituationalAttackBonus,
            situationalAttackPenalty: source.SituationalAttackPenalty,
            requiredRoll: source.RequiredRoll,
            displayRequiredRoll: source.DisplayRequiredRoll,
            hitRatePercent: source.HitRatePercent,
            successRatePercent: source.SuccessRatePercent,
            baseHitRatePercent: source.BaseHitRatePercent,
            naturalOneAutoMiss: source.NaturalOneAutoMiss,
            naturalTwentyAutoHit: source.NaturalTwentyAutoHit,
            critThreshold: source.CritThreshold,
            fumbleLowEnd: source.FumbleLowEnd,
            critLocked: true,
            critGateDie: source.CritGateDie,
            forceHitNoCrit: true,
            skillId: source.SkillId,
            followUpAttackPenalty: source.FollowUpAttackPenalty,
            exponentialPenalty: source.ExponentialPenalty,
            isDisadvantage: source.IsDisadvantage,
            hasNonTerrainDisadvantage: source.HasNonTerrainDisadvantage,
            terrainAttackDisadvantage: source.TerrainAttackDisadvantage,
            invalid: source.Invalid,
            errorId: source.ErrorId,
            errorMessage: source.ErrorMessage,
            previewText: source.PreviewText
        );
    }

    internal bool CanProjectedSkillAffectTarget(BattleUnitState source, BattleUnitState target,
        SkillDefinition skill)
    {
        if (!_targetValidationService._can_skill_target_unit(source, target, skill, false))
            return false;
        // The canonical target validator owns terrain sight rules for each skill route.
        // RequiresLos alone must not add a stricter rule to AI follow-up projections.
        IReadOnlyList<CombatEffectDefinition> effects = Runtime._skill_resolution_rules
            .CollectUnitSkillEffectDefinitions(skill, null, source);
        return Runtime._layered_barrier_service?.PreviewSkillBarrierInteractionResult(
            source, target, skill, effects).Blocked != true;
    }

    internal bool _apply_unit_skill_result(
        BattleUnitState active_unit,
        BattleUnitState target_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        BattleAttackActionContext actionContext,
        BattleSpellControlResult spell_control_context = default,
        bool force_hit_allow_crit = false,
        int flat_attack_bonus = 0,
        Action<AttackEffectResolutionResult> resolution_sink = null,
        bool force_weapon_attack_resolution = false,
        bool record_skill_mastery = true,
        BattleForcedMoveContext forced_move_context = default,
        BattleChainPresentationCapture chain_presentation = null,
        BattleRangedShotPresentationCapture ranged_presentation = null,
        BattleOrderedProjectilePresentationCapture ordered_projectile_presentation = null,
        BattleEnergySlashPresentationCapture energy_slash_presentation = null,
        BattleSequentialLancePresentationCapture sequential_lance_presentation = null,
        BattleUnitSpellPresentationCapture unit_spell_presentation = null
    )
    {
        ArgumentNullException.ThrowIfNull(active_unit);
        ArgumentNullException.ThrowIfNull(target_unit);
        ArgumentNullException.ThrowIfNull(batch);
        effectDefinitions ??= Array.Empty<CombatEffectDefinition>();
        BattleRuntimeModule runtime = Runtime
            ?? throw new InvalidOperationException(
                "battle runtime is not bound"
            );
        BattleWeaponAttackOutcomeCommitter
            weaponAttackOutcomeCommitter =
                _weaponAttackOutcomeCommitter;
        BattleEquipmentDurabilityResultProjector
            durabilityResultProjector =
                _durabilityResultProjector;
        bool isWeaponAttack =
            BattleAttackDeliveryRules.IncludesWeaponDamage(
                effectDefinitions
            );
        // Automatic/reaction callers enter here after their own authorization. Manual
        // commands supply the capture reserved immediately after the successful payment.
        using BattleChainPresentationCapture ownedChainPresentation = chain_presentation == null
            && BattleChainPresentationCapture.IsLightningChain(effectDefinitions)
                ? new BattleChainPresentationCapture(runtime._state, active_unit, batch,
                    animationProfileId: skillDefinition?.CombatProfile?.AnimationProfileId ?? (StringName)"") : null;
        BattleChainPresentationCapture chainPresentation = chain_presentation ?? ownedChainPresentation;
        using BattleRangedShotPresentationCapture ownedRangedPresentation = ranged_presentation == null
            && BattleRangedShotContentRules.Enabled(skillDefinition)
                ? new(runtime._state, active_unit, target_unit, batch,
                    skillDefinition.CombatProfile.AnimationProfileId) : null;
        BattleRangedShotPresentationCapture rangedPresentation = ranged_presentation ?? ownedRangedPresentation;
        rangedPresentation?.BeforeContact(effectDefinitions);
        using BattleEnergySlashPresentationCapture ownedEnergySlashPresentation = energy_slash_presentation == null
            && BattleEnergySlashContentRules.Enabled(skillDefinition)
                ? new(runtime._state, active_unit, target_unit, batch,
                    skillDefinition.CombatProfile.AnimationProfileId) : null;
        BattleEnergySlashPresentationCapture energySlashPresentation = energy_slash_presentation ?? ownedEnergySlashPresentation;
        energySlashPresentation?.BeforeContact();
        using BattleUnitSpellPresentationCapture ownedUnitSpellPresentation = unit_spell_presentation == null
            && BattleUnitSpellContentRules.Enabled(skillDefinition)
                ? new(runtime._state, active_unit, target_unit, batch,
                    skillDefinition.CombatProfile.AnimationProfileId) : null;
        BattleUnitSpellPresentationCapture unitSpellPresentation = unit_spell_presentation ?? ownedUnitSpellPresentation;
        unitSpellPresentation?.BeforeContact();
        using var orbitFormation = BattleOrbitFormationCapture.TryCreate(runtime._state,
            active_unit, target_unit, skillDefinition, batch);
        chainPresentation?.SetSpellControl(spell_control_context);
        chainPresentation?.BeginHop();
        BattleActionUnitSnapshot chainOrigin = chainPresentation?.Snapshot(active_unit);
        BattleActionUnitSnapshot chainTargetBefore = chainPresentation?.Snapshot(target_unit);
        BattleLayeredBarrierService layeredBarrierService = Runtime?._layered_barrier_service;
        BattleBarrierInteractionResult barrierResult =
            layeredBarrierService != null
                ? layeredBarrierService.ResolveSkillBarrierInteractionResult(
                    active_unit,
                    target_unit,
                    skillDefinition,
                    effectDefinitions,
                    batch,
                    castVariantDefinition
                )
                : new BattleBarrierInteractionResult(false, false);
        if (barrierResult.Blocked)
        {
            sequential_lance_presentation?.Record(barrierResult);
            ordered_projectile_presentation?.Record(barrierResult);
            rangedPresentation?.Record(barrierResult);
            energySlashPresentation?.Record(barrierResult);
            unitSpellPresentation?.Record(barrierResult);
            chainPresentation?.RecordHop(chainOrigin, chainTargetBefore, target_unit,
                active_unit.GetAnchorCoord(), target_unit.GetAnchorCoord(), false, barrierResult);
            return barrierResult.Applied;
        }
        BattlePreparedChainDamage preparedChain = _chainDamageService.BuildPreparedPlan(
            active_unit,
            target_unit,
            skillDefinition,
            effectDefinitions,
            spell_control_context.BacklashTriggered
        );
        StringName sourceEventId = Runtime?.AllocateContingencySourceEventId("unit_spell") ?? "";
        Runtime?.EmitContingencySpellAffected(
            active_unit,
            target_unit,
            new[] { target_unit?.unit_id ?? new StringName("") },
            sourceEventId
        );
        int previousTargetHp = target_unit?.GetCurrentHp() ?? 0;
        using BattleMeleeStrikePresentationCapture meleePresentation =
            chainPresentation == null && rangedPresentation == null && energySlashPresentation == null
                && unitSpellPresentation == null
                && skillDefinition?.CombatProfile?.RearAttack == null
                && (skillDefinition?.CombatProfile?.Windup?.PresentationStyle
                    ?? BattleWindupPresentationStyle.None) == BattleWindupPresentationStyle.None
                ? BattleMeleeStrikePresentationCapture.TryCreate(runtime._state, active_unit,
                    target_unit, batch, effectDefinitions) : null;
        UnitSkillEffectResolution effectResolution = _resolve_unit_skill_effect_resolution(
            active_unit,
            target_unit,
            skillDefinition,
            castVariantDefinition,
            effectDefinitions,
            batch,
            actionContext,
            force_hit_allow_crit,
            flat_attack_bonus,
            force_weapon_attack_resolution
        );
        AttackEffectResolutionResult damageResult = effectResolution.Result;
        sequential_lance_presentation?.Record(barrierResult, damageResult);
        orbitFormation?.Record(damageResult);
        ordered_projectile_presentation?.Record(barrierResult, damageResult);
        meleePresentation?.CaptureAttack(damageResult);
        rangedPresentation?.Record(barrierResult, damageResult);
        energySlashPresentation?.Record(barrierResult, damageResult);
        unitSpellPresentation?.Record(barrierResult, damageResult);
        chainPresentation?.RecordHop(chainOrigin, chainTargetBefore, target_unit,
            chainOrigin.Anchor, chainTargetBefore.Anchor, false, barrierResult, damageResult);
        resolution_sink?.Invoke(damageResult);
        BattleSkillMasteryService skillMasteryService = Runtime?._skill_mastery_service;
        Runtime?._apply_source_bound_weapon_bonus_mastery_grants(
            active_unit,
            target_unit,
            damageResult,
            batch
        );
        _flush_last_stand_mastery_records(batch);
        BattleSkillMasteryGrant guardMasteryGrant =
            skillMasteryService?.BuildGuardMasteryGrantFromIncomingHitTyped(
                active_unit,
                target_unit,
                effectDefinitions,
                damageResult,
                Runtime?.GetSkillDefinitionIndexTyped()
            );
        var shieldRollContext = new Dictionary<long, int>();
        BattleShieldApplyResult shieldResult = _apply_unit_shield_effects_result(
            active_unit,
            target_unit,
            skillDefinition,
            effectDefinitions,
            shieldRollContext
        );
        if (isWeaponAttack)
        {
            weaponAttackOutcomeCommitter.CommitResolverSurface(
                new BattleWeaponAttackResolverSurfaceRequest(
                    BattleWeaponAttackOutcomeKind
                        .StandardWeaponSkillAttack,
                    active_unit,
                    target_unit,
                    damageResult,
                    batch
                )
            );
        }
        else
        {
            MarkAppliedStatusesForTurnTiming(
                target_unit,
                damageResult.StatusEffectIds
            );
            _append_changed_unit_id(
                batch,
                target_unit.unit_id
            );
            _append_changed_unit_coords(batch, target_unit);
            append_result_source_status_effects(
                batch,
                active_unit,
                damageResult
            );
        }
        BattleSpecialSkillResult specialResult = ApplyUnitSkillSpecialEffectsResult(
            active_unit,
            target_unit,
            skillDefinition,
            castVariantDefinition,
            effectDefinitions,
            batch,
            forced_move_context,
            damageResult.AttackSuccess,
            damageResult.DamageEvents?.Any(e => e.SaveResult.HasSave
                && !e.SaveResult.Success && !e.SaveResult.Immune) == true
        );
        MarkAppliedStatusesForTurnTiming(
            target_unit,
            specialResult.StatusEffectIds
        );
        if (record_skill_mastery)
        {
            skillMasteryService?.RecordTargetResult(
                active_unit,
                target_unit,
                skillDefinition,
                damageResult,
                effectDefinitions,
                additionalEffectApplied: shieldResult.Applied || specialResult.Applied
            );
        }
        var appliedStatusIds = new List<StringName>();
        if (damageResult.StatusEffectIds != null)
        {
            foreach (StringName statusId in damageResult.StatusEffectIds)
                if (!StringNameIsEmpty(statusId) && !appliedStatusIds.Contains(statusId))
                    appliedStatusIds.Add(statusId);
        }
        foreach (StringName statusId in specialResult.StatusEffectIds ?? Array.Empty<StringName>())
            if (!StringNameIsEmpty(statusId) && !appliedStatusIds.Contains(statusId))
                appliedStatusIds.Add(statusId);
        if (isWeaponAttack)
        {
            weaponAttackOutcomeCommitter.CommitPostProducerHooks(
                new BattleWeaponAttackPostProducerHookRequest(
                    BattleWeaponAttackOutcomeKind
                        .StandardWeaponSkillAttack,
                    active_unit,
                    target_unit,
                    damageResult,
                    batch,
                    previousTargetHp,
                    appliedStatusIds,
                    sourceEventId
                )
            );
        }
        else
        {
            Runtime?.EmitContingencyHpAndStatusHooks(
                active_unit,
                target_unit,
                previousTargetHp,
                appliedStatusIds,
                sourceEventId
            );
        }
        bool applied =
            damageResult.Applied
            || shieldResult.Applied
            || specialResult.Applied;
        if (!applied)
        {
            if (isWeaponAttack)
            {
                weaponAttackOutcomeCommitter
                    .CommitUnappliedResultSurface(
                        new BattleWeaponAttackUnappliedResultSurfaceRequest(
                            BattleWeaponAttackOutcomeKind
                                .StandardWeaponSkillAttack,
                            active_unit,
                            target_unit,
                            damageResult,
                            batch
                        )
                    );
            }
            else
            {
                append_result_report_entry(
                    batch,
                    damageResult
                );
            }
            foreach (string customLine in effectResolution.CustomLogLines)
            {
                if (!string.IsNullOrEmpty(customLine))
                {
                    batch?.AddLogLine(customLine);
                }
            }
            foreach (string specialLine in specialResult.LogLines)
            {
                if (!string.IsNullOrEmpty(specialLine))
                {
                    batch?.AddLogLine(specialLine);
                }
            }
            return false;
        }

        string skillLabel = _format_skill_variant_label(skillDefinition, castVariantDefinition);
        string actorLabel =
            active_unit != null && !string.IsNullOrEmpty(active_unit.display_name)
                ? active_unit.display_name
                : "未知单位";
        string skillSubject = $"{actorLabel} 使用 {skillLabel}";
        int damage = damageResult.Damage;
        int healing = damageResult.Healing;
        int movedSteps = specialResult.MovedSteps;
        RecordVajraBodyMasteryFromIncomingDamageTyped(
            active_unit,
            target_unit,
            skillDefinition,
            damageResult,
            batch
        );
        if (
            movedSteps > 0
            && BattleAirbornePullRules.FindEffect(effectDefinitions) == null
        )
        {
            batch?.AddLogLine(
                $"{active_unit.display_name} 使用 {skillLabel}，向更安全位置移动 {movedSteps} 格。"
            );
        }
        if (isWeaponAttack)
        {
            weaponAttackOutcomeCommitter.CommitAppliedResultSurface(
                new BattleWeaponAttackAppliedResultSurfaceRequest(
                    BattleWeaponAttackOutcomeKind
                        .StandardWeaponSkillAttack,
                    active_unit,
                    target_unit,
                    damageResult,
                    batch,
                    skillSubject,
                    target_unit.display_name ?? ""
                )
            );
        }
        else
        {
            AppendDamageResultLogLines(
                batch,
                skillSubject,
                target_unit.display_name ?? "",
                damageResult
            );
            durabilityResultProjector.Commit(
                target_unit,
                damageResult,
                batch
            );
            append_result_report_entry(batch, damageResult);
        }
        StringName skillId = skillDefinition?.SkillId ?? new StringName("");
        if (_is_doom_sentence_skill(skillId))
        {
            var doomSentenceReportTags = new GStringNameArray
            {
                BattleReportFormatter.TAG_DOOM_SENTENCE,
            };
            Runtime?._append_report_entry_to_batch(
                batch,
                Runtime?._report_formatter.BuildSkillEventEntryPlain(
                    active_unit,
                    target_unit,
                    skillId,
                    BattleReportFormatter.REASON_DOOM_SENTENCE_APPLIED,
                    doomSentenceReportTags
                ) ?? new Dictionary<string, object>(StringComparer.Ordinal)
            );
        }
        if (healing > 0)
        {
            batch?.AddLogLine(
                $"{skillSubject} 为 {target_unit.display_name} 恢复 {healing} 点生命。"
            );
        }
        if (shieldResult.Applied)
        {
            batch?.AddLogLine(
                $"{skillSubject} 使 {target_unit.display_name} 的护盾值变为 {shieldResult.CurrentShieldHp}。"
            );
        }
        foreach (StringName statusId in damageResult.StatusEffectIds)
        {
            batch?.AddLogLine($"{target_unit.display_name} 获得状态 {statusId}。");
        }
        _append_dispel_result_log_lines(batch, skillSubject, target_unit, damageResult);
        _apply_chain_damage_effects(
            active_unit,
            target_unit,
            skillDefinition,
            preparedChain,
            damageResult,
            batch,
            skillSubject,
            castVariantDefinition,
            chainPresentation,
            actionContext
        );
        foreach (string customLine in effectResolution.CustomLogLines)
        {
            if (!string.IsNullOrEmpty(customLine))
            {
                batch?.AddLogLine(customLine);
            }
        }
        foreach (string specialLine in specialResult.LogLines)
        {
            if (!string.IsNullOrEmpty(specialLine))
            {
                batch?.AddLogLine(specialLine);
            }
        }
        IReadOnlyList<StringName> terrainEffectIds = damageResult.TerrainEffectIds;
        if (terrainEffectIds.Count != 0)
        {
            BattleGridService gridService = Runtime?.GetGridService();
            foreach (StringName terrainEffectId in terrainEffectIds)
            {
                BattleCellState targetCell = gridService?.GetCellState(
                    RtState(),
                    target_unit.GetAnchorCoord()
                );
                if (
                    targetCell != null
                    && !targetCell.terrain_effect_ids.Contains(terrainEffectId)
                )
                {
                    targetCell.terrain_effect_ids.Add(terrainEffectId);
                    _append_changed_coord(
                        batch,
                        target_unit.GetAnchorCoord()
                    );
                    batch?.AddLogLine(
                        $"{skillSubject} 使 {target_unit.display_name} 所在的地格附加效果 {terrainEffectId}。"
                    );
                }
            }
        }
        int heightDelta = damageResult.HeightDelta;
        Vector2I targetCoord = target_unit.GetAnchorCoord();
        BattleGridService gridService2 = Runtime?.GetGridService();
        BattleCellState targetCellBefore = gridService2?.GetCellState(RtState(), targetCoord);
        int beforeHeight = targetCellBefore?.current_height ?? 0;
        if (
            heightDelta != 0
            && gridService2 != null
            && gridService2.ApplyHeightDelta(RtState(), targetCoord, heightDelta)
        )
        {
            _append_changed_coord(batch, targetCoord);
            BattleCellState targetCellAfter = gridService2.GetCellState(RtState(), targetCoord);
            int afterHeight =
                targetCellAfter != null
                    ? targetCellAfter.current_height
                    : beforeHeight + heightDelta;
            batch?.AddLogLine(
                $"{skillSubject} 使 ({targetCoord.X}, {targetCoord.Y}) 的高度由 {beforeHeight} 变为 {afterHeight}。"
            );
        }
        if (target_unit?.IsAlive() != true)
        {
            _apply_on_kill_gain_resources_effects(
                active_unit,
                target_unit,
                skillDefinition,
                effectDefinitions,
                batch
            );
        }
        BattleKillProvenance killProvenance =
            isWeaponAttack
                ? BattleKillProvenance.FromWeaponAttackResult(
                    active_unit,
                    damageResult,
                    BattleWeaponAttackOutcomeKind
                        .StandardWeaponSkillAttack,
                    skillId
                )
                : BattleKillProvenance.None;
        if (isWeaponAttack)
        {
            weaponAttackOutcomeCommitter.CommitTerminalOutcome(
                new BattleWeaponAttackTerminalOutcomeRequest(
                    BattleWeaponAttackOutcomeKind
                        .StandardWeaponSkillAttack,
                    active_unit,
                    target_unit,
                    damageResult,
                    batch,
                    skillId,
                    killProvenance
                )
            );
        }
        else
        {
            if (!target_unit.IsAlive())
            {
                Runtime?.HandleUnitDefeatedByRuntimeEffect(
                    target_unit,
                    active_unit,
                    batch,
                    $"{target_unit.display_name} 被击倒。",
                    new BattleDefeatHandlingOptions(
                        recordEnemyDefeatedAchievement: true,
                        killProvenance: killProvenance
                    )
                );
            }
            bool causedDefeat = !target_unit.IsAlive();
            _record_effect_metrics(
                active_unit,
                target_unit,
                damage,
                healing,
                causedDefeat ? 1 : 0
            );
            Runtime?._battle_rating_system
                .RecordContributionFromUnits(
                active_unit,
                target_unit,
                damage,
                healing,
                causedDefeat,
                new StringName("skill"),
                skillId
            );
        }
        ApplySkillMasteryGrantTyped(target_unit, guardMasteryGrant, batch);
        return true;
    }

    internal void _append_dispel_result_log_lines(
        BattleEventBatch batch,
        string skill_subject,
        BattleUnitState target_unit,
        AttackEffectResolutionResult result
    )
    {
        if (batch == null || target_unit == null)
        {
            return;
        }
        foreach (DispelEventResult dispelEvent in result.DispelEvents ?? Array.Empty<DispelEventResult>())
        {
            IReadOnlyList<StringName> removedIds = dispelEvent.RemovedStatusIds;
            if ((removedIds == null || removedIds.Count == 0) && !dispelEvent.RemovedInvisibility)
            {
                continue;
            }
            var labels = new List<string>();
            if (dispelEvent.RemovedInvisibility) labels.Add("魔法隐形");
            foreach (StringName statusId in removedIds ?? Array.Empty<StringName>())
            {
                if (!StringNameIsEmpty(statusId))
                {
                    labels.Add(statusId.ToString());
                }
            }
            batch.AddLogLine(
                $"{skill_subject} 解除 {target_unit.display_name} 身上的 {string.Join("、", labels)}。"
            );
        }
    }

    internal bool _unit_stands_on_terrain_effect(
        BattleUnitState unit_state,
        StringName terrain_effect_id
    )
    {
        BattleState state = RtState();
        if (state == null || unit_state == null || StringNameIsEmpty(terrain_effect_id))
        {
            return false;
        }
        BattleGridService gridService = Runtime?.GetGridService();
        foreach (
            Vector2I occupiedCoord in unit_state.GetOccupiedCoordsReadViewTyped()
        )
        {
            BattleCellState cell = gridService?.GetCellState(state, occupiedCoord);
            if (cell == null)
            {
                continue;
            }
            if (cell.terrain_effect_ids.Contains(terrain_effect_id))
            {
                return true;
            }
            foreach (BattleTerrainEffectState effectState in cell.timed_terrain_effects)
            {
                if (effectState != null && effectState.effect_id == terrain_effect_id)
                {
                    return true;
                }
            }
        }
        return false;
    }

    internal readonly struct UnitSkillEffectResolution
    {
        internal readonly AttackEffectResolutionResult Result;
        internal readonly IReadOnlyList<string> CustomLogLines;

        private UnitSkillEffectResolution(
            AttackEffectResolutionResult result,
            IReadOnlyList<string> customLogLines
        )
        {
            Result = result;
            CustomLogLines = customLogLines ?? Array.Empty<string>();
        }

        internal static UnitSkillEffectResolution FromResult(
            AttackEffectResolutionResult result,
            IReadOnlyList<string> customLogLines = null
        )
        {
            return new UnitSkillEffectResolution(result, customLogLines);
        }
    }

    private static BattleRuntimeModule ResolveWeakRef(WeakReference<BattleRuntimeModule> weakRef)
    {
        if (weakRef == null || !weakRef.TryGetTarget(out BattleRuntimeModule target))
            return null;
        return target;
    }
}
