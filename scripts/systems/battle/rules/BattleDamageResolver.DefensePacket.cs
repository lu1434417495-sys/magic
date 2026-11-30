using System;
using System.Collections.Generic;
using Godot;

public partial class BattleDamageResolver
{
    [Flags]
    private enum DefensePacketBufferMode
    {
        None = 0,
        RedirectAfterAbsorption = 1 << 0,
        GuardBeforeAbsorption = 1 << 1,
    }

    private readonly BattleGridService _defenseGrid = new();
    private DefensePacketFrame _defensePacket;
    private bool _committingDefensePacket;
    private BattleUnitState _defensePacketOriginalTarget;
    private BattleUnitState _defensePacketCommitTarget;
    private DamageResolutionContext _defensePacketCommitContext;
    private long _nextDefensePacketId;

    private DefensePacketFrame BeginDefensePacket(BattleUnitState attacker, BattleUnitState target,
        DamageResolutionContext context)
    {
        var id = context?.AttackAction?.AllocateDamagePacketId(target.unit_id)
            ?? new DamagePacketId(0, 0, checked(++_nextDefensePacketId), target.unit_id);
        var absorptionContext = new BattlePreShieldSpellAbsorptionContext
        {
            SourceUnit = attacker,
            TargetUnit = target,
            BattleState = context?.BattleState,
            DamagePacketId = id,
            SkillId = context?.SkillId ?? new StringName(""),
            SourceFacts = context?.SourceFacts ?? BattleDamageSourceFacts.Unknown,
            IsPreview = context?.IsPreview == true,
            DamageOriginKind = context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown,
        };
        BattlePreShieldSpellAbsorptionReservation spellAbsorption =
            _equipmentSpellAbsorptionPort?.TryReserveSpellAbsorption(absorptionContext);
        bool hasRedirect = HasRedirectCandidate(context?.BattleState, attacker, target);
        bool hasGuard = BattleEquipmentCommandSupportRules.HasEligibleGuard(
            context?.BattleState,
            attacker,
            target,
            context
        );
        DefensePacketBufferMode bufferMode = DefensePacketBufferMode.None;
        if (hasRedirect)
            bufferMode |= DefensePacketBufferMode.RedirectAfterAbsorption;
        if (hasGuard)
            bufferMode |= DefensePacketBufferMode.GuardBeforeAbsorption;
        var frame = new DefensePacketFrame(
            this,
            _defensePacket,
            attacker,
            target,
            context,
            id,
            bufferMode,
            absorptionContext,
            spellAbsorption
        );
        _defensePacket = frame;
        return frame;
    }

    private (BattleUnitState Unit, BattleEquipmentDefenseSource Source)? FindRedirect(BattleState state,
        BattleUnitState attacker, BattleUnitState target)
    {
        if (state == null || target?.IsAlive() != true || attacker?.unit_id == target.unit_id) return null;
        (BattleUnitState Unit, BattleEquipmentDefenseSource Source)? winner = null;
        foreach (BattleUnitState protector in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (!IsRedirectProtector(protector, target)) continue;
            foreach (BattleEquipmentDefenseSource source in BattleEquipmentDefenseRules.ActiveSources(protector))
                if (IsEligibleRedirect(state, protector, target, source))
                {
                    if (!winner.HasValue || CompareRedirectCandidates(protector, source,
                        winner.Value.Unit, winner.Value.Source) < 0)
                        winner = (protector, source);
                }
        }
        return winner;
    }

    private static int CompareRedirectCandidates(BattleUnitState leftProtector,
        BattleEquipmentDefenseSource leftSource, BattleUnitState rightProtector,
        BattleEquipmentDefenseSource rightSource)
    {
        int compare = leftProtector.unit_id == rightProtector.unit_id ? 0
            : string.CompareOrdinal(leftProtector.unit_id.ToString(), rightProtector.unit_id.ToString());
        return compare != 0 ? compare : string.CompareOrdinal(leftSource.Key, rightSource.Key);
    }

    private bool HasRedirectCandidate(BattleState state, BattleUnitState attacker, BattleUnitState target)
    {
        if (state == null || target?.IsAlive() != true || attacker?.unit_id == target.unit_id) return false;
        foreach (BattleUnitState protector in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (!IsRedirectProtector(protector, target)) continue;
            foreach (BattleEquipmentDefenseSource source in BattleEquipmentDefenseRules.ActiveSources(protector))
                if (IsEligibleRedirect(state, protector, target, source)) return true;
        }
        return false;
    }

