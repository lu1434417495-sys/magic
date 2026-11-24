using System.Collections.Generic;
using Godot;

internal interface IBattleEquipmentCombatReactionSink
{
    void ConsumeChargeOpportunityForAttack(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleAttackActionContext actionContext
    ) { }

    bool ResolveAttackCheck(BattleEquipmentAbilityAttackCheckContext context);

    BattleEquipmentAbilityAfterHitResult ResolveAfterHit(
        BattleEquipmentAbilityAfterHitContext context
    );

    BattleEquipmentAbilityAfterHitResult ResolveHitReceived(
        BattleEquipmentAbilityAfterHitContext context
    );

    // Consumes only a detached branch's cooldown/use ledger; damage remains the
    // canonical resolver's responsibility, including fatal continuation branches.
    IReadOnlyList<CombatEffectDefinition> CollectHitReceivedRetaliationPreviewEffects(
        BattleEquipmentAbilityAfterHitContext context
    ) => System.Array.Empty<CombatEffectDefinition>();

    BattleEquipmentAbilityAfterHitResult ResolveAttackHit(
        BattleEquipmentAbilityAfterHitContext context
    ) => null;

    IReadOnlyList<StringName> RefreshEquipmentProjectionAfterDurabilityDestruction(
        BattleUnitState targetUnit,
        BattleEventBatch batch = null
    );

    bool ResolveDamageApplied(BattleEquipmentAbilityDamageAppliedContext context);

    bool ResolveQualifiedCommandDamage(BattleEquipmentAbilityDamageAppliedContext context) => false;

    bool ResolveDamageTakenFinalized(BattleEquipmentAbilityDamageAppliedContext context) => false;
    bool ResolveBattleResourceDamageTaken(BattleEquipmentAbilityDamageAppliedContext context) => false;
}
