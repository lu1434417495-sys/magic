using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    internal BattlePreview PreviewDetachedCommand(BattleState detachedState, BattleCommand command)
    {
        if (detachedState == null || ReferenceEquals(detachedState, _state))
            throw new ArgumentException("A detached battle state is required.", nameof(detachedState));
        var previous = _state;
        try { _state = detachedState; return PreviewCommand(command); }
        finally { _state = previous; }
    }

    internal string GetBattleSkillEntryCastBlockMessage(BattleUnitState unit, BattleAvailableSkillEntry entry)
    {
        if (unit == null || entry?.SkillDefinition == null) return "技能入口无效。";
        if (!entry.IsSelectable) return BattleSkillAvailabilityService.GetSkillEntryDisabledMessage(entry.DisabledReason, entry);
        if (entry.IsTemporaryPreparation) return "";
        var detached = unit.DuplicateForPreview();
        detached.ProfessionStartupDiscountEligible = entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill;
        detached.SetKnownSkillLevelTyped(entry.EntryRef.SkillId, entry.SkillLevel);
        var cast = CaptureHudEquipmentSpellCast(detached, entry.SkillDefinition, null, entry);
        var prepared = BattlePreparedSpellRules.Query(_state, detached, cast, cast.NormalMpCost(cast.PreparedBaseMpCost));
        if (prepared.Available) cast.PreparedModifierId = prepared.ModifierId;
        detached.EquipmentSpellCast = cast;
        return _get_skill_command_block_reason(detached, entry.SkillDefinition, null);
    }

    internal BattleEquipmentSpellCast CaptureHudEquipmentSpellCast(BattleUnitState unit, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects, BattleAvailableSkillEntry entry = null)
    {
        var cast = BattleEquipmentSpellRules.Capture(
            _equipment_ability_runtime_service, unit, skill, effects, _state?.timeline?.current_tu ?? 0);
        cast.IsEquipmentTriggered = entry?.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill;
        if (cast.IsEquipmentTriggered) cast.IsSpell = false;
        cast.PreparedBaseMpCost = skill?.CombatProfile == null ? 0 : BattleTargetSlotCostRules.Resolve(
            skill.CombatProfile, entry?.SkillLevel ?? unit?.GetKnownSkillLevelTyped(skill.SkillId) ?? 0, 1).MpCost;
        return cast;
    }

    internal bool ApplyTemporarySkillPreparation(BattleUnitState unit, BattleAvailableSkillEntry entry, BattleEventBatch batch)
    {
        bool changed = BattleTemporarySkillRules.TryPrepare(unit, entry, _equipmentAbilityBindingIndex,
            _state?.timeline?.current_tu ?? 0, out var grant, _state, GetBattleWorldStep());
        if (changed)
        {
            string name = GetSkillDefinitionTyped(grant.SkillId)?.DisplayName ?? grant.SkillId.ToString();
            int remainingTu = grant.ExpiresAtTu - (_state?.timeline?.current_tu ?? 0);
            batch?.AddLogLine($"{unit.display_name} {grant.OriginLabel}了 {name}（等级 {grant.SkillLevel}），可施放 {grant.RemainingUses} 次，{remainingTu} TU 内有效。");
        }
        if (_equipmentAbilityBindingIndex.TryGetValue(entry.EquipmentBindingId, out var binding))
            foreach (var recovery in binding.GetProfiles<EquipmentGrantedResourceRecoveryDefinition>())
                if (recovery.GrantedActionId == entry.EquipmentGrantedActionId)
                {
                    int mp = recovery.ResolveMpAmount(unit.attribute_snapshot?.GetValue("mp_max") ?? 0,
                        unit.GetCurrentMp(), unit.HasCombatResourceUnlocked("mp"));
                    int hp = recovery.ResolveHpAmount(unit.attribute_snapshot?.GetValue("hp_max") ?? 0, unit.GetCurrentHp());
                    if (mp > 0)
                    {
                        unit.SetCurrentMp(unit.GetCurrentMp() + mp);
                        batch?.AddLogLine($"{unit.display_name} 恢复 {mp} 法力。");
                    }
                    if (hp > 0)
                    {
                        unit.SetCurrentHp(unit.GetCurrentHp() + hp);
                        batch?.AddLogLine($"{unit.display_name} 恢复 {hp} 生命。");
                    }
                    if (mp > 0 || hp > 0) { changed = true; batch?.AddChangedUnitId(unit.unit_id); }
                }
        return changed;
    }

    private void ReconcileTemporarySkills()
    {
        if (_state == null) return;
        foreach (var unit in _state.Units())
            BattleTemporarySkillRules.Reconcile(unit, _equipmentAbilityBindingIndex, _state.timeline?.current_tu ?? 0);
    }
}
