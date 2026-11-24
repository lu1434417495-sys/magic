using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

[GlobalClass]
public partial class GameSession : Node, IApplicationShutdownParticipant, IDisposable
{
    private const string ApplicationShutdownParticipantId = "game-session";
    private const int ApplicationShutdownOrder = 0;
    private const int SaveVersion = SaveSchemaVersions.SaveVersion;
    internal static int CurrentSaveVersion => SaveVersion;
    private const int SaveIndexVersion = SaveSchemaVersions.SaveIndexVersion;
    private const int MaxActiveMemberCount = PartyRosterRules.MaxActiveMemberCount;
    private static readonly int SaveFileCompressionMode = (int)FileAccess.CompressionMode.Zstd;

    private static readonly string[] ContentValidationDomainOrder =
    {
        "progression",
        "battle_special_profile",
        "item",
        "recipe",
        "enemy",
        "world",
        "quest",
    };

    private sealed class ContentValidationDomainSnapshotData
    {
        public List<string> Errors { get; } = new();

        public bool Ok => Errors.Count == 0;

        public int ErrorCount => Errors.Count;

        public Dictionary<string, object> BuildSnapshotPlain()
        {
            var errors = new List<object>();
            foreach (string error in Errors)
                errors.Add(error);
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["ok"] = Ok,
                ["error_count"] = ErrorCount,
                ["errors"] = errors,
            };
        }
    }

    private sealed class ContentValidationSnapshotData
    {
        public Dictionary<string, ContentValidationDomainSnapshotData> Domains { get; } =
            new(StringComparer.Ordinal);

        public int ErrorCount
        {
            get
            {
                int errorCount = 0;
                foreach (string domainId in ContentValidationDomainOrder)
                {
                    if (Domains.TryGetValue(domainId, out ContentValidationDomainSnapshotData domain))
                        errorCount += domain?.ErrorCount ?? 0;
                }
                return errorCount;
            }
        }

        public bool Ok => ErrorCount == 0;

        public IEnumerable<string> EnumerateDomainErrors(string domainId)
        {
            if (!Domains.TryGetValue(domainId, out ContentValidationDomainSnapshotData domain))
                return Array.Empty<string>();
            if (domain == null)
                return Array.Empty<string>();
            return domain.Errors;
        }

        public Dictionary<string, object> BuildSnapshotPlain()
        {
            var domainSnapshots = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (string domainId in ContentValidationDomainOrder)
            {
                domainSnapshots[domainId] = Domains.TryGetValue(
                    domainId,
                    out ContentValidationDomainSnapshotData domain
                )
                    ? domain?.BuildSnapshotPlain()
                        ?? new Dictionary<string, object>(StringComparer.Ordinal)
                    : new Dictionary<string, object>(StringComparer.Ordinal);
            }
            var domainOrder = new List<object>();
            foreach (string domainId in ContentValidationDomainOrder)
                domainOrder.Add(domainId);
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["ok"] = Ok,
                ["error_count"] = ErrorCount,
                ["domain_order"] = domainOrder,
                ["domains"] = domainSnapshots,
            };
        }
    }

    private readonly struct SaveIndexFileSignature
    {
        public static SaveIndexFileSignature Missing => new(false, -1, -1, "");

        public SaveIndexFileSignature(
            bool exists,
            int modifiedTime,
            int size,
            string fingerprint
        )
        {
            Exists = exists;
            ModifiedTime = modifiedTime;
            Size = size;
            Fingerprint = fingerprint ?? "";
        }

        public bool Exists { get; }
        public int ModifiedTime { get; }
        public int Size { get; }
        public string Fingerprint { get; }

        public bool Matches(SaveIndexFileSignature other) =>
            Exists == other.Exists
            && ModifiedTime == other.ModifiedTime
            && Size == other.Size
            && string.Equals(Fingerprint, other.Fingerprint, StringComparison.Ordinal);
    }

    private static readonly StringName WorldEquipmentInstanceSerialKey =
        "next_equipment_instance_serial";
    private static readonly StringName SaveDirtyScopeWorldData = "world_data";
    private static readonly StringName SaveDirtyScopePlayerCoord = "player_coord";
    private static readonly StringName SaveDirtyScopePlayerFactionId = "player_faction_id";
    private static readonly StringName SaveDirtyScopePartyState = "party_state";
    private static readonly StringName SaveDirtyScopePostDecodeRepair = "post_decode_repair";
    private static readonly StringName SaveDirtyScopeBattleLockedSave = "battle_locked_save";

    internal string _active_save_id = "";
    internal string _active_save_path = "";
    private readonly Dictionary<string, object> _activeSaveMeta = new(StringComparer.Ordinal);
    internal StringName _world_generation_id = "";
    internal WorldGenerationDefinition _generation_definition;
    private StringName _bound_world_generation_id = "";
    private WorldGenerationDefinition _bound_generation_definition;
    private readonly Dictionary<string, object> _worldData = new(StringComparer.Ordinal);
    internal Vector2I _player_coord = Vector2I.Zero;
    internal string _player_faction_id = "player";
    internal PartyState _party_state = new();

    // 读档/重置/还原替换掉的队伍图仍可能被尚未重新 adopt 的 runtime 持有；
    // 这些图只读不写回，SetPartyState 拒绝提交它们，避免旧队伍覆盖新状态。
    private readonly ConditionalWeakTable<PartyState, object> _retiredPartyStates = new();
    private static readonly object RetiredPartyStateMarker = new();
    internal bool _has_active_world;
    private bool _battle_save_lock_enabled;
    private bool _battle_save_dirty;
    private bool _runtime_save_dirty;
    private StringNameList _runtime_save_dirty_scopes = new();
    private int _last_save_error = (int)Error.Ok;
    private StringName _last_save_error_reason = "";
    private StringName _pending_load_error_reason = "";
    private bool _post_decode_save_pending;
    private StringNameList _post_decode_save_reasons = new();

    private ContentSnapshot _contentSnapshot;
    private ProcessContentHost _contentBorrowerHost;
    private string _contentBorrowerId = "";
    internal GameRoot _game_root = new();
    private ContentValidationSnapshotData _contentValidationSnapshotData = new();

    public SaveSerializer _save_serializer = new();
    private readonly GameSessionPersistenceOptions _persistenceOptions;
    private SaveRepository _save_repository;
    private GameLogService _log_service = new();
    private IGameLogSink _log_sink;
    private bool _disposed;
    private bool _contentBindingEstablished;
    private bool _ownedRuntimeResourcesDisposed;
    private ApplicationLifetimeCoordinator _applicationLifetimeCoordinator;

    private List<Dictionary<string, object>> _saveIndexEntriesCache = new();
    private bool _saveIndexCacheValid;
    private SaveIndexFileSignature _saveIndexCacheSignature = SaveIndexFileSignature.Missing;

    public bool fail_payload_write;
    public bool fail_index_write;
    internal int persist_game_state_attempt_count;

    public GameSession()
        : this(GameSessionPersistenceOptions.Production)
    {
    }

    internal GameSession(GameSessionPersistenceOptions persistenceOptions)
    {
        ArgumentNullException.ThrowIfNull(persistenceOptions);
        ArgumentException.ThrowIfNullOrWhiteSpace(persistenceOptions.SaveDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(persistenceOptions.SaveIndexPath);

        _persistenceOptions = persistenceOptions;
        EnsureGameRoot();
        _save_serializer.Setup(
            SaveVersion,
            SaveIndexVersion,
            MaxActiveMemberCount
        );
        _save_repository = BuildSaveRepository();

        _log_sink = new GameSessionLogSink(this);
        GameLog.AddSink(_log_sink);
    }

    internal void BindContent(ContentSnapshot snapshot)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(snapshot);
        if (_contentBindingEstablished)
            throw new InvalidOperationException("GameSession content is already bound.");

        GameRoot gameRoot = EnsureGameRoot();
        try
        {
            gameRoot.BindSnapshot(this, snapshot);
            _contentSnapshot = snapshot;
            _contentBindingEstablished = true;
            RefreshContentValidationSnapshotState();
            ReportContentValidationErrors();
        }
        catch
        {
            ClearContentBindingForRetry(snapshot);
            throw;
        }
    }

    internal void BindContentBorrower(ProcessContentHost host, string borrowerId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(host);
        if (string.IsNullOrWhiteSpace(borrowerId))
            throw new ArgumentException("Content borrower ID is required.", nameof(borrowerId));
        if (_contentSnapshot == null || !ReferenceEquals(host.GetSnapshot(), _contentSnapshot))
        {
            throw new InvalidOperationException(
                "GameSession may only release the process host snapshot it currently borrows."
            );
        }
        if (_contentBorrowerHost != null || _contentBorrowerId.Length != 0)
            throw new InvalidOperationException("GameSession content borrower is already bound.");

        _contentBorrowerHost = host;
        _contentBorrowerId = borrowerId;
    }

    internal void RollBackFailedContentAttachment(
        ContentSnapshot snapshot,
        ProcessContentHost host,
        string borrowerId,
        ApplicationLifetimeCoordinator coordinator
    )
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(coordinator);

        if (ReferenceEquals(_applicationLifetimeCoordinator, coordinator))
            _applicationLifetimeCoordinator = null;
        if (
            ReferenceEquals(_contentBorrowerHost, host)
            && string.Equals(_contentBorrowerId, borrowerId, StringComparison.Ordinal)
        )
        {
            _contentBorrowerHost = null;
            _contentBorrowerId = "";
        }
        ClearContentBindingForRetry(snapshot);
    }

    private void ClearContentBindingForRetry(ContentSnapshot expectedSnapshot)
    {
        if (!ReferenceEquals(_contentSnapshot, expectedSnapshot))
            return;

        _game_root?.ClearSnapshotBindingForRetry();
        _contentSnapshot = null;
        _contentBindingEstablished = false;
        _contentValidationSnapshotData = new ContentValidationSnapshotData();
    }

    internal bool IsClosed => _disposed;

    internal void BindApplicationLifetimeCoordinator(
        ApplicationLifetimeCoordinator coordinator
    )
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        if (
            _applicationLifetimeCoordinator != null
            && !ReferenceEquals(_applicationLifetimeCoordinator, coordinator)
        )
        {
            throw new InvalidOperationException(
                "GameSession is already attached to another lifetime coordinator."
            );
        }
        _applicationLifetimeCoordinator = coordinator;
    }

    internal long GetContentSnapshotEpoch() => RequireContentSnapshot().Epoch;

    private ContentSnapshot RequireContentSnapshot() =>
        _contentSnapshot
        ?? throw new InvalidOperationException(
            "GameSession content must be explicitly bound before runtime use."
        );

    private void ReleaseContentBorrower()
    {
        ProcessContentHost host = _contentBorrowerHost;
        string borrowerId = _contentBorrowerId;
        _contentBorrowerHost = null;
        _contentBorrowerId = "";
        if (host == null || borrowerId.Length == 0)
            return;
        host.UnregisterSnapshotBorrower(borrowerId);
    }

    string IApplicationShutdownParticipant.ShutdownParticipantId =>
        ApplicationShutdownParticipantId;

    ApplicationShutdownParticipantStage IApplicationShutdownParticipant.ShutdownStage =>
        ApplicationShutdownParticipantStage.Session;

    int IApplicationShutdownParticipant.ShutdownOrder => ApplicationShutdownOrder;

    ValueTask IApplicationShutdownParticipant.CloseForApplicationShutdownAsync(
        ShutdownReport report
    )
    {
        CloseNormal();
        return ValueTask.CompletedTask;
    }

    public override void _Ready()
    {
        SceneTree tree = GetTree();
        if (!ReferenceEquals(tree.Root.GetNodeOrNull<GameSession>("GameSession"), this))
            return;

        _applicationLifetimeCoordinator = tree.Root.GetNodeOrNull<ApplicationLifetimeCoordinator>(
            "ApplicationLifetimeCoordinator"
        );
        if (_applicationLifetimeCoordinator == null)
        {
            throw new InvalidOperationException(
                "The canonical GameSession owner requires ApplicationLifetimeCoordinator."
            );
        }

        if (!_applicationLifetimeCoordinator.CanAttachSession)
            return;

        _applicationLifetimeCoordinator.AttachSession(this);
    }

    public new void Dispose()
    {
        CloseNormal();
        if (GodotObject.IsInstanceValid(this))
            Free();
    }

    void IDisposable.Dispose() => Dispose();

    public override void _ExitTree() => CloseNormal();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseNormal();
        }
        base.Dispose(disposing);
    }

    internal void CloseNormal()
    {
        if (_disposed)
        {
            UnregisterApplicationShutdownParticipant();
            ReleaseContentBorrower();
            return;
        }
        _disposed = true;
        UnregisterApplicationShutdownParticipant();
        ReplacePartyStateOutOfBand(null);
        DisposeOwnedRuntimeResources();
        Volatile.Write(ref _log_service, null);
        RemoveLogSink();
    }

    private void UnregisterApplicationShutdownParticipant()
    {
        ApplicationLifetimeCoordinator coordinator = _applicationLifetimeCoordinator;
        _applicationLifetimeCoordinator = null;
        if (coordinator == null || !GodotObject.IsInstanceValid(coordinator))
            return;

        coordinator.UnregisterParticipant(this);
        coordinator.NotifySessionClosed(this);
    }

    private void RemoveLogSink()
    {
        if (_log_sink != null)
        {
            GameLog.RemoveSink(_log_sink);
            _log_sink = null;
        }
    }

    internal void DisposeOwnedRuntimeResources()
    {
        if (_ownedRuntimeResourcesDisposed)
            return;
        _ownedRuntimeResourcesDisposed = true;
        _game_root?.Dispose();
        _game_root = null;
        ClearSessionGodotObjectReferences();
        _contentSnapshot = null;
        ReleaseContentBorrower();
    }

    /// 队伍是 plain C# 图，替换时直接交给 GC，不清空其集合：仍持有旧图的读者看到的是
    /// 完整的旧快照，而不是被掏空的壳。旧图只登记为 retired，拒绝被写回。
    private void ReplacePartyStateOutOfBand(PartyState next)
    {
        PartyState previous = _party_state;
        _party_state = next;
        if (previous != null && !ReferenceEquals(previous, next))
            _retiredPartyStates.AddOrUpdate(previous, RetiredPartyStateMarker);
    }

    private void ClearSessionGodotObjectReferences()
    {
        _generation_definition = null;
        _bound_generation_definition = null;
        _bound_world_generation_id = "";
        _contentValidationSnapshotData = new ContentValidationSnapshotData();
    }

    public int EnsureWorldReady(StringName world_generation_id)
    {
        int contentValidationError = RequireContentValidationForRuntime("ensure_world_ready");
        if (contentValidationError != (int)Error.Ok)
            return contentValidationError;
        if (_has_active_world && _world_generation_id == world_generation_id)
            return (int)Error.Ok;
        if (TryLoadGameState(world_generation_id))
            return (int)Error.Ok;
        return StartNewGame(world_generation_id);
    }

    private GameRoot EnsureGameRoot()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ownedRuntimeResourcesDisposed)
        {
            throw new ObjectDisposedException(
                nameof(GameRoot),
                "GameSession owned runtime resources have already been released."
            );
        }
        if (_game_root == null)
        {
            _game_root = new GameRoot();
        }
        return _game_root;
    }

    public int StartNewGame(StringName world_generation_id)
    {
        return CreateNewSave(world_generation_id, "", "世界", null);
    }

    public int CreateNewSave(StringName world_generation_id)
    {
        return CreateNewSave(world_generation_id, "", "", null);
    }

    public int CreateNewSave(StringName world_generation_id, StringName preset_id)
    {
        return CreateNewSave(world_generation_id, preset_id, "", null);
    }

    public int CreateNewSave(
        StringName world_generation_id,
        StringName preset_id,
        string preset_name
    )
    {
        return CreateNewSave(world_generation_id, preset_id, preset_name, null);
    }

    public int CreateNewSave(
        StringName world_generation_id,
        StringName preset_id,
        string preset_name,
        GDictionary character_creation_payload
    )
        => CreateNewSaveCore(world_generation_id, preset_id, preset_name,
            character_creation_payload, new SealedNewGameSubmission(), null);

    private int CreateNewSaveCore(
        StringName world_generation_id,
        StringName preset_id,
        string preset_name,
        GDictionary character_creation_payload,
        SealedNewGameSubmission submission,
        CharacterCreationDraft draft
    )
    {
        if (submission.IsPersisted)
            return _active_save_id == submission.SaveId ? (int)Error.Ok : (int)Error.AlreadyExists;
        if (submission.Baseline != null)
        {
            world_generation_id = submission.WorldId;
            preset_id = submission.PresetId;
            preset_name = submission.PresetName;
        }
        int contentValidationError = RequireContentValidationForRuntime("create_new_save");
        if (contentValidationError != (int)Error.Ok)
            return contentValidationError;

        if (world_generation_id == "")
        {
            throw new InvalidOperationException(
                "GameSession requires a world generation ID."
            );
        }

        WorldGenerationDefinition generationDefinition = ResolveBoundGenerationDefinition(
            world_generation_id
        );
        if (generationDefinition == null)
            return (int)Error.CantOpen;

        using GodotProjectionLease<GDictionary> previousRuntimeStateLease =
            CaptureRuntimeStateLease();
        GDictionary previousRuntimeState = previousRuntimeStateLease.Value;
        WorldGenerationDefinition previousGenerationDefinition = _generation_definition;

        bool keepPreparedState = false;
        try
        {
            if (submission.Baseline == null)
            {
                int prepareError = PrepareNewWorld(world_generation_id, generationDefinition);
                if (prepareError != (int)Error.Ok)
                {
                    return prepareError;
                }

                int characterCreationError = ApplyCharacterCreationPayloadToMainCharacter(
                    character_creation_payload
                );
                if (characterCreationError != (int)Error.Ok)
                {
                    return characterCreationError;
                }

                int uniqueEquipmentError = InitializeNewWorldUniqueEquipmentPool();
                if (uniqueEquipmentError != (int)Error.Ok)
                {
                    return uniqueEquipmentError;
                }

                // Freeze the validated world/identity before the first draw. Rebuilding a
                // failed grant always begins here, with identical world and instance IDs.
                submission.WorldId = world_generation_id;
                submission.PresetId = preset_id;
                submission.PresetName = preset_name;
                submission.Baseline = CaptureRuntimeStateSnapshotPlain();
                draft?.Seal();
                SealStartingBoon(submission);
            }
            else
            {
                using var baselineLease = RuntimePlainPayload.ProjectDictionaryLease(
                    submission.Prepared ?? submission.Baseline, "new_game_retry",
                    LifetimeDomain.Request, "GameSession.NewGameRetry");
                RestoreRuntimeState(baselineLease.Value, generationDefinition);
            }

            if (submission.Prepared == null)
            {
                int startingLoadoutError = GrantStartingBoon(submission);
                if (startingLoadoutError == (int)Error.Ok)
                    startingLoadoutError = FinalizeNewPartyCharacterCreation(submission);
                if (startingLoadoutError != (int)Error.Ok)
                {
                    return startingLoadoutError;
                }

                int timestamp = (int)Time.GetUnixTimeFromSystem();
                string saveId = GenerateUniqueSaveId(timestamp);
                if (string.IsNullOrEmpty(saveId))
                {
                    throw new InvalidOperationException(
                        "GameSession failed to allocate a unique save id."
                    );
                }

                _active_save_id = saveId;
                _active_save_path = BuildSaveFilePath(saveId);
                string resolvedPresetName = ResolvePresetName(
                    preset_id,
                    world_generation_id,
                    preset_name
                );
                ReplaceActiveSaveMetaPlain(BuildSaveMetaPlain(
                    saveId,
                    saveId,
                    world_generation_id,
                    preset_id,
                    resolvedPresetName,
                    generationDefinition.GetWorldSizeCells(),
                    timestamp,
                    timestamp
                ));
                RotateLogSession();
                submission.SaveId = saveId;
                submission.Prepared = CaptureRuntimeStateSnapshotPlain();
            }

            int persistError = _newGamePersistFailureForTests ? (int)Error.CantCreate : PersistGameState();
            if (persistError == (int)Error.Ok)
            {
                keepPreparedState = true;
                submission.IsPersisted = true;
                draft?.MarkConsumed();
                LogSessionInfo(
                    "session.save.create.ok",
                    "已创建新存档。",
                    StringifyPlainContext(
                        new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            ["save_id"] = _active_save_id,
                            ["world_generation_id"] = world_generation_id.ToString(),
                            ["preset_id"] = preset_id.ToString(),
                            ["preset_name"] = preset_name,
                        },
                        "GameSession.session.save.create.ok"
                    )
                );
            }
            return persistError;
        }
        finally
        {
            if (!keepPreparedState)
                RestoreRuntimeState(previousRuntimeState, previousGenerationDefinition);
        }
    }

    internal List<Dictionary<string, object>> ListSaveSlotsPlain() =>
        LoadSaveIndexEntriesPlain();

    internal List<Dictionary<string, object>> PeekSaveSlotsPlain() =>
        PeekSaveIndexEntriesPlain();

    public int LoadSave(string save_id)
    {
        if (!_save_serializer.IsValidSaveIdToken(save_id))
            return (int)Error.InvalidParameter;
        int contentValidationError = RequireContentValidationForRuntime("load_save");
        if (contentValidationError != (int)Error.Ok)
            return contentValidationError;

        Dictionary<string, object> saveMeta = GetSaveMetaByIdPlain(save_id);
        if (saveMeta.Count == 0)
            return (int)Error.DoesNotExist;

        string savePath = BuildSaveFilePath(save_id);
        int readError = ReadSavePayload(
            savePath,
            out Dictionary<string, object> plainPayload
        );
        if (readError != (int)Error.Ok)
        {
            if (readError == (int)Error.DoesNotExist)
                RemoveMissingSaveMetaPlain(save_id);
            return readError;
        }

        if (plainPayload.Count == 0)
        {
            throw new InvalidOperationException(
                $"GameSession loaded an invalid payload from {savePath}."
            );
        }
        if (
            !plainPayload.TryGetValue("world_generation_id", out object generationIdValue)
            || generationIdValue is not string worldGenerationIdText
        )
        {
            throw new InvalidOperationException(
                $"Save slot {save_id} is missing world_generation_id."
            );
        }

        StringName worldGenerationId = new(worldGenerationIdText.Trim());
        if (worldGenerationId == "")
        {
            throw new InvalidOperationException(
                $"Save slot {save_id} is missing world_generation_id."
            );
        }

        WorldGenerationDefinition generationDefinition = ResolveBoundGenerationDefinition(
            worldGenerationId
        );
        if (generationDefinition == null)
            return (int)Error.CantOpen;

        using GodotProjectionLease<GDictionary> previousRuntimeStateLease =
            CaptureRuntimeStateLease();
        GDictionary previousRuntimeState = previousRuntimeStateLease.Value;
        WorldGenerationDefinition previousGenerationDefinition = _generation_definition;
        _pending_load_error_reason = "";
        int loadError = LoadCurrentPayload(
            plainPayload,
            worldGenerationId,
            generationDefinition,
            saveMeta
        );
        if (loadError == (int)Error.Ok)
        {
            RotateLogSession();
            LogSessionInfo(
                "session.save.load.ok",
                "已加载存档。",
                StringifyPlainContext(
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["save_id"] = save_id,
                        ["save_path"] = savePath,
                        ["world_generation_id"] = worldGenerationId.ToString(),
                    },
                    "GameSession.session.save.load.ok"
                )
            );
        }
        else
        {
            StringName loadErrorReason =
                _pending_load_error_reason != "" ? _pending_load_error_reason : "load_save";
            RestoreRuntimeState(previousRuntimeState, previousGenerationDefinition);
            RecordSaveError(loadError, loadErrorReason);
        }
        _pending_load_error_reason = "";
        return loadError;
    }

    public bool HasActiveWorld() => _has_active_world;

    public string GetActiveSaveId() => _active_save_id;

    public string GetActiveSavePath() => _active_save_path;

    internal Dictionary<string, object> CaptureActiveSaveMetaPlain() =>
        RuntimePlainPayload.CloneDictionary(_activeSaveMeta);

    internal Dictionary<string, object> CaptureWorldDataPlain() =>
        RuntimePlainPayload.CloneDictionary(_worldData);

    internal GameLogService GetLogService() => _log_service;

    internal IReadOnlyDictionary<string, object> GetLogSnapshotPlain(int limit = 50) =>
        _log_service != null
            ? _log_service.BuildSnapshotPlain(limit)
            : new Dictionary<string, object>(StringComparer.Ordinal);

    public string GetActiveLogFilePath() =>
        _log_service != null ? _log_service.GetLogPath() : "";

    public string AllocateUniqueSaveId() => AllocateUniqueSaveId("save");

    public string AllocateUniqueSaveId(string prefix = "save") =>
        GenerateUniqueSaveId((int)Time.GetUnixTimeFromSystem(), prefix);

    internal Dictionary<string, object> GetContentValidationSnapshot() =>
        _contentValidationSnapshotData.BuildSnapshotPlain();

    internal Dictionary<string, object> RefreshContentValidationSnapshot()
    {
        RefreshContentValidationSnapshotState();
        return GetContentValidationSnapshot();
    }

    internal void ConfigureRuntimeWorldForTests(
        string saveId,
        StringName worldGenerationId,
        GDictionary worldData,
        PartyState partyState,
        string saveKind = "runtime_test",
        string displayName = "Runtime Test",
        Vector2I? mapSize = null,
        WorldGenerationDefinition generationDefinition = null
    )
    {
        int now = (int)Time.GetUnixTimeFromSystem();
        _active_save_id = saveId ?? "";
        _active_save_path = BuildSaveFilePath(_active_save_id);
        if (generationDefinition != null)
            BindGenerationDefinition(worldGenerationId, generationDefinition);
        WorldGenerationDefinition resolvedGenerationDefinition =
            ResolveBoundGenerationDefinition(worldGenerationId);
        if (resolvedGenerationDefinition == null)
            throw new InvalidOperationException(
                "Runtime world tests require the bound snapshot to contain the requested WorldGenerationDefinition."
            );
        _world_generation_id = worldGenerationId;
        _generation_definition = resolvedGenerationDefinition;
        ReplaceWorldDataPayload(worldData);
        _player_coord = Vector2I.Zero;
        _player_faction_id = "player";
        ReplacePartyStateOutOfBand(partyState ?? new PartyState());
        _has_active_world = true;
        _battle_save_lock_enabled = false;
        ReplaceActiveSaveMetaPlain(BuildSaveMetaPlain(
            _active_save_id,
            _active_save_id,
            _world_generation_id,
            saveKind,
            displayName,
            mapSize ?? new Vector2I(8, 8),
            now,
            now
        ));
        DiscardPendingSave();
    }

    public bool IsContentValidationOk() =>
        _contentSnapshot != null && (_contentValidationSnapshotData?.Ok ?? false);

    internal void RecordLogEvent(GameLogRecord record)
    {
        Volatile.Read(ref _log_service)?.AppendEntry(record);
    }

    internal void RecordLogEvent(
        GameLogLevel level,
        string domain,
        string eventId,
        string message,
        string context = ""
    )
    {
        RecordLogEvent(new GameLogRecord(level, eventId, domain, message, context));
    }

    internal void BindGenerationDefinition(
        StringName worldGenerationId,
        WorldGenerationDefinition definition
    )
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (worldGenerationId == "" || definition.GenerationId != worldGenerationId)
        {
            throw new InvalidOperationException(
                $"World generation definition ID mismatch: requested {worldGenerationId}, definition {definition.GenerationId}."
            );
        }
        _bound_world_generation_id = worldGenerationId;
        _bound_generation_definition = definition;
    }

    public WorldGenerationDefinition GetGenerationDefinition() => _generation_definition;

    public StringName GetWorldGenerationId() => _world_generation_id;

    internal void ReplaceWorldDataPayloadForRuntimeRestore(GDictionary worldData)
    {
        ReplaceWorldDataPayload(worldData);
    }

    private GodotProjectionLease<GDictionary> ActiveSaveMetaPayloadLease() =>
        RuntimePlainPayload.ProjectDictionaryLease(
            _activeSaveMeta,
            "GameSession.active_save_meta",
            LifetimeDomain.Request,
            "GameSession.active_save_meta"
        );

    private void ReplaceActiveSaveMetaPayload(GDictionary payload)
    {
        ReplacePlainPayload(_activeSaveMeta, payload, "GameSession.active_save_meta");
    }

    private void ReplaceActiveSaveMetaPlain(
        IReadOnlyDictionary<string, object> payload
    )
    {
        ReplacePlainPayload(_activeSaveMeta, payload);
    }

    private void ClearActiveSaveMetaPayload() => _activeSaveMeta.Clear();

    private GodotProjectionLease<GDictionary> WorldDataPayloadLease() =>
        RuntimePlainPayload.ProjectDictionaryLease(
            _worldData,
            "GameSession.world_data",
            LifetimeDomain.Request,
            "GameSession.world_data"
        );

    private void ReplaceWorldDataPayload(GDictionary payload)
    {
        ReplacePlainPayload(_worldData, payload, "GameSession.world_data");
    }

    private void ReplaceWorldDataPlain(IReadOnlyDictionary<string, object> payload)
    {
        ReplacePlainPayload(_worldData, payload);
    }

    private void ReplaceWorldDataOwnedPlain(Dictionary<string, object> payload)
    {
        _worldData.Clear();
        if (payload == null)
            return;
        foreach (KeyValuePair<string, object> entry in payload)
            _worldData[entry.Key] = entry.Value;
    }

    private void ClearWorldDataPayload() => _worldData.Clear();

    private static void ReplacePlainPayload(
        Dictionary<string, object> target,
        GDictionary payload,
        string ownerPath
    )
    {
        target.Clear();
        if (payload == null)
            return;
        Dictionary<string, object> normalized =
            RuntimePlainPayload.NormalizeDictionaryStrict(payload, ownerPath);
        foreach (KeyValuePair<string, object> entry in normalized)
        {
            target[entry.Key] = entry.Value;
        }
    }

    private static void ReplacePlainPayload(
        Dictionary<string, object> target,
        IReadOnlyDictionary<string, object> payload
    )
    {
        target.Clear();
        Dictionary<string, object> cloned = RuntimePlainPayload.CloneDictionary(payload);
        foreach (KeyValuePair<string, object> entry in cloned)
            target[entry.Key] = entry.Value;
    }

    internal GodotProjectionLease<GDictionary> GetWorldDataLease() =>
        WorldDataPayloadLease();

    internal IReadOnlyDictionary<string, object> GetWorldDataSnapshotPlain() =>
        RuntimePlainPayload.CloneDictionary(_worldData);

    public StringName AllocateEquipmentInstanceId() => AllocateEquipmentInstanceId(1);

    internal int GetNextEquipmentInstanceSerial() =>
        _worldData.TryGetValue(WorldEquipmentInstanceSerialKey, out object value)
            ? value switch { int serial => serial, long serial => (int)serial, _ => 0 }
            : 0;

    internal StringName AllocateEquipmentInstanceId(int minimumSerial)
    {
        if (!_worldData.TryGetValue(WorldEquipmentInstanceSerialKey, out object rawSerial))
            return "";
        HashSet<string> usedIds = CollectPersistentEquipmentInstanceIds();
        int serial = rawSerial switch
        {
            int intValue => intValue,
            long longValue => (int)longValue,
            _ => 0,
        };
        if (serial < 1)
            return "";
        serial = Math.Max(serial, minimumSerial);
        while (true)
        {
            StringName candidate = EquipmentInstanceState.FormatInstanceId(serial);
            serial += 1;
            _worldData[WorldEquipmentInstanceSerialKey] = serial;
            if (!usedIds.Contains(candidate.ToString()))
            {
                MarkRuntimeStateDirty(SaveDirtyScopeWorldData);
                return candidate;
            }
        }
    }

    public int SetWorldData(GDictionary world_data)
    {
        if (world_data == null)
            return (int)Error.InvalidData;
        if (
            !_save_serializer.TryNormalizeWorldDataPlain(
                world_data,
                out Dictionary<string, object> normalizedWorldData
            )
        )
        {
            return (int)Error.InvalidData;
        }
        ReplaceWorldDataPlain(normalizedWorldData);
        MarkRuntimeStateDirty(SaveDirtyScopeWorldData);
        return (int)Error.Ok;
    }

    internal int SetWorldData(WorldRuntimeData worldData)
    {
        if (worldData == null)
            return (int)Error.InvalidData;
        ReplaceWorldDataOwnedPlain(worldData.BuildSaveSnapshotPlain());
        MarkRuntimeStateDirty(SaveDirtyScopeWorldData);
        return (int)Error.Ok;
    }

    public Vector2I GetPlayerCoord() => _player_coord;

    public int SetPlayerCoord(Vector2I coord)
    {
        _player_coord = coord;
        MarkRuntimeStateDirty(SaveDirtyScopePlayerCoord);
        return (int)Error.Ok;
    }

    public string GetPlayerFactionId() => _player_faction_id;

    public int SetPlayerFactionId(string faction_id)
    {
        _player_faction_id = faction_id;
        MarkRuntimeStateDirty(SaveDirtyScopePlayerFactionId);
        return (int)Error.Ok;
    }

    public PartyState GetPartyState() => _party_state;

    /// 事务回滚专用：直接还原运行时状态，且刻意 **不** 调用 SetPartyState/SetPlayerCoord —
    /// 那两者会 MarkRuntimeStateDirty，而回滚的目标正是回到已提交的干净态。
    /// 传 null 表示该范围不参与本次回滚。之前由 RuntimeTransaction 直接写字段完成。
    internal void RestoreRuntimeStateForRollback(PartyState partyState, Vector2I? playerCoord)
    {
        if (partyState != null)
            ReplacePartyStateOutOfBand(partyState);
        if (playerCoord.HasValue)
            _player_coord = playerCoord.Value;
    }

    public int SetPartyState(PartyState party_state)
    {
        if (ReferenceEquals(_party_state, party_state))
        {
            _party_state ??= new PartyState();
            MarkRuntimeStateDirty(SaveDirtyScopePartyState);
            return (int)Error.Ok;
        }

        if (party_state != null && _retiredPartyStates.TryGetValue(party_state, out _))
        {
            // 调用方持有的是读档/重置前的旧队伍图；写回会用旧数据覆盖新加载的状态。
            PushSessionError(
                "session.party.retired_graph",
                "队伍状态来自已被读档或重置替换的旧图，已拒绝写入；调用方需重新获取当前队伍。",
                $"leader={party_state.leader_member_id}"
            );
            return (int)Error.InvalidData;
        }

        PartyState normalized = NormalizePartyState(party_state);
        if (normalized == null)
        {
            // 往返失败的队伍绝不能落进 _party_state：原先会静默替换成空队伍并返回
            // Error.Ok，随后的 CommitRuntimeState 就把空队伍写进存档。保持旧状态不动、
            // 上报错误码，调用方（RuntimeTransaction）会因此跳过提交。
            PushSessionError(
                "session.party.normalize_failed",
                "队伍状态无法通过存档往返校验，已拒绝写入并保留上一份状态。",
                $"leader={party_state?.leader_member_id};"
                    + $"member_count={party_state?.member_states?.GetSortedIdStrings()?.Count}"
            );
            return (int)Error.InvalidData;
        }

        _party_state = normalized;
        MarkRuntimeStateDirty(SaveDirtyScopePartyState);
        return (int)Error.Ok;
    }

    public void SetBattleSaveLock(bool enabled) => _battle_save_lock_enabled = enabled;

    public bool IsBattleSaveLocked() => _battle_save_lock_enabled;

    public bool HasPendingSave() =>
        _runtime_save_dirty || _battle_save_dirty || _post_decode_save_pending;

    public void DiscardPendingSave()
    {
        _battle_save_dirty = false;
        _runtime_save_dirty = false;
        _runtime_save_dirty_scopes.Clear();
        _post_decode_save_pending = false;
        _post_decode_save_reasons.Clear();
    }

    internal GodotProjectionLease<GDictionary> GetSaveStatusLease()
    {
        var dirtyScopes = new List<object>();
        foreach (StringName scope in _runtime_save_dirty_scopes)
            dirtyScopes.Add(scope);
        var postDecodeReasons = new List<object>();
        foreach (StringName reason in _post_decode_save_reasons)
            postDecodeReasons.Add(reason);
        return RuntimePlainPayload.ProjectDictionaryLease(
            new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["has_pending_save"] = HasPendingSave(),
            ["dirty_scopes"] = dirtyScopes,
            ["battle_save_locked"] = _battle_save_lock_enabled,
            ["last_error"] = _last_save_error,
            ["last_error_reason"] = _last_save_error_reason,
            ["post_decode_save_pending"] = _post_decode_save_pending,
            ["post_decode_save_reasons"] = postDecodeReasons,
        },
            "game-session-save-status",
            LifetimeDomain.Request,
            "GameSession.GetSaveStatusLease"
        );
    }

    private void MarkRuntimeStateDirty(StringName scope)
    {
        _runtime_save_dirty = true;
        if (scope == "" || _runtime_save_dirty_scopes.Contains(scope))
            return;
        _runtime_save_dirty_scopes.Add(scope);
    }

    private void ClearRuntimeSaveDirty()
    {
        _battle_save_dirty = false;
        _runtime_save_dirty = false;
        _runtime_save_dirty_scopes.Clear();
        _post_decode_save_pending = false;
        _post_decode_save_reasons.Clear();
    }

    private void RecordSaveError(int error_code, StringName reason)
    {
        _last_save_error = error_code;
        _last_save_error_reason = reason;
    }

    private void ClearLastSaveError()
    {
        _last_save_error = (int)Error.Ok;
        _last_save_error_reason = "";
    }

    public void QueuePostDecodeSave(StringName reason)
    {
        _post_decode_save_pending = true;
        MarkRuntimeStateDirty(SaveDirtyScopePostDecodeRepair);
        if (reason == "" || _post_decode_save_reasons.Contains(reason))
            return;
        _post_decode_save_reasons.Add(reason);
    }

    public PartyMemberState GetPartyMemberState(StringName member_id)
    {
        return _party_state?.GetMemberState(member_id);
    }

    public PartyMemberState GetLeaderMemberState()
    {
        return _party_state?.GetMemberState(_party_state.leader_member_id);
    }

    private HashSet<string> CollectPersistentEquipmentInstanceIds()
    {
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        if (_party_state == null)
            return usedIds;
        CollectWarehouseEquipmentInstanceIds(_party_state.warehouse_state, usedIds);
        foreach (PartyMemberState memberState in _party_state.GetMemberStates())
        {
            EquipmentState equipmentState = memberState?.equipment_state;
            if (equipmentState == null)
                continue;
            foreach (StringName entrySlotId in equipmentState.GetEntrySlotIdsTyped())
            {
                StringName instanceId = ProgressionDataUtils.to_string_name(
                    equipmentState.GetEquippedInstanceId(entrySlotId)
                );
                if (instanceId == "")
                    continue;
                usedIds.Add(instanceId.ToString());
            }
        }
        foreach (PendingBattleLootEntryState entry in _party_state.PendingBattleLoot?.Entries
            ?? Array.Empty<PendingBattleLootEntryState>())
        {
            if (entry.IsEquipmentInstance)
                usedIds.Add(entry.EquipmentInstanceId.ToString());
        }
        return usedIds;
    }

    private void CollectWarehouseEquipmentInstanceIds(
        WarehouseState warehouse_state,
        HashSet<string> used_ids
    )
    {
        if (warehouse_state == null || used_ids == null)
            return;
        foreach (EquipmentInstanceState instance in warehouse_state.GetNonEmptyEquipmentInstancesTyped())
        {
            if (instance == null)
                continue;
            StringName instanceId = ProgressionDataUtils.to_string_name(instance.instance_id);
            if (instanceId == "")
                continue;
            used_ids.Add(instanceId.ToString());
        }
    }

    public GameRoot GetGameRootTyped() => EnsureGameRoot();

    public GameContentCatalog GetContentCatalogTyped() =>
        EnsureGameRoot().GetContentCatalogTyped();

    public ProgressionIdentityCatalogData GetProgressionIdentityCatalogTyped()
    {
        return RequireContentSnapshot().IdentityCatalog;
    }

    public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionsTyped() =>
        RequireContentSnapshot().Skills;

    public IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefsTyped() =>
        RequireContentSnapshot().Traits;

    public int GetEquipmentAbilityContentRevision() =>
        checked((int)RequireContentSnapshot().Epoch);

    public IReadOnlyDictionary<StringName, EquipmentAbilityContentPackDefinition> GetEquipmentAbilityPackDefinitionsTyped()
    {
        return RequireContentSnapshot().EquipmentAbilityPacks;
    }

    public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindingDefinitionsTyped()
    {
        return RequireContentSnapshot().EquipmentAbilityBindings;
    }

    internal IBattleSpecialProfileView GetBattleSpecialProfileView() =>
        RequireContentSnapshot().BattleSpecialProfiles;

    public IReadOnlyDictionary<StringName, ProfessionDefinition> GetProfessionDefsTyped() =>
        RequireContentSnapshot().Professions;

    public IReadOnlyDictionary<StringName, AchievementDefinition> GetAchievementDefsTyped() =>
        RequireContentSnapshot().Achievements;

    public GameplayConfigurationDefinition GetGameplayConfigurationTyped() =>
        RequireContentSnapshot().GameplayConfiguration;

    public QuestDefinition GetQuestDef(StringName quest_id)
    {
        if (quest_id == "")
            return null;
        return RequireContentSnapshot().Quests.TryGetValue(
            quest_id,
            out QuestDefinition questDefinition
        )
            ? questDefinition
            : null;
    }

    public IReadOnlyDictionary<StringName, QuestDefinition> GetQuestDefsTyped() =>
        RequireContentSnapshot().Quests;

    public IReadOnlyDictionary<StringName, ContingencySetupTemplateDefinition> GetContingencySetupTemplatesTyped()
    {
        return RequireContentSnapshot().ContingencyTemplates;
    }

    public IReadOnlyDictionary<StringName, BarrierProfileDefinition> GetBarrierProfileDefinitionsTyped()
    {
        return RequireContentSnapshot().BarrierProfiles;
    }

    public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsTyped()
    {
        return RequireContentSnapshot().Items;
    }

    public IReadOnlyDictionary<StringName, RecipeDefinition> GetRecipeDefsTyped()
    {
        return RequireContentSnapshot().Recipes;
    }

    internal IReadOnlyDictionary<StringName, EnemyTemplateDefinition> GetEnemyTemplateDefinitions()
    {
        return RequireContentSnapshot().EnemyTemplates;
    }

    internal IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> GetEnemyAiBrainDefinitions()
    {
        return RequireContentSnapshot().EnemyBrains;
    }

    internal IReadOnlyDictionary<StringName, WildEncounterRosterDefinition> GetEncounterRosterDefinitions()
    {
        return RequireContentSnapshot().EncounterRosters;
    }

    internal IReadOnlyDictionary<StringName, BattleEncounterDefinition> GetBattleEncounterDefinitions()
    {
        return RequireContentSnapshot().BattleEncounters;
    }

    public int SaveWorldState() => SaveGameState();

    public int SaveGameState()
    {
        if (!_has_active_world)
            return (int)Error.Unconfigured;
        if (_battle_save_lock_enabled)
        {
            _battle_save_dirty = true;
            MarkRuntimeStateDirty(SaveDirtyScopeBattleLockedSave);
            return (int)Error.Ok;
        }
        return CommitRuntimeState("save_game_state");
    }

    public int CommitRuntimeState()
    {
        return CommitRuntimeState("runtime");
    }

    public int CommitRuntimeState(StringName reason)
    {
        if (!_has_active_world)
            return (int)Error.Unconfigured;
        if (_battle_save_lock_enabled)
        {
            RecordSaveError((int)Error.Busy, reason);
            return (int)Error.Busy;
        }

        int persistError = PersistGameState();
        if (persistError != (int)Error.Ok)
        {
            RecordSaveError(persistError, reason);
            return persistError;
        }

        ClearRuntimeSaveDirty();
        ClearLastSaveError();
        return (int)Error.Ok;
    }

    public int FlushGameState()
    {
        if (!_has_active_world)
            return (int)Error.Unconfigured;
        if (_battle_save_lock_enabled)
        {
            RecordSaveError((int)Error.Busy, "flush_game_state");
            return (int)Error.Busy;
        }
        if (!HasPendingSave())
            return (int)Error.Ok;
        return CommitRuntimeState("flush_game_state");
    }

    public int ClearPersistedWorld() => ClearPersistedGame();

    public int ClearPersistedGame()
    {
        ResetRuntimeState();
        InvalidateSaveIndexCache();
        int removeError = RemoveDirectoryRecursive(_persistenceOptions.SaveDirectory);
        if (removeError != (int)Error.Ok)
            return removeError;
        LogSessionInfo("session.save.clear.ok", "已清理存档目录。");
        return (int)Error.Ok;
    }

    public void ResetRuntimeCache() => ResetRuntimeState();

    public void UnloadActiveWorld()
    {
        if (!_has_active_world)
            return;
        if (HasPendingSave())
        {
            if (_battle_save_lock_enabled)
            {
                RecordSaveError((int)Error.Busy, "unload_active_world");
                throw new InvalidOperationException(
                    "GameSession cannot unload active world while battle save lock is enabled."
                );
            }
            int unloadSaveError = CommitRuntimeState("unload_active_world");
            if (unloadSaveError != (int)Error.Ok)
            {
                throw new InvalidOperationException(
                    "GameSession failed to commit pending save before unloading active world."
                );
            }
        }
        string unloadedSaveId = _active_save_id;
        ResetRuntimeState();
        RotateLogSession();
        LogSessionInfo(
            "session.runtime.unload.ok",
            "已卸载当前运行中世界。",
            StringifyPlainContext(
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["save_id"] = unloadedSaveId,
                },
                "GameSession.session.runtime.unload.ok"
            )
        );
    }

    private bool TryLoadGameState(StringName worldGenerationId)
    {
        if (worldGenerationId == "")
            return false;

        foreach (Dictionary<string, object> saveMeta in LoadSaveIndexEntriesPlain())
        {
            if (
                new StringName(ReadPlainString(saveMeta, "world_generation_id"))
                != worldGenerationId
            )
                continue;
            string candidateSaveId = ReadPlainString(saveMeta, "save_id");
            if (LoadSave(candidateSaveId) == (int)Error.Ok)
                return true;
            LogSessionInfo(
                "session.save.autoload.skip_bad_candidate",
                $"自动载入跳过坏存档 {candidateSaveId}。",
                StringifyPlainContext(
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["save_id"] = candidateSaveId,
                        ["world_generation_id"] = worldGenerationId.ToString(),
                    },
                    "GameSession.session.save.autoload.skip_bad_candidate"
                )
            );
        }
        return false;
    }

    private int PrepareNewWorld(
        StringName worldGenerationId,
        WorldGenerationDefinition generation_definition
    )
    {
        if (generation_definition == null)
            return (int)Error.InvalidParameter;

        var gridSystem = new WorldMapGridSystem();
        gridSystem.Setup(
            generation_definition.WorldSizeInChunks,
            generation_definition.ChunkSize
        );

        var spawnSystem = new WorldMapSpawnSystem();
        WorldMapSpawnSystem.WorldBuildData worldBuild = spawnSystem.BuildWorldTyped(
            generation_definition,
            gridSystem,
            new EncounterChallengeCatalog(
                GetBattleEncounterDefinitions(), GetEncounterRosterDefinitions(), GetEnemyTemplateDefinitions()
            )
        );
        Dictionary<string, object> worldData =
            WorldMapSpawnProjection.BuildSnapshotPlain(worldBuild);
        if (
            !_save_serializer.TryNormalizeWorldDataPlain(
                worldData,
                out Dictionary<string, object> normalizedWorldData
            )
        )
        {
            return (int)Error.InvalidData;
        }

        _world_generation_id = worldGenerationId;
        _generation_definition = generation_definition;
        ReplaceWorldDataPlain(normalizedWorldData);
        _player_coord = worldBuild.PlayerStartCoord;
        _player_faction_id = "player";
        ReplacePartyStateOutOfBand(CreateDefaultPartyState());
        RefreshPartyBodySizesFromIdentity(_party_state);
        BackfillRacialGrantedSkills(_party_state);
        _has_active_world = true;
        _battle_save_lock_enabled = false;
        ClearRuntimeSaveDirty();
        ClearLastSaveError();
        return (int)Error.Ok;
    }

    private int PersistGameState()
    {
        if (!_has_active_world)
            return (int)Error.Unconfigured;
        if (string.IsNullOrEmpty(_active_save_id) || string.IsNullOrEmpty(_active_save_path))
        {
            throw new InvalidOperationException(
                "GameSession has world state but no active save slot."
            );
        }

        persist_game_state_attempt_count += 1;

        int ensureDirError = EnsureSaveDirectory();
        if (ensureDirError != (int)Error.Ok)
            return ensureDirError;

        int now = (int)Time.GetUnixTimeFromSystem();
        string displayName = ReadPlainString(
            _activeSaveMeta,
            "display_name",
            _active_save_id
        );
        ReplaceActiveSaveMetaPlain(BuildSaveMetaPlain(
            _active_save_id,
            displayName,
            _world_generation_id,
            new StringName(ReadPlainString(_activeSaveMeta, "world_preset_id")),
            ReadPlainString(_activeSaveMeta, "world_preset_name"),
            _generation_definition != null
                ? _generation_definition.GetWorldSizeCells()
                : Vector2I.Zero,
            ReadPlainInt(_activeSaveMeta, "created_at_unix_time", now),
            now
        ));

        GodotProjectionLease<GDictionary> payload = BuildSavePayloadLease(now);
        try
        {
            int payloadWriteError;
            using (RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.SavePayloadWrite))
                payloadWriteError = WriteSavePayloadAtomically(_active_save_path, payload);
            if (payloadWriteError != (int)Error.Ok)
                return payloadWriteError;

            // payload 是权威提交点；index 只做可从 payload 重建的 best-effort cache。
            using (RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.SaveIndexUpdate))
                UpdateSaveIndexAfterPayloadCommit();

            _battle_save_dirty = false;
            return (int)Error.Ok;
        }
        finally
        {
            using var timing = RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.SavePayloadDispose);
            payload.Dispose();
        }
    }

    private int LoadCurrentPayload(
        IReadOnlyDictionary<string, object> payload,
        StringName worldGenerationId,
        WorldGenerationDefinition generation_definition,
        IReadOnlyDictionary<string, object> save_meta
    )
    {
        if (
            !_save_serializer.TryDecodePayload(
                payload,
                worldGenerationId,
                save_meta,
                out SaveDecodeResult decodeResult
            )
        )
        {
            // 15 条拒绝路径原先共用一个 InvalidData，读档失败时既查不到原因，也无法把
            // "存档版本过旧"和"存档损坏"分开提示。
            _pending_load_error_reason = decodeResult.RejectionReason;
            PushSessionError(
                "session.save.load.decode_rejected",
                "存档内容未通过解码校验。",
                StringifyPlainContext(
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["rejection_reason"] = decodeResult.RejectionReason,
                        ["world_generation_id"] = worldGenerationId.ToString(),
                    },
                    "GameSession.session.save.load.decode_rejected"
                )
            );
            return decodeResult.Error;
        }

        PartyState decodedPartyState = decodeResult.PartyState;
        int identityError = ValidateDecodedPartyIdentityForSave(
            decodedPartyState,
            decodeResult.ActiveSaveId,
            "load_save"
        );
        if (identityError != (int)Error.Ok)
            return identityError;
        if (!ValidateStartingBoonReceipts(decodedPartyState))
        {
            _pending_load_error_reason = "starting_boon_content_validation";
            return (int)Error.InvalidData;
        }
        IReadOnlyList<string> contingencyContentErrors =
            ContingencyContentValidator.ValidateAllSetupsForSaveLoad(
                decodedPartyState,
                GetContentCatalogTyped()?.GetSkillDefinitionsTyped()
            );
        if (contingencyContentErrors.Count > 0)
        {
            _pending_load_error_reason = "contingency_content_validation";
            PushSessionError(
                "session.save.load.contingency_content_invalid",
                "存档中的连锁应急术配置引用了非法技能内容。",
                StringifyPlainContext(
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["error_count"] = contingencyContentErrors.Count,
                        ["first_error"] = contingencyContentErrors[0],
                    },
                    "GameSession.session.save.load.contingency_content_invalid"
                )
            );
            return (int)Error.InvalidData;
        }

        ResetRuntimeState();
        _active_save_id = decodeResult.ActiveSaveId;
        _active_save_path = BuildSaveFilePath(_active_save_id);
        ReplaceActiveSaveMetaPlain(decodeResult.ActiveSaveMeta);
        _world_generation_id = decodeResult.WorldGenerationId;
        _generation_definition = generation_definition;
        ReplaceWorldDataPlain(decodeResult.WorldData);
        _player_coord = decodeResult.PlayerCoord;
        _player_faction_id = decodeResult.PlayerFactionId;
        ReplacePartyStateOutOfBand(decodedPartyState);
        _has_active_world = true;

        bool bodySizeChanged = RefreshPartyBodySizesFromIdentity(_party_state);
        bool racialGrantsChanged = false;
        racialGrantsChanged = RevokeOrphanRacialSkills(_party_state) || racialGrantsChanged;
        racialGrantsChanged = BackfillRacialGrantedSkills(_party_state) || racialGrantsChanged;
        WarehouseStateRepairResult warehouseRepair = RepairWarehouseStateForLoad(_party_state);
        if (bodySizeChanged)
            QueuePostDecodeSave("identity_body_size");
        if (racialGrantsChanged)
            QueuePostDecodeSave("racial_granted_skills");
        if (warehouseRepair.Changed)
            QueuePostDecodeSave("warehouse_state_repair");
        return (int)Error.Ok;
    }

    private int FlushPostDecodeSave()
    {
        return !_post_decode_save_pending
            ? (int)Error.Ok
            : CommitRuntimeState("post_decode_repair");
    }

    private bool RefreshPartyBodySizesFromIdentity(PartyState party_state)
    {
        if (party_state == null)
            return false;
        bool changed = false;
        foreach (PartyMemberState memberState in party_state.GetMemberStates())
        {
            changed =
                RefreshMemberBodySizeFromIdentity(memberState) || changed;
        }
        return changed;
    }

    private bool BackfillRacialGrantedSkills(PartyState party_state)
    {
        return RacialSkillGrantService.BackfillParty(
            party_state,
            GetProgressionIdentityCatalogTyped(),
            GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            GetProfessionDefsTyped()
        );
    }

    private WarehouseStateRepairResult RepairWarehouseStateForLoad(PartyState party_state)
    {
        if (party_state?.warehouse_state == null)
            return new WarehouseStateRepairResult(0, 0, 0);

        WarehouseStateRepairResult repair = WarehouseStateItemValidator.RepairForLoad(
            party_state.warehouse_state,
            GetItemDefsTyped()
        );
        if (!repair.Changed)
            return repair;

        // 丢弃是不可逆的数据损失，必须留痕：条目本身在 runtime 里走不通，
        // 但玩家看不到自己少了什么，只能靠日志追溯。
        LogSessionInfo(
            "session.save.load.warehouse_state_repaired",
            "存档中的共享仓库条目已修复：超量堆叠被钳制，放错集合的条目被丢弃。",
            StringifyPlainContext(
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["clamped_stack_count"] = repair.ClampedStackCount,
                    ["dropped_stack_count"] = repair.DroppedStackCount,
                    ["dropped_instance_count"] = repair.DroppedInstanceCount,
                },
                "GameSession.session.save.load.warehouse_state_repaired"
            )
        );
        return repair;
    }

    private bool RevokeOrphanRacialSkills(PartyState party_state)
    {
        return RacialSkillGrantService.RevokeOrphanParty(
            party_state,
            GetProgressionIdentityCatalogTyped(),
            GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            GetProfessionDefsTyped()
        );
    }

    private GodotProjectionLease<GDictionary> BuildSavePayloadLease(
        int saved_at_unix_time
    )
    {
        using var timing = RuntimeSaveTiming.Measure(RuntimeSaveTiming.Stage.SavePayloadBuild);
        return _save_serializer.BuildTrustedSavePayloadLease(
            _active_save_id,
            _world_generation_id,
            _activeSaveMeta,
            _worldData,
            _player_coord,
            _player_faction_id,
            _party_state,
            saved_at_unix_time
        );
    }

    private Dictionary<string, object> BuildSaveMetaPlain(
        string save_id,
        string display_name,
        StringName world_generation_id,
        StringName preset_id,
        string preset_name,
        Vector2I world_size_cells,
        int created_at_unix_time,
        int updated_at_unix_time
    )
    {
        return _save_serializer.BuildSaveMetaPlain(
            save_id,
            display_name,
            world_generation_id,
            preset_id,
            preset_name,
            world_size_cells,
            created_at_unix_time,
            updated_at_unix_time
        );
    }

    private string GenerateUniqueSaveId(int timestamp, string prefix = "save")
    {
        HashSet<string> existingSaveIds = new(StringComparer.Ordinal);
        foreach (Dictionary<string, object> entry in LoadSaveIndexEntriesPlain())
            existingSaveIds.Add(ReadPlainString(entry, "save_id"));

        using NativeLeaseScope datetimeScope = new(
            "save-id-datetime",
            LifetimeDomain.Request
        );
        GDictionary datetime = datetimeScope.Own(
            Time.GetDatetimeDictFromUnixTime(timestamp),
            "Time.GetDatetimeDictFromUnixTime"
        );
        string normalizedPrefix = (prefix ?? "").StripEdges().Replace(" ", "_");
        if (string.IsNullOrEmpty(normalizedPrefix))
            normalizedPrefix = "save";
        string idPrefix = string.Format(
            "{0}_{1:D4}{2:D2}{3:D2}_{4:D2}{5:D2}{6:D2}",
            normalizedPrefix,
            GetInt(datetime, "year", 1970),
            GetInt(datetime, "month", 1),
            GetInt(datetime, "day", 1),
            GetInt(datetime, "hour", 0),
            GetInt(datetime, "minute", 0),
            GetInt(datetime, "second", 0)
        );

        for (int attempt = 0; attempt < 128; attempt++)
        {
            string saveId = $"{idPrefix}_{TrueRandomSeedService.RandiRange(0, 999999):D6}";
            if (
                !existingSaveIds.Contains(saveId)
                && !FileAccess.FileExists(BuildSaveFilePath(saveId))
            )
            {
                return saveId;
            }
        }
        return "";
    }

    private WorldGenerationDefinition ResolveBoundGenerationDefinition(
        StringName worldGenerationId
    )
    {
        if (worldGenerationId == "")
            return null;
        ContentSnapshot snapshot = _contentSnapshot;
        if (
            snapshot == null
            || !snapshot.WorldGenerations.TryGetValue(
                worldGenerationId,
                out WorldGenerationDefinition definition
            )
            || definition == null
        )
        {
            PushSessionError(
                "session.config.definition_unavailable",
                $"GameSession snapshot has no world generation definition for {worldGenerationId}.",
                StringifyPlainContext(
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["world_generation_id"] = worldGenerationId.ToString(),
                    },
                    "GameSession.session.config.definition_unavailable"
                )
            );
            return null;
        }
        BindGenerationDefinition(worldGenerationId, definition);
        return definition;
    }

    internal bool TryGetWorldPreset(StringName presetId, out WorldPresetDefinition preset)
    {
        preset = null;
        return presetId != ""
            && _contentSnapshot != null
            && _contentSnapshot.WorldPresets.TryGetValue(presetId, out preset)
            && preset != null;
    }

    internal IReadOnlyDictionary<StringName, WorldPresetDefinition> GetWorldPresets() =>
        _contentSnapshot?.WorldPresets
        ?? new Dictionary<StringName, WorldPresetDefinition>();

    private string ResolvePresetName(
        StringName presetId,
        StringName worldGenerationId,
        string explicitName
    )
    {
        if (presetId != "")
        {
            if (!TryGetWorldPreset(presetId, out WorldPresetDefinition preset))
                throw new InvalidOperationException($"World preset {presetId} does not exist.");
            if (preset.GenerationId != worldGenerationId)
            {
                throw new InvalidOperationException(
                    $"World preset {presetId} references generation {preset.GenerationId}, not {worldGenerationId}."
                );
            }
            return !string.IsNullOrWhiteSpace(explicitName)
                ? explicitName
                : preset.DisplayName;
        }
        return !string.IsNullOrWhiteSpace(explicitName) ? explicitName : "世界";
    }

    public int ReadSavePayload(
        string save_path,
        out Dictionary<string, object> payload,
        bool emit_errors = true
    )
    {
        return EnsureSaveRepository().ReadSavePayload(save_path, out payload, emit_errors);
    }

    private PartyState NormalizePartyState(PartyState party_state)
    {
        return _save_serializer.NormalizePartyState(party_state);
    }

    private void RotateLogSession()
    {
        _log_service?.StartNewSession();
    }

    internal Dictionary<string, object> CaptureRuntimeStateSnapshotPlain()
    {
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["active_save_id"] = _active_save_id,
            ["active_save_path"] = _active_save_path,
            ["active_save_meta"] = RuntimePlainPayload.CloneDictionary(_activeSaveMeta),
            ["world_generation_id"] = _world_generation_id.ToString(),
            ["world_data"] = RuntimePlainPayload.CloneDictionary(_worldData),
            ["player_coord"] = _player_coord,
            ["player_faction_id"] = _player_faction_id,
            ["party_state"] =
                _party_state?.BuildSaveSnapshotPlain()
                ?? new Dictionary<string, object>(StringComparer.Ordinal),
            ["has_active_world"] = _has_active_world,
            ["battle_save_lock_enabled"] = _battle_save_lock_enabled,
            ["battle_save_dirty"] = _battle_save_dirty,
            ["runtime_save_dirty"] = _runtime_save_dirty,
            ["runtime_save_dirty_scopes"] = BuildStringListPlain(_runtime_save_dirty_scopes),
            ["last_save_error"] = _last_save_error,
            ["last_save_error_reason"] = _last_save_error_reason,
            ["post_decode_save_pending"] = _post_decode_save_pending,
            ["post_decode_save_reasons"] = BuildStringListPlain(_post_decode_save_reasons),
        };
    }

    internal GodotProjectionLease<GDictionary> CaptureRuntimeStateLease() =>
        RuntimePlainPayload.ProjectDictionaryLease(
            CaptureRuntimeStateSnapshotPlain(),
            "GameSession.CaptureRuntimeState",
            LifetimeDomain.Request,
            "GameSession.CaptureRuntimeState"
        );

    private static List<object> BuildStringListPlain(IEnumerable<StringName> values)
    {
        var result = new List<object>();
        if (values == null)
            return result;
        foreach (StringName value in values)
            result.Add(value.ToString());
        return result;
    }

    public void RestoreRuntimeState(GDictionary state)
    {
        RestoreRuntimeState(state, _generation_definition);
    }

    private void RestoreRuntimeState(
        GDictionary state,
        WorldGenerationDefinition generationDefinition
    )
    {
        _active_save_id = GetString(state, "active_save_id");
        _active_save_path = GetString(state, "active_save_path");
        using (GDictionary activeSaveMetaPayload = GetDictionary(state, "active_save_meta"))
        {
            ReplaceActiveSaveMetaPlain(
                RuntimePlainPayload.NormalizeDictionaryStrict(
                    activeSaveMetaPayload,
                    "GameSession.RestoreRuntimeState.active_save_meta"
                )
            );
        }
        StringName restoredGenerationId = new(GetString(state, "world_generation_id"));
        _world_generation_id = restoredGenerationId;
        _generation_definition = DefinitionMatchesId(
            generationDefinition,
            restoredGenerationId
        )
            ? generationDefinition
            : null;
        using (GDictionary worldDataPayload = GetDictionary(state, "world_data"))
        {
            ReplaceWorldDataPlain(
                RuntimePlainPayload.NormalizeDictionaryStrict(
                    worldDataPayload,
                    "GameSession.RestoreRuntimeState.world_data"
                )
            );
        }
        _player_coord = GetVector2I(state, "player_coord", Vector2I.Zero);
        _player_faction_id = GetString(state, "player_faction_id", "player");
        ReplacePartyStateOutOfBand(
            PartyState.TryReadPartyPayload(state["party_state"], out PartyState restoredPartyState)
                ? restoredPartyState
                : new PartyState()
        );
        _has_active_world = ReadExactBool(state, "has_active_world", false);
        _battle_save_lock_enabled = ReadExactBool(state, "battle_save_lock_enabled", false);
        _battle_save_dirty = ReadExactBool(state, "battle_save_dirty", false);
        _runtime_save_dirty = ReadExactBool(state, "runtime_save_dirty", false);
        using (GArray runtimeSaveDirtyScopesPayload =
            GetArray(state, "runtime_save_dirty_scopes"))
        {
            _runtime_save_dirty_scopes = ReadStringNameList(runtimeSaveDirtyScopesPayload);
        }
        _last_save_error = GetInt(state, "last_save_error", (int)Error.Ok);
        _last_save_error_reason = ProgressionDataUtils.to_string_name(
            GetString(state, "last_save_error_reason")
        );
        _post_decode_save_pending = ReadExactBool(state, "post_decode_save_pending", false);
        using (GArray postDecodeSaveReasonsPayload =
            GetArray(state, "post_decode_save_reasons"))
        {
            _post_decode_save_reasons = ReadStringNameList(postDecodeSaveReasonsPayload);
        }
    }

    private static bool DefinitionMatchesId(
        WorldGenerationDefinition definition,
        StringName worldGenerationId
    )
    {
        return definition != null
            && worldGenerationId != ""
            && definition.GenerationId == worldGenerationId;
    }

    private void ResetRuntimeState()
    {
        _active_save_id = "";
        _active_save_path = "";
        ClearActiveSaveMetaPayload();
        _world_generation_id = "";
        _generation_definition = null;
        ClearWorldDataPayload();
        _player_coord = Vector2I.Zero;
        _player_faction_id = "player";
        ReplacePartyStateOutOfBand(new PartyState());
        _has_active_world = false;
        _battle_save_lock_enabled = false;
        _battle_save_dirty = false;
        _runtime_save_dirty = false;
        _runtime_save_dirty_scopes.Clear();
        _last_save_error = (int)Error.Ok;
        _last_save_error_reason = "";
        _post_decode_save_pending = false;
        _post_decode_save_reasons.Clear();
    }

    private void LogSessionInfo(string event_id, string message)
    {
        RecordLogEvent(GameLogLevel.Info, "session", event_id, message);
    }

    private void LogSessionInfo(string event_id, string message, string context)
    {
        RecordLogEvent(GameLogLevel.Info, "session", event_id, message, context);
    }

    private void PushSessionError(string event_id, string message)
    {
        PushSessionError(event_id, message, "");
    }

    private void PushSessionError(string event_id, string message, string context)
    {
        GameLog.Error(message, event_id, "session", context);
    }

    private SaveRepository EnsureSaveRepository()
    {
        _save_repository ??= BuildSaveRepository();
        return _save_repository;
    }

    private SaveRepository BuildSaveRepository() =>
        new(
            _save_serializer,
            _persistenceOptions.SaveDirectory,
            SaveFileCompressionMode,
            PushSessionError,
            ShouldFailPayloadWrite
        );

    private bool ShouldFailPayloadWrite()
    {
        var failValue = Get("fail_payload_write");
        return fail_payload_write
            || (failValue.VariantType == Variant.Type.Bool && failValue.AsBool());
    }

    private bool ShouldFailIndexWrite()
    {
        var failValue = Get("fail_index_write");
        return fail_index_write
            || (failValue.VariantType == Variant.Type.Bool && failValue.AsBool());
    }

}
