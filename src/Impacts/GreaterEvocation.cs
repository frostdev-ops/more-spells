// SPDX-License-Identifier: MIT
// What the Greater Evocation spells do that their data can't say yet (blocks/greater-evocation.json).
//
// An Eternal casts what its ammo spell casts: one cast and one delivery program for both. So what only the Eternal may do needs a switch
// that is the Eternal's alone: its signature perk. Each signature perk grants one hidden mod attribute ("more-spells:<spell>-signature", 1
// while the Eternal is selected and the perk is unlocked, else 0), and the code below reads it.
//
// Volleys. Kiln registers a projectile's Count and Spread for the ammo item only, so an Eternal's darts, bolts and rays are set here, from
// SpellEvents.OnCast (it runs after Combat.OnRelease, so it has the last word): Magic Missile 3 darts (4 with the perk), Eldritch Blast 1
// bolt (2), Scorching Ray 3 rays (5).
//
// Natives (the blocks name them with "run"; they run on job threads, so they only read, count and post):
//   MoonbeamDazzle, SphereScorch, WallInferno: true while the caster has the perk, so the effect's status lands on the foe.
//   LightningStrike: Call Lightning's zone ticks on every foe inside it; only the first one a tick reaches takes the strike.
//   LightningFork: a second foe takes the same strike when the caster has the perk.
//   MeteorSwarm: posts the meteors to the tick thread (Players.AimPoint, then Explosions.Explode with the meteor look, a quarter second apart).
// Which spell a caster cast (ammo or Eternal) comes from SpellEvents.OnCastStart, kept per caster until the meteors land.
//
// The handlers are static, so the mod must register this class once:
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

    /// <summary>A volley: how many an Eternal fires without its perk, how many more with it, and the degrees between them.</summary>
    private sealed record Volley(string Spell, int Base, int Extra, float Spread);

    private static readonly Volley[] Volleys =
    [
        new("magic-missile", 3, 1, 6f),
        new("eldritch-blast", 1, 1, 4f),
        new("scorching-ray", 3, 2, 7f),
    ];

    /// <summary>Meteor Swarm: the meteors, their hits and where they fall (metres from the aim point).</summary>
    internal const int Meteors = 4, EternalMeteors = 5;
    internal const float MeteorDamage = 95f, EternalMeteorDamage = 140f, MeteorRadius = 3.5f;
    internal const double MeteorRing = 4.5, MeteorGap = 250, AimReach = 40;

    /// <summary>Call Lightning: the quiet time after a strike in which no other foe is struck (the zone ticks every 2 s).</summary>
    internal const long StrikeWindowMs = 1500;

    private static Logger? _log;
    private static Scheduler? _scheduler;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly object Gate = new();
    private static readonly Dictionary<string, ModAttribute> Signatures = new();
    // Each caster's spell as it started charging: what the meteors are cast with.
    private static readonly Dictionary<EntityId, ItemId> LastSpell = new();
    // Call Lightning: for each zone (program instance), when its last strike was given and to whom, and whether a second foe has taken it.
    private static readonly Dictionary<uint, Strike> Strikes = new();
    private static readonly Dictionary<string, (ItemId Ammo, ItemId Eternal)> Ids = new();
    private static readonly HashSet<string> Missing = [];

    private sealed record Strike(long At, EntityId First, bool Forked);

    /// <summary>Defines the signature attributes, subscribes the Eternals' volleys and the cast start, and keeps the tick thread's scheduler for the
    /// meteors. Call once from the mod's OnLoad: <c>GreaterEvocation.Register(this);</c> A second call replaces the first.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _scheduler = mod.Context.Scheduler;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate)
        {
            LastSpell.Clear();
            Strikes.Clear();
            Ids.Clear();
            Missing.Clear();
        }
        // A reload defines the same names again: their ids and values stay.
        foreach (var spell in Spells)
            Signatures[spell] = Attributes.Define(spell + "-signature", new ModAttributeOptions
            {
                DisplayName = SignatureName(spell),
                Description = "Switched on by the signature perk of the Eternal " + spell.Replace('-', ' ') + ".",
                Shown = false,
            });
        Subscribe(() => SpellEvents.OnCastStart(OnCastStart), "Meteor Swarm will not know which version was cast");
        Subscribe(() => SpellEvents.OnCast(OnCast), "the Eternals' volleys will not fire");
    }

    private static string SignatureName(string spell) => spell switch
    {
        "magic-missile" => "Fourth Dart",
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
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {what}: {ex.Message}"); }
    }

    /// <summary>Whether <paramref name="caster"/> has the signature perk of <paramref name="spell"/> switched on: the Eternal is selected and the perk
    /// is unlocked. Any thread.</summary>
    internal static bool Has(string spell, EntityId caster) =>
        !caster.IsNone && Signatures.TryGetValue(spell, out var attribute) && attribute.Get(caster) > 0.5;

    // ------------------------------------------------------------------------------------------------------ which spell -----

    /// <summary>The ids of a spell's ammo item and of its Eternal twin, found once the blocks are in (null when the blocks have no such spell).</summary>
    private static (ItemId Ammo, ItemId Eternal)? IdsOf(string spell)
    {
        lock (Gate)
        {
            if (Ids.TryGetValue(spell, out var known)) return known;
            if (Blocks.Find(spell, ModId) is not SpellHandle handle || handle.Eternal is not { } twin)
            {
                if (Missing.Add(spell)) _log?.Warn($"more-spells: no spell block {spell} with an Eternal twin: its Eternal gets no volley and no meteors");
                return null;
            }
            return Ids[spell] = (new ItemId(handle.Id), new ItemId(twin.Id));
        }
    }

    private static void OnCastStart(ref SpellCastStartEvent cast)
    {
        var caster = cast.Caster;
        if (caster.IsNone) return;
        lock (Gate) LastSpell[caster] = cast.Spell;
    }

    // ------------------------------------------------------------------------------------------------------ volleys -----

    private static void OnCast(ref SpellCastEvent cast)
    {
        if (cast.Kind != SpellReleaseKind.Projectile || cast.IsNpc) return;
        var spell = cast.Spell;
        if (spell.IsNone) return;
        foreach (var volley in Volleys)
        {
            if (IdsOf(volley.Spell) is not { } ids || spell != ids.Eternal) continue;
            cast.Count = volley.Base + (Has(volley.Spell, cast.Caster) ? volley.Extra : 0);
            cast.Spread = volley.Spread;
            return;
        }
    }

    // ------------------------------------------------------------------------------------------- the signature switches -----

    /// <summary>Eternal Moonbeam's signature: the foe in the beam is dazzled (the effect's status).</summary>
    [ImpactNative("MoonbeamDazzle")]
    public static bool MoonbeamDazzle(EntityId caster) => Has("moonbeam", caster);

    /// <summary>Eternal Flaming Sphere's signature: the foe it touches is scorched (the effect's status).</summary>
    [ImpactNative("SphereScorch")]
    public static bool SphereScorch(EntityId caster) => Has("flaming-sphere", caster);

    /// <summary>Eternal Wall of Fire's signature: the foe in the wall catches the fiercer fire (the effect's status).</summary>
    [ImpactNative("WallInferno")]
    public static bool WallInferno(EntityId caster) => Has("wall-of-fire", caster);

    // ------------------------------------------------------------------------------------------------------ lightning -----

    /// <summary>Call Lightning's strike: the zone reaches every foe inside it each tick; the first one reached takes the bolt, the rest do not.</summary>
    [ImpactNative("LightningStrike")]
    public static bool LightningStrike(in NativeContext ctx, EntityId target) => TakeStrike(ctx.ImpactId, target, Environment.TickCount64, fork: false);

    /// <summary>Forked Strike: with the perk, the second foe a tick reaches takes the bolt too.</summary>
    [ImpactNative("LightningFork")]
    public static bool LightningFork(in NativeContext ctx, EntityId caster, EntityId target) =>
        Has("call-lightning", caster) && TakeStrike(ctx.ImpactId, target, Environment.TickCount64, fork: true);

    /// <summary>Gives one tick's bolt (or its fork) to <paramref name="target"/> for the zone <paramref name="zone"/>: true once per tick for the
    /// strike and once for the fork, never twice to the same foe. <paramref name="now"/> is a millisecond clock. The lab tests call it with a clock
    /// and an instance of their own.</summary>
    internal static bool TakeStrike(uint zone, EntityId target, long now, bool fork)
    {
        lock (Gate)
        {
            if (!Strikes.TryGetValue(zone, out var last) || now - last.At >= StrikeWindowMs)
            {
                if (fork) return false;   // the fork needs a first strike this tick
                Strikes[zone] = new Strike(now, target, false);
                if (Strikes.Count > 256) Forget(now);
                return true;
            }
            if (!fork) return false;
            if (last.Forked || last.First == target) return false;
            Strikes[zone] = last with { Forked = true };
            return true;
        }
    }

    // A zone is over in 20 s: a long-idle entry goes.
    private static void Forget(long now)
    {
        foreach (var key in Strikes.Where(s => now - s.Value.At > 60_000).Select(s => s.Key).ToList()) Strikes.Remove(key);
    }

    // -------------------------------------------------------------------------------------------------------- meteors -----

    /// <summary>Meteor Swarm's cast: the meteors, posted to the tick thread.</summary>
    [ImpactNative("MeteorSwarm")]
    public static bool MeteorSwarm(EntityId caster)
    {
        if (caster.IsNone || _scheduler is not { } scheduler) return false;
        var eternal = IsEternalSwarm(caster);
        var count = eternal && Has("meteor-swarm", caster) ? EternalMeteors : Meteors;
        scheduler.Post(() => _ = FallAsync(caster, count, eternal ? EternalMeteorDamage : MeteorDamage));
        return true;
    }

    private static bool IsEternalSwarm(EntityId caster)
    {
        if (IdsOf("meteor-swarm") is not { } ids) return false;
        lock (Gate) return LastSpell.TryGetValue(caster, out var spell) && spell == ids.Eternal;
    }

    /// <summary>Where meteor <paramref name="i"/> of <paramref name="count"/> falls: a ring around the aim point, turned by <paramref name="turn"/> radians.</summary>
    internal static (double X, double Z) RingSpot(int i, int count, double turn)
    {
        var angle = turn + 2 * Math.PI * i / count;
        return (MeteorRing * Math.Cos(angle), MeteorRing * Math.Sin(angle));
    }

    /// <summary>Tick thread. The meteors, one after the other: each at its own spot on the ring around the aim point, on the ground there.</summary>
    private static async Task FallAsync(EntityId caster, int count, float damage)
    {
        try
        {
            if (!Players.IsPlayer(caster) || Players.Find(caster) is not { IsDead: false }) return;
            if (Players.AimPoint(caster, AimReach) is not { } aim)
            {
                _log?.Info($"more-spells: Meteor Swarm for {caster}: no aim point (their game has sent no camera yet)");
                return;
            }
            var centre = aim.Position;
            var turn = Random.Shared.NextDouble() * 2 * Math.PI;
            for (var i = 0; i < count; i++)
            {
                var (dx, dz) = RingSpot(i, count, turn);
                var spot = new WorldPosition(centre.X + dx, centre.Y + 3, centre.Z + dz);
                var ground = Queries.GroundBelow(spot, 12);
                var at = ground.Ok && ground.Hit is { } hit ? hit.Position : new WorldPosition(spot.X, centre.Y, spot.Z);
                await Explosions.Explode(at, new ExplosionSpec
                {
                    Radius = MeteorRadius,
                    Damage = DamageSetup.FireOnly(damage),
                    Owner = caster,
                    Look = ExplosionLook.Meteor,
                    PushBack = PushBack.Small,
                });
                if (i < count - 1) await Later(MeteorGap);
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Meteor Swarm for {caster} stopped: {ex.Message}");
        }
    }

    /// <summary>Waits <paramref name="ms"/> milliseconds and comes back on the tick thread.</summary>
    private static async Task Later(double ms)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(ms)).ConfigureAwait(false);
        var scheduler = _scheduler;
        if (scheduler == null) throw new OperationCanceledException();
        var back = new TaskCompletionSource();
        scheduler.Post(() => back.TrySetResult());
        await back.Task;
    }
}
