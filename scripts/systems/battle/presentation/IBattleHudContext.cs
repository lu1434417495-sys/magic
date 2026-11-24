using System.Collections.Generic;
using Godot;

// Read-only/preview capabilities needed to build HUD snapshots. Presentation code
// does not borrow the runtime/session composition roots.
internal interface IBattleHudContext
{
    BattleState GetBattleState();
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindings();
    int GetBattleWorldStep();
    BattlePreview PreviewBattleCommand(BattleCommand command);
    IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions();
    IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions();
    ISkillCatalog GetSkillCatalog();
    PartyMemberState GetPartyMemberState(StringName memberId);
    AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
        StringName memberId,
        EquipmentState equipmentView
    );
    string GetBattleSkillCastBlockMessage(BattleUnitState activeUnit, StringName skillId);

    string GetBattleSkillEntryCastBlockMessage(BattleUnitState activeUnit, BattleAvailableSkillEntry entry) =>
        GetBattleSkillCastBlockMessage(activeUnit, entry.EntryRef.SkillId);

    BattleEquipmentSpellCast CaptureHudEquipmentSpellCast(BattleUnitState unit, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects, BattleAvailableSkillEntry entry = null) => null;

    bool CanDiscardTemporarySkill(StringName unitId, StringName grantId) => false;
    bool TryDiscardTemporarySkill(StringName unitId, StringName grantId) => false;

    int GetEquipmentSpellCastingReductionTu(
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    ) => 0;

    IReadOnlyList<BattleEquipmentRangedMarkView> CollectEquipmentRangedMarksForTarget(
        BattleUnitState target
    ) => System.Array.Empty<BattleEquipmentRangedMarkView>();

    IReadOnlyList<BattlePredeterminedRollAssignmentView>
        GetPredeterminedRollAssignments(StringName targetUnitId) =>
            System.Array.Empty<BattlePredeterminedRollAssignmentView>();

    IReadOnlyList<BattleEquipmentMeleeOptionSnapshot> QueryEquipmentMeleeOptions(
        BattleUnitState unit
    ) => System.Array.Empty<BattleEquipmentMeleeOptionSnapshot>();

    BattleEquipmentRuntimeStatusSnapshot QueryEquipmentRuntimeStatus(
        BattleUnitState unit
    ) => BattleEquipmentRuntimeStatusSnapshot.Empty;

    // Gear-set summary projection over the unit's battle-local equipment view. Default
    // implementations keep pre-battle/session contexts empty.
    GearSetEvaluationSnapshot EvaluateUnitGearSets(BattleUnitState unit) =>
        GearSetEvaluationSnapshot.Empty;

    IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefinitions() => null;

    IBattleSelectionReadView GetBattleSelectionReadView() => null;

    IReadOnlyList<BattlePredeterminedRollOption> GetPredeterminedRollOptions() =>
        GetBattleSelectionReadView()?.GetPredeterminedRollOptions()
        ?? System.Array.Empty<BattlePredeterminedRollOption>();
}

internal sealed class BattleHudSessionContext : IBattleHudContext
{
    private readonly GameSession _session;

    internal BattleHudSessionContext(GameSession session)
    {
        _session = session;
    }

    public BattleState GetBattleState() => null;

    public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindings() => null;

    public int GetBattleWorldStep() => -1;

    public BattlePreview PreviewBattleCommand(BattleCommand command) => null;

    public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
        _session?.GetItemDefsTyped()
        ?? new Dictionary<StringName, ItemDefinition>();

    public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
        _session?.GetContentCatalogTyped()?.GetSkillDefinitionsTyped()
        ?? new Dictionary<StringName, SkillDefinition>();

    public ISkillCatalog GetSkillCatalog() =>
        _session?.GetContentCatalogTyped()?.GetSkillCatalogTyped();

    public PartyMemberState GetPartyMemberState(StringName memberId) =>
        _session?.GetPartyMemberState(memberId);

    public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
        StringName memberId,
        EquipmentState equipmentView
    ) => null;

    public string GetBattleSkillCastBlockMessage(
        BattleUnitState activeUnit,
        StringName skillId
    ) => "";

    public IReadOnlyList<BattlePredeterminedRollAssignmentView>
        GetPredeterminedRollAssignments(StringName targetUnitId) =>
            System.Array.Empty<BattlePredeterminedRollAssignmentView>();
}
