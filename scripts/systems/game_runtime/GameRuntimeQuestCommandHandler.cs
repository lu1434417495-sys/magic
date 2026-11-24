using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using Godot.Collections;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public sealed class GameRuntimeQuestCommandHandler
{
    private static readonly StringName RuntimeUnavailableMessage = "运行时尚未初始化。";
    private static readonly StringName InvalidQuestDisplayNameMessage =
        "任务配置缺少 display_name，当前无法执行命令。";

    private WeakReference<IGameRuntimeQuestCommandPort> _portRef;

    private IGameRuntimeQuestCommandPort _port
    {
        get => ResolveWeakRef(_portRef);
        set =>
            _portRef =
                value != null ? new WeakReference<IGameRuntimeQuestCommandPort>(value) : null;
    }

    internal void Setup(IGameRuntimeQuestCommandPort port)
    {
        _port = port;
    }

    public void Dispose()
    {
        _port = null;
    }

    internal RuntimeCommandResult CommandAcceptQuestTyped(
        StringName questId,
        bool allowReaccept = false
    )
    {
        if (!HasRuntime())
            return RuntimeUnavailableTypedResult();
        if (!IsRuntimeAvailable())
            return CommandErrorTyped("运行时尚未初始化。");
        if (questId == "")
            return CommandErrorTyped("任务 ID 不能为空。");
        QuestCommandDefData questDef = GetQuestCommandDefData(questId);
        if (!questDef.Exists)
            return RuntimeCommandResult.Failure(
                string.Format("未找到任务 {0}。", questId),
                RuntimeCommandCode.NotFound
            );
        string questLabel = questDef.DisplayName;
        if (string.IsNullOrEmpty(questLabel))
            return InvalidQuestDisplayNameTypedError();
        RuntimeCommandResult access = _port.ValidateQuestAccess(questId, accepting: true);
        if (!access.Ok)
            return access;
        QuestCommandStateData questState = GetQuestCommandStateData(questId);
        if (questState.IsActive)
            return CommandErrorTyped(
                string.Format("任务《{0}》已在进行中，不能重复接取。", questLabel)
            );
        if (questState.IsClaimable)
            return CommandErrorTyped(
                string.Format("任务《{0}》已完成，奖励待领取，当前不可再次接取。", questLabel)
            );
        bool isRestartingFailedQuest =
            questState.IsFailed
            && questDef.CanRestartAfterFailure;
        if (questState.IsFailed && !isRestartingFailedQuest)
            return CommandErrorTyped(
                string.Format("任务《{0}》已经失败，当前不可重新接取。", questLabel)
            );
        bool hasCompleted = questState.IsCompleted;
        var isRepeatable = questDef.IsRepeatable;
        var effectiveAllowReaccept = allowReaccept || (hasCompleted && isRepeatable);
        if (hasCompleted && !effectiveAllowReaccept)
            return CommandErrorTyped(
                string.Format("任务《{0}》已完成，当前不可再次接取。", questLabel)
            );
        var transaction = new RuntimeTransaction().MarkPartyChanged();
        if (questDef.HasAcceptEncounterBinding)
            transaction.MarkWorldChanged();
        var baseMessage =
            isRestartingFailedQuest
                ? string.Format("已重新接取失败任务《{0}》。", questLabel)
                : hasCompleted && effectiveAllowReaccept
                ? string.Format("已重新接取任务《{0}》。", questLabel)
                : string.Format("已接取任务《{0}》。", questLabel);
        return ExecuteQuestTransaction(
            transaction,
            "quest_accept",
            () =>
            {
                List<StringName> addedAnchorIds = null;
                List<Vector2I> spawnedCoords = null;
                IReadOnlyList<QuestAcceptEncounterBindingData> bindings =
                    questDef.EncounterBindings;
                if (bindings != null && bindings.Count > 0)
                {
                    for (int index = 0; index < bindings.Count; index++)
                    {
                        QuestAcceptEncounterBindingData binding = bindings[index];
                        StringName targetAnchorId = QuestAcceptEncounterPlacement.BuildAnchorId(
                            questId,
                            binding.ObjectiveId,
                            index
                        );
                        QuestAcceptEncounterSpawnResult encounterSpawn =
                            _port.TryAddQuestAcceptEncounter(
                                questId,
                                binding.EncounterProfileId,
                                binding.EncounterDisplayName,
                                binding.EncounterGrowthStage,
                                targetAnchorId
                            );
                        if (!encounterSpawn.Ok)
                        {
                            RemoveAddedQuestAcceptEncounters(addedAnchorIds);
                            string encounterMessage = string.IsNullOrWhiteSpace(
                                encounterSpawn.Message
                            )
                                ? string.Format("当前无法为任务《{0}》生成遭遇。", questLabel)
                                : encounterSpawn.Message;
                            return QuestTransactionMutationResult.Abort(
                                CommandErrorTyped(encounterMessage),
                                updateStatus: true
                            );
                        }
                        if (encounterSpawn.Added)
                        {
                            addedAnchorIds ??= new List<StringName>();
                            addedAnchorIds.Add(encounterSpawn.EncounterAnchorId);
                        }
                        if (encounterSpawn.HasWorldCoord)
                        {
                            spawnedCoords ??= new List<Vector2I>();
                            spawnedCoords.Add(encounterSpawn.WorldCoord);
                        }
                    }
                }
                if (!AcceptQuestAndSyncParty(questId, effectiveAllowReaccept))
                {
                    RemoveAddedQuestAcceptEncounters(addedAnchorIds);
                    return QuestTransactionMutationResult.Abort(
                        CommandErrorTyped(string.Format("当前无法接取任务《{0}》。", questLabel))
                    );
                }
                string commitMessage = AppendEncounterCoordsToMessage(baseMessage, spawnedCoords);
                return QuestTransactionMutationResult.Commit(
                    commitMessage,
                    string.Format("{0} 但任务状态持久化失败，已回滚。", commitMessage)
                );
            }
        );
    }

    internal RuntimeCommandResult CommandProgressQuestTyped(
        StringName questId,
        StringName objectiveId,
        int progressDelta = 1,
        Dictionary payload = null
    ) =>
        CommandProgressQuestTyped(
            questId,
            objectiveId,
            progressDelta,
            QuestProgressCommandPayloadData.FromDictionary(payload, GetWorldStep())
        );

    internal RuntimeCommandResult CommandProgressQuestTyped(
        StringName questId,
        StringName objectiveId,
        int progressDelta,
        QuestProgressCommandPayloadData progressPayload
    )
    {
        if (!HasRuntime())
            return RuntimeUnavailableTypedResult();
        if (!IsRuntimeAvailable())
            return CommandErrorTyped("运行时尚未初始化。");
        if (questId == "" || objectiveId == "")
            return CommandErrorTyped("任务 ID 和目标 ID 不能为空。");
        QuestCommandDefData questDef = GetQuestCommandDefData(questId);
        if (!questDef.Exists)
            return RuntimeCommandResult.Failure(
                string.Format("未找到任务 {0}。", questId),
                RuntimeCommandCode.NotFound
            );
        string questLabel = questDef.DisplayName;
        if (string.IsNullOrEmpty(questLabel))
            return InvalidQuestDisplayNameTypedError();
        if (!progressPayload.IsValid)
            return CommandErrorTyped(
                string.Format("当前无法推进任务《{0}》的目标 {1}。", questLabel, objectiveId)
            );
        var transaction = new RuntimeTransaction().MarkPartyChanged();
        return ExecuteQuestTransaction(
            transaction,
            "quest_progress",
            () =>
            {
                QuestProgressApplyResultData progressSummary = ApplyDirectQuestProgressAndSyncParty(
                    questId,
                    objectiveId,
                    progressDelta,
                    progressPayload
                );
                if (!progressSummary.ContainsProgressedQuest(questId))
                {
                    return QuestTransactionMutationResult.Abort(
                        CommandErrorTyped(
                            string.Format(
                                "当前无法推进任务《{0}》的目标 {1}。",
                                questLabel,
                                objectiveId
                            )
                        )
                    );
                }
                var message = string.Format(
                    "已推进任务《{0}》的目标 {1}。",
                    questLabel,
                    objectiveId
                );
                return QuestTransactionMutationResult.Commit(
                    message,
                    string.Format("{0} 但队伍状态持久化失败，已回滚。", message)
                );
            }
        );
    }

    internal RuntimeCommandResult CommandAbandonQuestTyped(StringName questId)
    {
        if (!HasRuntime())
            return RuntimeUnavailableTypedResult();
        if (!IsRuntimeAvailable())
            return CommandErrorTyped("运行时尚未初始化。");
        if (IsEmptyStringName(questId))
            return CommandErrorTyped("任务 ID 不能为空。");
        QuestCommandDefData questDef = GetQuestCommandDefData(questId);
        if (!questDef.Exists)
            return RuntimeCommandResult.Failure(
                string.Format("未找到任务 {0}。", questId),
                RuntimeCommandCode.NotFound
            );
        string questLabel = questDef.DisplayName;
        if (string.IsNullOrEmpty(questLabel))
            return InvalidQuestDisplayNameTypedError();
        QuestCommandStateData questState = GetQuestCommandStateData(questId);
        if (questState.IsClaimable)
            return CommandErrorTyped(
                string.Format("任务《{0}》已完成，奖励待领取，不能放弃。", questLabel)
            );
        if (questState.IsCompleted)
            return CommandErrorTyped(
                string.Format("任务《{0}》已完成，不能放弃。", questLabel)
            );
        if (!questState.IsActive)
            return CommandErrorTyped(
                string.Format("当前没有进行中的任务《{0}》，无法放弃。", questLabel)
            );
        if (!questDef.CanAbandon)
            return CommandErrorTyped("主线或教学任务不可放弃。");

        bool hasEncounters = HasQuestAcceptEncounters(questId);
        var transaction = new RuntimeTransaction().MarkPartyChanged();
        if (hasEncounters)
            transaction.MarkWorldChanged();
        var message = string.Format("已放弃任务《{0}》。", questLabel);
        return ExecuteQuestTransaction(
            transaction,
            "quest_abandon",
            () =>
            {
                if (!AbandonQuestAndSyncParty(questId))
                {
                    return QuestTransactionMutationResult.Abort(
                        CommandErrorTyped(string.Format("当前无法放弃任务《{0}》。", questLabel))
                    );
                }
                if (hasEncounters)
                    RemoveAllQuestAcceptEncounters(questId);
                return QuestTransactionMutationResult.Commit(
                    message,
                    string.Format("任务《{0}》放弃保存失败，已回滚。", questLabel)
                );
            }
        );
    }

    internal RuntimeCommandResult CommandCompleteQuestTyped(StringName questId)
    {
        if (!HasRuntime())
            return RuntimeUnavailableTypedResult();
        if (!IsRuntimeAvailable())
            return CommandErrorTyped("运行时尚未初始化。");
        if (IsEmptyStringName(questId))
            return CommandErrorTyped("任务 ID 不能为空。");
        QuestCommandDefData questDef = GetQuestCommandDefData(questId);
        if (!questDef.Exists)
            return RuntimeCommandResult.Failure(
                string.Format("未找到任务 {0}。", questId),
                RuntimeCommandCode.NotFound
            );
        string questLabel = questDef.DisplayName;
        if (string.IsNullOrEmpty(questLabel))
            return InvalidQuestDisplayNameTypedError();
        bool hasEncounters = HasQuestAcceptEncounters(questId);
        var transaction = new RuntimeTransaction().MarkPartyChanged();
        if (hasEncounters)
            transaction.MarkWorldChanged();
        return ExecuteQuestTransaction(
            transaction,
            "quest_complete",
            () =>
            {
                if (!CompleteQuestAndSyncParty(questId))
                {
                    return QuestTransactionMutationResult.Abort(
                        CommandErrorTyped(string.Format("当前无法完成任务《{0}》。", questLabel))
                    );
                }
                if (hasEncounters)
                    RemoveAllQuestAcceptEncounters(questId);
                var message = string.Format("已完成任务《{0}》，奖励待领取。", questLabel);
                return QuestTransactionMutationResult.Commit(
                    message,
                    string.Format("{0} 但队伍状态持久化失败，已回滚。", message)
                );
            }
        );
    }

    internal RuntimeCommandResult CommandSubmitQuestItemTyped(
        StringName questId,
        StringName objectiveId = default
    )
    {
        if (!HasRuntime())
            return RuntimeUnavailableTypedResult();
        if (!IsRuntimeAvailable())
            return CommandErrorTyped("运行时尚未初始化。");
        if (questId == "")
            return CommandErrorTyped("任务 ID 不能为空。");
        QuestCommandDefData questDef = GetQuestCommandDefData(questId);
        if (!questDef.Exists)
            return RuntimeCommandResult.Failure(
                string.Format("未找到任务 {0}。", questId),
                RuntimeCommandCode.NotFound
            );
        string questLabel = questDef.DisplayName;
        if (string.IsNullOrEmpty(questLabel))
            return InvalidQuestDisplayNameTypedError();
        RuntimeCommandResult access = _port.ValidateQuestAccess(questId, accepting: false);
        if (!access.Ok)
            return access;
        var transaction = new RuntimeTransaction().MarkPartyChanged();
        return ExecuteQuestTransaction(
            transaction,
            "quest_submit_item",
            () =>
            {
                QuestSubmitItemResultData submitData = SubmitItemObjectiveAndSyncParty(
                    questId,
                    objectiveId
                );
                if (!submitData.Ok)
                {
                    return QuestTransactionMutationResult.Abort(
                        BuildSubmitQuestItemError(questLabel, submitData)
                    );
                }
                var itemId = submitData.ItemId;
                var itemLabel = GetItemDisplayName(itemId);
                var submittedQuantity = Mathf.Max(submitData.SubmittedQuantity, 0);
                var message = string.Format(
                    "已为任务《{0}》提交 {1} x{2}。",
                    questLabel,
                    itemLabel,
                    submittedQuantity
                );
                if (submitData.ContainsClaimableQuest(questId))
                    message = string.Format(
                        "已为任务《{0}》提交 {1} x{2}，奖励待领取。",
                        questLabel,
                        itemLabel,
                        submittedQuantity
                    );
                return QuestTransactionMutationResult.Commit(
                    message,
                    string.Format("任务《{0}》交付保存失败，物资与进度已回滚。", questLabel)
                );
            }
        );
    }

    internal RuntimeCommandResult CommandClaimQuestTyped(StringName questId)
    {
        if (!HasRuntime())
            return RuntimeUnavailableTypedResult();
        if (!IsRuntimeAvailable())
            return CommandErrorTyped("运行时尚未初始化。");
        if (questId == "")
            return CommandErrorTyped("任务 ID 不能为空。");
        QuestCommandDefData questDef = GetQuestCommandDefData(questId);
        if (!questDef.Exists)
            return RuntimeCommandResult.Failure(
                string.Format("未找到任务 {0}。", questId),
                RuntimeCommandCode.NotFound
            );
        string questLabel = questDef.DisplayName;
        if (string.IsNullOrEmpty(questLabel))
            return InvalidQuestDisplayNameTypedError();
        RuntimeCommandResult access = _port.ValidateQuestAccess(questId, accepting: false);
        if (!access.Ok)
            return access;
        var transaction = new RuntimeTransaction().MarkPartyChanged();
        if (questDef.MutatesWorldOnClaim)
            transaction.MarkWorldChanged();
        return ExecuteQuestTransaction(
            transaction,
            "quest_claim",
            () =>
            {
                QuestClaimResultData claimData;
                using (RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.QuestRewardMutation))
                    claimData = ClaimQuestRewardAndSyncParty(questId);
                if (!claimData.Ok)
                {
                    return QuestTransactionMutationResult.Abort(
                        BuildClaimQuestError(questLabel, claimData)
                    );
                }
                var rewardSummary = claimData.BuildRewardSummaryText();
                var message = string.Format("已领取任务《{0}》奖励。", questLabel);
                if (!string.IsNullOrEmpty(rewardSummary))
                    message = string.Format(
                        "已领取任务《{0}》奖励，获得 {1}。",
                        questLabel,
                        rewardSummary
                    );
                return QuestTransactionMutationResult.Commit(
                    message,
                    string.Format("任务《{0}》奖励保存失败，操作已回滚，可重新领取。", questLabel)
                );
            },
            measureCaptureTiming: true
        );
    }

    private readonly struct QuestTransactionMutationResult
    {
        internal bool ShouldCommit { get; }
        internal RuntimeCommandResult FailureResult { get; }
        internal string SuccessMessage { get; }
        internal string PersistFailureMessage { get; }
        internal bool UpdateStatusOnFailure { get; }

        private QuestTransactionMutationResult(
            bool shouldCommit,
            RuntimeCommandResult failureResult,
            string successMessage,
            string persistFailureMessage,
            bool updateStatusOnFailure
        )
        {
            ShouldCommit = shouldCommit;
            FailureResult = failureResult;
            SuccessMessage = successMessage ?? "";
            PersistFailureMessage = persistFailureMessage ?? "";
            UpdateStatusOnFailure = updateStatusOnFailure;
        }

        internal static QuestTransactionMutationResult Commit(
            string successMessage,
            string persistFailureMessage
        ) => new(true, null, successMessage, persistFailureMessage, false);

        internal static QuestTransactionMutationResult Abort(
            RuntimeCommandResult failureResult,
            bool updateStatus = false
        ) => new(false, failureResult, "", "", updateStatus);
    }

    private RuntimeCommandResult ExecuteQuestTransaction(
        RuntimeTransaction transaction,
        StringName commitReason,
        Func<QuestTransactionMutationResult> mutate,
        bool measureCaptureTiming = false
    )
    {
        RuntimeTransactionRollbackState rollbackState;
        if (measureCaptureTiming)
        {
            using (RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.QuestRollbackCapture))
                rollbackState = _port.CaptureQuestRollbackState(transaction);
        }
        else
        {
            rollbackState = _port.CaptureQuestRollbackState(transaction);
        }

        QuestTransactionMutationResult mutation;
        RuntimeCommitResult commitResult;
        try
        {
            mutation = mutate();
            if (!mutation.ShouldCommit)
            {
                _port.RollbackQuestTransaction(transaction, rollbackState);
                if (mutation.UpdateStatusOnFailure)
                    UpdateStatus(mutation.FailureResult.Message);
                return mutation.FailureResult;
            }
            commitResult = _port.CommitQuestTransaction(transaction, commitReason);
        }
        catch
        {
            _port.RollbackQuestTransaction(transaction, rollbackState);
            throw;
        }

        if (commitResult?.Ok != true)
        {
            _port.RollbackQuestTransaction(transaction, rollbackState);
            UpdateStatus(mutation.PersistFailureMessage);
            return RuntimeCommandResult.Failure(
                mutation.PersistFailureMessage,
                RuntimeCommandCode.PersistenceFailure
            );
        }

        UpdateStatus(mutation.SuccessMessage);
        return CommandOkTyped(mutation.SuccessMessage);
    }

    private RuntimeCommandResult BuildSubmitQuestItemError(
        string questLabel,
        QuestSubmitItemResultData submitData
    )
    {
        var missingItemId = submitData.ItemId;
        var missingItemLabel = GetItemDisplayName(missingItemId);
        var requiredQuantity = Mathf.Max(submitData.RequiredQuantity, 0);
        switch (submitData.ErrorCode)
        {
            case "invalid_quest_id":
                return CommandErrorTyped("任务 ID 不能为空。");
            case "quest_not_active":
                return CommandErrorTyped(string.Format("当前没有进行中的任务《{0}》。", questLabel));
            case "quest_def_missing":
                return CommandErrorTyped(
                    string.Format("任务《{0}》缺少目标配置，当前无法提交。", questLabel)
                );
            case "invalid_submit_item_objective":
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》包含无效的物资提交目标，当前无法提交。",
                        questLabel
                    )
                );
            case "objective_already_complete":
                return CommandErrorTyped(
                    string.Format("任务《{0}》的物资目标已完成，无需重复提交。", questLabel)
                );
            case "submit_item_missing_inventory":
                return CommandErrorTyped(
                    string.Format(
                        "共享仓库缺少{0} x{1}，无法提交给任务《{2}》。",
                        missingItemLabel,
                        requiredQuantity,
                        questLabel
                    )
                );
            case "submit_item_commit_failed":
                return CommandErrorTyped(
                    string.Format("当前无法从共享仓库扣除任务《{0}》所需物资。", questLabel)
                );
            case "quest_progress_failed":
                return CommandErrorTyped(
                    string.Format("共享仓库扣除已回滚，当前无法推进任务《{0}》。", questLabel)
                );
            default:
                return CommandErrorTyped(
                    string.Format("任务《{0}》当前没有可提交的物资目标。", questLabel)
                );
        }
    }

    private RuntimeCommandResult BuildClaimQuestError(
        string questLabel,
        QuestClaimResultData claimData
    )
    {
        switch (claimData.ErrorCode)
        {
            case "quest_not_claimable":
                return CommandErrorTyped(
                    string.Format("当前没有可领取的任务《{0}》奖励。", questLabel)
                );
            case "quest_def_missing":
                return CommandErrorTyped(
                    string.Format("任务《{0}》缺少奖励配置，当前无法领取。", questLabel)
                );
            case "invalid_quest_display_name":
                return InvalidQuestDisplayNameTypedError();
            case "invalid_gold_amount":
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》包含无效的金币奖励配置，当前无法领取。",
                        questLabel
                    )
                );
            case "invalid_item_reward":
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》包含无效的物品奖励配置，当前无法领取。",
                        questLabel
                    )
                );
            case "invalid_item_display_name":
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》引用的物品奖励缺少 display_name，当前无法领取。",
                        questLabel
                    )
                );
            case "invalid_pending_character_reward":
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》包含无效的角色奖励配置，当前无法领取。",
                        questLabel
                    )
                );
            case "invalid_racial_growth_reward":
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》包含无效的种族成长奖励配置，当前无法领取。",
                        questLabel
                    )
                );
            case "item_reward_missing_def":
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》引用了缺失的物品奖励配置，当前无法领取。",
                        questLabel
                    )
                );
            case "unique_equipment_unavailable":
                return CommandErrorTyped("任务奖励的唯一装备原件当前不可领取，未消耗任务奖励。");
            case "invalid_unique_equipment_quantity":
                return CommandErrorTyped("任务奖励包含重复的唯一装备，未消耗任务奖励。");
            case "reward_overflow":
                return CommandErrorTyped(
                    string.Format(
                        "共享仓库空间不足，领取任务《{0}》奖励会溢出，当前无法领取。",
                        questLabel
                    )
                );
            case "quest_reward_commit_failed":
                return CommandErrorTyped(
                    string.Format("任务《{0}》奖励写入共享仓库失败，当前无法领取。", questLabel)
                );
            case "unsupported_reward_types":
            {
                var unsupportedRaw = claimData.CloneUnsupportedRewardTypes();
                var unsupportedTypes = StringNameArrayToStringArray(unsupportedRaw);
                var unsupportedText =
                    unsupportedTypes.Count > 0
                        ? string.Join("。", unsupportedTypes)
                        : "未知奖励";
                return CommandErrorTyped(
                    string.Format(
                        "任务《{0}》包含暂不支持的奖励类型：{1}。",
                        questLabel,
                        unsupportedText
                    )
                );
            }
            default:
                return CommandErrorTyped(string.Format("当前无法领取任务《{0}》奖励。", questLabel));
        }
    }

    private bool HasRuntime()
    {
        return _port != null;
    }

    private bool IsRuntimeAvailable()
    {
        return HasRuntime() && _port.IsAvailable();
    }

    private RuntimeCommandResult CommandOkTyped(string message = "")
    {
        return RuntimeCommandResult.Success(message ?? "");
    }

    private RuntimeCommandResult CommandErrorTyped(string message)
    {
        return RuntimeCommandResult.Failure(
            message ?? "",
            RuntimeCommandCode.InvalidState
        );
    }

    private RuntimeCommandResult RuntimeUnavailableTypedResult()
    {
        return RuntimeCommandResult.Failure(
            RuntimeUnavailableMessage,
            RuntimeCommandCode.RuntimeUnavailable
        );
    }

    private RuntimeCommandResult InvalidQuestDisplayNameTypedError()
    {
        return CommandErrorTyped(InvalidQuestDisplayNameMessage);
    }

    private QuestCommandStateData GetQuestCommandStateData(StringName questId)
    {
        return HasRuntime() ? _port.GetQuestCommandStateData(questId) : default;
    }

    private bool AcceptQuestAndSyncParty(StringName questId, bool allowReaccept)
    {
        return HasRuntime() && _port.AcceptQuestAndSyncParty(questId, allowReaccept);
    }

    private bool AbandonQuestAndSyncParty(StringName questId)
    {
        return HasRuntime() && _port.AbandonQuestAndSyncParty(questId);
    }

    private bool HasQuestAcceptEncounters(StringName questId)
    {
        return HasRuntime() && _port.HasQuestAcceptEncounters(questId);
    }

    private int RemoveAllQuestAcceptEncounters(StringName questId)
    {
        return HasRuntime() ? _port.RemoveAllQuestAcceptEncounters(questId) : 0;
    }

    private void RemoveAddedQuestAcceptEncounters(List<StringName> addedAnchorIds)
    {
        if (!HasRuntime() || addedAnchorIds == null)
            return;
        for (int index = addedAnchorIds.Count - 1; index >= 0; index--)
            _port.RemoveQuestAcceptEncounter(addedAnchorIds[index]);
    }

    private static string AppendEncounterCoordsToMessage(
        string baseMessage,
        List<Vector2I> coords
    )
    {
        if (coords == null || coords.Count == 0)
            return baseMessage;
        string coordsText;
        if (coords.Count == 1)
        {
            coordsText = string.Format("（位于坐标 {0}, {1}）", coords[0].X, coords[0].Y);
        }
        else
        {
            var parts = new string[coords.Count];
            for (int index = 0; index < coords.Count; index++)
                parts[index] = string.Format("{0}, {1}", coords[index].X, coords[index].Y);
            coordsText = string.Format("（位于坐标 {0}）", string.Join("、", parts));
        }
        if (baseMessage.EndsWith("。", StringComparison.Ordinal))
            return baseMessage.Substring(0, baseMessage.Length - 1) + coordsText + "。";
        return baseMessage + coordsText;
    }

    private static bool IsEmptyStringName(StringName value) => value == null || value.IsEmpty;

    private QuestProgressApplyResultData ApplyDirectQuestProgressAndSyncParty(
        StringName questId,
        StringName objectiveId,
        int progressDelta,
        QuestProgressCommandPayloadData progressPayload
    )
    {
        return HasRuntime()
            ? _port.ApplyDirectQuestProgressAndSyncParty(
                questId,
                objectiveId,
                progressDelta,
                progressPayload
            )
            : new QuestProgressApplyResultData();
    }

    private bool CompleteQuestAndSyncParty(StringName questId)
    {
        return HasRuntime() && _port.CompleteQuestAndSyncParty(questId);
    }

    private QuestSubmitItemResultData SubmitItemObjectiveAndSyncParty(
        StringName questId,
        StringName objectiveId
    )
    {
        return HasRuntime()
            ? _port.SubmitItemObjectiveAndSyncParty(questId, objectiveId)
            : QuestSubmitItemResultData.Failed("runtime_unavailable");
    }

    private QuestClaimResultData ClaimQuestRewardAndSyncParty(StringName questId)
    {
        return HasRuntime()
            ? _port.ClaimQuestRewardAndSyncParty(questId)
            : QuestClaimResultData.Failed("runtime_unavailable");
    }

    private int GetWorldStep()
    {
        return HasRuntime() ? _port.GetWorldStep() : 0;
    }

    private void UpdateStatus(string message)
    {
        if (HasRuntime())
            _port.UpdateStatus(message);
    }

    private string GetItemDisplayName(StringName itemId)
    {
        return HasRuntime() ? _port.GetItemDisplayName(itemId) : itemId.ToString();
    }

    private QuestCommandDefData GetQuestCommandDefData(StringName questId) =>
        HasRuntime()
            ? _port.GetQuestCommandDefData(questId)
            : QuestCommandDefData.FromQuestDefinition(null);

    private Godot.Collections.Array<String> StringNameArrayToStringArray(
        Godot.Collections.Array<StringName> values
    )
    {
        var result = new Godot.Collections.Array<String>();
        if (values == null)
            return result;
        foreach (var value in values)
            result.Add(value.ToString());
        return result;
    }

    private static IGameRuntimeQuestCommandPort ResolveWeakRef(
        WeakReference<IGameRuntimeQuestCommandPort> weakRef
    )
    {
        if (
            weakRef == null
            || !weakRef.TryGetTarget(out IGameRuntimeQuestCommandPort target)
        )
            return null;
        return target;
    }
}

