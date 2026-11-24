using Godot;

// Quest-command application port. It exposes detached quest facts and semantic mutations,
// never the facade's PartyState, content catalog, or CharacterManagementModule owners.
internal interface IGameRuntimeQuestCommandPort
{
    bool IsAvailable();

    QuestCommandDefData GetQuestCommandDefData(StringName questId);

    QuestCommandStateData GetQuestCommandStateData(StringName questId);

    RuntimeCommandResult ValidateQuestAccess(StringName questId, bool accepting);

    int GetWorldStep();

    string GetItemDisplayName(StringName itemId);

    bool AcceptQuestAndSyncParty(StringName questId, bool allowReaccept);

    bool AbandonQuestAndSyncParty(StringName questId);

    RuntimeTransactionRollbackState CaptureQuestRollbackState(
        RuntimeTransaction transaction
    );

    QuestAcceptEncounterSpawnResult TryAddQuestAcceptEncounter(
        StringName questId,
        StringName encounterProfileId,
        string encounterDisplayName,
        int encounterGrowthStage,
        StringName encounterAnchorId = default
    );

    void RemoveQuestAcceptEncounter(StringName encounterAnchorId);

    bool HasQuestAcceptEncounters(StringName questId);

    int RemoveAllQuestAcceptEncounters(StringName questId);

    RuntimeCommitResult CommitQuestTransaction(RuntimeTransaction transaction, StringName reason);

    void RollbackQuestTransaction(
        RuntimeTransaction transaction,
        RuntimeTransactionRollbackState rollbackState
    );

    QuestProgressApplyResultData ApplyDirectQuestProgressAndSyncParty(
        StringName questId,
        StringName objectiveId,
        int progressDelta,
        QuestProgressCommandPayloadData progressPayload
    );

    bool CompleteQuestAndSyncParty(StringName questId);

    QuestSubmitItemResultData SubmitItemObjectiveAndSyncParty(
        StringName questId,
        StringName objectiveId
    );

    QuestClaimResultData ClaimQuestRewardAndSyncParty(StringName questId);

    Error PersistQuestPartyState();

    void UpdateStatus(string message);
}

internal readonly struct QuestAcceptEncounterSpawnResult
{
    internal bool Ok { get; }
    internal bool Added { get; }
    internal StringName EncounterAnchorId { get; }
    internal string Message { get; }
    internal Vector2I WorldCoord { get; }
    internal bool HasWorldCoord { get; }

    private QuestAcceptEncounterSpawnResult(
        bool ok,
        bool added,
        StringName encounterAnchorId,
        string message,
        Vector2I worldCoord,
        bool hasWorldCoord
    )
    {
        Ok = ok;
        Added = added;
        EncounterAnchorId = encounterAnchorId;
        Message = message ?? "";
        WorldCoord = worldCoord;
        HasWorldCoord = hasWorldCoord;
    }

    internal static QuestAcceptEncounterSpawnResult AddedAnchor(StringName encounterAnchorId) =>
        new(true, true, encounterAnchorId, "", Vector2I.Zero, false);

    internal static QuestAcceptEncounterSpawnResult AddedAnchor(
        StringName encounterAnchorId,
        Vector2I worldCoord
    ) => new(true, true, encounterAnchorId, "", worldCoord, true);

    internal static QuestAcceptEncounterSpawnResult ExistingAnchor(
        StringName encounterAnchorId
    ) => new(true, false, encounterAnchorId, "", Vector2I.Zero, false);

    internal static QuestAcceptEncounterSpawnResult ExistingAnchor(
        StringName encounterAnchorId,
        Vector2I worldCoord
    ) => new(true, false, encounterAnchorId, "", worldCoord, true);

    internal static QuestAcceptEncounterSpawnResult Failure(string message) =>
        new(false, false, "", message, Vector2I.Zero, false);
}

internal readonly struct QuestCommandStateData
{
    internal bool IsActive { get; }
    internal bool IsClaimable { get; }
    internal bool IsCompleted { get; }
    internal bool IsFailed { get; }

    internal QuestCommandStateData(
        bool isActive,
        bool isClaimable,
        bool isCompleted,
        bool isFailed
    )
    {
        IsActive = isActive;
        IsClaimable = isClaimable;
        IsCompleted = isCompleted;
        IsFailed = isFailed;
    }
}
