using System;
using System.Collections.Generic;
using Godot;

internal enum SilvermoonCandidateMode
{
    Baseline,
    Persistent,
    DayVolley,
    MoonVolley,
}

/// <summary>
/// Test-only resolver used to exercise the Silvermoon candidate against real battle commands.
/// It intentionally does not model content projection, command selection UI, usage persistence,
/// environment producers, or production reaction ordering.
/// </summary>
internal sealed partial class SilvermoonCandidateDamageResolver : BattleDamageResolver
{
    private static readonly StringName RadiantDamageTag = "radiant";
    private static readonly StringName EchoSkillId = "silvermoon_candidate_echo";
    private static readonly StringName VolleySkillId = "silvermoon_candidate_volley";

    private readonly SilvermoonCandidateMode _mode;
    private readonly Random _nativeRandom;
    private readonly Random _supplementalRandom;
    private readonly Dictionary<string, int> _resolvedSkillCalls = new(
        StringComparer.Ordinal
    );
    private readonly HashSet<StringName> _echoTargets = new();
    private readonly HashSet<StringName> _hitTargets = new();
    private readonly List<BattleUnitState> _scatterTargets = new();

    private BattleUnitState _source;
    private BattleUnitState _anchor;
    private BattleUnitState _unbuffedCarrier;
    private BattleEventBatch _latestBatch;
    private Vector2I? _anchorHitCoord;
    private StringName _anchorFaction;
    private bool _scatter;
    private bool _resolvingSupplement;

    internal SilvermoonCandidateDamageResolver(SilvermoonCandidateMode mode, int seed)
    {
        _mode = mode;
        _nativeRandom = new Random(seed);
        _supplementalRandom = new Random(unchecked(seed ^ (int)0x6D2B79F5));
    }

    internal int MoonlightHpDamage { get; private set; }
    internal int VolleyHpDamage { get; private set; }
    internal int VolleyUses { get; private set; }
    internal int AttackAttempts { get; private set; }
    internal int AttackHits { get; private set; }
    internal int EchoTriggers { get; private set; }
    internal IReadOnlyDictionary<string, int> ResolvedSkillCalls => _resolvedSkillCalls;
    internal bool HasOpenCommand
    {
        get
        {
            if (_source == null)
                return false;
            if (_source.IsAlive())
                return true;
            ClearCommandState();
            return false;
        }
    }

    internal void BeginCommand(
        BattleUnitState source,
        BattleUnitState anchor,
        IReadOnlyList<BattleUnitState> scatterTargets,
        bool scatter
    )
    {
        if (HasOpenCommand)
            throw new InvalidOperationException("Silvermoon candidate command is already open.");
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _anchor = anchor ?? throw new ArgumentNullException(nameof(anchor));
        _scatter = scatter;
        _latestBatch = null;
        _anchorHitCoord = null;
        _anchorFaction = anchor.faction_id;
        _echoTargets.Clear();
        _hitTargets.Clear();
        _scatterTargets.Clear();
        _unbuffedCarrier = BuildUnbuffedCarrier(source);

        AddScatterTarget(anchor);
        foreach (BattleUnitState target in scatterTargets ?? Array.Empty<BattleUnitState>())
        {
            if (_scatterTargets.Count >= 3)
                break;
            AddScatterTarget(target);
        }
    }

    internal void CompleteCommand(BattleState state)
    {
        try
        {
            if (!HasOpenCommand
                || !UsesVolley
                || VolleyUses >= 3
                || state == null
                || _anchor == null
                || _anchorHitCoord == null)
                return;
            if (!_hitTargets.Contains(_anchor.unit_id) || !_source.IsAlive())
                return;

            if (!_scatter)
            {
                if (!_anchor.IsAlive())
                    return;
                VolleyUses++;
                ApplyVolleyDamage(state, _anchor, MoonVolleyDice(focus: true));
                return;
            }

            var validTargets = new List<BattleUnitState>(3);
            foreach (BattleUnitState target in _scatterTargets)
            {
                if (validTargets.Count >= 3)
                    break;
                if (!IsValidScatterTarget(target))
                    continue;
                validTargets.Add(target);
            }
            if (validTargets.Count == 0)
                return;
            VolleyUses++;
            foreach (BattleUnitState target in validTargets)
                ApplyVolleyDamage(state, target, MoonVolleyDice(focus: false));
        }
        finally
        {
            ClearCommandState();
        }
    }

