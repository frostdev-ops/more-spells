// SPDX-License-Identifier: MIT
// The areas of the spells hurt the things of the world too: crates, doors, furniture. Kiln's zones, circles, cones and bursts reach creatures
// only. So the blocks of those spells run PropArea or PropBurst below, and this finds the things there and hits them:
//
//   1. a feeler (content/core.json, programs/prop_feel.kimp), an explosion of the game without a look, a sound or a hit, touches what is
//      around and says so. One for a spell that stays where it is, one now and then for one that walks.
//   2. what may break (Breaks) and stands in the spell's shape (PropAreas.cs) is hit as often as the spell hits creatures, with the wood,
//      stone and metal damage of its block, through the game's own applyDamage from the caster (programs/prop_hits.kimp). The game gives a
//      thing its health at its first hit, breaks it and drops what it holds as it does for a hit of its own.
//
// Not hit: what the game itself shields (things with their own damage susceptibility, the flame altar), and crops, plants, trees and ore, so
// that no area fells a wood or a garden. What a bolt or a meteor strikes is the game's own hit and not decided here.
//
// Drain Life, Venom Darts, Cloudkill (0.3.7) and Stinking Cloud (0.3.8) leave things alone: they have no wood, stone or metal damage at all.
//
// The game gives the entity number of a thing that is gone to whatever comes next, anywhere in the world. So a number is used only while its
// thing stands where it was found (Stands), and a zone's only while the zone's program runs there (Lasts).
//
// All of it runs where the world is simulated. Natives and the cast handler run on job threads: they only queue. The tick does the work, a
// bounded part of it in one step.
using System.Collections.Concurrent;
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Lets the areas of the spells damage things. Register from the mod's OnLoad.</summary>
public static class PropBreaking
{
    private const string ModId = "more-spells";
    /// <summary>The things one program hits, its Target0 to Target15 (tools/programs/prop-hits.py).</summary>
    internal const int Slots = 16;
    /// <summary>The most programs started in one step, for all casters together.</summary>
    private const int ProgramsPerStep = 4;
    /// <summary>The most areas at once: a cast past it hurts creatures only.</summary>
    private const int MostAreas = 64;
    /// <summary>With this many programs waiting for their step, no area hits again before some of them have run.</summary>
    private const int MostWaiting = 80;
    /// <summary>A feeler that has said nothing by then is not waited for.</summary>
    private const int FeelMs = 1500;

    internal static readonly Guid HitProgram = new("6d6f7265-7370-656c-8c73-000000000001");
    internal static readonly Guid FeelProgram = new("6d6f7265-7370-656c-8c73-000000000002");
    private const uint ProgramType = 0xd4922d88;   // keen::ImpactProgram

    /// <summary>The spells whose blocks run PropArea or PropBurst.</summary>
    internal static readonly string[] Spells =
    [
        "thunderclap", "burning-hands", "thunderwave", "frost-shard", "drenching-orb", "shatter", "ice-storm", "cone-of-cold", "prismatic-spray",
        "spike-growth", "blade-barrier", "earthquake", "moonbeam", "flaming-sphere", "call-lightning", "wall-of-fire",
        "void-hunger", "circle-of-death",
    ];

    private enum Say { Area, Burst, Blast, Touched, Felt }
    private readonly record struct Said(Say What, EntityId Who, EntityId Other, uint Program = 0, WorldPosition At = default, PropArea? Area = null);

    /// <summary>An area at work.</summary>
    private sealed class Work(PropArea area, EntityId caster, EntityId zone, WorldPosition at, Vector3 way, long now)
    {
        public readonly PropArea Area = area;
        public readonly EntityId Caster = caster, Zone = zone;
        public readonly uint ZoneProgram = zone.IsNone ? 0 : Abilities.ProgramOf(zone);
        public readonly long Began = now;
        public WorldPosition At = at, FeltAt = at;
        public Vector3 Way = way;
        public int Hits;
        public bool Feels;
        public List<Thing>? Things;
    }

