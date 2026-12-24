// SPDX-License-Identifier: MIT
// What the core spells do that their data can't say.
//
// Blink (blocks/core.json) and Dimension Door (blocks/greater-conjuration.json): the jump. Both spells' blocks, and their eternal twins', name
// the one native Blink; which spell and which version was cast picks its row of the jump table (Jumps: the reach of each version, whether the
// aim must meet a surface and the flash where they land). Blink follows the native ground ring until release.
// Dimension Door keeps its original fixed entrance preview. Every destination is checked for ground,
// reach, headroom and line of sight including closed doors. Teleport must use that exact floor.
// A failed jump refunds a known ammo charge once. Eternal casts never mint charges.
// The jump's look (BlinkLooks): the caster's view rushes to the landing, and everyone sees a streak along the way.
// GroundAim uses a checked ring or voxel-only rays: it is not Kiln's aim cache (kiln.AimPoint, the blocks' "at": "aim"), whose four ranges these
// reaches don't take up.
// Kiln's own teleport effect is not used: it sees no doors, lets the jump through when its sight ray is refused, searches 10 m for ground
// after its wall check (or leaves the caster in the air), jumps when aimed at the sky, and gives nothing back.
// TODO(32.37 teleport-blink): once Kiln's teleport effect has door-aware `sight`, fails closed, takes `findGround: false` and has
// `onFail` (a refund), Blink and Dimension Door (and their eternals) can move to the block effect and this native can go.
//
// The copied game spells (content/core.json):
//  - The beams' colours: each beam spell's copy of the game's beam (content/core.json) is tinted here with VfxCarried.Tint, the beam VFX's
//    colour parameter as Kiln's catalog of the running game data names it. On a game data build Kiln has no catalog for, the tint is
//    refused with the reason: one log line, and the beam keeps the game's colour.
//  - Burning on Fire Breath's and Meteor's hits, the frost slow on Ice Beam's: the game's buffs, applied here (items.debuff is refused on
//    32.37). EntityDamagedEvent + Abilities.CauseOf name the spell of a direct hit; one application per foe and buff a second at most,
//    whoever casts, so a beam's four hits a second (or two players' beams) refresh the buff instead of stacking impacts.
//  - Ice Beam's freeze: a foe hit by one caster's Ice Beam for about 3 s without a break gets ice-beam-freeze (blocks/core.json, Kiln's
//    stun control) for 1.5 s; the next needs another 3 s after it ends.
//  - Shroud Fatigue is a caster-side sequence event. The private sequence and item copies clear both buff
//    references in content/core.json before the cast runs. No buff on the player is removed.
//  - Each Meteor release uses the mod's explosion clone in content/core.json. The clone owns the fall and the burst, even
//    when no enemies are hit. Playing another effect per target here would duplicate those strikes.
//  - Drain Life: a hit of the beam itself heals its caster a quarter of the health the target really lost (EntityDamagedEvent's Amount:
//    after armour, never more than the target had). The hit is Drain Life's when Kiln's hit cause names one of its items and is a direct
//    hit: a perk's proc, a damage-over-time tick or any other spell heals nothing (leech blocks don't cover a spell's own hits). A dead
//    caster is not healed (a heal would raise them). The fraction below a whole point is kept per caster.
// A hit on a weak spot is reported for the weak spot and for its creature: only the creature's counts, once.
// What is kept per entity (the heal's fraction, the buff limiter, the freeze runs, a jump's cast and spot) goes when it dies or leaves; all
// of it is bounded and locked (the spell events run on the game's job threads).
// The handlers are static, so the mod must register this class once:
//     CoreSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads, and a reload starts these statics afresh; Register clears them all the same.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Blink's and Dimension Door's jump and ring; the beams' colours; Burning, the frost slow and the freeze on the copied spells' hits; Drain Life's
/// heal.</summary>
public static class CoreSpells
{
    private const string ModId = "more-spells";

    /// <summary>The core spells this code knows by their items.</summary>
    internal enum Spell { None, FireBreath, IceBeam, Meteor, DrainLife }

    /// <summary>How far Blink reaches from the caster's feet, in metres.</summary>
    internal const double BlinkRange = 25;
    /// <summary>How far Eternal Blink reaches.</summary>
    internal const double BlinkEternalRange = 35;
    /// <summary>How far Dimension Door and its eternal reach.</summary>
    internal const double DoorRange = 120;
    /// <summary>The flash at both ends of a blink.</summary>
    internal const string BlinkFlash = "VFX_Skill_Blink_Attack_Explosion";
    /// <summary>The ring that marks where a blink lands as its cast starts: the game's one-second anticipation circle (it has no name the
    /// game finds at run time, so its GUID).</summary>
    internal static readonly Guid BlinkMarker = Guid.Parse("bf47e44e-c934-4c57-8a59-00982eea6a2c");