internal readonly struct QuestAcceptEncounterBindingData
{
    public StringName ObjectiveId { get; }
    public StringName EncounterProfileId { get; }
    public string EncounterDisplayName { get; }
    public int EncounterGrowthStage { get; }

    internal QuestAcceptEncounterBindingData(
        StringName objectiveId,
        StringName encounterProfileId,
        string encounterDisplayName,
        int encounterGrowthStage
    )
    {
        ObjectiveId = objectiveId ?? new StringName("");
        EncounterProfileId = encounterProfileId ?? new StringName("");
        EncounterDisplayName = encounterDisplayName ?? "";
        EncounterGrowthStage = encounterGrowthStage;
    }
}

internal sealed class QuestCommandDefData
{
    private static readonly IReadOnlyList<QuestAcceptEncounterBindingData> EmptyEncounterBindings =
        System.Array.Empty<QuestAcceptEncounterBindingData>();

    public readonly bool Exists;
    public readonly string DisplayName;
    public readonly bool IsRepeatable;
    public readonly bool CanRestartAfterFailure;
    public readonly bool CanAbandon;
    public readonly IReadOnlyList<QuestAcceptEncounterBindingData> EncounterBindings;
    public readonly StringName AcceptEncounterProfileId;
    public readonly string AcceptEncounterDisplayName;
    public readonly int AcceptEncounterGrowthStage;
    public readonly bool MutatesWorldOnClaim;
    public bool HasAcceptEncounterBinding =>
        EncounterBindings.Count > 0 || AcceptEncounterProfileId != "";

