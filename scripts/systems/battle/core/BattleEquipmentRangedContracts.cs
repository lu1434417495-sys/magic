using System;
using System.Collections.Generic;
using Godot;

internal enum BattleDamageMultiplierPolicy
{
    Normal = 0,
    FixedEquipmentSupplement,
}

internal sealed record BattleEquipmentRangedModifierSource(
    EquipmentRangedModifierDefinition Modifier,
    StringName BindingId,
    StringName SourceEquipmentInstanceId,
    StringName EffectiveInstanceKey
)
{
    internal StringName StableStateKey => new(
        $"equipment_ranged::{EffectiveInstanceKey}::{BindingId}::{Modifier?.ModifierId}"
    );

    internal StringName VolleyStateKey => new(
        $"equipment_ranged_volley::{EffectiveInstanceKey}::{BindingId}::{Modifier?.VolleyUsageKey}"
    );

    internal StringName BurstStateKey => new(
        $"equipment_ranged_burst::{Modifier?.BurstUsageGroupId}::{Modifier?.BurstUsageKey}"
    );
}

internal sealed record BattleEquipmentRangedAugmentOptionSnapshot
{
    internal StringName ModifierId { get; init; } = "";
    internal bool Available { get; init; }
    internal string UnavailableReason { get; init; } = "";
    internal int RemainingUses { get; init; }
    internal int MainDirectDamageMultiplierPercent { get; init; } = 100;
    internal DiceExpressionDefinition FirstHitBonusDice { get; init; }
    internal DiceExpressionDefinition FocusDice { get; init; }
    internal DiceExpressionDefinition EnhancedFocusDice { get; init; }
    internal DiceExpressionDefinition ScatterDice { get; init; }
    internal DiceExpressionDefinition EnhancedScatterDice { get; init; }
    internal int ScatterRadius { get; init; }
    internal int AdditionalTargetLimit { get; init; }
    internal bool Enhanced { get; init; }
    internal bool IsBurst { get; init; }
    internal int BurstWeaponDiceCopies { get; init; }
    internal DiceExpressionDefinition BurstBonusDice { get; init; }
    internal int MinimumHeightAdvantage { get; init; }
    internal string DisplayName { get; init; } = "";
    internal string MarkDisplayLabel { get; init; } = "";
    internal StringName BonusDamageTag { get; init; } = "";
    internal StringName BurstDamageTag { get; init; } = "";
    internal string SummaryText { get; init; } = "";
    internal string TooltipText { get; init; } = "";
    internal string OffButtonLabel { get; init; } = "";
    internal string FocusButtonLabel { get; init; } = "";
    internal string ScatterButtonLabel { get; init; } = "";
    internal string BurstButtonLabel { get; init; } = "";
    internal string ConfirmButtonLabel { get; init; } = "";
    internal DiceExpressionDefinition CurrentFocusDice =>
        Enhanced ? EnhancedFocusDice ?? FocusDice : FocusDice;
    internal DiceExpressionDefinition CurrentScatterDice =>
        Enhanced ? EnhancedScatterDice ?? ScatterDice : ScatterDice;
}

internal sealed record BattleEquipmentRangedTargetDamagePreview(
    StringName TargetUnitId,
    int IncrementalExpectedHpDamage,
    int IncrementalMinimumHpDamage,
    int IncrementalMaximumHpDamage
);

internal sealed class BattleEquipmentRangedDamagePreview
{
    internal int NativeMainDamageMultiplierPercent { get; init; } = 100;
    internal IReadOnlyList<BattleEquipmentRangedTargetDamagePreview> Targets { get; init; } =
        Array.Empty<BattleEquipmentRangedTargetDamagePreview>();
    internal int IncrementalExpectedHpDamage { get; init; }
    internal int IncrementalMinimumHpDamage { get; init; }
    internal int IncrementalMaximumHpDamage { get; init; }

    internal BattleEquipmentRangedDamagePreview Clone() => new()
    {
        NativeMainDamageMultiplierPercent = NativeMainDamageMultiplierPercent,
        Targets = Targets is null
            ? Array.Empty<BattleEquipmentRangedTargetDamagePreview>()
            : new List<BattleEquipmentRangedTargetDamagePreview>(Targets).AsReadOnly(),
        IncrementalExpectedHpDamage = IncrementalExpectedHpDamage,
        IncrementalMinimumHpDamage = IncrementalMinimumHpDamage,
        IncrementalMaximumHpDamage = IncrementalMaximumHpDamage,
    };
}

