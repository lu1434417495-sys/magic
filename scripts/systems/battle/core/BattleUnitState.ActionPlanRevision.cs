internal readonly record struct BattleUnitActionPlanRevision(
    BattleUnitKnownSkillState KnownSkillOwner,
    long KnownSkillRevision,
    BattleUnitEquipmentAbilityProjectionState EquipmentAbilityOwner,
    long EquipmentAbilityRevision,
    BattleTemporarySkillState TemporarySkillOwner,
    long TemporarySkillRevision
);

public partial class BattleUnitState
{
    internal BattleUnitActionPlanRevision CaptureActionPlanRevision() =>
        new(
            _knownSkillState,
            _knownSkillState?.ActionPlanRevision ?? 0,
            _equipmentAbilityProjectionState,
            _equipmentAbilityProjectionState?.ActionPlanRevision ?? 0,
            _temporarySkills,
            _temporarySkills?.ActionPlanRevision ?? 0
        );

    // Movement-follow-up availability stamps entry ids from contextual battle
    // state. Keep that uncommon lane on the established semantic comparison.
    internal bool RequiresContextualActionPlanStalenessCheck() =>
        EquipmentTemporalState?.MovementAttack?.Sources?.Count > 0;

    internal bool HasProjectedOrTemporaryActionPlanSkills() =>
        GetEquipmentAbilitySourcesReadViewTyped().Count > 0
        || (_temporarySkills?.GrantCount ?? 0) > 0;
}