    private QuestCommandDefData(
        bool exists,
        string displayName,
        bool isRepeatable,
        bool canRestartAfterFailure,
        bool canAbandon,
        IReadOnlyList<QuestAcceptEncounterBindingData> encounterBindings,
        bool mutatesWorldOnClaim
    )
    {
        Exists = exists;
        DisplayName = displayName ?? "";
        IsRepeatable = isRepeatable;
        CanRestartAfterFailure = canRestartAfterFailure;
        CanAbandon = canAbandon;
        EncounterBindings = encounterBindings ?? EmptyEncounterBindings;
        if (EncounterBindings.Count > 0)
        {
            QuestAcceptEncounterBindingData first = EncounterBindings[0];
            AcceptEncounterProfileId = first.EncounterProfileId;
            AcceptEncounterDisplayName = first.EncounterDisplayName;
            AcceptEncounterGrowthStage = first.EncounterGrowthStage;
        }
        else
        {
            AcceptEncounterProfileId = "";
            AcceptEncounterDisplayName = "";
            AcceptEncounterGrowthStage = 0;
        }
        MutatesWorldOnClaim = mutatesWorldOnClaim;
    }

    internal static QuestCommandDefData FromQuestDefinition(
        QuestDefinition questDefinition,
        bool mutatesWorldOnClaim = false
    )
    {
        if (questDefinition == null || questDefinition.QuestId == "")
        {
            return new QuestCommandDefData(
                exists: false,
                displayName: "",
                isRepeatable: false,
                canRestartAfterFailure: false,
                canAbandon: true,
                encounterBindings: EmptyEncounterBindings,
                mutatesWorldOnClaim: false
            );
        }
        List<QuestAcceptEncounterBindingData> bindings = null;
        foreach (QuestObjectiveDefinition objective in questDefinition.Objectives)
        {
            if (
                objective == null
                || objective.EncounterProfileId == null
                || objective.EncounterProfileId.IsEmpty
            )
                continue;
            bindings ??= new List<QuestAcceptEncounterBindingData>();
            bindings.Add(
                new QuestAcceptEncounterBindingData(
                    objective.ObjectiveId,
                    objective.EncounterProfileId,
                    objective.EncounterDisplayName,
                    objective.EncounterGrowthStage
                )
            );
        }
        return new QuestCommandDefData(
            exists: true,
            displayName: questDefinition.DisplayName.Trim(),
            isRepeatable: questDefinition.IsRepeatable,
            canRestartAfterFailure: questDefinition.CanRestartAfterFailure,
            canAbandon: questDefinition.CanAbandon,
            encounterBindings: bindings != null
                ? new ReadOnlyCollection<QuestAcceptEncounterBindingData>(bindings)
                : EmptyEncounterBindings,
            mutatesWorldOnClaim: mutatesWorldOnClaim
        );
    }
}

