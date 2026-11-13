using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal static string ChargeSourceKey(ActiveEquipmentAbilityBinding active) =>
        ChargeSourceKey(active.Source.EffectiveInstanceKey, active.Binding.BindingId);

    internal static string ChargeSourceKey(StringName effectiveInstanceKey, StringName bindingId) =>
        $"{effectiveInstanceKey}::{bindingId}";

    internal void InitializeCharges(BattleUnitState unit)
    {
        if (unit == null || unit.EquipmentChargeState.BattleStartProcessed) return;
        unit.EquipmentChargeState.BattleStartProcessed = true;
        foreach (var active in CollectActiveBindings(unit))
            foreach (var profile in active.Binding.ChargeProfiles)
                for (int i = 0; i < profile.InitialTokens; i++)
                    unit.EquipmentChargeState.Add(profile.PoolId,profile.Capacity,ChargeSourceKey(active),false);
    }
    internal void ChargeActivationStarted(BattleUnitState unit) => unit?.EquipmentChargeState.ActivationStarted();
    internal int ResolveChargeRangeBonus(BattleUnitState unit)
        => BattleEquipmentChargeRangeRules.ResolveBonus(
            unit,
            _runtime?.GetEquipmentAbilityBindingIndexTyped()
        );
    internal void GrantChargeOpportunities(BattleUnitState unit)
    {
        if (unit?.IsAlive() != true) return;
        foreach (var active in CollectActiveBindings(unit))
        {
            if (!BindingHasChargeOpportunityDamage(active.Binding)) continue;
            unit.EquipmentChargeState.GrantChargeOpportunity(ChargeSourceKey(active));
        }
    }
    internal void ConsumeChargeOpportunityForAttack(
        BattleUnitState unit,
        BattleUnitState targetUnit,
        BattleAttackActionContext actionContext
    )
    {
        if (unit?.IsAlive() != true || targetUnit == null || actionContext == null
            || actionContext.DeliveryKind != BattleAttackDeliveryKind.MeleeWeapon
            || !string.IsNullOrEmpty(actionContext.ReservedChargeOpportunitySourceKey)) return;
        var activeKeys = CollectActiveBindings(unit)
            .Where(active => BindingHasChargeOpportunityDamage(active.Binding))
            .Select(ChargeSourceKey)
            .ToHashSet(StringComparer.Ordinal);
        if (unit.EquipmentChargeState.TryConsumeChargeOpportunity(activeKeys, out string sourceKey))
            actionContext.ReserveChargeOpportunity(sourceKey, targetUnit.unit_id);
    }
    private static bool BindingHasChargeOpportunityDamage(
        EquipmentAbilityBindingDefinition binding
    ) => binding?.Reactions?.Any(reaction =>
        reaction?.Actions?.Any(action =>
            action?.PayloadDefinition is AddDamageDiceActionPayloadDefinition payload
            && payload.RequireChargeOpportunity) == true) == true;
    internal void ChargeMoveEnded(BattleUnitState unit, Vector2I start, Vector2I end,
        bool ordinaryUnlockedMove, int nowTu, IReadOnlySet<string> startSourceKeys = null)
    {
        if (unit?.IsAlive() != true || !ordinaryUnlockedMove) return;
        int distance = Math.Abs(end.X-start.X) + Math.Abs(end.Y-start.Y);
        foreach (var active in CollectActiveBindings(unit))
            foreach (var profile in active.Binding.ChargeProfiles)
            {
                if ((startSourceKeys != null && !startSourceKeys.Contains(ChargeSourceKey(active)))
                    || profile.MoveMinDistance <= 0 || distance < profile.MoveMinDistance
                    || (unit.EquipmentChargeState.NextMoveChargeTu.TryGetValue(profile.PoolId,out int next) && nowTu < next)) continue;
                if (unit.EquipmentChargeState.Add(profile.PoolId,profile.Capacity,ChargeSourceKey(active),false))
                    unit.EquipmentChargeState.NextMoveChargeTu[profile.PoolId] = nowTu + profile.MoveCooldownTu;
            }
    }
    internal void RefillCharges(BattleUnitState unit, StringName poolId, string sourceKey)
    {
        if (unit?.IsAlive() != true) return;
        foreach (var active in CollectActiveBindings(unit))
            foreach (var profile in active.Binding.ChargeProfiles)
                if (profile.PoolId == poolId)
                {
                    unit.EquipmentChargeState.Fill(poolId,profile.Capacity,sourceKey);
                    return;
                }
    }
    internal void ReconcileChargeSources(BattleUnitState unit)
    {
        if (unit == null) return;
        if (!unit.IsAlive()) { unit.EquipmentChargeState.ClearTransient(); return; }
        var active = CollectActiveBindings(unit).ToList();
        var keys = active.Select(ChargeSourceKey).ToHashSet(StringComparer.Ordinal);
        var dischargePools = active.SelectMany(a => a.Binding.ChargeProfiles).Where(p => p.AllowsDischarge)
            .Select(p => p.PoolId).ToHashSet();
        foreach (var pool in unit.EquipmentChargeState.Pools)
        {
            pool.Value.Tokens.RemoveAll(t => !keys.Contains(t.SourceKey));
            if (!dischargePools.Contains(pool.Key)) pool.Value.Tokens.Clear();
        }
        foreach (var command in unit.EquipmentChargeState.Commands)
        {
            if (!keys.Contains(command.DischargeSourceKey)) { command.Discharging = false; command.PoolId = ""; }
            if (!keys.Contains(command.BurstSourceKey)) command.BurstRemaining = 0;
        }
        unit.EquipmentChargeState.ChargeOpportunitySourceKeys.RemoveWhere(
            key => !keys.Contains(key)
        );
    }
    internal long BeginMeleeCommand(BattleUnitState unit, BattleCommand command, BattleState state,
        out StringName disabledReason)
    {
        var skill = _runtime?.GetSkillDefinitionTyped(command?.skill_id ?? "");
        var rules = _runtime?._skill_resolution_rules;
        var variant = rules?.ResolveUnitCastVariantDefinition(skill,unit,command?.skill_variant_id ?? "");
        var effects = rules?.CollectUnitSkillEffectDefinitions(skill,variant,unit);
        return BattleEquipmentMeleeCommandRules.BeginMeleeCommandCore(unit, command, state,
            CollectActiveBindings(unit).Select(a => new BattleEquipmentActiveChargeBinding(a.Source,a.Binding)).ToList(), effects, out disabledReason);
    }
    internal void EndMeleeCommand(BattleUnitState unit, long commandId)
    {
        if (unit?.pending_cast?.CostTransaction?.EquipmentMeleeCommandId == commandId && commandId != 0) return;
        unit?.EquipmentChargeState.End(commandId);
    }
    internal bool HasChargeAbsorptionSource(BattleUnitState target) => target != null
        && CollectActiveBindings(target).Any(a => a.Binding.ChargeProfiles.Any(p => p.AbsorbChanceBasisPoints > 0));
    private static bool IsChargeEligibleIncoming(BattleUnitState source, BattleUnitState target,
        DamageResolutionContext context) => source != null && target?.IsAlive() == true
        && source != target && source.faction_id != "" && target.faction_id != "" && source.faction_id != target.faction_id
        && context?.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect;
    internal bool TryAbsorbChargeDamage(BattleUnitState source, BattleUnitState target, DamageResolutionContext context,
        StringName tag, int hpDamage)
    {
        if (hpDamage <= 0 || !IsChargeEligibleIncoming(source,target,context)) return false;
        foreach (var active in CollectActiveBindings(target))
            foreach (var profile in active.Binding.ChargeProfiles)
            {
                if (profile.IncomingDamageTag != tag || profile.AbsorbChanceBasisPoints <= 0) continue;
                string key = "charge_absorb::" + ChargeSourceKey(active) + "::" + profile.ProfileId;
                bool Roll() => RollGatePasses(new EquipmentRollGateDefinition
                {
                    RngStream = "equipment_charge_absorb", Compare = "lte", Threshold = profile.AbsorbChanceBasisPoints,
                    Roll = new DiceExpressionDefinition { Terms = Array.AsReadOnly(new[]
                        { new DiceExpressionTermDefinition { DiceCount = 1, DiceSides = 10000 } }) },
                },active.Binding.BindingId,profile.ProfileId,"",0,null);
                bool absorbed = context.IsPreview
                    ? (context.IncomingConversionRollSnapshot ?? throw new InvalidOperationException("Absorption preview needs branch roll snapshot"))
                        .GetOrEvaluatePreview(key,profile.AbsorbChanceBasisPoints)
                    : (context.IncomingConversionRollSnapshot?.GetOrEvaluate(key,Roll) ?? Roll());
                if (!absorbed) continue;
                target.EquipmentChargeState.Add(profile.PoolId,profile.Capacity,ChargeSourceKey(active),true);
                return true;
            }
        return false;
    }
    internal void ChargePrimaryHpDamage(BattleUnitState source, BattleUnitState target, DamageResolutionContext context,
        StringName tag, int hpDamage)
    {
        if (hpDamage <= 0 || !IsChargeEligibleIncoming(source,target,context)) return;
        var pools = new HashSet<StringName>();
        foreach (var active in CollectActiveBindings(target))
            foreach (var p in active.Binding.ChargeProfiles)
                if (p.GainOnHpDamage && p.IncomingDamageTag == tag && pools.Add(p.PoolId))
                    target.EquipmentChargeState.Add(p.PoolId,p.Capacity,ChargeSourceKey(active),false);
    }
    internal BattleEquipmentDamagePacket TryChargeDischarge(BattleUnitState source,BattleUnitState target,
        DamageResolutionContext context,int hpDamage)
    {
        var command = source?.EquipmentChargeState.CurrentCommand;
        if (source?.IsAlive() != true || target?.IsAlive() != true || command == null || command.PoolId == "") return null;
        foreach (var active in CollectActiveBindings(source))
        {
            if (ChargeSourceKey(active) != command.DischargeSourceKey) continue;
            foreach (var p in active.Binding.ChargeProfiles)
            {
                if (!p.AllowsDischarge || p.PoolId != command.PoolId) continue;
                if (!command.Discharging)
                {
                    if (hpDamage <= 0 || !source.EquipmentChargeState.ConsumeFrozenCandidate(command)) return null;
                    command.Discharging = true;
                }
                return new(ChargeSourceKey(active),p.ProfileId,p.DischargeDamageTag,p.DischargeDiceCount,p.DischargeDiceSides);
            }
        }
        return null;
    }
    internal BattleEquipmentDamagePacket TryChargeMeleeBurst(BattleUnitState source,BattleUnitState target,
        DamageResolutionContext context)
    {
        var command = source?.EquipmentChargeState.CurrentCommand;
        if (source?.IsAlive() != true || target?.IsAlive() != true || command?.BurstRemaining is not > 0) return null;
        foreach (var active in CollectActiveBindings(source))
        {
            if (ChargeSourceKey(active) != command.BurstSourceKey) continue;
            foreach (var p in active.Binding.MeleeBursts)
                if (p.ModifierId == command.BurstModifierId
                    && EquipmentAbilityUsageRuntime.TryCommitPeriodUse(source,active.Source.SourceEquipmentInstanceId,
                        p.UsageKey,p.UsagePeriod,p.MaxUses,context?.BattleState?.GetEnvironmentSnapshot()?.WorldStep ?? -1))
                {
                    command.BurstRemaining--;
                    return new(ChargeSourceKey(active),p.ModifierId,p.DamageTag,p.DiceCount,p.DiceSides);
                }
        }
        return null;
    }
    internal IReadOnlyList<BattleEquipmentDamagePacket> ChargeResonances(BattleUnitState source,BattleState state,
        IReadOnlySet<StringName> submittedTags)
    {
        var result = new List<BattleEquipmentDamagePacket>();
        if (source?.IsAlive() != true) return result;
        foreach (var active in CollectActiveBindings(source))
            foreach (var p in active.Binding.DamageResonances)
                if (state?.GetEnvironmentSnapshot()?.HasGlobalTag(p.EnvironmentTag) == true && submittedTags.Contains(p.ParentDamageTag))
                    result.Add(new(ChargeSourceKey(active),p.ModifierId,p.DamageTag,p.DiceCount,p.DiceSides));
        return result;
    }
}
internal sealed partial class BattleEquipmentAttackModifierResolver : IBattleEquipmentChargeDamagePort
{
    public bool HasSequentialDamageSource(BattleUnitState source) => _owner?.CollectActiveBindings(source).Any(a =>
        a.Binding.ChargeProfiles.Count > 0 || a.Binding.MeleeBursts.Count > 0 || a.Binding.DamageResonances.Count > 0
        || a.Binding.NormalWeaponHitBonuses.Count > 0) == true;
    public bool HasAbsorptionSource(BattleUnitState target) => _owner?.HasChargeAbsorptionSource(target) == true;
    public bool TryAbsorb(BattleUnitState source,BattleUnitState target,DamageResolutionContext context,StringName tag,int hpDamage)
        => _owner?.TryAbsorbChargeDamage(source,target,context,tag,hpDamage) == true;
    public void OnPrimaryHpDamage(BattleUnitState source,BattleUnitState target,DamageResolutionContext context,StringName tag,int hpDamage)
        => _owner?.ChargePrimaryHpDamage(source,target,context,tag,hpDamage);
    public BattleEquipmentDamagePacket TryDischarge(BattleUnitState source,BattleUnitState target,DamageResolutionContext context,int hpDamage)
        => _owner?.TryChargeDischarge(source,target,context,hpDamage);
    public BattleEquipmentDamagePacket TryMeleeBurst(BattleUnitState source,BattleUnitState target,DamageResolutionContext context)
        => _owner?.TryChargeMeleeBurst(source,target,context);
    public IReadOnlyList<BattleEquipmentDamagePacket> CollectResonances(BattleUnitState source,BattleState state,IReadOnlySet<StringName> tags)
        => _owner?.ChargeResonances(source,state,tags) ?? Array.Empty<BattleEquipmentDamagePacket>();
    public bool IsPacketSourceActive(BattleUnitState source,string key)
        => _owner?.CollectActiveBindings(source).Any(a => BattleEquipmentAbilityRuntimeService.ChargeSourceKey(a) == key) == true;
}
