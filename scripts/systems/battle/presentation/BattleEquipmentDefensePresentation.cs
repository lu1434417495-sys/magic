using System;
using System.Collections.Generic;
using System.Linq;

internal static class BattleEquipmentDefensePresentation
{
    internal static string BuildSummary(BattleState state, BattleUnitState unit)
    {
        List<string> parts = CollectDetailParts(state, unit);
        return string.Join(" · ", parts);
    }

    internal static string BuildDetailSummary(BattleState state, BattleUnitState unit)
    {
        List<string> parts = CollectDetailParts(state, unit);
        return string.Join("\n", parts);
    }

    internal static string BuildShortSummary(BattleState state, BattleUnitState unit)
    {
        if (unit == null) return "";
        var defense = unit.EquipmentDefenseState;
        var tags = new List<string>();
        int now = state?.timeline?.current_tu ?? 0;
        if (defense.Sources.Any(s => s.Profile is EquipmentStationaryDefenseDefinition))
            tags.Add(defense.Stationary ? "固守生效" : "固守未生效");
        var groups = new HashSet<string>(StringComparer.Ordinal);
        var movementGroups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in BattleEquipmentDefenseRules.ActiveTimedGrants(unit, now)
            .OrderByDescending(g => g.MovementCapacityBonus).ThenByDescending(g => g.ExpiresAtTu))
        {
            var benefits = new List<string>();
            if (grant.MovementCapacityBonus > 0 && movementGroups.Add(grant.GroupKey))
                benefits.Add($"移动+{grant.MovementCapacityBonus}");
            if (grant.StatusImmunityIds.Count > 0)
                benefits.Add("免控");
            if (grant.OpportunityAttackImmunity)
                benefits.Add("免借机");
            if (benefits.Count > 0)
                tags.Add($"{string.Join("/", benefits)}({grant.ExpiresAtTu - now}TU)");
        }
        foreach (var source in defense.Sources)
        {
            if (source.Profile is EquipmentPreparedGuardDefenseDefinition guard)
            {
                if (guard.OpportunityGroupId != "" && groups.Add(guard.OpportunityGroupId.ToString()))
                    tags.Add(defense.SpentOpportunityGroups.Contains(guard.OpportunityGroupId.ToString())
                        ? "防守机会已用" : "防守机会可用");
                int remaining = defense.CooldownUntilTu.GetValueOrDefault(BattleEquipmentDefenseRules.CooldownKey(source)) - now;
                if (remaining > 0) tags.Add($"防守冷却 {remaining}TU");
            }
            if (defense.FormExpiresAtTu.TryGetValue(source.Key, out int expiry) && expiry > now)
            {
                tags.Add($"堡垒形态 {expiry - now}TU");
                if (source.Profile is EquipmentFortressFormDefenseDefinition form
                    && form.AllyReductionBasisPoints > 0 && form.MaxAllies > 0)
                {
                    tags.Add(BuildShortGuardTag(state, unit, "堡垒保护", form.AuraRadius));
                }
            }
            if (defense.Preparations.TryGetValue(source.Key, out var preparation))
            {
                string target = state?.GetUnit(preparation.TargetUnitId)?.display_name ?? "友方";
                tags.Add(source.Profile switch
                {
                    EquipmentCoverInterceptionDefenseDefinition => $"掩护:{target}",
                    EquipmentDamageRedirectDefenseDefinition => $"牺牲:{target}",
                    EquipmentPreparedGuardDefenseDefinition p when p.MeleeOnly => "举盾就绪",
                    _ => "坚守就绪",
                });
                if (source.Profile is EquipmentPreparedGuardDefenseDefinition preparedGuard
                    && preparedGuard.AllyReductionBasisPoints > 0 && preparedGuard.MaxAllies > 0)
                {
                    tags.Add(BuildShortGuardTag(state, unit, "坚守保护", preparedGuard.AllyRadius));
                }
            }
            if (source.Profile is EquipmentLowHpRecoveryDefenseDefinition recovery
                && EquipmentAbilityUsagePeriodKinds.TryParse(recovery.UsagePeriodKind, out var period))
            {
                bool available = EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(unit, source.SourceEquipmentInstanceId,
                    recovery.UsageKey, period, recovery.MaxUsesPerPeriod,
                    state?.GetEnvironmentSnapshot().WorldStep ?? -1, state);
                tags.Add(available ? "低血恢复可用" : "低血恢复已用");
            }
        }
        return string.Join(" · ", tags);
    }

    private static List<string> CollectDetailParts(BattleState state, BattleUnitState unit)
    {
        var parts = new List<string>();
        if (unit == null) return parts;
        var defense = unit.EquipmentDefenseState;
        int now = state?.timeline?.current_tu ?? 0;
        if (defense.Sources.Any(s => s.Profile is EquipmentStationaryDefenseDefinition))
            parts.Add(defense.Stationary ? "固守已生效" : defense.NormalActivationSequence > 0 && defense.StationaryBreakReason == "position_changed"
                ? "固守未生效：本次已移动" : "固守未生效：需完成一次不移动的行动");
        var groups = new HashSet<string>(StringComparer.Ordinal);
        var movementGroups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in BattleEquipmentDefenseRules.ActiveTimedGrants(unit, now)
            .OrderByDescending(g => g.MovementCapacityBonus).ThenByDescending(g => g.ExpiresAtTu))
        {
            var benefits = new List<string>();
            if (grant.MovementCapacityBonus > 0 && movementGroups.Add(grant.GroupKey)) benefits.Add($"移动容量+{grant.MovementCapacityBonus}（同组取最高）");
            if (grant.StatusImmunityIds.Count > 0) benefits.Add("控制免疫：" + string.Join("、", grant.StatusImmunityIds.Select(BattleStatusSemanticTable.GetDisplayLabel)));
            if (grant.OpportunityAttackImmunity) benefits.Add("借机攻击免疫");
            if (benefits.Count > 0) parts.Add(string.Join("，", benefits) + $"（{grant.ExpiresAtTu - now} TU）");
        }
        foreach (var source in defense.Sources)
        {
            if (source.Profile is EquipmentPreparedGuardDefenseDefinition guard)
            {
                if (guard.OpportunityGroupId != "" && groups.Add(guard.OpportunityGroupId.ToString()))
                    parts.Add(defense.SpentOpportunityGroups.Contains(guard.OpportunityGroupId.ToString())
                        ? "本次防守机会已用" : "本次防守机会可用");
                int remaining = defense.CooldownUntilTu.GetValueOrDefault(BattleEquipmentDefenseRules.CooldownKey(source)) - now;
                if (remaining > 0) parts.Add($"防守冷却 {remaining} TU");
            }
            if (defense.FormExpiresAtTu.TryGetValue(source.Key, out int expiry) && expiry > now)
            {
                parts.Add($"堡垒形态 {expiry - now} TU");
                if (source.Profile is EquipmentFortressFormDefenseDefinition form
                    && form.AllyReductionBasisPoints > 0 && form.MaxAllies > 0)
                {
                    parts.Add(BuildGuardHint(state, unit, "堡垒自动保护", form.FrontOnly,
                        form.AuraRadius, form.MaxAllies));
                }
            }
            if (defense.Preparations.TryGetValue(source.Key, out var preparation))
            {
                string target = state?.GetUnit(preparation.TargetUnitId)?.display_name ?? "友方";
                parts.Add(source.Profile switch
                {
                    EquipmentCoverInterceptionDefenseDefinition => $"掩护已准备：{target}",
                    EquipmentDamageRedirectDefenseDefinition => $"牺牲已准备：{target}",
                    EquipmentPreparedGuardDefenseDefinition p when p.MeleeOnly => "举盾已准备",
                    _ => "坚守已准备",
                });
                if (source.Profile is EquipmentPreparedGuardDefenseDefinition preparedGuard
                    && preparedGuard.AllyReductionBasisPoints > 0 && preparedGuard.MaxAllies > 0)
                {
                    parts.Add(BuildGuardHint(state, unit, "坚守保护", preparedGuard.FrontOnly,
                        preparedGuard.AllyRadius, preparedGuard.MaxAllies));
                }
            }
            if (source.Profile is EquipmentLowHpRecoveryDefenseDefinition recovery
                && EquipmentAbilityUsagePeriodKinds.TryParse(recovery.UsagePeriodKind, out var period))
            {
                bool available = EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(unit, source.SourceEquipmentInstanceId,
                    recovery.UsageKey, period, recovery.MaxUsesPerPeriod,
                    state?.GetEnvironmentSnapshot().WorldStep ?? -1, state);
                parts.Add(available ? "低血恢复今日可用" : "低血恢复今日已用");
            }
        }
        return parts;
    }

    private static string BuildShortGuardTag(BattleState state, BattleUnitState unit, string label, int allyRadius)
    {
        string facing = BattleFacingRules.DisplayName(unit.Facing);
        using var grid = new BattleGridService();
        int allyCount = state?.GetUnitsTyped()
            .Count(candidate => candidate?.IsAlive() == true
                && candidate.unit_id != unit.unit_id
                && BattleTargetTeamRules.IsUnitValidForFilter(unit, candidate, "ally")
                && BattleEquipmentDefenseRules.InReach(state, grid, unit, candidate, allyRadius)) ?? 0;
        return allyCount > 0 ? $"{label}({facing}·{allyCount}友)" : $"{label}({facing})";
    }

    private static string BuildGuardHint(BattleState state, BattleUnitState unit, string label,
        bool frontOnly, int allyRadius, int maxAllies)
    {
        string facingText = $"当前朝向{BattleFacingRules.DisplayName(unit.Facing)}";
        if (frontOnly) facingText += "，前方90°来袭可防守";
        using var grid = new BattleGridService();
        string[] allyNames = state?.GetUnitsTyped()
            .Where(candidate => candidate?.IsAlive() == true
                && candidate.unit_id != unit.unit_id
                && BattleTargetTeamRules.IsUnitValidForFilter(unit, candidate, "ally")
                && BattleEquipmentDefenseRules.InReach(state, grid, unit, candidate, allyRadius))
            .OrderBy(candidate => BattleGridDistanceService.GetDistanceBetweenUnits(unit, candidate))
            .ThenBy(candidate => candidate.unit_id.ToString(), StringComparer.Ordinal)
            .Select(candidate => string.IsNullOrWhiteSpace(candidate.display_name)
                ? candidate.unit_id.ToString()
                : candidate.display_name)
            .ToArray() ?? Array.Empty<string>();
        string candidates = allyNames.Length > 0 ? string.Join("、", allyNames) : "无";
        return $"{label}：{facingText}；{allyRadius}格内可能受益友方：{candidates}"
            + $"（每次至多{maxAllies}名，需与穿戴者在同次攻击中受击）";
    }
}
