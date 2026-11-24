using System;
using System.Collections.Generic;
using System.Linq;

// A visual pause at the owning action's boundary phase, never a combat tick.
internal sealed class BattleBarrierPassagePlayback
{
    private readonly IBattlePresentationStage _stage;
    private readonly IReadOnlyList<BattleBarrierPresentation> _facts;
    private int _index;
    private double _elapsed;
    internal double DurationSeconds
    {
        get
        {
            double total = 0;
            for (int i = 0; i < _facts.Count; i++)
                total += i == _facts.Count - 1 && _facts[i].PassageStopped ? .55 : .13;
            return total;
        }
    }
    internal BattleBarrierPassagePlayback(IBattlePresentationStage stage, BattleActionPresentation action)
    {
        _stage = stage;
        _facts = (action?.BarrierInteractions ?? Array.Empty<BattleBarrierPresentation>())
            .Where(fact => fact.PassageFrom.HasValue).ToArray();
    }
    internal bool Advance(double delta)
    {
        if (_index >= _facts.Count) return false;
        if (_elapsed == 0) _stage.PresentBarrierContact(_facts[_index]);
        _elapsed += Math.Clamp(delta, 0, .05);
        double duration = _index == _facts.Count - 1 && _facts[_index].PassageStopped ? .55 : .13;
        if (_elapsed >= duration) { _index++; _elapsed = 0; }
        return true;
    }
}
