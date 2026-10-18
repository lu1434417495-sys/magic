using System;
using System.Collections.Generic;

internal sealed class BattleAiObservationScope : IDisposable
{
    private readonly BattleAiContext _context;
    private readonly BattleState _state;
    private readonly BattleUnitState _actor;
    private readonly IReadOnlyList<BattleObservationClue> _clues;

    internal BattleAiObservationScope(BattleAiContext context)
    {
        _context = context;
        _state = context.state;
        _actor = context.unit_state;
        _clues = context.ObservationClues;
        context.ObservationClues = BattleObservationRules.CollectClues(_state, _actor.faction_id);
        bool concealedEnemy = false;
        foreach (var unit in _state.Units())
            if (!BattleObservationRules.CanTarget(_state, context.grid_service, _actor, unit)) { concealedEnemy = true; break; }
        if (!concealedEnemy) return;
        var detached = BattleObservationRules.CreateObservedPreviewState(_state, context.grid_service, _actor);
        context.state = detached.State;
        context.unit_state = detached.GetUnit(_actor.unit_id);
    }

    public void Dispose()
    {
        _context.state = _state;
        _context.unit_state = _actor;
        _context.ObservationClues = _clues;
    }
}