internal sealed class QuestProgressCommandPayloadData
{
    public bool IsValid { get; }
    public int WorldStep { get; }
    public bool HasTargetValue { get; }
    public int TargetValue { get; }
    public string ActionId { get; }
    public StringName MemberId { get; }
    public StringName EnemyTemplateId { get; }
    public string SettlementId { get; }
    public StringName SourceType { get; }
    public StringName SourceId { get; }

    private QuestProgressCommandPayloadData(
        bool isValid,
        int worldStep,
        bool hasTargetValue,
        int targetValue,
        string actionId,
        StringName memberId,
        StringName enemyTemplateId,
        string settlementId,
        StringName sourceType,
        StringName sourceId
    )
    {
        IsValid = isValid;
        WorldStep = worldStep;
        HasTargetValue = hasTargetValue;
        TargetValue = targetValue;
        ActionId = actionId ?? "";
        MemberId = memberId;
        EnemyTemplateId = enemyTemplateId;
        SettlementId = settlementId ?? "";
        SourceType = sourceType;
        SourceId = sourceId;
    }

    internal static QuestProgressCommandPayloadData FromDictionary(
        Dictionary payload,
        int defaultWorldStep
    )
    {
        if (payload == null || payload.Count == 0)
        {
            return new QuestProgressCommandPayloadData(
                defaultWorldStep >= 0,
                defaultWorldStep,
                false,
                0,
                "",
                "",
                "",
                "",
                "",
                ""
            );
        }

        int worldStep = defaultWorldStep;
        if (payload.ContainsKey("world_step"))
        {
            if (!TryReadInt(payload, "world_step", out worldStep))
                return Invalid();
        }
        if (worldStep < 0)
            return Invalid();

        bool hasTargetValue = payload.ContainsKey("target_value");
        int targetValue = 0;
        if (hasTargetValue)
        {
            if (!TryReadInt(payload, "target_value", out targetValue))
                return Invalid();
            if (targetValue <= 0)
                return Invalid();
        }

        if (payload.ContainsKey("action_id") && !IsStringField(payload, "action_id"))
            return Invalid();
        if (payload.ContainsKey("settlement_id") && !IsStringField(payload, "settlement_id"))
            return Invalid();
        if (payload.ContainsKey("member_id") && !IsStringField(payload, "member_id"))
            return Invalid();
        if (payload.ContainsKey("enemy_template_id") && !IsStringField(payload, "enemy_template_id"))
            return Invalid();
        if (payload.ContainsKey("source_type") && !IsStringField(payload, "source_type"))
            return Invalid();
        if (payload.ContainsKey("source_id") && !IsStringField(payload, "source_id"))
            return Invalid();

        return new QuestProgressCommandPayloadData(
            true,
            worldStep,
            hasTargetValue,
            targetValue,
            QuestCommandDataReader.ReadString(payload, "action_id"),
            QuestCommandDataReader.ReadStringName(payload, "member_id"),
            QuestCommandDataReader.ReadStringName(payload, "enemy_template_id"),
            QuestCommandDataReader.ReadString(payload, "settlement_id"),
            QuestCommandDataReader.ReadStringName(payload, "source_type"),
            QuestCommandDataReader.ReadStringName(payload, "source_id")
        );
    }

