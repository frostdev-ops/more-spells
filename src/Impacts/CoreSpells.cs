// SPDX-License-Identifier: MIT
// What the core spells do that their data can't say.
//
// Blink (blocks/core.json): its block's effect names the native Blink, which the spell and its eternal twin share. The effect runs when the
// cast ends. A native runs inside the effect's program, where no tick-thread API works, so it only posts the jump to the tick thread, a step
// later. There the jump checks that the caster is still in the game and alive, asks where they aim (Players.AimPoint: the camera's view from
// the server's own chest of the caster, to the first surface or the ground below), and finds the spot: in front of a wall it was aimed at,
// the ground below the spot (not from inside terrain), room to stand there, and a clear way from the caster's chest to it with the game's
// closed doors counted (Queries.VoxelLineOfSightBetween with SeeDoors). The reach is measured on the server from the caster's own position.
// The caster then moves with the game's teleport onto that exact spot (no ground search: it could move them up to 10 m, past these checks).
// The flash plays where they land (the block plays the one where they left). A spot it can't use gives the charge back once.
// Which of the two was cast (Eternal Blink: 35 m, never used up, so nothing to give back) comes from SpellEvents.OnCast, which fires for the
// release just before the effect; and as a Blink cast starts (SpellEvents.OnCastStart), a ring marks where it would land, if it can.
// Kiln's own teleport effect is not used: it sees no doors, searches 10 m for ground after its wall check, and gives nothing back.
//
// The copied game spells (content/core.json):
//  - Burning on Fire Breath's and Meteor's hits, the frost slow on Ice Beam's: the game's buffs, applied here (items.debuff is refused on
//    32.37). EntityDamagedEvent + Abilities.CauseOf name the spell of a direct hit; one application per foe and buff a second at most, so a
//    beam's four hits a second refresh the buff instead of stacking impacts.
//  - Ice Beam's freeze: a foe hit by one caster's Ice Beam for about 3 s without a break gets ice-beam-freeze (blocks/core.json, Kiln's
//    stun control) for 1.5 s; the next needs another 3 s after it ends.
//  - The shroud debuff the copied programs still give: each buff impact of these spells that Kiln tags Shroud is cancelled
//    (SpellEvents.OnImpact, BuffTags).
//  - A fire burst where each meteor comes down (its landing, or its first hit when the game reports no landing).
//  - Drain Life: a hit of the beam itself heals its caster a quarter of the health the target really lost (EntityDamagedEvent's Amount:
//    after armour, never more than the target had). The hit is Drain Life's when Kiln's hit cause names one of its items and is a direct
//    hit: a perk's proc, a damage-over-time tick or any other spell heals nothing (leech blocks don't cover a spell's own hits). A dead
//    caster is not healed (a heal would raise them). The fraction below a whole point is kept per caster and dropped when they leave.
// The handlers are static, so the mod must register this class once:
//     CoreSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads, and a reload starts these statics afresh; Register clears them all the same.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Blink's jump and marker; Burning, the frost slow and the freeze on the copied spells' hits; Drain Life's heal; Meteor's
/// fire bursts.</summary>
public static class CoreSpells
{
    private const string ModId = "more-spells";

    /// <summary>The core spells this code knows by their items.</summary>
    internal enum Spell { None, FireBreath, IceBeam, Meteor, DrainLife }

    /// <summary>How far Blink reaches from the caster's feet, in metres.</summary>
    internal const double BlinkRange = 25;
    /// <summary>How far Eternal Blink reaches.</summary>
    internal const double BlinkEternalRange = 35;
    /// <summary>The flash at both ends of a blink.</summary>
    internal const string BlinkFlash = "VFX_Skill_Blink_Attack_Explosion";
    /// <summary>The ring that marks where a blink would land as its cast starts: the game's one-second anticipation circle (it has no
    /// name the game finds at run time, so its GUID).</summary>
    internal static readonly Guid BlinkMarker = Guid.Parse("bf47e44e-c934-4c57-8a59-00982eea6a2c");
    /// <summary>The burst where a meteor comes down.</summary>
    internal const string MeteorBurst = "Explosion_Player_Spell_Fireball_1";
    /// <summary>The share of the health Drain Life takes that heals its caster.</summary>
    internal const double DrainShare = 0.25;

