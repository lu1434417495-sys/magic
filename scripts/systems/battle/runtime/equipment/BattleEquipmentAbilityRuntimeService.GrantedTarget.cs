using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal string GetGrantedTargetBlockReason(BattleUnitState user, BattleCommand command,
        BattleAvailableSkillEntry entry)
    {
        if (user == null || command == null || entry?.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill)
            return "";
        string resourceReason = BattleEquipmentResourceRules.TargetBlock(GetBattleState(), GetBattleGridService(), user,
            GetBattleState()?.GetUnit(command.target_unit_id), entry.BattleResourceAction);
        if (resourceReason != "") return resourceReason;
        var hunt = BattleEquipmentHuntRules.FindDesignateProfile(GetBattleState(), user, command.skill_id);
        if (hunt != null && !BattleEquipmentHuntRules.IsValidPrey(GetBattleState(), _runtime.GetGridService(), user, GetBattleState().GetUnit(command.target_unit_id), hunt.DesignateRange))
            return "请选择范围内可观察且有作用线的存活敌人。";
        foreach (var active in CollectActiveBindings(user))
        {
            if (active.Binding.BindingId != entry.EquipmentBindingId) continue;
            var mindRead = EquipmentMindReadRules.FindProfile(active.Binding, command.skill_id);
            if (mindRead != null)
            {
                var target = GetBattleState().GetUnit(command.target_unit_id);
                if (!EquipmentMindReadRules.HasReadableFacts(target)) return "目标没有可读取的已授权信息。";
                if (_runtime.GetGridService().GetDistance(user.GetAnchorCoord(), target.GetAnchorCoord()) > mindRead.Range)
                    return "读心需要接触相邻目标。";
            }
            var summon = BattleEquipmentSummonAvailabilityRules.FindSummonPayload(active.Binding, command.skill_id);
            if (summon?.RitualProfile == null) continue;
            Vector2I coord = command.target_coord;
            var state = GetBattleState();
            var grid = _runtime.GetGridService();
            if (coord == new Vector2I(-1, -1) || grid.GetDistance(user.GetAnchorCoord(), coord) > summon.SpawnRadius
                || !grid.CanPlaceFootprint(state, coord, Vector2I.One, "", user)
                || BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, user, coord).Count == 0)
                return "请选择仪式范围内、有作用线且完整可站立的空格。";
        }
        return "";
    }
}
