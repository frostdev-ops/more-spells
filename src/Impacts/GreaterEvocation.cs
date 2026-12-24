// SPDX-License-Identifier: MIT
// What the Greater Evocation spells do that their data can't say yet (blocks/greater-evocation.json).
//
// Each signature perk grants one hidden attribute while its Eternal is selected and the perk is unlocked.
// Kiln supplies both items' base projectile counts. Add the unlocked bonus to the release so that another
// handler's extra projectiles or cancellation survive. For a zone the Eternal's onCast runs in the same Impact
// instance as its onHit, even if no enemy enters until long after the caster has switched spells.
//
// Call Lightning. The zone reaches every foe inside it every 1.5 s and calls LightningStrike for each; the natives only collect them. After that
// step the tick thread keeps those under open sky (a voxel ray 30 m straight up: no strike through a roof or a cave) and picks one at random,
// with the perk a second one, for the next tick. So the first bolt falls 1.5 s after the cast, a foe that has left the storm by then is spared,
// and a storm whose caster died or left strikes no more. Storms and their foes are capped. The stun around a struck foe is the block's
// (an area on the bolt's effect), so it goes only where a bolt does.
//
// Meteor Swarm. Its cast posts the meteors to the tick thread: Players.AimPoint, then one meteor where the caster aims and the rest on a ring
// around it, launched a quarter second apart. Each is this mod's own meteor (the "meteor-fall" and "meteor-impact" VFX of
// blocks/greater-evocation.json: the game's only meteor look is the Shroud Meteor's purple, and no explosion look takes a colour): it
// appears 32 m up and 12 m off to one side (the same side for the whole swarm, across the caster's view), falls to its spot in 0.7 s
// (Vfx.Move each tick), and lands with the game's Fireball blast (this mod's silent copy of it, under our impact). Each lands on the highest surface
// under the sky at its spot (a roof, not the room below it), deals fire and the game's Burning to the caster's foes only (the game's friend
// rules: no players, no allies), and digs and breaks nothing (no crater asked for; the carrier's own crater is off). The looks are only that:
// with no Kiln VFX (no kiln.vfx, no Kiln client near, no move) the meteors land the same, 0.7 s after their launch. The swarm stops when its
// caster dies or leaves (a meteor in the air then goes out); queued steps are dropped when the mod unloads. At most two swarms per caster
// and 16 in all.
//
// Natives run on job threads: they only read, count and post. The handlers are static, so the mod registers this class once:
//     GreaterEvocation.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads, and a reload starts these statics afresh; Register clears them all the same.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Magic Missile, Eldritch Blast, Scorching Ray, Moonbeam, Flaming Sphere, Call Lightning, Wall of Fire and Meteor Swarm: the
/// Eternals' signature switches, their volleys, Call Lightning's strikes and the meteors.</summary>
public static class GreaterEvocation
{
    private const string ModId = "more-spells";

    /// <summary>The spells (their block names): each has a hidden signature attribute, "more-spells:&lt;spell&gt;-signature".</summary>
    internal static readonly string[] Spells =
        ["magic-missile", "eldritch-blast", "scorching-ray", "moonbeam", "flaming-sphere", "call-lightning", "wall-of-fire", "meteor-swarm"];

    /// <summary>A volley: how many an Eternal fires without its perk, how many more with it, and the degrees between them (the ammo block's).</summary>
    internal sealed record Volley(string Spell, int Base, int Extra, float Spread)
    {
        public int WithBonus(int count) => count == 0 ? 0 : Math.Min(ReleaseEvent.MaxCount, count + Extra);
    }

    internal static readonly Volley[] Volleys =
    [
        new("magic-missile", 1, 1, 14f),
        new("eldritch-blast", 1, 1, 4f),
        new("scorching-ray", 3, 2, 7f),
    ];

