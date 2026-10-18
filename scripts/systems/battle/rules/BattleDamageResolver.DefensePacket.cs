using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleDamageResolver
{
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
        var frame = new DefensePacketFrame(this, _defensePacket, attacker, target, context, id,
            FindRedirect(context?.BattleState, attacker, target) != null);
        _defensePacket = frame;
        return frame;
    }

    private (BattleUnitState Unit, BattleEquipmentDefenseSource Source)? FindRedirect(BattleState state,
        BattleUnitState attacker, BattleUnitState target)
    {
        if (state == null || target?.IsAlive() != true || attacker?.unit_id == target.unit_id) return null;
        foreach (var protector in state.GetUnitsTyped().Where(u => u?.IsAlive() == true && u.unit_id != target.unit_id)
            .OrderBy(u => u.unit_id.ToString(), StringComparer.Ordinal))
        {
            if (!BattleTargetTeamRules.IsUnitValidForFilter(protector, target, "ally")) continue;
            foreach (var source in BattleEquipmentDefenseRules.ActiveSources(protector).OrderBy(s => s.Key, StringComparer.Ordinal))
                if (source.Profile is EquipmentDamageRedirectDefenseDefinition redirect
                    && protector.EquipmentDefenseState.Preparations.TryGetValue(source.Key, out var preparation)
                    && preparation.TargetUnitId == target.unit_id
                    && BattleEquipmentDefenseRules.InReach(state, _defenseGrid, protector, target, redirect.TargetRadius))
                    return (protector, source);
        }
        return null;
    }

    private AppliedDamageResult? CompleteDefensePacket(DefensePacketFrame packet)
    {
        AppliedDamageResult? result = CommitDefensePacket(packet);
        CompleteImmunityRecovery(packet);
        CompleteCommandDamagePacketReactions(packet);
        return result;
    }

    private AppliedDamageResult? CommitDefensePacket(DefensePacketFrame packet)
    {
        if (packet == null || !packet.Buffering || packet.Budget <= 0) return null;
        var redirect = FindRedirect(packet.Context?.BattleState, packet.Attacker, packet.Target);
        BattleUnitState receiver = redirect?.Unit ?? packet.Target;
        bool transferring = redirect.HasValue;
        if (transferring) receiver.EquipmentDefenseState.Preparations.Remove(redirect.Value.Source.Key);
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
        private readonly BattleDamageResolver _owner;
        private readonly DefensePacketFrame _previous;
        internal BattleUnitState Attacker { get; }
        internal BattleUnitState Target { get; }
        internal DamageResolutionContext Context { get; }
        internal DamagePacketId Id { get; }
        internal bool Buffering { get; }
        internal int Budget { get; private set; }
        internal DamageEventResult FirstEvent { get; private set; }
        internal List<BattleDamagePacketSegment> Segments { get; } = new();
        internal List<BattleEquipmentAbilityDamageAppliedContext> DeferredCommandDamageFacts { get; } = new();
        internal Dictionary<string, (EquipmentImmunityRecoveryDefinition Definition, int Prevented)> ImmunityRecoveries { get; } = new(StringComparer.Ordinal);
        internal bool ImmunityRecoveryCompleted { get; set; }
        internal List<BattleEquipmentAbilityActionPreviewResult> RecoveryPreviews { get; } = new();
        internal DefensePacketFrame(BattleDamageResolver owner, DefensePacketFrame previous, BattleUnitState attacker,
            BattleUnitState target, DamageResolutionContext context, DamagePacketId id, bool buffering)
        { _owner = owner; _previous = previous; Attacker = attacker; Target = target; Context = context; Id = id;
            Buffering = buffering && context?.DamageOriginKind != BattleDamageOriginKind.SelfDamage; }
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