    public override int _roll_damage_die(int diceSides)
    {
        int normalizedSides = Math.Max(diceSides, 1);
        return _nativeRandom.Next(1, normalizedSides + 1);
    }

    internal override AttackEffectResolutionResult ResolveAttackEffects(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        AttackCheckInput attackCheck,
        AttackContext attackContext
    )
    {
        IReadOnlyList<CombatEffectDefinition> original = Materialize(effectDefinitions);
        if (!Qualifies(
                sourceUnit,
                attackContext?.DamageOriginKind ?? BattleDamageOriginKind.Unknown
            )
            || !HasDamageEffect(original))
        {
            AttackEffectResolutionResult passthrough = base.ResolveAttackEffects(
                sourceUnit,
                targetUnit,
                original,
                attackCheck,
                attackContext
            );
            ClearIfSourceDied();
            return passthrough;
        }

        StringName resolvedSkillId = attackContext?.SkillId ?? new StringName("");
        if (resolvedSkillId == new StringName(""))
            resolvedSkillId = attackCheck.SkillId;
        RecordResolvedSkillCall(resolvedSkillId);
        AttackAttempts++;
        _latestBatch = attackContext?.EventBatch ?? _latestBatch;
        AttackEffectResolutionResult result = base.ResolveAttackEffects(
            sourceUnit,
            targetUnit,
            TransformMainDamage(original),
            attackCheck,
            attackContext
        );
        if (_source == null || !_source.IsAlive())
        {
            ClearCommandState();
            return result;
        }
        if (!result.AttackSuccess)
            return result;

        AttackHits++;
        RecordHit(targetUnit);

        if (UsesPersistentBonus && targetUnit != null && _echoTargets.Add(targetUnit.unit_id))
        {
            EchoTriggers++;
            AttackEffectResolutionResult echo = ApplySupplement(
                _unbuffedCarrier,
                targetUnit,
                attackContext?.BattleState,
                attackContext?.EventBatch,
                RollSupplementalDice(2),
                1.0,
                EchoSkillId
            );
            MoonlightHpDamage += Math.Max(echo.HpDamage, 0);
            result = MergeDamage(result, echo);
        }
        return result;
    }

    internal override AttackEffectResolutionResult ResolveEffects(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        DamageResolutionContext context
    )
    {
        IReadOnlyList<CombatEffectDefinition> original = Materialize(effectDefinitions);
        if (_resolvingSupplement
            || !Qualifies(
                sourceUnit,
                context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown
            )
            || !HasDamageEffect(original))
        {
            AttackEffectResolutionResult passthrough =
                base.ResolveEffects(sourceUnit, targetUnit, original, context);
            ClearIfSourceDied();
            return passthrough;
        }

        RecordResolvedSkillCall(context?.SkillId ?? new StringName(""));
        _latestBatch = context?.DamageApplicationHookBatch ?? _latestBatch;
        AttackAttempts++;
        AttackEffectResolutionResult result = base.ResolveEffects(
            sourceUnit,
            targetUnit,
            TransformMainDamage(original),
            context
        );
        if (_source == null || !_source.IsAlive())
        {
            ClearCommandState();
            return result;
        }
        bool hitEquivalent = context?.HasAttackCheck == true
            ? context.AttackSuccess
            : result.Applied;
        if (!hitEquivalent || targetUnit == null)
            return result;

        AttackHits++;
        RecordHit(targetUnit);
        if (!UsesPersistentBonus || !_echoTargets.Add(targetUnit.unit_id))
            return result;

        EchoTriggers++;
        AttackEffectResolutionResult echo = ApplySupplement(
            _unbuffedCarrier,
            targetUnit,
            context.BattleState,
            context.DamageApplicationHookBatch,
            RollSupplementalDice(2),
            1.0,
            EchoSkillId
        );
        MoonlightHpDamage += Math.Max(echo.HpDamage, 0);
        return MergeDamage(result, echo);
    }

