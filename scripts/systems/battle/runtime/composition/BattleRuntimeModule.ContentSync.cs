using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GBattleUnitArray = System.Collections.Generic.List<BattleUnitState>;
using GDictionary = Godot.Collections.Dictionary;
using GStringArray = Godot.Collections.Array<string>;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

// Partial slice of BattleRuntimeModule — skill/enemy/item/special-profile content catalog sync + typed getters.
// Pure physical split: same class, no behavior change. See BattleRuntimeModule.cs.
public sealed partial class BattleRuntimeModule
{

    internal IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndexTyped() =>
        _skillDefinitionIndex;

    internal SkillDefinition GetSkillDefinitionTyped(StringName skillId)
    {
        return !IsEmpty(skillId)
            && _skillDefinitionIndex != null
            && _skillDefinitionIndex.TryGetValue(
                skillId,
                out SkillDefinition skillDefinition
            )
            ? skillDefinition
            : null;
    }

    internal void SyncContentCatalogsTyped(
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = null,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions = null
    )
    {
        BeginContentCatalogRebind();
        IReadOnlyDictionary<StringName, SkillDefinition> catalogSkillDefinitions =
            _skillCatalog?.GetSkillDefinitionsTyped();
        IReadOnlyDictionary<StringName, SkillDefinition> resolvedSkillDefinitions =
            skillDefinitions
            ?? catalogSkillDefinitions;
        ApplySkillDefinitionsTyped(resolvedSkillDefinitions);
        ApplyItemDefinitionsTyped(itemDefinitions);
        ApplyTraitDefsTyped(traitDefs);
        ApplyEquipmentAbilityBindingsTyped(equipmentAbilityBindings);
        ApplyBarrierProfileDefinitionsTyped(barrierProfileDefinitions);
        CompleteContentCatalogRebind();
    }

    internal IReadOnlyDictionary<StringName, EnemyTemplateDefinition> GetEnemyTemplateIndexTyped() =>
        _enemyTemplateIndex;

    internal IBattleSpecialProfileView GetSpecialProfileView() =>
        _special_profile_view ?? BattleSpecialProfileRuntimeView.Empty;

    internal EnemyTemplateDefinition GetEnemyTemplateTyped(StringName templateId)
    {
        if (IsEmpty(templateId))
        {
            return null;
        }
        return _enemyTemplateIndex.TryGetValue(templateId, out EnemyTemplateDefinition template)
            ? template
            : null;
    }

    internal void ReplaceEnemyTemplatesTyped(
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates
    )
    {
        BeginContentCatalogRebind();
        ApplyEnemyTemplatesTyped(enemyTemplates);
        CompleteContentCatalogRebind();
    }

    private void ApplySkillDefinitionsTyped(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        _skillDefinitionIndex.Clear();
        if (skillDefinitions == null || skillDefinitions.Count == 0)
        {
            return;
        }
        foreach ((StringName skillId, SkillDefinition skillDefinition) in skillDefinitions)
        {
            if (skillId == "" || skillDefinition == null || skillDefinition.SkillId == "")
            {
                continue;
            }
            _skillDefinitionIndex[skillDefinition.SkillId] = skillDefinition;
        }
    }

    private void ApplyEnemyTemplatesTyped(
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates
    )
    {
        _enemyTemplateIndex.Clear();
        if (enemyTemplates == null || enemyTemplates.Count == 0)
        {
            return;
        }
        foreach ((StringName templateId, EnemyTemplateDefinition template) in enemyTemplates)
        {
            if (templateId == "" || template == null || template.TemplateId == "")
            {
                continue;
            }
            _enemyTemplateIndex[template.TemplateId] = template;
        }
    }

    private void ApplyEnemyAiBrainsTyped(
        IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> enemyAiBrains
    )
    {
        _enemyAiBrainIndex.Clear();
        if (enemyAiBrains == null || enemyAiBrains.Count == 0)
        {
            return;
        }
        foreach ((StringName brainId, EnemyAiBrainDefinition brain) in enemyAiBrains)
        {
            if (brainId == "" || brain == null || brain.BrainId == "")
            {
                continue;
            }
            _enemyAiBrainIndex[brain.BrainId] = brain;
        }
    }