    /// <summary>Meteor Swarm: the meteors, their hits and where they fall (metres from the aim point).</summary>
    internal const int Meteors = 4, EternalMeteors = 5;
    internal const float MeteorDamage = 95f, EternalMeteorDamage = 140f, MeteorRadius = 3f;
    /// <summary>A meteor's blast: this mod's copy of the Fireball explosion nearest to <see cref="MeteorRadius"/> (content/core.json) with
    /// nothing to see or hear, so that a meteor hits as the Fireball does: magic, everybody its 3.2 m sphere touches, past any shield.
    /// Explosions.Explode without a look is another blast (ranged, measured to a foe's own point, blockable).</summary>
    internal const string MeteorBlast = "more-spells.meteor-swarm.blast";
    /// <summary>The Fireball explosion's picture, without its sound: a meteor's sound is its own.</summary>
    private static readonly VfxId FireballBurst = VfxId.Of(new Guid("b0b78a7d-6ccf-4382-a2b1-2929a5505583"));
    internal const double MeteorRing = 4.5, AimReach = 40;
    internal const long MeteorGapMs = 250;
    /// <summary>How long a meteor falls, from its launch to its landing (the damage lands at the end).</summary>
    internal const long MeteorFallMs = 700;
    // Where a meteor starts: this high above its spot and this far off to the side, so it falls at a slant (about 70 degrees).
    internal const double FallHeight = 32, FallSide = 12;
    // Without moves, the fall shows as a short streak this high above the spot for the last part of the fall.
    private const double StreakHeight = 6;
    private const long StreakMs = 250;
    // The impact plays a little above the surface, so its flash and fireballs are not half in the ground.
    private const double ImpactLift = 0.4;
    /// <summary>This mod's meteor: the falling head with its fire trail, and its landing.</summary>
    internal static readonly VfxId MeteorFall = VfxId.Named("more-spells", "meteor-fall"),
        MeteorImpact = VfxId.Named("more-spells", "meteor-impact");
    /// <summary>How long the game's Burning lasts on a foe a meteor hits.</summary>
    internal static readonly TimeSpan MeteorBurn = TimeSpan.FromSeconds(4);
    private const int SwarmsPerCaster = 2, SwarmsInAll = 16;
    // How high above a meteor's spot it starts falling, and how far down it may find a surface.
    private const double SkyHeight = 40, SkyDepth = 80;

    /// <summary>The game's Burning (buff 0x25e2886a, the one every More Spells fire spell applies). The game's data holds a buff by its id
    /// only, and the natives hash a buff reference to that id (FNV-1a of its 16 bytes), so this GUID is 16 bytes with that hash.</summary>
    internal static readonly Guid Burning = new("6059524b-6e67-7c75-838a-91986977b728");
    internal const uint BurningId = 0x25e2886a;

    /// <summary>Call Lightning: a new tick of a storm is a call this long after the last tick began (the zone ticks every 1.5 s; one tick's calls
    /// come in the same step).</summary>
    internal const long StrikeWindowMs = 1000;
    /// <summary>Call Lightning's zone tick, the block's tickEvery (blocks/greater-evocation.json); a lab test holds the two together.</summary>
    internal const long StormTickMs = 1500;
    /// <summary>How long the pick waits to ask the sky again when a foe's tile was not loaded: a quarter second before the next tick.</summary>
    internal const long SkyRetryMs = StormTickMs - 250;
    /// <summary>How long a zone of these spells lives at most, with slack: a zone id seen again after this is a new zone.</summary>
    internal const long ZoneLifeMs = 22_000;
    private const int MaxStorms = 64, MaxFoesPerTick = 16, MaxZones = 256;
    // From a foe's feet: the ray to the sky starts above its head and goes this high.
    private const double Head = 2, SkyRay = 30;

    private static Logger? _log;
    private static Scheduler? _scheduler;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly object Gate = new();
    private static Dictionary<string, ModAttribute> _signatures = new();
    private static Dictionary<string, (ItemId Ammo, ItemId Eternal)> _ids = new();
    // Each caster's Meteor Swarm as it was cast: true for the Eternal.
    private static readonly Dictionary<EntityId, bool> SwarmIsEternal = new();
    private static readonly Dictionary<EntityId, int> Swarms = new();
    private static int _swarmsInAll;
    private static readonly Dictionary<uint, (EntityId Caster, long At)> ZoneSignatures = new();
    private static readonly Dictionary<uint, Storm> Storms = new();
    private static bool _skyOffSaid, _meteorFailSaid, _meteorLookSaid;
    /// <summary>The blasts of the last moment and whose they are, by the blast's entity: whom they hurt gets the look's "hit". Tick thread.</summary>
    private static readonly Dictionary<EntityId, (EntityId Caster, long Until)> Blasts = new();
    private const long BlastMs = 500;

    /// <summary>One Call Lightning zone: who cast it, its tick, the foes the tick reached, and whom this tick's bolt and fork go to.</summary>
    private sealed class Storm(EntityId caster, bool fork, long now)
    {
        public readonly EntityId Caster = caster;
        public readonly bool Fork = fork;
        public readonly long Born = now;
        public long TickAt = now;
        public readonly List<(EntityId Who, Vector3 At)> Foes = [];
        public bool Posted;
        public EntityId Strike, ForkTo, NextStrike, NextFork;
        public bool Struck, Forked;
    }