    private readonly record struct Thing(EntityId Id, WorldPosition At);
    private sealed class Feeler(Work work, long until) { public readonly Work Work = work; public readonly long Until = until; public readonly HashSet<EntityId> Touched = []; }
    private readonly record struct Hit(EntityId Caster, Thing[] Things, PropDamage Damage);

    private static readonly ConcurrentQueue<Said> Inbox = new();
    private static readonly ConcurrentDictionary<(EntityId Caster, string Spell), bool> Eternals = new();
    private static readonly List<Work> Works = [];
    private static readonly Dictionary<EntityId, Feeler> Feeling = [];
    private static readonly Queue<Hit> Hits = [];
    private static readonly HashSet<EntityId> Struck = [];
    private static readonly Dictionary<Guid, bool> Breakable = [];
    private static readonly HashSet<string> Warned = [];
    private static Dictionary<ItemId, (string Spell, bool Eternal)> _items = [];
    private static Dictionary<uint, (string Spell, bool Eternal)> _programs = [];
    private static Logger? _log;

    internal static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        Reset();
        try
        {
            Assets.Register(new AssetKey(HitProgram, ProgramType), Read("prop_hits.bin"));
            Assets.Register(new AssetKey(FeelProgram, ProgramType), Read("prop_feel.bin"));
        }
        catch (KilnUnavailableException ex)
        {
            // the spells themselves still work
            Warn("the spells' areas don't hurt things here", ex);
            return;
        }
        _items = Spells.SelectMany(s => new[] { (Item: GreaterEvocation.ItemOf(s), Spell: s, Eternal: false), (Item: GreaterEvocation.ItemOf(s + "-eternal"), Spell: s, Eternal: true) })
            .ToDictionary(i => i.Item, i => (i.Spell, i.Eternal));
        // SpellEvents takes subscriptions on the tick thread only; OnLoad runs there on a dedicated server, not in a client
        mod.Context.Scheduler.Post(() =>
        {
            try { SpellEvents.OnCast(OnCast, int.MinValue); }   // last: after a mod that cancels the cast
            catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException) { Warn("an Eternal's areas hit things as the plain spell's do", ex); }
        });
        Events.On<PlayerLeftEvent>(e =>
        {
            foreach (var spell in Spells) Eternals.TryRemove((e.Player.Entity, spell), out _);
            Works.RemoveAll(w => w.Caster == e.Player.Entity);
        });
        Events.On<ServerStoppingEvent>(_ => Reset());
        mod.Context.Tick.Pre += Update;
    }

    private static void Reset()
    {
        Inbox.Clear();
        Eternals.Clear();
        Works.Clear();
        Feeling.Clear();
        Hits.Clear();
        Breakable.Clear();   // the next world may have other mods' things
        _programs = [];
        Warned.Clear();
    }

    internal static byte[] Read(string program)
    {
        using var stream = typeof(PropBreaking).Assembly.GetManifestResourceStream("programs/" + program)
            ?? throw new InvalidOperationException(program + " is not in the mod");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    // ------------------------------------------------------------------------------------------------ job threads: only queue -----

    /// <summary>A spell without an Eternal delivery of its own has one program for both, so the cast says which it is.</summary>
    private static void OnCast(ref SpellCastEvent cast)
    {
        if (!cast.IsCanceled && !cast.Caster.IsNone && _items.TryGetValue(cast.Spell, out var spell)) Eternals[(cast.Caster, spell.Spell)] = spell.Eternal;
    }

    /// <summary>In the onCast of a zone, a circle or a cone: self is the delivery, which has its place a step later.</summary>
    [ImpactNative("PropArea")]
    public static bool PropArea(in NativeContext ctx, EntityId self, EntityId caster)
    {
        if (!caster.IsNone) Inbox.Enqueue(new(Say.Area, caster, self, ctx.Program));
        return true;
    }

    /// <summary>In the onImpact of a bolt that bursts.</summary>
    [ImpactNative("PropBurst")]
    public static bool PropBurst(in NativeContext ctx, EntityId caster, Vector3 position)
    {
        if (!caster.IsNone) Inbox.Enqueue(new(Say.Burst, caster, default, ctx.Program, new WorldPosition(position.X, position.Y, position.Z)));
        return true;
    }

    /// <summary>programs/prop_feel.kimp: the feeler touched <paramref name="other"/>.</summary>
    [ImpactNative("PropTouched")]
    public static bool PropTouched(in NativeContext ctx, EntityId other)
    {
        if (!other.IsNone) Inbox.Enqueue(new(Say.Touched, ctx.Self, other));
        return true;
    }

    /// <summary>programs/prop_feel.kimp: the feeler is done.</summary>
    [ImpactNative("PropsFelt")]
    public static bool PropsFelt(in NativeContext ctx)
    {
        Inbox.Enqueue(new(Say.Felt, ctx.Self, default));
        return true;
    }

    /// <summary>An area no block draws (Orbital Strike's). Any thread.</summary>
    internal static void Blast(PropArea area, EntityId caster, WorldPosition at)
    {
        if (!caster.IsNone) Inbox.Enqueue(new(Say.Blast, caster, default, 0, at, area));
    }

    // ------------------------------------------------------------------------------------------------------------ the tick -----

    private static void Update(in TickInfo tick)
    {
        if (Inbox.IsEmpty && Works.Count == 0 && Hits.Count == 0 && Feeling.Count == 0) return;
        var now = Environment.TickCount64;
        while (Inbox.TryDequeue(out var said))
        {
            try { Hear(said, now); }
            catch (Exception ex) { Warn("a spell's area does not reach things", ex); }
        }
        if (Feeling.Count > 0)
            foreach (var (id, feeler) in Feeling.Where(f => now > f.Value.Until).ToArray())
            {
                try { Done(id, feeler); }
                catch (Exception ex) { Warn("a spell's area does not reach things", ex); }
            }
        for (var i = Works.Count - 1; i >= 0; i--)
        {
            var over = true;
            try { over = !Goes(Works[i], now); }
            catch (Exception ex) { Warn("a spell's area stops hitting things", ex); }
            if (over) Works.RemoveAt(i);
        }
        // the game counts only one hit on a thing in each step: where two areas meet, the second hit waits for the next
        Struck.Clear();
        for (var n = 0; n < ProgramsPerStep && Hits.TryPeek(out var hit) && !hit.Things.Any(t => Struck.Contains(t.Id)); n++)
        {
            Hits.Dequeue();
            foreach (var thing in hit.Things) Struck.Add(thing.Id);
            Strike(hit);
        }
    }

    private static void Hear(Said said, long now)
    {
        switch (said.What)
        {
            case Say.Touched:
                if (Feeling.TryGetValue(said.Who, out var feeler)) feeler.Touched.Add(said.Other);
                return;
            case Say.Felt:
                if (Feeling.TryGetValue(said.Who, out var felt)) Done(said.Who, felt);
                return;
            case Say.Blast:
                Begin(said.Area!, said.Who, default, said.At, Vector3.UnitZ, now);
                return;
        }
        if (AreaOf(said.Program, said.Who) is not { } area) return;
        if (said.What == Say.Burst) { Begin(area, said.Who, default, said.At, Vector3.UnitZ, now); return; }
        if (area.Seconds > 0)
        {
            // one aimed at no place it can stand is gone by now
            if (World.Transform(said.Other) is { } zone) Begin(area, said.Who, said.Other, zone.Position, Vector3.Transform(Vector3.UnitZ, zone.Rotation), now);
            return;
        }
        // a circle or a cone leaves from the caster's chest, and is over in the step it came in
        if (World.Transform(said.Who) is not { } caster) return;
        var chest = caster.Position with { Y = caster.Position.Y + 1.1 };
        Begin(area, said.Who, default, chest, area.Shape == PropShape.Cone ? Ahead(said.Who, chest) ?? Vector3.Transform(Vector3.UnitZ, caster.Rotation) : Vector3.UnitZ, now);
    }

    /// <summary>The way a caster's cone goes: from their chest to what they look at.</summary>
    private static Vector3? Ahead(EntityId caster, WorldPosition chest)
    {
        try
        {
            if (Players.AimPoint(caster, 60)?.Position is { } aim)
            {
                var way = new Vector3((float)(aim.X - chest.X), (float)(aim.Y - chest.Y), (float)(aim.Z - chest.Z));
                if (way.LengthSquared() > 0.25f) return Vector3.Normalize(way);
            }
            return PlayerStates.AimOf(caster)?.Direction;
        }
        catch (KilnUnavailableException) { return null; }
    }

    private static void Begin(PropArea area, EntityId caster, EntityId zone, WorldPosition at, Vector3 way, long now)
    {
        if (Works.Count >= MostAreas) return;
        var work = new Work(area, caster, zone, at, way, now);
        Works.Add(work);
        Feel(work, now);
    }

    /// <summary>Sends a feeler out. Kiln makes its entity at once; it runs from the next step on.</summary>
    private static void Feel(Work work, long now)
    {
        work.Feels = true;
        work.FeltAt = work.At;
        var body = $"{ModId}.feeler-{work.Area.Feeler}";
        try
        {
            var made = Abilities.RunImpact(body, work.Area.Middle(work.At, work.Way), new ImpactOptions { Root = work.Caster, Tag = ModId });
            if (made is { IsCompletedSuccessfully: true, Result: { IsNone: false } id }) Feeling[id] = new(work, now + FeelMs);
            else { work.Feels = false; work.Things ??= []; Warn($"{body} did not start", made.Exception?.InnerException); }
        }
        catch (Exception ex) { work.Feels = false; work.Things ??= []; Warn($"{body} did not start", ex); }
    }

    private static void Done(EntityId id, Feeler feeler)
    {
        Feeling.Remove(id);
        var work = feeler.Work;
        work.Feels = false;   // first: an area that waits for a feeler that is gone would never end
        var things = work.Things = [];
        foreach (var touched in feeler.Touched)
            if (World.Position(touched) is { } at && (work.Area.Walks || work.Area.Reaches(work.At, work.Way, at)) && Breaks(touched)) things.Add(new(touched, at));
    }

    /// <summary>Whether a thing is still there, and its number not something else's by now.</summary>
    private static bool Stands(Thing thing) => World.Position(thing.Id) is { } at && at.DistanceTo(thing.At) < 0.5;

    /// <summary>Whether a zone is still there, and its number not something else's by now.</summary>
    private static bool Lasts(Work work) => World.Exists(work.Zone) && Abilities.ProgramOf(work.Zone) == work.ZoneProgram;

    /// <summary>One step of an area. False: it is over.</summary>
    private static bool Goes(Work work, long now)
    {
        var area = work.Area;
        if (!World.Exists(work.Caster)) return false;
        if (area.Walks)
        {
            if (!Lasts(work) || World.Transform(work.Zone) is not { } zone) return false;
            work.At = zone.Position;
            if (!work.Feels && work.Things != null && work.At.DistanceTo(work.FeltAt) > area.Room) Feel(work, now);
        }
        if (work.Things is not { } things) return work.Feels;
        // one hit a step, a late one in the next: the game counts only one hit on a thing in each step
        if (work.Hits < area.Hits && Hits.Count < MostWaiting && now >= work.Began + (long)(work.Hits * area.TickEvery * 1000))
        {
            // the opening hit is due from its cast on, however long the feeler took; the later ones only while the zone is there
            if (work.Hits > 0 && !work.Zone.IsNone && !Lasts(work)) return false;
            Reach(work, things, area.At(work.Hits++));
        }
        return work.Hits < area.Hits && (area.Walks || things.Count > 0);
    }

    private static void Reach(Work work, List<Thing> things, PropDamage damage)
    {
        if (damage.None) return;
        things.RemoveAll(t => !Stands(t));
        var there = things.Where(t => work.Area.Reaches(work.At, work.Way, t.At)).ToList();
        if (there.Count == 0) return;
        if (work.Area.Strikes) there = [there[Random.Shared.Next(there.Count)]];
        else if (there.Count > work.Area.Most) there = [.. there.OrderBy(t => t.At.DistanceTo(work.At)).Take(work.Area.Most)];
        foreach (var some in there.Chunk(Slots)) Hits.Enqueue(new(work.Caster, some, damage));
    }

    private static void Strike(Hit hit)
    {
        try
        {
            if (!World.Exists(hit.Caster)) return;
            var configs = new ImpactConfigs { ["Hit::damage"] = hit.Damage.Setup };
            for (var i = 0; i < hit.Things.Length; i++)
                if (Stands(hit.Things[i])) configs[$"Target{i}::value"] = hit.Things[i].Id;
            if (configs.Count == 1) return;   // all gone since
            var made = Abilities.RunProgram(HitProgram, hit.Things[0].At, new ImpactOptions { Root = hit.Caster, Tag = ModId, Configs = configs });
            if (made.IsFaulted) Warn("a hit on things did not start", made.Exception?.InnerException);
        }
        catch (Exception ex) { Warn("a hit on things did not start", ex); }
    }

    // ----------------------------------------------------------------------------------------------------------- what and which -----

    /// <summary>Whether a spell's area may hurt it: a thing the game lets break that is no creature, no crop, plant, tree or ore, and not
    /// shielded by the game.</summary>
    private static bool Breaks(EntityId thing)
    {
        if (World.Has(thing, "Faction") || Spawn.Inspect(thing)?.Template is not { } guid) return false;
        if (Breakable.TryGetValue(guid, out var known)) return known;
        return Breakable[guid] = Content.Templates.Get(guid) is { } template && Breaks(template);
    }

    /// <summary>The same for all things of a template.</summary>
    internal static bool Breaks(GameDataEntry template) => Has(template, "Destructible") && !Shields.Any(part => Has(template, part));

    /// <summary>A template with one of these is left alone: its own susceptibility (the game's shield), a creature's side, a tree or ore that is
    /// mined, the root of a crop, the flame altar, and with SpawnTime all that grows: each stage of a crop and the wild plants and bushes. Of
    /// the things that can break and have none of the others, 381 have SpawnTime; 357 of them are plants, the rest old farm beds, the charcoal
    /// kiln, moss, magic shields and the like. Six wild bushes (Base_Bush and the hiding plants of the first zone) have none of these, and
    /// break.</summary>
    internal static readonly string[] Shields = ["DamageSusceptibility", "Faction", "MiningNode", "DynamicUpgrade", "BaseIdComponent", "SpawnTime"];

    private static bool Has(GameDataEntry template, string part)
    {
        try { return template.GetJson(part) != null; }
        catch (KeyNotFoundException) { return false; }
    }

    private static PropArea? AreaOf(uint program, EntityId caster)
    {
        if (!_programs.TryGetValue(program, out var spell))
        {
            _programs = Programs();
            if (!_programs.TryGetValue(program, out spell)) { Warn($"no spell has the program 0x{program:x8}", null); return null; }
        }
        var eternal = spell.Eternal || Eternals.TryGetValue((caster, spell.Spell), out var last) && last;
        return AreaOf(spell.Spell, eternal);
    }

    /// <summary>The area of a spell or of its Eternal version, as its block has it now.</summary>
    internal static PropArea? AreaOf(string spell, bool eternal) =>
        Blocks.Find(spell, ModId) is SpellHandle { Block: { } block } ? MoreSpells.PropArea.Of(spell, block.Delivery, eternal ? block.Eternal : null) : null;

    /// <summary>The programs of the spells' deliveries, and for a bolt that bursts the one of its burst. An Eternal version that changes its
    /// delivery has one of its own.</summary>
    internal static Dictionary<uint, (string Spell, bool Eternal)> Programs()
    {
        var programs = new Dictionary<uint, (string, bool)>();
        foreach (var spell in Spells)
            foreach (var eternal in new[] { false, true })
                foreach (var part in new[] { "delivery", "impact" })
                    if (Content.Templates.Get($"{ModId}.{spell}{(eternal ? "-eternal" : "")}.{part}") is { } template)
                        programs[BlockIds.Fnv(template.Get("Impact.program").Guid)] = (spell, eternal);
        return programs;
    }

    /// <summary>One log line for each cause, not one for each cast.</summary>
    private static void Warn(string what, Exception? ex)
    {
        if (Warned.Add(what)) _log?.Warn($"more-spells: {what}{(ex == null ? "" : ": " + ex.Message)}");
    }
}
