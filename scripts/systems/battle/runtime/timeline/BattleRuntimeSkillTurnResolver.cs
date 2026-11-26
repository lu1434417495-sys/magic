using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

internal readonly record struct BattleStatusTickResult(bool Changed, StringName DefeatSourceUnitId)
{
    internal static BattleStatusTickResult Empty() => new(false, "");
}

internal readonly record struct BattleTurnControlStatusResult(
    bool SkipTurn,
    bool Changed,
    bool AiControlled,
    string AiTargetPolicy,
    bool CleanupOnTurnEnd,
    bool StatusRemoved
)
{
    internal static BattleTurnControlStatusResult Empty() =>
        new(false, false, false, "", false, false);
}

internal sealed partial class BattleRuntimeSkillTurnResolver : IBattleStatusDurationRuntimeHooks
{
    private static readonly StringName STATUS_PINNED = "pinned";
    private static readonly StringName STATUS_ROOTED = "rooted";
    private static readonly StringName STATUS_TENDON_CUT = "tendon_cut";
    private static readonly StringName STATUS_STAGGERED = "staggered";
    private static readonly StringName STATUS_METEOR_CONCUSSED = "meteor_concussed";
    private static readonly StringName STATUS_FROZEN = "frozen";
    private static readonly StringName STATUS_PETRIFIED = "petrified";
    private static readonly StringName STATUS_PARALYZED = "paralyzed";
    private static readonly StringName STATUS_MADNESS = "madness";
    private static readonly StringName STATUS_GUARDING = "guarding";
    private static readonly StringName STATUS_BLACK_STAR_BRAND_NORMAL = "black_star_brand_normal";
    private static readonly StringName STATUS_CROWN_BREAK_BROKEN_HAND = "crown_break_broken_hand";
    private static readonly StringName BLACK_CONTRACT_PUSH_OPTION_BLOOD = "blood_tithe";
    private static readonly StringName BLACK_CONTRACT_PUSH_OPTION_GUARD = "guard_tithe";
    private static readonly StringName BLACK_CONTRACT_PUSH_OPTION_ACTION = "action_tithe";
    private const int DOOM_SHIFT_SELF_DEBUFF_DURATION_TU = 60;
    private const int BLACK_CONTRACT_PUSH_HP_COST = 10;

    private static readonly StringName Empty = "";
    private static readonly StringName CombatResourceMp = "mp";
    private static readonly StringName CombatResourceStamina = "stamina";
    private static readonly StringName CombatResourceAura = "aura";
    private static readonly StringName UnitTargetMode = "unit";
    private static readonly StringName StatusEffectType = "status";
    private static readonly HashSet<StringName> IdentitySkillLearnSources = new()
    {
        "race",
        "subrace",
        "ascension",
        "bloodline",
    };

    private WeakReference<IBattleSkillTurnRuntimePort> _runtimeRef;

    private IBattleSkillTurnRuntimePort _runtime
    {
        get => ResolveWeakRef(_runtimeRef);
        set => _runtimeRef = value != null ? new WeakReference<IBattleSkillTurnRuntimePort>(value) : null;
    }

    internal void Setup(IBattleSkillTurnRuntimePort runtime)
    {
        _runtime = runtime;
    }

    internal void DisposeRuntime()
    {
        _runtime = null;
    }

    internal BattleTurnControlStatusResult ResolveTurnControlStatusResult(
        BattleUnitState unit_state,
        BattleEventBatch batch
    )
    {
        if (unit_state == null || !unit_state.IsAlive())
        {
            return BattleTurnControlStatusResult.Empty();
        }
        if (HasForcedWeaponConfusion(unit_state))
        {
            unit_state.ai_blackboard.madness_ai_control = true;
            unit_state.ai_blackboard.madness_target_any_team = true;
            _append_changed_unit(batch, unit_state);
            _append_log(
                batch,
                $"{DisplayName(unit_state)} 陷入混乱，本次行动只会以普通武器攻击最近可达单位。"
            );
            return new BattleTurnControlStatusResult(
                false,
                true,
                true,
                "nearest_reachable_any_unit_weapon_attack",
                true,
                false
            );
        }
        foreach (BattleStatusEffectState status in unit_state.GetStatusEffectsTyped())
        {
            if (status?.skip_turn != true || status.stacks <= 0)
                continue;
            unit_state.SetCurrentAp(0);
            unit_state.SetCurrentMovePoints(0);
            _append_changed_unit(batch, unit_state);
            string label = BattleStatusSemanticTable.GetDisplayLabel(status);
            _append_log(batch, $"{DisplayName(unit_state)} 处于{label}状态，无法行动。");
            return new BattleTurnControlStatusResult(
                true,
                true,
                false,
                "",
                false,
                false
            );
        }
        if (HasStatus(unit_state, STATUS_PETRIFIED))
        {
            BattleStatusEffectState petrifiedEntry = GetStatusEffect(unit_state, STATUS_PETRIFIED);
            BattleSaveResult petrifiedSave = _resolve_status_self_save_result(
                unit_state,
                petrifiedEntry,
                "constitution",
                "constitution"
            );
            _runtime?.GetReportFormatter()?.AppendSaveRerollLogLine(
                batch,
                DisplayName(unit_state),
                petrifiedSave
            );
            if (petrifiedSave.Success)
            {
                EraseStatusEffect(unit_state, STATUS_PETRIFIED);
                _append_changed_unit(batch, unit_state);
                _append_log(
                    batch,
                    $"{DisplayName(unit_state)} 通过体质检定，解除石化并立刻恢复行动。"
                );
                return new BattleTurnControlStatusResult(
                    false,
                    true,
                    false,
                    "",
                    false,
                    true
                );
            }
            unit_state.SetCurrentAp(0);
            unit_state.SetCurrentMovePoints(0);
            _append_changed_unit(batch, unit_state);
            _append_log(batch, $"{DisplayName(unit_state)} 石化未解除，无法行动。");
            return new BattleTurnControlStatusResult(true, true, false, "", false, false);
        }
        if (HasStatus(unit_state, STATUS_PARALYZED))
        {
            unit_state.SetCurrentAp(0);
            unit_state.SetCurrentMovePoints(0);
            _append_changed_unit(batch, unit_state);
            _append_log(batch, $"{DisplayName(unit_state)} 处于麻痹状态，无法行动。");
            return new BattleTurnControlStatusResult(true, true, false, "", false, false);
        }
        if (HasStatus(unit_state, STATUS_MADNESS))
        {
            BattleStatusEffectState madnessEntry = GetStatusEffect(unit_state, STATUS_MADNESS);
            BattleSaveResult madnessSave = _resolve_status_self_save_result(
                unit_state,
                madnessEntry,
                "willpower",
                "willpower"
            );
            _runtime?.GetReportFormatter()?.AppendSaveRerollLogLine(
                batch,
                DisplayName(unit_state),
                madnessSave
            );
            if (madnessSave.Success)
            {
                EraseStatusEffect(unit_state, STATUS_MADNESS);
                ClearTurnAiOverride(unit_state);
                _append_changed_unit(batch, unit_state);
                _append_log(
                    batch,
                    $"{DisplayName(unit_state)} 通过意志检定，摆脱疯狂并立刻恢复行动。"
                );
                return new BattleTurnControlStatusResult(
                    false,
                    true,
                    false,
                    "",
                    false,
                    true
                );
            }
            unit_state.ai_blackboard.madness_ai_control = true;
            unit_state.ai_blackboard.madness_target_any_team = true;
            _append_changed_unit(batch, unit_state);
            _append_log(
                batch,
                $"{DisplayName(unit_state)} 疯狂未解除，本次行动由 AI 接管且不区分敌我。"
            );
            return new BattleTurnControlStatusResult(
                false,
                true,
                true,
                "any_unit",
                true,
                false
            );
        }
        return BattleTurnControlStatusResult.Empty();
    }

    internal bool IsFacingSelectionBlocked(BattleUnitState unit) =>
        BattleFacingRules.IsFacingSelectionBlocked(unit);

    internal bool IsTurnAiOverrideActive(BattleUnitState unit_state)
    {
        return unit_state?.ai_blackboard?.madness_ai_control ?? false;
    }

