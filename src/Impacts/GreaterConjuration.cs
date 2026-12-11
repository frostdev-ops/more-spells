// SPDX-License-Identifier: MIT
// What the greater-conjuration spells need that their blocks can't say (blocks/greater-conjuration.json).
//
// Conjure Animals: one pair of wolves per caster at a time. Kiln's summon has no cap and no "one at a time", so each cast would add two more
// wolves for a minute and a caster with mana to spare could keep a pack of ten. Here a caster who released Conjure Animals or its Eternal
// can't start either again until the wolves' minute is up: SpellEvents.OnCastStart is cancelled before anything is spent (no mana, no
// charge), and the staff goes back to aiming as for a cast the game refuses. The timer starts at the release (OnCast), shared by both items.
// The handlers are static, so the mod must register this class once:
//     GreaterConjuration.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads; Register clears the timers and starts again.
using Kiln;

namespace MoreSpells;

/// <summary>The one-pair-at-a-time rule of Conjure Animals.</summary>
public static class GreaterConjuration
{
    private const string Mod = "more-spells";

    /// <summary>How long a caster waits after a cast of Conjure Animals: the wolves' time, the summon's <c>seconds</c> in
    /// blocks/greater-conjuration.json, which this must equal.</summary>
    public const int WolvesSeconds = 60;

    private static Logger? _log;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly object Gate = new();
    // When each caster may call wolves again, as Environment.TickCount64.
    private static readonly Dictionary<EntityId, long> ReadyAt = new();
    // The two items' ids, found on the tick thread once the blocks are defined; the handlers read them on the game's job threads.
    private static volatile uint _spell, _eternal;
    private static Mod? _mod;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad (tick thread): <c>GreaterConjuration.Register(this);</c> A second call
    /// replaces the first, so no handler runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate) ReadyAt.Clear();
        _spell = _eternal = 0;
        if (_mod != null) _mod.Context.Tick.Pre -= FindItems;
        _mod = mod;
        mod.Context.Tick.Pre += FindItems;
        // SpellEvents takes subscriptions on the tick thread only; OnLoad runs there on a dedicated server, not in a client
        mod.Context.Scheduler.Post(() =>
        {
            try
            {
                Subscriptions.Add(SpellEvents.OnCastStart(OnCastStart));
                // last of all handlers, so a release another handler cancels starts no wait
                Subscriptions.Add(SpellEvents.OnCast(OnCast, int.MinValue));
            }
            catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException)
            {
                _log?.Warn($"more-spells: Conjure Animals can't be held to one pair of wolves here, spell casts are not reported: {ex.Message}");
            }
        });
    }

    // Tick thread: the items' ids, once the spell block is there; then it stops looking.
    private static void FindItems(in TickInfo tick)
    {
        if (_spell != 0 || Blocks.Find("conjure-animals", Mod) is not SpellHandle h) return;
        _eternal = h.Eternal?.Id ?? 0;
        _spell = h.Id;
        if (_mod != null) _mod.Context.Tick.Pre -= FindItems;
    }

    /// <summary>Whether <paramref name="item"/> is Conjure Animals or its Eternal (false until the ids are found).</summary>
    internal static bool IsConjureAnimals(ItemId item) =>
        !item.IsNone && _spell != 0 && (item.Value == _spell || (_eternal != 0 && item.Value == _eternal));

    /// <summary>Whether a caster whose wolves' time ends at <paramref name="readyAt"/> may cast again at <paramref name="now"/>. Pure.</summary>
    internal static bool Ready(long? readyAt, long now) => readyAt is not { } at || now >= at;

    private static void OnCastStart(ref SpellCastStartEvent e)
    {
        if (!IsConjureAnimals(e.Spell)) return;
        long? at;
        lock (Gate) at = ReadyAt.TryGetValue(e.Caster, out var t) ? t : null;
        if (!Ready(at, Environment.TickCount64)) e.Cancel();
    }

    private static void OnCast(ref SpellCastEvent e)
    {
        if (e.IsCanceled || e.IsNpc || !IsConjureAnimals(e.Spell)) return;
        var now = Environment.TickCount64;
        lock (Gate)
        {
            // drop the callers whose wait is long over, so the table stays as small as the players casting
            if (ReadyAt.Count > 64)
                foreach (var old in ReadyAt.Where(kv => kv.Value < now).Select(kv => kv.Key).ToList()) ReadyAt.Remove(old);
            ReadyAt[e.Caster] = now + WolvesSeconds * 1000L;
        }
    }
}