    /// <summary>A spell that moves its caster with the jump here. <paramref name="Block"/> is its spell block (a failed jump of the ammo
    /// version gives back one of its items; the eternal twin is never used up, so nothing); <paramref name="Range"/> and
    /// <paramref name="EternalRange"/> are the reaches of the two versions from the caster's feet; <paramref name="NeedsSurface"/>: the
    /// view must meet a surface within the reach (no jump to the ground below a ray that met nothing: a cast at the sky goes nowhere);
    /// <paramref name="Flash"/> is the game VFX where they land.</summary>
    internal sealed record JumpSpell(string Block, string Name, double Range, double EternalRange, bool NeedsSurface, string Flash)
    {
        public double RangeOf(bool eternal) => eternal ? EternalRange : Range;
    }

    /// <summary>Blink: 25 m, Eternal Blink 35 m.</summary>
    internal static readonly JumpSpell BlinkJump = new("blink", "Blink", BlinkRange, BlinkEternalRange, NeedsSurface: false, BlinkFlash);
    /// <summary>Dimension Door: 120 m for both, only to a surface the view meets.</summary>
    internal static readonly JumpSpell DoorJump = new("dimension-door", "Dimension Door", DoorRange, DoorRange, NeedsSurface: true, BlinkFlash);
    /// <summary>Every spell that jumps here.</summary>
    internal static readonly JumpSpell[] Jumps = [BlinkJump, DoorJump];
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

    /// <summary>Each beam spell's copy of the game's beam (content/core.json, templates.add) and its colour, RGBA8 with red in the low
    /// byte (a VFX colour parameter's own form).</summary>
    internal static readonly (string Template, uint Rgba)[] BeamTints =
    [
        ("more-spells.fire-breath.beam", 0xff1464ffu),   // fire orange #ff6414
        ("more-spells.ice-beam.beam", 0xffffd278u),      // ice blue #78d2ff
        ("more-spells.drain-life.beam", 0xff140ab4u),    // blood red #b40a14
    ];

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
    // How far from the ring Kiln clients are sent it: more than the farthest reach, so the caster sees it (Vfx.PlayAt's default is 120 m).
    private const double RingRelayMargin = 30, DefaultRelay = 120;
    // How long a jump's cast record waits for its jump.
    private const long CastRecordMs = 3000;
    // How long the ringed spot of a jump's cast waits for its jump (the cast's charge, 2.5 s for Dimension Door, and a held release).
    internal const long SpotRecordMs = 10_000;
    // Above this many entries, the expired ones of a table are dropped.
    private const int PruneAbove = 256;

    /// <summary>The jump spells' items (each spell and its eternal twin) and the freeze status, read on any thread. Found when first
    /// needed: <c>Blocks.Find</c> gives a data file's block only once its plan is applied (after content ready), well after Register.</summary>
    private sealed record CoreBlocks(IReadOnlyDictionary<ItemId, (JumpSpell Spell, bool Eternal)> Jumpers, Guid Freeze, IReadOnlySet<ItemId> Zones)
    {
        public static readonly CoreBlocks None = new(new Dictionary<ItemId, (JumpSpell, bool)>(), Guid.Empty, new HashSet<ItemId>());
        public bool Complete => Jumpers.Count == Jumps.Length * 2 && Freeze != Guid.Empty;
    }

    /// <summary>Door keeps its starting floor. Blink samples the latest accepted marker until release.</summary>
    private readonly record struct JumpStart(JumpSpell Spell, bool Eternal, WorldPosition? Floor, long At, long Sampled);
    // Cover an ordinary server step and a short scheduling delay. Never reuse a marker from early in a held cast.
    private const long RingFreshMs = 100;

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
    // Which jump spell and version each caster released last, and when (SpellEvents.OnCast, on the game's job threads).
    private static readonly Dictionary<EntityId, (JumpSpell Spell, bool Eternal, long At)> JumpCasts = new();
    // Each caster's last jump cast start and its ringed spot.
    private static readonly Dictionary<EntityId, JumpStart> JumpStarts = new();
    // The items, by id; set once per Register, read on any thread.
    private static volatile Dictionary<ItemId, Spell> _spells = new();
    private static volatile CoreBlocks _blocks = CoreBlocks.None;
    private static bool _doorsOffSaid, _castsOffSaid;
    private static int _blocksMissingSaid;

