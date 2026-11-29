using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    // The composition root supplies the existing live fallback without replacing
    // the query's explicit state, which context-only facts must continue to read.
    private sealed class EquipmentQueryPorts :
        IBattleEquipmentAttackCheckQuery,
        IBattleEquipmentDamageQuery,
        IBattleEquipmentSpellQuery,
        IBattleEquipmentChargeDamagePort,
        IBattleEquipmentNormalWeaponHitPort,
        IBattleEquipmentIncomingDamageConversionQuery,
        IBattleEquipmentIncomingDamageConversionSink,
        IBattleEquipmentSaveModifierQuery,
        IBattleEquipmentSaveModifierSink,
        IBattleEquipmentCheckAuraQuery
    {
        private readonly BattleEquipmentAbilityRuntimeService _service;
        private BattleEquipmentAbilityRuntimeService BoundService => _service._runtime != null ? _service : null;

        internal EquipmentQueryPorts(BattleEquipmentAbilityRuntimeService service) => _service = service;

        public IReadOnlyList<BattleAttackRollModifierSpec> CollectAttackRollModifierCandidates(
            BattleAttackCheckPolicyContext context
        ) => _service.CollectAttackRollModifierCandidates(context);

        public EquipmentAttackDefenseAdjustment CollectAttackDefenseAdjustment(
            BattleAttackCheckPolicyContext context
        ) => _service.CollectAttackDefenseAdjustment(context);

        public BattleEquipmentAbilityCriticalHitOverrideResult ResolveCriticalHitOverride(
            BattleAttackCheckPolicyContext context
        ) => _service.ResolveCriticalHitOverride(context);

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceOnHit(
            BattleEquipmentAbilityBonusDamageDiceContext context
        ) => _service.CollectBonusDamageDiceOnHit(context);

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceForEffect(
            BattleEquipmentAbilityDirectDamageContext context
        ) => _service.CollectBonusDamageDiceForEffect(context);

        public StringName ResolveDamageRollModeOverride(
            BattleEquipmentAbilityDamageRollModeContext context
        ) => _service.ResolveDamageRollModeOverride(context);

        public IReadOnlyList<BattleEquipmentAbilityDamageReductionResult> CollectDamageReductions(
            BattleEquipmentAbilityDamageReductionContext context
        ) => _service.CollectDamageReductions(context);

        public IReadOnlyList<BattleEquipmentAbilityMitigationTierResult> CollectMitigationTiers(
            BattleEquipmentAbilityMitigationTierContext context
        ) => _service.CollectMitigationTiers(context);

        public IReadOnlyList<BattleEquipmentAbilityMitigationAuraResult> CollectMitigationAuras(
            BattleEquipmentAbilityMitigationAuraContext context
        ) => _service._attackModifierResolver.CollectMitigationAuras(context);

        public bool RequiresCommandScopedPreview(BattleUnitState unit, BattleState state) =>
            ((IBattleEquipmentDamageQuery)_service._attackModifierResolver).RequiresCommandScopedPreview(unit, state);

        public bool SupportsIndependentDefensePreview(BattleUnitState unit) =>
            ((IBattleEquipmentDamageQuery)_service._attackModifierResolver).SupportsIndependentDefensePreview(unit);

        public bool ResolveDetachedPreviewBarrier(BattleState state, BattleUnitState actor, BattleUnitState target,
            SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) =>
            ((IBattleEquipmentDamageQuery)_service._attackModifierResolver).ResolveDetachedPreviewBarrier(state, actor, target, skill, effects);

        public BattleAmbushCommandPlan CaptureAmbushPlan(BattleState state, BattleUnitState actor,
            IReadOnlyDictionary<StringName, bool> unseenByFaction, bool ownNormalAction) =>
            ((IBattleEquipmentDamageQuery)_service._attackModifierResolver).CaptureAmbushPlan(state, actor, unseenByFaction, ownNormalAction);

        public BattleEquipmentSpellCast CaptureSpell(BattleUnitState source, SkillDefinition skill) =>
            _service._attackModifierResolver.CaptureSpell(source, skill);

        public IReadOnlyList<BattleEquipmentCheckAuraBonus> CollectSaveAuras(BattleEquipmentSaveModifierContext context) =>
            _service._attackModifierResolver.CollectSaveAuras(context);
        public bool HasSequentialDamageSource(BattleUnitState source) =>
            BoundService?.HasActiveBinding(source, BindingCapability.SequentialDamage) == true;
        public bool HasPotentialSequentialDamageSource(BattleUnitState source) =>
            HasSequentialDamageSource(source)
            || BoundService?._runtime
                ?.GetActiveEquipmentBindingIndexTyped()
                ?.HasStatusActivatedSequentialDamageCapability == true;
        public bool HasAbsorptionSource(BattleUnitState target) => BoundService?.HasChargeAbsorptionSource(target) == true;
        public bool TryAbsorb(BattleUnitState source,BattleUnitState target,DamageResolutionContext context,StringName tag,int hpDamage)
            => BoundService?.TryAbsorbChargeDamage(source,target,context,tag,hpDamage) == true;
        public void OnPrimaryHpDamage(BattleUnitState source,BattleUnitState target,DamageResolutionContext context,StringName tag,int hpDamage)
            => BoundService?.ChargePrimaryHpDamage(source,target,context,tag,hpDamage);
        public BattleEquipmentDamagePacket TryDischarge(BattleUnitState source,BattleUnitState target,DamageResolutionContext context,int hpDamage)
            => BoundService?.TryChargeDischarge(source,target,context,hpDamage);
        public BattleEquipmentDamagePacket TryMeleeBurst(BattleUnitState source,BattleUnitState target,DamageResolutionContext context)
            => BoundService?.TryChargeMeleeBurst(source,target,context);
        public IReadOnlyList<BattleEquipmentDamagePacket> CollectResonances(BattleUnitState source,BattleState state,IReadOnlySet<StringName> tags)
            => BoundService?.ChargeResonances(source,state,tags) ?? Array.Empty<BattleEquipmentDamagePacket>();
        public bool IsPacketSourceActive(BattleUnitState source,string key)
            => BoundService?.CollectActiveBindings(source).Any(a => BattleEquipmentAbilityRuntimeService.ChargeSourceKey(a) == key) == true;

        System.Collections.Generic.IReadOnlyList<EquipmentImmunityRecoveryDefinition>
            IBattleEquipmentDamageQuery.CollectImmunityRecoveries(BattleUnitState target) =>
            BoundService?.CollectImmunityRecoveries(target) ?? System.Array.Empty<EquipmentImmunityRecoveryDefinition>();

        public bool TryPrepareIncomingDamageConversion(
            BattleIncomingDamageConversionContext context,
            BattleIncomingDamageConversionCandidate candidate
        ) => BoundService?.TryPrepareIncomingDamageConversion(context, candidate) ?? false;

        public bool CommitPreparedIncomingDamageConversion(
            BattleIncomingDamageConversionContext context,
            BattleIncomingDamageConversionCandidate candidate
        ) => BoundService?.CommitPreparedIncomingDamageConversion(context, candidate) ?? false;

        public bool HasIncomingDamageConversionSource(BattleUnitState targetUnit) =>
            BoundService?.HasIncomingDamageConversionSource(targetUnit) ?? false;

        public IReadOnlyList<BattleIncomingDamageConversionCandidate> CollectIncomingDamageConversions(
            BattleIncomingDamageConversionContext context) => BoundService?.CollectIncomingDamageConversions(context)
                ?? Array.Empty<BattleIncomingDamageConversionCandidate>();

        public bool TryCommitIncomingDamageConversion(BattleIncomingDamageConversionContext context,
            BattleIncomingDamageConversionCandidate candidate) =>
            BoundService?.TryCommitIncomingDamageConversion(context, candidate, preview: false) ?? false;

        public bool ApplyIncomingDamageConversionPreviewUsage(BattleIncomingDamageConversionContext context,
            BattleIncomingDamageConversionCandidate candidate) =>
            BoundService?.TryCommitIncomingDamageConversion(context, candidate, preview: true) ?? false;

        public IReadOnlyList<BattleNormalWeaponHitPacket> ConsumeNormalWeaponHitBonuses(BattleUnitState source,
            BattleUnitState target, BattleState state, bool hasWeaponDice, BattleAttackDeliveryKind delivery) =>
            BoundService?.ConsumeNormalWeaponHitBonuses(source, target, state, hasWeaponDice, delivery)
            ?? Array.Empty<BattleNormalWeaponHitPacket>();
        public bool IsNormalWeaponHitPacketActive(BattleUnitState source, BattleNormalWeaponHitPacket packet,
            BattleState state, BattleUnitState target) =>
            BoundService?.IsNormalWeaponHitPacketActive(source, packet, state, target) == true;

        IReadOnlyList<BattleEquipmentSaveModifierCandidate>
            IBattleEquipmentSaveModifierQuery.CollectSaveModifiers(
                BattleEquipmentSaveModifierContext context
            ) => BoundService?.CollectSaveModifiers(context)
                ?? Array.Empty<BattleEquipmentSaveModifierCandidate>();

        bool IBattleEquipmentSaveModifierSink.TryCommitSaveModifier(
            BattleEquipmentSaveModifierContext context,
            BattleEquipmentSaveModifierCandidate candidate
        ) => BoundService?.TryCommitSaveModifier(context, candidate) ?? false;

    }
}