    /// <summary>The game's Burning.</summary>
    internal const uint Burning = 0x25e2886a;
    /// <summary>The game's frost slow (65%).</summary>
    internal const uint FrostSlow = 0xa738df45;
    /// <summary>The freeze status block (blocks/core.json).</summary>
    internal const string FreezeStatus = "ice-beam-freeze";
    /// <summary>How long a Fire Breath hit burns, a Meteor hit burns, and an Ice Beam hit slows.</summary>
    internal static readonly TimeSpan FireBreathBurn = TimeSpan.FromSeconds(4), MeteorBurn = TimeSpan.FromSeconds(6), IceSlow = TimeSpan.FromSeconds(3);
    /// <summary>How long the freeze holds.</summary>
    internal static readonly TimeSpan Freeze = TimeSpan.FromSeconds(1.5);
    /// <summary>Hits of the beam on one foe without a break this long, in milliseconds, freeze it.</summary>
    internal const long FreezeAfterMs = 3000;
    /// <summary>A break between two hits longer than this (the beam hits every 0.25 s) starts the count again.</summary>
    internal const long StreakGapMs = 750;
    /// <summary>One application of a buff to one foe in this long at most.</summary>
    internal const long ReapplyMs = 1000;

    /// <summary>The GUIDs of the copied spells' items (content/core.json): their item ids are what a hit's cause names.</summary>
    internal static readonly Guid FireBreathGuid = Guid.Parse("1a149d95-e939-52d9-819b-86257c3441c5");
    internal static readonly Guid FireBreathEternalGuid = Guid.Parse("b08fc089-f259-514e-8fea-0cf041831041");
    internal static readonly Guid IceBeamGuid = Guid.Parse("fede6897-f312-5cc8-8b01-7c690e1e4637");
    internal static readonly Guid IceBeamEternalGuid = Guid.Parse("f66f337f-69e2-57c5-9021-46d29912b42f");
    internal static readonly Guid MeteorGuid = Guid.Parse("ee471fe8-a3fe-5671-9a45-57a3f2d9e710");
    internal static readonly Guid MeteorEternalGuid = Guid.Parse("e4787300-c403-5569-b998-e0b9aadcc0fa");
    internal static readonly Guid DrainLifeGuid = Guid.Parse("e88cbc8c-edc4-55b7-9885-ab2b32f7b50b");
    internal static readonly Guid DrainLifeEternalGuid = Guid.Parse("5e4d7518-c7bf-5952-b048-91392b7eb9d1");

    // Where on the body a sight line starts and ends: about the chest.
    private const double Chest = 1.5;
    // How far below the aimed spot ground may be.
    private const double GroundReach = 20;
    // How far short of a wall the spot is taken, so the caster lands in front of it and not in it.
    private const double WallGap = 0.6;
    // How much farther than the reach the landing may be (the ground below the spot on a slope).
    internal const double Slack = 3;
    // The room a character needs above the ground: from just over the floor to above the head.
    private const double Feet = 0.25, Head = 1.9;
    // How far the landing is set above the ground's surface, so the caster lands on it and not in it.
    private const double Lift = 0.1;
    // A landing nearer than this is no blink.
    private const double MinBlink = 1;
    // A meteor's burst: one in this many metres and milliseconds (an explosion reports a hit for each foe in it).
    private const double BurstApart = 3;
    private const long BurstMs = 500;
    // How long Blink's cast record waits for its jump.
    private const long CastRecordMs = 3000;