    /// <summary>Subscribes the hit, death, leave and content handlers, keeps the tick thread's scheduler for the jump, and (a step later, on
    /// the tick thread, as SpellEvents needs) resolves the blocks, tints the beams and subscribes the spell events. Call once from the
    /// mod's OnLoad: <c>CoreSpells.Register(this);</c> A second call replaces the first, so nothing runs twice.</summary>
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
            JumpCasts.Clear();
            JumpStarts.Clear();
        }
        _doorsOffSaid = _castsOffSaid = false;
        _drainsSaid = default;
        _blocksMissingSaid = 0;
        _blocks = CoreBlocks.None;
        _spells = new Dictionary<ItemId, Spell>
        {
            [Item(FireBreathGuid)] = Spell.FireBreath, [Item(FireBreathEternalGuid)] = Spell.FireBreath,
            [Item(IceBeamGuid)] = Spell.IceBeam, [Item(IceBeamEternalGuid)] = Spell.IceBeam,
            [Item(MeteorGuid)] = Spell.Meteor, [Item(MeteorEternalGuid)] = Spell.Meteor,
            [Item(DrainLifeGuid)] = Spell.DrainLife, [Item(DrainLifeEternalGuid)] = Spell.DrainLife,
        };
        Subscribe(() => Events.On<EntityDamagedEvent>(OnDamaged), "the core spells' hits are not reported: no Burning, slow, freeze or Drain Life heal");
        Subscribe(() => Events.On<EntityDeathEvent>(OnDied), "deaths are not reported: what is kept per foe waits for its time to run out");
        Subscribe(() => Events.On<PlayerLeftEvent>(OnLeft), "players leaving are not reported");
        Subscribe(() => Events.On<ContentReadyEvent>(_ => ApplySpellLooks()), "content loads are not reported: the beams are tinted only now");
        mod.Context.Tick.Pre -= FollowBlinks;
        mod.Context.Tick.Pre += FollowBlinks;
        var generation = Interlocked.Increment(ref _generation);
        _scheduler.Post(() =>
        {
            if (generation != Volatile.Read(ref _generation)) return;   // a later Register posts its own
            ApplySpellLooks();   // a world already loaded (a reload); ContentReady does it at each world load
            Subscribe(() => SpellEvents.OnCast(OnCast, int.MinValue), "jump casts are not reported: an eternal jumps as its ammo spell's ring says (else as Blink, 25 m) and no charge comes back");
            Subscribe(() => SpellEvents.OnCastStart(OnCastStart, int.MinValue), "jump cast starts are not reported: no ring, and the aim at the cast's end picks the spot");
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

    /// <summary>The jump spells' items and the freeze status's GUID, from the mod's blocks: kept once all are found, looked up again until
    /// then (<c>Blocks.Find</c> is safe on any thread). Any thread.</summary>
    private static CoreBlocks CurrentBlocks()
    {
        var known = _blocks;
        if (known.Complete) return known;
        try
        {
            var jumpers = new Dictionary<ItemId, (JumpSpell, bool)>();
            foreach (var spell in Jumps)
            {
                var block = Blocks.Find(spell.Block, ModId);
                if (block != null) jumpers[new ItemId(block.Id)] = (spell, false);
                var twin = block is SpellHandle { Eternal: { } t } ? new ItemId(t.Id)
                    : Blocks.Find(spell.Block + "-eternal", ModId) is { } e ? new ItemId(e.Id) : ItemId.None;
                if (!twin.IsNone) jumpers[twin] = (spell, true);
            }
            var freeze = Blocks.Find(FreezeStatus, ModId)?.Guid ?? Guid.Empty;
            var zones = new HashSet<ItemId>();
            foreach (var name in Zones)
            {
                if (Blocks.Find(name, ModId) is not { } zone) continue;
                zones.Add(new ItemId(zone.Id));
                if (zone is SpellHandle { Eternal: { } twin }) zones.Add(new ItemId(twin.Id));
                else if (Blocks.Find(name + "-eternal", ModId) is { } e) zones.Add(new ItemId(e.Id));
            }
            var found = new CoreBlocks(jumpers, freeze, zones);
            if (found.Complete) _blocks = found;
            else if (Interlocked.Exchange(ref _blocksMissingSaid, 1) == 0)
                _log?.Warn($"more-spells: core blocks not all found yet ({jumpers.Count} of {Jumps.Length * 2} jump items, {FreezeStatus} {freeze})");
            return found;
        }
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _blocksMissingSaid, 1) == 0) _log?.Warn($"more-spells: the core blocks: {ex.Message}");
            return known;
        }
    }

    /// <summary>Which core spell an item is (any thread).</summary>
    internal static Spell SpellOf(ItemId item) => !item.IsNone && _spells.TryGetValue(item, out var s) ? s : Spell.None;

    /// <summary>Which jump spell an item is, and whether it is the eternal twin; null for anything else (any thread).</summary>
    internal static (JumpSpell Spell, bool Eternal)? JumpOf(ItemId item) =>
        !item.IsNone && CurrentBlocks().Jumpers.TryGetValue(item, out var j) ? j : null;

    private static void ApplySpellLooks()
    {
        TintBeams();
        // Both items inherit the cast's 25 m ring. Override only our registered Eternal copy.
        // A data-pack alteration runs before the auto-compiled item exists on 32.37.
        try
        {
            const string distance = "equipment.maxDistance";
            if (Content.ItemData.Get("more-spells.blink-eternal") is { } blink &&
                blink.Get(distance).Number != BlinkEternalRange)
                blink.Set(distance, BlinkEternalRange);
        }
        catch (Exception ex) { _log?.Warn($"Eternal Blink cursor kept its base reach. {ex.Message}"); }
    }

    /// <summary>The spells that make a zone (tests/SpellCatalog.cs keeps the list whole).</summary>
    internal static readonly string[] Zones =
    [
        "blade-barrier", "call-lightning", "cloudkill", "earthquake", "faerie-fire", "flaming-sphere", "healing-grove", "ice-storm", "moonbeam",
        "shatter", "slow", "spike-growth", "stinking-cloud", "void-hunger", "wall-of-fire", "warding-circle", "web",
    ];

    /// <summary>Whether an item casts one of the <see cref="Zones"/> (any thread).</summary>
    internal static bool IsZone(ItemId item) => !item.IsNone && CurrentBlocks().Zones.Contains(item);

    // ---------------------------------------------------------------------------------------------------- the beams -----

    /// <summary>Tints each beam spell's copy of the game's beam (<see cref="BeamTints"/>) through the beam VFX's colour parameter, as
    /// the calling mod's layer (Kiln clients get it through the content sync). A failure (no copy yet, a game data build Kiln has no VFX
    /// catalog for, a VFX with no colour) leaves that beam in the game's colour, with a log line; the spell works the same. Tick thread.
    /// </summary>
    internal static int TintBeams()
    {
        var tinted = 0;
        foreach (var (name, rgba) in BeamTints)
        {
            try
            {
                if (Content.Templates.Get(name) is not { } template) continue;   // not registered yet: the world load's ContentReady tints it
                VfxCarried.Tint(template, new Color((byte)rgba, (byte)(rgba >> 8), (byte)(rgba >> 16), (byte)(rgba >> 24)));
                tinted++;
            }
            catch (Exception ex)
            {
                _log?.Warn($"more-spells: {name} keeps the game's colour: {ex.Message}");
            }
        }
        return tinted;
    }

    // -------------------------------------------------------------------------------------------- Blink, Dimension Door -----

    /// <summary>The jump's effect on the caster (Blink, Dimension Door and their eternals: one native, as the game has few slots for
    /// natives; the cast record says which): the jump, a step later on the tick thread.</summary>
    [ImpactNative("Blink")]
    public static bool Blink(EntityId caster)
    {
        if (caster.IsNone || _scheduler is not { } scheduler) return false;
        scheduler.Post(() => JumpNow(caster));
        return true;
    }

    /// <summary>A release (job thread). A zone is dropped where it is cast: the game takes a spell's own launch speed only where that is not 0,
    /// else the staff's 20 m a second, and Kiln before 0.2.0-dev.33.27 wrote 0 for a zone, so it flew off along the aim. Kiln now writes a
    /// millimetre a second itself; holding the cast gives exactly 0, whatever the item says. A jump spell: which one and which version, for
    /// the jump that follows.</summary>
    private static void OnCast(ref SpellCastEvent e)
    {
        if (e.IsCanceled || e.IsNpc) return;
        if (IsZone(e.Spell)) { e.SpeedScale = 0; return; }
        if (JumpOf(e.Spell) is not { } jump) return;
        NoteJumpCast(e.Caster, jump.Spell, jump.Eternal, Environment.TickCount64);
    }

    /// <summary>Start tracking Blink or post the fixed Dimension Door preview to the tick thread.</summary>
    private static void OnCastStart(ref SpellCastStartEvent e)
    {
        if (e.IsCanceled || !e.Caster.IsPlayer || JumpOf(e.Spell) is not { } jump || _scheduler is not { } scheduler) return;
        var caster = e.Caster;
        if (jump.Spell == BlinkJump)
        {
            // The staff already draws a moving ring. A second fixed circle here points at the wrong spot.
            NoteJumpStart(caster, jump.Spell, jump.Eternal, null, Environment.TickCount64);
            return;
        }
        scheduler.Post(() => Mark(caster, jump.Spell, jump.Eternal));
    }

    // Remember the checked ring on the last step before release. The game can clear the cursor
    // when it consumes the last charge. Tick-only queries never run inside the cast callback or lock.
    private static void FollowBlinks(in TickInfo tick)
    {
        var now = Environment.TickCount64;
        List<(EntityId Caster, JumpStart Start)>? active = null;
        lock (Gate)
        {
            foreach (var (caster, start) in JumpStarts)
                if (start.Spell == BlinkJump && now - start.At <= SpotRecordMs && !JumpCasts.ContainsKey(caster))
                    (active ??= []).Add((caster, start));
        }
        if (active == null) return;
        foreach (var (caster, start) in active)
        {
            var aim = GroundAim.At(caster, BlinkJump.RangeOf(start.Eternal));
            TrackBlink(caster, start.At, GroundAim.Marker(aim), now);
        }
    }

    internal static void TrackBlink(EntityId caster, long castStart, WorldPosition? ring, long now)
    {
        lock (Gate)
        {
            if (!JumpStarts.TryGetValue(caster, out var s) || s.Spell != BlinkJump || s.At != castStart
                || JumpCasts.ContainsKey(caster)) return;
            JumpStarts[caster] = s with { Floor = ring, Sampled = now };
        }
    }

    /// <summary>Which jump spell and version <paramref name="caster"/> released last, if it was just now; taken, so it counts once.</summary>
    internal static (JumpSpell Spell, bool Eternal)? TakeJumpCast(EntityId caster, long nowMs)
    {
        lock (Gate)
        {
            if (!JumpCasts.Remove(caster, out var cast) || nowMs - cast.At > CastRecordMs) return null;
            return (cast.Spell, cast.Eternal);
        }
    }

    /// <summary>Records a release as <see cref="OnCast"/> does (and tests).</summary>
    internal static void NoteJumpCast(EntityId caster, JumpSpell spell, bool eternal, long nowMs)
    {
        lock (Gate)
        {
            JumpCasts[caster] = (spell, eternal, nowMs);
            if (spell == BlinkJump && JumpStarts.TryGetValue(caster, out var s) && s.Spell == spell
                && nowMs - s.Sampled > RingFreshMs)
                JumpStarts[caster] = s with { Floor = null };
        }
    }

    /// <summary>A new charge replaces any canceled one. Blink starts without a fixed spot.</summary>
    internal static void NoteJumpStart(EntityId caster, JumpSpell spell, bool eternal, WorldPosition? floor, long nowMs)
    {
        lock (Gate) JumpStarts[caster] = new JumpStart(spell, eternal, floor, nowMs, nowMs);
    }

    /// <summary>The start of the jump cast <paramref name="caster"/> releases now, if it was a cast of the same spell and version and
    /// recent; taken, so it counts once. <paramref name="cast"/> null: which was cast is not known, and any start counts.</summary>
    internal static (JumpSpell Spell, bool Eternal, WorldPosition? Floor)? TakeJumpStart(EntityId caster, (JumpSpell Spell, bool Eternal)? cast,
        long nowMs)
    {
        lock (Gate)
        {
            if (!JumpStarts.Remove(caster, out var s) || nowMs - s.At > SpotRecordMs) return null;
            if (cast is { } c && (c.Spell != s.Spell || c.Eternal != s.Eternal)) return null;
            var stale = s.Spell == BlinkJump && cast == null && nowMs - s.Sampled > RingFreshMs;
            return (s.Spell, s.Eternal, stale ? null : s.Floor);
        }
    }

    /// <summary>What a jump does with its records: the spell, the reach, and the block a failed jump gives back (null: nothing). With no
    /// record of the release (the spell events are off here) the start's record says which; with neither, Blink's short reach and no
    /// charge back: an eternal's caster must never be given an ammo spell.</summary>
    internal static (JumpSpell Spell, double Range, string? Refund) Resolve((JumpSpell Spell, bool Eternal)? cast,
        (JumpSpell Spell, bool Eternal, WorldPosition? Floor)? start)
    {
        var spell = cast?.Spell ?? start?.Spell ?? BlinkJump;
        var eternal = cast?.Eternal ?? start?.Eternal ?? false;
        return (spell, spell.RangeOf(eternal), cast is { Eternal: false } c ? c.Spell.Block : null);
    }

    /// <summary>Tick thread. Either moves the caster (MoveAsync gives the charge back if the move fails) or gives the charge back here:
    /// never both, and at most once. Only a cast known to be an ammo spell gives a charge back.</summary>
    private static void JumpNow(EntityId caster)
    {
        var now = Environment.TickCount64;
        var cast = TakeJumpCast(caster, now);
        var start = TakeJumpStart(caster, cast, now);
        if (cast == null && !_castsOffSaid)
        {
            _castsOffSaid = true;
            _log?.Warn("more-spells: a jump with no cast record: no charge back if it can't jump");
        }
        var (spell, range, refund) = Resolve(cast, start);
        string why;
        try
        {
            if (Players.Find(caster) is not { } player || !Players.IsPlayer(caster))
            {
                _log?.Info($"more-spells: {spell.Name} for {caster}: they left before the jump");
                return;   // nobody to move, and nobody to give a charge to
            }
            // Use the last held Blink cursor, or the fixed Door preview. Revalidate from the current feet.
            if (player.IsDead) why = "they are dead";
            else if ((start?.Floor is { } ringed ? CheckFrom(caster, ringed, range, out var floor) : FindSpot(caster, spell, range, out floor)) is { } no)
                why = no;
            else
            {
                _ = MoveAsync(caster, spell, Up(floor, Lift), refund);
                return;
            }
        }
        catch (Exception ex)
        {
            why = ex.Message;   // nothing moved: the move starts only above
        }
        _log?.Info($"more-spells: {spell.Name} for {caster} stays put: {why}");
        if (refund != null) _ = GiveAsync(caster, refund, 1);
    }

    /// <summary>Dimension Door previews a fixed destination at cast start. Tick thread.</summary>
    private static void Mark(EntityId caster, JumpSpell spell, bool eternal)
    {
        WorldPosition? found = null;
        var range = spell.RangeOf(eternal);
        try
        {
            if (Players.IsPlayer(caster) && Players.Find(caster) is { IsDead: false }
                && FindSpot(caster, spell, range, out var floor) is null)
                found = floor;
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: {spell.Name}'s spot for {caster}: {ex.Message}");
        }
        NoteJumpStart(caster, spell, eternal, found, Environment.TickCount64);
        if (found is not { } at) return;
        try
        {
            // sent to Kiln clients farther out than the reach, so the caster sees a ring 120 m away
            if (Vfx.Available) Vfx.PlayAt(VfxId.Of(BlinkMarker), Up(at, Lift), radius: RingRelay(range));
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: {spell.Name}'s ring for {caster}: {ex.Message}");
        }
    }

    /// <summary>How far from a ring Kiln clients are sent it, for a jump of <paramref name="range"/>.</summary>
    internal static float RingRelay(double range) => (float)Math.Max(DefaultRelay, range + RingRelayMargin);

    /// <summary>The ground a jump of <paramref name="caster"/> lands on, from where they aim now: null and <paramref name="floor"/> when
    /// it can go, else why not. Tick thread.</summary>
    private static string? FindSpot(EntityId caster, JumpSpell spell, double range, out WorldPosition floor)
    {
        floor = default;
        if (World.Position(caster) is not { } feet) return "no position";
        // the aim, from the server's own chest of the caster along the camera's view; the camera only picks the direction
        if (GroundAim.At(caster, range) is not { } aim) return "no aim from the player's game yet";
        if (!aim.OnGround) return "no ground there";
        // Dimension Door: a checked ground cursor or a surface the view meets within the reach; aimed at the sky or past the reach, the ground below the ray's end
        // is no spot the player chose
        if (!GroundAim.Accepts(aim.Kind, spell.NeedsSurface)) return "the aim meets no ground within reach";
        // Keep the cursor's X/Z, including the normal server tolerance. If a voxel-only
        // fallback hits a wall without footing, decline instead of sliding the landing sideways.
        if (spell == BlinkJump)
            return CheckSpot(feet, aim.Position, range, out floor);
        var chest = Up(feet, Chest);
        var spot = aim.Position;
        if (aim.Kind == AimTargetKind.Surface)
        {
            // a wall or a floor it was aimed at: the spot is a little short of it, on the caster's side
            var dir = new Vector3((float)(spot.X - chest.X), (float)(spot.Y - chest.Y), (float)(spot.Z - chest.Z));
            if (dir.LengthSquared() > 1e-6f) spot = Along(spot, Vector3.Normalize(dir), -WallGap);
        }
        return CheckSpot(feet, ClampToReach(feet, spot, range), range, out floor);
    }

    /// <summary>A spot chosen before (the ring's ground), checked again from where <paramref name="caster"/> stands now. Tick thread.</summary>
    private static string? CheckFrom(EntityId caster, WorldPosition ringed, double range, out WorldPosition floor)
    {
        floor = default;
        return World.Position(caster) is not { } feet ? "no position" : CheckSpot(feet, ringed, range, out floor);
    }

    /// <summary>Whether someone standing at <paramref name="feet"/> may blink onto the ground below <paramref name="spot"/>: the ground (not
    /// from inside terrain), the reach, room to stand, and a clear way with the game's closed doors counted. Tick thread.</summary>
    private static string? CheckSpot(WorldPosition feet, WorldPosition spot, double range, out WorldPosition floor)
    {
        floor = default;
        var ground = Queries.GroundBelow(Up(spot, 1), GroundReach);
        if (!ground.Ok) return $"the ground was not read ({ground.Reason})";
        if (ground.Hit is not { } hit) return "no ground there";
        if (hit.Distance <= 0.01) return "the spot is inside terrain";   // a ray that starts inside a voxel hits at once
        if (!InReach(feet, hit.Position, range)) return "too far";
        if (hit.Position.DistanceTo(feet) < MinBlink) return "too close";

        var room = Queries.RaycastVoxels(Up(hit.Position, Feet), Up(hit.Position, Head));
        if (!room.Ok) return $"the room there was not read ({room.Reason})";
        if (room.Hit != null) return "no room to stand there";

        if (Sight(Up(feet, Chest), Up(hit.Position, Chest)) is not { } sight) return "closed doors can't be seen on this game build";
        if (!sight.Ok) return $"the way there was not read ({sight.Reason})";
        if (!sight.Visible) return sight.Door is { } door ? $"{door.DisplayName} is closed" : "something is in the way";
        floor = hit.Position;
        return null;
    }

    /// <summary>The way from the caster's chest to the chest of someone standing on the landing: voxels and the game's closed doors. Both
    /// ends are the server's own positions. Null where Kiln can't see doors: no blink then, as one could pass a closed door.</summary>
    private static VoxelSightResult? Sight(WorldPosition from, WorldPosition to)
    {
        try
        {
            return Queries.VoxelLineOfSightBetween(from, to, new VoxelSightOptions { SeeDoors = true });
        }
        catch (KilnUnavailableException ex)
        {
            if (!_doorsOffSaid) _log?.Warn($"more-spells: the jump can't see closed doors here, so Blink and Dimension Door do not jump: {ex.Message}");
            _doorsOffSaid = true;
            return null;
        }
    }

    private static async Task MoveAsync(EntityId caster, JumpSpell spell, WorldPosition landing, string? refund)
    {
        TeleportResult result;
        // Where they stood: Dimension Door leaves a doorway there (DimensionPortals), and every jump's look starts there (BlinkLooks)
        var door = ReferenceEquals(spell, DoorJump);
        WorldPosition? from = null;
        try { from = Players.PositionOf(caster); }
        catch (Exception ex) { _log?.Info($"more-spells: {spell.Name} for {caster}: {(door ? "no doorway, " : "")}their place can't be read: {ex.Message}"); }
        // The caster's game rushes its view to the landing. Told now: the game moves the body 2-3 steps after this call, so the view is on its
        // way before the landing shows; a move the game refuses ends the rush (BlinkLooks.CancelRush below).
        var rush = from is { } start ? BlinkLooks.Rush(caster, spell, start, landing) : 0u;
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
            _log?.Warn($"more-spells: {spell.Name} for {caster}: {ex.Message}");
            BlinkLooks.CancelRush(caster, rush);
            if (refund != null) await GiveAsync(caster, refund, 1);
            return;
        }
        if (!result.Moved)
        {
            _log?.Info($"more-spells: {spell.Name} for {caster} did not move them ({result.Reason})");
            BlinkLooks.CancelRush(caster, rush);
            if (refund != null) await GiveAsync(caster, refund, 1);
            return;
        }
        SpellSounds.MomentOn(spell.Block, "landing", caster, caster);
        try
        {
            if (Vfx.Available) Vfx.PlayAt(VfxId.Game(spell.Flash), result.Position);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {spell.Name}'s flash for {caster}: {ex.Message}");
        }
        if (from is { } left)
        {
            BlinkLooks.Streak(left, result.Position);   // everyone sees the way they went
            if (door && _scheduler is { } scheduler) scheduler.Post(() => DimensionPortals.Open(caster, left, result.Position));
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

    /// <summary>Whether <paramref name="target"/> may get <paramref name="buff"/> now (at most once in <see cref="ReapplyMs"/>, whoever
    /// casts); counts this one when it may.</summary>
    internal static bool TakeApply(EntityId target, uint buff, long nowMs)
    {
        lock (Gate)
        {
            if (NextApply.TryGetValue((target, buff), out var next) && nowMs < next) return false;
            if (NextApply.Count > PruneAbove)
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
            if (Streaks.Count > PruneAbove)
                foreach (var k in Streaks.Where(kv => nowMs - kv.Value.Last > StreakGapMs).Select(kv => kv.Key).ToList()) Streaks.Remove(k);
            return freeze;
        }
    }

    private static void OnDamaged(EntityDamagedEvent e)
    {
        // the cheap checks first: only a player's hit can be one of these, and a weak spot's hit counts once, on its creature
        if (e.Amount <= 0 || e.OwnerPlayer.IsNone || e.Target != e.RootTarget) return;
        try
        {
            var cause = Abilities.CauseOf(e);
            if (cause.Kind != HitCauseKind.Direct) return;
            var struck = SpellOf(cause.Item);
            if (struck == Spell.None) return;
            // a thing has no life to drain, and nothing in it burns, slows or freezes. Where not even the caster reads as a foe, a game update
            // moved what tells them apart: then everything counts, as in Foes.AFoe
            if (!Foes.IsFoe(e.Target) && Foes.IsFoe(e.OwnerPlayer))
            {
                if (struck == Spell.DrainLife && _drainsSaid.Things < DrainsSaid)
                {
                    _drainsSaid.Things++;
                    _log?.Info($"more-spells: Drain Life took {e.Amount} from {e.Target}, which is no creature: no heal");
                }
                return;
            }
            switch (struck)
            {
                case Spell.DrainLife:
                    if (DrainCaster(cause, e.OwnerPlayer, e.Target) is not { } caster) return;
                    if (!Players.IsPlayer(caster) || Combat.GetHealth(caster) is not { Dead: false }) return;   // a heal would raise the dead
                    var heal = TakeHeal(caster, e.Amount);
                    if (heal > 0)
                    {
                        Combat.Heal(caster, heal);
                        if (_drainsSaid.Foes < DrainsSaid)
                        {
                            _drainsSaid.Foes++;
                            _log?.Info($"more-spells: Drain Life took {e.Amount} from {e.Target}, {(Foes.IsFoe(e.Target) ? "a creature" : "and nothing here reads as a creature")}: {caster} is healed by {heal}");
                        }
                        ShowDrain(caster, Environment.TickCount64);
                    }
                    return;
                case var spell and not Spell.None:
                {
                    var by = cause.OwnerPlayer.IsNone ? e.OwnerPlayer : cause.OwnerPlayer;
                    var foe = e.Target;
                    if (foe.IsNone || foe == by) return;
                    var now = Environment.TickCount64;
                    if (StatusOf(spell) is { } status && TakeApply(foe, status.Buff, now))
                        _ = ApplyAsync(foe, status.Buff, status.For, by);
                    if (spell == Spell.IceBeam && FreezeHit(by, foe, now) && CurrentBlocks().Freeze is var freeze && freeze != Guid.Empty)
                    {
                        SpellSounds.MomentOn("ice-beam", "hit", by, foe);
                        _ = FreezeAsync(foe, freeze, by);
                    }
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
    private static async Task FreezeAsync(EntityId target, Guid freeze, EntityId by)
    {
        try { await Abilities.ApplyBuff(target, freeze, Freeze, by); }
        catch (Exception ex) { _log?.Info($"more-spells: Ice Beam's freeze on {target}: {ex.Message}"); }
    }

    /// <summary>The game's green heal glow on the chest: Drain Life's heal, shown even at full health so a player can see the beam drinks.</summary>
    internal const string DrainGlow = "VFX_Resource_Increase_Health_NoSound";
    /// <summary>At most one glow a caster this often (the beam hits several times a second).</summary>
    internal const long DrainGlowMs = 600;
    // The first few hits of a session in the log, so a player's report shows what healed them and what did not. Only what lost health is
    // named: since 0.3.7 that is no furniture. Tick thread.
    private const int DrainsSaid = 5;
    private static (int Things, int Foes) _drainsSaid;
    // When each caster's last glow played. Under Gate.
    private static readonly Dictionary<EntityId, long> DrainGlows = new();

    /// <summary>Tick thread: the heal glow on <paramref name="caster"/>, at most once every <see cref="DrainGlowMs"/>.</summary>
    private static void ShowDrain(EntityId caster, long now)
    {
        if (!DrainGlowDue(caster, now) || !Vfx.Available) return;
        try { Vfx.PlayOn(VfxId.Game(DrainGlow), caster, Slot.Chest, lifetime: TimeSpan.FromSeconds(1.5)); }
        catch (Exception ex) { _log?.Info($"more-spells: Drain Life's glow on {caster}: {ex.Message}"); }
    }

    /// <summary>Whether <paramref name="caster"/>'s heal glow may play at <paramref name="now"/> (a millisecond clock); notes it if so.</summary>
    internal static bool DrainGlowDue(EntityId caster, long now)
    {
        lock (Gate)
        {
            if (DrainGlows.TryGetValue(caster, out var last) && now - last < DrainGlowMs) return false;
            if (DrainGlows.Count >= 256) DrainGlows.Clear();
            DrainGlows[caster] = now;
            return true;
        }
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

    /// <summary>Drops everything kept for <paramref name="entity"/> as a caster or a foe (the heal's fraction, the buff limiter, the Ice
    /// Beam runs, a jump's cast and spot), so whoever gets the entity id next starts clean. On a death or a leave.</summary>
    internal static void Forget(EntityId entity)
    {
        if (entity.IsNone) return;
        lock (Gate)
        {
            HealLeft.Remove(entity);
            DrainGlows.Remove(entity);
            JumpCasts.Remove(entity);
            JumpStarts.Remove(entity);
            foreach (var k in Streaks.Keys.Where(k => k.Caster == entity || k.Target == entity).ToList()) Streaks.Remove(k);
            foreach (var k in NextApply.Keys.Where(k => k.Target == entity).ToList()) NextApply.Remove(k);
        }
    }

    /// <summary>Whether anything is kept for <paramref name="entity"/> (tests).</summary>
    internal static bool Keeps(EntityId entity)
    {
        lock (Gate)
            return HealLeft.ContainsKey(entity) || JumpCasts.ContainsKey(entity) || JumpStarts.ContainsKey(entity)
                || Streaks.Keys.Any(k => k.Caster == entity || k.Target == entity) || NextApply.Keys.Any(k => k.Target == entity);
    }

    private static void OnDied(EntityDeathEvent e)
    {
        try { Forget(e.Victim); }
        catch (Exception ex) { _log?.Warn($"more-spells: a death: {ex.Message}"); }
    }

    private static void OnLeft(PlayerLeftEvent e)
    {
        try { Forget(e.Player.Entity); }
        catch (Exception ex) { _log?.Warn($"more-spells: a player left: {ex.Message}"); }
    }

    // ------------------------------------------------------------------------------------------------------ shared -----

    /// <summary>Gives a block's item (a charge back) with the game's "+N" popup; with a full bag the rest drops at their feet
    /// (Items.Give alone gives nothing then, and the charge would be lost).</summary>
    private static async Task GiveAsync(EntityId who, string block, int count)
    {
        try
        {
            if (Blocks.Find(block, ModId) is not { } item) return;
            var result = await Items.GiveOrDrop(who, new ItemId(item.Id), count, null, GiveOptions.Notify);
            if (!result.Ok) _log?.Warn($"more-spells: giving {count} {block} to {who}: {result.Reason}");
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: giving {count} {block} to {who}: {ex.Message}");
        }
    }
}
