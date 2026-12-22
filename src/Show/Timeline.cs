// SPDX-License-Identifier: MIT
// One queue of things to do later, for the show's pieces that start after their spell: the sounds' layers (SpellSounds), and whatever
// else is late (SpellSounds.Timeline is the one instance; add to it instead of counting ticks again).
//
// Not thread safe on purpose: everything runs on the server's tick thread. A handler on a job thread puts its work in SpellSounds'
// inbox first (SpellSounds.Later), which the tick drains.
namespace MoreSpells;

/// <summary>Actions waiting for their time, in the order of their times (same time: the order they were added).</summary>
internal sealed class Timeline
{
    private readonly List<(long Due, object? Owner, Action Do)> _queue = [];

    internal int Count => _queue.Count;

    /// <summary>Runs <paramref name="act"/> at the first <see cref="Run"/> whose time is <paramref name="due"/> (ms) or later.
    /// <paramref name="owner"/> is what <see cref="Cancel"/> takes it back by.</summary>
    internal void At(long due, Action act, object? owner = null)
    {
        var i = _queue.Count;
        while (i > 0 && _queue[i - 1].Due > due) i--;
        _queue.Insert(i, (due, owner, act));
    }

    /// <summary>Drops everything added with <paramref name="owner"/> that has not run.</summary>
    internal void Cancel(object owner) => _queue.RemoveAll(e => ReferenceEquals(e.Owner, owner));

    internal void Clear() => _queue.Clear();

    /// <summary>Runs what is due at <paramref name="now"/>, one by one; one that throws is told to <paramref name="failed"/> and the
    /// rest still run.</summary>
    internal void Run(long now, Action<Exception> failed)
    {
        while (_queue.Count > 0 && _queue[0].Due <= now)
        {
            var act = _queue[0].Do;
            _queue.RemoveAt(0);
            try { act(); }
            catch (Exception ex) { failed(ex); }
        }
    }
}