internal sealed record BattleEquipmentRangedMarkView(
    StringName SourceUnitId,
    StringName TargetUnitId,
    int ExpiresAtTu,
    int RemainingTu,
    DiceExpressionDefinition DamageDice,
    int FlatBonus,
    StringName DamageTag,
    string DisplayName
);

internal sealed class BattleEquipmentRangedSourceRuntimeState
{
    internal int VolleyUses { get; set; }
    internal int VolleyReservations { get; set; }
    internal int MarkCooldownUntilTu { get; set; }
    internal StringName MarkTargetUnitId { get; set; } = "";
    internal int MarkExpiresAtTu { get; set; }
    internal HashSet<ulong> BurstReservations { get; } = new();

    internal BattleEquipmentRangedSourceRuntimeState Clone()
    {
        var clone = new BattleEquipmentRangedSourceRuntimeState
        {
            VolleyUses = VolleyUses,
            VolleyReservations = VolleyReservations,
            MarkCooldownUntilTu = MarkCooldownUntilTu,
            MarkTargetUnitId = MarkTargetUnitId,
            MarkExpiresAtTu = MarkExpiresAtTu,
        };
        clone.BurstReservations.UnionWith(BurstReservations);
        return clone;
    }
}

internal sealed class BattleEquipmentRangedRuntimeState : IBattleUnitStateComponent
{
    private readonly Dictionary<StringName, BattleEquipmentRangedSourceRuntimeState> _sources = new();
    string IBattleUnitStateComponent.ComponentKey => "equipment_ranged_runtime_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentRangedRuntimeState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() => _sources.Clear();
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal BattleEquipmentRangedSourceRuntimeState GetOrCreate(StringName key)
    {
        if (key == "")
            throw new ArgumentException("Ranged equipment state key must not be empty.", nameof(key));
        if (!_sources.TryGetValue(key, out BattleEquipmentRangedSourceRuntimeState state))
        {
            state = new BattleEquipmentRangedSourceRuntimeState();
            _sources.Add(key, state);
        }
        return state;
    }

    internal bool TryGet(
        StringName key,
        out BattleEquipmentRangedSourceRuntimeState state
    ) => _sources.TryGetValue(key, out state);

    internal IEnumerable<KeyValuePair<StringName, BattleEquipmentRangedSourceRuntimeState>> Sources =>
        _sources;

    internal int SourceCount => _sources.Count;

    internal BattleEquipmentRangedRuntimeState Clone()
    {
        var clone = new BattleEquipmentRangedRuntimeState();
        foreach ((StringName key, BattleEquipmentRangedSourceRuntimeState value) in _sources)
            clone._sources.Add(key, value?.Clone() ?? new BattleEquipmentRangedSourceRuntimeState());
        return clone;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot()
    {
        var sources = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach ((StringName key, BattleEquipmentRangedSourceRuntimeState value) in _sources)
        {
            sources[key.ToString()] = new Dictionary<string, object>
            {
                ["volley_uses"] = value?.VolleyUses ?? 0,
                ["volley_reservations"] = value?.VolleyReservations ?? 0,
                ["mark_cooldown_until_tu"] = value?.MarkCooldownUntilTu ?? 0,
                ["mark_target_unit_id"] = value?.MarkTargetUnitId.ToString() ?? "",
                ["mark_expires_at_tu"] = value?.MarkExpiresAtTu ?? 0,
                ["burst_reservations"] = value == null
                    ? Array.Empty<ulong>()
                    : SortedReservations(value.BurstReservations),
            };
        }
        return sources;
    }

    private static ulong[] SortedReservations(HashSet<ulong> reservations)
    {
        var result = new List<ulong>(reservations);
        result.Sort();
        return result.ToArray();
    }
}

internal sealed record BattleEquipmentRangedMarkSnapshot(
    StringName SourceStateKey,
    StringName TargetUnitId,
    int ExpiresAtTu,
    BattleEquipmentRangedModifierSource Source
);

internal sealed class BattleEquipmentRangedCommandState : IBattleUnitStateComponent
{
    private readonly HashSet<StringName> _firstHitBonusTargets = new();
    string IBattleUnitStateComponent.ComponentKey => "equipment_ranged_command_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentRangedCommandState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() { }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();
    private readonly HashSet<StringName> _consumedMarkSources = new();
    private readonly List<StringName> _hitTargetOrder = new();
    private readonly HashSet<StringName> _hitTargets = new();
    private readonly List<StringName> _scatterTargetUnitIds = new();
    private readonly List<BattleEquipmentRangedMarkSnapshot> _marksAtCommandStart = new();

