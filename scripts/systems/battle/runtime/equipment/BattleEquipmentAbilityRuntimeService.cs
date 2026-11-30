using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentAbilityOnKillContext
{
    public BattleUnitState SourceUnit { get; init; }
    public BattleUnitState DefeatedUnit { get; init; }
    public BattleState BattleState { get; init; }
    public BattleEventBatch Batch { get; init; }
    public BattleSaveContext SaveContext { get; init; } = BattleSaveContext.Empty;
    public BattleKillProvenance KillProvenance { get; init; } = BattleKillProvenance.None;
}

internal sealed class BattleEquipmentAbilityTargetMarkExpiredContext
{
    public BattleUnitState SourceUnit { get; init; }
    public BattleUnitState TargetUnit { get; init; }
    public BattleState BattleState { get; init; }
    public BattleEventBatch Batch { get; init; }
    public BattleEquipmentTargetMarkState Mark { get; init; }
}

internal sealed class BattleEquipmentAbilityGrantedSkillUsedContext
{
    private static readonly StringName EmptyStringName = "";

    public BattleUnitState SourceUnit { get; init; }
    public BattleUnitState TargetUnit { get; init; }
    public Vector2I? TargetCoord { get; init; }
    public BattleState BattleState { get; init; }
    public BattleEventBatch Batch { get; init; }
    public StringName BindingId { get; init; } = EmptyStringName;
    public StringName GrantedActionId { get; init; } = EmptyStringName;
    public StringName SkillId { get; init; } = EmptyStringName;
    public StringName SkillEntryId { get; init; } = EmptyStringName;
    public BattleEquipmentSkillUseOutcome SkillOutcome { get; init; } =
        BattleEquipmentSkillUseOutcome.Empty;
    public bool PreviewSkillOutcomeSupported { get; init; } = true;
    public string PreviewSkillOutcomeUnsupportedReason { get; init; } = "";
    public bool IsPreview { get; init; }
    public bool IsDetachedPreview { get; init; }
    public Action<BattleEquipmentAbilityActionPreviewResult> PreviewActionSink { get; init; }
}

internal sealed class BattleEquipmentSkillUseOutcome
{
    public static readonly BattleEquipmentSkillUseOutcome Empty = new();

    public IReadOnlyList<StringName> TargetUnitIds { get; init; } = Array.Empty<StringName>();
    public int DamagedTargetCount { get; init; }
    public int KilledTargetCount { get; init; }
    public int HpDamageDealt { get; init; }
    public int MovedTargetCount { get; init; }
    public int UnmovedTargetCount { get; init; }
}

internal sealed class BattleEquipmentAbilityTurnEndContext
{
    public BattleUnitState SourceUnit { get; init; }
    public BattleState BattleState { get; init; }
}

/// <summary>
/// What one equipment-ability event hands its condition domain: the captured
/// <see cref="EquipmentAbilityEventFacts"/> and the explicitly injected battle state that
/// live facts read. Condition facts never fall back to another runtime's state.
/// </summary>
internal readonly struct EquipmentAbilityFactContext
{
    private static readonly StringName EmptyStringName = "";

    internal readonly EquipmentAbilityEventFacts Events;
    internal readonly BattleState BattleState;

    private EquipmentAbilityFactContext(EquipmentAbilityEventFacts events, BattleState battleState)
    {
        Events = events;
        BattleState = battleState;
    }

    /// <summary>
    /// TU at which this event resolves (cooldown commits, temporal lifetimes): the event's
    /// own TU when it carries one, else the injected battle's TU, else -1.
    /// </summary>
    internal int CurrentTu =>
        Events.EventTu >= 0 ? Events.EventTu : Math.Max(BattleState?.timeline?.current_tu ?? -1, -1);

    internal static EquipmentAbilityFactContext Empty => new(EquipmentAbilityEventFacts.None, null);

    /// <summary>The same event resolved at an explicit TU instead of the battle's TU.</summary>
    internal EquipmentAbilityFactContext WithEventTu(int eventTu) =>
        new(Events.WithEventTu(eventTu), BattleState);

    internal static EquipmentAbilityFactContext FromBonusDamageDice(
        BattleEquipmentAbilityBonusDamageDiceContext context
    ) => new(new EquipmentAbilityEventFacts(context?.CriticalHit == true), context?.BattleState);

    internal static EquipmentAbilityFactContext FromDamageRollMode(
        BattleEquipmentAbilityDamageRollModeContext context
    ) => new(new EquipmentAbilityEventFacts(context?.CriticalHit == true), context?.BattleState);

    internal static EquipmentAbilityFactContext FromDamageReduction(
        BattleEquipmentAbilityDamageReductionContext context
    ) => new(new EquipmentAbilityEventFacts(context?.CriticalHit == true), context?.BattleState);

    internal static EquipmentAbilityFactContext FromMitigationTier(
        BattleEquipmentAbilityMitigationTierContext context
    ) => new(
        new EquipmentAbilityEventFacts(
            false,
            skillId: context?.SkillId ?? EmptyStringName,
            saveTag: context?.SaveTag ?? EmptyStringName,
            effectCategories: context?.EffectCategories,
            damageOriginKind: context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown
        ),
        context?.BattleState
    );

    internal static EquipmentAbilityFactContext FromDirectDamage(
        BattleEquipmentAbilityDirectDamageContext context
    ) => new(
        new EquipmentAbilityEventFacts(
            context?.CriticalHit == true,
            skillId: context?.SkillId ?? EmptyStringName,
            saveTag: context?.SaveTag ?? EmptyStringName,
            effectCategories: context?.EffectCategories,
            damageOriginKind: context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown
        ),
        context?.BattleState
    );

    internal static EquipmentAbilityFactContext FromBattleState(BattleState state) =>
        new(EquipmentAbilityEventFacts.None, state);

    internal static EquipmentAbilityFactContext FromAfterHit(
        BattleEquipmentAbilityAfterHitContext context
    ) => new(
        new EquipmentAbilityEventFacts(
            context?.CriticalHit == true,
            hpDamage: context?.WeaponHpDamage ?? 0,
            skillId: context?.SkillId ?? EmptyStringName,
            damageOriginKind: context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown
        ),
        context?.BattleState
    );

    internal static EquipmentAbilityFactContext FromAttackCheck(
        BattleEquipmentAbilityAttackCheckContext context
    ) => new(
        new EquipmentAbilityEventFacts(
            context?.CriticalHit == true,
            skillId: context?.SkillId ?? EmptyStringName
        ),
        context?.BattleState
    );

    internal static EquipmentAbilityFactContext FromAttackCheck(
        BattleAttackCheckPolicyContext context,
        BattleState fallbackState = null
    ) => new(
        new EquipmentAbilityEventFacts(
            false,
            skillId: context?.skill_definition?.SkillId ?? EmptyStringName
        ),
        context?.battle_state ?? fallbackState
    );

    internal static EquipmentAbilityFactContext FromDamageApplied(
        BattleEquipmentAbilityDamageAppliedContext context
    ) => new(
        new EquipmentAbilityEventFacts(
            false,
            rawDamage: context?.RawDamage ?? 0,
            hpDamage: context?.HpDamage ?? 0,
            hpBefore: context?.HpBefore ?? 0,
            damageTag: context?.DamageTag ?? EmptyStringName,
            isEquipmentGenerated: context?.IsEquipmentGenerated == true,
            isSelfDamage: context?.IsSelfDamage == true,
            originalTypeHpDamage: context?.OriginalTypeHpDamage ?? 0,
            attackAction: context?.AttackAction,
            damageOriginKind: context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown
        ),
        context?.BattleState
    );

    internal static EquipmentAbilityFactContext FromGrantedSkillUsed(
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        BattleEquipmentSkillUseOutcome outcome =
            context?.SkillOutcome ?? BattleEquipmentSkillUseOutcome.Empty;
        return new(
            new EquipmentAbilityEventFacts(
                false,
                skillDamagedTargetCount: outcome.DamagedTargetCount,
                skillKilledTargetCount: outcome.KilledTargetCount,
                skillHpDamageDealt: outcome.HpDamageDealt,
                skillUnmovedTargetCount: outcome.UnmovedTargetCount,
                skillId: context?.SkillId ?? EmptyStringName
            ),
            context?.BattleState
        );
    }

    internal static EquipmentAbilityFactContext FromOnKill(
        BattleEquipmentAbilityOnKillContext context
    ) => new(
        new EquipmentAbilityEventFacts(
            false,
            killProvenance: context?.KillProvenance ?? BattleKillProvenance.None
        ),
        context?.BattleState
    );

    internal static EquipmentAbilityFactContext FromTargetMarkExpired(
        BattleEquipmentAbilityTargetMarkExpiredContext context
    ) => new(
        new EquipmentAbilityEventFacts(false, expiredTargetMark: context?.Mark),
        context?.BattleState
    );
}


internal sealed class BattleEquipmentAbilityLootQuantityMultiplierResult
{
    private static readonly StringName EmptyStringName = "";

    public StringName BindingId { get; init; } = EmptyStringName;
    public StringName ActionId { get; init; } = EmptyStringName;
    public LootQuantityMultiplierActionPayloadDefinition Payload { get; init; }
}

internal sealed class BattleEquipmentAbilityOnKillResult
{
    private readonly List<BattleEquipmentAbilityLootQuantityMultiplierResult> _lootMultipliers =
        new();
    private readonly List<BattleEquipmentAbilityStatusActionResult> _statusResults = new();
    private readonly List<BattleEquipmentAbilitySummonResult> _summonResults = new();
    private readonly List<BattleEquipmentAbilityImmediateWeaponAttackResult>
        _immediateWeaponAttackResults = new();
    private readonly List<BattleEquipmentAbilityTriggeredSkillResult> _triggeredSkillResults = new();

    public bool Resolved =>
        _lootMultipliers.Count > 0
        || _statusResults.Count > 0
        || _summonResults.Count > 0
        || _immediateWeaponAttackResults.Count > 0
        || _triggeredSkillResults.Count > 0;
    public IReadOnlyList<BattleEquipmentAbilityLootQuantityMultiplierResult> LootMultipliers =>
        _lootMultipliers;
    public IReadOnlyList<BattleEquipmentAbilityStatusActionResult> StatusResults =>
        _statusResults;
    public IReadOnlyList<BattleEquipmentAbilitySummonResult> SummonResults => _summonResults;
    public IReadOnlyList<BattleEquipmentAbilityImmediateWeaponAttackResult>
        ImmediateWeaponAttackResults => _immediateWeaponAttackResults;
    public IReadOnlyList<BattleEquipmentAbilityTriggeredSkillResult> TriggeredSkillResults =>
        _triggeredSkillResults;

    internal void AddLootMultiplier(BattleEquipmentAbilityLootQuantityMultiplierResult result)
    {
        if (result != null)
            _lootMultipliers.Add(result);
    }

    internal void AddStatusResult(BattleEquipmentAbilityStatusActionResult result)
    {
        if (result != null)
            _statusResults.Add(result);
    }

    internal void AddSummonResult(BattleEquipmentAbilitySummonResult result)
    {
        if (result != null)
            _summonResults.Add(result);
    }

    internal void AddImmediateWeaponAttackResult(
        BattleEquipmentAbilityImmediateWeaponAttackResult result
    )
    {
        if (result != null)
            _immediateWeaponAttackResults.Add(result);
    }

    internal void AddTriggeredSkillResult(BattleEquipmentAbilityTriggeredSkillResult result)
    {
        if (result != null)
            _triggeredSkillResults.Add(result);
    }
}

internal sealed class BattleEquipmentAbilitySummonResult
{
    private static readonly StringName EmptyStringName = "";

    public StringName BindingId { get; init; } = EmptyStringName;
    public StringName ActionId { get; init; } = EmptyStringName;
    public int RequestedCount { get; init; }
    public int CreatedCount { get; init; }
}

