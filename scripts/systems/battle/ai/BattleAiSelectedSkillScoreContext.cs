using System;
using System.Collections.Generic;
using Godot;

// Keeps a skill entry's frozen level distinct from other entries for the same skill.
internal sealed class BattleAiSelectedSkillScoreContext : IBattleAiScoreContext
{
    private readonly IBattleAiScoreContext _source;
    private readonly BattleUnitState _actor;
    private readonly bool _actorCloned;
    private BattleAiSkillAvailabilityCache _detachedActorAvailabilityCache;

    internal BattleAiSelectedSkillScoreContext(IBattleAiScoreContext source, StringName entryId)
    {
        _source = source;
        SkillEntryId = entryId;
        _actor = source?.unit_state;
        if (_actor != null && entryId != "")
        {
            BattleSkillAvailabilityView view = source.GetSkillAvailabilityView(
                BattleAiSanitizedBridge.BuildSkillAvailabilityQuery(
                    source.SanitizedView,
                    _actor,
                    BattleSkillAvailabilityConsumer.AiScoring,
                    includeKnownSkills: true,
                    includeEquipmentSkills: true,
                    includeScopedAutoCast: false
                )
            );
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
                    _actorCloned = true;
                }
            }
        }
    }
    internal IBattleAiScoreContext SourceContext => _source;
    internal StringName SkillEntryId { get; }
    internal StringName SkillId { get; }
    internal int? SkillLevel { get; }
    SanitizedBattleView IBattleAiScoreContext.SanitizedView => _source?.SanitizedView ?? default;
    internal SanitizedBattleView SanitizedView => _source?.SanitizedView ?? default;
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

    public BattleSkillAvailabilityView GetSkillAvailabilityView(
        BattleSkillAvailabilityQuery query
    )
    {
        if (query == null)
        {
            return new BattleSkillAvailabilityView(Array.Empty<BattleAvailableSkillEntry>());
        }
        if (_actorCloned && ReferenceEquals(query.User, _actor))
        {
            _detachedActorAvailabilityCache ??= new BattleAiSkillAvailabilityCache();
            var key = new BattleAiSkillAvailabilityCacheKey(query);
            return _detachedActorAvailabilityCache.GetOrBuild(
                key,
                query,
                skill_catalog,
                skill_definitions,
                equipment_ability_bindings,
                item_definitions
            );
        }
        if (_source != null)
        {
            return _source.GetSkillAvailabilityView(query);
        }
        return new BattleSkillAvailabilityService(
            skill_catalog,
            skill_definitions,
            equipment_ability_bindings,
            item_definitions
        ).BuildView(query);
    }
}