    private static Logger? _log;
    private static Scheduler? _scheduler;
    private static int _generation;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly object Gate = new();
    // What is left of each caster's heal below one whole point, so a beam's small hits add up instead of rounding to nothing.
    private static readonly Dictionary<EntityId, double> HealLeft = new();
    // When each foe may next get each buff.
    private static readonly Dictionary<(EntityId Target, uint Buff), long> NextApply = new();
    // Each caster's Ice Beam on each foe: when the unbroken run of hits started and when the last hit was.
    private static readonly Dictionary<(EntityId Caster, EntityId Target), (long Start, long Last)> Streaks = new();
    // Which Blink each caster released last, and when (SpellEvents.OnCast, on the game's job threads).
    private static readonly Dictionary<EntityId, (bool Eternal, long At)> BlinkCasts = new();
    // Where meteors burst lately.
    private static readonly List<(WorldPosition At, long When)> Bursts = [];
    // The items, by id; set once per Register, read on any thread.
    private static volatile Dictionary<ItemId, Spell> _spells = new();
    private static ItemId _blink, _blinkEternal;
    private static Guid _freeze;
    private static bool _doorsOffSaid, _castsOffSaid;

    /// <summary>Subscribes the hit handlers and the leave that clears what is kept per player, keeps the tick thread's scheduler for
    /// Blink, and (a step later, on the tick thread, as SpellEvents needs) the spell events. Call once from the mod's OnLoad:
    /// <c>CoreSpells.Register(this);</c> A second call replaces the first, so nothing runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _scheduler = mod.Context.Scheduler;
        lock (Gate)
        {
            foreach (var s in Subscriptions) s.Dispose();
            Subscriptions.Clear();
            HealLeft.Clear();
            NextApply.Clear();
            Streaks.Clear();
            BlinkCasts.Clear();
            Bursts.Clear();
        }
        _doorsOffSaid = _castsOffSaid = false;
        _blink = _blinkEternal = ItemId.None;
        _freeze = Guid.Empty;
        _spells = new Dictionary<ItemId, Spell>
        {
            [Item(FireBreathGuid)] = Spell.FireBreath, [Item(FireBreathEternalGuid)] = Spell.FireBreath,
            [Item(IceBeamGuid)] = Spell.IceBeam, [Item(IceBeamEternalGuid)] = Spell.IceBeam,
            [Item(MeteorGuid)] = Spell.Meteor, [Item(MeteorEternalGuid)] = Spell.Meteor,
            [Item(DrainLifeGuid)] = Spell.DrainLife, [Item(DrainLifeEternalGuid)] = Spell.DrainLife,
        };
        Subscribe(() => Events.On<EntityDamagedEvent>(OnDamaged), "the core spells' hits are not reported: no Burning, slow, freeze or Drain Life heal");
        Subscribe(() => Events.On<PlayerLeftEvent>(OnLeft), "players leaving are not reported");
        var generation = Interlocked.Increment(ref _generation);
        _scheduler.Post(() =>
        {
            if (generation != Volatile.Read(ref _generation)) return;   // a later Register posts its own
            ResolveBlocks();
            Subscribe(() => SpellEvents.OnCast(OnCast), "Blink's casts are not reported: Eternal Blink jumps 25 m and no charge comes back");
            Subscribe(() => SpellEvents.OnCastStart(OnCastStart), "Blink's casts are not reported: no landing marker");
            Subscribe(() => SpellEvents.OnImpact(OnImpact), "the copied spells' impacts are not reported: their shroud debuff stays and no meteor bursts");
        });
    }

    private static ItemId Item(Guid guid) => new(NewContent.IdOf(guid));

    private static void Subscribe(Func<IDisposable> subscribe, string what)
    {
        try
        {
            var s = subscribe();
            lock (Gate) Subscriptions.Add(s);
        }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException or NotSupportedException)
        {
            _log?.Warn($"more-spells: {what}: {ex.Message}");
        }
    }

    /// <summary>Blink's two items and the freeze status's GUID, from the mod's blocks. Tick thread.</summary>
    private static void ResolveBlocks()
    {
        try
        {
            var blink = Blocks.Find("blink", ModId);
            _blink = blink is null ? ItemId.None : new ItemId(blink.Id);
            _blinkEternal = blink is SpellHandle { Eternal: { } twin } ? new ItemId(twin.Id)
                : Blocks.Find("blink-eternal", ModId) is { } e ? new ItemId(e.Id) : ItemId.None;
            _freeze = Blocks.Find(FreezeStatus, ModId)?.Guid ?? Guid.Empty;
            if (_blink.IsNone || _blinkEternal.IsNone || _freeze == Guid.Empty)
                _log?.Warn($"more-spells: core blocks not all found (blink {_blink}, blink-eternal {_blinkEternal}, {FreezeStatus} {_freeze})");
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: the core blocks: {ex.Message}");
        }
    }

    /// <summary>Which core spell an item is (any thread).</summary>
    internal static Spell SpellOf(ItemId item) => !item.IsNone && _spells.TryGetValue(item, out var s) ? s : Spell.None;

    /// <summary>Whether an item is Blink (false) or Eternal Blink (true); null for anything else.</summary>
    internal static bool? BlinkOf(ItemId item) =>
        item.IsNone ? null : item == _blink ? false : item == _blinkEternal ? true : null;

    // ------------------------------------------------------------------------------------------------------- Blink -----

    /// <summary>Blink's effect on the caster (Blink and Eternal Blink): the jump, a step later on the tick thread.</summary>
    [ImpactNative("Blink")]
    public static bool Blink(EntityId caster)
    {
        if (caster.IsNone || _scheduler is not { } scheduler) return false;
        scheduler.Post(() => BlinkNow(caster));
        return true;
    }

    /// <summary>A release of Blink or Eternal Blink (job thread): which one, for the jump that follows.</summary>
    private static void OnCast(ref SpellCastEvent e)
    {
        if (e.IsNpc || BlinkOf(e.Spell) is not { } eternal) return;
        lock (Gate) BlinkCasts[e.Caster] = (eternal, Environment.TickCount64);
    }

    /// <summary>A Blink cast starts (job thread): the marker, on the tick thread.</summary>
    private static void OnCastStart(ref SpellCastStartEvent e)
    {
        if (BlinkOf(e.Spell) is not { } eternal || _scheduler is not { } scheduler) return;
        var caster = e.Caster;
        scheduler.Post(() => Mark(caster, eternal ? BlinkEternalRange : BlinkRange));
    }

    /// <summary>Which Blink <paramref name="caster"/> released last, if it was just now; taken, so it counts once.</summary>
    internal static bool? TakeBlinkCast(EntityId caster, long nowMs)
    {
        lock (Gate)
        {
            if (!BlinkCasts.Remove(caster, out var cast) || nowMs - cast.At > CastRecordMs) return null;
            return cast.Eternal;
        }
    }

    /// <summary>Records a release as <see cref="OnCast"/> does (tests).</summary>
    internal static void NoteBlinkCast(EntityId caster, bool eternal, long nowMs)
    {
        lock (Gate) BlinkCasts[caster] = (eternal, nowMs);
    }

    /// <summary>Tick thread. Either moves the caster (MoveAsync gives the charge back if the move fails) or gives the charge back here:
    /// never both, and at most once.</summary>
    private static void BlinkNow(EntityId caster)
    {
        // Eternal Blink: 35 m and nothing to give back. With no record of the cast (the spell events are off here), the plain reach and
        // no charge back: an Eternal Blink's caster must not be given a Blink.
        var cast = TakeBlinkCast(caster, Environment.TickCount64);
        if (cast == null && !_castsOffSaid)
        {
            _castsOffSaid = true;
            _log?.Warn("more-spells: a Blink with no cast record: 25 m, and no charge back if it can't jump");
        }
        var range = cast == true ? BlinkEternalRange : BlinkRange;
        var refund = cast == false ? "blink" : null;
        string why;
        try
        {
            if (Players.Find(caster) is not { } player || !Players.IsPlayer(caster))
            {
                _log?.Info($"more-spells: Blink for {caster}: they left before the jump");
                return;   // nobody to move, and nobody to give a charge to
            }
            if (player.IsDead) why = "they are dead";
            else if (FindSpot(caster, range, out var landing) is { } no) why = no;
            else
            {
                _ = MoveAsync(caster, landing, refund);
                return;
            }
        }
        catch (Exception ex)
        {
            why = ex.Message;   // nothing moved: the move starts only above
        }
        _log?.Info($"more-spells: Blink for {caster} stays put: {why}");
        if (refund != null) _ = GiveAsync(caster, refund, 1);
    }

    /// <summary>The marker where a blink of <paramref name="caster"/> would land now; nothing where it can't. Tick thread.</summary>
    private static void Mark(EntityId caster, double range)
    {
        try
        {
            if (!Players.IsPlayer(caster) || Players.Find(caster) is not { IsDead: false }) return;
            if (FindSpot(caster, range, out var landing) is not null || !Vfx.Available) return;
            Vfx.PlayAt(VfxId.Of(BlinkMarker), landing);
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: Blink's marker for {caster}: {ex.Message}");
        }
    }

    /// <summary>Where a blink of <paramref name="caster"/> lands: null and <paramref name="landing"/> when it can go, else why not.
    /// Tick thread.</summary>
    private static string? FindSpot(EntityId caster, double range, out WorldPosition landing)
    {
        landing = default;
        if (World.Position(caster) is not { } feet) return "no position";
        // the aim, from the server's own chest of the caster along the camera's view; the camera only picks the direction
        if (Players.AimPoint(caster, range) is not { } aim) return "no aim from the player's game yet";
        if (!aim.OnGround) return "no ground there";
        var chest = Up(feet, Chest);
        var spot = aim.Position;
        if (aim.Kind == AimTargetKind.Surface)
        {
            // a wall or a floor it was aimed at: the spot is a little short of it, on the caster's side
            var dir = new Vector3((float)(spot.X - chest.X), (float)(spot.Y - chest.Y), (float)(spot.Z - chest.Z));
            if (dir.LengthSquared() > 1e-6f) spot = Along(spot, Vector3.Normalize(dir), -WallGap);
        }
        spot = ClampToReach(feet, spot, range);

        var ground = Queries.GroundBelow(Up(spot, 1), GroundReach);
        if (!ground.Ok) return $"the ground was not read ({ground.Reason})";
        if (ground.Hit is not { } floor) return "no ground there";
        if (floor.Distance <= 0.01) return "the spot is inside terrain";   // a ray that starts inside a voxel hits at once
        if (!InReach(feet, floor.Position, range)) return "too far";
        if (floor.Position.DistanceTo(feet) < MinBlink) return "too close";

        var room = Queries.RaycastVoxels(Up(floor.Position, Feet), Up(floor.Position, Head));
        if (!room.Ok) return $"the room there was not read ({room.Reason})";
        if (room.Hit != null) return "no room to stand there";

        var sight = Sight(chest, Up(floor.Position, Chest));
        if (!sight.Ok) return $"the way there was not read ({sight.Reason})";
        if (!sight.Visible) return sight.Door is { } door ? $"{door.DisplayName} is closed" : "something is in the way";
        landing = Up(floor.Position, Lift);
        return null;
    }

    /// <summary>The way from the caster's chest to the chest of someone standing on the landing: voxels and the game's closed doors.
    /// Both ends are the server's own positions.</summary>
    private static VoxelSightResult Sight(WorldPosition from, WorldPosition to)
    {
        try
        {
            return Queries.VoxelLineOfSightBetween(from, to, new VoxelSightOptions { SeeDoors = true });
        }
        catch (KilnUnavailableException ex)
        {
            if (!_doorsOffSaid) _log?.Warn($"more-spells: Blink cannot see doors here, only voxels: {ex.Message}");
            _doorsOffSaid = true;
            return Queries.VoxelLineOfSightBetween(from, to, new VoxelSightOptions());
        }
    }

    private static async Task MoveAsync(EntityId caster, WorldPosition landing, string? refund)
    {
        TeleportResult result;
        try
        {
            result = await Teleport.To(caster, landing, new TeleportOptions { FindGround = false });
        }
        catch (OperationCanceledException)
        {
            return;   // the mod unloads: the move may still happen, so no charge back
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Blink for {caster}: {ex.Message}");
            if (refund != null) await GiveAsync(caster, refund, 1);
            return;
        }
        if (!result.Moved)
        {
            _log?.Info($"more-spells: Blink for {caster} did not move them ({result.Reason})");
            if (refund != null) await GiveAsync(caster, refund, 1);
            return;
        }
        try
        {
            if (Vfx.Available) Vfx.PlayAt(VfxId.Game(BlinkFlash), result.Position);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Blink's flash for {caster}: {ex.Message}");
        }
    }

    /// <summary>Whether a landing at <paramref name="to"/> is within <paramref name="range"/> (and the slope's slack) of
    /// <paramref name="from"/>.</summary>
    internal static bool InReach(WorldPosition from, WorldPosition to, double range) => from.DistanceTo(to) <= range + Slack;

    /// <summary><paramref name="spot"/>, or the point on the way to it that is <paramref name="range"/> from <paramref name="from"/>
    /// when it is farther.</summary>
    internal static WorldPosition ClampToReach(WorldPosition from, WorldPosition spot, double range)
    {
        var d = from.DistanceTo(spot);
        if (d <= range || d <= 0) return spot;
        var k = range / d;
        return new WorldPosition(from.X + (spot.X - from.X) * k, from.Y + (spot.Y - from.Y) * k, from.Z + (spot.Z - from.Z) * k);
    }

    private static WorldPosition Up(WorldPosition p, double metres) => p with { Y = p.Y + metres };

    private static WorldPosition Along(WorldPosition p, Vector3 dir, double metres) =>
        new(p.X + dir.X * metres, p.Y + dir.Y * metres, p.Z + dir.Z * metres);

    // ----------------------------------------------------------------------------------------- the copied spells' hits -----

    /// <summary>The game buff a direct hit of <paramref name="spell"/> puts on the foe, and for how long; null for none.</summary>
    internal static (uint Buff, TimeSpan For)? StatusOf(Spell spell) => spell switch
    {
        Spell.FireBreath => (Burning, FireBreathBurn),
        Spell.Meteor => (Burning, MeteorBurn),
        Spell.IceBeam => (FrostSlow, IceSlow),
        _ => null,
    };

    /// <summary>Whether <paramref name="target"/> may get <paramref name="buff"/> now (at most once in <see cref="ReapplyMs"/>);
    /// counts this one when it may.</summary>
    internal static bool TakeApply(EntityId target, uint buff, long nowMs)
    {
        lock (Gate)
        {
            if (NextApply.TryGetValue((target, buff), out var next) && nowMs < next) return false;
            if (NextApply.Count > 512)
                foreach (var k in NextApply.Where(kv => kv.Value <= nowMs).Select(kv => kv.Key).ToList()) NextApply.Remove(k);
            NextApply[(target, buff)] = nowMs + ReapplyMs;
            return true;
        }
    }

    /// <summary>One hit of <paramref name="caster"/>'s Ice Beam on <paramref name="target"/> at <paramref name="nowMs"/>: true when it
    /// freezes the foe (about 3 s of hits without a break); the next freeze needs as long again after this one ends.</summary>
    internal static bool FreezeHit(EntityId caster, EntityId target, long nowMs)
    {
        lock (Gate)
        {
            var key = (caster, target);
            if (!Streaks.TryGetValue(key, out var s) || nowMs - s.Last > StreakGapMs) s = (nowMs, nowMs);
            s.Last = nowMs;
            var freeze = nowMs - s.Start >= FreezeAfterMs;
            if (freeze) s.Start = nowMs + (long)Freeze.TotalMilliseconds;   // the count starts again when the freeze ends
            Streaks[key] = s;
            if (Streaks.Count > 256)
                foreach (var k in Streaks.Where(kv => nowMs - kv.Value.Last > 5000).Select(kv => kv.Key).ToList()) Streaks.Remove(k);
            return freeze;
        }
    }

    /// <summary>A spell's impact (job thread): the copies' shroud debuffs (what the game spell they copy gives; Kiln's buff tags say which
    /// buffs are the Shroud's) are dropped, and a meteor's landing or first hit bursts into flame.</summary>
    private static void OnImpact(ref SpellImpactEvent e)
    {
        var spell = SpellOf(e.Spell);
        if (spell == Spell.None) return;
        if (e.Kind == SpellImpactKind.Buff)
        {
            if (e.Buff != Guid.Empty && IsShroudDebuff(BuffId.Of(e.Buff))) e.Cancel();
            return;
        }
        if (spell != Spell.Meteor || e.Kind is not (SpellImpactKind.Landed or SpellImpactKind.Hit) || _scheduler is not { } scheduler) return;
        var at = e.Position;
        if (!TakeBurst(at, Environment.TickCount64)) return;
        scheduler.Post(() =>
        {
            try
            {
                if (Vfx.Available) Vfx.PlayAt(VfxId.Game(MeteorBurst), at);
            }
            catch (Exception ex)
            {
                _log?.Info($"more-spells: a meteor's burst: {ex.Message}");
            }
        });
    }

    /// <summary>Whether a buff is one of the Shroud's debuffs, which none of the copies may give (any thread).</summary>
    internal static bool IsShroudDebuff(BuffId buff) => !buff.IsNone && BuffTags.Has(buff, BuffTag.Shroud);

    /// <summary>Whether a meteor bursts at <paramref name="at"/> now: none within <see cref="BurstApart"/> m in the last
    /// <see cref="BurstMs"/> ms (an explosion reports a hit for each foe in it).</summary>
    internal static bool TakeBurst(WorldPosition at, long nowMs)
    {
        lock (Gate)
        {
            Bursts.RemoveAll(b => nowMs - b.When > BurstMs);
            if (Bursts.Any(b => b.At.DistanceTo(at) < BurstApart)) return false;
            Bursts.Add((at, nowMs));
            return true;
        }
    }

    private static void OnDamaged(EntityDamagedEvent e)
    {
        if (e.Amount <= 0 || e.OwnerPlayer.IsNone) return;   // the cheap checks first: only a player's hit can be one of these
        try
        {
            var cause = Abilities.CauseOf(e);
            if (cause.Kind != HitCauseKind.Direct) return;
            switch (SpellOf(cause.Item))
            {
                case Spell.DrainLife:
                    if (DrainCaster(cause, e.OwnerPlayer, e.Target) is not { } caster) return;
                    if (!Players.IsPlayer(caster) || Combat.GetHealth(caster) is not { Dead: false }) return;   // a heal would raise the dead
                    var heal = TakeHeal(caster, e.Amount);
                    if (heal > 0) Combat.Heal(caster, heal);
                    return;
                case var spell and not Spell.None:
                {
                    var by = cause.OwnerPlayer.IsNone ? e.OwnerPlayer : cause.OwnerPlayer;
                    var foe = e.RootTarget.IsNone ? e.Target : e.RootTarget;   // a weak spot's hit goes on its creature
                    if (foe.IsNone || foe == by) return;
                    var now = Environment.TickCount64;
                    if (StatusOf(spell) is { } status && TakeApply(foe, status.Buff, now))
                        _ = ApplyAsync(foe, status.Buff, status.For, by);
                    if (spell == Spell.IceBeam && FreezeHit(by, foe, now) && _freeze != Guid.Empty)
                        _ = FreezeAsync(foe, by);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: a core spell's hit on {e.Target}: {ex.Message}");
        }
    }

    /// <summary>Puts a game buff on <paramref name="target"/>, credited to <paramref name="by"/>. Tick thread.</summary>
    internal static async Task ApplyAsync(EntityId target, uint buff, TimeSpan duration, EntityId by)
    {
        try { await Abilities.ApplyBuffById(target, buff, duration, by); }
        catch (Exception ex) { _log?.Info($"more-spells: buff 0x{buff:x8} on {target}: {ex.Message}"); }
    }

    /// <summary>Freezes <paramref name="target"/> (ice-beam-freeze), credited to <paramref name="by"/>. Tick thread.</summary>
    internal static async Task FreezeAsync(EntityId target, EntityId by)
    {
        try { await Abilities.ApplyBuff(target, _freeze, Freeze, by); }
        catch (Exception ex) { _log?.Info($"more-spells: Ice Beam's freeze on {target}: {ex.Message}"); }
    }

    /// <summary>Whether a hit's item is one of Drain Life's.</summary>
    internal static bool IsDrainLife(ItemId item) => SpellOf(item) == Spell.DrainLife;

    /// <summary>Who a hit heals: the caster when it is Drain Life's beam itself (a direct hit of one of its items) on someone else; else
    /// nobody. <paramref name="owner"/> is the hit's own player, for a cause that names none.</summary>
    internal static EntityId? DrainCaster(HitCause cause, EntityId owner, EntityId target)
    {
        if (cause.Kind != HitCauseKind.Direct || !IsDrainLife(cause.Item)) return null;
        var caster = cause.OwnerPlayer.IsNone ? owner : cause.OwnerPlayer;
        return caster.IsNone || caster == target ? null : caster;
    }

    /// <summary>The whole points of heal <paramref name="caster"/> gets for <paramref name="healthTaken"/> more health taken by Drain Life;
    /// the fraction left over waits for the next hit.</summary>
    internal static int TakeHeal(EntityId caster, double healthTaken)
    {
        if (!(healthTaken > 0) || !double.IsFinite(healthTaken)) return 0;
        lock (Gate)
        {
            var total = HealLeft.GetValueOrDefault(caster) + healthTaken * DrainShare;
            var whole = (int)Math.Floor(total);
            HealLeft[caster] = total - whole;
            return whole;
        }
    }

    /// <summary>Drops what is kept for <paramref name="caster"/> (the heal's fraction, the Ice Beam runs, a Blink cast), so whoever gets
    /// the entity id next starts clean.</summary>
    internal static void Forget(EntityId caster)
    {
        lock (Gate)
        {
            HealLeft.Remove(caster);
            BlinkCasts.Remove(caster);
            foreach (var k in Streaks.Keys.Where(k => k.Caster == caster || k.Target == caster).ToList()) Streaks.Remove(k);
        }
    }

    /// <summary>Whether a fraction is kept for <paramref name="caster"/> (tests).</summary>
    internal static bool Keeps(EntityId caster)
    {
        lock (Gate) return HealLeft.ContainsKey(caster);
    }

    private static void OnLeft(PlayerLeftEvent e)
    {
        try { Forget(e.Player.Entity); }
        catch (Exception ex) { _log?.Warn($"more-spells: a player left: {ex.Message}"); }
    }

    // ------------------------------------------------------------------------------------------------------ shared -----

    /// <summary>Gives a block's item (a charge back) with the game's "+N" popup.</summary>
    private static async Task GiveAsync(EntityId who, string block, int count)
    {
        try
        {
            if (Blocks.Find(block, ModId) is not { } item) return;
            var result = await Items.Give(who, item.GameName, count, null, GiveOptions.Notify);
            if (!result.Ok) _log?.Warn($"more-spells: giving {count} {block} to {who}: {result.Reason}");
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: giving {count} {block} to {who}: {ex.Message}");
        }
    }
}
