using System;
using System.Collections.Generic;

public partial class BattleDamageResolver
{
    // Kept on the target's attack stack, never on the shared resolver or the root
    // command: nested attacks and later targets must not inherit this reservation.
    private sealed record PendingNormalWeaponHit(DamageResolutionContext Context,
        IReadOnlyList<BattleNormalWeaponHitPacket> Packets, long PackageId);

    private AttackEffectResolutionResult CompleteNormalWeaponHitBonuses(
        BattleUnitState source, BattleUnitState target,
        IReadOnlyList<PendingNormalWeaponHit> pending, AttackEffectResolutionResult result)
    {
        bool blackStarWedgeTriggered = false;
        foreach (var hit in pending)
            foreach (var damage in ResolveNormalWeaponHitBonuses(source, target, hit.Context, hit.Packets, hit.PackageId))
            {
                result.Applied = true;
                result.Damage += damage.Damage;
                result.HpDamage += damage.HpDamage;
                result.ShieldAbsorbed += damage.ShieldAbsorbed;
                result.TemporaryHpAbsorbed += damage.TemporaryHpAbsorbed;
                result.ShieldBroken |= damage.ShieldBroken;
                blackStarWedgeTriggered |= damage.LowLuckBlackStarWedgeTriggered;
                result.DamageEvents = MergeArrays(result.DamageEvents, new[] { damage.Event });
                if ((damage.EquipmentActionPreviews?.Count ?? 0) > 0)
                {
                    var previews = new List<BattleEquipmentAbilityActionPreviewResult>(
                        result.EquipmentActionPreviews ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>());
                    previews.AddRange(damage.EquipmentActionPreviews);
                    result.EquipmentActionPreviews = previews;
                }
                if (damage.RemovedStatusEffectIds != null)
                    foreach (var id in damage.RemovedStatusEffectIds) AddUniqueStringName(result.RemovedStatusEffectIds, id);
            }
        if (blackStarWedgeTriggered && target.IsAlive() && ApplyLowLuckBlackStarWedgeExposed(source))
            AddUniqueStringName(result.SourceStatusEffectIds,
                LowLuckRelicRules.ToStringName(LowLuckRelicStatusKind.BlackStarWedgeExposed));
        return AttackEffectResolutionResultReader.FinalizeTypedResult(result);
    }

    private IReadOnlyList<BattleNormalWeaponHitPacket> ConsumeNormalWeaponHitBonuses(
        BattleUnitState source, BattleUnitState target, CombatEffectDefinition effect, DamageResolutionContext context)
    {
        var action = context?.AttackAction;
        if (source == null || target == null || context?.BattleState == null || effect == null
            || source.unit_id == target.unit_id || source.faction_id == "" || target.faction_id == ""
            || source.faction_id == target.faction_id
            || (!effect.AddWeaponDice && !context.HasAttackCheck && !context.IsPreview)
            || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
            || action == null || (context.DamageApplicationHookOrigin ?? action.Origin)?.OriginKind != "player_command"
            || action.Origin?.OriginKind != "player_command"
            || (!context.AttackSuccess && !context.IsPreview)
            || action.SegmentRole != BattleAttackSegmentRole.Primary
            || action.DeliveryKind is not (BattleAttackDeliveryKind.MeleeWeapon or BattleAttackDeliveryKind.RangedWeapon)
            || (context.IsPreview && !context.IsDetachedPreview))
            return Array.Empty<BattleNormalWeaponHitPacket>();
        return (_equipment_ability_damage_query as IBattleEquipmentNormalWeaponHitPort)?
            .ConsumeNormalWeaponHitBonuses(source, target, context.BattleState, effect.AddWeaponDice, action.DeliveryKind)
            ?? Array.Empty<BattleNormalWeaponHitPacket>();
    }

    private IReadOnlyList<AppliedDamageResult> ResolveNormalWeaponHitBonuses(
        BattleUnitState source, BattleUnitState target, DamageResolutionContext context,
        IReadOnlyList<BattleNormalWeaponHitPacket> packets, long packageId)
    {
        var result = new List<AppliedDamageResult>();
        var port = _equipment_ability_damage_query as IBattleEquipmentNormalWeaponHitPort;
        var childContext = context.WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus);
        foreach (var packet in packets)
        {
            if (source?.IsAlive() != true || target?.IsAlive() != true) break;
            if (port?.IsNormalWeaponHitPacketActive(source, packet, context.BattleState, target) != true) continue;
            var roll = new EquipmentAbilityTaggedBonusDamageRoll(packet.DamageTag,
                RollDicePool(packet.DiceCount, packet.DiceSides, 0, "equipment_normal_weapon_hit", context.DamageRollMode),
                false, Array.Empty<Godot.StringName>(), Array.Empty<Godot.StringName>());
            var outcome = ResolveEquipmentAbilityBonusDamageOutcome(source, target, null, childContext, roll);
            var ev = outcome.Event;
            ev.ParentDamagePackageId = packageId;
            ev.EquipmentSourceKey = packet.SourceKey;
            ev.IsEquipmentFollowup = true;
            ev.CriticalHit = false;
            result.Add(ApplyDamageToTargetResult(target, WithSaveResult(outcome with { Event = ev }, default, null), source, childContext));
        }
        return result;
    }
}
