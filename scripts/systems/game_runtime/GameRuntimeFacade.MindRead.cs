using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly record struct EquipmentWorldMindReadResult(bool Available, string Message);

public sealed partial class GameRuntimeFacade
{
    EquipmentWorldMindReadResult IGameRuntimeSettlementStatePort.ReadNpcMind(
        StringName memberId, string facilityTemplateId, string npcTemplateId, bool commit)
    {
        FacilityNpcDefinition npc = GetGenerationDefinition()?.EffectiveFacilityLibrary
            .FirstOrDefault(value => value.TemplateId == facilityTemplateId)?.BoundServiceNpcs
            .FirstOrDefault(value => value.TemplateId == npcTemplateId);
        if (npc?.MindReadFacts?.HasFacts != true || npc.MindReadWillpower <= 0)
            return new(false, "目标没有可读取的已授权事实。");
        var catalog = GetContentCatalogTyped();
        if (_party_state == null || _character_management == null || catalog == null)
            return new(false, "当前无法读心。");
        var bindings = catalog.GetEquipmentAbilityBindingDefinitionsTyped();
        PartyState party = _character_management.GetPartyState();
        var members = (memberId != "" ? new[] { memberId } : Array.Empty<StringName>()).Concat(party.active_member_ids).Distinct();
        foreach (var id in members)
        {
            PartyMemberState member = party.GetMemberState(id);
            if (member == null || member.current_hp <= 0 || !party.active_member_ids.Contains(id))
                continue;
            var reader = new BattleUnitState { unit_id = id, CharacterLevel = member.progression?.character_level ?? 0, attribute_snapshot = GetMemberAttributeSnapshot(id) };
            reader.SetEquipmentView(member.equipment_state);
            _character_management.BuildEffectiveTraitProjectionForEquipmentView(id, member.equipment_state).ApplyTo(reader);
            var projection = BattleEquipmentAbilityProjectionService.ProjectPlayerPersistent(reader, bindings,
                catalog.GetTraitDefsTyped(), catalog.GetItemDefsTyped(), catalog.GetGearSetDefinitionsTyped());
            foreach (var sourceState in projection.Sources)
            {
                var source = new BattleEquipmentAbilitySourceReadView(sourceState);
                foreach (var bindingId in sourceState.AbilityIds)
                {
                    if (!bindings.TryGetValue(bindingId, out var binding)) continue;
                    foreach (var profile in binding.GetProfiles<EquipmentMindReadProfileDefinition>())
                    {
                        var grant = binding.GrantedActions.FirstOrDefault(value => value.SkillId == profile.ActivationSkillId);
                        if (grant == null || !EquipmentAbilityUsageRuntime.IsAvailableForGrant(reader, source, binding,
                            grant, GetWorldStep(), null, bindings, catalog.GetItemDefsTyped(), out _)) continue;
                        if (!commit) return new(true, "消耗一次装备读心次数");
                        var target = new BattleUnitState { unit_id = npcTemplateId, attribute_snapshot = new AttributeSnapshot() };
                        target.attribute_snapshot.SetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower), npc.MindReadWillpower);
                        target.attribute_snapshot.SetValue(AttributeService.WILLPOWER_MODIFIER, AttributeSnapshot.CalculateScoreModifier(npc.MindReadWillpower));
                        target.ReplaceSaveBonusesTyped(new Dictionary<StringName, int> { ["willpower"] = npc.MindReadSaveBonus });
                        target.MindReadFacts = npc.MindReadFacts;
                        if (!EquipmentMindReadRules.TryReadWorld(reader, target, profile, grant,
                            source.SourceEquipmentInstanceId, GetWorldStep(), out string message)) continue;
                        // The outer settlement transaction owns persistence and rollback of this instance ledger.
                        member.equipment_state = reader.GetEquipmentView().DuplicateState();
                        return new(true, $"{GetMemberDisplayName(id)}：{message}");
                    }
                }
            }
        }
        return new(false, "没有可用的读心装备，或今日次数已耗尽。");
    }
}
