// SPDX-License-Identifier: MIT
// What the greater-conjuration spells need that their blocks can't say (blocks/greater-conjuration.json).
//
// Conjure Animals: the summon caps live wolves at two even if the cast events are unavailable. A player who released either version
// can't start either again until the wolves' minute is up: SpellEvents.OnCastStart is cancelled before anything is spent (no mana, no
// charge), and the staff goes back to aiming as for a cast the game refuses. The timer starts at the release (OnCast), shared by both items.
//
// Blade Barrier: one waist attachment for the cast. The shader turns the six blades locally so that
// movement never has to wait for a packet from the server. Damage stays with the independent zone.
// The handlers are static, so the mod must register this class once:
//     GreaterConjuration.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads; Register clears the timers and starts again.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>The one-pair-at-a-time rule of Conjure Animals, and Blade Barrier's ring of blades on its caster.</summary>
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
    // Blade Barrier's two items, found the same way.
    private static volatile uint _barrier, _barrierEternal;
    private static Mod? _mod;
    private static Scheduler? _scheduler;
    private static WolfPack? _pack;
    private static bool _whirlFailSaid;

    /// <summary>How long Blade Barrier lasts: the zone's <c>seconds</c> in blocks/greater-conjuration.json (both versions), which this must equal.</summary>
    public const int BarrierSeconds = 15;

    /// <summary>Blade Barrier's ring of blades, a Kiln VFX block of this mod.</summary>
    internal static readonly VfxId BarrierWhirl = VfxId.Named(Mod, "blade-barrier-whirl");

    // Where the ring sits on the caster: at the root (the feet), 1 m up, about the waist.
    private static readonly Offset BarrierHeight = new(new Vector3(0, 1.0f, 0));

    /// <summary>Intended reach of the rotating blades, just inside the damage ring.</summary>
    public const float SwordsFrom = 1.28f, SwordsTo = 2.24f;

    // Tick thread only: each caster's newest ring, so a second cast takes over from the first instead of drawing two.
    private static readonly Dictionary<EntityId, int> Whirls = new();
    private static int _whirlCount;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad (tick thread): <c>GreaterConjuration.Register(this);</c> A second call
    /// replaces the first, so no handler runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate) ReadyAt.Clear();
        Whirls.Clear();
        _spell = _eternal = _barrier = _barrierEternal = 0;
        _whirlFailSaid = false;
        if (_mod != null) _mod.Context.Tick.Pre -= FindItems;
        _mod = mod;
        _scheduler = mod.Context.Scheduler;
        _pack = new WolfPack(mod.Context.Log);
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
                _log?.Warn($"more-spells: Conjure Animals can't prevent spending a charge on an early recast here: {ex.Message}");
            }
        });
    }

    // Tick thread: the items' ids, once the spell blocks are there; then it stops looking.
    private static void FindItems(in TickInfo tick)
    {
        if (_spell == 0 && Blocks.Find("conjure-animals", Mod) is SpellHandle h)
        {
            _eternal = h.Eternal?.Id ?? 0;
            _spell = h.Id;
        }
        if (_barrier == 0 && Blocks.Find("blade-barrier", Mod) is SpellHandle b)
        {
            _barrierEternal = b.Eternal?.Id ?? 0;
            _barrier = b.Id;
        }
        if (_spell != 0 && _barrier != 0 && _mod != null) _mod.Context.Tick.Pre -= FindItems;
    }

    /// <summary>Whether <paramref name="item"/> is Blade Barrier or its Eternal (false until the ids are found).</summary>
    internal static bool IsBladeBarrier(ItemId item) =>
        !item.IsNone && _barrier != 0 && (item.Value == _barrier || (_barrierEternal != 0 && item.Value == _barrierEternal));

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
        if (e.IsCanceled || e.IsNpc) return;
        if (IsBladeBarrier(e.Spell))
        {
            ShowWhirl(e.Caster);
            return;
        }
        if (!IsConjureAnimals(e.Spell)) return;
        var now = Environment.TickCount64;
        lock (Gate)
        {
            // drop the callers whose wait is long over, so the table stays as small as the players casting
            if (ReadyAt.Count > 64)
                foreach (var old in ReadyAt.Where(kv => kv.Value < now).Select(kv => kv.Key).ToList()) ReadyAt.Remove(old);
            ReadyAt[e.Caster] = now + WolvesSeconds * 1000L;
        }
        var caster = e.Caster;
        if (!caster.IsNone && _scheduler is { } scheduler && _pack is { } pack)
            scheduler.Post(() => _ = pack.OnSummon(caster, scheduler));
    }

    // Any thread (the release's handler): the ring goes on the caster on the tick thread, for the spell's time. It ends with the caster.
    private static void ShowWhirl(EntityId caster)
    {
        if (caster.IsNone || _scheduler is not { } scheduler) return;
        scheduler.Post(() => _ = WhirlAsync(caster, scheduler));
    }

    // Recasting or leaving ends the old attachment even before its finite lifetime elapses.
    private static async Task WhirlAsync(EntityId caster, Scheduler scheduler)
    {
        var mine = ++_whirlCount;
        Whirls[caster] = mine;
        var rings = new List<VfxHandle>();
        // The ring of swords of the recipe's look where the spell wears it (the show leaves the spell's "wear" to this), else today's.
        var look = LookGame.Spell("blade-barrier") is { Wear.Count: > 0 } worn && !worn.Keep.Contains("blade-barrier-whirl") ? worn : null;
        try
        {
            if (!Vfx.Available || World.Position(caster) == null) return;
            var time = TimeSpan.FromSeconds(BarrierSeconds);
            if (look == null) rings.Add(Vfx.PlayOn(BarrierWhirl, caster, Slot.Root, BarrierHeight, lifetime: time));
            else
                foreach (var part in look.Wear)
                    rings.Add(Vfx.PlayOn(GameLookWorld.Id(part.Piece), caster, Slot.Root, new Offset(new Vector3(0, LookShow.WornHeight + part.Up, 0)),
                        GameLookWorld.Params(part), time, part.Radius));
            if (rings.TrueForAll(r => r.IsNone)) return;
            var until = Environment.TickCount64 + BarrierSeconds * 1000L;
            while (Environment.TickCount64 < until && Whirls.TryGetValue(caster, out var now) && now == mine
                && World.Position(caster) != null)
                await scheduler.NextTick();
        }
        catch (Exception ex)
        {
            if (!_whirlFailSaid)
            {
                _whirlFailSaid = true;
                _log?.Warn($"more-spells: Blade Barrier's ring of blades can't be shown (the spell cuts the same): {ex.Message}");
            }
        }
        finally
        {
            foreach (var ring in rings)
                // today's ring goes at once; the look's swords fade as they are made to
                if (!ring.IsNone)
                    try { Vfx.Stop(ring, immediate: look == null); } catch (Exception) { /* the ring goes with its lifetime */ }
            if (Whirls.TryGetValue(caster, out var last) && last == mine) Whirls.Remove(caster);
        }
    }
}
