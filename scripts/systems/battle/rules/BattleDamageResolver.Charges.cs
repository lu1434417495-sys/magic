using System;
using System.Collections.Generic;
using Godot;

public partial class BattleDamageResolver
{
    internal AttackEffectResolutionResult ResolveEquipmentAuraDamagePackage(BattleUnitState source,
        BattleUnitState target,StringName damageTag,int diceCount,int diceSides,
        BattleState state,BattleEventBatch batch)
    {
        var context = DamageResolutionContext.Empty().WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentAura)
            .WithDamageApplicationHookContext(batch,BattleEffectOrigin.EquipmentDirectReaction());
        return ResolveEffects(source,target,
            new[] { BattleRuntimeEffectDefinitions.Damage(damageTag,diceCount,diceSides,0) },context);
    }
    internal BattleDamagePreviewResult PreviewEquipmentAuraDamagePackageTyped(BattleDamagePreviewWorkingSet workingSet,
        StringName damageTag,int diceCount,int diceSides)
        => PreviewDamageEffectOnWorkingSetTyped(workingSet,
            BattleRuntimeEffectDefinitions.Damage(damageTag,diceCount,diceSides,0),
            DamageResolutionContext.Empty().WithBattleState(workingSet.BattleState)
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentAura).WithDetachedPreviewMode());

    private bool HasSequentialEquipmentSource(BattleUnitState source) =>
        _equipment_ability_damage_query is IBattleEquipmentChargeDamagePort port && port.HasSequentialDamageSource(source);

    private bool HasPotentialSequentialEquipmentSource(BattleUnitState source) =>
        _equipment_ability_damage_query is IBattleEquipmentChargeDamagePort port
        && port.HasPotentialSequentialDamageSource(source);

    private static bool IsPrimaryMeleeSegment(BattleUnitState source, CombatEffectDefinition effect,
        DamageResolutionContext context) => source != null && effect?.AddWeaponDice == true
        && context?.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect
        && context.DamageApplicationHookOrigin.OriginKind == "player_command"
        && (context.AttackSuccess || context.IsPreview) && source.GetWeaponProjectionReadViewTyped().Values.RangeType != "ranged";

    // The parent event has completely finalized before entering here. Each child is
    // submitted separately, so death/source invalidation takes effect before the next child.
    private IReadOnlyList<AppliedDamageResult> ResolveEquipmentParentFollowups(BattleUnitState source,
        BattleUnitState target, CombatEffectDefinition effect, DamageResolutionContext context,
        AppliedDamageResult primary, IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> baseRolls,
        long packageId)
    {
        var result = new List<AppliedDamageResult>();
        if (context?.DamageOriginKind is not (BattleDamageOriginKind.MainDirectEffect or BattleDamageOriginKind.EquipmentAura
            or BattleDamageOriginKind.EquipmentTriggeredSkill or BattleDamageOriginKind.SelfDamage)
            || source?.IsAlive() != true || target?.IsAlive() != true
            || primary.Event.FullyAbsorbedBySave
            || (primary.Event.SaveSuccess && effect?.SavePartialOnSuccess != true)) return result;
        var port = _equipment_ability_damage_query as IBattleEquipmentChargeDamagePort;
        var submittedTags = new HashSet<StringName> { primary.Event.DamageTag };
        var childContext = context.WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus);
        bool Alive() => source.IsAlive() && target.IsAlive();
        void Packet(BattleEquipmentDamagePacket packet)
        {
            if (packet == null || !Alive() || port?.IsPacketSourceActive(source,packet.SourceKey) != true) return;
            var tagged = new EquipmentAbilityTaggedBonusDamageRoll(packet.DamageTag,
                RollDicePool(packet.DiceCount,packet.DiceSides,0,"equipment_parent_followup",context.DamageRollMode),
                false,Array.Empty<StringName>(),Array.Empty<StringName>());
            var outcome = ResolveEquipmentAbilityBonusDamageOutcome(source,target,null,childContext,tagged);
            var ev = outcome.Event; ev.ParentDamagePackageId = packageId;
            ev.EquipmentSourceKey = packet.SourceKey; ev.IsEquipmentFollowup = true; ev.CriticalHit = false;
            outcome = outcome with { Event = ev };
            var applied = ApplyDamageToTargetResult(target,WithSaveResult(outcome,default,null),source,childContext);
            result.Add(applied); submittedTags.Add(packet.DamageTag);
        }
        bool melee = IsPrimaryMeleeSegment(source,effect,context);
        if (melee && Alive()) Packet(port?.TryDischarge(source,target,context,primary.HpDamage));
        foreach (var roll in baseRolls ?? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>())
        {
            if (!Alive()) break;
            if (roll.SourceKey != "" && port?.IsPacketSourceActive(source,roll.SourceKey) != true) continue;
            var outcome = ResolveEquipmentAbilityBonusDamageOutcome(source,target,effect,childContext,roll);
            var ev = outcome.Event; ev.ParentDamagePackageId = packageId; ev.IsEquipmentFollowup = true; ev.CriticalHit = false; ev.EquipmentSourceKey = roll.SourceKey;
            outcome = outcome with { Event = ev };
            var applied = ApplyDamageToTargetResult(target,WithSaveResult(outcome,default,null),source,childContext);
            result.Add(applied); submittedTags.Add(roll.DamageTag);
        }
        if (melee && Alive()) Packet(port?.TryMeleeBurst(source,target,context));
        if (Alive() && port != null)
            foreach (var packet in port.CollectResonances(source,context.BattleState,submittedTags)) Packet(packet);
        return result;
    }

    private AppliedDamageResult MergeEquipmentFollowupPreview(BattleUnitState source,BattleUnitState target,
        CombatEffectDefinition effect,DamageResolutionContext context,AppliedDamageResult primary,
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> baseRolls,out int followupBudget,
        IReadOnlyList<BattleNormalWeaponHitPacket> normalBonuses,
        bool hasSequentialEquipmentSource)
    {
        followupBudget = 0;
        if (!hasSequentialEquipmentSource && (baseRolls?.Count ?? 0) == 0 && (normalBonuses?.Count ?? 0) == 0) return primary;
        return ResolveEquipmentFollowupPreviewBranches(source,target,effect,context,primary,baseRolls,out followupBudget,normalBonuses);
    }
    private static DamagePreviewSaveEstimate AddEquipmentFollowupPreviewBudget(DamagePreviewSaveEstimate save,int damage) => save with
    {
        DamageBeforeSave = save.DamageBeforeSave + damage,
        DamageAfterSave = save.DamageAfterSave + damage,
        DamageAfterSaveEstimate = save.DamageAfterSaveEstimate + damage,
        DamageAfterSaveWorst = save.DamageAfterSaveWorst + damage,
    };

    private static int OriginalTypeHpRemainder(DamageEventResult damage,int resolvedDamage,int hpDamage,int shieldAbsorbed)
    {
        if (damage.ConvertedDamageTag == null || damage.ConvertedDamageTag == "") return hpDamage;
        long componentTotal = (long)damage.OriginalTypeResolvedDamage + damage.ConvertedTypeResolvedDamage;
        if (componentTotal <= 0) return 0;
        // Conversion already spends shared mitigation in original-type order. The
        // one parent shield budget follows that order, without creating new events.
        int original = (int)Math.Min(int.MaxValue,(long)resolvedDamage * damage.OriginalTypeResolvedDamage / componentTotal);
        return Math.Min(hpDamage,Math.Max(original-shieldAbsorbed,0));
    }

}
