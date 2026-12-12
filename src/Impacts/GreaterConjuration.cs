// SPDX-License-Identifier: MIT
// What the greater-conjuration spells need that their blocks can't say (blocks/greater-conjuration.json).
//
// Conjure Animals: the summon caps live wolves at two even if the cast events are unavailable. A player who released either version
// can't start either again until the wolves' minute is up: SpellEvents.OnCastStart is cancelled before anything is spent (no mana, no
// charge), and the staff goes back to aiming as for a cast the game refuses. The timer starts at the release (OnCast), shared by both items.
//
// Blade Barrier: its ring of six swords (the "blade-barrier-whirl" VFX in blocks/greater-conjuration.json) circles the caster for the spell's
// 15 s at each release of Blade Barrier or its Eternal. The ring is one flat card (quad-xz) that the particles never turn themselves: a
// particle's spin turns its card about the card's own z, which for a flat card is a wheel, not a turntable (the first ring tipped up into
// the sky), and short-lived spinning cards blink as they hand over. Instead the effect is played at the caster's waist with Vfx.PlayAt and
// moved every tick (Vfx.Move) to where the caster is, turned a little further about world up: a card that doesn't face the camera is drawn
// with the effect's current rotation, so every card alive turns together and the ring stays level, steady and on the caster. The cards
// live 0.06 s with no fade, so the ring keeps up with a running caster. Where moves are off, the ring is attached at the root 1 m up
// instead: still level, and it follows, but it doesn't turn. A newer cast by the same caster takes over the ring. The zone can't show
// it: a zone that follows its caster re-shows its VFX at each hit, every half second. A look only: when the VFX can't play (no kiln.vfx,
// an old client) the spell cuts the same, with one log line.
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

    /// <summary>How fast the ring turns, in degrees a second: one turn every 3 s.</summary>
    public const float WhirlDegreesPerSecond = 120f;

    /// <summary>The swords' reach, which the cut zone (blocks/greater-conjuration.json) must match: pommels 1.28 m out and tips 2.24 m out
    /// (vfx/sword-ring.png is drawn for a 6 m card with hilts at 1.6 m and tips at 2.8 m; the VFX draws it 4.8 m across, 0.8 of that).</summary>
    public const float SwordsFrom = 1.28f, SwordsTo = 2.24f;

    // Tick thread only: each caster's newest ring, so a second cast takes over from the first instead of drawing two.
    private static readonly Dictionary<EntityId, int> Whirls = new();
    private static int _whirlCount;

    /// <summary>The ring's turn <paramref name="seconds"/> after it started: about world up, so the flat card stays level.</summary>
    internal static Quaternion WhirlTurn(double seconds) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(seconds * WhirlDegreesPerSecond * Math.PI / 180.0 % (2 * Math.PI)));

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

    // Tick thread. The ring at the caster's waist, moved to them and turned each tick for the spell's time; it goes out when they do,
    // when a newer cast of theirs takes over, or when a move is refused.
    private static async Task WhirlAsync(EntityId caster, Scheduler scheduler)
    {
        var mine = ++_whirlCount;
        Whirls[caster] = mine;
        VfxHandle ring = VfxHandle.None;
        try
        {
            if (!Vfx.Available || World.Position(caster) is not { } feet) return;
            if (!Vfx.MoveAvailable)
            {
                // no moves here: a still ring on the caster, level with the root, for the spell's time
                Vfx.PlayOn(BarrierWhirl, caster, Slot.Root, BarrierHeight, lifetime: TimeSpan.FromSeconds(BarrierSeconds));
                return;
            }
            ring = Vfx.PlayAt(BarrierWhirl, Waist(feet), WhirlTurn(0), lifetime: TimeSpan.FromSeconds(BarrierSeconds + 1));
            var t0 = Environment.TickCount64;
            while (true)
            {
                await scheduler.NextTick();
                if (!Whirls.TryGetValue(caster, out var now) || now != mine) return;
                var seconds = (Environment.TickCount64 - t0) / 1000.0;
                if (seconds >= BarrierSeconds || World.Position(caster) is not { } at) return;
                if (Vfx.Move(ring, Waist(at), WhirlTurn(seconds)) is VfxMoveResult.NotFound or VfxMoveResult.Unavailable or VfxMoveResult.Invalid)
                    return;
            }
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
            if (!ring.IsNone)
                try { Vfx.Stop(ring, immediate: true); } catch (Exception) { /* the ring goes with its lifetime */ }
            if (Whirls.TryGetValue(caster, out var last) && last == mine) Whirls.Remove(caster);
        }
    }

    private static WorldPosition Waist(WorldPosition feet) => new(feet.X, feet.Y + BarrierHeight.Local.Y, feet.Z);
}
