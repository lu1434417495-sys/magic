using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleHudAdapter
{
    internal static string SpatialSkillDisplayName(BattleUnitState unit, StringName skillId, string fallback)
    {
        if (unit == null) return fallback;
        foreach (var source in unit.EquipmentSpatialState.Sources)
            if (source.Profile.Kind == EquipmentSpatialProfileKind.ReactionBlink && source.Profile.ActivationSkillId == skillId)
            {
                bool enabled = unit.EquipmentSpatialState.ReactionEnabled.GetValueOrDefault(source.BudgetKey, true);
                int left = Math.Max(0, source.Profile.UsesPerBattle - unit.EquipmentSpatialState.Uses.GetValueOrDefault(source.BudgetKey));
                return $"自动闪步：{(enabled ? "开" : "关")}（{left}/{source.Profile.UsesPerBattle}）";
            }
        foreach (var source in unit.EquipmentSpellAbsorptionState.Sources)
            if (source.Profile.ReleaseSkillId == skillId && unit.EquipmentSpellAbsorptionState.Energy is { } energy)
                return $"{fallback}（{energy.Value}）";
        return fallback;
    }

    internal static IReadOnlyList<BattleHudStatusEffectSnapshot> BuildSpatialStatusSnapshots(BattleUnitState unit, BattleState state)
    {
        var result = new List<BattleHudStatusEffectSnapshot>();
        int now = state.timeline?.current_tu ?? 0;
        foreach (var entry in unit.EquipmentSpatialState.Permissions.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var permission = entry.Value;
            int remaining = Math.Max(0, permission.ExpiresAtTu - now);
            if (remaining <= 0) continue;
            string title = permission.Form ? "虚空化身" : "相位行走";
            string protection = permission.Form ? "免疫非魔法物理主直接伤害" : "非魔法物理主直接伤害减半";
            result.Add(new($"spatial::{entry.Key}", title, 1, remaining, false,
                $"{protection}；可穿过单位；剩余穿墙额度 {permission.WallEdgesRemaining}。剩余 {remaining} TU。"));
        }
        if (unit.EquipmentSpatialState.SpellEmpowermentExpiresAtTu > now)
        {
            int left = unit.EquipmentSpatialState.SpellEmpowermentExpiresAtTu - now;
            result.Add(new("teleport_spell_empowerment", "传送施法强化", 1, left, false,
                $"下一次正常伤害法术伤害 +{unit.EquipmentSpatialState.SpellEmpowermentPercent}%；剩余 {left} TU。"));
        }
        if (unit.EquipmentSpellAbsorptionState.Preparation is { } preparation && preparation.ExpiresAtTu > now)
            result.Add(new("prepared_spell_absorption", "吞法封印", 1, preparation.ExpiresAtTu - now, false,
                "拦截下一次合格单体法术的主直接伤害，先于护盾结算。"));
        if (unit.EquipmentSpellAbsorptionState.Energy is { } energy && energy.ExpiresAtTu > now)
            result.Add(new("stored_spell_energy", $"吞法储能 {energy.Value}", 1, energy.ExpiresAtTu - now, false,
                $"虚空释能：{energy.Value} 点力场伤害，敏捷豁免成功减半；剩余 {energy.ExpiresAtTu - now} TU。"));
        foreach (var aura in unit.EquipmentSpatialState.AuraGrants.Values.Where(x => x.ExpiresAtTu > now))
            result.Add(new($"teleport_shelter::{aura.SourceKey}", "界路回声", 1, aura.ExpiresAtTu - now, false, "力场伤害减半。"));
        return result;
    }
}