    internal void ClearTurnAiOverride(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return;
        }
        unit_state.ai_blackboard.madness_ai_control = false;
        unit_state.ai_blackboard.madness_target_any_team = false;
    }

    internal BattleCommand BuildMadnessFallbackCommand(BattleUnitState unit_state)
    {
        if (HasForcedWeaponConfusion(unit_state))
            return BuildForcedWeaponConfusionCommand(unit_state);
        BattleUnitState activeUnit = unit_state;
        BattleState state = _runtime?.GetState();
        if (_runtime == null || state == null || activeUnit == null)
        {
            return null;
        }
        foreach (
            StringName skillId in activeUnit.GetKnownActiveSkillsViewTyped()
        )
        {
            SkillDefinition skillDefinition = _runtime.GetSkillDefinitionTyped(skillId);
            CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
            if (skillDefinition == null || combatProfile == null)
            {
                continue;
            }
            if (combatProfile.TargetModeKind != BattleTargetMode.Unit)
            {
                continue;
            }
            if (
                BattleSkillCastBlockReasonKinds.IsBlocked(
                    GetSkillCastBlockReason(activeUnit, skillDefinition)
                )
            )
            {
                continue;
            }
            BattleUnitState targetUnit = _find_madness_unit_target(activeUnit, skillDefinition);
            if (targetUnit == null)
            {
                continue;
            }
            BattleCommand command = NewBattleCommand();
            command.CommandKind = BattleCommandKind.Skill;
            command.unit_id = activeUnit.unit_id;
            command.skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId);
            command.skill_id = skillId;
            command.target_unit_id = targetUnit.unit_id;
            command.target_coord = targetUnit.GetAnchorCoord();
            if (_skill_requires_option(skillDefinition))
            {
                CombatCastVariantDefinition firstValue = _pick_first_valid_madness_option(
                    activeUnit,
                    skillDefinition
                );
                if (firstValue != null)
                {
                    command.skill_variant_id = new StringName(firstValue.VariantId.ToString());
                }
            }
            return command;
        }
        BattleCommand waitCommand = NewBattleCommand();
        waitCommand.CommandKind = BattleCommandKind.Wait;
        waitCommand.unit_id = activeUnit.unit_id;
        return waitCommand;
    }

    // Runtime state callers can carry a scoped equipment/auto-cast level that is not stored on
    // BattleUnitReadView. Preserve that context here, then run the shared read-only rule body.
    internal BattleSkillCastBlockReasonKind GetSkillCastBlockReason(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition
    ) =>
        GetSkillCastBlockReason(
            (BattleUnitReadView)active_unit,
            skillDefinition,
            ResolveSkillRuleLevel(active_unit, skillDefinition)
        );

    internal BattleSkillCastBlockReasonKind GetSkillCastBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition
    ) =>
        GetSkillCastBlockReason(
            active_unit,
            skillDefinition,
            ResolveSkillRuleLevel(active_unit, skillDefinition)
        );

    private BattleSkillCastBlockReasonKind GetSkillCastBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (!active_unit.IsValid || skillDefinition == null || combatProfile == null)
        {
            return BattleSkillCastBlockReasonKind.InvalidSkillOrTarget;
        }
        if (BattlePracticeAffixRules.IsAuraActivationSkill(skillDefinition)
            && (!active_unit.Practice.OwnerPresent || BattlePracticeAffixRules.GetAuraMax(active_unit) <= 0))
            return BattleSkillCastBlockReasonKind.AuraLocked;
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            active_unit,
            skillDefinition,
            skillLevelOverride: skillLevel
        );
        int cooldown = GetSkillCooldownRemaining(active_unit, skillDefinition);
        if (cooldown > 0)
        {
            return BattleSkillCastBlockReasonKind.Cooldown;
        }
        BattleSkillCastBlockReasonKind lockedResourceBlockReason =
            GetLockedCombatResourceBlockReasonKind(active_unit, costs);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(lockedResourceBlockReason))
        {
            return lockedResourceBlockReason;
        }
        if (active_unit.CurrentAp < costs.ApCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientAp;
        }
        if (active_unit.CurrentMp < costs.MpCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientMp;
        }
        if (active_unit.CurrentStamina < costs.StaminaCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientStamina;
        }
        if (active_unit.HasStatusEffect(STATUS_PETRIFIED))
        {
            return BattleSkillCastBlockReasonKind.Petrified;
        }
        if (active_unit.HasStatusEffect(STATUS_PARALYZED))
        {
            return BattleSkillCastBlockReasonKind.Paralyzed;
        }
        if (
            HasSourceRetreatEffect(skillDefinition, skillLevel)
            && IsMovementBlockedForSkill(active_unit)
        )
        {
            return BattleSkillCastBlockReasonKind.MovementRestricted;
        }
        if (
            BattleGroundJumpRules.IsAutonomousGroundJumpSkill(
                skillDefinition,
                skillLevel
            )
            && (
                IsMovementBlockedForSkill(active_unit)
                || !BattleGroundJumpRules.IsStanding(active_unit)
            )
        )
        {
            return BattleSkillCastBlockReasonKind.MovementRestricted;
        }
        if (active_unit.CurrentAura < costs.AuraCost)
        {
            return BattleSkillCastBlockReasonKind.InsufficientAura;
        }
        BattleSkillCastBlockReasonKind racialChargeBlockReason =
            GetRacialSkillChargeBlockReason(active_unit, skillDefinition);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(racialChargeBlockReason))
        {
            return racialChargeBlockReason;
        }
        BattleSkillCastBlockReasonKind weaponRequirementBlockReason =
            BattleSkillWeaponRequirementRules.GetBlockReason(
                active_unit,
                skillDefinition,
                _runtime?.GetItemDefIndexTyped()
            );
        if (
            BattleSkillCastBlockReasonKinds.IsBlocked(
                weaponRequirementBlockReason
            )
        )
        {
            return weaponRequirementBlockReason;
        }
        if (IsMainSkillLockedByStatus(active_unit, skillDefinition))
        {
            return BattleSkillCastBlockReasonKind.MainSkillLockedByStatus;
        }
        string misfortuneBlockReason = GetMisfortuneSkillCastBlockReason(active_unit, skillDefinition);
        if (!string.IsNullOrEmpty(misfortuneBlockReason))
        {
            return _runtime == null
                ? BattleSkillCastBlockReasonKind.MisfortuneSidecarMissing
                : BattleSkillCastBlockReasonKind.MisfortuneBlocked;
        }
        bool skillGrantsGuarding = SkillGrantsGuarding(skillDefinition, skillLevel);
        if (active_unit.HasStatusEffect(STATUS_BLACK_STAR_BRAND_NORMAL) && skillGrantsGuarding)
        {
            return BattleSkillCastBlockReasonKind.BlackStarGuardLock;
        }
        if (skillGrantsGuarding && HasGuardLockStatus(active_unit))
        {
            return BattleSkillCastBlockReasonKind.GuardLockedByStatus;
        }
        return BattleSkillCastBlockReasonKind.None;
    }

    internal string FormatSkillCastBlockReason(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        BattleSkillCastBlockReasonKind reason_kind,
        CombatCastVariantDefinition castVariant = null
    ) =>
        FormatSkillCastBlockReason(
            (BattleUnitReadView)active_unit,
            skillDefinition,
            reason_kind,
            castVariant
        );

    private int GetSkillCooldownRemaining(BattleUnitReadView unit, SkillDefinition skill) =>
        BattlePracticeAffixRules.IsAuraActivationSkill(skill)
            ? BattlePracticeAffixRules.GetAuraActivationCooldown(unit, _runtime?.GetState()?.timeline?.current_tu ?? 0)
            : unit.GetCooldown(skill?.SkillId ?? Empty);

    internal string FormatSkillCastBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        BattleSkillCastBlockReasonKind reason_kind,
        CombatCastVariantDefinition castVariant = null
    )
    {
        if (!BattleSkillCastBlockReasonKinds.IsBlocked(reason_kind))
        {
            return "";
        }
        return reason_kind switch
        {
            BattleSkillCastBlockReasonKind.InvalidSkillOrTarget => "技能或目标无效。",
            BattleSkillCastBlockReasonKind.SkillCastCheckUnbound =>
                "正式技能检查未绑定，无法施放该技能。",
            BattleSkillCastBlockReasonKind.InvalidCaster => "技能施放者无效。",
            BattleSkillCastBlockReasonKind.Cooldown =>
                $"{DisplayName(skillDefinition)} 仍在冷却中（{GetSkillCooldownRemaining(active_unit, skillDefinition)}）。",
            BattleSkillCastBlockReasonKind.MpLocked => "法力尚未解锁，无法施放该技能。",
            BattleSkillCastBlockReasonKind.StaminaLocked => "体力尚未解锁，无法施放该技能。",
            BattleSkillCastBlockReasonKind.AuraLocked => "斗气尚未解锁，无法施放该技能。",
            BattleSkillCastBlockReasonKind.InsufficientAp => "AP不足，无法施放该技能。",
            BattleSkillCastBlockReasonKind.InsufficientMp => "法力不足，无法施放该技能。",
            BattleSkillCastBlockReasonKind.InsufficientStamina => "体力不足，无法施放该技能。",
            BattleSkillCastBlockReasonKind.Petrified => "当前处于石化状态，无法施放技能。",
            BattleSkillCastBlockReasonKind.Paralyzed => "当前处于麻痹状态，无法施放技能。",
            BattleSkillCastBlockReasonKind.MovementRestricted =>
                "当前被限制移动，无法使用后撤技能。",
            BattleSkillCastBlockReasonKind.InsufficientAura => "斗气不足，无法施放该技能。",
            BattleSkillCastBlockReasonKind.RacialSkillPerBattleChargeDepleted =>
                $"{_get_skill_display_name(skillDefinition)} 的身份技能次数已用尽。",
            BattleSkillCastBlockReasonKind.RacialSkillPerTurnChargeDepleted =>
                $"{_get_skill_display_name(skillDefinition)} 本回合无法再次使用。",
            BattleSkillCastBlockReasonKind.RacialSkillChargeUninitialized =>
                $"{_get_skill_display_name(skillDefinition)} 的身份技能次数未初始化。",
            BattleSkillCastBlockReasonKind.RequiredWeaponFamilyMissing =>
                "需要装备指定武器家族，无法施放该技能。",
            BattleSkillCastBlockReasonKind.RequiredWeaponTypeMissing =>
                "需要装备指定武器类型，无法施放该技能。",
            BattleSkillCastBlockReasonKind.HeavyWeaponRequired =>
                "需要装备具有 heavy 属性的近战武器，无法施放该技能。",
            BattleSkillCastBlockReasonKind.ShieldRequired => "需要装备盾牌，无法施放该技能。",
            BattleSkillCastBlockReasonKind.MeleeWeaponRequired =>
                "需要装备有效武器，无法施放该技能。",
            BattleSkillCastBlockReasonKind.ExcludedWeaponFamily =>
                "当前武器类型无法施放该技能。",
            BattleSkillCastBlockReasonKind.ExcludedWeaponType =>
                "当前武器类型无法施放该技能。",
            BattleSkillCastBlockReasonKind.MainSkillLockedByStatus =>
                "厄命宣判压制了主技能，无法施放该技能。",
            BattleSkillCastBlockReasonKind.MisfortuneSidecarMissing =>
                MisfortuneService.GetSkillSidecarMissingMessage(
                    skillDefinition?.RuntimeBehaviorKind ?? SkillRuntimeBehaviorKind.None
                ),
            BattleSkillCastBlockReasonKind.MisfortuneBlocked =>
                GetMisfortuneSkillCastBlockReason(active_unit, skillDefinition),
            BattleSkillCastBlockReasonKind.BlackStarGuardLock =>
                "黑星烙印封锁了格挡，无法施放该技能。",
            BattleSkillCastBlockReasonKind.GuardLockedByStatus =>
                "状态封锁了格挡，无法施放该技能。",
            BattleSkillCastBlockReasonKind.BlackContractPushVariantMissing =>
                "黑契推进需要先选择一个代价分支。",
            BattleSkillCastBlockReasonKind.BlackContractPushHpCostUnavailable =>
                "当前生命不足，无法支付血契代价。",
            BattleSkillCastBlockReasonKind.BlackContractPushGuardCostUnavailable =>
                "当前没有 Guard，无法支付护契代价。",
            BattleSkillCastBlockReasonKind.BlackContractPushInvalidVariant =>
                "黑契推进的施法形态无效。",
            _ => "",
        };
    }

    internal bool UnitHasMeleeWeapon(BattleUnitState active_unit) =>
        BattleRangeService.UnitHasMeleeWeapon(active_unit);

    internal bool UnitHasMeleeWeapon(BattleUnitReadView active_unit) =>
        BattleRangeService.UnitHasMeleeWeapon(active_unit);

    internal bool UnitHasEquippedWeapon(BattleUnitState active_unit) =>
        BattleRangeService.UnitHasEquippedWeapon(active_unit);

    internal bool UnitHasEquippedWeapon(BattleUnitReadView active_unit) =>
        BattleRangeService.UnitHasEquippedWeapon(active_unit);

    internal bool _skill_requires_option(SkillDefinition skillDefinition)
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        return skillDefinition != null
            && combatProfile != null
            && combatProfile.CastVariants.Count > 0;
    }

    internal CombatCastVariantDefinition _pick_first_valid_madness_option(
        BattleUnitState unit_state,
        SkillDefinition skillDefinition
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (skillDefinition == null || combatProfile == null)
        {
            return null;
        }
        int skillLevel =
            _runtime != null
                ? _runtime.GetUnitSkillLevel(unit_state, skillDefinition.SkillId)
                : unit_state?.GetKnownSkillLevelTyped(skillDefinition.SkillId) ?? 0;
        foreach (CombatCastVariantDefinition castVariant in combatProfile.CastVariants)
        {
            if (castVariant == null)
            {
                continue;
            }
            if (skillLevel < castVariant.MinSkillLevel)
            {
                continue;
            }
            return castVariant;
        }
        return null;
    }

    internal bool RequiresMeleeWeapon(SkillDefinition skillDefinition) =>
        BattleRangeService.RequiresCurrentMeleeWeapon(skillDefinition);

    internal bool RequiresCurrentWeapon(SkillDefinition skillDefinition) =>
        BattleRangeService.RequiresCurrentWeapon(skillDefinition);

    internal string GetSkillCommandBlockReason(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    ) =>
        GetSkillCommandBlockReason(
            (BattleUnitReadView)active_unit,
            skillDefinition,
            castVariant,
            GetSkillCastBlockReason(active_unit, skillDefinition)
        );

    internal string GetSkillCommandBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    ) =>
        GetSkillCommandBlockReason(
            active_unit,
            skillDefinition,
            castVariant,
            GetSkillCastBlockReason(active_unit, skillDefinition)
        );

    private string GetSkillCommandBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleSkillCastBlockReasonKind blockReason
    )
    {
        string stealthReason = active_unit.StealthBlockReason(_runtime?.GetState(), _runtime?.GetGridService(), skillDefinition?.SkillId ?? Empty);
        if (stealthReason != "") return stealthReason;
        string categoryReason = active_unit.CommandCategoryBlockReason(skillDefinition, castVariant);
        if (categoryReason != "") return categoryReason;
        string spatialReason = active_unit.SpatialSkillBlockReason(_runtime?.GetState(), skillDefinition?.SkillId ?? Empty);
        if (spatialReason != "") return spatialReason;
        if (BattleSkillCastBlockReasonKinds.IsBlocked(blockReason))
        {
            return FormatSkillCastBlockReason(active_unit, skillDefinition, blockReason);
        }
        if (_is_black_contract_push_skill(skillDefinition?.SkillId ?? Empty))
        {
            BattleSkillCastBlockReasonKind variantBlockReason =
                GetBlackContractPushVariantBlockReason(active_unit, castVariant);
            return FormatSkillCastBlockReason(
                active_unit,
                skillDefinition,
                variantBlockReason,
                castVariant
            );
        }
        return "";
    }

    internal string GetMisfortuneSkillCastBlockReason(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition
    )
    {
        StringName skillId = skillDefinition?.SkillId ?? Empty;
        if (
            skillDefinition == null
            || !MisfortuneService.IsMisfortuneGatedBehavior(skillDefinition.RuntimeBehaviorKind)
        )
        {
            return "";
        }
        if (_runtime == null)
        {
            return MisfortuneService.GetSkillSidecarMissingMessage(skillDefinition.RuntimeBehaviorKind);
        }
        return _runtime.GetMisfortuneSkillCastBlockReason(active_unit, skillId);
    }

    internal string GetMisfortuneSkillCastBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition
    )
    {
        StringName skillId = skillDefinition?.SkillId ?? Empty;
        if (
            skillDefinition == null
            || !MisfortuneService.IsMisfortuneGatedBehavior(skillDefinition.RuntimeBehaviorKind)
        )
        {
            return "";
        }
        if (_runtime == null)
        {
            return MisfortuneService.GetSkillSidecarMissingMessage(skillDefinition.RuntimeBehaviorKind);
        }
        BattleUnitState unitState = ResolveRuntimeUnit(active_unit);
        return _runtime.GetMisfortuneSkillCastBlockReason(unitState, skillId);
    }

    private BattleUnitState ResolveRuntimeUnit(BattleUnitReadView unitView)
    {
        if (!unitView.IsValid || unitView.UnitId == "" || _runtime?.GetState() == null)
        {
            return null;
        }
        return _runtime.GetState().TryGetUnitTyped(unitView.UnitId, out BattleUnitState unitState)
            ? unitState
            : null;
    }

    internal bool ConsumeSkillCosts(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null,
        BattleEventBatch batch = null,
        int targetSlotCount = 1
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (active_unit == null || skillDefinition == null || combatProfile == null)
        {
            return false;
        }
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            active_unit,
            skillDefinition,
            targetSlotCount
        );
        BattleSkillCastBlockReasonKind resourceBlockReason =
            GetResourceCostBlockReason((BattleUnitReadView)active_unit, costs);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(resourceBlockReason))
        {
            AppendLog(
                batch,
                FormatSkillCastBlockReason(active_unit, skillDefinition, resourceBlockReason)
            );
            return false;
        }
        if (_runtime?.ValidateHuntCost(active_unit, skillDefinition, batch) == false) return false;
        if (
            _is_black_contract_push_skill(skillDefinition.SkillId)
            && !ConsumeBlackContractPushCast(active_unit, castVariant, batch)
        )
        {
            return false;
        }
        if (!ConsumeMisfortuneSkillGate(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!ConsumeRacialSkillCharge(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!BattleEquipmentSpellRules.Commit(active_unit, costs.MpCost, combatProfile.GetEffectiveCastingTimeTu(ResolveSkillRuleLevel(active_unit, skillDefinition)), _runtime?.GetState()?.GetEnvironmentSnapshot()?.WorldStep ?? -1, _runtime?.GetState()))
            return false;
        if (_runtime?.CommitBattleResourceCost(active_unit, skillDefinition, batch) == false) return false;
        _runtime?.CommitHuntCost(active_unit);
        active_unit.SetCurrentAp(active_unit.GetCurrentAp() - costs.ApCost);
        active_unit.SetCurrentMp(active_unit.GetCurrentMp() - costs.MpCost);
        active_unit.SetCurrentStamina(active_unit.GetCurrentStamina() - costs.StaminaCost);
        active_unit.SetCurrentAura(active_unit.GetCurrentAura() - costs.AuraCost);
        BattlePracticeAffixRules.OnSkillResourcesPaid(active_unit, skillDefinition, costs);
        int cooldown = Math.Max(costs.CooldownTu, 0);
        if (cooldown > 0 && !BattlePracticeAffixRules.IsAuraActivationSkill(skillDefinition))
        {
            active_unit.SetCooldownTyped(skillDefinition.SkillId, cooldown);
        }
        return true;
    }

    internal SkillCostTransaction BuildSkillCostTransaction(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        int additionalStaminaCost = 0
    )
    {
        if (active_unit == null || skillDefinition?.CombatProfile == null)
        {
            return new SkillCostTransaction();
        }
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(active_unit, skillDefinition);
        return new SkillCostTransaction
        {
            SkillId = skillDefinition.SkillId,
            SkillLevel = _runtime?.GetUnitSkillLevel(active_unit, skillDefinition.SkillId) ?? 1,
            ApCost = Math.Max(costs.ApCost, 0),
            MpCost = Math.Max(costs.MpCost, 0),
            StaminaCost = checked(
                Math.Max(costs.StaminaCost, 0) + Math.Max(additionalStaminaCost, 0)
            ),
            AuraCost = Math.Max(costs.AuraCost, 0),
            CooldownTurns = Math.Max(costs.CooldownTu, 0),
        };
    }

    internal bool ConsumePendingCastResourceCosts(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleEventBatch batch,
        out SkillCostTransaction transaction,
        int additionalStaminaCost = 0
    )
    {
        transaction = BuildSkillCostTransaction(
            active_unit,
            skillDefinition,
            additionalStaminaCost
        );
        if (_runtime?.TemporarySkillCostAvailable(active_unit, skillDefinition) == false) return false;
        transaction.TemporarySkillOrigin = _runtime?.CaptureTemporarySkillOrigin(active_unit, skillDefinition);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (active_unit == null || skillDefinition == null || combatProfile == null)
        {
            return false;
        }
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(active_unit, skillDefinition);
        BattleSkillCastBlockReasonKind lockedResourceBlockReason =
            GetLockedCombatResourceBlockReasonKind(active_unit, costs);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(lockedResourceBlockReason))
        {
            AppendLog(
                batch,
                FormatSkillCastBlockReason(active_unit, skillDefinition, lockedResourceBlockReason)
            );
            return false;
        }
        int totalStaminaCost = checked(
            Math.Max(costs.StaminaCost, 0) + Math.Max(additionalStaminaCost, 0)
        );
        if (active_unit.GetCurrentStamina() < totalStaminaCost)
        {
            AppendLog(
                batch,
                $"体力不足：该蓄力挡位需要 {totalStaminaCost} 体力。"
            );
            return false;
        }
        if (_runtime?.ValidateHuntCost(active_unit, skillDefinition, batch) == false) return false;
        if (
            _is_black_contract_push_skill(skillDefinition.SkillId)
            && !ConsumeBlackContractPushCast(active_unit, castVariant, batch)
        )
        {
            return false;
        }
        if (!ConsumeMisfortuneSkillGate(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!ConsumeRacialSkillCharge(active_unit, skillDefinition, batch))
        {
            return false;
        }
        if (!BattleEquipmentSpellRules.Commit(active_unit, costs.MpCost, combatProfile.GetEffectiveCastingTimeTu(ResolveSkillRuleLevel(active_unit, skillDefinition)), _runtime?.GetState()?.GetEnvironmentSnapshot()?.WorldStep ?? -1, _runtime?.GetState()))
            return false;
        active_unit.SetCurrentMp(active_unit.GetCurrentMp() - costs.MpCost);
        _runtime?.CommitHuntCost(active_unit);
        var huntRoot = _runtime?.GetAttackActionCoordinator().CurrentRootDamageState;
        if (huntRoot != null)
        {
            foreach (var plan in huntRoot.HuntPlans.Values) transaction.HuntPlans.Add(plan.Clone());
            foreach (var pair in huntRoot.AcceptedCharacterLevels) transaction.HuntAcceptedCharacterLevels.Add(pair.Key, pair.Value);
        }
        active_unit.SetCurrentStamina(active_unit.GetCurrentStamina() - totalStaminaCost);
        active_unit.SetCurrentAura(active_unit.GetCurrentAura() - costs.AuraCost);
        BattlePracticeAffixRules.OnSkillResourcesPaid(active_unit, skillDefinition, costs);
        _runtime?.CaptureCommittedTemporarySkillObservations(active_unit, skillDefinition);
        transaction.EquipmentSpellCast = active_unit.EquipmentSpellCast?.Clone();
        _runtime?.CommitTemporarySkillCost(active_unit, skillDefinition);
        return true;
    }

    internal void ConsumeCastingFailureApCost(
        BattleUnitState active_unit,
        SkillCostTransaction transaction,
        BattleEventBatch batch = null,
        bool criticalFailure = false
    )
    {
        if (active_unit == null)
        {
            return;
        }
        int apCost = criticalFailure
            ? Math.Max((active_unit.GetCurrentAp() + 1) / 2, 1)
            : Math.Max(transaction?.ApCost ?? 0, 1);
        active_unit.SetCurrentAp(active_unit.GetCurrentAp() - apCost);
        active_unit.MarkTurnCastingExhaustedTyped();
        _runtime?.RecordActionIssued(
            active_unit,
            BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            apCost
        );
        _runtime?.AppendChangedUnitId(batch, active_unit.unit_id);
    }

    internal void StartSkillCooldownFromTransaction(
        BattleUnitState active_unit,
        SkillCostTransaction transaction,
        BattleEventBatch batch = null
    )
    {
        if (active_unit == null || transaction == null || transaction.SkillId == Empty)
        {
            return;
        }
        int cooldown = Math.Max(transaction.CooldownTurns, 0);
        if (cooldown <= 0)
        {
            return;
        }
        active_unit.SetCooldownTyped(transaction.SkillId, cooldown);
        _runtime?.AppendChangedUnitId(batch, active_unit.unit_id);
    }

    internal void RefundSkillCostTransaction(
        BattleUnitState active_unit,
        SkillCostTransaction transaction,
        PendingCastRefundPolicy refundPolicy,
        BattleEventBatch batch = null
    )
    {
        if (active_unit == null || transaction == null || refundPolicy == PendingCastRefundPolicy.None)
        {
            return;
        }
        int mpRefund = transaction.MpCost / 2;
        int staminaRefund = transaction.StaminaCost / 2;
        int auraRefund = transaction.AuraCost / 2;
        bool changed = false;
        if (mpRefund > 0)
        {
            active_unit.SetCurrentMp(Math.Min(active_unit.GetCurrentMp() + mpRefund, GetUnitMpMax(active_unit)));
            changed = true;
        }
        if (staminaRefund > 0)
        {
            active_unit.SetCurrentStamina(Math.Min(
                active_unit.GetCurrentStamina() + staminaRefund,
                GetUnitStaminaMax(active_unit)
            ));
            changed = true;
        }
        if (auraRefund > 0)
        {
            int before = active_unit.GetCurrentAura();
            active_unit.SetCurrentAura(Math.Min(
                BattlePracticeAffixRules.SaturatingAdd(before, auraRefund), GetUnitAuraMax(active_unit)));
            ref BattlePracticeMutableValues practice = ref active_unit.PracticeState.Values;
            practice.RealAuraSpent = Math.Max(0, practice.RealAuraSpent - Math.Max(0, active_unit.GetCurrentAura() - before));
            changed = true;
        }
        if (changed)
        {
            _runtime?.AppendChangedUnitId(batch, active_unit.unit_id);
        }
    }

    internal bool IsCastInterruptedByStatus(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return false;
        }
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            if (
                statusEntry != null
                && statusEntry.stacks > 0
                && (
                    statusEntry.skip_turn
                    || BattleStatusSemanticTable.BlocksPendingCast(statusEntry.status_id)
                )
            )
            {
                return true;
            }
        }
        return false;
    }

    private static int GetUnitMpMax(BattleUnitState unit_state)
    {
        int value =
            unit_state?.attribute_snapshot?.GetValue(AttributeService.ToStringName(AttributeIdKind.MpMax))
            ?? 0;
        return Math.Max(value, unit_state?.GetCurrentMp() ?? 0);
    }

    private int GetUnitStaminaMax(BattleUnitState unit_state)
    {
        return Math.Max(_runtime?.GetUnitStaminaMax(unit_state) ?? 0, unit_state?.GetCurrentStamina() ?? 0);
    }

    private static int GetUnitAuraMax(BattleUnitState unit_state)
    {
        return Math.Max(unit_state?.GetAuraMax() ?? 0, unit_state?.GetCurrentAura() ?? 0);
    }

    private bool ConsumeMisfortuneSkillGate(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch = null
    )
    {
        StringName skillId = skillDefinition?.SkillId ?? Empty;
        if (
            skillDefinition == null
            || !MisfortuneService.IsMisfortuneGatedBehavior(skillDefinition.RuntimeBehaviorKind)
        )
        {
            return true;
        }
        if (_runtime == null)
        {
            AppendLog(
                batch,
                MisfortuneService.GetSkillSidecarMissingMessage(skillDefinition.RuntimeBehaviorKind)
            );
            return false;
        }
        MisfortuneSkillCastResult consumeResult = _runtime.ConsumeMisfortuneSkillCastResult(
            active_unit,
            skillId
        );
        if (!consumeResult.Ok)
        {
            AppendLog(
                batch,
                !string.IsNullOrEmpty(consumeResult.Message)
                    ? consumeResult.Message
                    : MisfortuneService.GetSkillDefaultBlockMessage(skillDefinition.RuntimeBehaviorKind)
            );
            return false;
        }
        return true;
    }

    private BattleSkillCastBlockReasonKind GetRacialSkillChargeBlockReason(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition
    )
    {
        if (active_unit == null || !_is_identity_granted_skill(skillDefinition)
            || active_unit.HasAtWillIdentitySkillTyped(skillDefinition.SkillId))
        {
            return BattleSkillCastBlockReasonKind.None;
        }
        StringName chargeKey = GetRacialSkillChargeKey(skillDefinition.SkillId);
        if (active_unit.HasPerBattleChargeTyped(chargeKey))
        {
            if (active_unit.GetPerBattleChargeTyped(chargeKey) <= 0)
            {
                return BattleSkillCastBlockReasonKind.RacialSkillPerBattleChargeDepleted;
            }
        }
        else if (active_unit.HasPerTurnChargeTyped(chargeKey))
        {
            if (active_unit.GetPerTurnChargeTyped(chargeKey) <= 0)
            {
                return BattleSkillCastBlockReasonKind.RacialSkillPerTurnChargeDepleted;
            }
        }
        else
        {
            return BattleSkillCastBlockReasonKind.RacialSkillChargeUninitialized;
        }
        return BattleSkillCastBlockReasonKind.None;
    }

    private BattleSkillCastBlockReasonKind GetRacialSkillChargeBlockReason(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition
    )
    {
        if (!active_unit.IsValid || !_is_identity_granted_skill(skillDefinition)
            || active_unit.HasAtWillIdentitySkill(skillDefinition.SkillId))
        {
            return BattleSkillCastBlockReasonKind.None;
        }
        StringName chargeKey = GetRacialSkillChargeKey(skillDefinition.SkillId);
        if (active_unit.HasPerBattleCharge(chargeKey))
        {
            if (active_unit.GetPerBattleCharge(chargeKey) <= 0)
            {
                return BattleSkillCastBlockReasonKind.RacialSkillPerBattleChargeDepleted;
            }
        }
        else if (active_unit.HasPerTurnCharge(chargeKey))
        {
            if (active_unit.GetPerTurnCharge(chargeKey) <= 0)
            {
                return BattleSkillCastBlockReasonKind.RacialSkillPerTurnChargeDepleted;
            }
        }
        else
        {
            return BattleSkillCastBlockReasonKind.RacialSkillChargeUninitialized;
        }
        return BattleSkillCastBlockReasonKind.None;
    }

    private bool ConsumeRacialSkillCharge(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch = null
    )
    {
        BattleSkillCastBlockReasonKind blockReason = GetRacialSkillChargeBlockReason(
            active_unit,
            skillDefinition
        );
        if (BattleSkillCastBlockReasonKinds.IsBlocked(blockReason))
        {
            AppendLog(batch, FormatSkillCastBlockReason(active_unit, skillDefinition, blockReason));
            return false;
        }
        if (active_unit == null || !_is_identity_granted_skill(skillDefinition)
            || active_unit.HasAtWillIdentitySkillTyped(skillDefinition.SkillId))
        {
            return true;
        }
        StringName chargeKey = GetRacialSkillChargeKey(skillDefinition.SkillId);
        if (active_unit.HasPerBattleChargeTyped(chargeKey))
        {
            active_unit.SetPerBattleChargeTyped(
                chargeKey,
                active_unit.GetPerBattleChargeTyped(chargeKey) - 1
            );
        }
        if (active_unit.HasPerTurnChargeTyped(chargeKey))
        {
            active_unit.SetPerTurnChargeTyped(
                chargeKey,
                active_unit.GetPerTurnChargeTyped(chargeKey) - 1
            );
        }
        return true;
    }

    private StringName GetRacialSkillChargeKey(StringName skill_id)
    {
        return skill_id == Empty ? Empty : new StringName($"racial_skill_{skill_id}");
    }

    private static bool SkillGrantsGuarding(
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (skillDefinition == null || combatProfile == null)
        {
            return false;
        }
        foreach (CombatEffectDefinition effectDefinition in combatProfile.EffectDefinitions)
        {
            if (EffectGrantsGuarding(effectDefinition))
            {
                return true;
            }
        }
        foreach (
            CombatCastVariantDefinition castVariant in combatProfile.GetUnlockedCastVariants(
                skillLevel
            )
        )
        {
            foreach (CombatEffectDefinition effectDefinition in castVariant.EffectDefinitions)
            {
                if (EffectGrantsGuarding(effectDefinition))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool EffectGrantsGuarding(CombatEffectDefinition effectDefinition)
    {
        if (effectDefinition == null)
        {
            return false;
        }
        return (
                effectDefinition.EffectKind == BattleEffectKind.Status
                || effectDefinition.EffectKind == BattleEffectKind.ApplyStatus
            )
            && effectDefinition.StatusId == STATUS_GUARDING;
    }

    internal CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition,
        int targetSlotCount = 1,
        BattleState battleStateOverride = null
    )
    {
        if (BattlePracticeAffixRules.IsAuraActivationSkill(skillDefinition))
            return BattlePracticeAffixRules.ResolveAuraActivationCosts(active_unit);
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            skillDefinition,
            ResolveSkillRuleLevel(active_unit, skillDefinition),
            targetSlotCount
        );
        BattleUnitState spellSource = active_unit;
        costs = costs with { ApCost = EquipmentAbilityUsageRuntime.FirstUseApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition, costs.ApCost, _runtime?.GetSkillDefinitionIndexTyped(), _runtime?.GetEquipmentAbilityBindingIndexTyped(), _runtime?.GetItemDefIndexTyped(), _runtime?.GetBattleWorldStep() ?? 0) };
        costs = costs with { ApCost = BattleEquipmentStealthRules.ApCost(spellSource, skillDefinition.SkillId, costs.ApCost) };
        costs = costs with { ApCost = BattleEquipmentRetargetRules.ApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition.SkillId, costs.ApCost) };
        var spell = spellSource?.EquipmentSpellCast;
        if (spell == null || spell.SkillId != skillDefinition?.SkillId)
            spell = BattleEquipmentSpellRules.Capture(_runtime?.GetEquipmentAbilityRuntimeService(), spellSource, skillDefinition);
        costs = costs with { MpCost = spell.MpCost(costs.MpCost) };
        CombatDirectionalPiercingDefinition piercing =
            skillDefinition?.CombatProfile?.DirectionalPiercing;
        if (active_unit == null || piercing == null)
            return BattlePracticeAffixRules.ApplyPracticeCostModifiers(active_unit, skillDefinition,
                BattleProfessionSkillRules.ApplyStartupDiscount(active_unit, skillDefinition, costs));
        int effectiveRange = BattleRangeService.GetEffectiveSkillRange(
            active_unit,
            skillDefinition
        );
        int strengthModifier = active_unit.attribute_snapshot?.GetValue(
            new StringName("strength_modifier")
        ) ?? 0;
        costs = costs with
        {
            StaminaCost = BattleDirectionalPiercingRules.CalculateStaminaCost(
                piercing,
                effectiveRange,
                strengthModifier
            ),
        };
        return BattlePracticeAffixRules.ApplyPracticeCostModifiers(active_unit, skillDefinition,
                BattleProfessionSkillRules.ApplyStartupDiscount(active_unit, skillDefinition, costs));
    }

    internal CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition,
        int targetSlotCount = 1,
        BattleState battleStateOverride = null,
        int? skillLevelOverride = null
    )
    {
        if (BattlePracticeAffixRules.IsAuraActivationSkill(skillDefinition))
            return BattlePracticeAffixRules.ResolveAuraActivationCosts(active_unit);
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            skillDefinition,
            skillLevelOverride ?? ResolveSkillRuleLevel(active_unit, skillDefinition),
            targetSlotCount
        );
        BattleUnitState spellSource = active_unit.DuplicateForPreview();
        costs = costs with { ApCost = EquipmentAbilityUsageRuntime.FirstUseApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition, costs.ApCost, _runtime?.GetSkillDefinitionIndexTyped(), _runtime?.GetEquipmentAbilityBindingIndexTyped(), _runtime?.GetItemDefIndexTyped(), _runtime?.GetBattleWorldStep() ?? 0) };
        costs = costs with { ApCost = BattleEquipmentStealthRules.ApCost(spellSource, skillDefinition.SkillId, costs.ApCost) };
        costs = costs with { ApCost = BattleEquipmentRetargetRules.ApCost(battleStateOverride ?? _runtime?.GetState(), spellSource, skillDefinition.SkillId, costs.ApCost) };
        var spell = spellSource?.EquipmentSpellCast;
        if (spell == null || spell.SkillId != skillDefinition?.SkillId)
            spell = BattleEquipmentSpellRules.Capture(_runtime?.GetEquipmentAbilityRuntimeService(), spellSource, skillDefinition);
        costs = costs with { MpCost = spell.MpCost(costs.MpCost) };
        CombatDirectionalPiercingDefinition piercing =
            skillDefinition?.CombatProfile?.DirectionalPiercing;
        if (!active_unit.IsValid || piercing == null)
            return BattlePracticeAffixRules.ApplyPracticeCostModifiers(active_unit, skillDefinition,
                BattleProfessionSkillRules.ApplyStartupDiscount(spellSource, skillDefinition, costs));
        int effectiveRange = BattleRangeService.GetEffectiveSkillRange(
            active_unit,
            skillDefinition
        );
        costs = costs with
        {
            StaminaCost = BattleDirectionalPiercingRules.CalculateStaminaCost(
                piercing,
                effectiveRange,
                active_unit.GetAttributeValue(new StringName("strength_modifier"))
            ),
        };
        return BattlePracticeAffixRules.ApplyPracticeCostModifiers(active_unit, skillDefinition,
                BattleProfessionSkillRules.ApplyStartupDiscount(spellSource, skillDefinition, costs));
    }

    private static CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        SkillDefinition skillDefinition,
        int skillLevel,
        int targetSlotCount = 1
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (skillDefinition == null || combatProfile == null)
        {
            return CombatSkillResourceCosts.Zero;
        }
        return BattleTargetSlotCostRules.Resolve(
            combatProfile,
            skillLevel,
            targetSlotCount
        );
    }

    internal string GetTargetSlotCostBlockReason(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        int targetSlotCount
    ) =>
        GetTargetSlotCostBlockReason(
            (BattleUnitReadView)activeUnit,
            skillDefinition,
            targetSlotCount
        );

    internal string GetTargetSlotCostBlockReason(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        int targetSlotCount
    )
    {
        CombatSkillResourceCosts costs = GetEffectiveSkillResourceCosts(
            activeUnit,
            skillDefinition,
            targetSlotCount
        );
        BattleSkillCastBlockReasonKind blockReason = GetResourceCostBlockReason(
            activeUnit,
            costs
        );
        return BattleSkillCastBlockReasonKinds.IsBlocked(blockReason)
            ? FormatSkillCastBlockReason(activeUnit, skillDefinition, blockReason)
            : "";
    }

    private BattleSkillCastBlockReasonKind GetResourceCostBlockReason(
        BattleUnitReadView activeUnit,
        CombatSkillResourceCosts costs
    )
    {
        BattleSkillCastBlockReasonKind lockedResourceBlockReason =
            GetLockedCombatResourceBlockReasonKind(activeUnit, costs);
        if (BattleSkillCastBlockReasonKinds.IsBlocked(lockedResourceBlockReason))
            return lockedResourceBlockReason;
        if (!activeUnit.IsValid)
            return BattleSkillCastBlockReasonKind.InvalidCaster;
        if (activeUnit.CurrentAp < Math.Max(costs.ApCost, 0))
            return BattleSkillCastBlockReasonKind.InsufficientAp;
        if (activeUnit.CurrentMp < Math.Max(costs.MpCost, 0))
            return BattleSkillCastBlockReasonKind.InsufficientMp;
        if (activeUnit.CurrentStamina < Math.Max(costs.StaminaCost, 0))
            return BattleSkillCastBlockReasonKind.InsufficientStamina;
        if (activeUnit.CurrentAura < Math.Max(costs.AuraCost, 0))
            return BattleSkillCastBlockReasonKind.InsufficientAura;
        return BattleSkillCastBlockReasonKind.None;
    }

    private int ResolveSkillRuleLevel(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    )
    {
        if (activeUnit == null || skillDefinition == null)
        {
            return 0;
        }
        return _runtime != null
            ? _runtime.GetUnitSkillLevel(activeUnit, skillDefinition.SkillId)
            : activeUnit.GetKnownSkillLevelTyped(skillDefinition.SkillId);
    }

    private static int ResolveSkillRuleLevel(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition
    )
    {
        return activeUnit.IsValid && skillDefinition != null
            ? activeUnit.GetKnownSkillLevel(skillDefinition.SkillId)
            : 0;
    }

    internal BattleSkillCastBlockReasonKind GetLockedCombatResourceBlockReasonKind(
        BattleUnitState active_unit,
        CombatSkillResourceCosts costs
    )
    {
        if (active_unit == null)
        {
            return BattleSkillCastBlockReasonKind.InvalidCaster;
        }
        if (
            costs.MpCost > 0
            && !HasCombatResourceUnlocked(active_unit, CombatResourceMp)
        )
        {
            return BattleSkillCastBlockReasonKind.MpLocked;
        }
        // Stamina (and HP) are in CombatResourceIds.DefaultUnlocked, so every
        // unit always has them unlocked — no lock check needed for stamina.
        if (
            costs.AuraCost > 0
            && !HasCombatResourceUnlocked(active_unit, CombatResourceAura)
        )
        {
            return BattleSkillCastBlockReasonKind.AuraLocked;
        }
        return BattleSkillCastBlockReasonKind.None;
    }

    internal BattleSkillCastBlockReasonKind GetLockedCombatResourceBlockReasonKind(
        BattleUnitReadView active_unit,
        CombatSkillResourceCosts costs
    )
    {
        if (!active_unit.IsValid)
        {
            return BattleSkillCastBlockReasonKind.InvalidCaster;
        }
        if (
            costs.MpCost > 0
            && !active_unit.HasCombatResourceUnlocked(CombatResourceMp)
        )
        {
            return BattleSkillCastBlockReasonKind.MpLocked;
        }
        if (
            costs.AuraCost > 0
            && !active_unit.HasCombatResourceUnlocked(CombatResourceAura)
        )
        {
            return BattleSkillCastBlockReasonKind.AuraLocked;
        }
        return BattleSkillCastBlockReasonKind.None;
    }

    internal bool _is_identity_granted_skill(SkillDefinition skillDefinition)
    {
        return skillDefinition != null
            && IdentitySkillLearnSources.Contains(skillDefinition.LearnSource);
    }

    internal string _get_skill_display_name(SkillDefinition skillDefinition)
    {
        if (skillDefinition == null)
        {
            return "身份技能";
        }
        string displayName = skillDefinition.DisplayName?.Trim() ?? "";
        if (!string.IsNullOrEmpty(displayName))
        {
            return displayName;
        }
        StringName skillId = skillDefinition.SkillId;
        return skillId != Empty ? skillId.ToString() : "身份技能";
    }

    internal BattleSkillCastBlockReasonKind GetBlackContractPushVariantBlockReason(
        BattleUnitState active_unit,
        CombatCastVariantDefinition castVariant
    )
    {
        if (active_unit == null)
        {
            return BattleSkillCastBlockReasonKind.InvalidCaster;
        }
        if (castVariant == null)
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushVariantMissing;
        }
        StringName optionId = castVariant.VariantId;
        if (
            optionId == BLACK_CONTRACT_PUSH_OPTION_BLOOD
            && active_unit.GetCurrentHp() <= BLACK_CONTRACT_PUSH_HP_COST
        )
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushHpCostUnavailable;
        }
        if (
            optionId == BLACK_CONTRACT_PUSH_OPTION_GUARD
            && !HasStatus(active_unit, STATUS_GUARDING)
        )
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushGuardCostUnavailable;
        }
        if (optionId == BLACK_CONTRACT_PUSH_OPTION_ACTION)
        {
            return BattleSkillCastBlockReasonKind.None;
        }
        if (
            optionId != BLACK_CONTRACT_PUSH_OPTION_BLOOD
            && optionId != BLACK_CONTRACT_PUSH_OPTION_GUARD
        )
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushInvalidVariant;
        }
        return BattleSkillCastBlockReasonKind.None;
    }

    internal BattleSkillCastBlockReasonKind GetBlackContractPushVariantBlockReason(
        BattleUnitReadView active_unit,
        CombatCastVariantDefinition castVariant
    )
    {
        if (!active_unit.IsValid)
        {
            return BattleSkillCastBlockReasonKind.InvalidCaster;
        }
        if (castVariant == null)
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushVariantMissing;
        }
        StringName optionId = castVariant.VariantId;
        if (
            optionId == BLACK_CONTRACT_PUSH_OPTION_BLOOD
            && active_unit.CurrentHp <= BLACK_CONTRACT_PUSH_HP_COST
        )
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushHpCostUnavailable;
        }
        if (
            optionId == BLACK_CONTRACT_PUSH_OPTION_GUARD
            && !active_unit.HasStatusEffect(STATUS_GUARDING)
        )
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushGuardCostUnavailable;
        }
        if (optionId == BLACK_CONTRACT_PUSH_OPTION_ACTION)
        {
            return BattleSkillCastBlockReasonKind.None;
        }
        if (
            optionId != BLACK_CONTRACT_PUSH_OPTION_BLOOD
            && optionId != BLACK_CONTRACT_PUSH_OPTION_GUARD
        )
        {
            return BattleSkillCastBlockReasonKind.BlackContractPushInvalidVariant;
        }
        return BattleSkillCastBlockReasonKind.None;
    }

    internal bool ConsumeBlackContractPushCast(
        BattleUnitState active_unit,
        CombatCastVariantDefinition castVariant,
        BattleEventBatch batch = null
    )
    {
        BattleSkillCastBlockReasonKind blockReason = GetBlackContractPushVariantBlockReason(
            active_unit,
            castVariant
        );
        if (BattleSkillCastBlockReasonKinds.IsBlocked(blockReason))
        {
            AppendLog(
                batch,
                FormatSkillCastBlockReason(active_unit, null, blockReason, castVariant)
            );
            return false;
        }
        if (active_unit == null || castVariant == null)
        {
            return false;
        }
        StringName optionId = castVariant.VariantId;
        if (optionId == BLACK_CONTRACT_PUSH_OPTION_BLOOD)
        {
            active_unit.SetCurrentHp(Math.Max(
                active_unit.GetCurrentHp() - BLACK_CONTRACT_PUSH_HP_COST,
                1
            ));
            AppendLog(
                batch,
                $"{DisplayName(active_unit)} 以血契推进，先失去 {BLACK_CONTRACT_PUSH_HP_COST} 点生命。"
            );
        }
        else if (optionId == BLACK_CONTRACT_PUSH_OPTION_GUARD)
        {
            EraseStatusEffect(active_unit, STATUS_GUARDING);
            AppendLog(batch, $"{DisplayName(active_unit)} 拆解了自己的 Guard，换取这次黑契推进。");
        }
        else if (optionId == BLACK_CONTRACT_PUSH_OPTION_ACTION)
        {
            _runtime.SetRuntimeDebuffStatusEffect(
                active_unit,
                STATUS_STAGGERED,
                DOOM_SHIFT_SELF_DEBUFF_DURATION_TU,
                active_unit.unit_id,
                1
            );
            AppendLog(
                batch,
                $"{DisplayName(active_unit)} 透支了下一回合的行动力，换取这次黑契推进。"
            );
        }
        _runtime.AppendChangedUnitId(batch, active_unit.unit_id);
        return true;
    }

    internal static IReadOnlyList<StringName> NormalizeAppliedStatusIds(GArray statusEffectIds)
    {
        var normalized = new List<StringName>();
        if (statusEffectIds == null)
            return normalized;
        var seenStatusIds = new HashSet<StringName>();
        foreach (Variant statusIdValue in statusEffectIds)
        {
            StringName statusId = ProgressionDataUtils.to_string_name(statusIdValue);
            if (statusId == "" || !seenStatusIds.Add(statusId))
                continue;
            normalized.Add(statusId);
        }
        return normalized;
    }

    internal static IReadOnlyList<StringName> NormalizeAppliedStatusIds(
        IEnumerable<StringName> statusEffectIds
    )
    {
        var normalized = new List<StringName>();
        if (statusEffectIds == null)
            return normalized;
        var seenStatusIds = new HashSet<StringName>();
        foreach (StringName statusIdValue in statusEffectIds)
        {
            StringName statusId = ProgressionDataUtils.to_string_name(statusIdValue);
            if (statusId == "" || !seenStatusIds.Add(statusId))
                continue;
            normalized.Add(statusId);
        }
        return normalized;
    }

    internal void InitializeAppliedStatusTimelineTicks(
        BattleUnitState target_unit,
        GArray status_effect_ids
    )
    {
        InitializeAppliedStatusTimelineTicks(
            target_unit,
            NormalizeAppliedStatusIds(status_effect_ids)
        );
    }

    internal void InitializeAppliedStatusTimelineTicks(
        BattleUnitState target_unit,
        IReadOnlyList<StringName> status_effect_ids
    )
    {
        if (target_unit == null || status_effect_ids == null || status_effect_ids.Count == 0)
            return;
        int currentTu = _runtime?.GetState()?.timeline?.current_tu ?? 0;
        var seenStatusIds = new HashSet<StringName>();
        foreach (StringName rawStatusId in status_effect_ids)
        {
            StringName statusId = ProgressionDataUtils.to_string_name(rawStatusId);
            if (statusId == "" || !seenStatusIds.Add(statusId))
                continue;
            BattleStatusEffectState statusEntry = target_unit.GetStatusEffect(statusId);
            if (statusEntry == null)
                continue;
            if (statusEntry.HasSourceContributionsTyped())
            {
                bool contributionChanged = false;
                foreach (
                    BattleStatusSourceContributionState contribution
                    in statusEntry.GetSourceContributionsTyped()
                )
                {
                    if (contribution.TickIntervalTu <= 0)
                        continue;
                    if (contribution.NextTickAtTu <= 0)
                    {
                        contribution.NextTickAtTu = currentTu + contribution.TickIntervalTu;
                        contributionChanged = true;
                    }
                }
                if (contributionChanged)
                {
                    statusEntry.RebuildSourceContributionAggregateTyped();
                    target_unit.SetStatusEffect(statusEntry);
                }
                continue;
            }
            if (statusEntry.tick_interval_tu <= 0)
                continue;
            if (statusEntry.next_tick_at_tu <= 0)
            {
                statusEntry.next_tick_at_tu = currentTu + statusEntry.tick_interval_tu;
                target_unit.SetStatusEffect(statusEntry);
            }
        }
        TerminateHardControlMaintainedStatuses(target_unit, null);
    }

    internal void EnsureUnitTurnAnchor(BattleUnitState unit_state)
    {
        if (unit_state == null)
            return;

        unit_state.EnsureCooldownAnchorTyped(
            _runtime?.GetState()?.timeline?.current_tu ?? 0
        );
    }

    internal bool ConsumeTurnCooldownDelta(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return false;
        }
        int currentTu = _runtime?.GetState()?.timeline?.current_tu ?? 0;
        BattleUnitCooldownAdvanceResult advanceResult =
            unit_state.AdvanceCooldownClockToTyped(
                currentTu,
                BattleTimeRules.TuGranularity
            );
        if (advanceResult.ElapsedTu <= 0)
        {
            return false;
        }
        if (advanceResult.InvalidGranularity)
        {
            GameLog.Error(
                $"Cooldown delta must use {BattleTimeRules.TuGranularity} TU steps, got {advanceResult.ElapsedTu}.",
                "battle.skill.invalid_cooldown_delta",
                "battle"
            );
            return false;
        }
        return advanceResult.CooldownMapChanged;
    }

    internal void AdvanceUnitTurnTimers(BattleUnitState unit_state, BattleEventBatch batch)
    {
        if (unit_state == null)
        {
            return;
        }
        bool changed = ConsumeTurnCooldownDelta(unit_state);
        int previousStatusCount = unit_state.GetSortedStatusEffectIdsTyped().Count;
        unit_state.GetStatusEffectsTyped();
        if (unit_state.GetSortedStatusEffectIdsTyped().Count != previousStatusCount)
        {
            changed = true;
        }
        if (changed)
        {
            _runtime.AppendChangedUnitId(
                batch,
                unit_state.unit_id
            );
        }
    }

    internal BattleStatusTickResult ApplyTurnStartStatusesResult(
        BattleUnitState unit_state,
        BattleEventBatch batch
    )
    {
        if (unit_state == null)
        {
            return BattleStatusTickResult.Empty();
        }
        BattleStatusTickResult confusionDamage =
            ApplyForcedWeaponConfusionActivationDamage(unit_state, batch);
        if (!unit_state.IsAlive())
            return confusionDamage;
        bool changed =
            _runtime?.ExpireSpellReactionStatusesAtTurnStart(
                unit_state,
                batch
            ) == true;
        changed |= TerminateHardControlMaintainedStatuses(unit_state, batch);
        var penaltyByGroup = new Dictionary<StringName, int>();
        var labelByGroup = new Dictionary<StringName, string>();
        var consumeStatusIds = new List<StringName>();
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            int apPenalty = BattleStatusSemanticTable.GetTurnStartApPenalty(statusEntry);
            if (BattleStatusSemanticTable.ShouldSetApToZeroAtTurnStart(statusEntry))
            {
                apPenalty = Math.Max(apPenalty, Math.Max(unit_state.GetCurrentAp(), 1));
            }
            if (apPenalty <= 0)
            {
                continue;
            }
            StringName penaltyGroup =
                BattleStatusSemanticTable.GetTurnStartApPenaltyGroup(statusEntry);
            if (penaltyGroup == Empty)
            {
                penaltyGroup = statusEntry.status_id;
            }
            if (
                !penaltyByGroup.TryGetValue(penaltyGroup, out int previousPenalty)
                || apPenalty > previousPenalty
            )
            {
                penaltyByGroup[penaltyGroup] = apPenalty;
                labelByGroup[penaltyGroup] =
                    BattleStatusSemanticTable.GetTurnStartApPenaltyDisplayLabel(
                        statusEntry
                    );
            }
            if (
                BattleStatusSemanticTable.ShouldConsumeAfterTurnStartApPenalty(
                    statusEntry
                )
            )
            {
                consumeStatusIds.Add(statusEntry.status_id);
            }
        }
        var sortedGroupIds = new List<StringName>(penaltyByGroup.Keys);
        sortedGroupIds.Sort(
            (left, right) => StringComparer.Ordinal.Compare(left.ToString(), right.ToString())
        );
        foreach (StringName groupId in sortedGroupIds)
        {
            int groupPenalty = penaltyByGroup[groupId];
            if (groupPenalty <= 0)
            {
                continue;
            }
            int previousAp = unit_state.GetCurrentAp();
            unit_state.SetCurrentAp(previousAp - groupPenalty);
            int consumedAp = previousAp - unit_state.GetCurrentAp();
            if (consumedAp > 0)
            {
                changed = true;
                AppendLog(
                    batch,
                    $"{DisplayName(unit_state)} 受到{labelByGroup.GetValueOrDefault(groupId, "状态")}影响，本回合少 {consumedAp} 点 AP。"
                );
            }
        }
        foreach (StringName statusId in consumeStatusIds)
        {
            if (HasStatus(unit_state, statusId))
            {
                EraseStatusEffect(unit_state, statusId);
                changed = true;
            }
        }
        if (changed)
        {
            _runtime.AppendChangedUnitId(
                batch,
                unit_state.unit_id
            );
        }
        return new BattleStatusTickResult(
            changed || confusionDamage.Changed,
            confusionDamage.DefeatSourceUnitId
        );
    }

    internal BattleStatusTickResult ApplyUnitStatusPeriodicTicksResult(
        BattleUnitState unit_state,
        int elapsed_tu,
        BattleEventBatch batch
    )
    {
        BattleTimelineState timeline = _runtime?.GetState()?.timeline;
        if (timeline == null || unit_state == null || elapsed_tu <= 0)
        {
            return BattleStatusTickResult.Empty();
        }
        bool changed = false;
        StringName defeatSourceUnitId = Empty;
        int currentTu = timeline.current_tu;
        int previousTu = Math.Max(currentTu - elapsed_tu, 0);
        changed |= TerminateHardControlMaintainedStatuses(unit_state, batch);
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            if (!unit_state.IsAlive())
            {
                break;
            }
            if (statusEntry.PeriodicHealing.HasValue)
            {
                int previousTick = statusEntry.next_tick_at_tu;
                int healed = BattlePeriodicHealingRules.Tick(unit_state, statusEntry, previousTu, currentTu);
                changed |= healed > 0 || previousTick != statusEntry.next_tick_at_tu;
                if (healed > 0)
                    AppendLog(batch, $"{DisplayName(unit_state)} 恢复 {healed} 点生命。");
                continue;
            }
            if (statusEntry.HasSourceContributionsTyped())
            {
                BattleStatusTickResult contributionTickResult =
                    ApplySourceContributionPeriodicTicksResult(
                        unit_state,
                        statusEntry,
                        previousTu,
                        currentTu,
                        batch
                    );
                changed |= contributionTickResult.Changed;
                if (contributionTickResult.DefeatSourceUnitId != Empty)
                    defeatSourceUnitId = contributionTickResult.DefeatSourceUnitId;
                continue;
            }
            bool hasUpkeep =
                statusEntry.upkeep_resource != ""
                && statusEntry.upkeep_interval_tu > 0
                && statusEntry.upkeep_base_cost > 0;
            bool typedDamage = DamageTagContentRules.ToDamageTagKind(statusEntry.damage_tag) != DamageTagKind.Unknown;
            // Untagged upkeep keeps its established semantics. Typed damage only rolls
            // when its due tick survives the configured escape check.
            int tickDamage = typedDamage ? 0 : BattleStatusSemanticTable.RollTimelineTickDamage(
                statusEntry,
                RollStatusTimelineDamageDie
            );
            if (!hasUpkeep && (typedDamage
                ? BattleStatusSemanticTable.GetTimelineTickDamage(statusEntry) <= 0 : tickDamage <= 0))
            {
                continue;
            }
            if (statusEntry.next_tick_at_tu <= previousTu)
            {
                statusEntry.next_tick_at_tu = previousTu + statusEntry.tick_interval_tu;
                changed = true;
            }
            int tickLimitTu = currentTu;
            if (statusEntry.HasDuration())
            {
                tickLimitTu = Math.Min(
                    tickLimitTu,
                    previousTu + statusEntry.duration
                );
            }
            while (
                unit_state.IsAlive()
                && statusEntry.next_tick_at_tu > 0
                && statusEntry.next_tick_at_tu <= tickLimitTu
            )
            {
                if (statusEntry.self_save_before_timeline_tick && statusEntry.self_save_dc > 0)
                {
                    BattleSaveResult escapeSave = _resolve_status_self_save_result(
                        unit_state,
                        statusEntry,
                        statusEntry.self_save_ability,
                        statusEntry.self_save_tag
                    );
                    if (escapeSave.Success)
                    {
                        unit_state.EraseStatusEffect(statusEntry.status_id);
                        AppendLog(
                            batch,
                            $"{DisplayName(unit_state)} 挣脱了{BattleStatusSemanticTable.GetDisplayLabel(statusEntry)}。"
                        );
                        changed = true;
                        break;
                    }
                }
                if (hasUpkeep)
                {
                    int upkeepCost = ResolveMaintainedStatusUpkeepCost(statusEntry);
                    CombatResourceKind resourceKind = CombatResourceKindUtils.FromStringName(
                        statusEntry.upkeep_resource
                    );
                    int currentResource = GetUnitResource(unit_state, resourceKind);
                    if (
                        resourceKind == CombatResourceKind.None
                        || currentResource < upkeepCost
                    )
                    {
                        TerminateMaintainedStatus(
                            unit_state,
                            statusEntry,
                            batch,
                            "维持资源不足"
                        );
                        changed = true;
                        break;
                    }
                    SetUnitResource(unit_state, resourceKind, currentResource - upkeepCost);
                    statusEntry.upkeep_elapsed_tu = SaturatingAdd(
                        statusEntry.upkeep_elapsed_tu,
                        statusEntry.upkeep_interval_tu
                    );
                    changed = true;
                }
                int previousHp = unit_state.GetCurrentHp();
                int previousShield = unit_state.GetShieldStateTyped().CurrentHp;
                int previousTemporaryHp = unit_state.GetTemporaryHitPointStateRawTyped().Remaining;
                if (typedDamage)
                {
                    tickDamage = BattleStatusSemanticTable.RollTimelineTickDamage(statusEntry, RollStatusTimelineDamageDie);
                    tickDamage = BattleStatusSourceContributionState.ApplySpellDamageBonus(
                        tickDamage, statusEntry.timeline_spell_damage_percent_bonus);
                    BattleUnitState tickSource = null;
                    _runtime?.GetState()?.TryGetUnitTyped(statusEntry.source_unit_id, out tickSource);
                    if (tickDamage > 0)
                        _runtime?.GetDamageResolver()?.ApplyFrozenStatusSpellDamageToTargetTyped(
                            unit_state, tickDamage, statusEntry.damage_tag, statusEntry.timeline_ignore_half_resistance,
                            tickSource, _runtime?.GetState(), statusEntry.timeline_equipment_generated
                                ? BattleDamageOriginKind.EquipmentDirectReaction : BattleDamageOriginKind.TimelineUpkeep);
                }
                else if (tickDamage > 0)
                    unit_state.ApplyHpDamage(tickDamage);
                statusEntry.next_tick_at_tu += statusEntry.tick_interval_tu;
                changed |= unit_state.GetCurrentHp() != previousHp
                    || unit_state.GetShieldStateTyped().CurrentHp != previousShield
                    || unit_state.GetTemporaryHitPointStateRawTyped().Remaining != previousTemporaryHp;
                if (tickDamage > 0 && unit_state.GetCurrentHp() < previousHp)
                {
                    changed = true;
                    AppendLog(
                        batch,
                        $"{DisplayName(unit_state)} 受到 {BattleStatusSemanticTable.GetDisplayLabel(statusEntry)} 持续影响，损失 {previousHp - unit_state.GetCurrentHp()} 点生命。"
                    );
                    if (
                        !unit_state.IsAlive()
                        && statusEntry.source_unit_id != Empty
                    )
                    {
                        defeatSourceUnitId = statusEntry.source_unit_id;
                    }
                }
            }
            if (
                unit_state.IsAlive()
                && unit_state.HasStatusEffect(statusEntry.status_id)
            )
            {
                unit_state.SetStatusEffect(statusEntry);
            }
        }
        return new BattleStatusTickResult(changed, defeatSourceUnitId);
    }

    private BattleStatusTickResult ApplySourceContributionPeriodicTicksResult(
        BattleUnitState targetUnit,
        BattleStatusEffectState statusEntry,
        int previousTu,
        int currentTu,
        BattleEventBatch batch
    )
    {
        if (
            targetUnit == null
            || statusEntry?.HasSourceContributionsTyped() != true
            || currentTu <= previousTu
        )
        {
            return BattleStatusTickResult.Empty();
        }
        bool changed = false;
        StringName defeatSourceUnitId = Empty;
        BattleState state = _runtime?.GetState();
        BattleDamageResolver damageResolver = _runtime?.GetDamageResolver();
        foreach (
            BattleStatusSourceContributionState contribution
            in statusEntry.GetSourceContributionsTyped()
        )
        {
            if (!targetUnit.IsAlive() || contribution.TickIntervalTu <= 0)
                break;
            if (contribution.NextTickAtTu <= previousTu)
            {
                contribution.NextTickAtTu = previousTu + contribution.TickIntervalTu;
                changed = true;
            }
            int tickLimitTu = currentTu;
            if (contribution.DurationTu >= 0)
                tickLimitTu = Math.Min(tickLimitTu, previousTu + contribution.DurationTu);
            while (
                targetUnit.IsAlive()
                && contribution.NextTickAtTu > 0
                && contribution.NextTickAtTu <= tickLimitTu
            )
            {
                if (statusEntry.self_save_before_timeline_tick && statusEntry.self_save_dc > 0)
                {
                    BattleSaveResult escapeSave = _resolve_status_self_save_result(
                        targetUnit,
                        statusEntry,
                        statusEntry.self_save_ability,
                        statusEntry.self_save_tag
                    );
                    if (escapeSave.Success)
                    {
                        targetUnit.EraseStatusEffect(statusEntry.status_id);
                        AppendLog(
                            batch,
                            $"{DisplayName(targetUnit)} 挣脱了{BattleStatusSemanticTable.GetDisplayLabel(statusEntry)}。"
                        );
                        return new BattleStatusTickResult(true, defeatSourceUnitId);
                    }
                }
                int rawTickDamage =
                    BattleStatusSemanticTable.RollSourceContributionTimelineTickDamage(
                        contribution,
                        RollStatusTimelineDamageDie
                    );
                rawTickDamage = contribution.ApplySpellDamageBonus(rawTickDamage);
                int previousHp = targetUnit.GetCurrentHp();
                int previousShieldHp = targetUnit.GetShieldStateTyped().CurrentHp;
                BattleUnitState sourceUnit = null;
                if (
                    state != null
                    && contribution.Identity.SourceUnitId != Empty
                )
                {
                    state.TryGetUnitTyped(
                        contribution.Identity.SourceUnitId,
                        out sourceUnit
                    );
                }
                if (rawTickDamage > 0 && damageResolver != null)
                {
                    if (
                        DamageTagContentRules.ToDamageTagKind(contribution.DamageTag)
                        != DamageTagKind.Unknown
                    )
                    {
                        damageResolver.ApplyFrozenStatusSpellDamageToTargetTyped(
                            targetUnit,
                            rawTickDamage,
                            contribution.DamageTag,
                            contribution.SpellIgnoreHalfResistance,
                            sourceUnit,
                            state,
                            BattleDamageOriginKind.TimelineUpkeep
                        );
                    }
                    else
                    {
                        damageResolver.ApplyDirectDamageToTargetTyped(
                            targetUnit,
                            rawTickDamage,
                            sourceUnit,
                            state,
                            BattleDamageOriginKind.TimelineUpkeep
                        );
                    }
                }
                else if (rawTickDamage > 0)
                {
                    targetUnit.ApplyHpDamage(rawTickDamage);
                }
                contribution.NextTickAtTu += contribution.TickIntervalTu;
                int hpLoss = Math.Max(previousHp - targetUnit.GetCurrentHp(), 0);
                int shieldLoss = Math.Max(
                    previousShieldHp - targetUnit.GetShieldStateTyped().CurrentHp,
                    0
                );
                if (hpLoss > 0 || shieldLoss > 0)
                {
                    changed = true;
                    string sourceLabel = sourceUnit?.display_name;
                    if (string.IsNullOrWhiteSpace(sourceLabel))
                        sourceLabel = "独立来源";
                    AppendLog(
                        batch,
                        $"{DisplayName(targetUnit)} 受到 {sourceLabel} 的 {BattleStatusSemanticTable.GetDisplayLabel(statusEntry)} 持续影响，损失 {hpLoss} 点生命{(shieldLoss > 0 ? $"、{shieldLoss} 点护盾" : "")}。"
                    );
                    if (!targetUnit.IsAlive())
                        defeatSourceUnitId = contribution.Identity.SourceUnitId;
                }
            }
        }
        statusEntry.RebuildSourceContributionAggregateTyped();
        if (targetUnit.IsAlive() && targetUnit.HasStatusEffect(statusEntry.status_id))
            targetUnit.SetStatusEffect(statusEntry);
        return new BattleStatusTickResult(changed, defeatSourceUnitId);
    }

    private bool TerminateHardControlMaintainedStatuses(
        BattleUnitState unitState,
        BattleEventBatch batch
    )
    {
        if (unitState == null || !BattleStatusSemanticTable.IsHardControlled(unitState))
            return false;
        bool changed = false;
        foreach (BattleStatusEffectState status in unitState.GetStatusEffectsTyped())
        {
            if (!status.break_on_hard_control)
                continue;
            changed |= TerminateMaintainedStatus(unitState, status, batch, "受到硬控");
        }
        return changed;
    }

    private bool TerminateMaintainedStatus(
        BattleUnitState unitState,
        BattleStatusEffectState maintainedStatus,
        BattleEventBatch batch,
        string reason
    )
    {
        if (
            unitState == null
            || maintainedStatus == null
            || !unitState.HasStatusEffect(maintainedStatus.status_id)
        )
        {
            return false;
        }
        unitState.EraseStatusEffect(maintainedStatus.status_id);
        if (maintainedStatus.termination_status_id != "")
        {
            BattleStatusEffectState penaltyStatus = new()
            {
                status_id = maintainedStatus.termination_status_id,
                source_unit_id = unitState.unit_id,
                source_skill_id = maintainedStatus.source_skill_id,
                power = 1,
                stacks = 1,
                duration = Math.Max(maintainedStatus.termination_status_duration_tu, 1),
                display_label = "节奏崩解",
                attack_roll_penalty = Math.Max(
                    maintainedStatus.termination_attack_roll_penalty,
                    0
                ),
                counts_as_debuff_override = true,
                counts_as_debuff = true,
                stack_behavior = "refresh",
                stack_limit = 1,
            };
            unitState.SetStatusEffect(penaltyStatus);
        }
        if (
            maintainedStatus.source_skill_id != ""
            && maintainedStatus.termination_cooldown_tu > 0
        )
        {
            unitState.SetCooldownTyped(
                maintainedStatus.source_skill_id,
                maintainedStatus.termination_cooldown_tu
            );
        }
        AppendLog(
            batch,
            $"{DisplayName(unitState)} 因{reason}终止了{BattleStatusSemanticTable.GetDisplayLabel(maintainedStatus)}。"
        );
        return true;
    }

    private static int ResolveMaintainedStatusUpkeepCost(
        BattleStatusEffectState status
    )
    {
        int interval = Math.Max(
            status.upkeep_interval_tu,
            BattleTimeRules.TuGranularity
        );
        int nextElapsedTu = SaturatingAdd(status.upkeep_elapsed_tu, interval);
        int escalationInterval = Math.Max(
            status.upkeep_escalation_interval_tu,
            interval
        );
        int tier = Math.Max(nextElapsedTu - 1, 0) / escalationInterval;
        int cost = Math.Max(status.upkeep_base_cost, 0);
        int multiplier = Math.Max(status.upkeep_cost_multiplier, 1);
        for (int index = 0; index < tier; index++)
        {
            if (cost > int.MaxValue / multiplier)
                return int.MaxValue;
            cost *= multiplier;
        }
        return cost;
    }

    private static int GetUnitResource(
        BattleUnitState unitState,
        CombatResourceKind resourceKind
    ) =>
        resourceKind switch
        {
            CombatResourceKind.Ap => unitState.GetCurrentAp(),
            CombatResourceKind.Aura => unitState.GetCurrentAura(),
            CombatResourceKind.Mp => unitState.GetCurrentMp(),
            CombatResourceKind.Stamina => unitState.GetCurrentStamina(),
            _ => 0,
        };

    private static void SetUnitResource(
        BattleUnitState unitState,
        CombatResourceKind resourceKind,
        int value
    )
    {
        switch (resourceKind)
        {
            case CombatResourceKind.Ap:
                unitState.SetCurrentAp(value);
                break;
            case CombatResourceKind.Aura:
                unitState.SetCurrentAura(value);
                break;
            case CombatResourceKind.Mp:
                unitState.SetCurrentMp(value);
                break;
            case CombatResourceKind.Stamina:
                unitState.SetCurrentStamina(value);
                break;
        }
    }

    private static int SaturatingAdd(int left, int right)
    {
        if (right > 0 && left > int.MaxValue - right)
            return int.MaxValue;
        return left + right;
    }

    private int RollStatusTimelineDamageDie(int diceSides)
    {
        BattleDamageResolver damageResolver = _runtime?.GetDamageResolver();
        if (damageResolver != null)
            return damageResolver._roll_damage_die(diceSides);
        return TrueRandomSeedService.RandiRange(1, Math.Max(diceSides, 1));
    }

    internal bool AdvanceUnitStatusDurations(
        BattleUnitState unit_state,
        int elapsed_tu,
        BattleEventBatch batch = null
    )
    {
        bool changed = unit_state?.ExpireTemporaryHitPointsTyped(
            _runtime?.GetState()?.timeline?.current_tu ?? 0
        ) == true;
        if (changed)
            _runtime?.AppendChangedUnitId(batch, unit_state.unit_id);
        changed |= BattleStatusDurationRules.Advance(
            unit_state,
            elapsed_tu,
            batch,
            _runtime != null ? this : null
        );
        if (_runtime?.GetState()?.timeline is BattleTimelineState timeline)
            changed |= BattlePeriodicHealingSuppressionRules.AdvanceAbsoluteClock(unit_state, timeline.current_tu);
        return changed;
    }

    internal bool CompleteDueStatusHealing(
        BattleUnitState unitState,
        BattleEventBatch batch
    )
    {
        IBattleSkillTurnRuntimePort runtime = _runtime;
        BattleStatusCompletionHealingService completionService =
            runtime?.GetStatusCompletionHealingService();
        int currentTu = runtime?.GetState()?.timeline?.current_tu ?? -1;
        if (unitState == null || completionService == null || currentTu < 0)
            return false;

        bool changed = false;
        foreach (BattleStatusEffectState status in unitState.GetStatusEffectsTyped())
        {
            BattleStatusCompletionHealingResult result =
                completionService.CompleteIfDue(unitState, status, currentTu, batch);
            changed |= result.Completed;
        }
        return changed;
    }

    bool IBattleStatusDurationRuntimeHooks.AdvanceTargetMarkDurations(
        BattleUnitState unit,
        int elapsedTu,
        BattleEventBatch batch
    ) =>
        _runtime
            ?.GetEquipmentAbilityRuntimeService()
            ?.AdvanceTargetMarkDurations(unit, elapsedTu, batch) == true;

    void IBattleStatusDurationRuntimeHooks.ResolveTargetMarkExpired(
        BattleUnitState unit,
        BattleStatusEffectState expiredStatus,
        BattleEventBatch batch
    ) =>
        _runtime
            ?.GetEquipmentAbilityRuntimeService()
            ?.ResolveTargetMarkExpired(unit, expiredStatus, batch);

    bool IBattleStatusDurationRuntimeHooks.TryRestoreBodySizeCategory(
        BattleUnitState unit_state,
        StringName previousCategory,
        BattleEventBatch batch
    )
    {
        List<Vector2I> previousCoords = new(
            unit_state.GetOccupiedCoordsReadViewTyped()
        );
        StringName currentCategory = unit_state.GetBodySizeCategory();
        IBattleSkillTurnRuntimePort runtime = _runtime;
        BattleGridService gridService = runtime?.GetGridService();
        BattleState state = runtime?.GetState();
        if (gridService != null && state != null)
        {
            gridService.ClearUnitOccupancy(state, unit_state);
        }
        unit_state.SetBodySizeCategory(previousCategory);
        if (gridService != null && state != null)
        {
            if (
                !gridService.CanPlaceUnit(
                    state,
                    unit_state,
                    unit_state.GetAnchorCoord(),
                    true
                )
            )
            {
                unit_state.SetBodySizeCategory(currentCategory);
                gridService.SetOccupantsTyped(state, previousCoords, unit_state.unit_id);
                return false;
            }
            gridService.SetOccupantsTyped(
                state,
                unit_state.GetOccupiedCoordsReadViewTyped(),
                unit_state.unit_id
            );
        }
        if (runtime != null && batch != null)
        {
            runtime.AppendChangedCoords(batch, previousCoords);
            runtime.AppendChangedUnitCoords(batch, unit_state);
            runtime.AppendChangedUnitId(batch, unit_state.unit_id);
        }
        return true;
    }

    internal int GetEffectiveSkillRange(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition
    ) =>
        BattleRangeService.GetEffectiveSkillRange(
            active_unit,
            skillDefinition
        );

    internal int GetEffectiveSkillRange(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition
    ) =>
        BattleRangeService.GetEffectiveSkillRange(
            active_unit,
            skillDefinition
        );

    internal int ResolveBaseSkillRange(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition
    ) =>
        BattleRangeService.ResolveBaseSkillRange(
            active_unit,
            skillDefinition
        );

    internal bool IsWeaponRangeSkill(SkillDefinition skillDefinition) =>
        BattleRangeService.IsWeaponRangeSkill(skillDefinition);

    internal int GetWeaponAttackRange(BattleUnitState active_unit) =>
        BattleRangeService.GetWeaponAttackRange(active_unit);

    internal bool SkillHasTag(SkillDefinition skillDefinition, StringName expected_tag)
    {
        if (skillDefinition == null || expected_tag == Empty)
        {
            return false;
        }
        return skillDefinition.HasTag(expected_tag);
    }

    internal bool IsMovementBlocked(BattleUnitState unit_state)
        => BattleMovementLegalityRules.IsMovementBlocked(unit_state);

    private static bool IsMovementBlockedForSkill(BattleUnitReadView unitView)
    {
        return unitView.HasStatusEffect(STATUS_PINNED)
            || unitView.HasStatusEffect(STATUS_ROOTED)
            || unitView.HasStatusEffect(STATUS_TENDON_CUT)
            || unitView.HasStatusEffect(STATUS_PETRIFIED)
            || unitView.HasStatusEffect(STATUS_PARALYZED)
            || unitView.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS);
    }

    private static bool HasSourceRetreatEffect(
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition
            in skillDefinition?.CombatProfile?.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition?.EffectKind != BattleEffectKind.SourceRetreat
                || skillLevel < Math.Max(effectDefinition.MinSkillLevel, 0)
                || (
                    effectDefinition.MaxSkillLevel >= 0
                    && skillLevel > effectDefinition.MaxSkillLevel
                )
            )
            {
                continue;
            }
            return true;
        }
        return false;
    }

    // 静滞冻结：冷却 anchor 跟随战场时间前移（静滞时段不计入冷却消耗，
    // 静滞前已流逝的时间保留待解除后惰性消费），其他状态 duration 不推进，
    // 只有 time_stasis 自身按战场时间减少；自然到期添加 time_reverberation。
    internal bool AdvanceTimeStasisFrozenTimers(
        BattleUnitState unit_state,
        int elapsed_tu,
        BattleEventBatch batch = null
    )
    {
        if (unit_state == null || elapsed_tu <= 0)
        {
            return false;
        }
        int currentTu = _runtime?.GetState()?.timeline?.current_tu ?? 0;
        unit_state.AdvanceCooldownAnchorForStasisTyped(elapsed_tu, currentTu);
        bool reactionAnchorChanged =
            unit_state.AdvanceFrozenReactionAnchorTyped(
                elapsed_tu
            );
        BattleStatusEffectState stasisEntry = GetStatusEffect(
            unit_state,
            BattleStatusSemanticTable.STATUS_TIME_STASIS
        );
        if (stasisEntry == null)
        {
            return reactionAnchorChanged;
        }
        bool healingTimerChanged = BattleEquipmentHealingRuntime.AdvanceFrozenStationaryTimers(unit_state, elapsed_tu);
        foreach (var status in unit_state.GetStatusEffectsTyped())
            healingTimerChanged |= BattlePeriodicHealingRules.AdvanceFrozenTimer(status, elapsed_tu);
        // Silver-wound contributions explicitly use battle-time deadlines, unlike
        // the personal periodic-heal clocks that are frozen above.
        healingTimerChanged |= BattlePeriodicHealingSuppressionRules.AdvanceAbsoluteClock(unit_state, currentTu);
        BattleStatusDurationAdvanceResult durationResult =
            BattleStatusSemanticTable.AdvanceTimelineDurationResult(stasisEntry, elapsed_tu);
        if (durationResult.Expired)
        {
            EraseStatusEffect(unit_state, BattleStatusSemanticTable.STATUS_TIME_STASIS);
            BattleTemporalStatusService.HandleTemporalStatusRemoved(
                unit_state,
                BattleStatusSemanticTable.STATUS_TIME_STASIS,
                TemporalStatusReleaseKind.NaturalExpire
            );
            AppendLog(batch, $"{DisplayName(unit_state)} 的时间静滞消散，残留时间余波。");
            return true;
        }
        if (durationResult.Changed)
        {
            unit_state.SetStatusEffect(stasisEntry);
            return true;
        }
        return reactionAnchorChanged || healingTimerChanged;
    }

    internal bool HasUnitStatus(BattleUnitState unit_state, StringName status_id)
    {
        return unit_state != null
            && status_id != Empty
            && HasStatus(unit_state, status_id);
    }

    internal GDictionary _resolve_status_self_save(
        BattleUnitState unit_state,
        BattleStatusEffectState status_entry,
        StringName fallback_ability,
        StringName fallback_tag
    )
    {
        return BattleSaveResultProjection.Project(
            _resolve_status_self_save_result(
                unit_state,
                status_entry,
                fallback_ability,
                fallback_tag
            )
        );
    }

    internal BattleSaveResult _resolve_status_self_save_result(
        BattleUnitState unit_state,
        BattleStatusEffectState status_entry,
        StringName fallback_ability,
        StringName fallback_tag
    )
    {
        CombatEffectDefinition effect = BattleRuntimeEffectDefinitions.StaticSave(
            Math.Max(status_entry?.self_save_dc ?? 16, 1),
            status_entry != null && status_entry.self_save_ability != Empty
                ? status_entry.self_save_ability
                : fallback_ability,
            status_entry != null && status_entry.self_save_tag != Empty
                ? status_entry.self_save_tag
                : fallback_tag,
            StatusEffectType
        );
        BattleSaveContext context = BattleSaveContext.Empty;
        if (status_entry?.self_save_roll_override is int selfSaveRollOverride)
        {
            context = BattleSaveContext.WithSaveRollOverride(selfSaveRollOverride);
        }
        BattleUnitState sourceUnit = null;
        if (
            _runtime != null
            && _runtime.GetState() != null
            && status_entry != null
            && status_entry.source_unit_id != Empty
        )
        {
            _runtime.GetState().TryGetUnitTyped(status_entry.source_unit_id, out sourceUnit);
        }
        context = _runtime
            ?.GetDamageResolver()
            ?.AttachEquipmentSaveModifierPorts(
                context,
                _runtime.GetState(),
                isPreview: false
            ) ?? context;
        return BattleSaveResolver.ResolveSaveResult(
            sourceUnit,
            unit_state,
            effect,
            context
        );
    }

    internal BattleUnitState _find_madness_unit_target(
        BattleUnitState unit_state,
        SkillDefinition skillDefinition
    )
    {
        BattleState state = _runtime?.GetState();
        if (_runtime == null || state == null || unit_state == null)
        {
            return null;
        }
        BattleUnitState bestUnit = null;
        int bestDistance = 999999;
        int effectiveRange = BattleRangeService.GetEffectiveSkillRange(
            unit_state,
            skillDefinition
        );
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
        {
            if (
                candidate == null
                || !candidate.IsAlive()
                || candidate.unit_id == unit_state.unit_id
            )
            {
                continue;
            }
            int distance = _runtime.GetGridService().GetDistanceBetweenUnits(
                unit_state,
                candidate
            );
            if (distance > effectiveRange)
            {
                continue;
            }
            if (bestUnit == null || distance < bestDistance)
            {
                bestUnit = candidate;
                bestDistance = distance;
            }
        }
        return bestUnit;
    }

    internal void _append_changed_unit(BattleEventBatch batch, BattleUnitState unit_state)
    {
        if (_runtime == null || batch == null || unit_state == null)
        {
            return;
        }
        _runtime.AppendChangedUnitId(batch, unit_state.unit_id);
        _runtime.AppendChangedUnitCoords(batch, unit_state);
    }

    internal void _append_log(BattleEventBatch batch, string line)
    {
        AppendLog(batch, line);
    }

    internal void ConsumeStatusIfPresent(
        BattleUnitState unit_state,
        StringName status_id,
        BattleEventBatch batch = null
    )
    {
        if (unit_state == null || status_id == Empty || !HasStatus(unit_state, status_id))
        {
            return;
        }
        EraseStatusEffect(unit_state, status_id);
        if (batch != null)
        {
            _runtime.AppendChangedUnitId(
                batch,
                unit_state.unit_id
            );
        }
    }

    internal bool IsMainSkillLockedByStatus(
        BattleUnitState active_unit,
        SkillDefinition skillDefinition
    )
    {
        if (active_unit == null || skillDefinition == null)
        {
            return false;
        }
        if (
            !active_unit.TryGetFirstKnownActiveSkillIdTyped(
                out StringName firstKnownActiveSkillId
            )
            || firstKnownActiveSkillId != skillDefinition.SkillId
        )
        {
            return false;
        }
        int requiredDebuffCount = GetMainSkillLockOtherDebuffCount(active_unit);
        if (requiredDebuffCount <= 0)
        {
            return false;
        }
        return CountDebuffStatuses(active_unit) >= requiredDebuffCount;
    }

    internal bool IsMainSkillLockedByStatus(
        BattleUnitReadView active_unit,
        SkillDefinition skillDefinition
    )
    {
        if (!active_unit.IsValid || skillDefinition == null)
        {
            return false;
        }
        if (active_unit.FirstKnownActiveSkillId == "")
        {
            return false;
        }
        if (active_unit.FirstKnownActiveSkillId != skillDefinition.SkillId)
        {
            return false;
        }
        int requiredDebuffCount = GetMainSkillLockOtherDebuffCount(active_unit);
        if (requiredDebuffCount <= 0)
        {
            return false;
        }
        return CountDebuffStatuses(active_unit) >= requiredDebuffCount;
    }

    internal int CountDebuffStatuses(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return 0;
        }
        int debuffCount = 0;
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            if (StatusCountsAsDebuff(statusEntry.status_id, statusEntry))
            {
                debuffCount += 1;
            }
        }
        return debuffCount;
    }

    internal int CountDebuffStatuses(BattleUnitReadView unitView)
    {
        if (!unitView.IsValid)
        {
            return 0;
        }
        int debuffCount = 0;
        foreach (BattleStatusReadView statusEntry in unitView.StatusEffects())
        {
            if (StatusCountsAsDebuff(statusEntry.StatusId, statusEntry))
            {
                debuffCount += 1;
            }
        }
        return debuffCount;
    }

    internal bool StatusCountsAsDebuff(
        StringName status_id,
        BattleStatusEffectState status_entry
    )
    {
        if (status_entry != null)
        {
            if (status_entry.counts_as_debuff_override)
            {
                return status_entry.counts_as_debuff;
            }
        }
        return BattleStatusSemanticTable.IsHarmfulStatus(status_id);
    }

    internal bool StatusCountsAsDebuff(
        StringName status_id,
        BattleStatusReadView status_entry
    )
    {
        if (status_entry.IsValid)
        {
            if (status_entry.CountsAsDebuffOverride)
            {
                return status_entry.CountsAsDebuff;
            }
        }
        return BattleStatusSemanticTable.IsHarmfulStatus(status_id);
    }

    internal bool HasCounterattackLockStatus(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return false;
        }
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            if (statusEntry.lock_counterattack)
            {
                return true;
            }
        }
        return false;
    }

    internal bool HasGuardLockStatus(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return false;
        }
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            if (statusEntry.lock_guard)
            {
                return true;
            }
        }
        return false;
    }

    internal bool HasGuardLockStatus(BattleUnitReadView unitView)
    {
        if (!unitView.IsValid)
        {
            return false;
        }
        foreach (BattleStatusReadView statusEntry in unitView.StatusEffects())
        {
            if (statusEntry.LockGuard)
            {
                return true;
            }
        }
        return false;
    }

    internal int GetMainSkillLockOtherDebuffCount(BattleUnitState unit_state)
    {
        if (unit_state == null)
        {
            return 0;
        }
        int maxValue = 0;
        foreach (BattleStatusEffectState statusEntry in unit_state.GetStatusEffectsTyped())
        {
            maxValue = Math.Max(statusEntry.main_skill_lock_other_debuff_count, maxValue);
        }
        return maxValue;
    }

    internal int GetMainSkillLockOtherDebuffCount(BattleUnitReadView unitView)
    {
        if (!unitView.IsValid)
        {
            return 0;
        }
        int maxValue = 0;
        foreach (BattleStatusReadView statusEntry in unitView.StatusEffects())
        {
            maxValue = Math.Max(statusEntry.MainSkillLockOtherDebuffCount, maxValue);
        }
        return maxValue;
    }

    internal bool _is_black_contract_push_skill(StringName skill_id)
    {
        return _runtime?.GetSkillDefinitionTyped(skill_id)?.RuntimeBehaviorKind
            == SkillRuntimeBehaviorKind.BlackContractPush;
    }

    private static BattleCommand NewBattleCommand()
    {
        return new BattleCommand();
    }

    private static bool HasCombatResourceUnlocked(BattleUnitState unit, StringName resourceId)
    {
        return unit?.HasCombatResourceUnlocked(resourceId) ?? false;
    }

    private static bool HasStatus(BattleUnitState unit, StringName statusId)
    {
        return unit?.HasStatusEffect(statusId) ?? false;
    }

    private static BattleStatusEffectState GetStatusEffect(BattleUnitState unit, StringName statusId)
    {
        return unit?.GetStatusEffect(statusId);
    }

    private static void EraseStatusEffect(BattleUnitState unit, StringName statusId)
    {
        unit?.EraseStatusEffect(statusId);
    }

    private static void AppendLog(BattleEventBatch batch, string line)
    {
        if (batch == null || string.IsNullOrEmpty(line))
        {
            return;
        }
        batch.AddLogLine(line);
    }

    private static string DisplayName(BattleUnitState unitState)
    {
        return unitState?.display_name ?? "";
    }

    private static string DisplayName(SkillDefinition skillDefinition)
    {
        return skillDefinition != null && !string.IsNullOrEmpty(skillDefinition.DisplayName)
            ? skillDefinition.DisplayName
            : skillDefinition?.SkillId.ToString() ?? "";
    }

    private static StringName ToStringName<TValue>(TValue value) =>
        ProgressionDataUtils.to_string_name(value);

    private static IBattleSkillTurnRuntimePort ResolveWeakRef(
        WeakReference<IBattleSkillTurnRuntimePort> weakRef
    )
    {
        if (weakRef == null || !weakRef.TryGetTarget(out IBattleSkillTurnRuntimePort target))
        {
            return null;
        }
        return target;
    }
}