    internal static QuestProgressCommandPayloadData FromNamedArgs(
        IReadOnlyDictionary<string, string> namedArgs,
        int defaultWorldStep
    )
    {
        if (namedArgs == null || namedArgs.Count == 0)
        {
            return new QuestProgressCommandPayloadData(
                defaultWorldStep >= 0,
                defaultWorldStep,
                false,
                0,
                "",
                "",
                "",
                "",
                "",
                ""
            );
        }

        int worldStep = defaultWorldStep;
        if (namedArgs.TryGetValue("world_step", out string worldStepText))
        {
            if (!TryParseExactInt(worldStepText, out worldStep))
                return Invalid();
        }
        if (worldStep < 0)
            return Invalid();

        bool hasTargetValue = namedArgs.ContainsKey("target_value");
        int targetValue = 0;
        if (hasTargetValue)
        {
            if (!TryParseExactInt(namedArgs["target_value"], out targetValue))
                return Invalid();
            if (targetValue <= 0)
                return Invalid();
        }

        return new QuestProgressCommandPayloadData(
            true,
            worldStep,
            hasTargetValue,
            targetValue,
            ReadNamedArg(namedArgs, "action_id"),
            new StringName(ReadNamedArg(namedArgs, "member_id")),
            new StringName(ReadNamedArg(namedArgs, "enemy_template_id")),
            ReadNamedArg(namedArgs, "settlement_id"),
            new StringName(ReadNamedArg(namedArgs, "source_type")),
            new StringName(ReadNamedArg(namedArgs, "source_id"))
        );
    }

