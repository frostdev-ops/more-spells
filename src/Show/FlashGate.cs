// SPDX-License-Identifier: MIT
namespace MoreSpells;

/// <summary>Photosensitive safety: at most three full-screen flashes in any second, whatever the settings and however many spells
/// go off together (WCAG 2.3.1's limit). A flash that is refused is left out, not put off.</summary>
internal sealed class FlashGate
{
    internal const int Most = 3, WindowMs = 1000;
    private readonly Queue<long> _shown = new();

    internal bool Take(long nowMs)
    {
        while (_shown.TryPeek(out var at) && nowMs - at > WindowMs) _shown.Dequeue();
        if (_shown.Count >= Most) return false;
        _shown.Enqueue(nowMs);
        return true;
    }
}
