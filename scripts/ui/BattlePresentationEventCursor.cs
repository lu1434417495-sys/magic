using System;
using System.Collections.Generic;
using System.Linq;

internal readonly record struct BattlePresentationTimedEvent<T>(double At, T Value);

// Fixed, already-authored presentation events. Equal timestamps retain insertion order;
// seeking backwards requires a fresh playback rather than reapplying committed contacts.
internal sealed class BattlePresentationEventCursor<T>
{
    private readonly BattlePresentationTimedEvent<T>[] _events;
    private readonly Action<BattlePresentationTimedEvent<T>> _apply;
    private int _next;
    private bool _cancelled;
    private bool _advancing;

    internal BattlePresentationEventCursor(IEnumerable<BattlePresentationTimedEvent<T>> events,
        Action<BattlePresentationTimedEvent<T>> apply)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(apply);
        _events = events.ToArray();
        _apply = apply;
        double previous = 0;
        foreach (var entry in _events)
        {
            if (!double.IsFinite(entry.At) || entry.At < previous)
                throw new ArgumentException("Presentation events must have finite, nonnegative, ordered times.", nameof(events));
            previous = entry.At;
        }
    }

    internal void AdvanceTo(double elapsed)
    {
        if (!double.IsFinite(elapsed) || elapsed < 0) throw new ArgumentOutOfRangeException(nameof(elapsed));
        if (_cancelled || _advancing) return;
        _advancing = true;
        try
        {
            while (!_cancelled && _next < _events.Length && elapsed + 1e-7 >= _events[_next].At)
                _apply(_events[_next++]);
        }
        finally { _advancing = false; }
    }

    internal void Cancel() => _cancelled = true;
}
