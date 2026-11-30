using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentAbilityConditionEvaluator
{
    private Func<IReadOnlyDictionary<StringName, ItemDefinition>> _getItemDefinitions;
    private BattleEquipmentTargetMarkResolver _targetMarkResolver;
    private BattleEquipmentAbilityStateResolver _abilityStateResolver;

    internal void Setup(
        Func<IReadOnlyDictionary<StringName, ItemDefinition>> getItemDefinitions,
        BattleEquipmentTargetMarkResolver targetMarkResolver,
        BattleEquipmentAbilityStateResolver abilityStateResolver
    )
    {
        _getItemDefinitions = getItemDefinitions;
        _targetMarkResolver = targetMarkResolver;
        _abilityStateResolver = abilityStateResolver;
    }

    internal void DisposeRuntime()
    {
        _getItemDefinitions = null;
        _targetMarkResolver = null;
        _abilityStateResolver = null;
    }

    internal const string ReasonQueryMissing = "query_missing";
    internal const string ReasonFactUnsupported = "fact_unsupported";
    internal const string ReasonCompareOperandUnsupported = "compare_operand_unsupported";
    internal const string ReasonTargetMarkMissing = "target_mark_missing";
    internal const string ReasonSourceBindingMissing = "source_binding_missing";

    private static readonly StringName QueryKindFact = "fact";
    private static readonly StringName QueryKindLiteral = "literal";
    private static readonly StringName ValueKindStringName = "string_name";

    /// <summary>Only Pass enables the reaction or action; Fail and Unavailable both block.</summary>
    internal bool ConditionGroupPasses(
        EquipmentConditionGroupDefinition group,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext = default,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding = default,
        BattleState fallbackBattleState = null
    ) =>
        EvaluateConditionGroup(
            group,
            sourceUnit,
            targetUnit,
            factContext,
            activeBinding,
            fallbackBattleState: fallbackBattleState
        ).Passed;

    /// <summary>
    /// Typed reaction-domain result. Live facts read the context's injected battle state
    /// and are re-read on every call; event facts come from the captured event values.
    /// Target-mark and nearby-count facts alone may use the caller's explicit fallback state.
    /// </summary>
    internal EquipmentConditionResult EvaluateConditionGroup(
        EquipmentConditionGroupDefinition group,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext = default,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding = default,
        List<EquipmentConditionDiagnostic> diagnostics = null,
        BattleState fallbackBattleState = null
    )
    {
        ReactionLeafEvaluator leaf = new(
            this,
            sourceUnit,
            targetUnit,
            factContext,
            activeBinding,
            fallbackBattleState
        );
        return EquipmentAbilityConditionRules.Evaluate(group, ref leaf, diagnostics);
    }

    /// <summary>Reaction-domain leaves: event facts, live battle reads and both event roles.</summary>
    private readonly struct ReactionLeafEvaluator : IEquipmentConditionLeafEvaluator
    {
        private readonly BattleEquipmentAbilityConditionEvaluator _evaluator;
        private readonly BattleUnitState _sourceUnit;
        private readonly BattleUnitState _targetUnit;
        private readonly EquipmentAbilityFactContext _factContext;
        private readonly BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding _activeBinding;
        private readonly BattleState _fallbackBattleState;

        internal ReactionLeafEvaluator(
            BattleEquipmentAbilityConditionEvaluator evaluator,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            EquipmentAbilityFactContext factContext,
            BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
            BattleState fallbackBattleState
        )
        {
            _evaluator = evaluator;
            _sourceUnit = sourceUnit;
            _targetUnit = targetUnit;
            _factContext = factContext;
            _activeBinding = activeBinding;
            _fallbackBattleState = fallbackBattleState;
        }

        public EquipmentConditionResult CompareFact(CompareFactConditionPayloadDefinition payload) =>
            _evaluator.CompareFact(
                payload,
                _sourceUnit,
                _targetUnit,
                _factContext,
                _activeBinding,
                _fallbackBattleState
            );

        public EquipmentConditionResult HasStatus(HasStatusConditionPayloadDefinition payload) =>
            HasStatusResult(
                payload,
                _sourceUnit,
                _targetUnit,
                _factContext,
                _activeBinding
            );

        public EquipmentConditionResult HasEquipmentTag(HasEquipmentTagConditionPayloadDefinition payload) =>
            EquipmentAbilitySharedFacts.EquipmentTag(
                BattleEquipmentAbilityRuntimeService.ResolveSubject(payload.Subject, _sourceUnit, _targetUnit),
                payload,
                _evaluator._getItemDefinitions?.Invoke()
            );
    }

    /// <summary>
    /// The subject holds the status (stacks &gt; 0). With <c>RequireSourceBindingMatch</c>
    /// the status must also come from this binding's source, and a temporally bound status
    /// must still be inside its lifetime.
    /// </summary>
    private static EquipmentConditionResult HasStatusResult(
        HasStatusConditionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding
    )
    {
        BattleUnitState subject = BattleEquipmentAbilityRuntimeService.ResolveSubject(payload.Subject, sourceUnit, targetUnit);
        if (subject == null)
        {
            return EquipmentConditionResult.Unavailable(
                EquipmentAbilitySharedFacts.ReasonSubjectMissing,
                "subject"
            );
        }
        StringName statusId = ProgressionDataUtils.to_string_name(payload.StatusId);
        if (statusId == "")
        {
            return EquipmentConditionResult.Unavailable(
                EquipmentAbilitySharedFacts.ReasonParameterMissing,
                "status_id"
            );
        }
        BattleStatusEffectState status = subject.GetStatusEffect(statusId);
        if (status == null || status.stacks <= 0)
            return EquipmentConditionResult.Fail;
        if (!payload.RequireSourceBindingMatch)
            return EquipmentConditionResult.Pass;
        if (sourceUnit == null || activeBinding.Binding == null || activeBinding.Source == null)
            return EquipmentConditionResult.Unavailable(ReasonSourceBindingMissing);
        if (
            status.source_provenance_unit_id != sourceUnit.unit_id
            || status.source_provenance_binding_id != activeBinding.Binding.BindingId
            || status.source_provenance_effective_key != activeBinding.Source.EffectiveInstanceKey
            || BattleEquipmentAbilitySourceState.ToSourceKind(
                status.source_provenance_source_kind
            ) != activeBinding.Source.SourceKind
        )
        {
            return EquipmentConditionResult.Fail;
        }

        bool requiresTemporalLifetime = false;
        foreach (
            EquipmentTemporalProfileDefinition profile
            in activeBinding.Binding.GetProfiles<EquipmentTemporalProfileDefinition>()
                ?? Array.Empty<EquipmentTemporalProfileDefinition>()
        )
        {
            if (profile.RequiredStatusId == statusId)
            {
                requiresTemporalLifetime = true;
                break;
            }
        }
        if (!requiresTemporalLifetime)
            return EquipmentConditionResult.Pass;

        EquipmentFactRead<int> currentTu = EquipmentAbilitySharedFacts.CurrentTu(
            factContext.Events.EventTu,
            factContext.BattleState
        );
        if (!currentTu.Available)
            return EquipmentConditionResult.Unavailable(currentTu.Reason);
        foreach (EquipmentBoundStatus bound in sourceUnit.EquipmentTemporalState.BoundStatuses.Values)
        {
            if (
                bound.StatusId == statusId
                && bound.BindingId == activeBinding.Binding.BindingId
                && bound.EffectiveKey == activeBinding.Source.EffectiveInstanceKey
                && bound.SourceKind == activeBinding.Source.SourceKind
            )
            {
                return EquipmentConditionResult.Of(currentTu.Value < bound.ExpiresAtTu);
            }
        }
        return EquipmentConditionResult.Fail;
    }

    /// <summary>
    /// <c>contains</c> tests a set fact against a string; the integer operators compare two
    /// integer reads; <c>eq</c> falls back to string equality when either side is not an
    /// integer. Any unreadable operand makes the leaf Unavailable.
    /// </summary>
    private EquipmentConditionResult CompareFact(
        CompareFactConditionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        BattleState fallbackBattleState
    )
    {
        if (payload.Compare == "contains")
        {
            EquipmentFactRead<IReadOnlyList<StringName>> set =
                ReadFactStringNameSet(payload.Left, sourceUnit, targetUnit, factContext);
            if (!set.Available)
                return EquipmentConditionResult.Unavailable(set.Reason, "left");
            EquipmentFactRead<StringName> value =
                ReadFactStringName(payload.Right, sourceUnit, targetUnit, factContext);
            if (!value.Available)
                return EquipmentConditionResult.Unavailable(value.Reason, "right");
            return EquipmentConditionResult.Of(
                EquipmentAbilityConditionRules.SetContains(set.Value, value.Value)
            );
        }
        IntRead left = ReadFactInt(payload.Left, sourceUnit, targetUnit, factContext, activeBinding, fallbackBattleState);
        IntRead right = ReadFactInt(payload.Right, sourceUnit, targetUnit, factContext, activeBinding, fallbackBattleState);
        if (left.Status == IntReadStatus.Value && right.Status == IntReadStatus.Value)
        {
            return EquipmentConditionResult.Of(
                EquipmentAbilityConditionRules.CompareInt(left.Value, payload.Compare, right.Value)
            );
        }
        if (left.Status == IntReadStatus.Unavailable)
            return EquipmentConditionResult.Unavailable(left.Reason, "left");
        if (right.Status == IntReadStatus.Unavailable)
            return EquipmentConditionResult.Unavailable(right.Reason, "right");
        if (payload.Compare == "eq")
        {
            EquipmentFactRead<StringName> leftValue =
                ReadFactStringName(payload.Left, sourceUnit, targetUnit, factContext);
            if (!leftValue.Available)
                return EquipmentConditionResult.Unavailable(leftValue.Reason, "left");
            EquipmentFactRead<StringName> rightValue =
                ReadFactStringName(payload.Right, sourceUnit, targetUnit, factContext);
            if (!rightValue.Available)
                return EquipmentConditionResult.Unavailable(rightValue.Reason, "right");
            return EquipmentConditionResult.Of(
                EquipmentAbilityConditionRules.StringNamesEqual(leftValue.Value, rightValue.Value)
            );
        }
        return EquipmentConditionResult.Unavailable(
            ReasonCompareOperandUnsupported,
            left.Status == IntReadStatus.NotInteger ? "left" : "right"
        );
    }

    private enum IntReadStatus : byte
    {
        Value,
        Unavailable,
        /// <summary>The query is not an integer fact or literal (string, set or unknown).</summary>
        NotInteger,
    }

    private readonly struct IntRead
    {
        internal readonly IntReadStatus Status;
        internal readonly int Value;
        internal readonly string Reason;

        private IntRead(IntReadStatus status, int value, string reason)
        {
            Status = status;
            Value = value;
            Reason = reason ?? "";
        }

        internal static IntRead Of(int value) => new(IntReadStatus.Value, value, "");

        internal static IntRead Missing(string reason) => new(IntReadStatus.Unavailable, 0, reason);

        internal static readonly IntRead NotInteger = new(IntReadStatus.NotInteger, 0, ReasonFactUnsupported);

        internal static IntRead From(EquipmentFactRead<int> read) =>
            read.Available ? Of(read.Value) : Missing(read.Reason);
    }

    /// <summary>
    /// Integer value of a fact or literal query for use sites outside conditions
    /// (<c>heal_from_fact</c> amounts, dice count bonuses). False when the value cannot be
    /// read or the query is not an integer.
    /// </summary>
    internal bool TryResolveFactInt(
        EquipmentAbilityFactQueryDefinition query,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        out int value,
        BattleState fallbackBattleState = null
    )
    {
        IntRead read = ReadFactInt(query, sourceUnit, targetUnit, factContext, activeBinding, fallbackBattleState);
        value = read.Value;
        return read.Status == IntReadStatus.Value;
    }

    private IntRead ReadFactInt(
        EquipmentAbilityFactQueryDefinition query,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        BattleState fallbackBattleState
    )
    {
        if (query == null)
            return IntRead.Missing(ReasonQueryMissing);
        if (query.QueryKind == QueryKindLiteral)
        {
            return query.ValueKind == ValueKindStringName
                ? IntRead.NotInteger
                : IntRead.Of(EquipmentAbilityConditionRules.LiteralInt(query));
        }
        if (query.QueryKind != QueryKindFact)
            return IntRead.NotInteger;
        EquipmentAbilityEventFacts events = factContext.Events;
        if (query.FactId == EquipmentAbilityFactKind.CriticalHit)
            return IntRead.Of(events.CriticalHit ? 1 : 0);
        if (query.FactId == EquipmentAbilityFactKind.CurrentTu)
        {
            return IntRead.From(
                EquipmentAbilitySharedFacts.CurrentTu(events.EventTu, factContext.BattleState)
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.CurrentActionPoints)
        {
            BattleUnitState apSubject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            return apSubject == null
                ? IntRead.Missing(EquipmentAbilitySharedFacts.ReasonSubjectMissing)
                : IntRead.Of(Math.Max(apSubject.GetCurrentAp(), 0));
        }
        if (query.FactId == EquipmentAbilityFactKind.KillSourceIsAttack)
        {
            return IntRead.Of(
                events.KillProvenance.IsAttack && events.KillProvenance.IncludesWeaponDamage
                    ? 1
                    : 0
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.KillSourceEquipmentInstanceMatches)
        {
            StringName sourceEquipmentInstanceId =
                activeBinding.Source?.SourceEquipmentInstanceId ?? new StringName("");
            return IntRead.Of(
                sourceEquipmentInstanceId != ""
                && events.KillProvenance.SourceEquipmentInstanceId == sourceEquipmentInstanceId
                    ? 1
                    : 0
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.KillSourceBindingMatches)
        {
            StringName bindingId = activeBinding.Binding?.BindingId ?? new StringName("");
            return IntRead.Of(
                bindingId != "" && events.KillProvenance.SourceBindingId == bindingId ? 1 : 0
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.HpDamage)
            return IntRead.Of(Math.Max(events.HpDamage, 0));
        if (query.FactId == EquipmentAbilityFactKind.OriginalTypeHpDamage)
            return IntRead.Of(Math.Max(events.OriginalTypeHpDamage, 0));
        if (query.FactId == EquipmentAbilityFactKind.RawDamage)
            return IntRead.Of(Math.Max(events.RawDamage, 0));
        if (query.FactId == EquipmentAbilityFactKind.HpBefore)
            return IntRead.Of(Math.Max(events.HpBefore, 0));
        if (query.FactId == EquipmentAbilityFactKind.IsEquipmentGenerated)
            return IntRead.Of(events.IsEquipmentGenerated ? 1 : 0);
        if (query.FactId == EquipmentAbilityFactKind.IsSelfDamage)
            return IntRead.Of(events.IsSelfDamage ? 1 : 0);
        if (query.FactId == EquipmentAbilityFactKind.IsOpposingFaction)
        {
            return IntRead.Of(
                sourceUnit != null
                && targetUnit != null
                && sourceUnit.faction_id != ""
                && targetUnit.faction_id != ""
                && sourceUnit.faction_id != targetUnit.faction_id
                    ? 1
                    : 0
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.SkillDamagedTargetCount)
            return IntRead.Of(Math.Max(events.SkillDamagedTargetCount, 0));
        if (query.FactId == EquipmentAbilityFactKind.SkillKilledTargetCount)
            return IntRead.Of(Math.Max(events.SkillKilledTargetCount, 0));
        if (query.FactId == EquipmentAbilityFactKind.SkillHpDamageDealt)
            return IntRead.Of(Math.Max(events.SkillHpDamageDealt, 0));
        if (query.FactId == EquipmentAbilityFactKind.SkillUnmovedTargetCount)
            return IntRead.Of(Math.Max(events.SkillUnmovedTargetCount, 0));
        if (query.FactId == EquipmentAbilityFactKind.BodySize)
        {
            BattleUnitState bodySizeSubject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            return bodySizeSubject == null
                ? IntRead.Missing(EquipmentAbilitySharedFacts.ReasonSubjectMissing)
                : IntRead.Of(Math.Max(bodySizeSubject.GetBodySize(), 0));
        }
        if (query.FactId == EquipmentAbilityFactKind.AttributeValue)
        {
            BattleUnitState attributeSubject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            StringName attributeId = ProgressionDataUtils.to_string_name(query.AttributeId);
            if (attributeSubject == null)
                return IntRead.Missing(EquipmentAbilitySharedFacts.ReasonSubjectMissing);
            if (attributeSubject.attribute_snapshot == null)
                return IntRead.Missing(EquipmentAbilitySharedFacts.ReasonAttributeSnapshotMissing);
            if (attributeId == "")
                return IntRead.Missing(EquipmentAbilitySharedFacts.ReasonParameterMissing);
            return IntRead.Of(attributeSubject.attribute_snapshot.GetValue(attributeId));
        }
        if (query.FactId == EquipmentAbilityFactKind.EquipmentAbilityState)
        {
            return IntRead.From(
                EquipmentAbilitySharedFacts.AbilityState(
                    BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit),
                    activeBinding.Source,
                    _abilityStateResolver.ResolveStateBinding(
                        activeBinding,
                        activeBinding.Binding,
                        query.BindingId
                    ),
                    query
                )
            );
        }
        if (
            query.FactId == EquipmentAbilityFactKind.EquipmentTargetMarkMatches
            || query.FactId == EquipmentAbilityFactKind.EquipmentTargetMarkStacks
        )
        {
            if (
                !_targetMarkResolver.TryResolveEquipmentTargetMark(
                    query,
                    sourceUnit,
                    targetUnit,
                    factContext.BattleState ?? fallbackBattleState,
                    activeBinding,
                    out BattleEquipmentTargetMarkState mark
                )
            )
            {
                return IntRead.Missing(ReasonTargetMarkMissing);
            }
            BattleUnitState markSubject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            bool subjectMatches = markSubject != null && mark.TargetUnitId == markSubject.unit_id;
            if (query.FactId == EquipmentAbilityFactKind.EquipmentTargetMarkMatches)
                return IntRead.Of(subjectMatches ? 1 : 0);
            return IntRead.Of(markSubject == null || subjectMatches ? Math.Max(mark.Stacks, 0) : 0);
        }
        if (query.FactId == EquipmentAbilityFactKind.ExpiredTargetMarkMatches)
        {
            BattleEquipmentTargetMarkState expiredMark = events.ExpiredTargetMark;
            StringName bindingId = ProgressionDataUtils.to_string_name(query.BindingId);
            StringName stateKey = ProgressionDataUtils.to_string_name(query.StateKey);
            BattleUnitState expiredSubject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            return IntRead.Of(
                expiredMark?.IsValid == true
                && expiredMark.SourceUnitId == (sourceUnit?.unit_id ?? new StringName(""))
                && expiredMark.SourceEquipmentInstanceId
                    == (activeBinding.Source?.SourceEquipmentInstanceId ?? new StringName(""))
                && (bindingId == "" || expiredMark.BindingId == bindingId)
                && (stateKey == "" || expiredMark.StateKey == stateKey)
                && (expiredSubject == null || expiredMark.TargetUnitId == expiredSubject.unit_id)
                    ? 1
                    : 0
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.StatusStacks)
        {
            return IntRead.From(
                EquipmentAbilitySharedFacts.StatusStacks(
                    BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit),
                    query.StatusId,
                    query.RequireSourceUnitMatch,
                    sourceUnit
                )
            );
        }
        if (
            query.FactId == EquipmentAbilityFactKind.NearbyEnemyCount
            || query.FactId == EquipmentAbilityFactKind.NearbyUnitCount
            || query.FactId == EquipmentAbilityFactKind.NearbyAllyCount
        )
        {
            BattleUnitState nearbySubject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            if (nearbySubject == null)
                return IntRead.Missing(EquipmentAbilitySharedFacts.ReasonSubjectMissing);
            // These facts retain the caller's explicit fallback; shared facts remain context-only.
            BattleState state =
                factContext.BattleState
                ?? fallbackBattleState;
            if (state == null)
                return IntRead.Missing(EquipmentAbilitySharedFacts.ReasonBattleStateMissing);
            int radius = Math.Max(query.IntLiteral, 0);
            if (query.FactId == EquipmentAbilityFactKind.NearbyUnitCount)
                return IntRead.Of(CountNearbyLivingUnits(state, nearbySubject, radius));
            if (query.FactId == EquipmentAbilityFactKind.NearbyAllyCount)
                return IntRead.Of(CountNearbyLivingAllies(state, nearbySubject, radius));
            return IntRead.Of(CountNearbyLivingEnemies(state, nearbySubject, radius));
        }
        if (query.FactId == EquipmentAbilityFactKind.UnitDistance)
        {
            if (sourceUnit == null || targetUnit == null)
                return IntRead.Missing(EquipmentAbilitySharedFacts.ReasonSubjectMissing);
            return IntRead.Of(BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, targetUnit));
        }
        if (query.FactId == EquipmentAbilityFactKind.SourceStatusTotalStacks)
        {
            return IntRead.From(
                EquipmentAbilitySharedFacts.SourceStatusTotalStacks(
                    factContext.BattleState,
                    BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit),
                    query.StatusId
                )
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.SummonedUnitCount)
        {
            EquipmentSummonCountQuery summonQuery = EquipmentSummonCountQuery.From(query);
            EquipmentAbilityBindingDefinition summonBinding = _abilityStateResolver.ResolveStateBinding(
                activeBinding,
                activeBinding.Binding,
                query.BindingId
            );
            return IntRead.From(
                EquipmentAbilitySharedFacts.SummonedUnitCount(
                    factContext.BattleState,
                    BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit),
                    activeBinding.Source?.SourceEquipmentInstanceId ?? new StringName(""),
                    summonBinding?.BindingId ?? summonQuery.BindingId,
                    summonQuery,
                    summonQuery.HasRadius
                        ? BattleEquipmentAbilityRuntimeService.ResolveSubject(summonQuery.AnchorSubject, sourceUnit, targetUnit)
                        : null
                )
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.HpBeforePercentBp)
        {
            BattleUnitState beforeSubject =
                BattleEquipmentAbilityRuntimeService.ResolveSubject(
                    query.Subject,
                    sourceUnit,
                    targetUnit
                );
            if (beforeSubject == null)
                return IntRead.Missing(EquipmentAbilitySharedFacts.ReasonSubjectMissing);
            int beforeMaxHp = Math.Max(
                beforeSubject.attribute_snapshot?.GetValue(AttributeService.HP_MAX) ?? 0,
                1
            );
            return IntRead.Of(
                (int)Math.Clamp(
                    (long)events.HpBefore * 10000L / beforeMaxHp,
                    0L,
                    10000L
                )
            );
        }
        if (query.FactId == EquipmentAbilityFactKind.HpPercentBp)
        {
            return IntRead.From(
                EquipmentAbilitySharedFacts.HpPercentBp(
                    BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit)
                )
            );
        }
        return IntRead.NotInteger;
    }

    private static int CountNearbyLivingEnemies(
        BattleState state,
        BattleUnitState sourceUnit,
        int radius
    )
    {
        if (state == null || sourceUnit == null || radius < 0)
            return 0;
        int count = 0;
        foreach (BattleUnitState candidate in state.EnumerateUnitsReadOnly())
        {
            if (
                candidate == null
                || !candidate.IsAlive()
                || candidate.unit_id == sourceUnit.unit_id
                || candidate.faction_id == sourceUnit.faction_id
            )
            {
                continue;
            }
            if (BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, candidate) <= radius)
                count++;
        }
        return count;
    }

    private static int CountNearbyLivingAllies(
        BattleState state,
        BattleUnitState sourceUnit,
        int radius
    )
    {
        if (state == null || sourceUnit == null || radius < 0)
            return 0;
        int count = 0;
        foreach (BattleUnitState candidate in state.EnumerateUnitsReadOnly())
        {
            if (
                candidate == null
                || !candidate.IsAlive()
                || candidate.unit_id == sourceUnit.unit_id
                || candidate.faction_id != sourceUnit.faction_id
            )
            {
                continue;
            }
            if (BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, candidate) <= radius)
                count++;
        }
        return count;
    }

    private static int CountNearbyLivingUnits(
        BattleState state,
        BattleUnitState sourceUnit,
        int radius
    )
    {
        if (state == null || sourceUnit == null || radius < 0)
            return 0;
        int count = 0;
        foreach (BattleUnitState candidate in state.EnumerateUnitsReadOnly())
        {
            if (
                candidate == null
                || !candidate.IsAlive()
                || candidate.unit_id == sourceUnit.unit_id
            )
            {
                continue;
            }
            if (BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, candidate) <= radius)
                count++;
        }
        return count;
    }

    private EquipmentFactRead<IReadOnlyList<StringName>> ReadFactStringNameSet(
        EquipmentAbilityFactQueryDefinition query,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext
    )
    {
        if (query == null)
            return EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(ReasonQueryMissing);
        if (query.QueryKind != QueryKindFact)
            return EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(ReasonFactUnsupported);
        if (query.FactId == EquipmentAbilityFactKind.CreatureTypeTags)
        {
            BattleUnitState subject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            return subject == null
                ? EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectMissing)
                : EquipmentFactRead<IReadOnlyList<StringName>>.Of(subject.GetCreatureTypeTagsReadViewTyped().Tags);
        }
        if (query.FactId == EquipmentAbilityFactKind.WeaponItemTags)
        {
            BattleUnitState subject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            if (subject == null)
                return EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectMissing);
            BattleWeaponProjectionValues weapon = subject.GetWeaponProjectionReadViewTyped().Values;
            if (weapon.ProfileKind != "equipped" || weapon.ItemId == "")
                return EquipmentFactRead<IReadOnlyList<StringName>>.Of(Array.Empty<StringName>());
            IReadOnlyDictionary<StringName, ItemDefinition> items = _getItemDefinitions?.Invoke();
            if (items == null)
                return EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(EquipmentAbilitySharedFacts.ReasonItemCatalogMissing);
            return items.TryGetValue(weapon.ItemId, out ItemDefinition item) && item != null
                ? EquipmentFactRead<IReadOnlyList<StringName>>.Of(item.Tags)
                : EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(EquipmentAbilitySharedFacts.ReasonItemDefinitionMissing);
        }
        if (query.FactId == EquipmentAbilityFactKind.BattleEnvironmentTag)
            return EquipmentAbilitySharedFacts.BattleEnvironmentTags(factContext.BattleState);
        if (query.FactId == EquipmentAbilityFactKind.EffectCategories)
        {
            return EquipmentFactRead<IReadOnlyList<StringName>>.Of(
                factContext.Events.EffectCategories ?? Array.Empty<StringName>()
            );
        }
        return EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(ReasonFactUnsupported);
    }

    private EquipmentFactRead<StringName> ReadFactStringName(
        EquipmentAbilityFactQueryDefinition query,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext
    )
    {
        if (query == null)
            return EquipmentFactRead<StringName>.Unavailable(ReasonQueryMissing);
        if (query.QueryKind == QueryKindLiteral)
            return EquipmentFactRead<StringName>.Of(ProgressionDataUtils.to_string_name(query.StringNameLiteral));
        if (query.QueryKind != QueryKindFact)
            return EquipmentFactRead<StringName>.Unavailable(ReasonFactUnsupported);
        EquipmentAbilityEventFacts events = factContext.Events;
        if (query.FactId == EquipmentAbilityFactKind.DamageTag)
            return EquipmentFactRead<StringName>.Of(events.DamageTag);
        if (query.FactId == EquipmentAbilityFactKind.SkillId)
            return EquipmentFactRead<StringName>.Of(events.SkillId);
        if (query.FactId == EquipmentAbilityFactKind.SaveTag)
            return EquipmentFactRead<StringName>.Of(events.SaveTag);
        if (query.FactId == EquipmentAbilityFactKind.DamageOriginKind)
            return EquipmentFactRead<StringName>.Of(BattleDamageOriginContentRules.ToStringName(events.DamageOriginKind));
        if (query.FactId == EquipmentAbilityFactKind.WeaponRangeType || query.FactId == EquipmentAbilityFactKind.WeaponProfileKind)
        {
            BattleUnitState subject = BattleEquipmentAbilityRuntimeService.ResolveSubject(query.Subject, sourceUnit, targetUnit);
            if (subject == null)
                return EquipmentFactRead<StringName>.Unavailable(EquipmentAbilitySharedFacts.ReasonSubjectMissing);
            BattleWeaponProjectionValues weaponProjection = subject.GetWeaponProjectionReadViewTyped().Values;
            return EquipmentFactRead<StringName>.Of(
                query.FactId == EquipmentAbilityFactKind.WeaponRangeType
                    ? ProgressionDataUtils.to_string_name(weaponProjection.RangeType)
                    : weaponProjection.ProfileKind ?? new StringName("")
            );
        }
        // A set fact compared with eq reads its first element.
        EquipmentFactRead<IReadOnlyList<StringName>> values = ReadFactStringNameSet(
            query,
            sourceUnit,
            targetUnit,
            factContext
        );
        if (!values.Available)
            return EquipmentFactRead<StringName>.Unavailable(values.Reason);
        return EquipmentFactRead<StringName>.Of(values.Value.Count > 0 ? values.Value[0] : "");
    }
}