    private static bool IsRedirectProtector(BattleUnitState protector, BattleUnitState target) =>
        protector?.IsAlive() == true
        && protector.unit_id != target.unit_id
        && protector.EquipmentDefenseState.Preparations.Count > 0
        && BattleTargetTeamRules.IsUnitValidForFilter(protector, target, BattleTypedNames.TargetFilterAlly);

    private bool IsEligibleRedirect(BattleState state, BattleUnitState protector, BattleUnitState target,
        BattleEquipmentDefenseSource source) =>
        source.Profile is EquipmentDamageRedirectDefenseDefinition redirect
        && protector.EquipmentDefenseState.Preparations.TryGetValue(source.Key, out var preparation)
        && preparation.TargetUnitId == target.unit_id
        && BattleEquipmentDefenseRules.InReach(state, _defenseGrid, protector, target, redirect.TargetRadius);

    private bool HasGuardCandidateOrWinner(
        BattleUnitState attacker,
        BattleUnitState target,
        DamageResolutionContext context
    ) =>
        (
            _defensePacket?.GuardActivated == true
            && ReferenceEquals(_defensePacket.Attacker, attacker)
            && ReferenceEquals(_defensePacket.Target, target)
            && ReferenceEquals(_defensePacket.Context, context)
        )
        || BattleEquipmentCommandSupportRules.HasEligibleGuard(
            context?.BattleState,
            attacker,
            target,
            context
        );

    private AppliedDamageResult? CompleteDefensePacket(DefensePacketFrame packet)
    {
        CommitPreShieldSpellAbsorption(packet);
        AppliedDamageResult? result = CommitDefensePacket(packet);
        CompleteImmunityRecovery(packet);
        CompleteCommandDamagePacketReactions(packet);
        if (packet?.ResourceTemporaryHpAbsorbed > 0 && packet.Target?.IsAlive() == true)
            _equipment_ability_reaction_sink?.ResolveBattleResourceDamageTaken(new BattleEquipmentAbilityDamageAppliedContext
            {
                SourceUnit = packet.Target, TargetUnit = packet.Attacker, BattleState = packet.Context?.BattleState,
                Batch = packet.Context?.DamageApplicationHookBatch, AttackAction = packet.Context?.AttackAction,
                DamageOriginKind = packet.Context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown,
                TemporaryHpAbsorbed = packet.ResourceTemporaryHpAbsorbed, IsPreview = packet.Context?.IsPreview == true,
                IsBranchLocalProjection = packet.Context?.IsDetachedPreview == true,
                IsEquipmentGenerated = packet.Context?.DamageApplicationHookOrigin?.IsEquipmentGenerated == true,
            });
        return result;
    }

    private void CommitPreShieldSpellAbsorption(DefensePacketFrame packet)
    {
        if (packet?.SpellAbsorption == null || packet.PreShieldAbsorbedDamage <= 0 || packet.AbsorptionCommitted)
            return;
        if (
            _equipmentSpellAbsorptionPort?.CommitReservedSpellAbsorption(
                packet.SpellAbsorptionContext,
                packet.SpellAbsorption,
                packet.PreShieldAbsorbedDamage
            ) != true
        )
            throw new InvalidOperationException(
                "reserved pre-shield spell absorption could not be committed"
            );
        if (packet.Context?.IsPreview != true)
        {
            packet.Context?.DamageApplicationHookBatch?.AddChangedUnitId(packet.Target.unit_id);
            packet.Context?.DamageApplicationHookBatch?.AddLogLine(
                $"{packet.Target.display_name} 吸收了 {packet.PreShieldAbsorbedDamage} 点法术伤害。"
            );
        }
    }

    private sealed record PendingIncomingConversion(
        DamageOutcomeResult OriginalOutcome,
        BattleIncomingDamageConversionContext Context,
        BattleIncomingDamageConversionCandidate Candidate
    );

