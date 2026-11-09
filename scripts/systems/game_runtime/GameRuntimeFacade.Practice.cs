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
}
