using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class BattleDamageResolver
{
    private readonly record struct SourceBoundWeaponBonusDamageRoll(
        DicePoolRollResult Roll,
        IReadOnlyList<StringName> SkillIds
    )
    {
        public static SourceBoundWeaponBonusDamageRoll Empty =>
            new(DicePoolRollResult.Empty, Array.Empty<StringName>());
    }

    private DicePoolRollResult RollDamageDice(
        CombatEffectDefinition effectDefinition,
        bool includeBonus = true,
        string fieldPrefix = "damage_dice",
        StringName rollMode = default
    )
    {
        if (effectDefinition == null)
        {
            return DicePoolRollResult.Empty;
        }
        int diceCount = Math.Max(effectDefinition.DiceCount, 0);
        int diceSides = Math.Max(effectDefinition.DiceSides, 0);
        int diceBonus = includeBonus ? effectDefinition.DiceBonus : 0;
        return RollDicePool(
            diceCount,
            diceSides,
            diceBonus,
            fieldPrefix,
            IsEmpty(rollMode) ? DamagePreviewRollModeRandom : rollMode
        );
    }

    private DicePoolRollResult RollBonusDamageDice(
        CombatEffectDefinition effectDefinition,
        bool includeBonus = true,
        string fieldPrefix = "bonus_damage_dice",
        StringName rollMode = default
    )
    {
        if (effectDefinition == null)
        {
            return DicePoolRollResult.Empty;
        }
        int diceCount = Math.Max(effectDefinition.BonusDamageDiceCount, 0);
        int diceSides = Math.Max(effectDefinition.BonusDamageDiceSides, 0);
        int diceBonus = includeBonus ? effectDefinition.BonusDamageDiceBonus : 0;
        return RollDicePool(
            diceCount,
            diceSides,
            diceBonus,
            fieldPrefix,
            IsEmpty(rollMode) ? DamagePreviewRollModeRandom : rollMode
        );
    }

    private DicePoolRollResult RollWeaponDice(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        bool includeBonus = true,
        string fieldPrefix = "weapon_damage_dice",
        StringName rollMode = default
    )
    {
        if (!ShouldAddWeaponDice(effectDefinition))
        {
            return DicePoolRollResult.Empty;
        }
        BattleWeaponDiceValues dice = GetCurrentWeaponDamageDice(sourceUnit);
        if (!dice.HasUsableDice)
        {
            return DicePoolRollResult.Empty;
        }
        int weaponDiceMultiplier = Math.Max(effectDefinition.WeaponDiceMultiplier, 1);
        int diceCount = (int)Math.Min(
            (long)Math.Max(dice.DiceCount, 0) * weaponDiceMultiplier,
            int.MaxValue
        );
        int diceSides = Math.Max(dice.DiceSides, 0);
        int diceBonus = includeBonus ? dice.FlatBonus : 0;
        return RollDicePool(
            diceCount,
            diceSides,
            diceBonus,
            fieldPrefix,
            IsEmpty(rollMode) ? DamagePreviewRollModeRandom : rollMode
        );
    }

    private FixedMitigationResult BuildFixedMitigation(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName damageTag,
        DamageResolutionContext damageContext = null,
        BattleIncomingDamageConversionRollSnapshot conversionRollSnapshot = null
    )
    {
        FixedMitigationComponent buffReduction = ResolveBuffReductionResult(targetUnit);
        FixedMitigationComponent stanceReduction = ResolveStanceReductionResult(targetUnit, damageTag);
        FixedMitigationComponent passiveReduction = ResolvePassiveReductionResult(targetUnit);
        FixedMitigationComponent contentDr = ResolveContentDrResult(
            targetUnit,
            effectDefinition,
            damageTag
        );
        FixedMitigationComponent guardBlock = ResolveGuardBlockResult(targetUnit, damageTag);
        FixedMitigationComponent equipmentReduction = ResolveEquipmentReductionResult(
            sourceUnit,
            targetUnit,
            damageTag,
            damageContext,
            conversionRollSnapshot
        );
        var result = new FixedMitigationResult
        {
            BuffReduction = buffReduction.Value,
            StanceReduction = stanceReduction.Value,
            PassiveReduction = passiveReduction.Value,
            ContentDr = contentDr.Value,
            GuardBlock = guardBlock.Value,
            EquipmentReduction = equipmentReduction.Value,
            EquipmentFloorLimitedReduction = equipmentReduction.FloorLimitedValue,
        };
        result.Sources.AddRange(buffReduction.Sources);
        result.Sources.AddRange(stanceReduction.Sources);
        result.Sources.AddRange(passiveReduction.Sources);
        result.Sources.AddRange(contentDr.Sources);
        result.Sources.AddRange(guardBlock.Sources);
        result.Sources.AddRange(equipmentReduction.Sources);
        return result;
    }

    private FixedMitigationComponent ResolveEquipmentReductionResult(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        StringName damageTag,
        DamageResolutionContext damageContext,
        BattleIncomingDamageConversionRollSnapshot conversionRollSnapshot = null
    )
    {
        IBattleEquipmentDamageQuery equipmentAbilityDamageQuery =
            _equipment_ability_damage_query;
        if (
            equipmentAbilityDamageQuery == null
            || sourceUnit == null
            || targetUnit == null
            || damageTag == ""
        )
        {
            return ZeroSourceResult();
        }

        IReadOnlyList<BattleEquipmentAbilityDamageReductionResult> reductions =
            equipmentAbilityDamageQuery.CollectDamageReductions(
                new BattleEquipmentAbilityDamageReductionContext
                {
                    IncomingConversionRollSnapshot = conversionRollSnapshot,
                    DamageOriginKind = damageContext?.DamageOriginKind ?? BattleDamageOriginKind.Unknown,
                    IsPreview = damageContext?.IsPreview == true,
                    SourceUnit = sourceUnit,
                    TargetUnit = targetUnit,
                    BattleState = damageContext?.BattleState,
                    DamageTag = damageTag,
                    AttackSucceeded = damageContext?.AttackSuccess == true,
                    CriticalHit = damageContext?.CriticalHit == true,
                }
            );
        if (reductions == null || reductions.Count == 0)
            return ZeroSourceResult();

        int total = 0;
        int floorLimitedTotal = 0;
        var sources = new List<MitigationSourceResult>();
        foreach (BattleEquipmentAbilityDamageReductionResult reduction in reductions)
        {
            if (reduction == null || reduction.Amount <= 0)
                continue;
            total += reduction.Amount;
            if (reduction.PreservePositiveDamage)
                floorLimitedTotal += reduction.Amount;
            var source = BuildFixedMitigationSource(
                conversionRollSnapshot != null && !string.IsNullOrEmpty(reduction.SourceKey)
                    ? new StringName(reduction.SourceKey)
                    : reduction.BindingId,
                "equipment_reduction",
                reduction.Amount
            );
            source.PostSavePositiveFloor = reduction.PreservePositiveDamage;
            sources.Add(source);
        }
        return total > 0
            ? new FixedMitigationComponent(total, sources, floorLimitedTotal)
            : ZeroSourceResult();
    }

    private FixedMitigationComponent ResolveContentDrResult(
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName damageTag
    )
    {
        if (targetUnit == null || !IsPhysicalDamageTag(damageTag))
        {
            return ZeroSourceResult();
        }
        int maxContentDr = 0;
        var sources = new List<MitigationSourceResult>();
        foreach (StringName statusId in targetUnit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState statusEntry = targetUnit.GetStatusEffect(statusId);
            if (statusEntry == null)
            {
                continue;
            }
            if (!StatusAppliesToDamageTag(statusEntry, damageTag))
            {
                continue;
            }
            int contentDr = Math.Max(statusEntry.content_dr, 0);
            if (contentDr <= 0)
            {
                continue;
            }
            StringName bypassTag = statusEntry.dr_bypass_tag;
            if (bypassTag != "" && EffectHasBypassTag(effectDefinition, bypassTag))
            {
                continue;
            }
            if (contentDr > maxContentDr)
            {
                maxContentDr = contentDr;
                sources.Clear();
                sources.Add(BuildFixedMitigationSource(statusId, "content_dr", contentDr));
            }
            else if (contentDr == maxContentDr)
            {
                sources.Add(BuildFixedMitigationSource(statusId, "content_dr", contentDr));
            }
        }
        return new FixedMitigationComponent(maxContentDr, sources);
    }

    private static bool EffectHasBypassTag(
        CombatEffectDefinition effectDefinition,
        StringName bypassTag
    )
    {
        return effectDefinition != null
            && bypassTag != ""
            && ProgressionDataUtils.to_string_name(effectDefinition.DrBypassTag) == bypassTag;
    }

    private bool HasBonusCondition(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    ) => BattleDamageBonusConditionRules.IsMet(effectDefinition, sourceUnit, targetUnit);

    private SourceBoundWeaponBonusDamageRoll RollSourceBoundWeaponBonusDamageDice(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        bool attackIncludesWeaponDamage,
        StringName rollMode
    )
    {
        if (sourceUnit == null || targetUnit == null || !attackIncludesWeaponDamage)
        {
            return SourceBoundWeaponBonusDamageRoll.Empty;
        }

        DicePoolRollResult result = DicePoolRollResult.Empty;
        var skillIds = new List<StringName>();
        foreach (StringName statusId in targetUnit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState statusEntry = targetUnit.GetStatusEffect(statusId);
            if (
                statusEntry == null
                || statusEntry.source_unit_id != sourceUnit.unit_id
                || statusEntry.source_bound_weapon_bonus_damage_dice_count <= 0
                || statusEntry.source_bound_weapon_bonus_damage_dice_sides <= 0
            )
            {
                continue;
            }

            DicePoolRollResult statusRoll = RollDicePool(
                statusEntry.source_bound_weapon_bonus_damage_dice_count,
                statusEntry.source_bound_weapon_bonus_damage_dice_sides,
                statusEntry.source_bound_weapon_bonus_damage_dice_bonus,
                "source_bound_weapon_bonus_damage_dice",
                IsEmpty(rollMode) ? DamagePreviewRollModeRandom : rollMode
            );
            result = CombineDicePoolRolls(result, statusRoll);
            StringName sourceSkillId = ProgressionDataUtils.to_string_name(
                statusEntry.source_skill_id
            );
            if (statusEntry.HasEligibleProgression && sourceSkillId != "" && !skillIds.Contains(sourceSkillId))
            {
                skillIds.Add(sourceSkillId);
            }
        }

        return new SourceBoundWeaponBonusDamageRoll(result, skillIds);
    }

    private static double GetDamageRatioMultiplier(CombatEffectDefinition effectDefinition)
    {
        return effectDefinition == null
            ? 1.0
            : Math.Max(effectDefinition.DamageRatioPercent / 100.0, 0.0);
    }

    private static double GetPreResistanceDamageMultiplier(
        CombatEffectDefinition effectDefinition
    )
    {
        return effectDefinition == null
            ? 1.0
            : Math.Max(effectDefinition.PreResistanceDamageMultiplier, 0.0);
    }

    private static bool ShouldAddWeaponDice(CombatEffectDefinition effectDefinition)
    {
        return DamageEffectRuntimeParameters.FromEffect(effectDefinition).AddWeaponDice;
    }

    private DamageOutcomeResult BuildInvalidDamageTagOutcome(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        StringName sourceLabel = "effect.damage_tag";
        StringName configuredTag;
        if (ShouldUseWeaponPhysicalDamageTag(effectDefinition))
        {
            sourceLabel = "weapon_physical_damage_tag";
            BattleWeaponProjectionValues weaponProjection = sourceUnit != null
                ? sourceUnit.GetWeaponProjectionReadViewTyped().Values
                : BattleWeaponProjectionValues.Clear;
            configuredTag = ProgressionDataUtils.to_string_name(
                weaponProjection.PhysicalDamageTag
            );
        }
        else
        {
            configuredTag = ProgressionDataUtils.to_string_name(
                effectDefinition != null ? effectDefinition.DamageTag : new StringName("")
            );
        }
        StringName reason = configuredTag == "" ? "missing_damage_tag" : "unsupported_damage_tag";
        DamageEventResult @event = new()
        {
            DamageTag = configuredTag,
            MitigationTier = MitigationTierKind.Normal,
            MitigationSources = Array.Empty<MitigationSourceResult>(),
            BaseDamage = 0,
            RolledDamage = 0,
            TierAdjustedDamage = 0,
            ResolvedDamage = 0,
            FixedMitigationSourceLabels = Array.Empty<string>(),
            FixedMitigationTotal = 0,
            FullyAbsorbedByMitigation = false,
        };
        return new DamageOutcomeResult(
            @event,
            true,
            "invalid_damage_tag",
            reason.ToString(),
            sourceLabel.ToString(),
            configuredTag,
            0,
            false,
            false,
            100.0,
            0,
            false,
            DamageDiceEventSnapshot.Empty
        );
    }

    // 诊断条目会进 diagnostics 这个 plain payload，最终被 AI trace 的
    // RuntimePlainPayload.CloneValue 深拷贝。那里只认托管容器：GDictionary 会被当成
    // IEnumerable 展开成 KeyValuePair<Variant, Variant> 然后抛 unsupported value type。
    // 所以这里必须是 Dictionary<string, object>，不能是 GDictionary。
    private static Dictionary<string, object> BuildInvalidDamageTagDiagnostic(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageOutcomeResult damageOutcome
    )
    {
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["error_code"] = "invalid_damage_tag",
            ["reason"] = damageOutcome.Reason,
            ["damage_tag_source"] = damageOutcome.DamageTagSource,
            ["damage_tag"] = damageOutcome.DamageTag,
            ["effect_type"] = ProgressionDataUtils
                .to_string_name(
                    effectDefinition != null
                        ? effectDefinition.EffectType
                        : new StringName("")
                )
                .ToString(),
            ["source_unit_id"] = sourceUnit != null ? sourceUnit.unit_id.ToString() : "",
            ["target_unit_id"] = targetUnit != null ? targetUnit.unit_id.ToString() : "",
        };
    }

    private DispelEventResult ApplyDispelMagicEffect(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        if (targetUnit == null || effectDefinition == null)
        {
            return new DispelEventResult { RemovedStatusIds = new StringNameList() };
        }
        DamageEffectRuntimeParameters parameters = DamageEffectRuntimeParameters.FromEffect(
            effectDefinition
        );
        bool sameFaction = sourceUnit != null && sourceUnit.faction_id == targetUnit.faction_id;
        bool removeHarmful =
            parameters.RemoveHarmful || (sameFaction && parameters.RemoveHarmfulFromAllies);
        bool removeBeneficial =
            parameters.RemoveBeneficial
            || (!sameFaction && parameters.RemoveBeneficialFromEnemies);
        StringName requiredSaveTag = effectDefinition.DispelRequiredSaveTag;
        StringName requiredStatusId = effectDefinition.DispelRequiredStatusId;
        int maxRemoved = Math.Max(
            effectDefinition.MaxStatusRemoved > 0
                ? effectDefinition.MaxStatusRemoved
                : Math.Max(effectDefinition.Power, 1),
            1
        );
        var candidates = new List<StringName>();
        foreach (StringName statusId in targetUnit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState statusEntry = targetUnit.GetStatusEffect(statusId);
            if (statusEntry == null)
            {
                continue;
            }
            if (requiredStatusId != "" && statusId != requiredStatusId)
                continue;
            if (requiredSaveTag != "" && statusEntry.self_save_tag != requiredSaveTag)
            {
                continue;
            }
            bool preciseSource = requiredStatusId != "" && statusEntry.HasSourceContributionsTyped();
            if (
                removeHarmful
                && (preciseSource ? statusEntry.GetSourceContributionsTyped().Any(c => c.DispellableHarmful)
                    : BattleStatusSemanticTable.IsDispellableHarmfulStatusEntry(statusEntry))
            )
            {
                candidates.Add(statusId);
            }
            else if (
                removeBeneficial
                && (preciseSource ? statusEntry.GetSourceContributionsTyped().Any(c => c.DispellableBeneficial)
                    : BattleStatusSemanticTable.IsDispellableBeneficialStatusEntry(statusEntry))
            )
            {
                candidates.Add(statusId);
            }
        }
        candidates.Sort(
            (left, right) =>
            {
                int priorityCompare = BattleStatusSemanticTable
                    .GetDispelPriority(right)
                    .CompareTo(BattleStatusSemanticTable.GetDispelPriority(left));
                return priorityCompare != 0
                    ? priorityCompare
                    : left.ToString().CompareTo(right.ToString());
            }
        );
        var removedStatusIds = new StringNameList();
        foreach (StringName statusId in candidates)
        {
            if (removedStatusIds.Count >= maxRemoved)
            {
                break;
            }
            BattleStatusEffectState selected = targetUnit.GetStatusEffect(statusId);
            if (requiredStatusId != "" && selected?.HasSourceContributionsTyped() == true)
            {
                var contribution = selected.GetSourceContributionsTyped().First(c =>
                    (removeHarmful && c.DispellableHarmful) || (removeBeneficial && c.DispellableBeneficial));
                selected.RemoveSourceContributionTyped(contribution.Identity);
                if (selected.HasSourceContributionsTyped())
                {
                    selected.RebuildSourceContributionAggregateTyped();
                    removedStatusIds.Add(statusId);
                    continue;
                }
            }
            targetUnit.EraseStatusEffect(statusId);
            removedStatusIds.Add(statusId);
            BattleTemporalStatusService.HandleTemporalStatusRemoved(
                targetUnit,
                statusId,
                TemporalStatusReleaseKind.Dispel,
                sourceUnit != null ? sourceUnit.unit_id : new StringName("")
            );
        }
        bool removedInvisibility = removeBeneficial && requiredSaveTag == "" && requiredStatusId == ""
            && removedStatusIds.Count < maxRemoved && BattleConcealmentRules.IsInvisible(targetUnit);
        if (removedInvisibility) targetUnit.ConcealmentState.Invisible = null;
        if (removedStatusIds.Count == 0 && !removedInvisibility)
        {
            return new DispelEventResult { RemovedStatusIds = new StringNameList() };
        }
        return new DispelEventResult
        {
            EffectType = BattleTypedNames.EffectDispelMagic,
            TargetUnitId = targetUnit.unit_id,
            Mode = sameFaction ? "ally_harmful" : "enemy_beneficial",
            MaxStatusRemoved = maxRemoved,
            RemovedStatusIds = removedStatusIds,
            RemovedInvisibility = removedInvisibility,
        };
    }

    internal sealed class EquipmentDurabilitySelectionQuery
    {
        public BattleUnitState TargetUnit { get; init; }
        public IReadOnlyList<StringName> TargetSlots { get; init; } = Array.Empty<StringName>();
        public IReadOnlyList<EquipmentSlotWeightDefinition> SlotWeights { get; init; } =
            Array.Empty<EquipmentSlotWeightDefinition>();
        public StringName ExplicitSlotOverride { get; init; } = "";
        public bool ConsumeRandom { get; init; } = true;
    }

    internal sealed class EquipmentDurabilitySelectionResult
    {
        public bool HasSelection { get; init; }
        public EquipmentAbilityEquipmentTargetRef SelectedTarget { get; init; }
        public IReadOnlyList<BattleDamageResolver.EquipmentDurabilitySelectionCandidate> Candidates { get; init; } =
            Array.Empty<BattleDamageResolver.EquipmentDurabilitySelectionCandidate>();
        public int TotalWeight { get; init; }
        public int Roll { get; init; }
        public StringName NoTargetReason { get; init; } = "";

        public static BattleDamageResolver.EquipmentDurabilitySelectionResult NoTarget(StringName reason) =>
            new()
            {
                HasSelection = false,
                NoTargetReason = reason,
            };

        public static BattleDamageResolver.EquipmentDurabilitySelectionResult Selected(
            EquipmentAbilityEquipmentTargetRef target,
            int roll,
            IReadOnlyList<BattleDamageResolver.EquipmentDurabilitySelectionCandidate> candidates = null,
            int totalWeight = 0
        ) =>
            new()
            {
                HasSelection = target != null,
                SelectedTarget = target,
                Candidates = candidates ?? Array.Empty<BattleDamageResolver.EquipmentDurabilitySelectionCandidate>(),
                TotalWeight = totalWeight,
                Roll = roll,
            };

        public static BattleDamageResolver.EquipmentDurabilitySelectionResult CandidatesOnly(
            IReadOnlyList<BattleDamageResolver.EquipmentDurabilitySelectionCandidate> candidates,
            int totalWeight
        ) =>
            new()
            {
                HasSelection = false,
                Candidates = candidates ?? Array.Empty<BattleDamageResolver.EquipmentDurabilitySelectionCandidate>(),
                TotalWeight = totalWeight,
            };
    }

    internal readonly record struct EquipmentDurabilitySelectionCandidate(
        EquipmentAbilityEquipmentTargetRef Target,
        int Weight
    );

    internal EquipmentDurabilityCommitResult ApplyEquipmentDurabilityDamageToSelection(
        EquipmentDurabilityCommitRequest request
    ) => _equipmentDurabilityResolver.ApplyEquipmentDurabilityDamageToSelection(
        request,
        EquipmentSaveContext(request?.DamageContext)
    );

    internal EquipmentDurabilityCommitResult ApplyEquipmentDurabilityDamageToSelection(
        EquipmentDurabilityDirectCommitRequest request
    ) => _equipmentDurabilityResolver.ApplyEquipmentDurabilityDamageToSelection(request);

    internal EquipmentDurabilitySelectionResult SelectEquipmentForDurabilityDamage(
        EquipmentDurabilitySelectionQuery query
    ) => _equipmentDurabilityResolver.SelectEquipmentForDurabilityDamage(query);

    private ExecuteEffectResult ResolveExecuteEffect(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext context,
        GStringNameArray statusEffectIds,
        List<SaveResolutionResult> saveResults
    )
    {
        DamageResolutionContext resolutionContext = context ?? DamageResolutionContext.Empty();
        BattleExecutionRuleParams executionParams = BattleExecutionRuleParams.FromEffect(
            effectDefinition,
            resolutionContext.SkillId
        );
        BattleExecutePlan executePlan = BattleExecutionRules.BuildExecutePlan(
            sourceUnit,
            targetUnit,
            executionParams
        );
        if (!executePlan.CanExecute)
        {
            return ExecuteEffectResult.Empty;
        }
        BattleSaveResult saveResult = BattleSaveResolver.ResolveSaveResult(
            sourceUnit,
            targetUnit,
            effectDefinition,
            EquipmentSaveContext(resolutionContext)
        );
        if (saveResult.HasSave)
        {
            saveResults.Add(SaveResolutionFromBattleSave(saveResult));
        }
        if (saveResult.Success)
        {
            return new ExecuteEffectResult(
                TryApplyExecuteSoulFracture(
                    targetUnit,
                    sourceUnit,
                    executePlan.SoulFractureParams,
                    statusEffectIds
                ),
                0,
                "resisted",
                Array.Empty<AppliedDamageResult>()
            );
        }
        int fatalDamage = Math.Max(executePlan.FatalDamage, 0);
        DamageApplicationInput fatalDamageInput = BuildFatalExecuteDamageInput(
            effectDefinition,
            fatalDamage,
            BattleEquipmentStealthRules.OrdinaryExecution(sourceUnit, resolutionContext.SkillId)
                ? BattleDeathResolutionRules.NormalFatalContext()
                : BattleDeathResolutionRules.PowerWordKillExecuteContext()
        );
        AppliedDamageResult fatalResult = ApplyDamageToTargetResult(
            targetUnit,
            fatalDamageInput,
            sourceUnit,
            resolutionContext
        );
        TryApplyExecuteSoulFracture(
            targetUnit,
            sourceUnit,
            executePlan.SoulFractureParams,
            statusEffectIds
        );
        return new ExecuteEffectResult(
            true,
            2,
            "failed_save_fatal",
            new[] { fatalResult }
        );
    }

    private static DamageApplicationInput BuildFatalExecuteDamageInput(
        CombatEffectDefinition effectDefinition,
        int resolvedDamage
    )
    {
        return BuildFatalExecuteDamageInput(
            effectDefinition,
            resolvedDamage,
            BattleDeathResolutionRules.PowerWordKillExecuteContext()
        );
    }

    private static DamageApplicationInput BuildFatalExecuteDamageInput(
        CombatEffectDefinition effectDefinition,
        int resolvedDamage,
        DeathResolutionContext deathContext
    )
    {
        return BuildPhantasmalKillFatalDamageInput(
            effectDefinition?.DamageTag ?? new StringName(""),
            resolvedDamage,
            deathContext
        );
    }

    private GradedSaveExecuteEffectResult ResolveGradedSaveExecuteEffect(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext context,
        GStringNameArray statusEffectIds,
        List<SaveResolutionResult> saveResults
    )
    {
        DamageResolutionContext resolutionContext = context ?? DamageResolutionContext.Empty();
        if (
            !PhantasmalKillExecutionRules.TryReadPhantasmalKillProfile(
                effectDefinition,
                out PhantasmalKillExecutionProfile profile,
                out string profileError
            )
        )
        {
            return DiagnosticGradedSaveExecuteResult(
                "invalid_graded_save_execute_profile",
                profileError
            );
        }

        BattleSaveResult saveResult = BattleSaveResolver.ResolveSaveResult(
            sourceUnit,
            targetUnit,
            effectDefinition,
            EquipmentSaveContext(resolutionContext)
        );
        if (saveResult.HasSave)
        {
            saveResults.Add(SaveResolutionFromBattleSave(saveResult));
        }
        if (saveResult.Immune)
        {
            return GradedSaveExecuteEffectResult.Empty;
        }

        GradedSaveExecutionGrade grade = PhantasmalKillExecutionRules.ResolveGrade(saveResult);
        if (grade == GradedSaveExecutionGrade.CriticalSuccess)
        {
            return GradedSaveExecuteEffectResult.Empty;
        }
        if (grade == GradedSaveExecutionGrade.Success)
        {
            bool applied = ApplyPhantasmalKillStatus(
                targetUnit,
                sourceUnit,
                PhantasmalKillAftershockStatus,
                profile.SuccessAftershockDurationTu,
                lockCounterattack: true,
                lockGuard: true,
                statusEffectIds
            );
            return new GradedSaveExecuteEffectResult(
                applied,
                Array.Empty<AppliedDamageResult>(),
                Array.Empty<ResolutionDiagnostic>()
            );
        }

        int targetMaxHp = ResolveTargetMaxHp(targetUnit);
        if (grade == GradedSaveExecutionGrade.CriticalFailure)
        {
            int executeThreshold =
                PhantasmalKillExecutionRules.ResolveCriticalFailureExecuteThreshold(
                    profile,
                    targetMaxHp
                );
            if (IsTargetWithinExecuteThreshold(targetUnit, executeThreshold))
            {
                return ApplyPhantasmalKillExecuteDamage(
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    resolutionContext
                );
            }
            GradedSaveExecuteEffectResult damageResult =
                ApplyPhantasmalKillNonExecuteDamage(
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    resolutionContext,
                    profile.CriticalFailureDamageDiceCount,
                    profile.CriticalFailureDamageDiceSides
                );
            bool applied = damageResult.Applied;
            applied |= ApplyPhantasmalKillStatus(
                targetUnit,
                sourceUnit,
                PhantasmalKillFrightenedStatus,
                profile.CriticalFailureFrightenedDurationTu,
                lockCounterattack: false,
                lockGuard: false,
                statusEffectIds
            );
            if (
                ApplyPhantasmalKillStatus(
                    targetUnit,
                    sourceUnit,
                    PhantasmalKillStunnedStatus,
                    profile.CriticalFailureStunnedDurationTu,
                    lockCounterattack: true,
                    lockGuard: true,
                    statusEffectIds
                )
            )
            {
                targetUnit.SetCurrentAp(0);
                targetUnit.SetCurrentMovePoints(0);
                applied = true;
            }
            return damageResult with { Applied = applied };
        }

        int failureExecuteThreshold =
            PhantasmalKillExecutionRules.ResolveFailureExecuteThreshold(
                profile,
                targetMaxHp
            );
        if (IsTargetWithinExecuteThreshold(targetUnit, failureExecuteThreshold))
        {
            return ApplyPhantasmalKillExecuteDamage(
                sourceUnit,
                targetUnit,
                effectDefinition,
                resolutionContext
            );
        }
        GradedSaveExecuteEffectResult failureDamageResult =
            ApplyPhantasmalKillNonExecuteDamage(
                sourceUnit,
                targetUnit,
                effectDefinition,
                resolutionContext,
                profile.FailureDamageDiceCount,
                profile.FailureDamageDiceSides
            );
        bool failureApplied = failureDamageResult.Applied;
        failureApplied |= ApplyPhantasmalKillStatus(
            targetUnit,
            sourceUnit,
            PhantasmalKillFrightenedStatus,
            profile.FailureFrightenedDurationTu,
            lockCounterattack: false,
            lockGuard: false,
            statusEffectIds
        );
        failureApplied |= ApplyPhantasmalKillStatus(
            targetUnit,
            sourceUnit,
            PhantasmalKillReactionLockStatus,
            profile.FailureReactionLockDurationTu,
            lockCounterattack: true,
            lockGuard: true,
            statusEffectIds
        );
        return failureDamageResult with { Applied = failureApplied };
    }

    private GradedSaveExecuteEffectResult ApplyPhantasmalKillExecuteDamage(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext resolutionContext
    )
    {
        int fatalDamage = Math.Max(targetUnit?.GetCurrentHp() ?? 0, 0);
        DamageApplicationInput fatalDamageInput = BuildFatalExecuteDamageInput(
            effectDefinition,
            fatalDamage,
            PhantasmalKillExecuteContext()
        );
        AppliedDamageResult fatalResult = ApplyDamageToTargetResult(
            targetUnit,
            fatalDamageInput,
            sourceUnit,
            resolutionContext
        );
        return new GradedSaveExecuteEffectResult(
            true,
            new[] { fatalResult },
            Array.Empty<ResolutionDiagnostic>()
        );
    }

    private GradedSaveExecuteEffectResult ApplyPhantasmalKillNonExecuteDamage(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition sourceEffectDefinition,
        DamageResolutionContext resolutionContext,
        int diceCount,
        int diceSides
    )
    {
        DamageOutcomeResult damageOutcome = ResolvePhantasmalKillDamageOutcome(
            sourceUnit,
            targetUnit,
            ResolvePhantasmalKillDamageTag(sourceEffectDefinition),
            resolutionContext,
            diceCount,
            diceSides
        );
        if (damageOutcome.InvalidDamageTag)
        {
            return DiagnosticGradedSaveExecuteResult(
                damageOutcome.ErrorCode,
                damageOutcome.Reason
            );
        }
        AppliedDamageResult damageResult = ApplyDamageToTargetResult(
            targetUnit,
            WithPostSaveVulnerability(damageOutcome),
            sourceUnit,
            resolutionContext
        );
        return new GradedSaveExecuteEffectResult(
            true,
            new[] { damageResult },
            Array.Empty<ResolutionDiagnostic>()
        );
    }

    private static StringName ResolvePhantasmalKillDamageTag(
        CombatEffectDefinition effectDefinition
    )
    {
        StringName damageTag = ProgressionDataUtils.to_string_name(
            effectDefinition?.DamageTag ?? new StringName("")
        );
        return damageTag == "" ? PhantasmalKillDamageTag : damageTag;
    }

    private int ResolveHealAmount(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition?.HealToHpPercentFloor > 0)
        {
            return BattleCombatEffectTargetRules.ResolveHealToHpPercentFloorAmount(
                targetUnit,
                effectDefinition.HealToHpPercentFloor
            );
        }
        if (effectDefinition?.HealMissingHpPercent > 0)
        {
            return BattleCombatEffectTargetRules.ResolveHealMissingHpPercentAmount(
                targetUnit,
                effectDefinition.HealMissingHpPercent
            );
        }
        if (effectDefinition?.HealMaxHpPercent > 0 || effectDefinition?.HealWillpowerModifierCoefficient > 0)
            return BattleHealingRules.ResolveScaledHealing(sourceUnit, targetUnit, effectDefinition);
        int healAmount = Math.Max(effectDefinition?.Power ?? 0, 0);
        DicePoolRollResult healDiceRoll = RollEffectDice(sourceUnit, effectDefinition);
        if (healDiceRoll.HasDice)
        {
            healAmount += healDiceRoll.TotalWithBonus;
        }
        return Math.Max(healAmount, 1);
    }

    private void ApplyStaminaRestore(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        if (targetUnit == null || effectDefinition == null)
        {
            return;
        }
        int staminaAmount = Math.Max(effectDefinition.Power, 0);
        DicePoolRollResult staminaDiceRoll = RollEffectDice(sourceUnit, effectDefinition);
        if (staminaDiceRoll.HasDice)
        {
            staminaAmount += staminaDiceRoll.TotalWithBonus;
        }
        if (staminaAmount <= 0)
        {
            return;
        }
        int maxStamina = Math.Max(
            GetAttributeValue(
                targetUnit,
                AttributeService.ToStringName(AttributeIdKind.StaminaMax)
            ),
            0
        );
        targetUnit.SetCurrentStamina(Math.Min(targetUnit.GetCurrentStamina() + staminaAmount, maxStamina));
    }

    private DicePoolRollResult RollEffectDice(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition == null)
        {
            return DicePoolRollResult.Empty;
        }
        int diceCount = Math.Max(effectDefinition.DiceCount, 0);
        int diceSides = ResolveEffectDiceSides(sourceUnit, effectDefinition);
        int diceBonus = effectDefinition.DiceBonus;
        return RollDicePoolValues(diceCount, diceSides, diceBonus);
    }

    private int ResolveEffectDiceSides(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition == null)
        {
            return 0;
        }
        if (effectDefinition.DiceSidesBase > 0)
        {
            return ResolveAttributeScaledDiceSides(sourceUnit, effectDefinition);
        }
        return Math.Max(effectDefinition.DiceSides, 0);
    }

    private int ResolveAttributeScaledDiceSides(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        int conMod = GetUnitBaseAttributeModifier(
            sourceUnit,
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)
        );
        int willMod = GetUnitBaseAttributeModifier(
            sourceUnit,
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower)
        );
        int baseSides = Math.Max(effectDefinition?.DiceSidesBase ?? 0, 0);
        int conModSides = Math.Max(effectDefinition?.DiceSidesPerConstitutionMod ?? 0, 0);
        int willModSides = Math.Max(effectDefinition?.DiceSidesPerWillpowerMod ?? 0, 0);
        long diceSidesRaw =
            (long)baseSides + (long)conMod * conModSides + (long)willMod * willModSides;
        return (int)Math.Clamp(diceSidesRaw, 4L, int.MaxValue);
    }

    private int ResolveHealFatalAmount(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext context
    )
    {
        if (effectDefinition == null || targetUnit == null)
        {
            return 0;
        }
        if (effectDefinition.HealFatalDeadOnly)
            return BattleRevivalRules.CanRevive(context?.BattleState, targetUnit) ? 1 : 0;
        if (effectDefinition.DiceCount > 0 && effectDefinition.DiceSides > 0)
        {
            return ResolveHealAmount(sourceUnit, targetUnit, effectDefinition);
        }
        int skillLevel = Math.Max(context?.SourceSkillLevel ?? 0, 0);
        if (skillLevel <= 0 && sourceUnit != null && context != null && context.SkillId != "")
        {
            skillLevel = sourceUnit.GetKnownSkillLevelTyped(context.SkillId, fallback: 1);
        }
        skillLevel = Math.Max(skillLevel, 1);
        int conMod = GetUnitBaseAttributeModifier(
            targetUnit,
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)
        );
        int healAmount =
            effectDefinition.BaseHeal + effectDefinition.HealPerLevel * (skillLevel - 1);
        int conLevelBonus =
            effectDefinition.ConModBase
            + ((skillLevel - 1) / 2) * effectDefinition.ConModPer2Levels;
        healAmount += conMod * conLevelBonus;
        return Math.Max(healAmount, 1);
    }

    private bool ApplyStatusEffect(
        BattleUnitState targetUnit,
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition,
        StringName statusIdOverride = default,
        DamageResolutionContext context = null,
        CombatEffectDefinition insightPrimaryEffect = null
    )
    {
        if (targetUnit == null || effectDefinition == null)
        {
            return false;
        }
        StringName resolvedStatusId = !IsEmpty(statusIdOverride)
            ? statusIdOverride
            : ProgressionDataUtils.to_string_name(effectDefinition.StatusId);
        if (resolvedStatusId == "")
        {
            return false;
        }
        if (BattleEquipmentResourceRules.IsStatusImmune(context?.BattleState, targetUnit, resolvedStatusId)
            || !BattleStatusApplicationRules.CanApply(targetUnit, effectDefinition, resolvedStatusId))
            return false;
        if (IsCrownBreakSealStatus(resolvedStatusId))
        {
            ClearOtherCrownBreakSeals(targetUnit, resolvedStatusId);
        }
        StringName sourceUnitId = sourceUnit != null
            ? sourceUnit.unit_id
            : new StringName("");
        StringName sourceSkillId = ProgressionDataUtils.to_string_name(context?.SkillId ?? "");
        BattleStatusSourceIdentity sourceIdentity = sourceSkillId != ""
            ? BattleStatusSourceIdentity.Skill(sourceUnitId, sourceSkillId)
            : BattleStatusSourceIdentity.RuntimeEffect(sourceUnitId, resolvedStatusId);
        var previousInsightStatus = targetUnit.GetStatusEffect(resolvedStatusId);
        int previousHuntContributionDuration = previousInsightStatus?.GetSourceContributionTyped(sourceIdentity)?.DurationTu ?? 0;
        int previousInsightPower = previousInsightStatus?.power ?? 0;
        int previousInsightDuration = previousInsightStatus?.duration ?? 0;
        int previousInsightStacks = previousInsightStatus?.stacks ?? 0;
        BattleStatusEffectState statusEntry = BattleStatusSemanticTable.MergeStatus(
            effectDefinition,
            sourceUnitId,
            targetUnit.GetStatusEffect(resolvedStatusId),
            resolvedStatusId,
            sourceIdentity,
            sourceUnit?.CurrentSkillProgressionEligibility ?? SkillProgressionEligibility.Eligible
        );
        if (statusEntry == null)
        {
            return false;
        }
        // Preserve the authored source classification for cleansing without enabling self saves.
        if (!IsEmpty(effectDefinition.SaveTag))
            statusEntry.self_save_tag = effectDefinition.SaveTag;
        statusEntry.self_save_before_timeline_tick = effectDefinition.SelfSaveBeforeTimelineTick;
        statusEntry.move_point_capacity_delta = effectDefinition.MovePointCapacityDelta;
        statusEntry.timeline_equipment_generated = context?.DamageApplicationHookOrigin?.IsEquipmentGenerated == true
            || context?.DamageOriginKind is BattleDamageOriginKind.EquipmentBonus
                or BattleDamageOriginKind.EquipmentDirectReaction or BattleDamageOriginKind.EquipmentTriggeredSkill
                or BattleDamageOriginKind.EquipmentAura
            || (sourceUnit?.EquipmentSpellCast?.IsEquipmentTriggered == true
                && sourceUnit.EquipmentSpellCast.SkillId == context?.SkillId);
        if (effectDefinition.SelfSaveBeforeTimelineTick)
        {
            statusEntry.self_save_dc = BattleSaveResolver.ResolveSaveDc(
                sourceUnit,
                effectDefinition,
                BattleSaveContext.Empty
            );
            statusEntry.self_save_ability = effectDefinition.SaveAbility;
            statusEntry.self_save_tag = effectDefinition.SaveTag;
        }
        BattleEquipmentSpellCast spellSnapshot = ResolveEquipmentSpell(sourceUnit, context);
        StringName spellDamageTag = statusEntry.GetSourceContributionTyped(sourceIdentity)?.DamageTag
            ?? statusEntry.damage_tag;
        bool effectIgnoresHalf = (effectDefinition.MitigationBypassRequiredTraitId == null
                || effectDefinition.MitigationBypassRequiredTraitId == ""
                || sourceUnit?.HasEffectiveTrait(effectDefinition.MitigationBypassRequiredTraitId) == true)
            && ContainsStringName(effectDefinition.MitigationBypassDamageTags, spellDamageTag)
            && ContainsStringName(effectDefinition.MitigationBypassTiers, "half");
        statusEntry.timeline_spell_damage_percent_bonus = spellSnapshot?.DamageBonus(spellDamageTag) ?? 0;
        statusEntry.timeline_ignore_half_resistance = effectIgnoresHalf || spellSnapshot?.IgnoresHalf(spellDamageTag) == true;
        BattleStatusSemanticTable.SynchronizeSourceContributionSpellSnapshot(
            statusEntry, sourceIdentity,
            statusEntry.timeline_spell_damage_percent_bonus,
            statusEntry.timeline_ignore_half_resistance);
        if (
            !statusEntry.HasSourceContributionsTyped()
            && statusEntry.source_skill_id == ""
            && sourceSkillId != ""
        )
        {
            statusEntry.source_skill_id = sourceSkillId;
        }
        if (!statusEntry.source_skill_level.HasValue && (context?.SourceSkillLevel ?? 0) > 0)
        {
            statusEntry.source_skill_level = context.SourceSkillLevel;
        }
        if (
            effectDefinition.Payload is StatusEffectPayloadDefinition
            {
                CompletionHeal: not null
            }
        )
        {
            _statusCompletionHealingService?.TryArmFromAppliedStatus(
                statusEntry,
                targetUnit,
                context
            );
        }
        targetUnit.SetStatusEffect(statusEntry);
        BattleEquipmentHuntRules.ObserveControl(context?.BattleState, sourceUnit, targetUnit, context?.AttackAction,
            resolvedStatusId, previousHuntContributionDuration,
            statusEntry.GetSourceContributionTyped(sourceIdentity)?.DurationTu ?? 0,
            statusEntry.timeline_equipment_generated, context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown);
        if ((previousInsightStatus == null || statusEntry.power > previousInsightPower
                || statusEntry.stacks > previousInsightStacks
                || (previousInsightDuration >= 0 && (statusEntry.duration < 0 || statusEntry.duration > previousInsightDuration)))
            && (effectDefinition.EffectCategories.Contains(new StringName("mental_attack"))
                || insightPrimaryEffect?.EffectCategories.Contains(new StringName("mental_attack")) == true)
            && (context?.IsPreview != true || context.IsDetachedPreview))
            BattleEquipmentInsightRules.RecordEffect(sourceUnit, targetUnit, insightPrimaryEffect ?? effectDefinition, context);
        if (statusEntry.skip_turn && statusEntry.stacks > 0)
        {
            targetUnit.SetCurrentAp(0);
            targetUnit.SetCurrentMovePoints(0);
        }
        return true;
    }

    private bool ApplySaveFailureStatusFromDamage(
        BattleUnitState targetUnit,
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition,
        BattleSaveResult saveResult,
        DamageResolutionContext context,
        out StringName appliedStatusId
    )
    {
        appliedStatusId = "";
        if (
            targetUnit == null
            || effectDefinition == null
            || !saveResult.HasSave
            || saveResult.Success
        )
        {
            return false;
        }

        CombatEffectDefinition statusEffectDefinition = effectDefinition;
        StringName authoredStatusId = ProgressionDataUtils.to_string_name(
            effectDefinition.SaveFailureStatusId
        );
        if ((effectDefinition.SaveFailureStatusOutcomes?.Count ?? 0) > 0)
        {
            int totalWeight = BattleWeightedStatusOutcomeRules.GetTotalWeight(
                effectDefinition.SaveFailureStatusOutcomes
            );
            if (totalWeight <= 0)
                return false;
            CombatWeightedStatusOutcomeDefinition selectedOutcome =
                BattleWeightedStatusOutcomeRules.SelectByRoll(
                    effectDefinition.SaveFailureStatusOutcomes,
                    _roll_weighted_status_outcome(totalWeight)
                );
            statusEffectDefinition = selectedOutcome?.StatusEffect;
            authoredStatusId = ProgressionDataUtils.to_string_name(
                statusEffectDefinition?.StatusId ?? ""
            );
        }
        if (statusEffectDefinition == null || authoredStatusId == "")
            return false;

        StringName resolvedStatusId = BattleTemporalStatusService.ApplyEliteBossStasisDowngrade(
            targetUnit,
            authoredStatusId
        );
        if (resolvedStatusId == "")
        {
            return false;
        }
        if (
            !ApplyStatusEffect(
                targetUnit,
                sourceUnit,
                statusEffectDefinition,
                resolvedStatusId,
                context,
                effectDefinition
            )
        )
        {
            return false;
        }
        appliedStatusId = resolvedStatusId;
        return true;
    }

    private void GrantStatusOnHitToSource(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition
    )
    {
        if (sourceUnit == null || effectDefinition == null)
        {
            return;
        }
        CombatSourceStatusGrantDefinition grant =
            effectDefinition.SourceStatusGrantOnHit;
        StringName grantStatusId = grant?.StatusId ?? new StringName("");
        if (
            grantStatusId == ""
            || grantStatusId == StatusMeleeComboStack
            || grantStatusId == StatusRangedComboStack
        )
        {
            return;
        }
        int grantPower = Math.Max(grant.Power, 1);
        int grantDuration = Math.Max(grant.DurationTu, 0);
        int stackLimit = Math.Max(grant.StackLimit, 1);
        BattleStatusEffectState existingEntry = sourceUnit.GetStatusEffect(grantStatusId);
        if (existingEntry != null)
        {
            int newStacks = Math.Min(existingEntry.stacks + grantPower, stackLimit);
            existingEntry.stacks = newStacks;
            existingEntry.duration = Math.Max(existingEntry.duration, grantDuration);
            existingEntry.power = newStacks;
            sourceUnit.SetStatusEffect(existingEntry);
            return;
        }
        BattleStatusEffectState statusEntry = BuildStackingSourceStatusEffect(
            grantStatusId,
            sourceUnit.unit_id,
            grantPower,
            grantDuration,
            stackLimit
        );
        sourceUnit.SetStatusEffect(statusEntry);
    }

    private static void GrantWeaponTypeComboStackOnHit(BattleUnitState sourceUnit)
    {
        if (sourceUnit == null)
        {
            return;
        }
        if (BattleRangeService.UnitHasMeleeWeapon(sourceUnit))
        {
            int grantPower = 1;
            foreach (BattleStatusEffectState status in sourceUnit.GetStatusEffectsTyped())
            {
                grantPower = SaturatingAdd(
                    grantPower,
                    Math.Max(status?.melee_combo_stack_gain_bonus ?? 0, 0)
                );
            }
            GrantWeaponComboStatusStack(sourceUnit, StatusMeleeComboStack, grantPower);
            return;
        }
        GrantWeaponComboStatusStack(sourceUnit, StatusRangedComboStack);
    }

    private static void GrantWeaponComboStatusStack(
        BattleUnitState sourceUnit,
        StringName statusId,
        int grantPower = 1
    )
    {
        const int grantDurationTu = 180;
        grantPower = Math.Max(grantPower, 1);
        BattleStatusEffectState existingEntry = sourceUnit.GetStatusEffect(statusId);
        if (existingEntry != null)
        {
            int newStacks =
                existingEntry.stacks >= int.MaxValue - grantPower
                    ? int.MaxValue
                    : existingEntry.stacks + grantPower;
            existingEntry.stacks = newStacks;
            existingEntry.duration = Math.Max(existingEntry.duration, grantDurationTu);
            existingEntry.power = newStacks;
            existingEntry.stack_limit = 0;
            sourceUnit.SetStatusEffect(existingEntry);
            return;
        }
        BattleStatusEffectState statusEntry =
            BuildStackingSourceStatusEffect(
                statusId,
                sourceUnit.unit_id,
                grantPower,
                grantDurationTu,
                0
            );
        sourceUnit.SetStatusEffect(statusEntry);
    }

    private static int SaturatingAdd(int left, int right)
    {
        if (right > 0 && left > int.MaxValue - right)
            return int.MaxValue;
        return left + right;
    }

    private DicePoolRollResult RollConsumedStackDice(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition,
        StringName rollMode = default
    )
    {
        if (sourceUnit == null || effectDefinition == null)
        {
            return DicePoolRollResult.Empty;
        }
        StringName consumedId = ProgressionDataUtils.to_string_name(
            effectDefinition.ConsumedStatusId
        );
        int dicePerStack = Math.Max(effectDefinition.DicePerConsumedStack, 0);
        int diceSides = Math.Max(effectDefinition.DiceSidesPerStack, 0);
        if (
            consumedId == ""
            || dicePerStack <= 0
            || diceSides <= 0
            || !sourceUnit.HasStatusEffect(consumedId)
        )
        {
            return DicePoolRollResult.Empty;
        }
        BattleStatusEffectState statusEntry = sourceUnit.GetStatusEffect(consumedId);
        int stackCount = Math.Max(statusEntry?.stacks ?? 0, 0);
        if (stackCount <= 0)
        {
            return DicePoolRollResult.Empty;
        }
        sourceUnit.EraseStatusEffect(consumedId);
        return RollDicePool(
            dicePerStack * stackCount,
            diceSides,
            0,
            "consumed_stack_damage_dice",
            IsEmpty(rollMode) ? DamagePreviewRollModeRandom : rollMode
        );
    }
}