    private AppliedDamageResult? CommitDefensePacket(DefensePacketFrame packet)
    {
        if (packet == null || !packet.Buffering || packet.Budget <= 0) return null;
        if (packet.GuardActivated)
        {
            DamageEventResult guardedEvent = packet.FirstEvent;
            guardedEvent.DamagePacketId = packet.Id;
            guardedEvent.PacketSegments = packet.Segments.ToArray();
            guardedEvent.DefenseReduction = checked(
                guardedEvent.DefenseReduction + packet.Budget
            );
            guardedEvent.OriginalTypeResolvedDamage = packet.Budget;
            guardedEvent.ConvertedTypeResolvedDamage = 0;
            guardedEvent.ConvertedDamageTag = "";
            var guardedInput = DamageApplicationInput.Create(
                guardedEvent,
                0,
                bypassShield: true,
                suppressDamageApplicationHook: true
            );
            bool guardPreviousCommit = _committingDefensePacket;
            BattleUnitState guardPreviousTarget = _defensePacketOriginalTarget;
            BattleUnitState guardPreviousCommitTarget = _defensePacketCommitTarget;
            DamageResolutionContext guardPreviousContext = _defensePacketCommitContext;
            _committingDefensePacket = true;
            _defensePacketOriginalTarget = packet.Target;
            _defensePacketCommitTarget = packet.Target;
            _defensePacketCommitContext = packet.Context;
            try
            {
                AppliedDamageResult result = ApplyDamageToTargetResult(
                    packet.Target,
                    guardedInput,
                    packet.Attacker,
                    packet.Context
                );
                if (packet.Context?.IsPreview != true)
                {
                    packet.Context?.DamageApplicationHookBatch?.AddChangedUnitId(
                        packet.Target.unit_id
                    );
                    packet.Context?.DamageApplicationHookBatch?.AddLogLine(
                        $"{packet.Target.display_name} 的命令保护免疫了本次伤害包。"
                    );
                }
                return result;
            }
            finally
            {
                _committingDefensePacket = guardPreviousCommit;
                _defensePacketOriginalTarget = guardPreviousTarget;
                _defensePacketCommitTarget = guardPreviousCommitTarget;
                _defensePacketCommitContext = guardPreviousContext;
            }
        }
        var redirect = FindRedirect(packet.Context?.BattleState, packet.Attacker, packet.Target);
        bool transferring = redirect.HasValue;
        BattleUnitState receiver = packet.Target;
        if (transferring)
        {
            receiver = packet.Context?.BattleState?.GetUnitForWrite(redirect.Value.Unit.unit_id);
            if (receiver == null)
                throw new InvalidOperationException("redirect protector disappeared before defense-packet commit");
            receiver.EquipmentDefenseState.Preparations.Remove(redirect.Value.Source.Key);
        }
        var damageEvent = packet.FirstEvent;
        damageEvent.DamagePacketId = packet.Id;
        damageEvent.RedirectedFromUnitId = transferring ? packet.Target.unit_id : new StringName("");
        damageEvent.RedirectedToUnitId = transferring ? receiver.unit_id : new StringName("");
        damageEvent.RedirectedDamage = transferring ? packet.Budget : 0;
        damageEvent.PacketSegments = packet.Segments.ToArray();
        if (transferring) damageEvent.CriticalHit = false;
        // Original component events already report their reductions.
        damageEvent.DefenseReduction = 0;
        damageEvent.OriginalTypeResolvedDamage = packet.Budget;
        damageEvent.ConvertedTypeResolvedDamage = 0;
        damageEvent.ConvertedDamageTag = "";
        var input = DamageApplicationInput.Create(damageEvent, packet.Budget,
            bypassShield: !transferring, suppressDamageApplicationHook: true);
        bool previousCommit = _committingDefensePacket;
        var previousTarget = _defensePacketOriginalTarget;
        var previousCommitTarget = _defensePacketCommitTarget;
        var previousCommitContext = _defensePacketCommitContext;
        _committingDefensePacket = true;
        _defensePacketOriginalTarget = packet.Target;
        _defensePacketCommitTarget = receiver;
        _defensePacketCommitContext = packet.Context;
        try
        {
            AppliedDamageResult result = ApplyDamageToTargetResult(receiver, input, packet.Attacker, packet.Context);
            if (transferring)
            {
                if (result.HpDamage > 0 && receiver.IsAlive())
                {
                    var definition = (EquipmentDamageRedirectDefenseDefinition)redirect.Value.Source.Profile;
                    receiver.EquipmentDefenseState.SacrificeAttackBonus = Math.Max(receiver.EquipmentDefenseState.SacrificeAttackBonus, definition.AttackBonusOnHpLoss);
                    receiver.EquipmentDefenseState.SacrificeBonusExpiresAfterActivation = checked(receiver.EquipmentDefenseState.NormalActivationSequence + 1);
                }
                if (packet.Context?.IsPreview != true && _equipment_ability_reaction_sink is IBattleEquipmentDefenseTransferSink transferSink)
                    transferSink.OnRedirectDamageCommitted(packet.Attacker, packet.Target, receiver,
                        packet.Context?.DamageApplicationHookBatch, packet.Id, result.HpDamage);
                packet.Context?.DamageApplicationHookBatch?.AddChangedUnitId(receiver.unit_id);
                packet.Context?.DamageApplicationHookBatch?.AddChangedUnitId(packet.Target.unit_id);
                if (packet.Context?.IsPreview != true)
                    packet.Context?.DamageApplicationHookBatch?.AddLogLine($"{receiver.display_name} 为 {packet.Target.display_name} 承担 {packet.Budget} 点伤害，实际损失 {result.HpDamage} 生命。");
            }
            if (transferring)
            {
                var projected = result.Event;
                projected.RedirectedHpDamage = result.HpDamage;
                projected.RedirectedShieldAbsorbed = result.ShieldAbsorbed + result.TemporaryHpAbsorbed;
                projected.HpDamage = projected.Damage = 0;
                result = result with { Event = projected, Damage = 0, HpDamage = 0, ShieldAbsorbed = 0, TemporaryHpAbsorbed = 0, ShieldBroken = false };
            }
            return result;
        }
        finally { _committingDefensePacket = previousCommit; _defensePacketOriginalTarget = previousTarget;
            _defensePacketCommitTarget = previousCommitTarget; _defensePacketCommitContext = previousCommitContext; }
    }