internal sealed partial class BattleEquipmentAbilityRuntimeService :
    IBattleEquipmentCombatReactionSink,
    IBattleFatalInterceptArbiter
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName DropKindItem = "item";
    internal static readonly StringName StackModeMax = "max";

    private readonly Dictionary<(StringName EffectiveInstanceKey, StringName BindingId), string> _chargeSourceKeyCache = new();
    private readonly Dictionary<(StringName EffectiveInstanceKey, StringName BindingId, StringName ProfileId), string> _defenseSourceKeyCache = new();
    private readonly Dictionary<(StringName EffectiveInstanceKey, StringName BindingId, StringName ModifierId, string Purpose), StringName> _spellStateKeyCache = new();

    private IBattleEquipmentAbilityRuntimePort _runtime;
    private BattleDamageResolver _damageResolver;
    private readonly BattleEquipmentSummonResolver _summonResolver = new();
    private readonly BattleEquipmentTargetMarkResolver _targetMarkResolver = new();
    private readonly BattleEquipmentAbilityConditionEvaluator _conditionEvaluator = new();
    private readonly BattleEquipmentStatusActionResolver _statusActionResolver = new();
    private readonly BattleEquipmentSkillTriggerActionResolver _skillTriggerActionResolver = new();
    private readonly BattleEquipmentAreaActionResolver _areaActionResolver = new();
    private readonly BattleEquipmentDirectEffectActionResolver _directEffectActionResolver = new();
    private readonly BattleEquipmentAbilityStateResolver _abilityStateResolver = new();
    private readonly BattleEquipmentAttackModifierResolver _attackModifierResolver = new();
    private readonly EquipmentQueryPorts _queryPorts;
    private readonly BattleEquipmentTemporaryHitPointResolver _temporaryHitPointResolver;
    private readonly Queue<int> _forcedRollGateValuesForTests = new();
    private readonly Queue<int> _forcedFatalRecoveryValuesForTests = new();
    private readonly Queue<int> _forcedAbilityCheckRollValuesForTests = new();

    internal BattleEquipmentSpellAbsorptionResolver SpellAbsorptionResolver { get; }

    internal BattleEquipmentAbilityRuntimeService()
    {
        _queryPorts = new EquipmentQueryPorts(this);
        _temporaryHitPointResolver = new BattleEquipmentTemporaryHitPointResolver(QueryActiveBindings);
        SpellAbsorptionResolver = new BattleEquipmentSpellAbsorptionResolver(QueryActiveBindings);
    }

    internal void Setup(IBattleEquipmentAbilityRuntimePort runtime, BattleDamageResolver damageResolver)
    {
        _runtime = runtime;
        _damageResolver = damageResolver;
        // 接线顺序：ability state resolver 无内部依赖先行接线；
        // summon / target mark / condition evaluator 依赖 state resolver 与彼此；
        // 各 executor 最后接线（target mark resolver 另依赖 skill trigger executor）。
        _abilityStateResolver.Setup(runtime.GetEquipmentAbilityBindingIndexTyped);
        _summonResolver.Setup(
            runtime.GetGridService(),
            damageResolver,
            _conditionEvaluator,
            _abilityStateResolver,
            CollectActiveBindings,
            runtime.GetEquipmentAbilityBindingIndexTyped,
            runtime.GetBasicAttackSkillId,
            TryRemoveLiveSummon,
            BeginLiveSummonRitual,
            (_, batch) => runtime.GetEquipmentRitualRuntime()?.Refresh(batch)
        );
        _targetMarkResolver.Setup(
            _conditionEvaluator,
            _skillTriggerActionResolver,
            _abilityStateResolver,
            bindingId => runtime.GetEquipmentAbilityBindingIndexTyped()
                .TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding) ? binding : null,
            CollectActiveBindings,
            ResolveSubject,
            RollGatePasses,
            ReactionActionCooldownPasses,
            CommitReactionActionCooldown,
            runtime.MarkAppliedStatusesForTurnTiming
        );
        _conditionEvaluator.Setup(runtime.GetItemDefIndexTyped, _targetMarkResolver, _abilityStateResolver);
        _statusActionResolver.Setup(
            damageResolver,
            runtime.GetReportFormatter(),
            _targetMarkResolver,
            CollectActiveBindings,
            (unit, statusId) => runtime.MarkAppliedStatusesForTurnTiming(unit, new[] { statusId })
        );
        _skillTriggerActionResolver.Setup(
            damageResolver,
            runtime.GetSkillDefinitionTyped,
            ResolveSubject,
            runtime.GetTargetCollectionService(),
            runtime.GetGridService(),
            runtime.GetReportFormatter(),
            runtime.HandleUnitDefeatedByRuntimeEffect
        );
        _areaActionResolver.Setup(
            runtime?.GetDelayedAreaEffectSystem(),
            runtime?.GetTerrainEffectSystem(),
            runtime?.GetGridService(),
            _forcedAbilityCheckRollValuesForTests,
            ResolveSubject,
            ReactionActionCooldownPasses,
            CommitReactionActionCooldown
        );
        _directEffectActionResolver.Setup(
            damageResolver,
            runtime.GetGridService(),
            _targetMarkResolver,
            _conditionEvaluator,
            _abilityStateResolver,
            RollGatePasses,
            ReactionActionCooldownPasses,
            CommitReactionActionCooldown,
            runtime.MarkAppliedStatusesForTurnTiming,
            EquipmentTargetMatchesRequirements,
            RefreshEquipmentProjectionAfterDurabilityDestruction
        );
        _attackModifierResolver.Setup(
            runtime.GetGridService(),
            _conditionEvaluator,
            _summonResolver,
            _directEffectActionResolver,
            QueryActiveBindings,
            ResolveItemDef,
            RollGatePasses,
            SupportsIndependentDefensePreview,
            ResolveDetachedPreviewBarrier,
            (state, actor, unseen, ownNormalAction) => CaptureAmbushPlan(state, actor, unseen, ownNormalAction),
            CaptureSpellForQuery
        );
    }

    private BattleEquipmentSpellCast CaptureSpellForQuery(BattleUnitState source, SkillDefinition skill) =>
        BattleEquipmentSpellRules.Capture(this, source, skill, now: _runtime?.GetState()?.timeline?.current_tu ?? 0);

    private bool TryRemoveLiveSummon(
        BattleState state,
        BattleUnitState unit,
        BattleEventBatch batch,
        string logLine
    )
    {
        if (_runtime == null || _runtime.GetState() != state)
            return false;
        _runtime.RemoveSummonedUnitFromBattle(unit, batch, logLine);
        return true;
    }

    private bool BeginLiveSummonRitual(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleUnitState summonedUnit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentRitualProfileDefinition profile,
        int expiresAtTu,
        int frozenDc
    ) => _runtime?.GetEquipmentRitualRuntime()?.Begin(
        sourceUnit,
        summonedUnit,
        source,
        binding,
        profile,
        expiresAtTu,
        frozenDc,
        _runtime.GetDamageResolver()?.AttachEquipmentSaveModifierPorts(
            BattleSaveContext.Empty, state, true, BattleDamageOriginKind.EquipmentDirectReaction
        ) ?? BattleSaveContext.Empty
    ) == true;

    internal bool AdvanceTargetMarkDurations(
        BattleUnitState targetUnit,
        int elapsedTu,
        BattleEventBatch batch = null
    ) => _targetMarkResolver.AdvanceTargetMarkDurations(_runtime?.GetState(), targetUnit, elapsedTu, batch);

    internal bool ResolveTargetMarkExpired(
        BattleUnitState targetUnit,
        BattleStatusEffectState expiredStatus,
        BattleEventBatch batch = null
    ) => _targetMarkResolver.ResolveTargetMarkExpired(_runtime?.GetState(), targetUnit, expiredStatus, batch);

    internal IReadOnlyList<StringName> ClearTargetMarksForDefeatedUnit(
        BattleState state,
        BattleUnitState defeatedUnit
    )
    {
        BattleEquipmentSpellRules.ClearReadiness(defeatedUnit);
        return _targetMarkResolver.ClearTargetMarksForDefeatedUnit(state, defeatedUnit);
    }

    internal IReadOnlyList<StringName> ClearTargetMarksForRemovedEquipmentSources(
        BattleState state,
        BattleUnitState sourceUnit
    ) => _targetMarkResolver.ClearTargetMarksForRemovedEquipmentSources(state, sourceUnit);

    internal IReadOnlyList<StringName> ClearSourceBoundStatusesForInactiveSources(BattleState state)
        => PruneSourceBoundEffects(state, _statusActionResolver.ClearSourceBoundStatusesForInactiveSources(state));

    internal IReadOnlyList<StringName> ClearSourceBoundStatusesForRemovedEquipmentSources(
        BattleState state,
        BattleUnitState sourceUnit
    )
    {
        BattleEquipmentSpellRules.PruneReadiness(this, sourceUnit);
        return PruneSourceBoundEffects(
            state,
            _statusActionResolver.ClearSourceBoundStatusesForRemovedEquipmentSources(state, sourceUnit)
        );
    }

    private IReadOnlyList<StringName> PruneSourceBoundEffects(
        BattleState state,
        IReadOnlyList<StringName> changedStatusUnitIds
    )
    {
        var changed = new HashSet<StringName>(changedStatusUnitIds ?? Array.Empty<StringName>());
        changed.UnionWith(BattleEquipmentSpellCompletionGuardRules.Prune(this, state));
        changed.UnionWith(_temporaryHitPointResolver.PruneInactiveSources(state));
        return new List<StringName>(changed).AsReadOnly();
    }

    internal IReadOnlyList<StringName> RefreshEquipmentProjectionAfterDurabilityDestruction(
        BattleUnitState targetUnit,
        BattleEventBatch batch = null
    )
    {
        if (targetUnit == null || _runtime?.GetUnitFactory() == null)
            return Array.Empty<StringName>();

        IReadOnlyList<StringName> changedUnitIds =
            _runtime.GetUnitFactory().RefreshEquipmentProjection(targetUnit);
        batch?.AddChangedUnitId(targetUnit.unit_id);
        foreach (StringName changedUnitId in changedUnitIds)
            batch?.AddChangedUnitId(changedUnitId);
        return changedUnitIds;
    }

    internal List<BattleAttackRollModifierSpec> CollectAttackRollModifierCandidates(
        BattleAttackCheckPolicyContext context
    ) => _attackModifierResolver.CollectAttackRollModifierCandidates(context, context?.battle_state ?? _runtime?.GetState());

    internal EquipmentAttackDefenseAdjustment CollectAttackDefenseAdjustment(
        BattleAttackCheckPolicyContext context
    ) => _attackModifierResolver.CollectAttackDefenseAdjustment(context, context?.battle_state ?? _runtime?.GetState());

    internal BattleEquipmentAbilityCriticalHitOverrideResult ResolveCriticalHitOverride(
        BattleAttackCheckPolicyContext context
    ) => _attackModifierResolver.ResolveCriticalHitOverride(context, context?.battle_state ?? _runtime?.GetState());

    internal IReadOnlyList<StringName> CollectProjectedWeaponEffectCategories(
        BattleUnitState sourceUnit,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        SkillDefinition skillDefinition = null,
        CombatCastVariantDefinition castVariantDefinition = null
    ) =>
        _attackModifierResolver.CollectProjectedWeaponEffectCategories(
            sourceUnit,
            effectDefinitions,
            skillDefinition,
            castVariantDefinition
        );

    internal IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceOnHit(
        BattleEquipmentAbilityBonusDamageDiceContext context
    ) => _attackModifierResolver.CollectBonusDamageDiceOnHit(context, context?.BattleState ?? _runtime?.GetState());

    internal StringName ResolveDamageRollModeOverride(
        BattleEquipmentAbilityDamageRollModeContext context
    ) => _attackModifierResolver.ResolveDamageRollModeOverride(context, context?.BattleState ?? _runtime?.GetState());

    internal IReadOnlyList<BattleEquipmentAbilityDamageReductionResult> CollectDamageReductions(
        BattleEquipmentAbilityDamageReductionContext context
    ) => _attackModifierResolver.CollectDamageReductions(context, context?.BattleState ?? _runtime?.GetState());

    internal IReadOnlyList<BattleEquipmentAbilityMitigationTierResult> CollectMitigationTiers(
        BattleEquipmentAbilityMitigationTierContext context
    ) => _attackModifierResolver.CollectMitigationTiers(context, context?.BattleState ?? _runtime?.GetState());

    internal IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceForEffect(
        BattleEquipmentAbilityDirectDamageContext context
    ) => _attackModifierResolver.CollectBonusDamageDiceForEffect(context, context?.BattleState ?? _runtime?.GetState());
    internal List<BattleLootEntry> ApplyLootQuantityMultipliers(
        IEnumerable<BattleLootEntry> lootEntries,
        BattleEquipmentAbilityOnKillResult onKillResult
    ) => _attackModifierResolver.ApplyLootQuantityMultipliers(lootEntries, onKillResult);

    internal void Dispose()
    {
        _attackModifierResolver.DisposeRuntime();
        _directEffectActionResolver.DisposeRuntime();
        _areaActionResolver.DisposeRuntime();
        _skillTriggerActionResolver.DisposeRuntime();
        _statusActionResolver.DisposeRuntime();
        _conditionEvaluator.DisposeRuntime();
        _targetMarkResolver.DisposeRuntime();
        _summonResolver.DisposeRuntime();
        _abilityStateResolver.DisposeRuntime();
        _damageResolver?.SetEquipmentAbilityPorts(null, null);
        _damageResolver?.SetFatalInterceptArbiter(null);
        _damageResolver = null;
        _runtime = null;
        _forcedRollGateValuesForTests.Clear();
        _forcedFatalRecoveryValuesForTests.Clear();
        _forcedAbilityCheckRollValuesForTests.Clear();
    }

    internal BattleState GetBattleState() => _runtime?.GetState();
    internal BattleEquipmentRitualRuntime GetEquipmentRitualRuntime() => _runtime?.GetEquipmentRitualRuntime();

    internal BattleGridService GetBattleGridService() => _runtime?.GetGridService();

    internal int ApplyMovementTrails(
        BattleUnitState sourceUnit,
        IReadOnlyList<Vector2I> executedPath,
        StringName skillId,
        BattleEventBatch batch
    )
    {
        BattleTerrainEffectSystem terrainEffectSystem = _runtime?.GetTerrainEffectSystem();
        if (
            sourceUnit?.IsAlive() != true
            || executedPath == null
            || executedPath.Count < 2
            || terrainEffectSystem == null
        )
        {
            return 0;
        }

        StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
        var ungrouped = new List<ActiveMovementTrailCandidate>();
        var grouped = new Dictionary<StringName, ActiveMovementTrailCandidate>();
        foreach (ActiveEquipmentAbilityBinding activeBinding in CollectActiveBindings(sourceUnit))
        {
            IReadOnlyList<EquipmentMovementTrailDefinition> trails =
                activeBinding.Binding?.GetProfiles<EquipmentMovementTrailDefinition>()
                ?? Array.Empty<EquipmentMovementTrailDefinition>();
            foreach (EquipmentMovementTrailDefinition trail in trails)
            {
                if (
                    trail == null
                    || trail.TrailId?.IsEmpty != false
                    || trail.DurationTu <= 0
                    || trail.DamageDice?.Terms?.Count != 1
                    || (
                        trail.RequiredSkillId?.IsEmpty == false
                        && trail.RequiredSkillId != normalizedSkillId
                    )
                )
                {
                    continue;
                }

                var candidate = new ActiveMovementTrailCandidate(
                    activeBinding.Source,
                    activeBinding.Binding,
                    trail
                );
                if (trail.ReplacementGroupId?.IsEmpty != false)
                {
                    ungrouped.Add(candidate);
                    continue;
                }
                if (
                    !grouped.TryGetValue(trail.ReplacementGroupId, out ActiveMovementTrailCandidate current)
                    || CompareMovementTrailCandidate(candidate, current) < 0
                )
                {
                    grouped[trail.ReplacementGroupId] = candidate;
                }
            }
        }

        var selected = new List<ActiveMovementTrailCandidate>(ungrouped);
        selected.AddRange(grouped.Values);
        selected.Sort(CompareMovementTrailCandidate);
        if (selected.Count == 0)
            return 0;

        var trailCoords = new List<Vector2I>();
        var seenCoords = new HashSet<Vector2I>();
        for (int index = 0; index < executedPath.Count - 1; index++)
        {
            Vector2I coord = executedPath[index];
            if (seenCoords.Add(coord))
                trailCoords.Add(coord);
        }
        if (trailCoords.Count == 0)
            return 0;

        int appliedCount = 0;
        foreach (ActiveMovementTrailCandidate candidate in selected)
        {
            EquipmentMovementTrailDefinition trail = candidate.Trail;
            DiceExpressionTermDefinition term = trail.DamageDice.Terms[0];
            CombatEffectDefinition effectDefinition =
                BattleRuntimeEffectDefinitions.TimedTerrainContactDamage(
                    trail.TrailId,
                    trail.DurationTu,
                    trail.TargetTeamFilter,
                    term.DiceCount,
                    term.DiceSides,
                    trail.DamageDice.FlatBonus,
                    trail.DamageTag,
                    trail.DisplayName
                );
            int nonce = _runtime.IncrementTerrainEffectNonce();
            StringName fieldInstanceId = new(
                $"equipment_movement_trail:{sourceUnit.unit_id}:{nonce}:{candidate.Binding.BindingId}:{trail.TrailId}"
            );
            SkillDefinition skillDefinition = normalizedSkillId?.IsEmpty == false
                ? _runtime.GetSkillDefinitionTyped(normalizedSkillId)
                : null;
            foreach (Vector2I coord in trailCoords)
            {
                if (
                    !terrainEffectSystem.UpsertTimedTerrainEffectFromDefinition(
                        coord,
                        sourceUnit,
                        skillDefinition,
                        effectDefinition,
                        fieldInstanceId
                    )
                )
                {
                    continue;
                }
                appliedCount += 1;
                batch?.AddChangedCoord(coord);
            }
        }
        return appliedCount;
    }

    internal IBattleEquipmentAttackCheckQuery AttackCheckQuery => _queryPorts;

    internal IBattleEquipmentDamageQuery DamageQuery => _queryPorts;

    internal IBattleEquipmentMovementQuery MovementQuery => _attackModifierResolver;

    internal IBattleEquipmentCombatReactionSink ReactionSink => this;

    internal IBattleFatalInterceptArbiter FatalInterceptArbiter => this;

    bool IBattleEquipmentCombatReactionSink.ResolveAttackCheck(
        BattleEquipmentAbilityAttackCheckContext context
    ) => ResolveAttackCheck(context);

    BattleEquipmentAbilityAfterHitResult IBattleEquipmentCombatReactionSink.ResolveAfterHit(
        BattleEquipmentAbilityAfterHitContext context
    ) => ResolveAfterHit(context);

    BattleEquipmentAbilityAfterHitResult IBattleEquipmentCombatReactionSink.ResolveHitReceived(
        BattleEquipmentAbilityAfterHitContext context
    ) => ResolveHitReceived(context);

    BattleEquipmentAbilityAfterHitResult IBattleEquipmentCombatReactionSink.ResolveAttackHit(
        BattleEquipmentAbilityAfterHitContext context
    ) => ResolveAttackHit(context);

    IReadOnlyList<StringName>
        IBattleEquipmentCombatReactionSink.RefreshEquipmentProjectionAfterDurabilityDestruction(
            BattleUnitState targetUnit,
            BattleEventBatch batch
        ) => RefreshEquipmentProjectionAfterDurabilityDestruction(targetUnit, batch);

    bool IBattleEquipmentCombatReactionSink.ResolveDamageApplied(
        BattleEquipmentAbilityDamageAppliedContext context
    ) => ResolveDamageApplied(context);

    bool IBattleEquipmentCombatReactionSink.ResolveQualifiedCommandDamage(
        BattleEquipmentAbilityDamageAppliedContext context
    ) => context?.PacketCompleted == true && context.TargetUnit?.IsAlive() == true
        && ResolveFinalizedDamageReaction(context, EquipmentAbilityTriggerKind.OnQualifiedCommandDamage,
            requireSourceAlive: true, requireTarget: true);

    bool IBattleEquipmentCombatReactionSink.ResolveDamageTakenFinalized(
        BattleEquipmentAbilityDamageAppliedContext context
    ) => ResolveResourceDamageTaken(context) | ResolveDamageTakenFinalized(context);
    bool IBattleEquipmentCombatReactionSink.ResolveBattleResourceDamageTaken(BattleEquipmentAbilityDamageAppliedContext context)
        => ResolveResourceDamageTaken(context);

    BattleFatalInterceptResult IBattleFatalInterceptArbiter.Resolve(
        BattleFatalInterceptContext context
    ) => ResolveFatalIntercept(context);

    BattleFatalInterceptPreviewResult IBattleFatalInterceptArbiter.Preview(
        BattleFatalInterceptContext context
    ) => PreviewFatalIntercept(context);

    internal BattleDamageResolver DamageResolver => _damageResolver;

    internal void ConfigureRollGateValuesForTests(IEnumerable<int> values)
    {
        _forcedRollGateValuesForTests.Clear();
        if (values == null)
            return;
        foreach (int value in values)
            _forcedRollGateValuesForTests.Enqueue(Math.Max(value, 1));
    }

    internal void ConfigureAbilityCheckRollValuesForTests(IEnumerable<int> values)
    {
        _forcedAbilityCheckRollValuesForTests.Clear();
        if (values == null)
            return;
        foreach (int value in values)
            _forcedAbilityCheckRollValuesForTests.Enqueue(Math.Clamp(value, 1, 20));
    }

    internal void ConfigureFatalRecoveryValuesForTests(IEnumerable<int> values)
    {
        _forcedFatalRecoveryValuesForTests.Clear();
        if (values == null)
            return;
        foreach (int value in values)
            _forcedFatalRecoveryValuesForTests.Enqueue(Math.Max(value, 0));
    }

    internal BattleEquipmentAbilityAfterHitResult ResolveAfterHit(
        BattleEquipmentAbilityAfterHitContext context
    ) =>
        ResolveHitReaction(
            context,
            EquipmentAbilityTriggerKind.OnHit,
            EquipmentAbilityTimingKind.AfterHit
        );

    // §8.6：通用 attack-hit reaction。真实攻击检定成功后由 canonical resolver 每目标
    // 调用一次，不要求 weapon damage；旧 on_hit 仍保持 weapon-hit 语义。
    internal BattleEquipmentAbilityAfterHitResult ResolveAttackHit(
        BattleEquipmentAbilityAfterHitContext context
    ) =>
        ResolveHitReaction(
            context,
            EquipmentAbilityTriggerKind.OnAttackHit,
            EquipmentAbilityTimingKind.AfterHit
        );

    internal BattleEquipmentAbilityAfterHitResult ResolveHitReceived(
        BattleEquipmentAbilityAfterHitContext context
    ) =>
        ResolveRetaliations(context, ResolveHitReaction(
            context,
            EquipmentAbilityTriggerKind.OnHitReceived,
            EquipmentAbilityTimingKind.AfterHitReceived
        ));

    private BattleEquipmentAbilityAfterHitResult ResolveHitReaction(
        BattleEquipmentAbilityAfterHitContext context,
        EquipmentAbilityTriggerKind trigger,
        EquipmentAbilityTimingKind timing
    )
    {
        var result = new BattleEquipmentAbilityAfterHitResult();
        if (
            context == null
            || context.SourceUnit == null
            || context.TargetUnit == null
            || !context.AttackSucceeded
        )
        {
            return result;
        }
        var phase = new HitPhase(this, context, result);
        RunReactions(BuildHitReactionEvent(context, trigger, timing, result), ref phase);
        return result;
    }

    private static EquipmentReactionEvent BuildHitReactionEvent(
        BattleEquipmentAbilityAfterHitContext context,
        EquipmentAbilityTriggerKind trigger,
        EquipmentAbilityTimingKind timing,
        BattleEquipmentAbilityAfterHitResult result
    ) =>
        new()
        {
            Trigger = trigger,
            Timing = timing,
            GatePolicy = EquipmentReactionGatePolicy.Hit,
            Owner = context.SourceUnit,
            EventTarget = context.TargetUnit,
            Facts = EquipmentAbilityFactContext.FromAfterHit(context),
            ForcedRollValue = context.ForcedRollValue,
            RollRecord = result,
        };

    internal bool ResolveAttackCheck(BattleEquipmentAbilityAttackCheckContext context)
    {
        if (context == null || context.SourceUnit == null || context.TargetUnit == null)
        {
            return false;
        }
        var phase = new AbilityStatePhase(
            this,
            context.SourceUnit,
            context.TargetUnit,
            context.BattleState
        );
        RunReactions(
            new EquipmentReactionEvent
            {
                Trigger = EquipmentAbilityTriggerKind.OnAttackCheck,
                Timing = EquipmentAbilityTimingKind.AfterAttackCheck,
                GatePolicy = EquipmentReactionGatePolicy.Checked,
                Owner = context.SourceUnit,
                EventTarget = context.TargetUnit,
                Facts = EquipmentAbilityFactContext.FromAttackCheck(context),
            },
            ref phase
        );
        return phase.Changed;
    }

    internal void RemoveExpiredSummonedUnits(BattleEventBatch batch) =>
        _summonResolver.RemoveExpiredSummonedUnits(_runtime?.GetState(), batch);

    internal bool ResolveTurnEnd(BattleEquipmentAbilityTurnEndContext context)
    {
        if (context == null || context.SourceUnit == null)
            return false;
        var phase = new AbilityStatePhase(this, context.SourceUnit, null, context.BattleState);
        RunReactions(
            new EquipmentReactionEvent
            {
                Trigger = EquipmentAbilityTriggerKind.OnTurnEnd,
                Timing = EquipmentAbilityTimingKind.AfterTurn,
                GatePolicy = EquipmentReactionGatePolicy.Checked,
                Owner = context.SourceUnit,
                EventTarget = null,
                Facts = EquipmentAbilityFactContext.FromBattleState(context.BattleState),
            },
            ref phase
        );
        return phase.Changed;
    }

    // §6.2 on_unit_enter_radius：正式移动与 forced move 的 commit 路径在位置落定后调用。
    // 只有"上一步在半径外、本步进入半径内"才构成进入事件（部署/生成无 commit 天然不
    // 触发；已在半径内移动不重复触发）。对进入者检查全战场声明该触发的 source
    // （radius + target_team_filter 相对 source 判定），命中后走标准 reaction 管线
    // （cooldown gate / once_scope / 条件组 / RollGate / 动作，target = 进入者）。
    internal int ResolveUnitEnterRadius(
        BattleUnitState enteredUnit,
        Vector2I previousAnchor,
        BattleEventBatch batch
    )
    {
        BattleState state = _runtime?.GetState();
        if (
            state == null
            || enteredUnit == null
            || enteredUnit.unit_id?.IsEmpty != false
            || enteredUnit.IsAlive() != true
        )
        {
            return 0;
        }
        // fail-closed：进入者必须属于当前 runtime 状态（排除 preview 克隆态误触发）。
        if (!ReferenceEquals(state.GetUnit(enteredUnit.unit_id), enteredUnit))
        {
            return 0;
        }

        int resolvedCount = 0;
        foreach (BattleUnitState sourceUnit in state.GetUnitsTyped())
        {
            if (
                sourceUnit == null
                || sourceUnit.IsAlive() != true
                || sourceUnit.unit_id == enteredUnit.unit_id
            )
            {
                continue;
            }
            var reactionContext = new BattleEquipmentAbilityAfterHitContext
            {
                SourceUnit = sourceUnit,
                TargetUnit = enteredUnit,
                BattleState = state,
                AttackSucceeded = true,
                Batch = batch,
            };
            var result = new BattleEquipmentAbilityAfterHitResult();
            var phase = new UnitEnterRadiusPhase(this, reactionContext, result, previousAnchor);
            resolvedCount += RunReactions(
                BuildHitReactionEvent(
                    reactionContext,
                    EquipmentAbilityTriggerKind.OnUnitEnterRadius,
                    EquipmentAbilityTimingKind.AfterUnitEnter,
                    result
                ),
                ref phase
            );
        }
        return resolvedCount;
    }

    internal bool ResolveDamageApplied(BattleEquipmentAbilityDamageAppliedContext context) =>
        ObserveHuntDamage(context) | BattleEquipmentHuntRules.ApplyWound(context) | ResolveFinalizedDamageReaction(
            context,
            EquipmentAbilityTriggerKind.OnDamageApplied,
            requireSourceAlive: false,
            requireTarget: true
        );    internal bool ResolveDamageTakenFinalized(
        BattleEquipmentAbilityDamageAppliedContext context
    )
    {
        bool changed = ResolveFinalizedDamageReaction(context,
            EquipmentAbilityTriggerKind.OnDamageTakenFinalized,
            requireSourceAlive: true, requireTarget: false);
        return _temporaryHitPointResolver.ResolveDamageThreshold(context) || changed;
    }

    private bool ResolveFinalizedDamageReaction(
        BattleEquipmentAbilityDamageAppliedContext context,
        EquipmentAbilityTriggerKind trigger,
        bool requireSourceAlive,
        bool requireTarget
    )
    {
        if (
            context == null
            || context.SourceUnit == null
            || (requireTarget && context.TargetUnit == null)
            || (requireSourceAlive && !context.SourceUnit.IsAlive())
            || (context.HpDamage <= 0
                && (trigger != EquipmentAbilityTriggerKind.OnDamageTakenFinalized
                    || context.RawDamage <= 0))
        )
        {
            return false;
        }

        EquipmentAbilityFactContext factContext =
            EquipmentAbilityFactContext.FromDamageApplied(context);
        var phase = new FinalizedDamagePhase(this, context, factContext);
        RunReactions(
            new EquipmentReactionEvent
            {
                Trigger = trigger,
                Timing = EquipmentAbilityTimingKind.AfterDamage,
                GatePolicy = EquipmentReactionGatePolicy.FinalizedDamage,
                Owner = context.SourceUnit,
                EventTarget = context.TargetUnit,
                Facts = factContext,
                IsPreview = context.IsPreview,
                RawDamageOnly = context.HpDamage <= 0 && context.RawDamage > 0,
            },
            ref phase
        );
        return phase.Changed;
    }

    internal bool ResolveGrantedSkillUsed(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (
            context == null
            || context.SourceUnit == null
            || context.BindingId?.IsEmpty != false
            || context.GrantedActionId?.IsEmpty != false
        )
        {
            return false;
        }

        EquipmentAbilityFactContext factContext =
            EquipmentAbilityFactContext.FromGrantedSkillUsed(context);
        bool hadHuntForm = BattleEquipmentHuntRules.HasActiveHuntForm(
            context.BattleState,
            context.SourceUnit
        );
        bool changed = _temporaryHitPointResolver.ResolveGrantedSkill(context);
        changed |= ResolveGrantedBattleResource(context);
        changed |= PreviewTemporarySkillPreparation(context);
        changed |= SpellAbsorptionResolver.ResolveSpellAbsorptionGrantedSkill(context);
        changed |= ResolveMindReadGrantedSkill(context);
        var phase = new GrantedSkillPhase(this, context, factContext);
        var reactionEvent = new EquipmentReactionEvent
        {
            Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
            Timing = EquipmentAbilityTimingKind.AfterSkill,
            GatePolicy = EquipmentReactionGatePolicy.GrantedSkill,
            Owner = context.SourceUnit,
            EventTarget = context.TargetUnit,
            Facts = factContext,
            IsPreview = context.IsPreview,
        };
        foreach (ActiveEquipmentAbilityBinding activeBinding in CollectActiveBindings(context.SourceUnit))
        {
            EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
            if (binding?.BindingId != context.BindingId || binding.Reactions == null)
                continue;
            if (!BindingHasGrantedAction(binding, context.GrantedActionId, context.SkillId))
                continue;
            RunBindingReactions(activeBinding, reactionEvent, ref phase);
            changed |= DeferGrantedSkillSettlement(activeBinding, context);
        }
        if (!context.IsPreview)
            changed |= BattleEquipmentHuntRules.TryDesignate(context.BattleState, GetBattleGridService(), context.SourceUnit, context.TargetUnit, context.SkillId, out _);
        _runtime?.OnEquipmentTemporalGrantedSkill(context);
        if (!context.IsPreview && !hadHuntForm) BattleEquipmentHuntRules.ExtendMarkForActiveForm(context.BattleState, context.SourceUnit);
        return changed || phase.Changed;
    }

    private static bool BindingHasGrantedAction(
        EquipmentAbilityBindingDefinition binding,
        StringName grantId,
        StringName skillId
    )
    {
        foreach (EquipmentGrantedActionDefinition grant in binding?.GrantedActions ?? Array.Empty<EquipmentGrantedActionDefinition>())
        {
            if (
                grant != null
                && grant.GrantedActionId == grantId
                && (skillId?.IsEmpty != false || grant.SkillId == skillId)
            )
            {
                return true;
            }
        }
        return false;
    }

    internal BattleEquipmentAbilityOnKillResult ResolveOnKill(
        BattleEquipmentAbilityOnKillContext context
    )
    {
        var result = new BattleEquipmentAbilityOnKillResult();
        if (context == null || context.SourceUnit == null || context.DefeatedUnit == null)
            return result;

        var phase = new OnKillPhase(this, context, result);
        RunReactions(
            new EquipmentReactionEvent
            {
                Trigger = EquipmentAbilityTriggerKind.OnKill,
                Timing = EquipmentAbilityTimingKind.AfterKill,
                GatePolicy = EquipmentReactionGatePolicy.Checked,
                Owner = context.SourceUnit,
                EventTarget = context.DefeatedUnit,
                Facts = EquipmentAbilityFactContext.FromOnKill(context),
            },
            ref phase
        );
        return result;
    }

    private void ResolveImmediateWeaponAttackAction(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        ImmediateWeaponAttackActionPayloadDefinition payload,
        BattleEquipmentAbilityOnKillContext context,
        BattleEquipmentAbilityOnKillResult result
    )
    {
        BattleState state = context?.BattleState ?? _runtime?.GetState();
        BattleUnitState sourceUnit = context?.SourceUnit;
        BattleUnitState defeatedUnit = context?.DefeatedUnit;
        BattleUnitState anchorUnit = ResolveSubject(
            payload?.AnchorSelector ?? "",
            sourceUnit,
            defeatedUnit
        );
        if (
            state == null
            || sourceUnit?.IsAlive() != true
            || anchorUnit == null
            || _damageResolver == null
            || payload == null
            || payload.MaxAttacks <= 0
        )
        {
            return;
        }

        SkillDefinition skillDefinition = _runtime?.GetSkillDefinitionTyped(payload.SkillId);
        if (skillDefinition?.CombatProfile == null)
            return;
        if (skillDefinition.CombatProfile.Windup != null)
        {
            context.Batch?.AddLogLine("蓄力技能不能通过装备即时攻击自动触发。");
            return;
        }
        IReadOnlyList<CombatEffectDefinition> effectDefinitions =
            skillDefinition.CombatProfile.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>();
        if (effectDefinitions.Count == 0)
            return;

        int attackCount = 0;
        foreach (BattleUnitState targetUnit in CollectImmediateWeaponAttackTargets(
            state,
            sourceUnit,
            defeatedUnit,
            anchorUnit,
            payload,
            skillDefinition
        ))
        {
            if (attackCount >= payload.MaxAttacks)
                break;
            BattleImmediateWeaponAttackService immediateAttackService =
                _runtime?.GetImmediateWeaponAttackService()
                ?? throw new InvalidOperationException(
                    "immediate weapon attack service is not bound"
                );
            BattleImmediateWeaponAttackPlan plan =
                immediateAttackService.PrepareEquipmentReaction(
                    new BattleEquipmentImmediateWeaponAttackRequest(
                        state,
                        sourceUnit,
                        targetUnit,
                        skillDefinition,
                        binding?.TraitId ?? EmptyStringName,
                        binding?.BindingId ?? EmptyStringName,
                        action?.ActionId ?? EmptyStringName,
                        activeBinding.Source
                            ?.SourceEquipmentInstanceId
                            ?? EmptyStringName
                    )
                );
            if (!plan.DefinitionAvailable)
                continue;
            BattleImmediateWeaponAttackResult attackResult =
                immediateAttackService.Execute(
                    plan,
                    context.Batch
                );
            if (!attackResult.CountsTowardMaxAttacks)
                continue;

            attackCount++;
            result?.AddImmediateWeaponAttackResult(
                attackResult.EquipmentSummary
            );
        }
    }

    private IReadOnlyList<BattleUnitState> CollectImmediateWeaponAttackTargets(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleUnitState defeatedUnit,
        BattleUnitState anchorUnit,
        ImmediateWeaponAttackActionPayloadDefinition payload,
        SkillDefinition skillDefinition
    )
    {
        var result = new List<BattleUnitState>();
        if (state == null || sourceUnit == null || anchorUnit == null || payload == null)
            return result;

        int radius = Math.Max(payload.Radius, 0);
        BattleWeaponProjectionValues weaponProjection =
            sourceUnit.GetWeaponProjectionReadViewTyped().Values;
        int weaponAttackRange = Math.Max(weaponProjection.AttackRange, 1);
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
        {
            if (
                candidate == null
                || candidate.IsAlive() != true
                || candidate.unit_id == sourceUnit.unit_id
                || candidate.unit_id == (defeatedUnit?.unit_id ?? EmptyStringName)
                || !ImmediateWeaponAttackTeamFilterPasses(sourceUnit, candidate, payload.TargetTeamFilter)
                || BattleGridDistanceService.GetDistanceBetweenUnits(anchorUnit, candidate) > radius
            )
            {
                continue;
            }
            if (
                payload.RequireWeaponRange
                && BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, candidate)
                    > weaponAttackRange
            )
            {
                continue;
            }
            if (
                skillDefinition?.CombatProfile != null
                && !TargetFilterPasses(sourceUnit, candidate, skillDefinition.CombatProfile.TargetTeamFilter)
            )
            {
                continue;
            }
            result.Add(candidate);
        }
        result.Sort(
            (left, right) =>
            {
                int leftDistance = BattleGridDistanceService.GetDistanceBetweenUnits(anchorUnit, left);
                int rightDistance = BattleGridDistanceService.GetDistanceBetweenUnits(anchorUnit, right);
                if (leftDistance != rightDistance)
                    return leftDistance.CompareTo(rightDistance);
                return left.unit_id == right.unit_id
                    ? 0
                    : string.CompareOrdinal(left.unit_id.ToString(), right.unit_id.ToString());
            }
        );
        return result;
    }

    private static bool ImmediateWeaponAttackTeamFilterPasses(
        BattleUnitState sourceUnit,
        BattleUnitState candidate,
        StringName targetTeamFilter
    )
    {
        StringName filter = ProgressionDataUtils.to_string_name(targetTeamFilter);
        if (filter?.IsEmpty != false)
            filter = BattleTypedNames.TargetFilterEnemy;
        return BattleTargetTeamRules.IsUnitValidForFilter(sourceUnit, candidate, filter);
    }

    private static bool TargetFilterPasses(
        BattleUnitState sourceUnit,
        BattleUnitState candidate,
        StringName targetTeamFilter
    )
    {
        return BattleTargetTeamRules.IsUnitValidForFilter(
            sourceUnit,
            candidate,
            ProgressionDataUtils.to_string_name(targetTeamFilter)
        );
    }

    internal BattleUnitState ResolveEquipmentActionTarget(
        StringName targetSelector,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition fallbackBinding,
        StringName markBindingId,
        StringName markStateKey,
        BattleState battleState
    ) => _targetMarkResolver.ResolveActionTarget(
        targetSelector,
        sourceUnit,
        targetUnit,
        activeBinding,
        fallbackBinding,
        markBindingId,
        markStateKey,
        battleState ?? _runtime?.GetState()
    );

    internal bool EquipmentTargetMatchesRequirements(
        EquipmentAbilityEquipmentTargetRef target,
        EquipmentDurabilityDamageActionPayloadDefinition payload
    )
    {
        if (target == null || payload == null)
            return false;
        if (!EquipmentTargetMatchesRarity(target, payload))
            return false;
        ItemDefinition itemDef = ResolveItemDef(target.ItemId);
        if (itemDef == null)
            return false;
        if (!AllTagsPresent(itemDef, payload.RequiredItemTags))
            return false;
        if (payload.RequiredEquipmentTypeIds != null && payload.RequiredEquipmentTypeIds.Count > 0)
        {
            StringName equipmentTypeId = itemDef.GetEquipmentTypeIdNormalized();
            bool matchedType = false;
            foreach (StringName requiredTypeId in payload.RequiredEquipmentTypeIds)
            {
                if (equipmentTypeId == ProgressionDataUtils.to_string_name(requiredTypeId))
                {
                    matchedType = true;
                    break;
                }
            }
            if (!matchedType)
                return false;
        }
        return true;
    }

    private static bool EquipmentTargetMatchesRarity(
        EquipmentAbilityEquipmentTargetRef target,
        EquipmentDurabilityDamageActionPayloadDefinition payload
    )
    {
        int maxTargetRarity = payload?.MaxTargetRarity ?? -1;
        if (maxTargetRarity < 0)
            return true;
        return target != null
            && EquipmentInstanceState.IsValidRarity(target.Rarity)
            && target.Rarity <= maxTargetRarity;
    }

    internal BattleFatalInterceptResult ResolveFatalIntercept(
        BattleFatalInterceptContext context
    )
    {
        if (context?.TargetUnit == null)
            return BattleFatalInterceptResult.None;

        var attempts = new List<BattleFatalInterceptAttemptResult>();
        foreach (ActiveFatalInterceptCandidate candidate in CollectFatalInterceptCandidates(
            context.TargetUnit
        ))
        {
            EquipmentFatalInterceptDefinition intercept = candidate.Intercept;
            if (
                !BattleDeathResolutionRules.CanDeathPreventionBlock(
                    context.DeathContext,
                    intercept.ProtectionPriority
                )
            )
            {
                attempts.Add(
                    BuildFatalInterceptAttempt(
                        candidate,
                        BattleFatalInterceptAttemptOutcomeKind.BlockedByPriority
                    )
                );
                continue;
            }

            if (
                !EquipmentAbilityUsageRuntime.IsFatalInterceptAttemptAvailable(
                    context.TargetUnit,
                    candidate.Source,
                    candidate.Binding,
                    intercept,
                    context.WorldStep,
                    context.BattleState
                )
            )
            {
                attempts.Add(
                    BuildFatalInterceptAttempt(
                        candidate,
                        BattleFatalInterceptAttemptOutcomeKind.Unavailable
                    )
                );
                continue;
            }

            bool usageConsumed = false;
            if (intercept.ConsumeOnAttempt)
            {
                usageConsumed = EquipmentAbilityUsageRuntime.TryCommitFatalInterceptAttempt(
                    context.TargetUnit,
                    candidate.Source,
                    candidate.Binding,
                    intercept,
                    context.WorldStep,
                    context.BattleState
                );
                if (!usageConsumed)
                {
                    attempts.Add(
                        BuildFatalInterceptAttempt(
                            candidate,
                            BattleFatalInterceptAttemptOutcomeKind.Unavailable
                        )
                    );
                    continue;
                }
            }

            int rolledValue = 0;
            bool rollPassed = true;
            if (intercept.RollGate != null)
            {
                rolledValue = ResolveRollGateValue(0, intercept.RollGate.Roll);
                rollPassed = EquipmentAbilityConditionRules.CompareInt(
                    rolledValue,
                    intercept.RollGate.Compare,
                    intercept.RollGate.Threshold
                );
            }
            if (!rollPassed)
            {
                attempts.Add(
                    BuildFatalInterceptAttempt(
                        candidate,
                        BattleFatalInterceptAttemptOutcomeKind.RollFailed,
                        usageConsumed,
                        rolledValue
                    )
                );
                continue;
            }

            if (!intercept.ConsumeOnAttempt)
            {
                usageConsumed = EquipmentAbilityUsageRuntime.TryCommitFatalInterceptAttempt(
                    context.TargetUnit,
                    candidate.Source,
                    candidate.Binding,
                    intercept,
                    context.WorldStep,
                    context.BattleState
                );
                if (!usageConsumed)
                {
                    attempts.Add(
                        BuildFatalInterceptAttempt(
                            candidate,
                            BattleFatalInterceptAttemptOutcomeKind.Unavailable,
                            false,
                            rolledValue
                        )
                    );
                    continue;
                }
            }

            int recoveredHp = ResolveFatalRecoveryHp(context.TargetUnit, intercept);
            if (recoveredHp <= 0)
            {
                attempts.Add(
                    BuildFatalInterceptAttempt(
                        candidate,
                        BattleFatalInterceptAttemptOutcomeKind.RecoveryFailed,
                        usageConsumed,
                        rolledValue
                    )
                );
                continue;
            }

            context.TargetUnit.SetCurrentHp(recoveredHp);
            if (!context.TargetUnit.IsAlive())
            {
                attempts.Add(
                    BuildFatalInterceptAttempt(
                        candidate,
                        BattleFatalInterceptAttemptOutcomeKind.RecoveryFailed,
                        usageConsumed,
                        rolledValue
                    )
                );
                continue;
            }

            ResolveRescueExtensions(candidate, context);
            ResolveFatalInterceptSuccessActions(candidate, context);
            _temporaryHitPointResolver.ResolveFatalIntercept(
                new ActiveEquipmentAbilityBinding(candidate.Source, candidate.Binding),
                candidate.Intercept,
                context
            );

            attempts.Add(
                BuildFatalInterceptAttempt(
                    candidate,
                    BattleFatalInterceptAttemptOutcomeKind.Intercepted,
                    usageConsumed,
                    rolledValue,
                    context.TargetUnit.GetCurrentHp()
                )
            );
            return new BattleFatalInterceptResult
            {
                Intercepted = true,
                WinningBindingId = candidate.Binding.BindingId,
                WinningInterceptId = intercept.InterceptId,
                RecoveredHp = context.TargetUnit.GetCurrentHp(),
                Attempts = attempts.AsReadOnly(),
            };
        }

        return attempts.Count == 0
            ? BattleFatalInterceptResult.None
            : new BattleFatalInterceptResult { Attempts = attempts.AsReadOnly() };
    }

    private void ResolveFatalInterceptSuccessActions(
        ActiveFatalInterceptCandidate candidate,
        BattleFatalInterceptContext context
    )
    {
        if (context?.TargetUnit == null || candidate.Binding == null)
            return;
        var activeBinding = new ActiveEquipmentAbilityBinding(
            candidate.Source,
            candidate.Binding
        );
        foreach (
            EquipmentAbilityActionDefinition action
            in candidate.Intercept?.SuccessActions
                ?? Array.Empty<EquipmentAbilityActionDefinition>()
        )
        {
            if (
                action?.Kind == EquipmentAbilityActionKind.ApplyStatus
                && action.PayloadDefinition is ApplyStatusActionPayloadDefinition statusPayload
            )
            {
                foreach (
                    BattleUnitState targetUnit
                    in ResolveApplyStatusTargets(
                        statusPayload.TargetSelector,
                        context.TargetUnit,
                        context.SourceUnit,
                        context.BattleState
                    )
                )
                {
                    BattleState fatalState = context.BattleState ?? _runtime?.GetState();
                    BattleEventBatch fatalRerollBatch =
                        context.IsDetachedPreview
                        || (context.BattleState != null && !ReferenceEquals(context.BattleState, _runtime?.GetState()))
                            ? null
                            : _runtime?.GetAttackActionCoordinator()?.CurrentRootBatch;
                    _statusActionResolver.ResolveApplyStatusAction(
                        candidate.Source,
                        candidate.Binding,
                        action,
                        statusPayload,
                        context.TargetUnit,
                        targetUnit,
                        context.SaveContext,
                        addResult: null,
                        battleState: fatalState,
                        rerollBatch: fatalRerollBatch
                    );
                    context.Batch?.AddChangedUnitId(targetUnit.unit_id);
                }
            }
            else if (
                action?.Kind == EquipmentAbilityActionKind.TriggerSkill
                && action.PayloadDefinition is TriggerSkillActionPayloadDefinition skillPayload
            )
            {
                _skillTriggerActionResolver.ResolveTriggerSkillAction(
                    candidate.Binding,
                    action,
                    skillPayload,
                    context.TargetUnit,
                    context.SourceUnit,
                    context.BattleState ?? _runtime?.GetState(),
                    context.Batch,
                    context.SaveContext,
                    addResult: null
                );
            }
        }
    }

    internal BattleFatalInterceptPreviewResult PreviewFatalIntercept(
        BattleFatalInterceptContext context
    )
    {
        if (context?.TargetUnit == null)
            return BattleFatalInterceptPreviewResult.None;

        var previews = new List<BattleFatalInterceptCandidatePreview>();
        var successActionPreviews = new List<BattleEquipmentAbilityActionPreviewResult>();
        var candidates = new List<ActiveFatalInterceptCandidate>(
            CollectFatalInterceptCandidates(context.TargetUnit)
        );
        long remainingFailureBasisPoints = 10000;
        long weightedRecoveryBasisPoints = 0;
        foreach (ActiveFatalInterceptCandidate candidate in candidates)
        {
            EquipmentFatalInterceptDefinition intercept = candidate.Intercept;
            bool blocks = BattleDeathResolutionRules.CanDeathPreventionBlock(
                context.DeathContext,
                intercept.ProtectionPriority
            );
            bool available = blocks
                && EquipmentAbilityUsageRuntime.IsFatalInterceptAttemptAvailable(
                    context.TargetUnit,
                    candidate.Source,
                    candidate.Binding,
                    intercept,
                    context.WorldStep,
                    context.BattleState
                );
            int successBasisPoints = available
                ? EstimateRollGateSuccessBasisPoints(intercept.RollGate)
                : 0;
            int expectedRecoveryHp = EstimateFatalRecoveryHp(
                context.TargetUnit,
                intercept
            );
            if (expectedRecoveryHp <= 0)
                successBasisPoints = 0;
            int reachProbabilityBasisPoints = (int)Math.Clamp(
                remainingFailureBasisPoints,
                0L,
                10000L
            );
            int contributionProbabilityBasisPoints = available
                ? (int)Math.Clamp(
                    remainingFailureBasisPoints * successBasisPoints / 10000,
                    0L,
                    10000L
                )
                : 0;
            IReadOnlyList<BattleEquipmentAbilityActionPreviewResult> candidateActions =
                PreviewFatalInterceptSuccessActions(
                    candidate,
                    context,
                    contributionProbabilityBasisPoints,
                    expectedRecoveryHp
                );
            successActionPreviews.AddRange(candidateActions);
            previews.Add(
                new BattleFatalInterceptCandidatePreview
                {
                    SourceEquipmentInstanceId = candidate.Source.SourceEquipmentInstanceId,
                    BindingId = candidate.Binding.BindingId,
                    InterceptId = intercept.InterceptId,
                    ResolutionOrder = intercept.ResolutionOrder,
                    ProtectionPriority = intercept.ProtectionPriority,
                    Available = available,
                    BlocksDeathSource = blocks,
                    ReachProbabilityBasisPoints = reachProbabilityBasisPoints,
                    SuccessProbabilityBasisPoints = successBasisPoints,
                    ContributionProbabilityBasisPoints =
                        contributionProbabilityBasisPoints,
                    ExpectedRecoveryHp = expectedRecoveryHp,
                    SuccessActionPreviews = candidateActions,
                }
            );
            if (!available || successBasisPoints <= 0)
                continue;

            long successPathBasisPoints =
                remainingFailureBasisPoints * successBasisPoints / 10000;
            weightedRecoveryBasisPoints += successPathBasisPoints * expectedRecoveryHp;
            remainingFailureBasisPoints =
                remainingFailureBasisPoints * (10000 - successBasisPoints) / 10000;
        }

        int interceptProbabilityBasisPoints = (int)Math.Clamp(
            10000 - remainingFailureBasisPoints,
            0L,
            10000L
        );
        return previews.Count == 0
            ? BattleFatalInterceptPreviewResult.None
            : new BattleFatalInterceptPreviewResult
            {
                InterceptProbabilityBasisPoints = interceptProbabilityBasisPoints,
                GuaranteedIntercept = interceptProbabilityBasisPoints >= 10000,
                ExpectedRecoveryHp = (int)Math.Max(
                    Math.Round(weightedRecoveryBasisPoints / 10000.0),
                    0.0
                ),
                ExpectedSurvivalHp = (int)Math.Max(
                    Math.Round(weightedRecoveryBasisPoints / 10000.0),
                    0.0
                ),
                SuccessActionPreviews = successActionPreviews.AsReadOnly(),
                Candidates = previews.AsReadOnly(),
                ContinuationBranches = context.IsDetachedPreview
                    ? BuildFatalInterceptPreviewBranches(context, candidates)
                    : Array.Empty<BattleFatalInterceptPreviewBranch>(),
            };
    }

    private IReadOnlyList<BattleFatalInterceptPreviewBranch>
        BuildFatalInterceptPreviewBranches(
            BattleFatalInterceptContext context,
            IReadOnlyList<ActiveFatalInterceptCandidate> candidates
        )
    {
        BattleFatalInterceptPreviewBranch initial = CloneFatalPreviewBranch(
            context?.BattleState,
            context?.SourceUnit,
            context?.TargetUnit,
            probabilityBasisPoints: 10000
        );
        if (initial == null)
            return Array.Empty<BattleFatalInterceptPreviewBranch>();

        var activeFailureBranches = new List<BattleFatalInterceptPreviewBranch>
        {
            initial,
        };
        var terminalBranches = new List<BattleFatalInterceptPreviewBranch>();
        foreach (
            ActiveFatalInterceptCandidate candidate
            in candidates ?? Array.Empty<ActiveFatalInterceptCandidate>()
        )
        {
            var nextFailureBranches = new List<BattleFatalInterceptPreviewBranch>();
            foreach (BattleFatalInterceptPreviewBranch active in activeFailureBranches)
            {
                BattleUnitState branchTarget = active.TargetUnit;
                EquipmentFatalInterceptDefinition intercept = candidate.Intercept;
                bool blocks = BattleDeathResolutionRules.CanDeathPreventionBlock(
                    context.DeathContext,
                    intercept.ProtectionPriority
                );
                bool available = blocks
                    && EquipmentAbilityUsageRuntime.IsFatalInterceptAttemptAvailable(
                        branchTarget,
                        candidate.Source,
                        candidate.Binding,
                        intercept,
                        context.WorldStep,
                        active.BattleState
                    );
                if (!available)
                {
                    nextFailureBranches.Add(active);
                    continue;
                }

                int successProbability = EstimateRollGateSuccessBasisPoints(
                    intercept.RollGate
                );
                int expectedRecoveryHp = EstimateFatalRecoveryHp(
                    branchTarget,
                    intercept
                );
                if (expectedRecoveryHp <= 0)
                    successProbability = 0;
                successProbability = Math.Clamp(successProbability, 0, 10000);
                int successPathProbability = (int)Math.Clamp(
                    Math.Round(
                        active.ProbabilityBasisPoints
                            * successProbability
                            / 10000.0
                    ),
                    0.0,
                    active.ProbabilityBasisPoints
                );
                int failurePathProbability = Math.Max(
                    active.ProbabilityBasisPoints - successPathProbability,
                    0
                );

                if (failurePathProbability > 0)
                {
                    BattleFatalInterceptPreviewBranch failure = CloneFatalPreviewBranch(
                        active.BattleState,
                        active.SourceUnit,
                        active.TargetUnit,
                        failurePathProbability
                    );
                    if (
                        failure != null
                        && (
                            !intercept.ConsumeOnAttempt
                            || TryCommitFatalPreviewAttempt(
                                failure.TargetUnit,
                                failure.BattleState,
                                candidate,
                                context.WorldStep
                            )
                        )
                    )
                    {
                        nextFailureBranches.Add(failure);
                    }
                    else
                    {
                        BattleFatalInterceptPreviewBranch fallbackFailure = CloneFatalPreviewBranch(
                            active.BattleState,
                            active.SourceUnit,
                            active.TargetUnit,
                            failurePathProbability
                        );
                        if (fallbackFailure != null)
                            nextFailureBranches.Add(fallbackFailure);
                    }
                }

                if (successPathProbability <= 0)
                    continue;
                BattleFatalInterceptPreviewBranch success = CloneFatalPreviewBranch(
                    active.BattleState,
                    active.SourceUnit,
                    active.TargetUnit,
                    successPathProbability
                );
                if (
                    success == null
                    || !TryCommitFatalPreviewAttempt(
                        success.TargetUnit,
                        success.BattleState,
                        candidate,
                        context.WorldStep
                    )
                )
                {
                    BattleFatalInterceptPreviewBranch unavailable = CloneFatalPreviewBranch(
                        active.BattleState,
                        active.SourceUnit,
                        active.TargetUnit,
                        successPathProbability
                    );
                    if (unavailable != null)
                        nextFailureBranches.Add(unavailable);
                    continue;
                }

                success.TargetUnit.SetCurrentHp(expectedRecoveryHp);
                var successContext = new BattleFatalInterceptContext
                {
                    SourceUnit = success.SourceUnit,
                    TargetUnit = success.TargetUnit,
                    BattleState = success.BattleState,
                    DeathContext = context.DeathContext,
                    HpBefore = context.HpBefore,
                    HpDamage = context.HpDamage,
                    ProjectedHp = context.ProjectedHp,
                    WorldStep = context.WorldStep,
                    Batch = null,
                    SaveContext = context.SaveContext,
                    IsDetachedPreview = true,
                    DetachedPreviewDepth = context.DetachedPreviewDepth,
                    DamageTag = context.DamageTag,
                    OriginalAnchor = context.OriginalAnchor ?? context.TargetUnit.GetAnchorCoord(),
                };
                PreviewFatalInterceptSuccessActions(
                    candidate,
                    successContext,
                    triggerProbabilityBasisPoints: 10000,
                    expectedRecoveryHp,
                    applyToBranchState: true
                );
                terminalBranches.Add(
                    new BattleFatalInterceptPreviewBranch
                    {
                        ProbabilityBasisPoints = success.ProbabilityBasisPoints,
                        BattleState = success.BattleState,
                        SourceUnit = success.SourceUnit,
                        TargetUnit = success.TargetUnit,
                        Intercepted = true,
                        WinningBindingId = candidate.Binding.BindingId,
                        WinningInterceptId = intercept.InterceptId,
                    }
                );
            }
            activeFailureBranches = nextFailureBranches;
        }

        foreach (BattleFatalInterceptPreviewBranch failure in activeFailureBranches)
        {
            failure.TargetUnit.MarkDead();
            BattleEquipmentDefenseRules.RevokeSourceBoundGrants(failure.BattleState, failure.TargetUnit.unit_id);
            BattleEquipmentDefenseRules.RefreshAuraImmunities(failure.BattleState, _runtime?.GetGridService());
            terminalBranches.Add(failure);
        }
        return terminalBranches.AsReadOnly();
    }

    private static BattleFatalInterceptPreviewBranch CloneFatalPreviewBranch(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int probabilityBasisPoints
    )
    {
        if (targetUnit == null || probabilityBasisPoints <= 0)
            return null;
        BattleDetachedPreviewState detached =
            state?.HasPreviewBacking == true
                ? BattleDetachedPreviewState.Fork(state, sourceUnit, targetUnit)
                : BattleDetachedPreviewState.Create(state, sourceUnit, targetUnit);
        BattleUnitState targetClone = detached.GetUnit(targetUnit.unit_id);
        if (targetClone == null)
            return null;
        BattleUnitState sourceClone = sourceUnit != null
            ? detached.GetUnit(sourceUnit.unit_id)
            : null;
        return new BattleFatalInterceptPreviewBranch
        {
            ProbabilityBasisPoints = Math.Clamp(probabilityBasisPoints, 0, 10000),
            BattleState = detached.State,
            SourceUnit = sourceClone,
            TargetUnit = targetClone,
        };
    }

    private static bool TryCommitFatalPreviewAttempt(
        BattleUnitState targetUnit,
        BattleState battleState,
        ActiveFatalInterceptCandidate candidate,
        int worldStep
    ) =>
        EquipmentAbilityUsageRuntime.TryCommitFatalInterceptAttempt(
            targetUnit,
            candidate.Source,
            candidate.Binding,
            candidate.Intercept,
            worldStep,
            battleState
        );

    private IReadOnlyList<BattleEquipmentAbilityActionPreviewResult>
        PreviewFatalInterceptSuccessActions(
            ActiveFatalInterceptCandidate candidate,
            BattleFatalInterceptContext context,
            int triggerProbabilityBasisPoints,
            int expectedRecoveryHp,
            bool applyToBranchState = false
        )
    {
        var results = new List<BattleEquipmentAbilityActionPreviewResult>();
        int probability = Math.Clamp(triggerProbabilityBasisPoints, 0, 10000);
        bool canApply =
            applyToBranchState
            && context?.IsDetachedPreview == true
            && probability >= 10000
            && expectedRecoveryHp > 0;
        if (canApply)
            context.TargetUnit.SetCurrentHp(expectedRecoveryHp);

        Vector2I rescueOrigin = context.OriginalAnchor ?? context.TargetUnit.GetAnchorCoord();
        if (canApply)
        {
            if (candidate.Intercept.UpgradeTraitId?.IsEmpty == false && context.TargetUnit.HasEffectiveTrait(candidate.Intercept.UpgradeTraitId))
                TryRelocateAfterRescue(context, rescueOrigin, candidate.Intercept.UpgradedSafeTeleportRadius);
            ResolvePostProtectionRelocations(context, rescueOrigin);
        }
        if (probability > 0 && candidate.Intercept.OriginBurstSkillId?.IsEmpty == false)
        {
            var burst = ResolveOriginBurst(candidate, context, rescueOrigin, preview: true,
                probability, applyToDetachedState: canApply);
            if (burst != null) results.Add(burst);
        }
        var activeBinding = new ActiveEquipmentAbilityBinding(
            candidate.Source,
            candidate.Binding
        );
        results.AddRange(
            _temporaryHitPointResolver.PreviewFatalIntercept(
                activeBinding,
                candidate.Intercept,
                context,
                probability,
                canApply
            )
        );

        foreach (
            EquipmentAbilityActionDefinition action
            in candidate.Intercept?.SuccessActions
                ?? Array.Empty<EquipmentAbilityActionDefinition>()
        )
        {
            if (
                action?.Kind == EquipmentAbilityActionKind.ApplyStatus
                && action.PayloadDefinition is ApplyStatusActionPayloadDefinition statusPayload
            )
            {
                bool applied = false;
                if (canApply)
                {
                    foreach (
                        BattleUnitState targetUnit
                        in ResolveApplyStatusTargets(
                            statusPayload.TargetSelector,
                            context.TargetUnit,
                            context.SourceUnit,
                            context.BattleState
                        )
                    )
                    {
                        _statusActionResolver.ResolveApplyStatusAction(
                            candidate.Source,
                            candidate.Binding,
                            action,
                            statusPayload,
                            context.TargetUnit,
                            targetUnit,
                            context.SaveContext,
                            addResult: null,
                            battleState: context.BattleState ?? _runtime?.GetState(),
                            rerollBatch: null
                        );
                        applied = true;
                    }
                }
                results.Add(
                    new BattleEquipmentAbilityActionPreviewResult
                    {
                        BindingId = candidate.Binding.BindingId,
                        ActionId = action.ActionId,
                        ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                        TriggerProbabilityBasisPoints = probability,
                        Guaranteed = probability >= 10000,
                        Applied = applied,
                        Conditional = probability > 0 && probability < 10000,
                        Supported = true,
                    }
                );
            }
            else if (
                action?.Kind == EquipmentAbilityActionKind.TriggerSkill
                && action.PayloadDefinition is TriggerSkillActionPayloadDefinition skillPayload
            )
            {
                results.Add(
                    _skillTriggerActionResolver.PreviewTriggerSkillAction(
                        candidate.Binding,
                        action,
                        skillPayload,
                        context.TargetUnit,
                        context.SourceUnit,
                        context.BattleState,
                        probability,
                        context.DetachedPreviewDepth
                    )
                );
            }
            else if (action != null)
            {
                results.Add(
                    new BattleEquipmentAbilityActionPreviewResult
                    {
                        BindingId = candidate.Binding.BindingId,
                        ActionId = action.ActionId,
                        ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                        TriggerProbabilityBasisPoints = probability,
                        Guaranteed = probability >= 10000,
                        Conditional = probability > 0 && probability < 10000,
                        Supported = false,
                        UnsupportedReason = "fatal_success_action_kind_not_supported",
                    }
                );
            }
        }
        return results.AsReadOnly();
    }

    private int ResolveFatalRecoveryHp(
        BattleUnitState targetUnit,
        EquipmentFatalInterceptDefinition intercept
    )
    {
        if (targetUnit == null || intercept == null)
            return 0;
        if (intercept.RecoveryKind == EquipmentFatalInterceptRecoveryKind.MaxHpPercent)
            return ResolveFatalPercentRecovery(targetUnit, intercept);
        if (_forcedFatalRecoveryValuesForTests.Count > 0)
            return _forcedFatalRecoveryValuesForTests.Dequeue();
        return RollDiceExpression(intercept.RecoveryDice);
    }

    private static int EstimateFatalRecoveryHp(
        BattleUnitState targetUnit,
        EquipmentFatalInterceptDefinition intercept
    )
    {
        if (targetUnit == null || intercept == null)
            return 0;
        if (intercept.RecoveryKind == EquipmentFatalInterceptRecoveryKind.MaxHpPercent)
            return ResolveFatalPercentRecovery(targetUnit, intercept);
        if (intercept.RecoveryDice == null)
            return 0;
        double total = Math.Max(intercept.RecoveryDice.FlatBonus, 0);
        foreach (
            DiceExpressionTermDefinition term
            in intercept.RecoveryDice.Terms ?? Array.Empty<DiceExpressionTermDefinition>()
        )
        {
            if (term == null || term.DiceCount <= 0 || term.DiceSides <= 0)
                continue;
            total += term.DiceCount * (term.DiceSides + 1) / 2.0;
        }
        return Math.Max((int)Math.Round(total), 0);
    }

    private static int ResolveFatalPercentRecovery(BattleUnitState targetUnit, EquipmentFatalInterceptDefinition intercept)
    {
        if (intercept.RecoveryMinimumHp == 0 && intercept.UpgradeTraitId?.IsEmpty != false)
            return ResolveMaxHpPercentRecovery(targetUnit, intercept.RecoveryPercentBasisPoints);
        int maxHp = Math.Max(targetUnit?.attribute_snapshot?.GetValue(AttributeService.HP_MAX) ?? 0, 1);
        int minimum = intercept.UpgradeTraitId?.IsEmpty == false && targetUnit.HasEffectiveTrait(intercept.UpgradeTraitId)
            ? intercept.UpgradedRecoveryMinimumHp : intercept.RecoveryMinimumHp;
        long rounded = ((long)maxHp * Math.Clamp(intercept.RecoveryPercentBasisPoints, 0, 10000) + 5000L) / 10000L;
        return (int)Math.Min(maxHp, Math.Max(minimum, rounded));
    }

    private static int ResolveMaxHpPercentRecovery(
        BattleUnitState targetUnit,
        int recoveryPercentBasisPoints
    )
    {
        int maxHp = Math.Max(
            targetUnit?.attribute_snapshot?.GetValue(AttributeService.HP_MAX) ?? 0,
            1
        );
        int basisPoints = Math.Clamp(recoveryPercentBasisPoints, 0, 10000);
        long recovered = ((long)maxHp * basisPoints + 9999L) / 10000L;
        return (int)Math.Clamp(recovered, 0L, maxHp);
    }

    internal static int EstimateRollGateSuccessBasisPoints(
        EquipmentRollGateDefinition rollGate
    )
    {
        if (rollGate == null)
            return 10000;
        DiceExpressionDefinition dice = rollGate.Roll;
        if (dice == null)
            return 0;

        int totalDice = 0;
        int maximum = Math.Max(dice.FlatBonus, 0);
        foreach (
            DiceExpressionTermDefinition term
            in dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>()
        )
        {
            long proposedMaximum =
                (long)maximum + (long)(term?.DiceCount ?? 0) * (term?.DiceSides ?? 0);
            if (
                term == null
                || term.DiceCount <= 0
                || term.DiceSides <= 0
                || (long)totalDice + term.DiceCount > 64L
                || proposedMaximum > 10000L
            )
            {
                return 0;
            }
            totalDice += term.DiceCount;
            maximum = (int)proposedMaximum;
        }
        if (totalDice <= 0)
            return 0;

        double[] distribution = new double[maximum + 1];
        int baseValue = Math.Max(dice.FlatBonus, 0);
        distribution[baseValue] = 1.0;
        int currentMaximum = baseValue;
        foreach (
            DiceExpressionTermDefinition term
            in dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>()
        )
        {
            for (int dieIndex = 0; dieIndex < term.DiceCount; dieIndex++)
            {
                var next = new double[maximum + 1];
                for (int value = 0; value <= currentMaximum; value++)
                {
                    double probability = distribution[value];
                    if (probability <= 0.0)
                        continue;
                    for (int face = 1; face <= term.DiceSides; face++)
                        next[value + face] += probability / term.DiceSides;
                }
                currentMaximum += term.DiceSides;
                distribution = next;
            }
        }

        double successProbability = 0.0;
        for (int value = 0; value <= currentMaximum; value++)
        {
            if (EquipmentAbilityConditionRules.CompareInt(value, rollGate.Compare, rollGate.Threshold))
                successProbability += distribution[value];
        }
        return Math.Clamp((int)Math.Round(successProbability * 10000.0), 0, 10000);
    }

    private IEnumerable<ActiveFatalInterceptCandidate> CollectFatalInterceptCandidates(
        BattleUnitState targetUnit
    )
    {
        var result = new List<ActiveFatalInterceptCandidate>();
        foreach (ActiveEquipmentAbilityBinding activeBinding in CollectActiveBindings(targetUnit))
        {
            foreach (
                EquipmentFatalInterceptDefinition intercept
                in activeBinding.Binding?.FatalIntercepts
                    ?? Array.Empty<EquipmentFatalInterceptDefinition>()
            )
            {
                if (intercept != null)
                {
                    result.Add(
                        new ActiveFatalInterceptCandidate(
                            activeBinding.Source,
                            activeBinding.Binding,
                            intercept
                        )
                    );
                }
            }
        }
        result.Sort(CompareFatalInterceptCandidates);
        return result;
    }

    private static int CompareFatalInterceptCandidates(
        ActiveFatalInterceptCandidate left,
        ActiveFatalInterceptCandidate right
    )
    {
        int orderCompare = left.Intercept.ResolutionOrder.CompareTo(
            right.Intercept.ResolutionOrder
        );
        if (orderCompare != 0)
            return orderCompare;
        if (left.Binding.BindingId != right.Binding.BindingId)
        {
            int bindingCompare = string.CompareOrdinal(
                left.Binding.BindingId.ToString(),
                right.Binding.BindingId.ToString()
            );
            if (bindingCompare != 0)
                return bindingCompare;
        }
        if (left.Source.EffectiveInstanceKey != right.Source.EffectiveInstanceKey)
        {
            int sourceCompare = string.CompareOrdinal(
                left.Source.EffectiveInstanceKey.ToString(),
                right.Source.EffectiveInstanceKey.ToString()
            );
            if (sourceCompare != 0)
                return sourceCompare;
        }
        return left.Intercept.InterceptId == right.Intercept.InterceptId
            ? 0
            : string.CompareOrdinal(
                left.Intercept.InterceptId.ToString(),
                right.Intercept.InterceptId.ToString()
            );
    }

    private static BattleFatalInterceptAttemptResult BuildFatalInterceptAttempt(
        ActiveFatalInterceptCandidate candidate,
        BattleFatalInterceptAttemptOutcomeKind outcome,
        bool usageConsumed = false,
        int rolledValue = 0,
        int recoveredHp = 0
    ) =>
        new()
        {
            SourceEquipmentInstanceId = candidate.Source.SourceEquipmentInstanceId,
            BindingId = candidate.Binding.BindingId,
            InterceptId = candidate.Intercept.InterceptId,
            ResolutionOrder = candidate.Intercept.ResolutionOrder,
            ProtectionPriority = candidate.Intercept.ProtectionPriority,
            Outcome = outcome,
            UsageConsumed = usageConsumed,
            RolledValue = rolledValue,
            RecoveredHp = Math.Max(recoveredHp, 0),
        };

    internal bool RollGatePasses(
        EquipmentRollGateDefinition rollGate,
        StringName bindingId,
        StringName reactionId,
        StringName actionId,
        int forcedRollValue,
        BattleEquipmentAbilityAfterHitResult result
    )
    {
        if (rollGate == null)
            return true;
        int rolledValue = ResolveRollGateValue(forcedRollValue, rollGate.Roll);
        bool passed = EquipmentAbilityConditionRules.CompareInt(
            rolledValue,
            rollGate.Compare,
            rollGate.Threshold
        );
        result?.AddRoll(
            new BattleEquipmentAbilityRollResult
            {
                BindingId = bindingId,
                ReactionId = reactionId,
                ActionId = actionId,
                RolledValue = rolledValue,
                Compare = rollGate.Compare,
                Threshold = rollGate.Threshold,
                Passed = passed,
            }
        );
        return passed;
    }

    // §6.1 reaction TU 冷却 gate：只读。current_tu - last_triggered_tu >= cooldown_tu
    // 才放行；从未触发（无 charge 记录）视为已冷却。preview / AI 估值必须只走这里，
    // 不调用 Commit。
    internal bool ReactionActionCooldownPasses(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action,
        BattleUnitState sourceUnit,
        int currentTu
    )
    {
        int cooldownTu = Math.Max(reaction?.CooldownTu ?? 0, 0);
        if (cooldownTu <= 0)
        {
            return true;
        }
        StringName chargeKey =
            BattleEquipmentAbilityStateResolver.BuildReactionCooldownChargeKey(
                activeBinding.Source,
                binding,
                reaction,
                action
            );
        return BattleEquipmentAbilityStateResolver.IsReactionCooldownElapsed(
            sourceUnit,
            chargeKey,
            cooldownTu,
            currentTu
        );
    }

    // §6.1 成功触发时写 last_triggered_tu（battle-local per-battle charge）。
    internal void CommitReactionActionCooldown(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action,
        BattleUnitState sourceUnit,
        int currentTu
    )
    {
        int cooldownTu = Math.Max(reaction?.CooldownTu ?? 0, 0);
        if (cooldownTu <= 0)
        {
            return;
        }
        StringName chargeKey =
            BattleEquipmentAbilityStateResolver.BuildReactionCooldownChargeKey(
                activeBinding.Source,
                binding,
                reaction,
                action
            );
        BattleEquipmentAbilityStateResolver.CommitReactionCooldown(
            sourceUnit,
            chargeKey,
            currentTu
        );
    }

    private int ResolveRollGateValue(int forcedRollValue, DiceExpressionDefinition dice)
    {
        if (forcedRollValue > 0)
            return forcedRollValue;
        if (_forcedRollGateValuesForTests.Count > 0)
            return _forcedRollGateValuesForTests.Dequeue();
        return RollDiceExpression(dice);
    }

    internal static int RollDiceExpression(DiceExpressionDefinition dice)
    {
        if (dice == null)
            return 0;
        int total = Math.Max(dice.FlatBonus, 0);
        foreach (DiceExpressionTermDefinition term in dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>())
        {
            if (term == null || term.DiceCount <= 0 || term.DiceSides <= 0)
                continue;
            for (int index = 0; index < term.DiceCount; index++)
                total += TrueRandomSeedService.RandiRange(1, term.DiceSides);
        }
        return total;
    }

    internal static string ResolveActionLabel(
        EquipmentAbilityBindingDefinition binding,
        string actionLabel
    )
    {
        string label = actionLabel?.StripEdges() ?? "";
        if (label.Length > 0)
            return label;
        return binding?.BindingId.ToString() ?? "";
    }

    internal static BattleUnitState ResolveSubject(
        StringName subject,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    )
    {
        if (subject == "source" || subject == "attacker" || subject == "owner")
            return sourceUnit;
        if (
            subject == "target"
            || subject == "attack_target"
            || subject == "defender"
            || subject == "defeated"
            || subject == "victim"
            || subject == "skill_target"
            || subject == "selected_target"
        )
            return targetUnit;
        return null;
    }

    internal static IEnumerable<BattleUnitState> ResolveApplyStatusTargets(
        StringName targetSelector,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleState battleState
    )
    {
        StringName selector = ProgressionDataUtils.to_string_name(targetSelector);
        if (
            selector == "adjacent_enemies_of_target"
            || selector == "adjacent_enemies_of_defeated"
            || selector == "adjacent_enemies_of_victim"
        )
        {
            if (battleState == null || sourceUnit == null || targetUnit == null)
                yield break;
            foreach (BattleUnitState candidate in battleState.GetUnitsTyped())
            {
                if (
                    candidate == null
                    || candidate.unit_id == targetUnit.unit_id
                    || !BattleTargetTeamRules.IsUnitValidForFilter(
                        sourceUnit,
                        candidate,
                        BattleTypedNames.TargetFilterEnemy
                    )
                    || BattleGridDistanceService.GetDistanceBetweenUnits(targetUnit, candidate) > 1
                )
                {
                    continue;
                }
                yield return candidate;
            }
            yield break;
        }

        BattleUnitState resolved = ResolveSubject(selector, sourceUnit, targetUnit);
        if (resolved != null)
            yield return resolved;
    }

    internal string GetOrCreateChargeSourceKey(ActiveEquipmentAbilityBinding active) =>
        GetOrCreateChargeSourceKey(active.Source.EffectiveInstanceKey, active.Binding.BindingId);

    internal string GetOrCreateChargeSourceKey(
        StringName effectiveInstanceKey,
        StringName bindingId
    )
    {
        var cacheKey = (effectiveInstanceKey, bindingId);
        if (!_chargeSourceKeyCache.TryGetValue(cacheKey, out string key))
        {
            key = ChargeSourceKey(effectiveInstanceKey, bindingId);
            _chargeSourceKeyCache[cacheKey] = key;
        }
        return key;
    }

    internal string GetOrCreateDefenseSourceKey(
        BattleEquipmentAbilitySourceReadView source,
        StringName bindingId,
        StringName profileId
    )
    {
        var cacheKey = (source.EffectiveInstanceKey, bindingId, profileId);
        if (!_defenseSourceKeyCache.TryGetValue(cacheKey, out string key))
        {
            key = BattleEquipmentDefenseActivationRules.SourceKey(source, bindingId, profileId);
            _defenseSourceKeyCache[cacheKey] = key;
        }
        return key;
    }

    internal StringName GetOrCreateSpellStateKey(
        BattleEquipmentSpellSource source,
        string purpose
    )
    {
        var cacheKey = (source.EffectiveInstanceKey, source.BindingId, source.Modifier.ModifierId, purpose);
        if (!_spellStateKeyCache.TryGetValue(cacheKey, out StringName stateKey))
        {
            stateKey = source.StateKey(purpose);
            _spellStateKeyCache[cacheKey] = stateKey;
        }
        return stateKey;
    }

    internal IReadOnlyList<ActiveEquipmentAbilityBinding> CollectActiveBindings(
        BattleUnitState unit
    ) => QueryActiveBindings(unit);

    internal IReadOnlyList<ActiveEquipmentAbilityBinding> CollectActiveBindings(
        BattleUnitState unit,
        List<ActiveEquipmentAbilityBinding> destList,
        BindingCapability capabilityMask = BindingCapability.None
    ) => QueryActiveBindings(unit, capabilityMask, destination: destList);

    private IReadOnlyList<ActiveEquipmentAbilityBinding> QueryActiveBindings(
        BattleUnitState unit,
        BindingCapability capabilityMask = BindingCapability.None,
        EquipmentAbilityTriggerKind? trigger = null,
        List<ActiveEquipmentAbilityBinding> destination = null
    )
    {
        destination?.Clear();
        if (unit == null
            || (unit.GetEquipmentAbilitySourcesReadViewTyped().Count == 0
                && unit.GetStatusEffectCountTyped() == 0))
            return destination ?? (IReadOnlyList<ActiveEquipmentAbilityBinding>)Array.Empty<ActiveEquipmentAbilityBinding>();
        _runtime?.GetActiveEquipmentBindingIndexTyped()?.Collect(
            unit, ref destination, capabilityMask, trigger, stopAtFirst: false
        );
        return destination ?? (IReadOnlyList<ActiveEquipmentAbilityBinding>)Array.Empty<ActiveEquipmentAbilityBinding>();
    }

    private bool HasActiveBinding(BattleUnitState unit, BindingCapability capabilityMask)
    {
        if (unit == null
            || (unit.GetEquipmentAbilitySourcesReadViewTyped().Count == 0
                && unit.GetStatusEffectCountTyped() == 0))
            return false;
        List<ActiveEquipmentAbilityBinding> unused = null;
        return _runtime?.GetActiveEquipmentBindingIndexTyped()?.Collect(
            unit, ref unused, capabilityMask, trigger: null, stopAtFirst: true
        ) == true;
    }

    internal ItemDefinition ResolveItemDef(StringName itemId)
    {
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs =
            _runtime?.GetItemDefIndexTyped();
        return itemId?.IsEmpty == false
            && itemDefs != null
            && itemDefs.TryGetValue(itemId, out ItemDefinition itemDef)
            ? itemDef
            : null;
    }

    internal static bool AllTagsPresent(
        ItemDefinition itemDef,
        IReadOnlyList<StringName> requiredTags
    )
    {
        if (requiredTags == null || requiredTags.Count == 0)
            return true;
        foreach (StringName requiredTag in requiredTags)
            if (!BattleEquipmentRequirementRules.ItemHasTag(itemDef, requiredTag))
                return false;
        return true;
    }

    internal static bool AnyTagPresent(
        ItemDefinition itemDef,
        IReadOnlyList<StringName> requiredTags
    )
    {
        if (requiredTags == null || requiredTags.Count == 0)
            return true;
        foreach (StringName requiredTag in requiredTags)
            if (BattleEquipmentRequirementRules.ItemHasTag(itemDef, requiredTag))
                return true;
        return false;
    }

    internal readonly record struct ActiveEquipmentAbilityBinding(
        BattleEquipmentAbilitySourceReadView Source,
        EquipmentAbilityBindingDefinition Binding
    )
    {
        internal int Priority { get; init; }
        internal string OrdinalId { get; init; }
    }

    private readonly record struct ActiveMovementTrailCandidate(
        BattleEquipmentAbilitySourceReadView Source,
        EquipmentAbilityBindingDefinition Binding,
        EquipmentMovementTrailDefinition Trail
    );

    private static int CompareMovementTrailCandidate(
        ActiveMovementTrailCandidate left,
        ActiveMovementTrailCandidate right
    )
    {
        int priorityOrder = right.Trail.Priority.CompareTo(left.Trail.Priority);
        if (priorityOrder != 0)
            return priorityOrder;
        if (left.Binding.BindingId != right.Binding.BindingId)
        {
            int bindingOrder = string.CompareOrdinal(
                left.Binding.BindingId.ToString(),
                right.Binding.BindingId.ToString()
            );
            if (bindingOrder != 0)
                return bindingOrder;
        }
        if (left.Trail.TrailId != right.Trail.TrailId)
        {
            int trailOrder = string.CompareOrdinal(
                left.Trail.TrailId.ToString(),
                right.Trail.TrailId.ToString()
            );
            if (trailOrder != 0)
                return trailOrder;
        }
        StringName leftKey = left.Source?.EffectiveInstanceKey;
        StringName rightKey = right.Source?.EffectiveInstanceKey;
        if (leftKey == rightKey)
            return 0;
        return string.CompareOrdinal(
            leftKey is not null && !leftKey.IsEmpty ? leftKey.ToString() : "",
            rightKey is not null && !rightKey.IsEmpty ? rightKey.ToString() : ""
        );
    }

    private readonly record struct ActiveFatalInterceptCandidate(
        BattleEquipmentAbilitySourceReadView Source,
        EquipmentAbilityBindingDefinition Binding,
        EquipmentFatalInterceptDefinition Intercept
    );
}