    internal ulong CommandSequence { get; init; }
    internal StringName SkillId { get; init; } = "";
    internal bool Qualified { get; init; }
    internal IReadOnlyList<BattleEquipmentRangedModifierSource> Sources { get; init; } =
        Array.Empty<BattleEquipmentRangedModifierSource>();
    internal BattleEquipmentRangedAugmentMode AugmentMode { get; init; }
    internal StringName AugmentModifierId { get; init; } = "";
    internal StringName AnchorTargetUnitId { get; init; } = "";
    internal StringName ReservedSourceStateKey { get; set; } = "";
    internal bool ReservationHeld { get; set; }
    internal bool BurstCommitted { get; set; }
    internal bool TransferredToPendingCast { get; set; }
    internal bool ResolutionStarted { get; set; }
    internal bool ResolutionCompleted { get; set; }
    internal bool PreviewOnly { get; set; }
    internal bool AwaitingPostReactionCompletion { get; set; }
    internal StringName WeaponProfileKind { get; init; } = "";
    internal StringName WeaponItemId { get; init; } = "";
    internal StringName WeaponInstanceId { get; init; } = "";
    internal StringName WeaponProfileTypeId { get; init; } = "";
    internal int WeaponDiceCount { get; init; }
    internal int WeaponDiceSides { get; init; }
    internal bool HasWeaponDamageEffect { get; init; }
    internal Vector2I? AnchorFirstHitCoord { get; set; }
    internal BattleEventBatch EventBatch { get; set; }

    internal IReadOnlyList<StringName> HitTargetOrder => _hitTargetOrder;
    internal IReadOnlyList<StringName> ScatterTargetUnitIds => _scatterTargetUnitIds;
    internal IReadOnlyList<BattleEquipmentRangedMarkSnapshot> MarksAtCommandStart =>
        _marksAtCommandStart;

    internal bool TryCommitFirstHitBonus(StringName targetUnitId) =>
        targetUnitId != "" && _firstHitBonusTargets.Add(targetUnitId);

    internal bool HasConsumedMark(StringName sourceStateKey) =>
        _consumedMarkSources.Contains(sourceStateKey);

    internal void CommitConsumedMark(StringName sourceStateKey)
    {
        if (sourceStateKey != "")
            _consumedMarkSources.Add(sourceStateKey);
    }

    internal void RecordHit(BattleUnitState target, Vector2I targetCoordAtResolutionStart)
    {
        if (target == null || target.unit_id == "" || !_hitTargets.Add(target.unit_id))
            return;
        _hitTargetOrder.Add(target.unit_id);
        if (target.unit_id == AnchorTargetUnitId && AnchorFirstHitCoord == null)
            AnchorFirstHitCoord = targetCoordAtResolutionStart;
    }

    internal bool HitTarget(StringName targetUnitId) => _hitTargets.Contains(targetUnitId);

    internal void SetScatterTargets(IEnumerable<StringName> targetUnitIds)
    {
        _scatterTargetUnitIds.Clear();
        foreach (StringName targetUnitId in targetUnitIds ?? Array.Empty<StringName>())
        {
            if (targetUnitId != "" && !_scatterTargetUnitIds.Contains(targetUnitId))
                _scatterTargetUnitIds.Add(targetUnitId);
        }
    }

    internal void SetMarksAtCommandStart(
        IEnumerable<BattleEquipmentRangedMarkSnapshot> marks
    )
    {
        _marksAtCommandStart.Clear();
        if (marks != null)
            _marksAtCommandStart.AddRange(marks);
    }

