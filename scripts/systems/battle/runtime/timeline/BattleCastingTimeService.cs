using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal sealed class BattleCastingTimeService
{
    private const int CastProgressPerTu = 100;
    private const int MinorHpLossThreshold = 3;
    private const int MajorHpLossThreshold = 15;
    private const int MediumMaintenanceDc = 12;
    private const int HeavyMaintenanceDc = 15;
    private static readonly StringName AttackResolutionMiss = "miss";
    private static readonly StringName SpellControlResolutionOrdinaryMiss = "ordinary_miss";
    private static readonly StringName WillpowerModifier = "willpower_modifier";

    private WeakReference<IBattleCastingTimeRuntimePort> _runtimeRef;

    internal void Setup(IBattleCastingTimeRuntimePort runtime)
    {
        _runtimeRef = runtime != null ? new WeakReference<IBattleCastingTimeRuntimePort>(runtime) : null;
    }

    internal void Dispose()
    {
        _runtimeRef = null;
    }

    internal bool TryHandleCastingSkillStart(
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition unitExecutionCastVariant,
        CombatCastVariantDefinition groundCastVariant,
        bool routesToUnitTargeting,
        BattleEventBatch batch
    )
    {
        IBattleCastingTimeRuntimePort runtime = ResolveRuntime();
        CombatSkillDefinition combatDefinition = skillDefinition?.CombatProfile;
        if (
            runtime == null
            || activeUnit == null
            || command == null
            || skillDefinition == null
            || combatDefinition == null
        )
        {
            return false;
        }

        int skillLevel = runtime.GetUnitSkillLevel(activeUnit, skillDefinition.SkillId);
        if (combatDefinition.Windup != null)
        {
            return TryHandleWindupStart(
                runtime,
                activeUnit,
                command,
                skillDefinition,
                unitExecutionCastVariant,
                groundCastVariant,
                routesToUnitTargeting,
                batch
            );
        }
        int castingTimeTu = combatDefinition.GetEffectiveCastingTimeTu(skillLevel);
        if (castingTimeTu > 0 && activeUnit.EquipmentSpellCast?.CastingReductionTu > 0)
            castingTimeTu = Math.Max(1, castingTimeTu - activeUnit.EquipmentSpellCast.CastingReductionTu);
        if (castingTimeTu <= 0)
        {
            return false;
        }
        castingTimeTu = Math.Max(1, BattlePracticeAffixRules.ApplyTimelineTempoModifiers(
            activeUnit, skillDefinition, castingTimeTu, 0).CastingTu);

        if (activeUnit.HasPendingCast())
        {
            batch?.AddLogLine($"{DisplayName(activeUnit)} 正在读条，无法开始新的施法。");
            return true;
        }

        if (BattleTemporalStatusService.HasTemporalCastBlock(activeUnit))
        {
            batch?.AddLogLine($"{DisplayName(activeUnit)} 处于时间静滞，无法开始读条。");
            return true;
        }

        PendingCastStartPayload payload = BuildStartPayload(
            runtime,
            activeUnit,
            command,
            skillDefinition,
            unitExecutionCastVariant,
            groundCastVariant,
            routesToUnitTargeting
        );
        if (!payload.Allowed)
        {
            batch?.AddLogLine(payload.Message);
            return true;
        }

        SkillCostTransaction transaction =
            runtime.GetSkillTurnResolver().BuildSkillCostTransaction(activeUnit, skillDefinition);
        BattleSpellControlMetadata spellControlMetadata = ResolveCastingSpellControl(
            runtime,
            activeUnit,
            skillDefinition,
            combatDefinition,
            skillLevel
        );
        int spellControlDc = combatDefinition.GetEffectiveCastingSpellControlDc(skillLevel);
        spellControlMetadata = ApplyCastingSpellControlDc(spellControlMetadata, spellControlDc);
        if (spellControlMetadata.CriticalFail)
        {
            runtime.GetSkillTurnResolver().ConsumeCastingFailureApCost(
                activeUnit,
                transaction,
                batch,
                criticalFailure: true
            );
            runtime.GetSkillTurnResolver().ConsumeTurnCooldownDelta(activeUnit);
            runtime.GetSkillTurnResolver().StartSkillCooldownFromTransaction(
                activeUnit,
                transaction,
                batch
            );
            runtime.RecordSkillAttempt(activeUnit, skillDefinition.SkillId);
            batch?.AddLogLine(
                $"{DisplayName(activeUnit)} 准备 {SkillLabel(skillDefinition)} 时法术控制大失败，读条中断。"
            );
            return true;
        }
        if (spellControlMetadata.OrdinaryMiss)
        {
            runtime.GetSkillTurnResolver().ConsumeCastingFailureApCost(activeUnit, transaction, batch);
            runtime.RecordSkillAttempt(activeUnit, skillDefinition.SkillId);
            batch?.AddLogLine(
                $"{DisplayName(activeUnit)} 准备 {SkillLabel(skillDefinition)} 时法术控制失败，本次行动只能移动、等待或取消读条。"
            );
            return true;
        }

        CombatCastVariantDefinition payloadCastVariantDefinition =
            payload.CastVariantDefinition
            ?? unitExecutionCastVariant;
        if (
            !runtime.GetSkillTurnResolver().ConsumePendingCastResourceCosts(
                activeUnit,
                skillDefinition,
                payloadCastVariantDefinition,
                batch,
                out transaction
            )
        )
        {
            return true;
        }

        runtime.OnEquipmentSkillCommitted(activeUnit, skillDefinition, batch);
        transaction.MovementAttackPlan = runtime.GetAttackActionCoordinator().CurrentRootDamageState?.GetMovementAttackPlan(activeUnit.unit_id)?.Clone();
        transaction.AmbushPlan = runtime.GetAttackActionCoordinator().CurrentRootDamageState?.GetAmbushPlan(activeUnit.unit_id)?.Clone();
        runtime.FaceCommittedSkill(activeUnit, command, batch, skillDefinition, payloadCastVariantDefinition);

        if (
            runtime.ResolveSpellReactionsAfterCostInterrupted(
                activeUnit,
                skillDefinition,
                batch
            )
        )
        {
            activeUnit.CommitActionTakenThisTurnTyped();
            activeUnit.SetCurrentAp(0);
            runtime.GetSkillTurnResolver().StartSkillCooldownFromTransaction(
                activeUnit,
                transaction,
                batch
            );
            runtime.RecordSkillAttempt(activeUnit, skillDefinition.SkillId);
            runtime.RecordActionIssued(
                activeUnit,
                BattleTypedNames.ToStringName(BattleCommandKind.Skill),
                transaction.ApCost
            );
            runtime.AppendChangedUnitId(batch, activeUnit.unit_id);
            return true;
        }

        BattlePendingCastState pendingCast = new()
        {
            SourceUnitId = activeUnit.unit_id,
            SkillId = skillDefinition.SkillId,
            VariantId = payloadCastVariantDefinition?.VariantId ?? "",
            TargetMode = payload.TargetMode,
            BindingMode = combatDefinition.GetEffectivePendingCastBindingMode(skillLevel),
            StartedCoord = activeUnit.GetAnchorCoord(),
            StartedTu = runtime.GetState()?.timeline?.current_tu ?? 0,
            BaseCastingTimeTu = castingTimeTu,
            RemainingCastProgress = castingTimeTu * CastProgressPerTu,
            LastMaintenanceCheckpointHp = activeUnit.GetCurrentHp(),
            CastSequence = runtime.GetState()?.AllocateCastSequence() ?? 0,
            CostTransaction = transaction,
            SpellControlMetadata = spellControlMetadata,
        };
        pendingCast.SetTargetUnitIds(payload.TargetUnitIds);
        pendingCast.SetTargetCoords(payload.TargetCoords);
        if (transaction != null) transaction.EquipmentMeleeCommandId = activeUnit.EquipmentChargeState.CurrentCommand?.CommandId ?? 0;
        activeUnit.SetPendingCast(pendingCast);
        activeUnit.CommitActionTakenThisTurnTyped();
        activeUnit.SetCurrentAp(0);
        runtime.RecordSkillAttempt(activeUnit, skillDefinition.SkillId);
        runtime.RecordActionIssued(
            activeUnit,
            BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            0
        );
        runtime.AppendChangedUnitId(batch, activeUnit.unit_id);
        batch?.AddLogLine(
            $"{DisplayName(activeUnit)} 开始准备 {SkillLabel(skillDefinition)}（{castingTimeTu} TU）。"
        );
        return true;
    }

    private bool TryHandleWindupStart(
        IBattleCastingTimeRuntimePort runtime,
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition unitExecutionCastVariant,
        CombatCastVariantDefinition groundCastVariant,
        bool routesToUnitTargeting,
        BattleEventBatch batch
    )
    {
        if (
            !BattleWindupRules.TryBuildQuote(
                activeUnit,
                skillDefinition,
                command.windup_tier,
                out BattleWindupQuote quote,
                out string quoteMessage
            )
        )
        {
            batch?.AddLogLine(quoteMessage);
            return true;
        }
        if (activeUnit.HasPendingCast())
        {
            batch?.AddLogLine($"{DisplayName(activeUnit)} 正在蓄力，无法开始新的行动。");
            return true;
        }
        if (BattleTemporalStatusService.HasTemporalCastBlock(activeUnit))
        {
            batch?.AddLogLine($"{DisplayName(activeUnit)} 处于时间静滞，无法开始蓄力。");
            return true;
        }

        PendingCastStartPayload payload = BuildStartPayload(
            runtime,
            activeUnit,
            command,
            skillDefinition,
            unitExecutionCastVariant,
            groundCastVariant,
            routesToUnitTargeting
        );
        if (!payload.Allowed)
        {
            batch?.AddLogLine(payload.Message);
            return true;
        }

        CombatCastVariantDefinition payloadCastVariantDefinition =
            payload.CastVariantDefinition
            ?? unitExecutionCastVariant;
        if (
            !runtime.GetSkillTurnResolver().ConsumePendingCastResourceCosts(
                activeUnit,
                skillDefinition,
                payloadCastVariantDefinition,
                batch,
                out SkillCostTransaction transaction,
                quote.AdditionalStaminaCost
            )
        )
        {
            return true;
        }

        runtime.OnEquipmentSkillCommitted(activeUnit, skillDefinition, batch);
        transaction.MovementAttackPlan = runtime.GetAttackActionCoordinator().CurrentRootDamageState?.GetMovementAttackPlan(activeUnit.unit_id)?.Clone();
        transaction.AmbushPlan = runtime.GetAttackActionCoordinator().CurrentRootDamageState?.GetAmbushPlan(activeUnit.unit_id)?.Clone();
        BattlePendingCastState pendingCast = new()
        {
            SourceUnitId = activeUnit.unit_id,
            SkillId = skillDefinition.SkillId,
            VariantId = payloadCastVariantDefinition?.VariantId ?? "",
            TargetMode = payload.TargetMode,
            BindingMode = PendingCastBindingModeKind.HardAnchor,
            StartedCoord = activeUnit.GetAnchorCoord(),
            StartedTu = runtime.GetState()?.timeline?.current_tu ?? 0,
            BaseCastingTimeTu = quote.TotalWindupTu,
            RemainingCastProgress = quote.TotalWindupTu * CastProgressPerTu,
            LastMaintenanceCheckpointHp = activeUnit.GetCurrentHp(),
            CastSequence = runtime.GetState()?.AllocateCastSequence() ?? 0,
            CostTransaction = transaction,
            SpellControlMetadata = BattleSpellControlMetadata.Empty(),
            WindupSnapshot = new BattleWindupSnapshot(
                quote.Tier,
                quote.StrengthModifier,
                quote.ConstitutionModifier,
                quote.TuPerTier,
                quote.TotalWindupTu,
                quote.AdditionalStaminaCost,
                quote.WeaponDiceMultiplier,
                BattleWindupWeaponSignature.Capture(activeUnit)
            ),
        };
        pendingCast.SetTargetUnitIds(payload.TargetUnitIds);
        pendingCast.SetTargetCoords(payload.TargetCoords);
        if (transaction != null) transaction.EquipmentMeleeCommandId = activeUnit.EquipmentChargeState.CurrentCommand?.CommandId ?? 0;
        activeUnit.SetPendingCast(pendingCast);
        runtime.FaceCommittedSkill(activeUnit, command, batch, skillDefinition, payload.CastVariantDefinition);
        activeUnit.CommitActionTakenThisTurnTyped();
        activeUnit.SetCurrentAp(0);
        runtime.RecordSkillAttempt(activeUnit, skillDefinition.SkillId);
        runtime.RecordActionIssued(
            activeUnit,
            BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            transaction.ApCost
        );
        runtime.AppendChangedUnitId(batch, activeUnit.unit_id);
        batch?.AddLogLine(
            $"{DisplayName(activeUnit)} 开始为 {SkillLabel(skillDefinition)} 蓄力：{quote.Tier} 挡，{quote.TotalWindupTu} TU，{quote.WeaponDiceMultiplier}W。"
        );
        RecordWindupLifecycle(runtime, activeUnit, pendingCast, batch,
            BattleWindupPresentationKind.Started);
        return true;
    }

    internal void PreviewCancelCast(BattleCommand command, BattlePreview preview)
    {
        if (preview == null)
        {
            return;
        }
        IBattleCastingTimeRuntimePort runtime = ResolveRuntime();
        BattleUnitState unitState = FindCommandUnit(runtime, command);
        if (!CanManualCancel(unitState, runtime?.GetState(), out string message))
        {
            preview.AddLogLine(message);
            return;
        }
        preview.allowed = true;
        preview.AddLogLine($"{DisplayName(unitState)} 可以取消当前读条。");
    }

    internal void HandleCancelCast(BattleCommand command, BattleEventBatch batch)
    {
        IBattleCastingTimeRuntimePort runtime = ResolveRuntime();
        BattleUnitState unitState = FindCommandUnit(runtime, command);
        if (!CanManualCancel(unitState, runtime?.GetState(), out string message))
        {
            batch?.AddLogLine(message);
            return;
        }
        BattlePendingCastState pendingCast = unitState.ClearPendingCast();
        unitState.EquipmentChargeState.End(pendingCast?.CostTransaction?.EquipmentMeleeCommandId ?? 0);
        runtime.CancelEquipmentRangedPendingCommand(
            unitState,
            pendingCast?.CostTransaction?.EquipmentRangedCommandState
        );
        runtime.GetSkillTurnResolver().ConsumeTurnCooldownDelta(unitState);
        runtime.GetSkillTurnResolver().RefundSkillCostTransaction(
            unitState,
            pendingCast?.CostTransaction,
            PendingCastRefundPolicy.HalfResources,
            batch
        );
        batch?.AddReportEntry(
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["type"] = "pending_cast_cancel",
                ["entry_type"] = "pending_cast_cancel",
                ["reason_id"] = "manual_cancel",
                ["event_tags"] = new List<object> { "pending_cast", "cancel" },
                ["unit_id"] = unitState.unit_id.ToString(),
                ["skill_id"] = (pendingCast?.SkillId ?? new StringName("")).ToString(),
                ["refund_policy"] = "half_persistent_costs",
                ["text"] = $"{DisplayName(unitState)} 取消了 {SkillLabel(runtime, pendingCast)} 的读条。",
            }
        );
        runtime.AppendChangedUnitId(batch, unitState.unit_id);
        batch?.AddLogLine($"{DisplayName(unitState)} 取消了 {SkillLabel(runtime, pendingCast)} 的读条。");
    }

    internal void ReconcilePendingCasts(BattleEventBatch batch)
    {
        IBattleCastingTimeRuntimePort runtime = ResolveRuntime();
        BattleState state = runtime?.GetState();
        if (runtime == null || state == null)
        {
            return;
        }
        foreach (BattleState.BattleUnitEntry entry in state.GetUnitEntriesTyped())
        {
            BattleUnitState unitState = entry.Unit;
            BattlePendingCastState pendingCast = unitState?.pending_cast;
            if (pendingCast == null)
            {
                continue;
            }
            if (!unitState.IsAlive())
            {
                ClearPendingCastNoCooldown(runtime, unitState, batch, "施法者已倒下，读条中断。");
                continue;
            }
            if (pendingCast.CostTransaction?.TemporarySkillOrigin is { } temporaryOrigin && !temporaryOrigin.SourceIsPresent(unitState))
            {
                InterruptPendingCastWithCooldown(runtime, unitState, pendingCast, batch, "研习来源失效，读条中断。");
                continue;
            }
            if (unitState.GetAnchorCoord() != pendingCast.StartedCoord)
            {
                InterruptPendingCastWithCooldown(
                    runtime,
                    unitState,
                    pendingCast,
                    batch,
                    "施法者位置变化，读条中断。",
                    BattleWindupStopReason.SourceMoved
                );
                continue;
            }
            bool interruptedByStatus = pendingCast.IsWindup
                ? BattleWindupRules.HasInterruptingStatus(unitState)
                : runtime.GetSkillTurnResolver().IsCastInterruptedByStatus(unitState);
            if (interruptedByStatus)
            {
                InterruptPendingCastWithCooldown(
                    runtime,
                    unitState,
                    pendingCast,
                    batch,
                    "施法者受到强控制，读条中断。",
                    BattleWindupStopReason.Controlled
                );
                continue;
            }
            if (
                pendingCast.IsWindup
                && pendingCast.WindupSnapshot?.WeaponSignature.Matches(unitState) != true
            )
            {
                InterruptPendingCastWithCooldown(
                    runtime,
                    unitState,
                    pendingCast,
                    batch,
                    "武器发生变化，蓄力中断。",
                    BattleWindupStopReason.WeaponChanged
                );
                continue;
            }
            if (
                !pendingCast.IsWindup
                && ShouldInterruptForHpLoss(runtime, unitState, pendingCast, batch)
            )
            {
                InterruptPendingCastWithCooldown(
                    runtime,
                    unitState,
                    pendingCast,
                    batch,
                    "施法者维持检定失败，读条中断。"
                );
                continue;
            }
            if (ShouldInterruptForTargetBinding(runtime, unitState, pendingCast, batch))
            {
                InterruptPendingCastWithCooldown(
                    runtime,
                    unitState,
                    pendingCast,
                    batch,
                    "绑定目标失效，读条中断。",
                    BattleWindupStopReason.TargetInvalid
                );
            }
        }
    }

    internal void AdvancePendingCasts(
        int elapsedTu,
        BattleEventBatch batch,
        ISet<StringName> stasisFrozenUnitIds = null
    )
    {
        IBattleCastingTimeRuntimePort runtime = ResolveRuntime();
        BattleState state = runtime?.GetState();
        if (runtime == null || state == null || elapsedTu <= 0)
        {
            return;
        }
        foreach (BattleUnitState unitState in state.GetUnitsTyped())
        {
            BattlePendingCastState pendingCast = unitState?.pending_cast;
            if (pendingCast == null)
            {
                continue;
            }
            // step 开始时处于 time_stasis 的施法者本 step 全程冻结，
            // 静滞同 step 自然到期也不在到期当 step 推进读条。
            if (stasisFrozenUnitIds != null && stasisFrozenUnitIds.Contains(unitState.unit_id))
            {
                continue;
            }
            // temporal 状态推导读条进度获取率：time_stasis 冻结，time_slow 带余数累加。
            int progressDelta = BattleTemporalStatusService.ConsumeCastProgressGain(
                unitState,
                elapsedTu * CastProgressPerTu
            );
            if (progressDelta <= 0)
            {
                continue;
            }
            pendingCast.RemainingCastProgress = Math.Max(
                pendingCast.RemainingCastProgress - progressDelta,
                0
            );
            runtime.AppendChangedUnitId(batch, unitState.unit_id);
        }
    }

    internal void CompleteReadyPendingCasts(BattleEventBatch batch)
    {
        IBattleCastingTimeRuntimePort runtime = ResolveRuntime();
        BattleState state = runtime?.GetState();
        if (runtime == null || state == null)
        {
            return;
        }
        List<(ulong sequence, StringName unitId)> readyCasts = new();
        foreach (BattleState.BattleUnitEntry entry in state.GetUnitEntriesTyped())
        {
            BattlePendingCastState pendingCast = entry.Unit?.pending_cast;
            if (pendingCast?.IsComplete == true)
            {
                readyCasts.Add((pendingCast.CastSequence, entry.UnitId));
            }
        }
        readyCasts.Sort((a, b) => a.sequence.CompareTo(b.sequence));
        foreach ((_, StringName unitId) in readyCasts)
        {
            if (!state.TryGetUnitTyped(unitId, out BattleUnitState unitState))
            {
                continue;
            }
            BattlePendingCastState pendingCast = unitState.pending_cast;
            if (pendingCast?.IsComplete != true)
            {
                continue;
            }
            if (BattleTemporalStatusService.HasTemporalCastBlock(unitState))
            {
                // 静滞冻结读条：不中断也不结算，保持 pending 等待解除。
                continue;
            }
            runtime.GetSkillTurnResolver().ConsumeTurnCooldownDelta(unitState);
            unitState.ClearPendingCast();
            bool applied;
            try
            {
                applied = runtime.ResolvePendingCast(unitState, pendingCast, batch);
            }
            finally
            {
                unitState.EquipmentChargeState.End(pendingCast.CostTransaction?.EquipmentMeleeCommandId ?? 0);
            }
            runtime.GetSkillTurnResolver().StartSkillCooldownFromTransaction(
                unitState,
                pendingCast.CostTransaction,
                batch
            );
            runtime.AppendChangedUnitId(batch, unitState.unit_id);
            if (applied)
            {
                batch?.AddLogLine($"{DisplayName(unitState)} 完成了 {SkillLabel(runtime, pendingCast)}。");
            }
            ReconcilePendingCasts(batch);
        }
    }

    private PendingCastStartPayload BuildStartPayload(
        IBattleCastingTimeRuntimePort runtime,
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition unitExecutionCastVariant,
        CombatCastVariantDefinition groundCastVariant,
        bool routesToUnitTargeting
    )
    {
        if (routesToUnitTargeting || groundCastVariant == null)
        {
            BattleUnitSkillValidationResult validation =
                runtime.ValidateUnitSkillTargetsResult(
                    activeUnit,
                    command,
                    skillDefinition,
                    unitExecutionCastVariant
                );
            if (!validation.Allowed)
            {
                return PendingCastStartPayload.Denied(validation.Message);
            }
            return PendingCastStartPayload.AllowedUnit(
                unitExecutionCastVariant,
                validation.TargetUnitIds
            );
        }

        BattleGroundSkillValidationResult groundValidation =
            runtime.ValidateGroundSkillCommandResultTyped(
                activeUnit,
                skillDefinition,
                groundCastVariant,
                command
            );
        if (!groundValidation.Allowed)
        {
            return PendingCastStartPayload.Denied(groundValidation.Message);
        }
        string precastValidationMessage = runtime.GetGroundSpecialEffectValidationMessageTyped(
            activeUnit,
            skillDefinition,
            groundCastVariant,
            groundValidation.TargetCoords
        );
        if (!string.IsNullOrEmpty(precastValidationMessage))
        {
            return PendingCastStartPayload.Denied(precastValidationMessage);
        }
        return PendingCastStartPayload.AllowedGround(
            groundCastVariant,
            groundValidation.TargetCoords
        );
    }

    private BattleSpellControlMetadata ResolveCastingSpellControl(
        IBattleCastingTimeRuntimePort runtime,
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatSkillDefinition combatProfile,
        int skillLevel
    )
    {
        if (
            runtime?.GetDamageResolver() == null
            || activeUnit == null
            || skillDefinition == null
            || combatProfile == null
            || (
                !combatProfile.HasSpellFateControl()
                && combatProfile.GetEffectiveCastingSpellControlDc(skillLevel) <= 0
            )
        )
        {
            return BattleSpellControlMetadata.Empty();
        }
        return runtime
            .GetDamageResolver()
            .ResolveSpellControlCheckTyped(
                activeUnit,
                runtime.GetState(),
                skillDefinition.SkillId,
                dispatchEvents: false
            );
    }

    internal static BattleSpellControlMetadata ApplyCastingSpellControlDc(
        BattleSpellControlMetadata metadata,
        int dc
    )
    {
        metadata ??= BattleSpellControlMetadata.Empty();
        if (dc <= 0 || !metadata.HasResolutionMetadata || metadata.CriticalFail || metadata.CriticalHit)
        {
            return metadata;
        }
        if (metadata.EffectiveHitRoll >= dc)
        {
            return metadata;
        }
        return metadata with
        {
            AttackResolution = AttackResolutionMiss,
            SpellControlResolution = SpellControlResolutionOrdinaryMiss,
            AttackSuccess = false,
            OrdinaryMiss = true,
        };
    }

    private bool ShouldInterruptForHpLoss(
        IBattleCastingTimeRuntimePort runtime,
        BattleUnitState unitState,
        BattlePendingCastState pendingCast,
        BattleEventBatch batch
    )
    {
        int hpLoss = pendingCast.LastMaintenanceCheckpointHp - unitState.GetCurrentHp();
        if (hpLoss <= MinorHpLossThreshold)
        {
            return false;
        }
        SkillDefinition skillDefinition = runtime.GetSkillDefinitionTyped(pendingCast.SkillId);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        int skillLevel = pendingCast.CostTransaction?.SkillLevel ?? 1;
        int dc = combatProfile?.GetEffectiveCastingMaintenanceDc(skillLevel) ?? 0;
        if (dc <= 0)
        {
            dc = hpLoss <= MajorHpLossThreshold ? MediumMaintenanceDc : HeavyMaintenanceDc;
        }
        int roll = TrueRandomSeedService.RandiRange(1, 20) + GetWillpowerModifier(unitState);
        pendingCast.LastMaintenanceCheckpointHp = unitState.GetCurrentHp();
        runtime.AppendChangedUnitId(batch, unitState.unit_id);
        if (roll >= dc)
        {
            return false;
        }
        batch?.AddLogLine($"{DisplayName(unitState)} 维持读条检定 {roll}/{dc} 失败。");
        return true;
    }

    private bool ShouldInterruptForTargetBinding(
        IBattleCastingTimeRuntimePort runtime,
        BattleUnitState unitState,
        BattlePendingCastState pendingCast,
        BattleEventBatch batch
    )
    {
        if (
            pendingCast.BindingMode == PendingCastBindingModeKind.GroundBind
            || pendingCast.TargetMode == BattleTargetMode.Ground
        )
        {
            return false;
        }
        BattleState state = runtime?.GetState();
        if (state == null)
        {
            return true;
        }
        List<StringName> invalidTargetIds = new();
        foreach (StringName targetUnitId in pendingCast.TargetUnitIds)
        {
            if (!state.TryGetUnitTyped(targetUnitId, out BattleUnitState targetUnit) || !targetUnit.IsAlive())
            {
                invalidTargetIds.Add(targetUnitId);
            }
        }
        if (invalidTargetIds.Count == 0)
        {
            return false;
        }
        if (pendingCast.BindingMode == PendingCastBindingModeKind.HardAnchor)
        {
            return true;
        }
        foreach (StringName invalidTargetId in invalidTargetIds)
        {
            pendingCast.RemoveTargetUnitId(invalidTargetId);
        }
        runtime.AppendChangedUnitId(batch, unitState.unit_id);
        return pendingCast.TargetUnitIds.Count == 0;
    }

    private void InterruptPendingCastWithCooldown(
        IBattleCastingTimeRuntimePort runtime,
        BattleUnitState unitState,
        BattlePendingCastState pendingCast,
        BattleEventBatch batch,
        string reason,
        BattleWindupStopReason stopReason = BattleWindupStopReason.None
    )
    {
        unitState.ClearPendingCast();
        unitState.EquipmentChargeState.End(pendingCast?.CostTransaction?.EquipmentMeleeCommandId ?? 0);
        runtime.CancelEquipmentRangedPendingCommand(
            unitState,
            pendingCast?.CostTransaction?.EquipmentRangedCommandState
        );
        runtime.GetSkillTurnResolver().ConsumeTurnCooldownDelta(unitState);
        runtime.GetSkillTurnResolver().StartSkillCooldownFromTransaction(
            unitState,
            pendingCast?.CostTransaction,
            batch
        );
        runtime.AppendChangedUnitId(batch, unitState.unit_id);
        batch?.AddLogLine(reason);
        RecordWindupLifecycle(runtime, unitState, pendingCast, batch,
            BattleWindupPresentationKind.Interrupted, stopReason, reason);
    }

    internal void CancelForDeath(BattleUnitState unitState, BattleEventBatch batch)
    {
        IBattleCastingTimeRuntimePort runtime = ResolveRuntime();
        if (runtime == null || unitState?.IsAlive() != false || !unitState.HasPendingCast()) return;
        ClearPendingCastNoCooldown(runtime, unitState, batch, "施法者已倒下，读条中断。");
    }

    private void ClearPendingCastNoCooldown(
        IBattleCastingTimeRuntimePort runtime,
        BattleUnitState unitState,
        BattleEventBatch batch,
        string reason
    )
    {
        BattlePendingCastState pendingCast = unitState.ClearPendingCast();
        unitState.EquipmentChargeState.End(pendingCast?.CostTransaction?.EquipmentMeleeCommandId ?? 0);
        runtime.CancelEquipmentRangedPendingCommand(
            unitState,
            pendingCast?.CostTransaction?.EquipmentRangedCommandState
        );
        runtime.AppendChangedUnitId(batch, unitState.unit_id);
        batch?.AddLogLine(reason);
        RecordWindupLifecycle(runtime, unitState, pendingCast, batch,
            BattleWindupPresentationKind.Interrupted, BattleWindupStopReason.SourceDead, reason);
    }

    private static void RecordWindupLifecycle(IBattleCastingTimeRuntimePort runtime, BattleUnitState unitState,
        BattlePendingCastState pendingCast, BattleEventBatch batch, BattleWindupPresentationKind kind,
        BattleWindupStopReason stopReason = BattleWindupStopReason.None, string stopMessage = "")
    {
        SkillDefinition skill = pendingCast == null ? null : runtime.GetSkillDefinitionTyped(pendingCast.SkillId);
        BattleWindupPresentationCapture.RecordLifecycle(runtime.GetState(), skill, unitState, pendingCast, batch,
            kind, stopReason, stopMessage);
    }

    private IBattleCastingTimeRuntimePort ResolveRuntime()
    {
        if (_runtimeRef != null && _runtimeRef.TryGetTarget(out IBattleCastingTimeRuntimePort runtime))
        {
            return runtime;
        }
        return null;
    }

    private static BattleUnitState FindCommandUnit(IBattleCastingTimeRuntimePort runtime, BattleCommand command)
    {
        if (runtime?.GetState() == null || command == null)
        {
            return null;
        }
        runtime.GetState().TryGetUnitTyped(command.unit_id, out BattleUnitState unitState);
        return unitState;
    }

    private static bool CanManualCancel(
        BattleUnitState unitState,
        BattleState state,
        out string message
    )
    {
        if (unitState == null || state == null)
        {
            message = "读条单位无效。";
            return false;
        }
        if (!unitState.HasPendingCast())
        {
            message = "当前没有可取消的读条。";
            return false;
        }
        if (unitState.pending_cast?.IsWindup == true)
        {
            message = "蓄力开始后不能主动取消。";
            return false;
        }
        if (unitState.ControlModeKind != BattleUnitControlMode.Manual)
        {
            message = "只能取消玩家可控单位的读条。";
            return false;
        }
        if (!state.ally_unit_ids.Contains(unitState.unit_id))
        {
            message = "只能取消己方单位的读条。";
            return false;
        }
        message = "";
        return true;
    }

    private static int GetWillpowerModifier(BattleUnitState unitState)
    {
        return unitState?.attribute_snapshot?.GetValue(WillpowerModifier) ?? 0;
    }

    private static string DisplayName(BattleUnitState unitState)
    {
        if (!string.IsNullOrEmpty(unitState?.display_name))
        {
            return unitState.display_name;
        }
        StringName unitId = unitState?.unit_id ?? "";
        return unitId == "" ? "未知单位" : unitId.ToString();
    }

    private static string SkillLabel(SkillDefinition skillDefinition)
    {
        if (!string.IsNullOrEmpty(skillDefinition?.DisplayName))
        {
            return skillDefinition.DisplayName;
        }
        StringName skillId = skillDefinition?.SkillId ?? "";
        return skillId == "" ? "技能" : skillId.ToString();
    }

    private static string SkillLabel(IBattleCastingTimeRuntimePort runtime, BattlePendingCastState pendingCast)
    {
        SkillDefinition skillDefinition = runtime?.GetSkillDefinitionTyped(
            pendingCast?.SkillId ?? ""
        );
        return SkillLabel(skillDefinition);
    }

    private readonly record struct PendingCastStartPayload(
        bool Allowed,
        string Message,
        CombatCastVariantDefinition CastVariantDefinition,
        BattleTargetMode TargetMode,
        IReadOnlyList<StringName> TargetUnitIds,
        IReadOnlyList<Vector2I> TargetCoords
    )
    {
        internal static PendingCastStartPayload Denied(string message) =>
            new(
                false,
                string.IsNullOrEmpty(message) ? "技能或目标无效。" : message,
                null,
                BattleTargetMode.Unknown,
                Array.Empty<StringName>(),
                Array.Empty<Vector2I>()
            );

        internal static PendingCastStartPayload AllowedUnit(
            CombatCastVariantDefinition castVariant,
            IReadOnlyList<StringName> targetUnitIds
        ) =>
            new(
                true,
                "",
                castVariant,
                BattleTargetMode.Unit,
                targetUnitIds ?? Array.Empty<StringName>(),
                Array.Empty<Vector2I>()
            );

        internal static PendingCastStartPayload AllowedGround(
            CombatCastVariantDefinition castVariant,
            IReadOnlyList<Vector2I> targetCoords
        ) =>
            new(
                true,
                "",
                castVariant,
                BattleTargetMode.Ground,
                Array.Empty<StringName>(),
                targetCoords ?? Array.Empty<Vector2I>()
            );
    }
}
