using System.Collections.Generic;
using Godot;

public sealed partial class GameRuntimeFacade
{
    PracticeTrackSnapshot IGameRuntimeSettlementStatePort.GetPracticeSnapshot(
        StringName memberId, PracticeGrowthResource resource) =>
        _character_management?.GetPracticeSnapshot(memberId, resource);

    bool IGameRuntimeSettlementStatePort.TryStartPracticeFocus(
        IReadOnlyDictionary<StringName, PracticeGrowthResource> selections, out string reason)
    {
        reason = "当前无法开始潜修。";
        return _character_management != null && !IsBattleActive()
            && _character_management.TryStartPracticeFocus(selections,
                _world_map_data_context.GetWorldStep(), out reason);
    }

    bool IGameRuntimeSettlementStatePort.TryConfigurePracticeSlot(
        StringName memberId,
        StringName skillId,
        int slotIndex,
        StringName affixId,
        out string reason
    )
    {
        reason = "当前无法调整功法拓印槽。";
        return _character_management != null
            && !IsBattleActive()
            && _character_management.TryConfigurePracticeSlot(
                memberId,
                skillId,
                slotIndex,
                affixId,
                _world_map_data_context.GetWorldStep(),
                out reason
            );
    }

    bool IGameRuntimeSettlementStatePort.TrySwitchActivePracticeMethod(
        StringName memberId,
        PracticeGrowthResource resource,
        StringName targetMethodId,
        out string reason
    )
    {
        reason = "当前无法切换主修功法。";
        return _character_management != null
            && !IsBattleActive()
            && _character_management.TrySwitchActivePracticeMethod(
                memberId,
                resource,
                targetMethodId,
                _world_map_data_context.GetWorldStep(),
                out reason
            );
    }

    bool IGameRuntimeSettlementStatePort.ClearPracticeAttunement(StringName memberId) =>
        _character_management?.ClearPracticeAttunement(memberId) == true;

    internal RuntimeCommandResult CommandPracticeFocusTyped(StringName settlementId,
        StringName memberId, PracticeGrowthResource resource)
    {
        if (resource != PracticeGrowthResource.Mp && resource != PracticeGrowthResource.Aura)
            return BuildCommandErrorResult("请选择冥想或斗气潜修。");
        StringName actionId = resource == PracticeGrowthResource.Mp
            ? GameRuntimeSettlementCommandHandler.PracticeMpActionId
            : GameRuntimeSettlementCommandHandler.PracticeAuraActionId;
        return CommandExecuteSettlementActionTyped(new SettlementActionRequest(
            settlementId, actionId, actionId, memberId, 0, SettlementSubmissionSource.Settlement));
    }

    internal PartyPracticeManagementContext CapturePartyPracticeManagementContext()
    {
        if (IsBattleActive())
            return new PartyPracticeManagementContext(false, "", "", "战斗中不能调整功法。");
        if (_party_state == null)
            return new PartyPracticeManagementContext(false, "", "", "当前不存在队伍数据。");
        if (_party_state.GetNextPendingCharacterReward() != null || _party_state.HasPendingBattleLoot)
            return new PartyPracticeManagementContext(false, "", "", "请先处理待领取的奖励或战利品。");
        Vector2I coord = _settlement_entry_active ? _settlement_entry_target_coord : _player_coord;
        WorldMapSettlementData settlement = _world_map_data_context?.GetSettlementAt(coord);
        if (settlement == null || settlement.IsEmpty)
        {
            return new PartyPracticeManagementContext(
                false,
                "",
                "",
                "需身处安全据点内，方可切换主修功法或调整自由拓印槽。"
            );
        }
        if (_fog_system == null || !_fog_system.IsVisible(coord, _player_faction_id))
            return new PartyPracticeManagementContext(false, "", "", "当前据点不在视野中。");
        return new PartyPracticeManagementContext(
            true,
            new StringName(settlement.SettlementId),
            settlement.DisplayNameOrFallback("安全据点"),
            ""
        );
    }

    private StringName ResolveStandingSettlementId()
    {
        if (_world_map_data_context == null)
            return "";
        Vector2I coord = _settlement_entry_active ? _settlement_entry_target_coord : _player_coord;
        WorldMapSettlementData settlement = _world_map_data_context.GetSettlementAt(coord);
        return settlement == null || settlement.IsEmpty
            ? ""
            : new StringName(settlement.SettlementId);
    }

    internal RuntimeCommandResult CommandPartySwitchPracticeMethodTyped(
        StringName memberId,
        PracticeGrowthResource resource,
        StringName targetMethodId
    ) => _settlement_command_handler.CommandPartySwitchPracticeMethodTyped(
        ResolveStandingSettlementId(),
        memberId,
        resource,
        targetMethodId
    );

    internal RuntimeCommandResult CommandPartyConfigurePracticeSlotTyped(
        StringName memberId,
        StringName skillId,
        int slotIndex,
        StringName affixId
    ) => _settlement_command_handler.CommandPartyConfigurePracticeSlotTyped(
        ResolveStandingSettlementId(),
        memberId,
        skillId,
        slotIndex,
        affixId
    );

    internal RuntimeCommandResult CommandConfigurePracticeSlotTyped(
        StringName settlementId,
        StringName memberId,
        StringName skillId,
        int slotIndex,
        StringName affixId
    ) => _settlement_command_handler.CommandConfigurePracticeSlotTyped(
        settlementId,
        memberId,
        skillId,
        slotIndex,
        affixId
    );

    internal RuntimeCommandResult CommandSwitchPracticeMethodTyped(
        StringName settlementId,
        StringName memberId,
        PracticeGrowthResource resource,
        StringName targetMethodId
    ) => _settlement_command_handler.CommandSwitchPracticeMethodTyped(
        settlementId,
        memberId,
        resource,
        targetMethodId
    );
}