    internal BattleEquipmentRangedCommandState Clone()
    {
        var clone = new BattleEquipmentRangedCommandState
        {
            CommandSequence = CommandSequence,
            SkillId = SkillId,
            Qualified = Qualified,
            Sources = Sources is null
                ? Array.Empty<BattleEquipmentRangedModifierSource>()
                : new List<BattleEquipmentRangedModifierSource>(Sources).AsReadOnly(),
            AugmentMode = AugmentMode,
            AugmentModifierId = AugmentModifierId,
            AnchorTargetUnitId = AnchorTargetUnitId,
            ReservedSourceStateKey = ReservedSourceStateKey,
            ReservationHeld = ReservationHeld,
            BurstCommitted = BurstCommitted,
            TransferredToPendingCast = TransferredToPendingCast,
            ResolutionStarted = ResolutionStarted,
            ResolutionCompleted = ResolutionCompleted,
            PreviewOnly = PreviewOnly,
            AwaitingPostReactionCompletion = AwaitingPostReactionCompletion,
            WeaponProfileKind = WeaponProfileKind,
            WeaponItemId = WeaponItemId,
            WeaponInstanceId = WeaponInstanceId,
            WeaponProfileTypeId = WeaponProfileTypeId,
            WeaponDiceCount = WeaponDiceCount,
            WeaponDiceSides = WeaponDiceSides,
            HasWeaponDamageEffect = HasWeaponDamageEffect,
            AnchorFirstHitCoord = AnchorFirstHitCoord,
            EventBatch = EventBatch,
        };
        clone._firstHitBonusTargets.UnionWith(_firstHitBonusTargets);
        clone._consumedMarkSources.UnionWith(_consumedMarkSources);
        clone._hitTargetOrder.AddRange(_hitTargetOrder);
        clone._hitTargets.UnionWith(_hitTargets);
        clone._scatterTargetUnitIds.AddRange(_scatterTargetUnitIds);
        clone._marksAtCommandStart.AddRange(_marksAtCommandStart);
        return clone;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() =>
        new Dictionary<string, object>
        {
            ["command_sequence"] = CommandSequence,
            ["skill_id"] = SkillId.ToString(),
            ["qualified"] = Qualified,
            ["augment_mode"] = (int)AugmentMode,
            ["augment_modifier_id"] = AugmentModifierId.ToString(),
            ["anchor_target_unit_id"] = AnchorTargetUnitId.ToString(),
            ["reserved_source_state_key"] = ReservedSourceStateKey.ToString(),
            ["reservation_held"] = ReservationHeld,
            ["burst_committed"] = BurstCommitted,
            ["transferred_to_pending_cast"] = TransferredToPendingCast,
            ["resolution_started"] = ResolutionStarted,
            ["resolution_completed"] = ResolutionCompleted,
            ["preview_only"] = PreviewOnly,
            ["awaiting_post_reaction_completion"] = AwaitingPostReactionCompletion,
            ["weapon_profile_kind"] = WeaponProfileKind.ToString(),
            ["weapon_item_id"] = WeaponItemId.ToString(),
            ["weapon_instance_id"] = WeaponInstanceId.ToString(),
            ["weapon_profile_type_id"] = WeaponProfileTypeId.ToString(),
            ["weapon_dice_count"] = WeaponDiceCount,
            ["weapon_dice_sides"] = WeaponDiceSides,
            ["has_weapon_damage_effect"] = HasWeaponDamageEffect,
            ["anchor_first_hit_coord"] = AnchorFirstHitCoord.HasValue
                ? AnchorFirstHitCoord.Value
                : new Vector2I(-1, -1),
            ["first_hit_bonus_targets"] = SortedNames(_firstHitBonusTargets),
            ["consumed_mark_sources"] = SortedNames(_consumedMarkSources),
            ["hit_target_order"] = new List<StringName>(_hitTargetOrder),
            ["hit_targets"] = SortedNames(_hitTargets),
            ["scatter_target_unit_ids"] = new List<StringName>(_scatterTargetUnitIds),
            ["source_state_keys"] = SortedText(
                Sources,
                static value => value?.StableStateKey.ToString() ?? ""
            ),
            ["marks_at_command_start"] = SortedText(
                _marksAtCommandStart,
                static value => value == null
                    ? ""
                    : $"{value.SourceStateKey}|{value.TargetUnitId}|{value.ExpiresAtTu}"
            ),
        };

    private static IReadOnlyList<StringName> SortedNames(IEnumerable<StringName> values)
    {
        var result = new List<StringName>(values ?? Array.Empty<StringName>());
        result.Sort(static (left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));
        return result;
    }

    private static IReadOnlyList<string> SortedText<T>(
        IEnumerable<T> values,
        Func<T, string> selector
    )
    {
        var result = new List<string>();
        foreach (T value in values ?? Array.Empty<T>())
            result.Add(selector(value));
        result.Sort(StringComparer.Ordinal);
        return result;
    }
}

public partial class BattleUnitState
{
    internal BattleEquipmentRangedRuntimeState EquipmentRangedRuntimeState { get; set; } = new();
    internal BattleEquipmentRangedCommandState EquipmentRangedCommandState { get; set; }
}
