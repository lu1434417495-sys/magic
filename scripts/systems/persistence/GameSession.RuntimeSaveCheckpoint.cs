using System;
using System.Collections.Generic;
using Godot;

public partial class GameSession
{
    // Opaque to runtime transactions: only the session knows its save bookkeeping.
    internal sealed class RuntimeSaveCheckpoint
    {
        private readonly GameSession _owner;
        private readonly bool _battleSaveLockEnabled;
        private readonly bool _battleSaveDirty;
        private readonly bool _runtimeSaveDirty;
        private readonly StringNameList _runtimeSaveDirtyScopes;
        private readonly int _lastSaveError;
        private readonly StringName _lastSaveErrorReason;
        private readonly bool _postDecodeSavePending;
        private readonly StringNameList _postDecodeSaveReasons;

        internal RuntimeSaveCheckpoint(GameSession session)
        {
            _owner = session;
            _battleSaveLockEnabled = session._battle_save_lock_enabled;
            _battleSaveDirty = session._battle_save_dirty;
            _runtimeSaveDirty = session._runtime_save_dirty;
            _runtimeSaveDirtyScopes = session._runtime_save_dirty_scopes.Duplicate();
            _lastSaveError = session._last_save_error;
            _lastSaveErrorReason = session._last_save_error_reason;
            _postDecodeSavePending = session._post_decode_save_pending;
            _postDecodeSaveReasons = session._post_decode_save_reasons.Duplicate();
        }

        internal void Restore(GameSession session)
        {
            if (!ReferenceEquals(_owner, session))
                throw new InvalidOperationException("A save checkpoint belongs to its capturing session.");

            session._battle_save_lock_enabled = _battleSaveLockEnabled;
            session._battle_save_dirty = _battleSaveDirty;
            session._runtime_save_dirty = _runtimeSaveDirty;
            session._runtime_save_dirty_scopes = _runtimeSaveDirtyScopes.Duplicate();
            session._last_save_error = _lastSaveError;
            session._last_save_error_reason = _lastSaveErrorReason;
            session._post_decode_save_pending = _postDecodeSavePending;
            session._post_decode_save_reasons = _postDecodeSaveReasons.Duplicate();
        }
    }

    internal RuntimeSaveCheckpoint CaptureRuntimeSaveCheckpoint() => new(this);

    internal void RestoreRuntimeSaveCheckpoint(RuntimeSaveCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        checkpoint.Restore(this);
    }

    // Session staging is independent of a command's runtime mutation scope. Every
    // total-save commit stages world/coord, and allocators may stage world state
    // even before commit. Keep only a private top-level copy: these session payloads
    // are replaced whole, and their nested graphs are never exposed for mutation.
    internal sealed class RuntimeStagingCheckpoint
    {
        private readonly GameSession _owner;
        private readonly Dictionary<string, object> _worldData;
        private readonly Dictionary<string, object> _activeSaveMeta;
        private readonly Vector2I _playerCoord;
        private readonly RuntimeSaveCheckpoint _saveCheckpoint;

        internal RuntimeStagingCheckpoint(GameSession session)
        {
            _owner = session;
            _worldData = new Dictionary<string, object>(session._worldData, StringComparer.Ordinal);
            _activeSaveMeta = new Dictionary<string, object>(session._activeSaveMeta, StringComparer.Ordinal);
            _playerCoord = session._player_coord;
            _saveCheckpoint = session.CaptureRuntimeSaveCheckpoint();
        }

        internal void Restore(GameSession session, PartyState partyState)
        {
            if (!ReferenceEquals(_owner, session))
                throw new InvalidOperationException("A staging checkpoint belongs to its capturing session.");

            if (partyState != null)
                session.ReplacePartyStateOutOfBand(partyState);
            session.ReplaceWorldDataOwnedPlain(_worldData);
            session.ReplaceActiveSaveMetaPlain(_activeSaveMeta);
            session._player_coord = _playerCoord;
            _saveCheckpoint.Restore(session);
        }
    }

    internal RuntimeStagingCheckpoint CaptureRuntimeStagingCheckpoint() => new(this);

    internal void RestoreRuntimeStagingCheckpoint(
        RuntimeStagingCheckpoint checkpoint,
        PartyState partyState = null
    )
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        checkpoint.Restore(this, partyState);
    }

    // Party-only rollback must retire the displaced graph just like full session
    // restoration. Other borrowers may still hold it and must not write it back.
    internal void RestorePartyStateForRollback(PartyState partyState, RuntimeSaveCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(partyState);
        ArgumentNullException.ThrowIfNull(checkpoint);
        checkpoint.Restore(this); // Verify the session owner before replacing any graph.
        ReplacePartyStateOutOfBand(partyState);
    }
}
