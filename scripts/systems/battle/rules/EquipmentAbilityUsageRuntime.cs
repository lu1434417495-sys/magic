using Godot;
using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityUsageRuntime
{
    internal static readonly StringName PerActionTurnUseExhaustedReason =
        "equipment_skill_turn_use_exhausted";

    internal static bool IsAvailableForGrant(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentGrantedActionDefinition grant,
        int worldStep,
        BattleState battleState,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        out StringName disabledReason
    )
    {
        disabledReason = "";
        if (grant != null && binding != null)
        {
            int now = battleState?.timeline?.current_tu ?? 0;
            foreach (var profile in binding.GetProfiles<EquipmentSpatialProfileDefinition>())
                if (profile.EndSkillId == grant.SkillId && !BattleEquipmentSpatialRules.CanEndForm(unit, grant.SkillId, now))
                { disabledReason = "equipment_form_inactive"; return false; }
            foreach (var profile in binding.GetProfiles<EquipmentSpellAbsorptionProfileDefinition>())
            {
                if (profile.ReleaseSkillId != grant.SkillId) continue;
                var energy = unit?.EquipmentSpellAbsorptionState.Energy;
                bool available = energy != null && energy.Value > 0 && energy.ExpiresAtTu > now;
                if (available)
                {
                    available = false;
                    foreach (var active in unit.EquipmentSpellAbsorptionState.Sources)
                        if (active.SourceKey == energy.SourceKey && active.BindingId == binding.BindingId
                            && active.EquipmentInstanceId == source.SourceEquipmentInstanceId && active.Profile.ReleaseSkillId == grant.SkillId)
                        { available = true; break; }
                }
                if (!available) { disabledReason = "stored_spell_energy_unavailable"; return false; }
            }
        }
        if (
            !AvailabilityConditionsPass(
                grant?.AvailabilityConditions,
                unit,
                source,
                binding,
                battleState,
                bindingIndex,
                itemDefinitions
            )
        )
        {
            disabledReason = "equipment_skill_availability_blocked";
            return false;
        }
        if (unit?.EquipmentTemporalState.HasMovePreparation(grant.SkillId) == true)
        {
            disabledReason = "equipment_move_preparation_pending";
            return false;
        }
        if (!BattleEquipmentMovementFollowupRules.IsFollowupSkill(unit, grant.SkillId)
            && HasPerActionTurnUse(unit, source, grant))
        {
            disabledReason = PerActionTurnUseExhaustedReason;
            return false;
        }
        if (grant.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            BattleEquipmentUsageOwnerKey owner = ResolveOwner(
                unit,
                source,
                grant.UsageOwnerKind
            );
            StringName usageId = ResolveGrantedUsageAbilityId(grant);
            if (battleState == null || !owner.IsValid || usageId == "")
            {
                disabledReason = "equipment_skill_usage_unavailable";
                return false;
            }
            bool available = battleState.GetEquipmentPeriodUses(owner, usageId)
                < Math.Max(grant.MaxUsesPerPeriod, 1)
                || BattleEquipmentRetargetRules.CanBypassDesignationUsage(battleState, unit, grant.SkillId);
            if (!available)
                disabledReason = "equipment_skill_usage_exhausted";
            if (!available)
                return false;
        }
        else if (IsLimited(grant))
        {
            int periodIndex = ResolvePeriodIndex(grant.UsagePeriodKind, worldStep);
            if (periodIndex < 0)
            {
                disabledReason = "equipment_skill_usage_unavailable";
                return false;
            }

            EquipmentInstanceState instance = FindEquipmentInstance(
                unit,
                source?.SourceEquipmentInstanceId ?? new StringName("")
            );
            if (instance == null)
            {
                disabledReason = "equipment_skill_usage_unavailable";
                return false;
            }

            int usedCount = GetUsedCount(
                instance,
                ResolveGrantedUsageAbilityId(grant),
                grant.UsagePeriodKind,
                periodIndex
            );
            if (usedCount >= Math.Max(grant.MaxUsesPerPeriod, 1))
            {
                disabledReason = "equipment_skill_usage_exhausted";
                return false;
            }
        }
        return true;
    }

    private static bool AvailabilityConditionsPass(
        EquipmentConditionGroupDefinition group,
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        BattleState battleState,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    ) =>
        EvaluateAvailabilityConditions(
            group,
            unit,
            source,
            binding,
            battleState,
            bindingIndex,
            itemDefinitions
        ).Passed;

    /// <summary>
    /// Typed result of a grant's availability conditions. Fail and Unavailable both
    /// disable the grant with the same external reason
    /// (<c>equipment_skill_availability_blocked</c>); the distinction is diagnostic only.
    /// </summary>
    internal static EquipmentConditionResult EvaluateAvailabilityConditions(
        EquipmentConditionGroupDefinition group,
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        BattleState battleState,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        List<EquipmentConditionDiagnostic> diagnostics = null
    )
    {
        AvailabilityLeafEvaluator leaf = new(
            unit,
            source,
            binding,
            battleState,
            bindingIndex,
            itemDefinitions
        );
        return EquipmentAbilityConditionRules.Evaluate(group, ref leaf, diagnostics);
    }

    internal const string ReasonAvailabilityFactUnsupported = "fact_unsupported_in_availability";

    /// <summary>
    /// Granted-availability leaves: only the holder and explicitly supplied
    /// battle state and catalogs; no event facts or target roles.
    /// </summary>
    private readonly struct AvailabilityLeafEvaluator : IEquipmentConditionLeafEvaluator
    {
        private readonly BattleUnitState _unit;
        private readonly BattleEquipmentAbilitySourceReadView _source;
        private readonly EquipmentAbilityBindingDefinition _binding;
        private readonly BattleState _battleState;
        private readonly IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> _bindingIndex;
        private readonly IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions;

        internal AvailabilityLeafEvaluator(
            BattleUnitState unit,
            BattleEquipmentAbilitySourceReadView source,
            EquipmentAbilityBindingDefinition binding,
            BattleState battleState,
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
        )
        {
            _unit = unit;
            _source = source;
            _binding = binding;
            _battleState = battleState;
            _bindingIndex = bindingIndex;
            _itemDefinitions = itemDefinitions;
        }

        public EquipmentConditionResult HasEquipmentTag(HasEquipmentTagConditionPayloadDefinition payload) =>
            IsHolderSubject(payload.Subject)
                ? EquipmentAbilitySharedFacts.EquipmentTag(_unit, payload, _itemDefinitions)
                : EquipmentConditionResult.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectUnsupported, "subject");

        public EquipmentConditionResult HasStatus(HasStatusConditionPayloadDefinition payload)
        {
            if (!IsHolderSubject(payload.Subject))
                return EquipmentConditionResult.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectUnsupported, "subject");
            if (_unit == null)
                return EquipmentConditionResult.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectMissing, "subject");
            StringName statusId = NormalizeStringName(payload.StatusId);
            if (statusId == "")
                return EquipmentConditionResult.Unavailable(EquipmentAbilitySharedFacts.ReasonParameterMissing, "status_id");
            return EquipmentConditionResult.Of(_unit.HasStatusEffect(statusId));
        }

        /// <summary>
        /// <c>contains</c> is supported only as battle environment tag against a string
        /// literal; every other comparison reads two integers.
        /// </summary>
        public EquipmentConditionResult CompareFact(CompareFactConditionPayloadDefinition payload)
        {
            if (payload.Compare == "contains")
            {
                EquipmentAbilityFactQueryDefinition leftSet = payload.Left;
                EquipmentAbilityFactQueryDefinition rightValue = payload.Right;
                if (leftSet?.QueryKind != "fact" || leftSet.FactId != EquipmentAbilityFactKind.BattleEnvironmentTag)
                    return EquipmentConditionResult.Unavailable(ReasonAvailabilityFactUnsupported, "left");
                if (rightValue?.QueryKind != "literal" || rightValue.ValueKind != "string_name")
                    return EquipmentConditionResult.Unavailable(ReasonAvailabilityFactUnsupported, "right");
                EquipmentFactRead<IReadOnlyList<StringName>> tags =
                    EquipmentAbilitySharedFacts.BattleEnvironmentTags(_battleState);
                if (!tags.Available)
                    return EquipmentConditionResult.Unavailable(tags.Reason, "left");
                return EquipmentConditionResult.Of(
                    EquipmentAbilityConditionRules.SetContains(
                        tags.Value,
                        NormalizeStringName(rightValue.StringNameLiteral)
                    )
                );
            }
            EquipmentFactRead<int> left = ReadInt(payload.Left);
            if (!left.Available)
                return EquipmentConditionResult.Unavailable(left.Reason, "left");
            EquipmentFactRead<int> right = ReadInt(payload.Right);
            if (!right.Available)
                return EquipmentConditionResult.Unavailable(right.Reason, "right");
            return EquipmentConditionResult.Of(
                EquipmentAbilityConditionRules.CompareInt(left.Value, payload.Compare, right.Value)
            );
        }

        private EquipmentFactRead<int> ReadInt(EquipmentAbilityFactQueryDefinition query)
        {
            if (query == null)
                return EquipmentFactRead<int>.Unavailable(ReasonAvailabilityFactUnsupported);
            if (query.QueryKind == "literal")
                return EquipmentFactRead<int>.Of(EquipmentAbilityConditionRules.LiteralInt(query));
            if (query.QueryKind != "fact")
                return EquipmentFactRead<int>.Unavailable(ReasonAvailabilityFactUnsupported);
            if (query.FactId == EquipmentAbilityFactKind.CurrentTu)
                return EquipmentAbilitySharedFacts.CurrentTu(-1, _battleState);
            if (!IsHolderSubject(query.Subject))
                return EquipmentFactRead<int>.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectUnsupported);
            if (query.FactId == EquipmentAbilityFactKind.HpPercentBp)
                return EquipmentAbilitySharedFacts.HpPercentBp(_unit);
            if (query.FactId == EquipmentAbilityFactKind.EquipmentAbilityState)
            {
                return EquipmentAbilitySharedFacts.AbilityState(
                    _unit,
                    _source,
                    ResolveStateBinding(query.BindingId, _binding, _bindingIndex),
                    query
                );
            }
            if (query.FactId == EquipmentAbilityFactKind.StatusStacks)
            {
                return EquipmentAbilitySharedFacts.StatusStacks(
                    _unit,
                    query.StatusId,
                    query.RequireSourceUnitMatch,
                    _unit
                );
            }
            if (query.FactId == EquipmentAbilityFactKind.SourceStatusTotalStacks)
                return EquipmentAbilitySharedFacts.SourceStatusTotalStacks(_battleState, _unit, query.StatusId);
            if (query.FactId == EquipmentAbilityFactKind.SummonedUnitCount)
            {
                EquipmentSummonCountQuery summonQuery = EquipmentSummonCountQuery.From(query);
                // The holder is the only anchor this domain can resolve.
                if (summonQuery.HasRadius && !IsHolderSubject(summonQuery.AnchorSubject))
                    return EquipmentFactRead<int>.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectUnsupported);
                EquipmentAbilityBindingDefinition summonBinding = ResolveStateBinding(
                    query.BindingId,
                    _binding,
                    _bindingIndex
                );
                return EquipmentAbilitySharedFacts.SummonedUnitCount(
                    _battleState,
                    _unit,
                    _source?.SourceEquipmentInstanceId ?? new StringName(""),
                    summonBinding?.BindingId ?? summonQuery.BindingId,
                    summonQuery,
                    summonQuery.HasRadius ? _unit : null
                );
            }
            return EquipmentFactRead<int>.Unavailable(ReasonAvailabilityFactUnsupported);
        }
    }

    /// <summary>Subjects that name the holder in the availability and overlay domains.</summary>
    internal static bool IsHolderSubject(StringName subject)
    {
        StringName normalized = NormalizeStringName(subject ?? new StringName(""));
        return normalized == "" || normalized == "source" || normalized == "self" || normalized == "holder";
    }

    private static EquipmentAbilityBindingDefinition ResolveStateBinding(
        StringName bindingId,
        EquipmentAbilityBindingDefinition fallbackBinding,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex
    )
    {
        StringName normalizedBindingId = ProgressionDataUtils.to_string_name(bindingId);
        if (
            normalizedBindingId != ""
            && bindingIndex != null
            && bindingIndex.TryGetValue(normalizedBindingId, out EquipmentAbilityBindingDefinition binding)
            && binding != null
        )
        {
            return binding;
        }
        return fallbackBinding;
    }

    internal static bool IsFatalInterceptAttemptAvailable(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept,
        int worldStep,
        BattleState battleState
    )
    {
        if (
            unit == null
            || source == null
            || binding == null
            || intercept == null
            || binding.BindingId == ""
            || intercept.InterceptId == ""
            || intercept.MaxAttemptsPerPeriod <= 0
        )
        {
            return false;
        }

        if (intercept.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            BattleEquipmentUsageOwnerKey owner = ResolveOwner(unit, source);
            StringName usageId = BuildFatalInterceptUsageAbilityId(binding, intercept);
            return battleState != null
                && owner.IsValid
                && usageId != ""
                && battleState.GetEquipmentPeriodUses(owner, usageId)
                    < intercept.MaxAttemptsPerPeriod;
        }

        if (!EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(intercept.UsagePeriodKind))
            return false;
        int periodIndex = ResolvePeriodIndex(intercept.UsagePeriodKind, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            source.SourceEquipmentInstanceId
        );
        StringName abilityId = BuildFatalInterceptUsageAbilityId(binding, intercept);
        return periodIndex >= 0
            && instance != null
            && abilityId != ""
            && GetUsedCount(
                instance,
                abilityId,
                intercept.UsagePeriodKind,
                periodIndex
            ) < intercept.MaxAttemptsPerPeriod;
    }

    internal static bool TryCommitFatalInterceptAttempt(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept,
        int worldStep,
        BattleState battleState
    )
    {
        if (!IsFatalInterceptAttemptAvailable(
            unit,
            source,
            binding,
            intercept,
            worldStep,
            battleState
        ))
            return false;

        if (intercept.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            BattleEquipmentUsageOwnerKey owner = ResolveOwner(unit, source);
            StringName usageId = BuildFatalInterceptUsageAbilityId(binding, intercept);
            return battleState.TryCommitEquipmentPeriodUse(
                owner,
                usageId,
                intercept.MaxAttemptsPerPeriod,
                battleState?.timeline?.current_tu ?? 0,
                0
            );
        }

        int periodIndex = ResolvePeriodIndex(intercept.UsagePeriodKind, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            source.SourceEquipmentInstanceId
        );
        StringName abilityId = BuildFatalInterceptUsageAbilityId(binding, intercept);
        if (periodIndex < 0 || instance == null || abilityId == "")
            return false;
        instance.ability_usage_periods ??= new List<EquipmentAbilityUsagePeriodState>();
        EquipmentAbilityUsagePeriodState usage = FindUsagePeriod(
            instance,
            abilityId,
            intercept.UsagePeriodKind,
            periodIndex
        );
        if (usage == null)
        {
            instance.ability_usage_periods.Add(
                new EquipmentAbilityUsagePeriodState
                {
                    AbilityId = ToText(abilityId),
                    PeriodKind = ToPeriodKindText(intercept.UsagePeriodKind),
                    PeriodIndex = periodIndex,
                    UsedCount = 1,
                }
            );
            return true;
        }
        if (usage.UsedCount >= intercept.MaxAttemptsPerPeriod)
            return false;
        usage.UsedCount = Math.Min(usage.UsedCount + 1, intercept.MaxAttemptsPerPeriod);
        return true;
    }

    internal static int GetFatalInterceptAttemptUsedCount(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept,
        int worldStep,
        BattleState battleState
    )
    {
        if (unit == null || source == null || binding == null || intercept == null)
            return 0;
        if (intercept.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            BattleEquipmentUsageOwnerKey owner = ResolveOwner(unit, source);
            StringName usageId = BuildFatalInterceptUsageAbilityId(binding, intercept);
            return battleState == null || !owner.IsValid || usageId == ""
                ? 0
                : battleState.GetEquipmentPeriodUses(owner, usageId);
        }

        int periodIndex = ResolvePeriodIndex(intercept.UsagePeriodKind, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            source.SourceEquipmentInstanceId
        );
        StringName abilityId = BuildFatalInterceptUsageAbilityId(binding, intercept);
        return periodIndex < 0 || instance == null || abilityId == ""
            ? 0
            : GetUsedCount(instance, abilityId, intercept.UsagePeriodKind, periodIndex);
    }

    internal static bool TryCommitUsage(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        int worldStep,
        BattleState battleState = null
    )
    {
        if (
            unit == null
            || entry == null
            || entry.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill
        )
        {
            return false;
        }

        bool opportunityOwned = BattleEquipmentMovementFollowupRules.IsFollowupSkill(unit, entry.EntryRef.SkillId);
        if (!opportunityOwned && HasPerActionTurnUse(unit, entry))
            return false;

        bool committedPeriodUsage = false;
        if (
            EquipmentAbilityUsagePeriodKinds.IsLimited(entry.EquipmentUsagePeriodKind)
            && entry.EquipmentMaxUsesPerPeriod > 0
        )
        {
            bool bypassPeriod = entry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
                && ResolveOwner(unit, entry).IsValid
                && ResolveGrantedUsageAbilityId(entry) != ""
                && BattleEquipmentRetargetRules.CanBypassDesignationUsage(battleState, unit, entry.EntryRef.SkillId);
            if (!bypassPeriod && !TryCommitLimitedUsage(unit, entry, worldStep, battleState))
                return false;
            committedPeriodUsage = true;
        }

        // Movement followups have their own atomic action/form opportunity ledger.
        bool committedTurnUsage = opportunityOwned || TryCommitPerActionTurnUse(unit, entry);
        return committedPeriodUsage || committedTurnUsage;
    }

    private static bool TryCommitLimitedUsage(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        int worldStep,
        BattleState battleState
    )
    {
        if (entry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            BattleEquipmentUsageOwnerKey owner = ResolveOwner(unit, entry);
            StringName usageId = ResolveGrantedUsageAbilityId(entry);
            int maxUses = Math.Max(entry.EquipmentMaxUsesPerPeriod, 1);
            if (battleState == null || !owner.IsValid || usageId == "")
                return false;
            int currentTu = Math.Max(battleState.timeline?.current_tu ?? 0, 0);
            int cooldownTu = ResolveGrantedSkillCooldownTu(entry);
            if (!battleState.TryCommitEquipmentPeriodUse(
                owner,
                usageId,
                maxUses,
                currentTu,
                cooldownTu
            ))
                return false;
            StringName chargeKey = BuildPerBattleChargeKey(unit, entry);
            if (chargeKey != "")
                unit.SetPerBattleChargeTyped(
                    chargeKey,
                    Math.Max(maxUses - battleState.GetEquipmentPeriodUses(owner, usageId), 0)
                );
            return true;
        }

        int periodIndex = ResolvePeriodIndex(entry.EquipmentUsagePeriodKind, worldStep);
        if (periodIndex < 0)
            return false;

        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            entry.EntryRef.SourceEquipmentInstanceId
        );
        if (instance == null)
            return false;

        EquipmentAbilityUsagePeriodState usage = FindUsagePeriod(
            instance,
            ResolveGrantedUsageAbilityId(entry),
            entry.EquipmentUsagePeriodKind,
            periodIndex
        );
        if (usage == null)
        {
            instance.ability_usage_periods.Add(
                new EquipmentAbilityUsagePeriodState
                {
                    AbilityId = ToText(ResolveGrantedUsageAbilityId(entry)),
                    PeriodKind = ToPeriodKindText(entry.EquipmentUsagePeriodKind),
                    PeriodIndex = periodIndex,
                    UsedCount = 1,
                }
            );
            return true;
        }

        if (usage.UsedCount >= entry.EquipmentMaxUsesPerPeriod)
            return false;
        usage.UsedCount = Math.Min(usage.UsedCount + 1, entry.EquipmentMaxUsesPerPeriod);
        return true;
    }

    internal static int ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind kind, int worldStep) =>
        kind switch
        {
            EquipmentAbilityUsagePeriodKind.PerBattle => 0,
            EquipmentAbilityUsagePeriodKind.PerWorldDay => WorldTimeSystem.StepToDay(worldStep),
            EquipmentAbilityUsagePeriodKind.PerWorldMonth => WorldTimeSystem.StepToMonth(worldStep),
            _ => -1,
        };

    internal static EquipmentInstanceState FindEquipmentInstance(
        BattleUnitState unit,
        StringName instanceId
    )
    {
        StringName normalizedInstanceId = ProgressionDataUtils.to_string_name(instanceId);
        EquipmentState equipment = unit?.GetEquipmentView();
        if (equipment == null || normalizedInstanceId == "")
            return null;

        foreach (StringName entrySlotId in equipment.GetEntrySlotIdsTyped())
        {
            EquipmentEntryState entry = equipment.GetEntry(entrySlotId);
            if (entry != null && entry.instance_id == normalizedInstanceId)
                return entry.GetEquipmentInstance();
        }
        return null;
    }

    internal static int GetUsedCount(
        EquipmentInstanceState instance,
        StringName abilityId,
        EquipmentAbilityUsagePeriodKind periodKind,
        int periodIndex
    )
    {
        EquipmentAbilityUsagePeriodState usage = FindUsagePeriod(
            instance,
            abilityId,
            periodKind,
            periodIndex
        );
        return Math.Max(usage?.UsedCount ?? 0, 0);
    }

    internal static StringName ResolveGrantedUsageAbilityId(
        EquipmentGrantedActionDefinition grant
    )
    {
        if (grant == null)
            return "";
        return grant.UsageGroupId != "" ? grant.UsageGroupId : grant.GrantedActionId;
    }

    internal static StringName ResolveGrantedUsageAbilityId(BattleAvailableSkillEntry entry)
    {
        if (entry == null)
            return "";
        return entry.EquipmentUsageGroupId != ""
            ? entry.EquipmentUsageGroupId
            : entry.EquipmentGrantedActionId;
    }

    internal static int GetPerBattleCooldownRemainingTu(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentGrantedActionDefinition grant,
        BattleState battleState
    )
    {
        if (
            grant?.UsagePeriodKind != EquipmentAbilityUsagePeriodKind.PerBattle
            || battleState == null
        )
        {
            return 0;
        }
        BattleEquipmentUsageOwnerKey owner = ResolveOwner(
            unit,
            source,
            grant.UsageOwnerKind
        );
        StringName usageId = ResolveGrantedUsageAbilityId(grant);
        if (!owner.IsValid || usageId == "")
            return 0;
        return battleState.GetEquipmentPeriodCooldownRemainingTu(
            owner,
            usageId,
            Math.Max(battleState.timeline?.current_tu ?? 0, 0)
        );
    }

    internal static int GetPerBattleCooldownRemainingTu(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        BattleState battleState
    )
    {
        if (
            entry?.EquipmentUsagePeriodKind != EquipmentAbilityUsagePeriodKind.PerBattle
            || battleState == null
        )
        {
            return 0;
        }
        BattleEquipmentUsageOwnerKey owner = ResolveOwner(unit, entry);
        StringName usageId = ResolveGrantedUsageAbilityId(entry);
        if (!owner.IsValid || usageId == "")
            return 0;
        return battleState.GetEquipmentPeriodCooldownRemainingTu(
            owner,
            usageId,
            Math.Max(battleState.timeline?.current_tu ?? 0, 0)
        );
    }

    private static int ResolveGrantedSkillCooldownTu(BattleAvailableSkillEntry entry)
    {
        if (entry?.SkillDefinition == null)
            return 0;
        SkillEffectiveCombatDefinition effective =
            SkillEffectiveCombatDefinition.BuildUncached(
                entry.SkillDefinition,
                Math.Max(entry.SkillLevel, 0)
            );
        return Math.Max(effective.ResourceCosts.CooldownTu, 0);
    }

    private static bool IsLimited(EquipmentGrantedActionDefinition grant) =>
        grant != null
        && EquipmentAbilityUsagePeriodKinds.IsLimited(grant.UsagePeriodKind)
        && grant.MaxUsesPerPeriod > 0;

    private static bool HasPerActionTurnUse(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentGrantedActionDefinition grant
    )
    {
        StringName chargeKey = BuildPerActionTurnUseKey(unit, source, grant);
        return unit != null && chargeKey != "" && unit.HasPerTurnChargeTyped(chargeKey);
    }

    private static bool HasPerActionTurnUse(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        StringName chargeKey = BuildPerActionTurnUseKey(unit, entry);
        return unit != null && chargeKey != "" && unit.HasPerTurnChargeTyped(chargeKey);
    }

    private static bool TryCommitPerActionTurnUse(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        StringName chargeKey = BuildPerActionTurnUseKey(unit, entry);
        if (unit == null || chargeKey == "" || unit.HasPerTurnChargeTyped(chargeKey))
            return false;
        unit.SetPerTurnChargeTyped(chargeKey, 1);
        return true;
    }

    private static StringName BuildPerBattleChargeKey(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentGrantedActionDefinition grant
    )
    {
        StringName usageAbilityId = ResolveGrantedUsageAbilityId(grant);
        if (source == null || usageAbilityId == "")
            return "";
        string ownerSourceKey = ResolveOwner(
            unit,
            source,
            grant.UsageOwnerKind
        ).StableKey;
        if (string.IsNullOrEmpty(ownerSourceKey))
            return "";
        return new StringName(
            $"equipment_skill:{ownerSourceKey}:{usageAbilityId}"
        );
    }

    private static StringName BuildFatalInterceptUsageAbilityId(
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept
    )
    {
        if (binding?.BindingId == "" || intercept?.InterceptId == "")
            return "";
        return new StringName(
            $"fatal_intercept:{binding.BindingId}:{intercept.InterceptId}"
        );
    }

    private static StringName BuildPerBattleChargeKey(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        StringName usageAbilityId = ResolveGrantedUsageAbilityId(entry);
        if (entry?.EntryRef == null || usageAbilityId == "")
            return "";
        string ownerSourceKey = ResolveOwner(unit, entry).StableKey;
        if (string.IsNullOrEmpty(ownerSourceKey))
            return "";
        return new StringName(
            $"equipment_skill:{ownerSourceKey}:{usageAbilityId}"
        );
    }

    private static StringName BuildPerActionTurnUseKey(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentGrantedActionDefinition grant
    )
    {
        if (source == null || grant == null || grant.GrantedActionId == "")
            return "";
        string ownerSourceKey = ResolveOwner(
            unit,
            source,
            grant.UsageOwnerKind
        ).StableKey;
        if (string.IsNullOrEmpty(ownerSourceKey))
            return "";
        return new StringName(
            $"equipment_skill_turn_use:{ownerSourceKey}:{grant.GrantedActionId}"
        );
    }

    private static StringName BuildPerActionTurnUseKey(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        if (entry?.EntryRef == null || entry.EquipmentGrantedActionId == "")
            return "";
        string ownerSourceKey = ResolveOwner(unit, entry).StableKey;
        if (string.IsNullOrEmpty(ownerSourceKey))
            return "";
        return new StringName(
            $"equipment_skill_turn_use:{ownerSourceKey}:{entry.EquipmentGrantedActionId}"
        );
    }

    internal static BattleEquipmentUsageOwnerKey ResolveOwner(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityUsageOwnerKind usageOwnerKind =
            EquipmentAbilityUsageOwnerKind.EquipmentInstance
    )
    {
        if (source == null)
            return default;
        if (
            usageOwnerKind == EquipmentAbilityUsageOwnerKind.GearSetBattle
            && source.SourceKind
                == EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold
        )
            return BattleEquipmentUsageOwnerKey.GearSetBattle(
                unit?.unit_id ?? new StringName(""),
                source.GearSetId
            );
        StringName ownerSourceKey = source.SourceEquipmentInstanceId;
        if (ownerSourceKey == "")
            ownerSourceKey = source.EffectiveInstanceKey;
        if (ownerSourceKey == "")
            ownerSourceKey = source.EquipmentDefId;
        return BattleEquipmentUsageOwnerKey.EquipmentInstance(ownerSourceKey);
    }

    internal static BattleEquipmentUsageOwnerKey ResolveOwner(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        if (entry?.EntryRef == null)
            return default;
        if (
            entry.EquipmentUsageOwnerKind
                == EquipmentAbilityUsageOwnerKind.GearSetBattle
            && entry.EquipmentGearSetId != ""
        )
            return BattleEquipmentUsageOwnerKey.GearSetBattle(
                unit?.unit_id ?? new StringName(""),
                entry.EquipmentGearSetId
            );
        StringName ownerSourceKey = entry.EntryRef.SourceEquipmentInstanceId;
        if (ownerSourceKey == "")
            ownerSourceKey = entry.EntryRef.SourceEquipmentEffectiveInstanceKey;
        return BattleEquipmentUsageOwnerKey.EquipmentInstance(ownerSourceKey);
    }

    private static EquipmentAbilityUsagePeriodState FindUsagePeriod(
        EquipmentInstanceState instance,
        StringName abilityId,
        EquipmentAbilityUsagePeriodKind periodKind,
        int periodIndex
    )
    {
        if (
            instance?.ability_usage_periods == null
            || abilityId == ""
            || periodIndex < 0
            || !EquipmentAbilityUsagePeriodKinds.IsLimited(periodKind)
        )
        {
            return null;
        }

        string abilityText = ToText(abilityId);
        string periodKindText = ToPeriodKindText(periodKind);
        foreach (EquipmentAbilityUsagePeriodState usage in instance.ability_usage_periods)
        {
            if (
                usage != null
                && string.Equals(usage.AbilityId ?? "", abilityText, StringComparison.Ordinal)
                && string.Equals(usage.PeriodKind ?? "", periodKindText, StringComparison.Ordinal)
                && usage.PeriodIndex == periodIndex
            )
            {
                return usage;
            }
        }
        return null;
    }

    private static StringName NormalizeStringName(StringName value) =>
        ProgressionDataUtils.to_string_name(value);

    private static string ToPeriodKindText(EquipmentAbilityUsagePeriodKind kind) =>
        EquipmentAbilityUsagePeriodKinds.ToStringName(kind).ToString();

    private static string ToText(StringName value) =>
        ProgressionDataUtils.to_string_name(value).ToString();
}