    private static IReadOnlyList<BattleDamagePacketSegment> ResolvePacketSegmentOriginalTypeHpDamage(
        IReadOnlyList<BattleDamagePacketSegment> segments,
        int absorbedBeforeHp,
        int actualHpDamage
    )
    {
        var resolved = new List<BattleDamagePacketSegment>();
        int remainingAbsorption = Math.Max(absorbedBeforeHp, 0);
        int remainingHpDamage = Math.Max(actualHpDamage, 0);
        foreach (BattleDamagePacketSegment segment in segments ?? Array.Empty<BattleDamagePacketSegment>())
        {
            int budget = Math.Max(segment.HpBudget, 0);
            int absorbed = Math.Min(remainingAbsorption, budget);
            remainingAbsorption -= absorbed;
            int survivingBudget = budget - absorbed;
            int segmentHpDamage = Math.Min(remainingHpDamage, survivingBudget);
            remainingHpDamage -= segmentHpDamage;
            int originalBudgetAfterAbsorption = Math.Clamp(
                Math.Max(segment.OriginalTypeHpBudget, 0) - absorbed,
                0,
                survivingBudget
            );
            resolved.Add(segment with
            {
                OriginalTypeHpDamage = Math.Min(segmentHpDamage, originalBudgetAfterAbsorption),
            });
        }
        return resolved.AsReadOnly();
    }

