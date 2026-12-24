// SPDX-License-Identifier: MIT
// The spells' sounds in the game. Every one is the game's own sound, named by GUID (tools/spell-sounds.json); the data pack
// (content/spell-sounds.json) carries the casts and flights the game's own data can play, and this plays the rest: it listens to casts,
// hits and statuses, and a few natives the blocks run (where a zone appears, what a status does on a hit), and feeds SoundDesk.
//
// All of it runs where the world is simulated (a dedicated server, or the host's server). Kiln sends each sound to the players near it,
// once each, and their own volume sliders apply. A joined player's game hears nothing from here itself, so nothing sounds twice.
//
// Handlers and natives run on job threads: they only queue. The tick does the work. A sound that cannot play costs nothing but one log
// line: nothing here is waited for by a spell.
//
// Timeline is the show's one queue of late things: add to it on the tick thread (inside SpellSounds.Later).
using System.Collections.Concurrent;
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Plays the sounds of the spells. Register from the mod's OnLoad, Unload from its OnUnload.</summary>
public static class SpellSounds
{
    private const string ModId = "more-spells";
    /// <summary>A zone that appears this long after its caster's cast of a zone spell is that cast's.</summary>
    private const int ZoneJoinMs = 1500;

    internal static readonly Timeline Timeline = new();
    private static readonly ConcurrentQueue<Action<SoundDesk, long>> Inbox = new();
    private static readonly ConcurrentDictionary<EntityId, (string Spell, long At)> ZoneCasts = new();
    private static readonly HashSet<string> Said = [];
    private static readonly List<IDisposable> Subscriptions = [];
    private static Logger? _log;
    private static SoundTable? _table;
    private static SoundDesk? _desk;
    private static Dictionary<ItemId, string> _spells = [];
    private static HashSet<string> _statuses = [];
    private static HashSet<string> _zoned = [];
    private static readonly Dictionary<string, uint> StatusIds = new(StringComparer.Ordinal);

    internal static void Register(Mod mod)
    {
        Unload();
        _log = mod.Context.Log;
        lock (Said) Said.Clear();
        _table = SoundTable.Parse(ReadTable());
        _desk = new SoundDesk(_table, new Speakers(), new GameWorld(), Timeline, ex => Say("a late sound", ex));
        _spells = Items(_table);
        _statuses = _table.Spells.Values.SelectMany(m => m.Values).Where(m => m.Play == "status").Select(m => m.Status).ToHashSet();
        _zoned = _table.Spells.Where(s => s.Value.Values.Any(m => m.Play == "zone")).Select(s => s.Key).ToHashSet();

        // SpellEvents takes subscriptions on the tick thread only; OnLoad runs there on a dedicated server, not in a client
        mod.Context.Scheduler.Post(() =>
        {
            // last of all: a start that another handler refuses is asked again every step
            Subscribe(() => SpellEvents.OnCastStart(OnCastStart, int.MinValue), "casts starting, so no spell swells while it charges");
            Subscribe(() => SpellEvents.OnCast(OnCast), "casts");
            Subscribe(() => SpellEvents.OnImpact(OnImpact), "hits");
        });
        Subscribe(() => Events.On<BuffGainedEvent>(OnBuffGained), "statuses");
        Subscribe(() => Events.On<BuffEndedEvent>(e =>
        {
            if (StatusName(e.Buff.Value) is { } name) Later((d, _) => d.StatusOff(name, e.Target));
        }), "statuses ending");
        Subscribe(() => Events.On<EntityDeathEvent>(e => Gone(e.Victim)), "deaths");
        Subscribe(() => Events.On<PlayerLeftEvent>(e => Gone(e.Player.Entity)), "players leaving");
        Subscribe(() => Events.On<ServerStoppingEvent>(_ => Reset()), "the world stopping");
        mod.Context.Tick.Pre += Update;
    }

    /// <summary>Ends every loop: the mod is unloading.</summary>
    internal static void Unload()
    {
        foreach (var subscription in Subscriptions) subscription.Dispose();
        Subscriptions.Clear();
        Reset();
        _desk = null;
    }

