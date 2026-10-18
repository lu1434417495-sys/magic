using System.Collections.Generic;
using Godot;

internal interface IBattleEquipmentDamageQuery
{
    BattleAmbushCommandPlan CaptureAmbushPlan(BattleState state, BattleUnitState actor,
        IReadOnlyDictionary<StringName, bool> unseenByFaction, bool ownNormalAction) => null;
    bool ResolveDetachedPreviewBarrier(BattleState state, BattleUnitState actor, BattleUnitState target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) => false;
    IReadOnlyList<EquipmentImmunityRecoveryDefinition> CollectImmunityRecoveries(BattleUnitState target) =>
        System.Array.Empty<EquipmentImmunityRecoveryDefinition>();
    bool RequiresCommandScopedPreview(BattleUnitState unit) => false;
    bool SupportsIndependentDefensePreview(BattleUnitState unit) => false;

    void ConsumeChargeOpportunityForAttack(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleAttackActionContext actionContext
    ) { }

    IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceOnHit(
        BattleEquipmentAbilityBonusDamageDiceContext context
    );

    StringName ResolveDamageRollModeOverride(
        BattleEquipmentAbilityDamageRollModeContext context
    );

    IReadOnlyList<BattleEquipmentAbilityDamageReductionResult> CollectDamageReductions(
        BattleEquipmentAbilityDamageReductionContext context
    );

    IReadOnlyList<BattleEquipmentAbilityMitigationAuraResult> CollectMitigationAuras(
        BattleEquipmentAbilityMitigationAuraContext context
    );

    IReadOnlyList<BattleEquipmentAbilityMitigationTierResult> CollectMitigationTiers(
        BattleEquipmentAbilityMitigationTierContext context
    );

    IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceForEffect(
        BattleEquipmentAbilityDirectDamageContext context
    );
}