    /// <summary>Defines the signature attributes, subscribes the Eternals' volleys, the casts and the players leaving, and keeps the tick thread's
    /// scheduler for the storms and meteors. Call once from the mod's OnLoad: <c>GreaterEvocation.Register(this);</c> A second call replaces
    /// the first.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _scheduler = mod.Context.Scheduler;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate)
        {
            SwarmIsEternal.Clear();
            Swarms.Clear();
            _swarmsInAll = 0;
            ZoneSignatures.Clear();
            Storms.Clear();
            _skyOffSaid = _meteorFailSaid = _meteorLookSaid = false;
        }
        Blasts.Clear();
        // The items' ids follow from the block names (BlockIds), so they are known before the blocks compile and on every thread.
        var ids = new Dictionary<string, (ItemId, ItemId)>();
        foreach (var spell in Spells) ids[spell] = (ItemOf(spell), ItemOf(spell + "-eternal"));
        Volatile.Write(ref _ids, ids);
        // A reload defines the same names again: their ids and values stay.
        var signatures = new Dictionary<string, ModAttribute>();
        foreach (var spell in Spells)
            signatures[spell] = Attributes.Define(spell + "-signature", new ModAttributeOptions
            {
                DisplayName = SignatureName(spell),
                Description = "Switched on by the signature perk of the Eternal " + spell.Replace('-', ' ') + ".",
                Shown = false,
            });
        Volatile.Write(ref _signatures, signatures);
        // SpellEvents takes subscriptions on the tick thread only; OnLoad runs there on a dedicated server, not in a client
        mod.Context.Scheduler.Post(() =>
        {
            Subscribe(() => SpellEvents.OnCastStart(OnCastStart), "Meteor Swarm will not know which version was cast");
            Subscribe(() => SpellEvents.OnCast(OnCast), "the Eternals' volleys will not fire");
        });
        Subscribe(() => Events.On<PlayerLeftEvent>(OnLeft), "players leaving are not reported");
        Subscribe(() => Events.On<EntityDamagedEvent>(OnDamaged), "Meteor Swarm shows nothing on the foes it hits");
    }

    internal static string SignatureName(string spell) => spell switch
    {
        "magic-missile" => "Twin Darts",
        "eldritch-blast" => "Twin Bolt",
        "scorching-ray" => "Fanned Rays",
        "moonbeam" => "Dazzling Moonlight",
        "flaming-sphere" => "Clinging Flame",
        "call-lightning" => "Forked Strike",
        "wall-of-fire" => "Roaring Wall",
        _ => "Fifth Meteor",
    };

    private static void Subscribe(Func<IDisposable> subscribe, string what)
    {
        try { Subscriptions.Add(subscribe()); }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException) { _log?.Warn($"more-spells: {what}: {ex.Message}"); }
    }

    /// <summary>The item id of a spell block (or of its Eternal twin, "&lt;spell&gt;-eternal"): FNV-1a of the GUID Kiln derives from the name.</summary>
    internal static ItemId ItemOf(string block) => new(BlockIds.Fnv(BlockIds.Derive(ModId, "item", block)));

    /// <summary>Whether <paramref name="caster"/> has the signature perk of <paramref name="spell"/> on now. Any thread.</summary>
    internal static bool Has(string spell, EntityId caster) =>
        !caster.IsNone && Volatile.Read(ref _signatures).TryGetValue(spell, out var attribute) && attribute.Get(caster) > 0.5;

    // Only signed Eternal casts need an entry. Overwrite on reuse, including an unsigned recast.
    internal static bool RememberZone(uint zone, EntityId caster, bool signed, long now)
    {
        lock (Gate)
        {
            ZoneSignatures.Remove(zone);
            if (!signed) return false;
            if (ZoneSignatures.Count >= MaxZones)
                foreach (var key in ZoneSignatures.Where(z => now - z.Value.At > ZoneLifeMs).Select(z => z.Key).ToList()) ZoneSignatures.Remove(key);
            if (ZoneSignatures.Count >= MaxZones) return false;
            ZoneSignatures[zone] = (caster, now);
            return true;
        }
    }

    internal static bool ZoneHas(uint zone, EntityId caster, long now)
    {
        lock (Gate) return ZoneSignatures.TryGetValue(zone, out var known) && known.Caster == caster && now - known.At <= ZoneLifeMs;
    }

    internal static void Forget(EntityId who)
    {
        lock (Gate)
        {
            SwarmIsEternal.Remove(who);
            foreach (var zone in ZoneSignatures.Where(z => z.Value.Caster == who).Select(z => z.Key).ToList()) ZoneSignatures.Remove(zone);
            foreach (var zone in Storms.Where(s => s.Value.Caster == who).Select(s => s.Key).ToList()) Storms.Remove(zone);
        }
    }

    private static void OnLeft(PlayerLeftEvent e)
    {
        try { Forget(e.Player.Entity); }
        catch (Exception ex) { _log?.Warn($"more-spells: a player left: {ex.Message}"); }
    }

    // ------------------------------------------------------------------------------------------------------ the casts -----

    private static void OnCastStart(ref SpellCastStartEvent cast) => NoteSwarm(cast.Caster, cast.Spell);

    private static void OnCast(ref SpellCastEvent cast)
    {
        if (cast.IsCanceled || cast.IsNpc || cast.Caster.IsNone) return;
        var spell = cast.Spell;
        if (spell.IsNone) return;
        NoteSwarm(cast.Caster, spell);
        if (cast.Kind != SpellReleaseKind.Projectile) return;
        var ids = Volatile.Read(ref _ids);
        foreach (var volley in Volleys)
        {
            if (!ids.TryGetValue(volley.Spell, out var pair) || spell != pair.Eternal) continue;
            if (!Has(volley.Spell, cast.Caster)) return;
            cast.Count = volley.WithBonus(cast.Count);
            if (cast.Spread == 0) cast.Spread = volley.Spread;
            return;
        }
    }

    // Which Meteor Swarm a caster is casting: the start and the release both say; the cast's native reads it right after.
    private static void NoteSwarm(EntityId caster, ItemId spell)
    {
        if (caster.IsNone || !Volatile.Read(ref _ids).TryGetValue("meteor-swarm", out var swarm)) return;
        if (spell != swarm.Ammo && spell != swarm.Eternal) return;
        lock (Gate) SwarmIsEternal[caster] = spell == swarm.Eternal;
    }

    // ------------------------------------------------------------------------------------------- the signature switches -----

    [ImpactNative("MoonbeamCast")]
    public static bool MoonbeamCast(in NativeContext ctx, EntityId caster) =>
        RememberZone(ctx.ImpactId, caster, Has("moonbeam", caster), Environment.TickCount64);

    [ImpactNative("SphereCast")]
    public static bool SphereCast(in NativeContext ctx, EntityId caster) =>
        RememberZone(ctx.ImpactId, caster, Has("flaming-sphere", caster), Environment.TickCount64);

    [ImpactNative("WallCast")]
    public static bool WallCast(in NativeContext ctx, EntityId caster) =>
        RememberZone(ctx.ImpactId, caster, Has("wall-of-fire", caster), Environment.TickCount64);

    [ImpactNative("StormCast")]
    public static bool StormCast(in NativeContext ctx, EntityId caster) =>
        RememberZone(ctx.ImpactId, caster, Has("call-lightning", caster), Environment.TickCount64);

    [ImpactNative("ZoneSignature")]
    public static bool ZoneSignature(in NativeContext ctx, EntityId caster) =>
        ZoneHas(ctx.ImpactId, caster, Environment.TickCount64);

    // ------------------------------------------------------------------------------------------------------ lightning -----

    /// <summary>Call Lightning's strike: the zone reaches every foe inside it each tick; the one picked for this tick takes the bolt.</summary>
    [ImpactNative("LightningStrike")]
    public static bool LightningStrike(in NativeContext ctx, EntityId caster, EntityId target, Vector3 position) =>
        Heard(TakeStrike(ctx.ImpactId, caster, target, position, Environment.TickCount64, fork: false), caster, position);

    /// <summary>Forked Strike: with the perk, a second foe picked for this tick takes a bolt too.</summary>
    [ImpactNative("LightningFork")]
    public static bool LightningFork(in NativeContext ctx, EntityId caster, EntityId target, Vector3 position) =>
        Heard(TakeStrike(ctx.ImpactId, caster, target, default, Environment.TickCount64, fork: true), caster, position);

    // A foe that takes a bolt is where its thunder is heard.
    private static bool Heard(bool bolt, EntityId caster, Vector3 at)
    {
        if (bolt) SpellSounds.Moment("call-lightning", "hit", caster, new WorldPosition(at.X, at.Y, at.Z));
        return bolt;
    }

    /// <summary>One call of a storm's tick: notes the foe (the strike's call) and answers whether this tick's bolt (or fork) is theirs: at most
    /// once a tick each, never both to one foe. <paramref name="now"/> is a millisecond clock. The lab tests call it with their own clock and
    /// zone, no <paramref name="pick"/> on the tick thread, and pick with <see cref="SetNext"/>.</summary>
    internal static bool TakeStrike(uint zone, EntityId caster, EntityId target, Vector3 at, long now, bool fork, bool pick = true)
    {
        if (target.IsNone) return false;
        lock (Gate)
        {
            if (!Storms.TryGetValue(zone, out var storm) || storm.Caster != caster || now - storm.Born > ZoneLifeMs)
            {
                if (Storms.Count >= MaxStorms)
                    foreach (var key in Storms.Where(s => now - s.Value.Born > ZoneLifeMs).Select(s => s.Key).ToList()) Storms.Remove(key);
                if (Storms.Count >= MaxStorms) return false;
                Storms[zone] = storm = new Storm(caster, ZoneHas(zone, caster, now), now);
            }
            else if (now - storm.TickAt >= StrikeWindowMs)
            {
                // a new tick: the foes picked from the last one
                storm.TickAt = now;
                storm.Foes.Clear();
                storm.Posted = false;
                (storm.Strike, storm.ForkTo) = (storm.NextStrike, storm.NextFork);
                (storm.NextStrike, storm.NextFork) = (EntityId.None, EntityId.None);
                storm.Struck = storm.Forked = false;
            }
            if (fork)
            {
                if (storm.Forked || storm.ForkTo.IsNone || target != storm.ForkTo) return false;
                storm.Forked = true;
                return true;
            }
            if (storm.Foes.Count < MaxFoesPerTick && !storm.Foes.Exists(f => f.Who == target)) storm.Foes.Add((target, at));
            if (pick && !storm.Posted && _scheduler is { } scheduler)
            {
                storm.Posted = true;
                // runs before the next step: after every call of this one
                var tick = storm.TickAt;
                scheduler.Post(() => _ = PickAsync(zone, storm, tick));
            }
            if (storm.Struck || storm.Strike.IsNone || target != storm.Strike) return false;
            storm.Struck = true;
            return true;
        }
    }

    /// <summary>For the lab tests: whom the next tick of a storm strikes (and forks to).</summary>
    internal static void SetNext(uint zone, EntityId strike, EntityId fork)
    {
        lock (Gate)
            if (Storms.TryGetValue(zone, out var storm)) (storm.NextStrike, storm.NextFork) = (strike, fork);
    }

    /// <summary>Tick thread. Picks the next tick's bolt among the foes this tick reached that stand under open sky (and its fork, with the perk).
    /// A storm whose caster is dead or gone strikes no more.</summary>
    private static async Task PickAsync(uint zone, Storm storm, long tick)
    {
        try
        {
            List<(EntityId Who, Vector3 At)> foes;
            lock (Gate)
            {
                if (!Storms.TryGetValue(zone, out var current) || current != storm || storm.TickAt != tick) return;
                foes = [.. storm.Foes];
            }
            if (!Players.IsPlayer(storm.Caster) || Players.Find(storm.Caster) is not { IsDead: false }) return;
            var open = new List<EntityId>();
            var pending = new List<EntityId>();
            foreach (var (who, at) in foes)
            {
                var visible = OpenSky(new WorldPosition(at.X, at.Y, at.Z));
                if (visible == true) open.Add(who);
                else if (visible == null) pending.Add(who);
            }

            // A newly loaded tile can answer NotLoaded on the first sky query. Retry once
            // before the next strike, only if no target was already clear.
            if (open.Count == 0 && pending.Count != 0)
            {
                // Leave a quarter second for the pick to complete before the next tick.
                await Later(SkyRetryMs);
                lock (Gate)
                    if (!Storms.TryGetValue(zone, out var current) || current != storm || storm.TickAt != tick) return;
                if (!Players.IsPlayer(storm.Caster) || Players.Find(storm.Caster) is not { IsDead: false }) return;
                foreach (var who in pending)
                    if (World.Position(who) is { } at && OpenSky(at) == true) open.Add(who);
            }

            var (strike, forkTo) = Choose(open, storm.Fork, Random.Shared);
            lock (Gate)
                if (Storms.TryGetValue(zone, out var still) && still == storm && storm.TickAt == tick)
                    (storm.NextStrike, storm.NextFork) = (strike, forkTo);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Call Lightning's pick: {ex.Message}");
        }
    }

    /// <summary>One foe at random for the bolt and, with the fork, another one; none when there are none.</summary>
    internal static (EntityId Strike, EntityId Fork) Choose(IReadOnlyList<EntityId> open, bool fork, Random random)
    {
        if (open.Count == 0) return (EntityId.None, EntityId.None);
        var first = random.Next(open.Count);
        if (!fork || open.Count < 2) return (open[first], EntityId.None);
        var second = random.Next(open.Count - 1);
        if (second >= first) second++;
        return (open[first], open[second]);
    }

    // Only a tile that is still loading warrants a second read. A blocked or budget-limited ray stays closed.
    internal static bool? SkyVisibility(VoxelSightResult sight) =>
        sight.Ok ? sight.Visible : sight.Reason == "NotLoaded" ? null : false;

    /// <summary>Tick thread. True when nothing of the world's voxels (ground, rock, a roof) stands above a foe's head. Where Kiln can't tell
    /// (its voxel rays are off here) every foe counts as under the sky, said once in the log; a ray the step's budget refused counts as covered.</summary>
    private static bool? OpenSky(WorldPosition at)
    {
        try
        {
            var above = at with { Y = at.Y + Head };
            var sight = Queries.VoxelLineOfSightBetween(above, above with { Y = above.Y + SkyRay });
            return SkyVisibility(sight);
        }
        catch (KilnUnavailableException ex)
        {
            if (!_skyOffSaid) _log?.Warn($"more-spells: Call Lightning can't see roofs here, it strikes foes under them too: {ex.Message}");
            _skyOffSaid = true;
            return true;
        }
    }

    // -------------------------------------------------------------------------------------------------------- meteors -----

    /// <summary>Meteor Swarm's cast: the meteors, posted to the tick thread.</summary>
    [ImpactNative("MeteorSwarm")]
    public static bool MeteorSwarm(EntityId caster)
    {
        if (caster.IsNone || _scheduler is not { } scheduler) return false;
        bool eternal;
        lock (Gate)
        {
            if (_swarmsInAll >= SwarmsInAll || Swarms.GetValueOrDefault(caster) >= SwarmsPerCaster) return false;
            Swarms[caster] = Swarms.GetValueOrDefault(caster) + 1;
            _swarmsInAll++;
            eternal = SwarmIsEternal.GetValueOrDefault(caster);
        }
        var count = eternal && Has("meteor-swarm", caster) ? EternalMeteors : Meteors;
        scheduler.Post(() => _ = FallAsync(caster, count, eternal ? EternalMeteorDamage : MeteorDamage));
        return true;
    }

    /// <summary>Where meteor <paramref name="i"/> of <paramref name="count"/> falls, from the aim point: the first on it, the others on a ring
    /// around it, turned by <paramref name="turn"/> radians.</summary>
    internal static (double X, double Z) RingSpot(int i, int count, double turn)
    {
        if (i == 0 || count < 2) return (0, 0);
        var angle = turn + 2 * Math.PI * (i - 1) / (count - 1);
        return (MeteorRing * Math.Cos(angle), MeteorRing * Math.Sin(angle));
    }

    private static bool Here(EntityId caster) => Players.IsPlayer(caster) && Players.Find(caster) is { IsDead: false };

    /// <summary>Tick thread. The meteors, launched one after the other while the caster is alive and here; done when the last has landed.</summary>
    private static async Task FallAsync(EntityId caster, int count, float damage)
    {
        var falling = new List<Task>(count);
        try
        {
            if (!Here(caster)) return;
            if (Players.AimPoint(caster, AimReach) is not { } aim)
            {
                _log?.Info($"more-spells: Meteor Swarm for {caster}: no aim point (their game has sent no camera yet)");
                return;
            }
            var centre = aim.Position;
            var turn = Random.Shared.NextDouble() * 2 * Math.PI;
            var side = SkySide(caster, centre);
            for (var i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    await Later(MeteorGapMs);
                    if (!Here(caster)) break;
                }
                var (dx, dz) = RingSpot(i, count, turn);
                falling.Add(MeteorAsync(caster, Landing(centre, dx, dz), side, damage, i));
            }
            await Task.WhenAll(falling);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Meteor Swarm for {caster} stopped: {ex.Message}");
        }
        finally
        {
            lock (Gate)
            {
                if (Swarms.TryGetValue(caster, out var n)) { if (n <= 1) Swarms.Remove(caster); else Swarms[caster] = n - 1; }
                if (_swarmsInAll > 0) _swarmsInAll--;
            }
        }
    }

    /// <summary>Tick thread. One meteor: it falls for <see cref="MeteorFallMs"/>, then lands on <paramref name="spot"/> (its blast and
    /// Burning) if its caster is still here. The looks never stop the meteor: a VFX that can't play leaves it to land unseen.</summary>
    private static async Task MeteorAsync(EntityId caster, WorldPosition spot, Vector3 side, float damage, int number)
    {
        SpellSounds.Moment("meteor-swarm", "flight", caster, spot, number);
        var start = new WorldPosition(spot.X + side.X * FallSide, spot.Y + FallHeight, spot.Z + side.Z * FallSide);
        var back = Vector3.Normalize(new Vector3((float)(start.X - spot.X), (float)(start.Y - spot.Y), (float)(start.Z - spot.Z)));
        var turned = UpTo(back);
        var look = LookGame.Spell("meteor-swarm");
        var heads = MeteorHeads(look, number);
        var fall = new List<VfxHandle>();
        void Throw(WorldPosition from, TimeSpan lifetime)
        {
            foreach (var (id, parameters) in heads)
                if (Look(() => (VfxHandle?)Vfx.PlayAt(id, from, turned, parameters: parameters, lifetime: lifetime)) is { } thrown) fall.Add(thrown);
        }
        void Out(bool now)
        {
            foreach (var head in fall) Look(() => { Vfx.Stop(head, immediate: now); return true; });
            fall.Clear();
        }
        var moves = Look(() => Vfx.Available && Vfx.MoveAvailable);
        var streak = !moves && Look(() => Vfx.Available);
        if (moves) Throw(start, TimeSpan.FromSeconds(3));
        try
        {
            var scheduler = _scheduler ?? throw new OperationCanceledException();
            var t0 = Environment.TickCount64;
            while (true)
            {
                await scheduler.NextTick();
                if (!Here(caster)) return;   // a meteor in the air goes out with its caster (finally stops it)
                var t = (Environment.TickCount64 - t0) / (double)MeteorFallMs;
                if (t >= 1) break;
                if (moves && fall.Count > 0)
                {
                    var f = t * t * 0.4 + t * 0.6;   // a little faster as it comes down
                    var at = new WorldPosition(start.X + (spot.X - start.X) * f, start.Y + (spot.Y - start.Y) * f, start.Z + (spot.Z - start.Z) * f);
                    // a move refused (the effect gone, moves switched off) leaves the head where it is; it goes out at the landing
                    foreach (var h in fall)
                        if (Look(() => Vfx.Move(h, at)) is VfxMoveResult.NotFound or VfxMoveResult.Unavailable or VfxMoveResult.Invalid) moves = false;
                }
                else if (streak && Environment.TickCount64 - t0 >= MeteorFallMs - StreakMs)
                {
                    // no moves: the head and its trail flash in, just above the spot, for the last moments of the fall
                    streak = false;
                    var above = new WorldPosition(spot.X + back.X * StreakHeight, spot.Y + back.Y * StreakHeight, spot.Z + back.Z * StreakHeight);
                    Throw(above, TimeSpan.FromSeconds(1));
                }
            }
            // it lands: the head goes out, the impact plays, and the blast (under the burst) hits the same step
            Out(now: false);
            if (look is { Land.Count: > 0 } && LookGame.Show is { } show) show.Landed(look, caster, spot, number);
            else if (Look(() => Vfx.Available))
            {
                Look(() => (VfxHandle?)Vfx.PlayAt(MeteorImpact, new WorldPosition(spot.X, spot.Y + ImpactLift, spot.Z), lifetime: TimeSpan.FromSeconds(4)));
                Look(() => (VfxHandle?)Vfx.PlayAt(FireballBurst, spot, lifetime: TimeSpan.FromSeconds(3)));
            }
            SpellSounds.Moment("meteor-swarm", "landing", caster, spot, number);
            await BlastAsync(caster, spot, damage);
        }
        finally
        {
            Out(now: true);
        }
    }

    /// <summary>Tick thread. What a meteor does where it lands.</summary>
    private static async Task BlastAsync(EntityId caster, WorldPosition spot, float damage)
    {
        EntityId blast;
        var failure = MeteorBlast + " did not start";
        if (Spawn.Lookup(MeteorBlast) is { } own)
            blast = await Abilities.RunImpact(own.Id, spot, new ImpactOptions { Root = caster, Configs = BlastConfigs(damage), Tag = "more-spells" });
        else
        {
            // without the copy (its data file is missing): the game's own, whose burst and sound then come on top
            var result = await Explosions.Explode(spot, new ExplosionSpec
            {
                Radius = MeteorRadius,
                Damage = MeteorHit(damage),
                Owner = caster,
                Targets = ExplosionTargets.NotFriends,
                Look = ExplosionLook.Fireball,
                PushBack = PushBack.Small,
                Debuff = Burning,
                DebuffDuration = MeteorBurn,
            });
            (blast, failure) = (result.Entity, result.Reason);
        }
        if (blast.IsNone)
        {
            if (!_meteorFailSaid) _log?.Warn($"more-spells: a meteor of Meteor Swarm did not fall: {failure}");
            _meteorFailSaid = true;
            return;
        }
        var now = Environment.TickCount64;
        foreach (var old in Blasts.Where(b => b.Value.Until < now).Select(b => b.Key).ToList()) Blasts.Remove(old);
        Blasts[blast] = (caster, now + BlastMs);
    }

    /// <summary>A meteor's hit: fire, and what it does to things (0.3.5: a tier 7 fire hit, as the game's own). No creature takes wood, stone or
    /// metal damage. The blast is the game's own explosion, so it reaches props by itself.</summary>
    internal static DamageSetup MeteorHit(float fire) => DamageSetup.FireOnly(fire) with { Wood = 23, Stone = 7, Metal = 7 };

    /// <summary>What Explosions.Explode writes into the Fireball's explosion for the blast above; the rest is the game's own (its friend
    /// rules, no blocking, its attack kind). The two numbers are the game's PushBackForce Small and HitReactionType Medium.</summary>
    internal static ImpactConfigs BlastConfigs(float damage) => new()
    {
        ["Damage1"] = MeteorHit(damage),
        ["NoiseRange"] = 35f,
        ["PushBackStrength"] = 1,
        ["hitReactionType"] = 3,
        ["DebuffType"] = Burning,
        ["DebuffDuration"] = MeteorBurn,
    };

    private static void OnDamaged(EntityDamagedEvent e)
    {
        if (Blasts.Count == 0 || e.Amount <= 0 || e.Target != e.RootTarget) return;
        if (Blasts.TryGetValue(e.Source, out var blast) && Environment.TickCount64 <= blast.Until) LookGame.Strike("meteor-swarm", blast.Caster, e.Target);
    }

    /// <summary>What falls as meteor <paramref name="blow"/> (0 the first): the recipe's pieces where the spell wears the new look, else
    /// today's.</summary>
    internal static (VfxId Id, VfxParams? Params)[] MeteorHeads(LookSpell? look, int blow) => look is { Fly.Count: > 0 }
        ? [.. LookShow.Nth(look.Fly, blow).Select(part => (GameLookWorld.Id(part.Piece), GameLookWorld.Params(part)))]
        : [(MeteorFall, null)];

    /// <summary>Tick thread. The side a swarm's meteors come from (a level unit vector): across the caster's view of the aim point, a third
    /// of a turn from straight behind them, so the meteors cross the screen instead of coming over their head or from behind the target.</summary>
    private static Vector3 SkySide(EntityId caster, WorldPosition centre)
    {
        var from = World.Position(caster) is { } feet
            ? new Vector2((float)(feet.X - centre.X), (float)(feet.Z - centre.Z))
            : Vector2.Zero;
        if (from.LengthSquared() < 0.01f) from = new Vector2(1, 0);
        from = Vector2.Normalize(from);
        const float a = 1.0472f;   // 60 degrees
        var (c, sn) = (MathF.Cos(a), MathF.Sin(a));
        return new Vector3(from.X * c - from.Y * sn, 0, from.X * sn + from.Y * c);
    }

    /// <summary>The rotation that turns up (+y) to <paramref name="dir"/> (a unit vector): the meteor's trail leaves along its up.</summary>
    internal static Quaternion UpTo(Vector3 dir)
    {
        var up = Vector3.UnitY;
        var d = Math.Clamp(Vector3.Dot(up, dir), -1f, 1f);
        if (d > 0.9999f) return Quaternion.Identity;
        if (d < -0.9999f) return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(up, dir)), MathF.Acos(d));
    }

    /// <summary>A meteor's look: what it answers, or default when the VFX service fails (said once; the meteor lands the same).</summary>
    private static T? Look<T>(Func<T> look)
    {
        try { return look(); }
        catch (Exception ex)
        {
            if (!_meteorLookSaid)
            {
                _meteorLookSaid = true;
                _log?.Warn($"more-spells: Meteor Swarm's meteors can't be shown (they land the same): {ex.Message}");
            }
            return default;
        }
    }

    /// <summary>Tick thread. Where a meteor at this spot lands: the highest surface below the sky there (a roof, never the room under it), else
    /// the aim point's height.</summary>
    private static WorldPosition Landing(WorldPosition centre, double dx, double dz)
    {
        var sky = new WorldPosition(centre.X + dx, centre.Y + SkyHeight, centre.Z + dz);
        try
        {
            var ground = Queries.GroundBelow(sky, SkyDepth);
            if (ground.Ok && ground.Hit is { } hit) return hit.Position;
        }
        catch (KilnUnavailableException) { }
        return new WorldPosition(sky.X, centre.Y, sky.Z);
    }

    /// <summary>Tick thread. Waits <paramref name="ms"/> milliseconds a step at a time; a mod that unloads drops the wait (and the swarm).</summary>
    private static async Task Later(long ms)
    {
        var scheduler = _scheduler ?? throw new OperationCanceledException();
        var until = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < until) await scheduler.NextTick();
    }
}
