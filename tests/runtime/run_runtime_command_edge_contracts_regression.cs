using System;
using System.Collections.Generic;
using Godot;

// Exercises submit/claim transaction outcomes through the typed quest command boundary.
public partial class run_runtime_command_edge_contracts_regression : LifecycleTestSceneTree
{
    private static readonly StringName QuestId = "runtime_edge_quest";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            AssertFailedSubmitRollsBack();
            AssertFailedClaimRollsBack();
            AssertSuccessfulTransactionsAndCommitFailure();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected quest transaction contract failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Quest command transaction contracts regression"));
        }
    }

    private void AssertFailedSubmitRollsBack()
    {
        var port = new RecordingQuestPort();
        var handler = new GameRuntimeQuestCommandHandler();
        try
        {
            handler.Setup(port);
            port.SubmitResult = QuestSubmitItemResultData.Failed(
                "submit_item_missing_inventory", "objective", "edge_item", targetValue: 5, requiredQuantity: 3
            );
            RuntimeCommandResult result = handler.CommandSubmitQuestItemTyped(QuestId, "objective");
            _test.False(result.Ok, "A rejected submit is reported to the caller.");
            _test.Eq(result.Code, RuntimeCommandCode.InvalidState, "A rejected submit uses InvalidState.");
            _test.Eq(port.RollbackCount, 1, "A rejected submit restores its captured transaction.");
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void AssertFailedClaimRollsBack()
    {
        var port = new RecordingQuestPort();
        var handler = new GameRuntimeQuestCommandHandler();
        try
        {
            handler.Setup(port);
            port.ClaimResult = QuestClaimResultData.Failed("quest_not_claimable");
            RuntimeCommandResult result = handler.CommandClaimQuestTyped(QuestId);
            _test.False(result.Ok, "A rejected claim is reported to the caller.");
            _test.Eq(result.Code, RuntimeCommandCode.InvalidState, "A rejected claim uses InvalidState.");
            _test.Eq(port.RollbackCount, 1, "A rejected claim restores its captured transaction.");
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void AssertSuccessfulTransactionsAndCommitFailure()
    {
        var port = new RecordingQuestPort();
        var handler = new GameRuntimeQuestCommandHandler();
        try
        {
            handler.Setup(port);
            port.SubmitResult = QuestSubmitItemResultData.Success(
                "edge_item", "objective", 2, 2, 2, Array.Empty<StringName>(), new[] { QuestId },
                Array.Empty<StringName>(), Array.Empty<StringName>()
            );
            _test.True(
                handler.CommandSubmitQuestItemTyped(QuestId, "objective").Ok,
                "A successful item submission commits."
            );

            port.ClaimResult = QuestClaimResultData.Success(
                7,
                new[]
                {
                    (IReadOnlyDictionary<string, object>)new Dictionary<string, object>
                    {
                        ["quantity"] = 2L,
                        ["display_name"] = new StringName("Edge Item"),
                    },
                },
                Array.Empty<IReadOnlyDictionary<string, object>>()
            );
            _test.True(handler.CommandClaimQuestTyped(QuestId).Ok, "A valid reward claim commits.");

            port.CommitSucceeds = false;
            RuntimeCommandResult failedCommit = handler.CommandClaimQuestTyped(QuestId);
            _test.False(failedCommit.Ok, "A failed quest commit is reported to the caller.");
            _test.Eq(
                failedCommit.Code,
                RuntimeCommandCode.PersistenceFailure,
                "A failed quest commit has a stable persistence code."
            );
            _test.Eq(port.RollbackCount, 1, "A failed quest commit restores the captured transaction.");
        }
        finally
        {
            handler.Dispose();
        }
    }

    private sealed class RecordingQuestPort : IGameRuntimeQuestCommandPort
    {
        internal bool CommitSucceeds { get; set; } = true;
        internal int RollbackCount { get; private set; }
        internal QuestSubmitItemResultData SubmitResult { get; set; } = QuestSubmitItemResultData.Failed("unused");
        internal QuestClaimResultData ClaimResult { get; set; } = QuestClaimResultData.Failed("unused");

        public bool IsAvailable() => true;
        public QuestCommandDefData GetQuestCommandDefData(StringName questId) => QuestCommandDefData.FromQuestDefinition(new QuestDefinition(
            QuestId, "Runtime Edge Quest", "Runtime command edge fixture.", "runtime_provider",
            Array.Empty<StringName>(), Array.Empty<QuestAcceptRequirementDefinition>(),
            Array.Empty<QuestObjectiveDefinition>(), Array.Empty<QuestRewardDefinition>(), false, "runtime",
            new[] { new StringName("runtime") }, "", "", "", ""
        ));
        public QuestCommandStateData GetQuestCommandStateData(StringName questId) => default;
        public RuntimeCommandResult ValidateQuestAccess(StringName questId, bool accepting) => RuntimeCommandResult.Success();
        public int GetWorldStep() => 3;
        public string GetItemDisplayName(StringName itemId) => $"Item<{itemId}>";
        public bool AcceptQuestAndSyncParty(StringName questId, bool allowReaccept) => true;
        public bool AbandonQuestAndSyncParty(StringName questId) => true;
        public RuntimeTransactionRollbackState CaptureQuestRollbackState(RuntimeTransaction transaction) => null;
        public QuestAcceptEncounterSpawnResult TryAddQuestAcceptEncounter(StringName questId, StringName encounterProfileId, string encounterDisplayName, int encounterGrowthStage, StringName encounterAnchorId = default) => QuestAcceptEncounterSpawnResult.ExistingAnchor(encounterAnchorId);
        public void RemoveQuestAcceptEncounter(StringName encounterAnchorId) { }
        public bool HasQuestAcceptEncounters(StringName questId) => false;
        public int RemoveAllQuestAcceptEncounters(StringName questId) => 0;
        public RuntimeCommitResult CommitQuestTransaction(RuntimeTransaction transaction, StringName reason) => CommitSucceeds ? new RuntimeCommitResult() : new RuntimeCommitResult { CommitError = (int)Error.Failed };
        public void RollbackQuestTransaction(RuntimeTransaction transaction, RuntimeTransactionRollbackState rollbackState) => RollbackCount++;
        public QuestProgressApplyResultData ApplyDirectQuestProgressAndSyncParty(StringName questId, StringName objectiveId, int progressDelta, QuestProgressCommandPayloadData progressPayload) => new();
        public bool CompleteQuestAndSyncParty(StringName questId) => true;
        public QuestSubmitItemResultData SubmitItemObjectiveAndSyncParty(StringName questId, StringName objectiveId) => SubmitResult;
        public QuestClaimResultData ClaimQuestRewardAndSyncParty(StringName questId) => ClaimResult;
        public Error PersistQuestPartyState() => Error.Ok;
        public void UpdateStatus(string message) { }
    }
}
