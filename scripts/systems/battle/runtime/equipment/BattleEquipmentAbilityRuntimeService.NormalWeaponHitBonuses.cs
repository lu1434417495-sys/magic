using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal IReadOnlyList<BattleNormalWeaponHitPacket> ConsumeNormalWeaponHitBonuses(BattleUnitState source,
        BattleUnitState target, BattleState state, bool hasWeaponDice, BattleAttackDeliveryKind delivery)
    {
        if (source == null || target == null || state == null || !source.EquipmentDefenseState.NormalActivationActive)
            return Array.Empty<BattleNormalWeaponHitPacket>();
        int activation = source.EquipmentDefenseState.NormalActivationSequence;
        var candidates = CollectActiveBindings(source)
            .SelectMany(active => active.Binding.NormalWeaponHitBonuses.Select(profile => (active, profile)))
            .Where(x => NormalWeaponHitProfileQualifies(source, x.profile, hasWeaponDice, delivery))
            .Select(x => (x.active, x.profile, dice: NormalWeaponHitDiceCount(state, source, target, x.profile)))
            .Where(x => x.dice > 0)
            .OrderByDescending(x => (long)x.dice * (x.profile.DiceSides + 1))
            .ThenBy(x => x.profile.Priority)
            .ThenBy(x => ChargeSourceKey(x.active), StringComparer.Ordinal)
            .ThenBy(x => x.profile.ProfileId.ToString(), StringComparer.Ordinal);
        var packets = new List<BattleNormalWeaponHitPacket>();
        var replacementGroups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            var profile = candidate.profile;
            string group = profile.ReplacementGroupId;
            if (group != "" && !replacementGroups.Add(group)) continue;
            Godot.StringName allowance = group == "" ? profile.ProfileId : "replacement::" + group;
            if (state.TryConsumeNormalWeaponHitBonus(new(source.unit_id, allowance), activation))
                packets.Add(new(ChargeSourceKey(candidate.active), profile.ProfileId, profile.DamageTag,
                    candidate.dice, profile.DiceSides, profile.Priority, hasWeaponDice, delivery));
        }
        return packets.OrderBy(p => p.Priority).ThenBy(p => p.SourceKey, StringComparer.Ordinal)
            .ThenBy(p => p.ProfileId.ToString(), StringComparer.Ordinal).ToArray();
    }

    private bool NormalWeaponHitProfileQualifies(BattleUnitState source, EquipmentNormalWeaponHitBonusDefinition profile,
        bool hasWeaponDice, BattleAttackDeliveryKind delivery)
    {
        if ((profile.RequiredTraitId != "" && !source.HasEffectiveTrait(profile.RequiredTraitId))
            || (profile.RequiredStatusId != "" && !source.HasStatusEffect(profile.RequiredStatusId))
            || (profile.RequireWeaponDice && !hasWeaponDice)) return false;
        var weapon = source.GetWeaponProjectionReadViewTyped().Values;
        if (!profile.RangedOnly) return weapon.InstanceId != "";
        if (delivery != BattleAttackDeliveryKind.RangedWeapon || weapon.RangeType != "ranged" || weapon.AttackRange <= 0)
            return false;
        return weapon.ProfileKind == "natural"
            || (weapon.ProfileKind == "equipped" && weapon.InstanceId != "" && weapon.ItemId != ""
                && ResolveItemDef(weapon.ItemId)?.IsWeapon() == true
                && ResolveItemDef(weapon.ItemId).GetWeaponRangeType() == "ranged");
    }

    private static int NormalWeaponHitDiceCount(BattleState state, BattleUnitState source, BattleUnitState target,
        EquipmentNormalWeaponHitBonusDefinition profile)
    {
        int count = profile.DiceCount;
        if (profile.MinimumHeightAdvantage > 0 && BattleEquipmentHeightRules.HasMinimumHeightAdvantage(
            state, source, target, profile.MinimumHeightAdvantage))
            count = profile.HighGroundDiceCount;
        if (count > 0 && profile.MarkLogicalGroupId != ""
            && BattleEquipmentHuntRules.GetActiveMark(state, source, profile.MarkLogicalGroupId)?.TargetUnitId == target?.unit_id
            && BattleEquipmentHuntRules.GetActiveProfiles(state, source).Any(p => p.Profile.LogicalGroupId == profile.MarkLogicalGroupId))
            count += profile.MarkedBonusDiceCount;
        return count;
    }

    internal bool IsNormalWeaponHitPacketActive(BattleUnitState source, BattleNormalWeaponHitPacket packet,
        BattleState state, BattleUnitState target) =>
        source?.IsAlive() == true && target != null && packet != null && CollectActiveBindings(source).Any(active =>
            ChargeSourceKey(active) == packet.SourceKey && active.Binding.NormalWeaponHitBonuses.Any(profile =>
                profile.ProfileId == packet.ProfileId
                && NormalWeaponHitProfileQualifies(source, profile, packet.HasWeaponDice, packet.DeliveryKind)
                && NormalWeaponHitDiceCount(state, source, target, profile) >= packet.DiceCount));
}

internal sealed partial class BattleEquipmentAttackModifierResolver : IBattleEquipmentNormalWeaponHitPort
{
    public IReadOnlyList<BattleNormalWeaponHitPacket> ConsumeNormalWeaponHitBonuses(BattleUnitState source,
        BattleUnitState target, BattleState state, bool hasWeaponDice, BattleAttackDeliveryKind delivery) =>
        _owner?.ConsumeNormalWeaponHitBonuses(source, target, state, hasWeaponDice, delivery)
        ?? Array.Empty<BattleNormalWeaponHitPacket>();
    public bool IsNormalWeaponHitPacketActive(BattleUnitState source, BattleNormalWeaponHitPacket packet,
        BattleState state, BattleUnitState target) =>
        _owner?.IsNormalWeaponHitPacketActive(source, packet, state, target) == true;
}
