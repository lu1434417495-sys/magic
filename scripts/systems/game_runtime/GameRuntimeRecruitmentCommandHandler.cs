using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal sealed class GameRuntimeRecruitmentCommandHandler
{
    private GameRuntimeSettlementCommandHandler _owner;
    private readonly RecruitmentService _service = new();

    internal void Setup(GameRuntimeSettlementCommandHandler owner) => _owner = owner;

    internal SettlementServiceMetadata BuildServiceMetadataTyped() =>
        _service.BuildServiceMetadata(
            _owner.GetRecruitmentCandidatesTyped(),
            _owner.GetPartyState(),
            _owner.GetWorldGenerationId()
        );

    internal RuntimeCommandResult OpenRecruitmentModalTyped(
        string settlementId,
        GDictionary payload
    )
    {
        StringName actionId = GameRuntimeSettlementCommandHandler.ReadString(
            payload,
            "action_id",
            RecruitmentService.ActionId
        );
        StringName facilityId = GameRuntimeSettlementCommandHandler.ReadString(
            payload,
            "facility_id"
        );
        if (
            !TryValidateRecruitmentAccess(
                settlementId,
                actionId,
                facilityId,
                out string accessFailure
            )
        )
        {
            return _owner.RuntimeCommandError(accessFailure);
        }
        SettlementServiceWindowData context = BuildWindowData(
            settlementId,
            payload,
            _owner.GetSettlementFeedbackText()
        );
        if (!context.IsValid)
            return _owner.RuntimeCommandError("无法打开招募窗口：候选人配置无效。");
        _owner.SetActiveShopContext(context);
        _owner.SetActiveModalKind(RuntimeModalKind.Shop);
        string message =
            $"已打开 {GameRuntimeSettlementCommandHandler.ReadString(payload, "facility_name", "佣兵工会")} 的队友招募。";
        _owner.UpdateStatus(message);
        return _owner.RuntimeCommandOk(message);
    }

    internal RuntimeCommandResult CommandRecruitCandidateTyped(
        SettlementRecruitmentActionRequest request
    )
    {
        if (!_owner._has_runtime())
            return _owner.RuntimeCommandError("运行时尚未初始化。");
        if (!request.IsValid)
            return _owner.RuntimeCommandError("招募请求缺少据点、服务入口或候选人 ID。");
        if (_owner.GetActiveModalKind() != RuntimeModalKind.Shop)
            return _owner.RuntimeCommandError("当前没有打开招募窗口。");
        SettlementServiceWindowData context = _owner.GetActiveShopContextTyped();
        if (
            !context.IsValid
            || context.PanelKind != SettlementPanelKind.Recruitment
            || context.InteractionScriptId != new StringName(RecruitmentService.InteractionScriptId)
        )
        {
            return _owner.RuntimeCommandError("当前招募窗口上下文无效。");
        }
        if (
            context.SettlementId != request.Action.SettlementId
            || context.ActionId != request.Action.ActionId
            || context.SettlementId.ToString() != _owner.GetActiveSettlementId()
        )
        {
            return _owner.RuntimeCommandError("当前招募窗口与请求的据点或服务入口不一致。");
        }
        if (
            !TryValidateRecruitmentAccess(
                context.SettlementId.ToString(),
                context.ActionId,
                context.FacilityId,
                out string accessFailure
            )
        )
        {
            return _owner.RuntimeCommandError(accessFailure);
        }
        bool listedCandidate = false;
        foreach (SettlementServiceWindowEntryData entry in context.Entries)
        {
            if (
                entry.Selection is SettlementRecruitmentSelectionData selection
                && selection.CandidateId == request.CandidateId
            )
            {
                listedCandidate = true;
                break;
            }
        }
        if (!listedCandidate)
            return _owner.RuntimeCommandError("当前招募窗口中不存在该候选人。");

        IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition> candidates =
            _owner.GetRecruitmentCandidatesTyped();
        if (
            !candidates.TryGetValue(
                request.CandidateId,
                out RecruitmentCandidateDefinition candidate
            )
        )
        {
            return _owner.RuntimeCommandError("招募候选人配置不存在。");
        }

        RuntimeTransaction transaction = new RuntimeTransaction()
            .MarkPartyChanged()
            .MarkWorldChanged();
        GameRuntimeSettlementCommandHandler.SettlementCommandRollbackSnapshot rollback =
            _owner.CaptureRollbackSnapshot(transaction);
        RecruitmentMutationResult result;
        try
        {
            result = _service.Recruit(
                candidate,
                _owner.GetPartyState(),
                _owner.GetWorldGenerationId(),
                _owner.GetWorldStep(),
                _owner.GetProgressionIdentityCatalogTyped(),
                _owner.GetSkillDefinitionsTyped(),
                _owner.GetProfessionDefinitionsTyped(),
                _owner._GetItemDefsTyped(),
                _owner.AllocateEquipmentInstanceId
            );
        }
        catch (System.Exception exception)
        {
            _owner.RestoreRollbackSnapshotForFailure(rollback, transaction);
            string message = $"招募失败：{exception.Message}";
            _owner.SetSettlementFeedbackText(message);
            _owner.SetActiveShopContext(BuildWindowDataFromContext(context, message));
            return _owner.RuntimeCommandError(message);
        }
        if (!result.Success)
        {
            _owner.RestoreRollbackSnapshotForFailure(rollback, transaction);
            _owner.SetSettlementFeedbackText(result.Message);
            _owner.SetActiveShopContext(
                BuildWindowDataFromContext(context, result.Message)
            );
            return _owner.RuntimeCommandError(result.Message);
        }

        _owner.SyncPartyStateFromCharacterManagement();
        GameRuntimeSettlementCommandHandler.SettlementPersistResult persistResult =
            _owner.PersistChangesTyped(true, true, false, rollback);
        if (!persistResult.Ok)
            return _owner.RuntimeCommandPersistFailure();

        _owner.ClearActiveShopContext();
        _owner.SetSettlementFeedbackText(result.Message);
        _owner.SetActiveModalKind(RuntimeModalKind.Settlement);
        _owner.UpdateStatus(result.Message);
        return _owner.RuntimeCommandOk(result.Message);
    }

    private bool TryValidateRecruitmentAccess(
        string settlementId,
        StringName actionId,
        StringName facilityId,
        out string failure
    )
    {
        failure = "";
        if (facilityId != (StringName)"guild_hall" && facilityId != (StringName)"tavern")
        {
            failure = "招募只能在佣兵工会或城市酒馆办理。";
            return false;
        }

        using GodotProjectionLease<GDictionary> settlementLease =
            _owner.GetSettlementRecordLease(settlementId);
        GDictionary settlement = settlementLease.Value;
        if (settlement.Count == 0)
        {
            failure = "未找到当前招募据点。";
            return false;
        }
        Vector2I origin = GameRuntimeSettlementCommandHandler.ReadVector2I(
            settlement,
            "origin"
        );
        Vector2I size = GameRuntimeSettlementCommandHandler.ReadVector2I(
            settlement,
            "footprint_size",
            Vector2I.One
        );
        SettlementEntryRuntimeSnapshot entry = _owner.GetSettlementEntrySnapshot();
        if (
            !RecruitmentAccessPolicy.IsActuallyAtSettlement(
                origin,
                size,
                _owner.GetPlayerCoord(),
                entry.IsActive,
                entry.TargetCoord
            )
        )
        {
            failure = "只有实际抵达据点后才能招募队友。";
            return false;
        }

        foreach (
            GDictionary service in GameRuntimeSettlementCommandHandler.Dictionaries(
                GameRuntimeSettlementCommandHandler.ReadArray(settlement, "available_services")
            )
        )
        {
            if (
                GameRuntimeSettlementCommandHandler.ReadString(service, "action_id")
                    != actionId.ToString()
                || GameRuntimeSettlementCommandHandler.ReadString(service, "facility_id")
                    != facilityId.ToString()
                || GameRuntimeSettlementCommandHandler.ReadString(
                    service,
                    "interaction_script_id"
                ) != RecruitmentService.InteractionScriptId
            )
            {
                continue;
            }
            return true;
        }
        failure = "当前设施没有正式招募服务。";
        return false;
    }

    private SettlementServiceWindowData BuildWindowDataFromContext(
        SettlementServiceWindowData context,
        string feedbackText
    )
    {
        using GodotProjectionLease<GDictionary> settlementLease =
            _owner.GetSettlementRecordLease(context.SettlementId.ToString());
        return _service.BuildWindowData(
            context.SettlementId,
            context.ActionId,
            GameRuntimeSettlementCommandHandler.ReadString(
                settlementLease.Value,
                "display_name",
                context.SettlementId.ToString()
            ),
            context.FacilityId,
            context.FacilityName,
            context.NpcId,
            context.NpcName,
            context.ServiceType,
            feedbackText,
            _owner.GetRecruitmentCandidatesTyped(),
            _owner.GetPartyState(),
            _owner.GetWorldGenerationId(),
            _owner.GetSkillDefinitionsTyped(),
            _owner._GetItemDefsTyped()
        );
    }

    private SettlementServiceWindowData BuildWindowData(
        string settlementId,
        GDictionary payload,
        string feedbackText
    )
    {
        using GodotProjectionLease<GDictionary> settlementLease =
            _owner.GetSettlementRecordLease(settlementId);
        return _service.BuildWindowData(
            settlementId,
            GameRuntimeSettlementCommandHandler.ReadString(
                payload,
                "action_id",
                RecruitmentService.ActionId
            ),
            GameRuntimeSettlementCommandHandler.ReadString(
                settlementLease.Value,
                "display_name",
                settlementId
            ),
            GameRuntimeSettlementCommandHandler.ReadString(payload, "facility_id"),
            GameRuntimeSettlementCommandHandler.ReadString(
                payload,
                "facility_name",
                "佣兵工会"
            ),
            GameRuntimeSettlementCommandHandler.ReadString(payload, "npc_id"),
            GameRuntimeSettlementCommandHandler.ReadString(
                payload,
                "npc_name",
                "招募官"
            ),
            GameRuntimeSettlementCommandHandler.ReadString(
                payload,
                "service_type",
                "招募"
            ),
            feedbackText,
            _owner.GetRecruitmentCandidatesTyped(),
            _owner.GetPartyState(),
            _owner.GetWorldGenerationId(),
            _owner.GetSkillDefinitionsTyped(),
            _owner._GetItemDefsTyped()
        );
    }
}