    private sealed class DefensePacketFrame : IDisposable
    {
        internal int ResourceTemporaryHpAbsorbed;
        private readonly BattleDamageResolver _owner;
        private readonly DefensePacketFrame _previous;
        internal BattleUnitState Attacker { get; }
        internal BattleUnitState Target { get; }
        internal DamageResolutionContext Context { get; }
        internal DamagePacketId Id { get; }
        internal BattlePreShieldSpellAbsorptionContext SpellAbsorptionContext { get; }
        internal BattlePreShieldSpellAbsorptionReservation SpellAbsorption { get; }
        internal int PreShieldAbsorbedDamage { get; private set; }
        internal bool AbsorptionCommitted { get; private set; }
        internal DefensePacketBufferMode BufferMode { get; }
        internal bool Buffering => BufferMode != DefensePacketBufferMode.None;
        internal bool RedirectAfterAbsorption =>
            (BufferMode & DefensePacketBufferMode.RedirectAfterAbsorption) != 0;
        internal bool GuardActivated { get; private set; }
        internal bool GuardCandidate =>
            (BufferMode & DefensePacketBufferMode.GuardBeforeAbsorption) != 0;
        internal int Budget { get; private set; }
        internal DamageEventResult FirstEvent { get; private set; }
        internal List<BattleDamagePacketSegment> Segments { get; } = new();
        internal List<BattleEquipmentAbilityDamageAppliedContext> DeferredCommandDamageFacts { get; } = new();
        internal Dictionary<string, (EquipmentImmunityRecoveryDefinition Definition, int Prevented)> ImmunityRecoveries { get; } = new(StringComparer.Ordinal);
        internal bool ImmunityRecoveryCompleted { get; set; }
        internal List<BattleEquipmentAbilityActionPreviewResult> RecoveryPreviews { get; } = new();
        private readonly Queue<PendingIncomingConversion> _pendingIncomingConversions = new();
        internal DefensePacketFrame(BattleDamageResolver owner, DefensePacketFrame previous, BattleUnitState attacker,
            BattleUnitState target, DamageResolutionContext context, DamagePacketId id,
            DefensePacketBufferMode bufferMode,
            BattlePreShieldSpellAbsorptionContext spellAbsorptionContext,
            BattlePreShieldSpellAbsorptionReservation spellAbsorption)
        { _owner = owner; _previous = previous; Attacker = attacker; Target = target; Context = context; Id = id;
            SpellAbsorptionContext = spellAbsorptionContext;
            SpellAbsorption = spellAbsorption;
            BufferMode = context?.DamageOriginKind != BattleDamageOriginKind.SelfDamage
                ? bufferMode
                : DefensePacketBufferMode.None; }
        internal int AbsorbBeforeShield(int damage, StringName damageTag = default)
        {
            if (damage <= 0 || SpellAbsorption == null)
                return 0;
            if (SpellAbsorption.FirstPositiveSegmentOnly)
            {
                if (PreShieldAbsorbedDamage > 0 || damageTag != SpellAbsorption.DamageTag) return 0;
                if (_owner._equipmentSpellAbsorptionPort?.CommitReservedSpellAbsorption(
                    SpellAbsorptionContext, SpellAbsorption, damage
                ) != true) return 0;
                AbsorptionCommitted = true;
            }
            int remaining = Math.Max(SpellAbsorption.Capacity - PreShieldAbsorbedDamage, 0);
            int absorbed = Math.Min(damage, remaining);
            PreShieldAbsorbedDamage = checked(PreShieldAbsorbedDamage + absorbed);
            return absorbed;
        }
        internal bool TryActivateGuard()
        {
            if (GuardActivated)
                return true;
            if ((BufferMode & DefensePacketBufferMode.GuardBeforeAbsorption) == 0)
                return false;
            GuardActivated = BattleEquipmentCommandSupportRules.TryConsumeGuard(
                Context?.BattleState,
                Attacker,
                Target,
                Context,
                out _
            );
            return GuardActivated;
        }
        internal void EnqueueIncomingConversion(PendingIncomingConversion pending)
        {
            if (pending != null)
                _pendingIncomingConversions.Enqueue(pending);
        }
        internal PendingIncomingConversion TakeIncomingConversion() =>
            _pendingIncomingConversions.Count > 0
                ? _pendingIncomingConversions.Dequeue()
                : null;
        internal void Add(DamageEventResult damage, int hpBudget, int originalTypeHpBudget)
        {
            if (Segments.Count == 0) FirstEvent = damage;
            Budget = checked(Budget + Math.Max(hpBudget, 0));
            if (damage.ConvertedDamageTag != null && damage.ConvertedDamageTag != "")
            {
                // Preserve canonical original-first shield/absorption/temp-HP spending.
                int original = Math.Clamp(originalTypeHpBudget, 0, Math.Max(hpBudget, 0));
                Segments.Add(new(damage.DamageTag, original, original));
                Segments.Add(new(damage.ConvertedDamageTag, hpBudget - original, 0));
            }
            else Segments.Add(new(damage.DamageTag, hpBudget, Math.Clamp(originalTypeHpBudget, 0, Math.Max(hpBudget, 0))));
        }
        public void Dispose() { if (ReferenceEquals(_owner._defensePacket, this)) _owner._defensePacket = _previous; }
    }
}

internal readonly record struct BattleDamagePacketSegment(
    StringName DamageTag,
    int HpBudget,
    int OriginalTypeHpBudget,
    int OriginalTypeHpDamage = 0
);
