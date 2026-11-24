using System;
using Godot;

internal partial class BattleMovementService
{
    private StringName _followupOpportunityExemptUnitId = "";
    internal IDisposable BeginFollowupOpportunityExemption(StringName triggerTargetId)
    {
        var previous = _followupOpportunityExemptUnitId;
        _followupOpportunityExemptUnitId = triggerTargetId;
        return new FollowupOpportunityScope(this, previous);
    }
    private sealed class FollowupOpportunityScope : IDisposable
    {
        private BattleMovementService _owner;
        private readonly StringName _previous;
        internal FollowupOpportunityScope(BattleMovementService owner, StringName previous)
        { _owner = owner; _previous = previous; }
        public void Dispose()
        {
            if (_owner == null) return;
            _owner._followupOpportunityExemptUnitId = _previous;
            _owner = null;
        }
    }
}
