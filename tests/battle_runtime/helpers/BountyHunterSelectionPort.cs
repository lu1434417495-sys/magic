using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Production selection port over the production bounty-hunter HUD fixture.
internal sealed class BountyHunterSelectionPort : IGameRuntimeBattleSelectionPort, IBattleHudContext
{
    private readonly BountyHunterRuntimeFixture _fixture;
    private readonly Catalog _catalog;
    internal readonly GameRuntimeBattleSelectionState State = new();
    internal int IssuedCommands { get; private set; }
    internal BattleCommand LastIssuedCommand { get; private set; }
    internal BountyHunterSelectionPort(BountyHunterRuntimeFixture fixture)
    { _fixture = fixture; _catalog = new Catalog(fixture.Snapshot.Skills); }
    public Vector2I GetBattleSelectedCoord() => State.battle_selected_coord;
    public BattleUnitState GetManualBattleUnit() => _fixture.Source;
    public BattleUnitState GetRuntimeBattleActiveUnit() => _fixture.Source;
    public BattleUnitState GetRuntimeBattleUnitAtCoord(Vector2I coord) => _fixture.Runtime.GetGridService().GetUnitAtCoord(_fixture.State, coord);
    public BattleUnitState GetRuntimeBattleUnitById(StringName id) => _fixture.State.GetUnit(id);
    public BattleState GetBattleState() => _fixture.State;
    public BattleGridService GetBattleGridService() => _fixture.Runtime.GetGridService();
    public ISkillCatalog GetSkillCatalog() => _catalog;
    public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindings() => _fixture.Snapshot.EquipmentAbilityBindings;
    public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() => _fixture.Snapshot.Items;
    public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() => _fixture.Snapshot.Skills;
    public PartyMemberState GetPartyMemberState(StringName id) => null;
    public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(StringName id, EquipmentState view) => null;
    public int GetBattleWorldStep() => 0;
    public BattleEquipmentSpellOptionSnapshot QueryEquipmentSpellOption(BattleUnitState unit, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects) => BattleEquipmentSpellOptionSnapshot.None;
    public IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot> QueryEquipmentRangedAugmentOptions(BattleUnitState unit,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattleUnitState anchor) => Array.Empty<BattleEquipmentRangedAugmentOptionSnapshot>();
    public bool CanSelectEquipmentRangedScatterAdditionalTarget(BattleUnitState source, BattleUnitState anchor,
        BattleUnitState candidate, IReadOnlyCollection<StringName> ids, int radius) => false;
    public BattlePreview PreviewBattleCommand(BattleCommand command) => _fixture.Runtime.PreviewCommand(command);
    public string GetBattleSkillCastBlockMessage(BattleUnitState unit, StringName skillId) => _fixture.Runtime.GetSkillCastBlockMessage(unit, skillId);
    public BattleRefreshMode IssueBattleCommand(BattleCommand command)
    { LastIssuedCommand = command; IssuedCommands++; using BattleEventBatch batch = _fixture.Runtime.IssueCommand(command); return BattleRefreshMode.Full; }
    public void RefreshBattleSelectionState() { }
    public void UpdateStatus(string message) { }
    public string FormatCoord(Vector2I coord) => coord.ToString();
    public bool IsBattleActive() => true;
    public StringName GetSelectedSkillId() => State.selected_skill_id;
    public void SetSelectedSkillId(StringName value) => State.selected_skill_id = value;
    public StringName GetSelectedSkillEntryId() => State.selected_skill_entry_id;
    public void SetSelectedSkillEntryId(StringName value) => State.selected_skill_entry_id = value;
    public StringName GetSelectedSkillVariantId() => State.selected_skill_variant_id;
    public void SetSelectedSkillVariantId(StringName value) => State.selected_skill_variant_id = value;
    public StringName GetSelectedEquipmentSpellModifierId() => State.selected_equipment_spell_modifier_id;
    public void SetSelectedEquipmentSpellModifierId(StringName value) => State.selected_equipment_spell_modifier_id = value;
    public StringName GetSelectedEquipmentRangedAugmentModifierId() => "";
    public void SetSelectedEquipmentRangedAugmentModifierId(StringName value) { }
    public BattleEquipmentRangedAugmentMode GetSelectedEquipmentRangedAugmentMode() => BattleEquipmentRangedAugmentMode.None;
    public void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode value) { }
    public StringName GetSelectedEquipmentRangedAugmentAnchorUnitId() => "";
    public void SetSelectedEquipmentRangedAugmentAnchorUnitId(StringName value) { }
    public IReadOnlyList<StringName> GetSelectedEquipmentRangedAugmentTargetUnitIds() => Array.Empty<StringName>();
    public void SetSelectedEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> values) { }
    public Vector2I GetQueuedSourceRetreatDirection() => State.queued_source_retreat_direction;
    public void SetQueuedSourceRetreatDirection(Vector2I value) => State.queued_source_retreat_direction = value;
    public Vector2I GetQueuedForcedMoveDestinationCoord() => State.queued_forced_move_destination_coord;
    public void SetQueuedForcedMoveDestinationCoord(Vector2I value) => State.queued_forced_move_destination_coord = value;
    public int GetSelectedWindupTier() => State.selected_windup_tier;
    public void SetSelectedWindupTier(int value) => State.selected_windup_tier = value;
    public GameRuntimeBattleSelectionStage GetSelectionStage() => State.selection_stage;
    public void SetSelectionStage(GameRuntimeBattleSelectionStage value) => State.selection_stage = value;
    public StringName GetLastManualUnitId() => State.last_manual_unit_id;
    public void SetLastManualUnitId(StringName value) => State.last_manual_unit_id = value;
    public IReadOnlyList<Vector2I> GetTargetCoords() => State.queued_target_coords;
    public void SetTargetCoords(IEnumerable<Vector2I> values) => State.SetTargetCoords(values);
    public IReadOnlyList<StringName> GetTargetUnitIds() => State.queued_target_unit_ids;
    public void SetTargetUnitIds(IEnumerable<StringName> values) => State.SetTargetUnitIds(values);
    public void SetBattleSelectedCoord(Vector2I value) => State.battle_selected_coord = value;
    public BattleHuntCaptureQuote GetSelectedHuntCaptureQuote() => State.selected_hunt_capture_quote;
    public void SetSelectedHuntCaptureQuote(BattleHuntCaptureQuote value) => State.selected_hunt_capture_quote = value;
    public StringName GetHuntCaptureOwnerId() => State.hunt_capture_owner_id;
    public void SetHuntCaptureOwnerId(StringName value) => State.hunt_capture_owner_id = value;
    public StringName GetHuntCaptureSkillEntryId() => State.hunt_capture_skill_entry_id;
    public void SetHuntCaptureSkillEntryId(StringName value) => State.hunt_capture_skill_entry_id = value;
    public StringName GetHuntCaptureVariantId() => State.hunt_capture_variant_id;
    public void SetHuntCaptureVariantId(StringName value) => State.hunt_capture_variant_id = value;
    public void ClearHuntCaptureSelection() => State.ClearHuntCaptureSelection();

    internal BattleSelectionCommandResult Select(GameRuntimeBattleSelection selection, string shortId)
    {
        var entries = new BattleSkillAvailabilityService(_fixture.Snapshot.Skills, _fixture.Snapshot.EquipmentAbilityBindings,
            _fixture.Snapshot.Items).BuildView(new BattleSkillAvailabilityQuery { User = _fixture.Source,
                IncludeKnownSkills = true, IncludeEquipmentSkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = 0, BattleState = _fixture.State }).SkillEntries;
        int slot = entries.ToList().FindIndex(entry => entry.EntryRef.SkillId == new StringName(shortId));
        return selection.SelectBattleSkillSlotTyped(slot);
    }

    private sealed class Catalog(IReadOnlyDictionary<StringName, SkillDefinition> definitions) : ISkillCatalog
    {
        public long GetRevision() => 1;
        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionsTyped() => definitions;
        public bool HasSkill(StringName id) => definitions.ContainsKey(id);
        public bool TryGetSkillDefinition(StringName id, out SkillDefinition value) => definitions.TryGetValue(id, out value);
        public SkillEffectiveCombatDefinition GetEffectiveCombatDefinition(StringName id, int level) => definitions.TryGetValue(id, out var value)
            ? SkillEffectiveCombatDefinition.BuildUncached(value, level) : SkillEffectiveCombatDefinition.BuildMissing(level);
        public CombatSkillResourceCosts GetEffectiveResourceCostValues(StringName id, int level) => GetEffectiveCombatDefinition(id, level).ResourceCosts;
        public int GetEffectiveAttackRollBonus(StringName id, int level) => GetEffectiveCombatDefinition(id, level).AttackRollBonus;
        public StringName GetEffectiveAreaPattern(StringName id, int level) => GetEffectiveCombatDefinition(id, level).AreaPattern;
        public int GetEffectiveAreaValue(StringName id, int level) => GetEffectiveCombatDefinition(id, level).AreaValue;
        public int GetEffectiveRangeValue(StringName id, int level) => GetEffectiveCombatDefinition(id, level).RangeValue;
        public int GetEffectiveMaxTargetCount(StringName id, int level) => GetEffectiveCombatDefinition(id, level).MaxTargetCount;
        public IReadOnlyList<CombatCastVariantDefinition> GetUnlockedCastVariantDefinitions(StringName id, int level) => GetEffectiveCombatDefinition(id, level).UnlockedCastVariants;
    }
}