    private bool UsesPersistentBonus =>
        _mode is SilvermoonCandidateMode.Persistent
            or SilvermoonCandidateMode.DayVolley
            or SilvermoonCandidateMode.MoonVolley;

    private bool UsesVolley =>
        _mode is SilvermoonCandidateMode.DayVolley or SilvermoonCandidateMode.MoonVolley;

    private int MoonVolleyDice(bool focus) => _mode switch
    {
        SilvermoonCandidateMode.MoonVolley when focus => 8,
        SilvermoonCandidateMode.MoonVolley => 4,
        _ when focus => 6,
        _ => 3,
    };

    private bool Qualifies(BattleUnitState source, BattleDamageOriginKind origin) =>
        !_resolvingSupplement
        && HasOpenCommand
        && source != null
        && source.unit_id == _source.unit_id
        && origin == BattleDamageOriginKind.MainDirectEffect;

    private IReadOnlyList<CombatEffectDefinition> TransformMainDamage(
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        if (!UsesPersistentBonus)
            return effects;
        var transformed = new List<CombatEffectDefinition>(effects.Count);
        foreach (CombatEffectDefinition effect in effects)
        {
            transformed.Add(
                effect?.EffectKind == BattleEffectKind.Damage
                    ? effect.WithPreResistanceDamageMultiplier(
                        effect.PreResistanceDamageMultiplier * 1.5
                    )
                    : effect
            );
        }
        return transformed;
    }

    private void ApplyVolleyDamage(BattleState state, BattleUnitState target, int diceCount)
    {
        AttackEffectResolutionResult volley = ApplySupplement(
            _unbuffedCarrier,
            target,
            state,
            _latestBatch,
            RollSupplementalDice(diceCount),
            1.0,
            VolleySkillId
        );
        VolleyHpDamage += Math.Max(volley.HpDamage, 0);
    }

