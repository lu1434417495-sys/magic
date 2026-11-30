using System;
using System.Collections.Generic;
using Godot;

public partial class BattleDamageResolver
{
    internal bool RequiresCommandScopedPreview(BattleUnitState source, BattleState state) =>
        _equipment_ability_damage_query?.RequiresCommandScopedPreview(source, state) == true
            || HasProfessionCommandDefense(state);

    private static bool HasProfessionCommandDefense(BattleState state)
    {
        if (state == null) return false;
        foreach (var unit in state.EnumerateUnitsReadOnly())
            if (unit?.IsAlive() == true && BattleProfessionDefenseRules.HasRelevantFeature(unit)) return true;
        return false;
    }

    internal static bool HasOriginalTypeHpLoss(IEnumerable<DamageEventResult> events, StringName damageTag)
    {
        foreach (DamageEventResult damage in events)
        {
            // Redirected HP belongs to the receiver, not the untouched target that
            // owns a later required_actual_hp_loss_damage_tag effect.
            if (damage.RedirectedToUnitId != null && damage.RedirectedToUnitId != "") continue;
            if (damage.PacketSegments != null && damage.PacketSegments.Count > 0)
            {
                foreach (BattleDamagePacketSegment segment in damage.PacketSegments)
                    if (segment.DamageTag == damageTag && segment.OriginalTypeHpDamage > 0)
                        return true;
                continue;
            }
            if (damage.DamageTag == damageTag && damage.OriginalTypeHpDamage > 0) return true;
        }
        return false;
    }

    private void RecordQualifiedCommandDamage(BattleUnitState target, BattleUnitState source,
        DamageResolutionContext context, DamageEventResult damage, int rawDamage, int hpBefore,
        int actualHpDamage, Action<BattleEquipmentAbilityActionPreviewResult> previewSink)
    {
        if (_equipment_ability_reaction_sink == null || source == null || target?.IsAlive() != true
            || context?.AttackAction?.Origin?.OriginKind != "player_command"
            || context.AttackAction.DeliveryKind != BattleAttackDeliveryKind.MeleeWeapon
            || source.EquipmentSpellCast?.IsEquipmentTriggered == true
            || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy")
            || (context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
                && (context.DamageOriginKind != BattleDamageOriginKind.EquipmentBonus
                    || damage.DamageSourceGroup == ""))) return;

        void Record(StringName damageTag, int originalTypeHpDamage, int segmentHpDamage, int segmentRawDamage)
        {
            if (originalTypeHpDamage <= 0) return;
            var fact = new BattleEquipmentAbilityDamageAppliedContext
            {
                SourceUnit = source, TargetUnit = target, BattleState = context.BattleState,
                Batch = context.DamageApplicationHookBatch, AttackAction = context.AttackAction,
                DamageOriginKind = context.DamageOriginKind, DamageSourceGroup = damage.DamageSourceGroup,
                RawDamage = segmentRawDamage, HpDamage = segmentHpDamage, HpBefore = hpBefore,
                OriginalTypeHpDamage = originalTypeHpDamage, DamageTag = damageTag,
                IsEquipmentGenerated = context.DamageApplicationHookOrigin?.IsEquipmentGenerated == true,
                IsPreview = context.IsPreview, IsBranchLocalProjection = context.IsDetachedPreview,
                PreviewActionSink = previewSink, SaveContext = EquipmentSaveContext(context),
                PacketCompleted = true,
            };
            // The complete package decides survival; a poison-first mixed package cannot
            // claim its command reaction before a later lethal physical component.
            if (_defensePacket != null && ReferenceEquals(_defensePacket.Context, context))
                _defensePacket.DeferredCommandDamageFacts.Add(fact);
            else if (_commandDamageReactionScope != null)
                _commandDamageReactionScope.Facts.Add(fact);
            else
                _equipment_ability_reaction_sink.ResolveQualifiedCommandDamage(fact);
        }

        if (damage.PacketSegments != null && damage.PacketSegments.Count > 0)
        {
            foreach (BattleDamagePacketSegment segment in damage.PacketSegments)
                Record(segment.DamageTag, segment.OriginalTypeHpDamage,
                    segment.OriginalTypeHpDamage, segment.OriginalTypeHpBudget);
            return;
        }
        Record(damage.DamageTag, damage.OriginalTypeHpDamage, actualHpDamage, rawDamage);
    }

    private CommandDamageReactionScope _commandDamageReactionScope;

    private sealed class CommandDamageReactionScope : IDisposable
    {
        private readonly BattleDamageResolver _owner;
        private readonly CommandDamageReactionScope _previous;
        private readonly bool _deferOnly;
        internal readonly List<BattleEquipmentAbilityDamageAppliedContext> Facts = new();
        internal CommandDamageReactionScope(BattleDamageResolver owner, bool deferOnly = false)
        {
            _owner = owner;
            _deferOnly = deferOnly;
            _previous = owner._commandDamageReactionScope;
            owner._commandDamageReactionScope = this;
        }
        public void Dispose()
        {
            if (!ReferenceEquals(_owner._commandDamageReactionScope, this)) return;
            _owner._commandDamageReactionScope = _previous;
            if (_deferOnly) return;
            foreach (var fact in Facts)
                if (fact.TargetUnit?.IsAlive() == true)
                    _owner._equipment_ability_reaction_sink?.ResolveQualifiedCommandDamage(fact);
        }
    }

    private void DispatchCommandDamagePreviewFacts(IEnumerable<BattleEquipmentAbilityDamageAppliedContext> facts,
        BattleUnitState source, BattleUnitState target, BattleState state, BattleAttackActionContext action,
        Action<BattleEquipmentAbilityActionPreviewResult> previewSink)
    {
        if (target?.IsAlive() != true) return;
        foreach (var fact in facts)
            _equipment_ability_reaction_sink?.ResolveQualifiedCommandDamage(new BattleEquipmentAbilityDamageAppliedContext
            {
                SourceUnit = source, TargetUnit = target, BattleState = state, AttackAction = action,
                DamageOriginKind = fact.DamageOriginKind, DamageSourceGroup = fact.DamageSourceGroup,
                OriginalTypeHpDamage = fact.OriginalTypeHpDamage, RawDamage = fact.RawDamage,
                HpDamage = fact.HpDamage, HpBefore = fact.HpBefore, DamageTag = fact.DamageTag,
                IsEquipmentGenerated = fact.IsEquipmentGenerated, IsSelfDamage = fact.IsSelfDamage,
                IsPreview = true, IsBranchLocalProjection = true, PreviewActionSink = previewSink,
                SaveContext = fact.SaveContext, PacketCompleted = true,
            });
    }

    private void CompleteCommandDamagePacketReactions(DefensePacketFrame packet)
    {
        if (packet == null) return;
        var pending = packet.DeferredCommandDamageFacts.ToArray();
        packet.DeferredCommandDamageFacts.Clear();
        if (_commandDamageReactionScope != null)
            _commandDamageReactionScope.Facts.AddRange(pending);
        else
            foreach (var fact in pending)
                if (fact.TargetUnit?.IsAlive() == true)
                    _equipment_ability_reaction_sink?.ResolveQualifiedCommandDamage(fact);
    }
}
