using System;
using System.Collections.Generic;
using Godot;

// Keeps a skill entry's frozen level distinct from other entries for the same skill.
internal sealed class BattleAiSelectedSkillScoreContext : IBattleAiScoreContext
{
    private readonly IBattleAiScoreContext _source;
    private readonly BattleUnitState _actor;
    internal BattleAiSelectedSkillScoreContext(IBattleAiScoreContext source, StringName entryId)
    {
        _source = source;
        SkillEntryId = entryId;
        _actor = source?.unit_state;
        if (_actor != null && entryId != "")
        {
            var view = new BattleSkillAvailabilityService(source.skill_catalog, source.skill_definitions,
                source.equipment_ability_bindings, source.item_definitions).BuildView(new BattleSkillAvailabilityQuery
                {
                    User = _actor, BattleState = source.state, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.AiScoring,
                    WorldStep = source.state?.GetEnvironmentSnapshot()?.WorldStep ?? -1,
                });
            if (view.TryResolveSkillEntry(entryId, out var entry))
            {
                SkillLevel = entry.SkillLevel;
                SkillId = entry.EntryRef.SkillId;
                if (entry.EntryRef.SourceKind is BattleSkillEntrySourceKind.TemporaryStudy or BattleSkillEntrySourceKind.EquipmentSkill)
                {
                    bool wasLearned = _actor.KnowsActiveSkill(entry.EntryRef.SkillId)
                        || _actor.GetKnownSkillLevelTyped(entry.EntryRef.SkillId, 0) > 0;
                    _actor = _actor.DuplicateForPreview();
                    _actor.ProfessionStartupDiscountEligible = false;
                    _actor.SetKnownSkillLevelTyped(entry.EntryRef.SkillId, entry.SkillLevel);
                    _actor.CurrentSkillProgressionEligibility = entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy
                        || !wasLearned ? SkillProgressionEligibility.Ineligible : SkillProgressionEligibility.Eligible;
                }
            }
        }
    }
    internal StringName SkillEntryId { get; }
    internal StringName SkillId { get; }
    internal int? SkillLevel { get; }
    public BattleState state => _source?.state;
    public BattleUnitState unit_state => _actor;
    public BattleGridService grid_service => _source?.grid_service;
    public StringName basic_attack_skill_id => _source?.basic_attack_skill_id ?? "";
    public IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions => _source?.skill_definitions;
    public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipment_ability_bindings => _source?.equipment_ability_bindings;
    public IReadOnlyDictionary<StringName, ItemDefinition> item_definitions => _source?.item_definitions;
    public IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrier_profile_definitions => _source?.barrier_profile_definitions;
    public ISkillCatalog skill_catalog => _source?.skill_catalog;
    public BattleEquipmentSpellCast equipment_spell_cast => _source?.equipment_spell_cast;
    public Func<BattleUnitState, SkillDefinition, BattleSkillCastBlockReasonKind> skill_cast_block_reason_callback => _source?.skill_cast_block_reason_callback;
    public Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> projected_skill_target_allowed_callback => _source?.projected_skill_target_allowed_callback;
}