    private AttackEffectResolutionResult ApplySupplement(
        BattleUnitState source,
        BattleUnitState target,
        BattleState state,
        BattleEventBatch batch,
        int rolledDamage,
        double preResistanceMultiplier,
        StringName skillId
    )
    {
        if (source == null || target == null || state == null || rolledDamage <= 0)
            return default;

        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            effectTargetTeamFilter: "enemy",
            power: rolledDamage,
            damageTag: RadiantDamageTag
        ).WithPreResistanceDamageMultiplier(preResistanceMultiplier);
        DamageResolutionContext context = DamageResolutionContext
            .ForSkill(skillId)
            .WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentTriggeredSkill)
            .WithDamageApplicationHookContext(batch, BattleEffectOrigin.EquipmentAbility());
        _resolvingSupplement = true;
        try
        {
            return base.ResolveEffects(source, target, new[] { effect }, context);
        }
        finally
        {
            _resolvingSupplement = false;
        }
    }

    private int RollSupplementalDice(int count)
    {
        int total = 0;
        for (int i = 0; i < Math.Max(count, 0); i++)
            total += _supplementalRandom.Next(1, 9);
        return total;
    }

    private void AddScatterTarget(BattleUnitState target)
    {
        if (target == null || _scatterTargets.Exists(value => value.unit_id == target.unit_id))
            return;
        if (_anchor != null && target.faction_id != _anchor.faction_id)
            return;
        _scatterTargets.Add(target);
    }

    private bool IsValidScatterTarget(BattleUnitState target) =>
        target != null
        && target.IsAlive()
        && _anchorHitCoord != null
        && target.faction_id == _anchorFaction
        && BattleGridDistanceService.GetDistanceFromUnitToCoord(
            target,
            _anchorHitCoord.Value
        ) <= 2;

    private void RecordHit(BattleUnitState target)
    {
        if (target == null)
            return;
        _hitTargets.Add(target.unit_id);
        if (_anchorHitCoord == null && _anchor != null && target.unit_id == _anchor.unit_id)
            _anchorHitCoord = target.GetAnchorCoord();
    }

    private void ClearCommandState()
    {
        BattleTestFixture.DisposeBattleUnit(_unbuffedCarrier);
        _source = null;
        _anchor = null;
        _unbuffedCarrier = null;
        _latestBatch = null;
        _anchorHitCoord = null;
        _anchorFaction = "";
        _scatter = false;
        _echoTargets.Clear();
        _hitTargets.Clear();
        _scatterTargets.Clear();
    }

    private void ClearIfSourceDied()
    {
        if (_source != null && !_source.IsAlive())
            ClearCommandState();
    }

    private void RecordResolvedSkillCall(StringName skillId)
    {
        string key = skillId.ToString();
        if (string.IsNullOrEmpty(key))
            return;
        _resolvedSkillCalls[key] = _resolvedSkillCalls.GetValueOrDefault(key) + 1;
    }

    private static BattleUnitState BuildUnbuffedCarrier(BattleUnitState source)
    {
        BattleUnitState carrier = BattleTestFixture.BuildUnit(
            $"{source.unit_id}_silvermoon_carrier",
            source.faction_id,
            source.GetAnchorCoord(),
            currentAp: 0,
            currentHp: 1
        );
        carrier.source_member_id = source.source_member_id;
        return carrier;
    }

    private static IReadOnlyList<CombatEffectDefinition> Materialize(
        IEnumerable<CombatEffectDefinition> effects
    )
    {
        if (effects is IReadOnlyList<CombatEffectDefinition> list)
            return list;
        var result = new List<CombatEffectDefinition>();
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
        {
            if (effect != null)
                result.Add(effect);
        }
        return result;
    }

    private static bool HasDamageEffect(IReadOnlyList<CombatEffectDefinition> effects)
    {
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
        {
            if (effect?.EffectKind == BattleEffectKind.Damage)
                return true;
        }
        return false;
    }

    private static AttackEffectResolutionResult MergeDamage(
        AttackEffectResolutionResult parent,
        AttackEffectResolutionResult child
    )
    {
        parent.Applied |= child.Applied;
        parent.Damage += Math.Max(child.Damage, 0);
        parent.HpDamage += Math.Max(child.HpDamage, 0);
        parent.ShieldAbsorbed += Math.Max(child.ShieldAbsorbed, 0);
        parent.ShieldBroken |= child.ShieldBroken;
        parent.HasDamageEvent |= child.HasDamageEvent;
        parent.AnyImmune |= child.AnyImmune;
        parent.AnyHalf |= child.AnyHalf;
        parent.AnyDouble |= child.AnyDouble;
        parent.FixedMitigationTotal += Math.Max(child.FixedMitigationTotal, 0);
        parent.DamageEvents = MergeArrays(parent.DamageEvents, child.DamageEvents);
        parent.EquipmentDurabilityEvents = MergeArrays(
            parent.EquipmentDurabilityEvents,
            child.EquipmentDurabilityEvents
        );
        parent.Diagnostics = MergeArrays(parent.Diagnostics, child.Diagnostics);
        return parent;
    }

    private static T[] MergeArrays<T>(T[] first, T[] second)
    {
        int firstCount = first?.Length ?? 0;
        int secondCount = second?.Length ?? 0;
        if (firstCount == 0)
            return secondCount == 0 ? Array.Empty<T>() : (T[])second.Clone();
        if (secondCount == 0)
            return first;
        var merged = new T[firstCount + secondCount];
        Array.Copy(first, merged, firstCount);
        Array.Copy(second, 0, merged, firstCount, secondCount);
        return merged;
    }
}