    private static void Reset()
    {
        Inbox.Clear();
        ZoneCasts.Clear();
        try { _desk?.Reset(); }
        catch (Exception ex) { Say("ending the spells' sounds", ex); }
    }

    /// <summary>Does <paramref name="work"/> on the tick thread, at its next step. Any thread.</summary>
    internal static void Later(Action<SoundDesk, long> work)
    {
        if (_desk != null) Inbox.Enqueue(work);
    }

    /// <summary>The spell's own code saying one of its moments happened (the table's "event" and "launch" moments). Any thread.</summary>
    internal static void Moment(string spell, string moment, EntityId caster, WorldPosition at, int rep = -1) =>
        Later((d, now) => d.Event(now, spell, moment, caster, at, default, rep));

    /// <summary>A moment that is heard on <paramref name="on"/>, wherever it is by then. Any thread.</summary>
    internal static void MomentOn(string spell, string moment, EntityId caster, EntityId on) => Later((d, now) =>
    {
        if (World.Position(on) is { } at) d.Event(now, spell, moment, caster, at, on);
    });

    /// <summary>The spell an item is, Eternal or not, or null.</summary>
    internal static string? SpellOf(ItemId item)
    {
        if (item.IsNone) return null;
        if (_spells.TryGetValue(item, out var spell)) return spell;
        return CoreSpells.SpellOf(item) switch
        {
            CoreSpells.Spell.FireBreath => "fire-breath",
            CoreSpells.Spell.IceBeam => "ice-beam",
            CoreSpells.Spell.Meteor => "meteor",
            CoreSpells.Spell.DrainLife => "drain-life",
            _ => null,
        };
    }

    /// <summary>The item ids of the block spells in the table (their names give them, on every thread).</summary>
    internal static Dictionary<ItemId, string> Items(SoundTable table)
    {
        var items = new Dictionary<ItemId, string>();
        foreach (var spell in table.Spells.Keys)
        {
            items[GreaterEvocation.ItemOf(spell)] = spell;
            items[GreaterEvocation.ItemOf(spell + "-eternal")] = spell;
        }
        return items;
    }

