using System;
using System.Linq;
using Godot;

internal static class EquipmentMindReadRules
{
    internal static EquipmentMindReadProfileDefinition FindProfile(
        EquipmentAbilityBindingDefinition binding, StringName skillId) =>
        binding?.GetProfiles<EquipmentMindReadProfileDefinition>().FirstOrDefault(profile => profile.ActivationSkillId == skillId);

    internal static CombatEffectDefinition CreateSaveEffect(EquipmentMindReadProfileDefinition profile) =>
        BattleRuntimeEffectDefinitions.Create("status", saveAbility: "willpower", saveTag: "mind_read",
            saveDcMode: "caster_spell", saveDcSourceAbility: profile.SaveDcSourceAbility,
            saveDcBonus: profile.SaveDcBonus);

    internal static bool HasReadableFacts(BattleUnitState target) =>
        target?.IsAlive() == true && target.MindReadFacts?.HasFacts == true;

    internal static bool TryReadWorld(BattleUnitState reader, BattleUnitState target,
        EquipmentMindReadProfileDefinition profile, EquipmentGrantedActionDefinition grant,
        StringName instanceId, int worldStep, out string message, BattleSaveContext saveContext = default)
    {
        message = "目标没有可读取的已授权事实。";
        if (reader == null || target?.MindReadFacts?.HasFacts != true || profile == null || grant == null)
            return false;
        if (!EquipmentAbilityUsageRuntime.TryCommitPeriodUse(reader, instanceId,
            EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(grant), grant.UsagePeriodKind,
            grant.MaxUsesPerPeriod, worldStep))
        { message = "今日读心次数已耗尽。"; return false; }
        BattleSaveResult save = BattleSaveResolver.ResolveSaveResult(reader, target, CreateSaveEffect(profile), saveContext);
        message = ResolveMessage(target.MindReadFacts, save.Success);
        return true;
    }

    internal static string ResolveMessage(AuthoredMindReadFactsDefinition facts, bool saved) =>
        saved ? "目标抵抗了读心。" : facts?.HasFacts == true ? facts.FormatForReader() : "目标没有可读取的已授权事实。";
}
