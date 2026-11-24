using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentRangedRuntimeService
{
    private static BattleWeaponDiceValues BurstWeaponDice(BattleWeaponProjectionValues weapon) =>
        weapon.UsesTwoHands && weapon.TwoHandedDice.HasUsableDice
            ? weapon.TwoHandedDice : weapon.OneHandedDice;

    private static bool HasWeaponDamage(IReadOnlyList<CombatEffectDefinition> effects) =>
        effects?.Any(e => e?.EffectKind == BattleEffectKind.Damage && e.AddWeaponDice) == true;

    private static BattleEquipmentUsageOwnerKey BurstOwner(BattleUnitState source,
        EquipmentRangedModifierDefinition modifier) =>
        BattleEquipmentUsageOwnerKey.GearSetBattle(source.unit_id, modifier.BurstUsageGroupId);

    private int RemainingBurstUses(BattleState state, BattleUnitState source,
        BattleEquipmentRangedModifierSource selected)
    {
        if (state == null || source == null || selected?.Modifier == null) return 0;
        source.EquipmentRangedRuntimeState.TryGet(selected.BurstStateKey, out var reservations);
        return Math.Max(selected.Modifier.BurstUsesPerBattle
            - state.GetEquipmentPeriodUses(BurstOwner(source, selected.Modifier), selected.Modifier.BurstUsageKey)
            - (reservations?.BurstReservations.Count ?? 0), 0);
    }

    private void CollectBurstOptions(BattleUnitState source, IReadOnlyList<CombatEffectDefinition> effects,
        BattleUnitState anchor, List<BattleEquipmentRangedAugmentOptionSnapshot> result)
    {
        var ids = new HashSet<StringName>();
        bool hasWeapon = HasWeaponDamage(effects)
            && BurstWeaponDice(source.GetWeaponProjectionReadViewTyped().Values).HasUsableDice;
        foreach (var selected in CollectSources(source))
        {
            var modifier = selected.Modifier;
            if (modifier?.BurstUsesPerBattle <= 0 || !ids.Add(modifier.ModifierId)) continue;
            int remaining = RemainingBurstUses(_runtime?.GetState(), source, selected);
            bool high = anchor == null || BattleEquipmentHeightRules.HasMinimumHeightAdvantage(
                _runtime?.GetState(), source, anchor, modifier.BurstMinimumHeightAdvantage);
            string reason = !hasWeapon ? "本次主段没有可强化的武器骰。"
                : remaining <= 0 ? "本场俯击次数已耗尽或已预留。"
                : !high ? $"需要至少 {modifier.BurstMinimumHeightAdvantage} 层真实高度优势。" : "";
            result.Add(new BattleEquipmentRangedAugmentOptionSnapshot
            {
                ModifierId = modifier.ModifierId, IsBurst = true,
                Available = reason == "", UnavailableReason = reason, RemainingUses = remaining,
                BurstWeaponDiceCopies = modifier.BurstWeaponDiceCopies,
                BurstBonusDice = modifier.BurstBonusDice,
                MinimumHeightAdvantage = modifier.BurstMinimumHeightAdvantage,
            });
        }
    }

    private bool ValidateBurstSelection(BattleUnitState source, BattleEquipmentRangedCommandState command,
        BattleEquipmentRangedModifierSource selected)
    {
        var modifier = selected?.Modifier;
        var state = _runtime?.GetState();
        return state != null && modifier?.BurstUsesPerBattle > 0 && command.HasWeaponDamageEffect
            && command.ScatterTargetUnitIds.Count == 0
            && state.TryGetUnitTyped(command.AnchorTargetUnitId, out var target)
            && IsLegalEnemy(source, target)
            && BattleEquipmentHeightRules.HasMinimumHeightAdvantage(state, source, target,
                modifier.BurstMinimumHeightAdvantage)
            && RemainingBurstUses(state, source, selected) > 0;
    }

    private bool TryReserveBurst(BattleUnitState source, BattleEquipmentRangedCommandState command,
        BattleEquipmentRangedModifierSource selected)
    {
        if (!ValidateBurstSelection(source, command, selected) || command.CommandSequence == 0) return false;
        var entry = source.EquipmentRangedRuntimeState.GetOrCreate(selected.BurstStateKey);
        if (!entry.BurstReservations.Add(command.CommandSequence)) return false;
        command.ReservedSourceStateKey = selected.BurstStateKey;
        command.ReservationHeld = true;
        return true;
    }

    private static void ReleaseBurstReservation(BattleUnitState source, BattleEquipmentRangedCommandState command)
    {
        if (command?.ReservationHeld != true) return;
        if (source?.EquipmentRangedRuntimeState.TryGet(command.ReservedSourceStateKey, out var entry) == true)
            entry.BurstReservations.Remove(command.CommandSequence);
        command.ReservationHeld = false;
    }

    BattleEquipmentWeaponBurstPlan IBattleEquipmentRangedRuntime.PrepareWeaponBurst(
        BattleUnitState source, BattleUnitState target, CombatEffectDefinition effect,
        DamageResolutionContext context)
    {
        var command = source?.EquipmentRangedCommandState;
        var state = context?.BattleState;
        if (state == null || source?.IsAlive() != true || target?.IsAlive() != true
            || command?.AugmentMode != BattleEquipmentRangedAugmentMode.Burst || command.BurstCommitted
            || !IsQualifiedMainDirect(command, context) || effect?.AddWeaponDice != true
            || !context.IsPreview && (!context.HasAttackCheck || !context.AttackSuccess)
            || context.IsPreview && !context.IsDetachedPreview
            || target.unit_id != command.AnchorTargetUnitId || source.faction_id == target.faction_id
            || !WeaponSourceStillValid(source, command)) return null;
        if (!context.IsPreview && (context.AttackAction?.SegmentRole != BattleAttackSegmentRole.Primary
            || context.AttackAction.DeliveryKind != BattleAttackDeliveryKind.RangedWeapon
            || context.AttackAction.Origin?.OriginKind != new StringName("player_command"))) return null;
        var selected = ResolveSelectedAugmentSource(source, command);
        var modifier = selected?.Modifier;
        if (modifier == null || !BattleEquipmentHeightRules.HasMinimumHeightAdvantage(state, source, target,
            modifier.BurstMinimumHeightAdvantage)) return null;
        var dice = BurstWeaponDice(source.GetWeaponProjectionReadViewTyped().Values);
        if (!dice.HasUsableDice || dice.DiceCount != command.WeaponDiceCount
            || dice.DiceSides != command.WeaponDiceSides) return null;

        var owner = BurstOwner(source, modifier);
        if (!context.IsPreview)
        {
            if (!command.ReservationHeld
                || !source.EquipmentRangedRuntimeState.TryGet(command.ReservedSourceStateKey, out var reservation)
                || !reservation.BurstReservations.Contains(command.CommandSequence)) return null;
            if (!state.TryCommitEquipmentPeriodUse(owner, modifier.BurstUsageKey,
                modifier.BurstUsesPerBattle, 0, 0)) return null;
            ReleaseBurstReservation(source, command);
            context.DamageApplicationHookBatch?.AddChangedUnitId(source.unit_id);
        }
        else if (state.GetEquipmentPeriodUses(owner, modifier.BurstUsageKey) >= modifier.BurstUsesPerBattle)
            return null;

        command.BurstCommitted = true;
        return new(modifier.BurstWeaponDiceCopies, modifier.BurstBonusDice,
            modifier.BurstDamageTag, BattleEquipmentAbilityRuntimeService.ChargeSourceKey(
                selected.EffectiveInstanceKey, selected.BindingId));
    }
}