    internal static string ReadTable()
    {
        using var stream = typeof(SpellSounds).Assembly.GetManifestResourceStream("SpellSounds.json")
            ?? throw new InvalidOperationException("SpellSounds.json is not in the mod");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // ------------------------------------------------------------------------------------------------------- listening -----

    private static void OnCastStart(ref SpellCastStartEvent start)
    {
        if (start.IsCanceled || !start.Caster.IsPlayer || SpellOf(start.Spell) is not { } spell) return;
        var caster = start.Caster;
        var charge = (int)Math.Min(start.ChargeTime.TotalMilliseconds, 60_000);
        Later((d, now) =>
        {
            if (World.Position(caster) is { } at) d.Charging(now, spell, caster, at, charge);
        });
    }

    private static void OnCast(ref SpellCastEvent cast)
    {
        // Every release counts, whatever it spawns: the darts' shots are "impact" releases. SoundDesk hears one cast once.
        if (cast.IsCanceled || cast.IsNpc || cast.Caster.IsNone) return;
        var table = _table;
        if (table == null || SpellOf(cast.Spell) is not { } spell) return;
        var caster = cast.Caster;
        var sequence = cast.SequenceId;
        if (_zoned.Contains(spell)) ZoneCasts[caster] = (spell, Environment.TickCount64);
        Later((d, now) =>
        {
            if (World.Position(caster) is { } at) d.Released(now, spell, caster, at, sequence, () => Aim(caster));
        });
    }

    private static WorldPosition? Aim(EntityId caster)
    {
        try { return Players.AimPoint(caster, 60)?.Position; }
        catch (KilnUnavailableException ex)
        {
            Say("no aim point, so Meteor's burst is not heard", ex);
            return null;
        }
    }

    private static void OnImpact(ref SpellImpactEvent impact)
    {
        if (impact.IsNpc || impact.Caster.IsNone) return;
        var table = _table;
        if (table == null || SpellOf(impact.Spell) is not { } spell) return;
        if (table.Moment(spell, "hit") is not { Play: "impact" or "struck" or "tick" }) return;
        EntityId caster = impact.Caster, delivery = impact.Delivery, target = impact.Target;
        var kind = impact.Kind;
        var at = impact.Position;
        var drains = CoreSpells.IsDrainLife(impact.Spell);
        Later((d, now) =>
        {
            // Drain Life's hit is the sound of a health orb: a thing gives none back, and heals nobody (CoreSpells).
            if (drains && !Foes.HasLife(caster, target)) return;
            // A status put on a foe has no place of its own.
            var where = at != default ? at : World.Position(target.IsNone ? delivery : target);
            if (where is { } place) d.Impact(now, spell, caster, delivery, target, kind, place);
        });
    }

    private static void OnBuffGained(BuffGainedEvent e)
    {
        if (StatusName(e.Buff.Value) is not { } name) return;
        var target = e.Target;
        var remaining = e.Remaining;
        Later((d, now) =>
        {
            if (World.Position(target) is { } at) d.StatusOn(now, name, target, remaining, at);
        });
    }

    private static void Gone(EntityId who)
    {
        if (who.IsNone) return;
        ZoneCasts.TryRemove(who, out _);
        // the show hears it here too: a late blow is seen exactly when it is heard
        Later((d, _) => { d.Gone(who); LookGame.Gone(who); });
    }

    // --------------------------------------------------------------------------------------------------------- natives -----
    // Run by the blocks. Each answers true (the effect goes on) and only queues.

    /// <summary>Whether <paramref name="spell"/>'s zone will say where it appeared (<see cref="SoundZone"/>), so that its look can wait for it.</summary>
    internal static bool Signals(string spell) => _desk != null && _zoned.Contains(spell);

    /// <summary>A zone spell's onCast: self is the zone, which has its place a step later. One aimed at no place it can stand is gone by
    /// then: no zone, no sound.</summary>
    [ImpactNative("SoundZone")]
    public static bool SoundZone(in NativeContext ctx, EntityId self, EntityId caster)
    {
        if (!ZoneCasts.TryGetValue(caster, out var cast) || Environment.TickCount64 - cast.At > ZoneJoinMs) return true;
        Later((d, now) =>
        {
            if (World.Position(self) is not { } at) return;
            d.Zone(now, cast.Spell, caster, self, at);
            LookGame.Zone(cast.Spell, caster, self, at);
        });
        return true;
    }

    [ImpactNative("AgathysSound")]
    public static bool AgathysSound(in NativeContext ctx, EntityId caster, Vector3 position)
    {
        LookGame.Strike("armor-of-agathys", caster, caster);   // the plates light up on whoever wears them
        return Strike("armor-of-agathys", "hit", caster, position);
    }

    [ImpactNative("SearingSound")]
    public static bool SearingSound(in NativeContext ctx, EntityId caster, Vector3 position) => Strike("searing-strike", "hit", caster, position);

    [ImpactNative("ThunderSound")]
    public static bool ThunderSound(in NativeContext ctx, EntityId caster, Vector3 position) => Strike("thunder-strike", "hit", caster, position);

    [ImpactNative("SpiritSound")]
    public static bool SpiritSound(in NativeContext ctx, EntityId caster, Vector3 position) => Strike("spirit-guardians", "hit", caster, position);

    [ImpactNative("ShapeEarthSound")]
    public static bool ShapeEarthSound(in NativeContext ctx, EntityId caster, Vector3 position)
    {
        LookGame.Reached("shape-earth", caster, position);
        return Strike("shape-earth", "landing", caster, position);
    }

    private static bool Strike(string spell, string moment, EntityId caster, Vector3 position)
    {
        Moment(spell, moment, caster, new WorldPosition(position.X, position.Y, position.Z));
        return true;
    }

    // ----------------------------------------------------------------------------------------------------------- the tick -----

    private static void Update(in TickInfo tick)
    {
        var desk = _desk;
        if (desk == null || Inbox.IsEmpty && !desk.Watches && Timeline.Count == 0) return;
        var now = Environment.TickCount64;
        while (Inbox.TryDequeue(out var work))
        {
            try { work(desk, now); }
            catch (Exception ex) { Say("a spell's sound", ex); }
        }
        try { desk.Tick(now); }
        catch (Exception ex) { Say("the spells' sounds", ex); }
    }

    /// <summary>The place <paramref name="metres"/> in front of <paramref name="at"/>, on the level, for someone turned so.</summary>
    internal static WorldPosition InFront(WorldPosition at, Quaternion turned, float metres)
    {
        var way = Vector3.Transform(Vector3.UnitZ, turned) with { Y = 0 };
        if (!(way.LengthSquared() > 1e-6f)) return at;
        way = Vector3.Normalize(way) * metres;
        return new WorldPosition(at.X + way.X, at.Y, at.Z + way.Z);
    }

    private static string? StatusName(uint id)
    {
        lock (StatusIds)
        {
            foreach (var name in _statuses)
            {
                if (!StatusIds.TryGetValue(name, out var known) || known == 0) known = StatusIds[name] = Blocks.Find(name, ModId)?.Id ?? 0;
                if (known == id && id != 0) return name;
            }
        }
        return null;
    }

    private static void Subscribe(Func<IDisposable> subscribe, string what)
    {
        try { Subscriptions.Add(subscribe()); }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException)
        {
            Say($"the spells' sounds do not hear {what}", ex);
        }
    }

