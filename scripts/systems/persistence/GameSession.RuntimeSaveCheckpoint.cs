using System;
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
}