    internal QuestProgressEventContextData BuildContextData() =>
        new()
        {
            ActionId = ActionId,
            MemberId = MemberId,
            EnemyTemplateId = EnemyTemplateId,
            SettlementId = SettlementId,
            SourceType = SourceType,
            SourceId = SourceId,
        };

    private static QuestProgressCommandPayloadData Invalid() =>
        new(false, -1, false, 0, "", "", "", "", "", "");

    private static string ReadNamedArg(IReadOnlyDictionary<string, string> namedArgs, string key) =>
        namedArgs != null && namedArgs.TryGetValue(key, out string value) ? value ?? "" : "";

    private static bool TryParseExactInt(string text, out int result) =>
        int.TryParse(text ?? "", out result);

    private static bool TryReadInt(Dictionary data, string key, out int result)
    {
        if (!QuestCommandDataReader.TryGetValue(data, key, out Variant value))
        {
            result = 0;
            return false;
        }
        if (value.VariantType != Variant.Type.Int)
        {
            result = 0;
            return false;
        }
        result = value.AsInt32();
        return true;
    }

    private static bool IsStringField(Dictionary data, string key)
    {
        if (!QuestCommandDataReader.TryGetValue(data, key, out Variant value))
            return false;
        return value.VariantType == Variant.Type.String;
    }
}

