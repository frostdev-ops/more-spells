// SPDX-License-Identifier: MIT
namespace MoreSpells;

/// <summary>A sequence: what happens at which millisecond. <see cref="Play"/> runs each beat once and in order, however late or
/// uneven the ticks are, so a slow frame can delay a beat but never lose it or swap two.</summary>
internal sealed class Beats
{
    private readonly List<(int At, Action Do)> _beats = [];
    private int _next;

    /// <summary>Adds a beat. Beats at the same time keep the order they were added in.</summary>
    internal Beats At(int ms, Action act)
    {
        var i = _beats.Count;
        while (i > _next && _beats[i - 1].At > ms) i--;
        _beats.Insert(i, (ms, act));
        return this;
    }

    /// <summary>Runs every beat that is due <paramref name="elapsedMs"/> after the start. A beat may add more.</summary>
    internal void Play(long elapsedMs)
    {
        while (_next < _beats.Count && _beats[_next].At <= elapsedMs) _beats[_next++].Do();
    }

    internal bool Done => _next == _beats.Count;
}
