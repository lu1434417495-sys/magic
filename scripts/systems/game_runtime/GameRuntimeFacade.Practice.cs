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