internal static class QuestCommandDataReader
{
    internal static int ReadInt(GDictionary data, string key)
    {
        if (!TryGet(data, key, out Variant value))
            return 0;
        return value.VariantType == Variant.Type.Int ? value.AsInt32() : 0;
    }

    internal static string ReadString(GDictionary data, string key)
    {
        if (!TryGet(data, key, out Variant value))
            return "";
        return value.VariantType switch
        {
            Variant.Type.String => value.AsString(),
            _ => "",
        };
    }

    internal static string ReadTrimmedString(GDictionary data, string key) =>
        ReadString(data, key).Trim();

    internal static StringName ReadStringName(GDictionary data, string key)
    {
        if (!TryGet(data, key, out Variant value))
            return "";
        return value.VariantType switch
        {
            Variant.Type.String => new StringName(value.AsString()),
            _ => new StringName(""),
        };
    }

    internal static GArray ReadArray(GDictionary data, string key)
    {
        if (!TryGet(data, key, out Variant value))
            return new GArray();
        return value.VariantType == Variant.Type.Array ? value.AsGodotArray() : new GArray();
    }

    internal static bool ContainsStringName(GArray values, StringName target)
    {
        if (values == null || target == "")
            return false;
        foreach (Variant value in values)
        {
            if (value.VariantType == Variant.Type.StringName && value.AsStringName() == target)
                return true;
            if (value.VariantType == Variant.Type.String && new StringName(value.AsString()) == target)
                return true;
        }
        return false;
    }

    internal static System.Collections.Generic.IEnumerable<GDictionary> ReadDictionaryItems(
        GArray values
    )
    {
        if (values == null)
            yield break;
        foreach (Variant value in values)
        {
            if (value.VariantType == Variant.Type.Dictionary)
                yield return value.AsGodotDictionary();
        }
    }

    private static bool TryGet(GDictionary data, string key, out Variant value)
    {
        value = default;
        if (data == null || string.IsNullOrEmpty(key))
        {
            return false;
        }
        if (data.ContainsKey(key))
        {
            value = data[key];
            return true;
        }
        return false;
    }

    internal static bool TryGetValue(GDictionary data, string key, out Variant value) =>
        TryGet(data, key, out value);
}
