using System;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal void SettleTemporarySkillObservations(BattleUnitState caster, BattleEquipmentSpellCast cast, BattleState state = null)
    {
        if (cast?.CanProvideTemporaryObservation != true || _runtime == null) return;
        BattleState resolvedState = state ?? _runtime.GetState();
        cast.TemporarySkillObservations = BattleTemporarySkillObservationRules.Capture(resolvedState,
            _runtime.GetGridService(), caster, _runtime.GetSkillDefinitionTyped(cast.SkillId),
            cast.ObservationSkillLevel, _runtime.GetEquipmentAbilityBindingIndexTyped());
        BattleTemporarySkillObservationRules.Settle(resolvedState, cast, _runtime.GetEquipmentAbilityBindingIndexTyped());
    }

    private bool PreviewTemporarySkillPreparation(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (!context.IsPreview || !context.IsDetachedPreview || _runtime == null) return false;
        foreach (var active in CollectActiveBindings(context.SourceUnit))
        {
            if (active.Binding.BindingId != context.BindingId) continue;
            var entry = new BattleAvailableSkillEntry
            {
                EntryRef = new(context.SkillEntryId, context.SkillId, BattleSkillEntrySourceKind.EquipmentSkill,
                    active.Source.SourceEquipmentInstanceId, active.Source.EffectiveInstanceKey),
                EquipmentBindingId = context.BindingId, EquipmentGrantedActionId = context.GrantedActionId,
            };
            bool prepared = BattleTemporarySkillRules.TryPrepare(context.SourceUnit, entry,
                _runtime.GetEquipmentAbilityBindingIndexTyped(), context.BattleState?.timeline?.current_tu ?? 0, out var grant, context.BattleState);
            int recovered = 0;
            int healed = 0;
            foreach (var recovery in active.Binding.GetProfiles<EquipmentGrantedResourceRecoveryDefinition>())
                if (recovery.GrantedActionId == context.GrantedActionId)
                {
                    var unit = context.SourceUnit;
                    int mp = recovery.ResolveMpAmount(unit.attribute_snapshot?.GetValue("mp_max") ?? 0,
                        unit.GetCurrentMp(), unit.HasCombatResourceUnlocked("mp"));
                    int hp = recovery.ResolveHpAmount(unit.attribute_snapshot?.GetValue("hp_max") ?? 0, unit.GetCurrentHp());
                    recovered += mp;
                    healed += hp;
                    unit.SetCurrentMp(unit.GetCurrentMp() + mp);
                    unit.SetCurrentHp(unit.GetCurrentHp() + hp);
                }
            if (!prepared && recovered == 0 && healed == 0) return false;
            context.PreviewActionSink?.Invoke(new BattleEquipmentAbilityActionPreviewResult
            {
                BindingId = context.BindingId, ActionId = context.GrantedActionId,
                ActionKind = prepared ? new StringName("temporary_skill_grant") : new StringName("recover_resource"),
                TriggerSkillId = context.SkillId, TriggerProbabilityBasisPoints = 10000, Guaranteed = true,
                Applied = true, Supported = true, TemporarySkillGrant = grant, MpRecovery = recovered,
                HealingGrants = healed > 0
                    ? new[] { new BattleEquipmentHealingGrantPreview(context.SourceUnit.unit_id, healed, healed) }
                    : Array.Empty<BattleEquipmentHealingGrantPreview>(),
            });
            return true;
        }
        return false;
    }
}
