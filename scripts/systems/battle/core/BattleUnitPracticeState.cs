#nullable enable
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleAffixTriggerKey(
    long RootCommandId,
    StringName TargetUnitId,
    PracticeAffixKind Affix
);

internal sealed record BattlePracticeFrozenHeader(
    StringName ActiveMeditationId,
    StringName ActiveAuraId,
    bool MeditationAttuning,
    bool AuraAttuning,
    ulong EffectiveAffixMask,
    int HarmonyResonanceTier,
    PrimalAspectKind PrimalAspect,
    int MeditationRecoveryPercent = 0
)
{
    internal static readonly BattlePracticeFrozenHeader Empty = new(
        "", "", false, false, 0UL, 0, PrimalAspectKind.None
    );

    internal bool HasAffix(PracticeAffixKind kind) =>
        (EffectiveAffixMask & (1UL << (int)kind)) != 0;
}

internal record struct BattlePracticeMutableValues
{
    public long NextMeditationRecoveryAtTu;
    public int MeditationRecoveryRemainder;
    public bool ManaAboveWaterline;
    public bool ManaLowDesperation;
    public bool AuraActive;
    public bool AuraOpenedOnce;
    public bool AuraSuppressedByControl;
    public int AuraSuppressedAtTu;
    public int NextAuraUpkeepAtTu;
    public int AuraCooldownUntilTu;
    public int AuraUpkeepCredit;
    public int FurnaceHeatStacks;
    public int StaggeredDamagePool;
    public int NextStaggerTickAtTu;
    public int StationaryStacks;
    public int MomentumDeflectStacks;
    public bool MovedThisTurn;
    public uint DecreeSpellTagMask;
    public bool DecreeReady;
    public CombatResourceKind LastCommittedTrack;
    public bool DualFountainNextMartialDiscount;
    public bool HarmonyMartialSpiritReady;
    public bool HarmonySpellEdgeReady;
    public StringName AdaptiveFilmDamageTag;
    public int AdaptiveFilmExpiresAtTu;
    public bool DyingSparkTriggered;
    public bool PracticeWritebackCommitted;
    public int RealAuraSpent;
    public int RealHpDamageTaken;
}

internal readonly record struct BattleUnitPracticeReadView(
    bool OwnerPresent,
    BattlePracticeFrozenHeader Header,
    BattlePracticeMutableValues Values
)
{
    internal static BattleUnitPracticeReadView MissingOwner =>
        new(false, BattlePracticeFrozenHeader.Empty, default);

    internal bool HasAffix(PracticeAffixKind kind) => OwnerPresent && Header.HasAffix(kind);
    internal bool IsAuraOffenseActive => OwnerPresent && Values.AuraActive && !Values.AuraSuppressedByControl;
}

internal readonly record struct BattleUnitPracticeSnapshot(
    bool OwnerPresent,
    BattlePracticeFrozenHeader Header,
    BattlePracticeMutableValues Values,
    Dictionary<PracticeAffixKind, int>? CooldownUntilTu,
    HashSet<BattleAffixTriggerKey>? TriggerLedger
);

internal struct BattleUnitPracticeState
{
    private BattlePracticeFrozenHeader? _header;
    internal readonly bool IsInitialized => _header != null;
    internal readonly BattlePracticeFrozenHeader Header => _header ?? BattlePracticeFrozenHeader.Empty;
    internal BattlePracticeMutableValues Values;
    private Dictionary<PracticeAffixKind, int>? _cooldownUntilTu;
    private HashSet<BattleAffixTriggerKey>? _triggerLedger;

    internal void InitializeFrozen(
        BattlePracticeFrozenHeader header,
        bool startAuraActive,
        int initialUpkeepIntervalTu = 100
    )
    {
        _header = header;
        Values = new BattlePracticeMutableValues
        {
            AuraActive = startAuraActive,
            AuraOpenedOnce = startAuraActive,
            NextAuraUpkeepAtTu = startAuraActive ? initialUpkeepIntervalTu : 0,
            AdaptiveFilmDamageTag = "",
        };
        _cooldownUntilTu = null;
        _triggerLedger = null;
    }

    internal readonly BattleUnitPracticeReadView GetReadView() => new(IsInitialized, Header, Values);

    internal bool HasAffix(PracticeAffixKind kind) => Header.HasAffix(kind);

    /// <summary>斗气外放增伤是否激活（硬控转入龟息潜藏期间外放暂隐，护体抗控继续生效）。</summary>
    internal bool IsAuraOffenseActive => Values.AuraActive && !Values.AuraSuppressedByControl;

    internal bool IsAffixOffCooldown(PracticeAffixKind kind, int currentTu) =>
        _cooldownUntilTu == null
        || !_cooldownUntilTu.TryGetValue(kind, out int untilTu)
        || currentTu >= untilTu;

    internal void StartAffixCooldown(PracticeAffixKind kind, int currentTu, int durationTu)
    {
        if (durationTu <= 0) return;
        _cooldownUntilTu ??= new Dictionary<PracticeAffixKind, int>(4);
        _cooldownUntilTu[kind] = currentTu > int.MaxValue - durationTu ? int.MaxValue : currentTu + durationTu;
    }

    internal bool TryClaimRootTrigger(long rootCommandId, StringName targetUnitId, PracticeAffixKind affix)
    {
        _triggerLedger ??= new HashSet<BattleAffixTriggerKey>(8);
        return _triggerLedger.Add(new BattleAffixTriggerKey(rootCommandId, targetUnitId ?? "", affix));
    }

    internal void ClearRootTriggers() => _triggerLedger = null;

    internal BattleUnitPracticeState DuplicateForPreview() =>
        new()
        {
            _header = _header,
            Values = Values,
            _cooldownUntilTu = _cooldownUntilTu is { Count: > 0 }
                ? new Dictionary<PracticeAffixKind, int>(_cooldownUntilTu)
                : null,
            _triggerLedger = _triggerLedger is { Count: > 0 }
                ? new HashSet<BattleAffixTriggerKey>(_triggerLedger)
                : null,
        };

    internal BattleUnitPracticeSnapshot CaptureRaw() =>
        new(
            _header != null,
            Header,
            Values,
            _cooldownUntilTu is { Count: > 0 } ? new Dictionary<PracticeAffixKind, int>(_cooldownUntilTu) : null,
            _triggerLedger is { Count: > 0 } ? new HashSet<BattleAffixTriggerKey>(_triggerLedger) : null
        );

    internal void RestoreRaw(BattleUnitPracticeSnapshot snapshot)
    {
        _header = snapshot.OwnerPresent ? snapshot.Header : null;
        Values = snapshot.Values;
        _cooldownUntilTu = snapshot.CooldownUntilTu != null
            ? new Dictionary<PracticeAffixKind, int>(snapshot.CooldownUntilTu)
            : null;
        _triggerLedger = snapshot.TriggerLedger != null
            ? new HashSet<BattleAffixTriggerKey>(snapshot.TriggerLedger)
            : null;
    }

}
