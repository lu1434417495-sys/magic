using Godot;

public partial class BattleDamageResolver
{
    internal void FinalizeDefenseCriticalMetadata(
        AttackResolutionMetadata metadata, BattleState state, BattleUnitState target)
    {
        if (metadata?.AttackSuccess != true || !metadata.CriticalHit)
            return;
        int chance = BattleEquipmentDefenseRules.GetCriticalDowngradeChance(state, target);
        if (chance <= 0 || RollDefenseCriticalBasisPoints() > chance)
            return;
        // All subsequent damage, reactions and kill provenance consume this final outcome.
        metadata.CriticalHit = false;
        metadata.AttackResolution = new StringName("hit");
    }

    protected virtual int RollDefenseCriticalBasisPoints() =>
        TrueRandomSeedService.RandiRange(1, 10000);
}