    /// <summary>One log line for each cause, not one for each cast.</summary>
    private static void Say(string what, Exception ex)
    {
        var cause = $"{what}: {ex.GetType().Name}";
        lock (Said)
            if (!Said.Add(cause)) return;
        _log?.Warn($"more-spells: {what}: {ex.Message}");
    }

    private sealed class Speakers : ISoundOut
    {
        public object? Play(Guid cue, SoundSpot spot, float volume, float radius)
        {
            try
            {
                var sound = !spot.Follow.IsNone && World.Transform(spot.Follow) != null
                    ? Sound.PlayOn(SoundId.Of(cue), spot.Follow, volume)
                    : Sound.PlayAt(SoundId.Of(cue), spot.At, volume, radius);
                return sound.IsNone ? null : sound;
            }
            catch (Exception ex)
            {
                Say("a sound does not play", ex);
                return null;
            }
        }

        public void Stop(object sound, TimeSpan fade)
        {
            try { Sound.Stop((SoundHandle)sound, fade); }
            catch (Exception ex) { Say("a sound does not stop", ex); }
        }
    }

    private sealed class GameWorld : ISoundWorld
    {
        public WorldPosition? Ahead(EntityId who, float metres)
        {
            try { return World.Transform(who) is { } t ? InFront(t.Position, t.Rotation, metres) : null; }
            catch (Exception ex) { Say("a caster's way cannot be read", ex); return null; }
        }

        // A question that cannot be answered ends the loop that asks (or leaves it to its status, or its time limit): never keeps it on.
        public bool Exists(EntityId thing)
        {
            try { return World.Exists(thing); }
            catch (Exception ex) { Say("the world cannot be asked", ex); return false; }
        }

        public (uint Sequence, long Started)? ActionOf(EntityId actor)
        {
            try { return Abilities.SequenceOf(actor) is { } s ? (s.Sequence, s.TriggerTime) : null; }
            catch (Exception ex) { Say("a cast cannot be read", ex); return null; }
        }

        public bool? HasStatus(EntityId thing, string status)
        {
            try
            {
                var id = Blocks.Find(status, ModId)?.Id ?? 0;
                return id == 0 ? null : Abilities.BuffsOf(thing).Any(b => b.Id == id);
            }
            catch (Exception ex) { Say("a status cannot be read", ex); return null; }
        }
    }
}