    internal void ReplaceEnemyAiBrainsTyped(
        IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> enemyAiBrains
    )
    {
        BeginContentCatalogRebind();
        ApplyEnemyAiBrainsTyped(enemyAiBrains);
        _ai_service.Setup(_enemyAiBrainIndex, _damage_resolver);
        CompleteContentCatalogRebind();
    }

    private void BeginContentCatalogRebind()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ClearAiDecisionBindingsAndPlans();
    }

    private void ClearAiDecisionBindingsAndPlans()
    {
        Exception accumulatedFailure = null;
        RunTeardownStep(ref accumulatedFailure, _runtime_services.ClearRuntimeBindings);
        RunTeardownStep(ref accumulatedFailure, _runtime_services.ClearCatalogBindings);
        RunTeardownStep(ref accumulatedFailure, _aiDecisionBindingService.ClearAiActionPlans);
        if (accumulatedFailure != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(accumulatedFailure).Throw();
        }
    }

    private void CompleteContentCatalogRebind()
    {
        if (_state == null)
        {
            return;
        }
        try
        {
            _aiDecisionBindingService._build_ai_action_plans();
        }
        catch
        {
            Exception cleanupFailure = null;
            RunTeardownStep(ref cleanupFailure, ClearAiDecisionBindingsAndPlans);
            throw;
        }
    }

    private void ClearContentCatalogBorrowers()
    {
        _characterGateway = null;
        _skillCatalog = null;
        _skillDefinitionIndex.Clear();
        _traitDefIndex.Clear();
        _barrierProfileIndex.Clear();
        _activeEquipmentBindingIndex = BattleEquipmentAbilityRuntimeService.ActiveBindingIndex.Empty;
        _itemDefIndex.Clear();
        _enemyTemplateIndex.Clear();
        _enemyAiBrainIndex.Clear();
        _special_profile_view = BattleSpecialProfileRuntimeView.Empty;
        _special_profile_gate = null;
        _encounter_builder = null;
        _equipment_drop_service = null;
        _equipment_instance_id_allocator = null;
    }

    internal bool HasContentCatalogBorrowers =>
        _characterGateway != null
        || _skillCatalog != null
        || _skillDefinitionIndex.Count != 0
        || _traitDefIndex.Count != 0
        || _barrierProfileIndex.Count != 0
        || _equipmentAbilityBindingIndex.Count != 0
        || _itemDefIndex.Count != 0
        || _enemyTemplateIndex.Count != 0
        || _enemyAiBrainIndex.Count != 0
        || !ReferenceEquals(_special_profile_view, BattleSpecialProfileRuntimeView.Empty)
        || _special_profile_gate != null
        || _encounter_builder != null
        || _equipment_drop_service != null
        || _equipment_instance_id_allocator != null;

    private void ApplyItemDefinitionsTyped(
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        _itemDefIndex.Clear();
        if (itemDefinitions == null || itemDefinitions.Count == 0)
        {
            return;
        }
        foreach (
            (StringName itemId, ItemDefinition itemDefinition) in itemDefinitions
        )
        {
            if (itemId == "" || itemDefinition == null || itemDefinition.ItemId == "")
            {
                continue;
            }
            _itemDefIndex[itemDefinition.ItemId] = itemDefinition;
        }
    }

    private void ApplyTraitDefsTyped(IReadOnlyDictionary<StringName, TraitDefinition> traitDefs)
    {
        _traitDefIndex.Clear();
        if (traitDefs == null || traitDefs.Count == 0)
        {
            return;
        }
        foreach ((StringName traitId, TraitDefinition traitDef) in traitDefs)
        {
            if (traitId == "" || traitDef == null || traitDef.TraitId == "")
            {
                continue;
            }
            _traitDefIndex[traitDef.TraitId] = traitDef;
        }
    }

    private void ApplyBarrierProfileDefinitionsTyped(
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> profileDefinitions
    )
    {
        _barrierProfileIndex.Clear();
        if (profileDefinitions == null || profileDefinitions.Count == 0)
        {
            return;
        }
        foreach (
            (StringName profileId, BarrierProfileDefinition profileDefinition) in profileDefinitions
        )
        {
            if (
                profileId == ""
                || profileDefinition == null
                || profileDefinition.ProfileId == ""
            )
            {
                continue;
            }
            _barrierProfileIndex[profileDefinition.ProfileId] = profileDefinition;
        }
    }

    private void ApplyEquipmentAbilityBindingsTyped(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        _activeEquipmentBindingIndex = bindings?.Count > 0
            ? new BattleEquipmentAbilityRuntimeService.ActiveBindingIndex(bindings)
            : BattleEquipmentAbilityRuntimeService.ActiveBindingIndex.Empty;
    }

    internal void ReplaceEquipmentAbilityBindingsTyped(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        BeginContentCatalogRebind();
        ApplyEquipmentAbilityBindingsTyped(bindings);
        CompleteContentCatalogRebind();
    }

    internal EnemyAiBrainDefinition GetEnemyAiBrainTyped(StringName brainId)
    {
        if (IsEmpty(brainId))
        {
            return null;
        }
        return _enemyAiBrainIndex.TryGetValue(brainId, out EnemyAiBrainDefinition brain)
            ? brain
            : null;
    }

    internal IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> GetEnemyAiBrainIndexTyped() =>
        _enemyAiBrainIndex;

    internal IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefIndexTyped() =>
        _itemDefIndex;

    internal IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefIndexTyped() => _traitDefIndex;

    internal IReadOnlyDictionary<StringName, BarrierProfileDefinition> GetBarrierProfileIndexTyped() =>
        _barrierProfileIndex;

    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindingIndexTyped() =>
        _equipmentAbilityBindingIndex;

    internal BattleEquipmentAbilityRuntimeService.ActiveBindingIndex GetActiveEquipmentBindingIndexTyped() =>
        _activeEquipmentBindingIndex;

    internal void _append_special_profile_gate_block(
        BattleEventBatch batch,
        BattleSpecialProfileGateResult gate_result
    )
    {
        if (batch == null)
            return;
        string message = "该禁咒配置未通过校验，暂时无法施放。";
        if (gate_result != null && !string.IsNullOrEmpty(gate_result.PlayerMessage))
            message = gate_result.PlayerMessage;
        if (string.IsNullOrEmpty(message))
            message = "该禁咒配置未通过校验，暂时无法施放。";
        batch.AddLogLine(message);
    }

    internal Dictionary<StringName, ItemDefinition> BuildItemDefIndexSnapshotTyped()
    {
        return new Dictionary<StringName, ItemDefinition>(_itemDefIndex);
    }

    internal Dictionary<StringName, TraitDefinition> BuildTraitDefIndexSnapshotTyped()
    {
        return new Dictionary<StringName, TraitDefinition>(_traitDefIndex);
    }

    internal Dictionary<StringName, EquipmentAbilityBindingDefinition> BuildEquipmentAbilityBindingIndexSnapshotTyped()
    {
        return new Dictionary<StringName, EquipmentAbilityBindingDefinition>(
            _equipmentAbilityBindingIndex
        );
    }

    internal int GetMinBattleSurfaceHeight() => MIN_BATTLE_SURFACE_HEIGHT;

    internal Dictionary<StringName, BattleRatingMemberStats> GetBattleRatingStatsTyped() =>
        _battleRatingStatsByMemberId;

    internal GDictionary get_battle_rating_stats()
    {
        return BattleRatingProjection.ProjectStatsMap(_battleRatingStatsByMemberId);
    }

    internal BattleRatingSystem GetBattleRatingSystem() => _battle_rating_system;

    internal List<PendingCharacterReward> GetPendingPostBattleCharacterRewards() =>
        _pendingPostBattleCharacterRewards;

    internal int GetDoomSentenceRefundCalamityTotal()
    {
        AssertRuntimeAvailable();
        return _loot_resolver?.GetDoomSentenceRefundCalamityTotal() ?? 0;
    }
}
