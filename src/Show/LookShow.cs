// SPDX-License-Identifier: MIT
// The show: what a spell's recipe does that no block can. One timeline for every spell, driven by looks/show.json.
//
// The server tells it two things, both on the tick thread: somebody cast a spell, and a spell struck somebody or the ground. From those it
// lays out what plays when. Nothing here loops by itself: every piece that waits is one entry on one timeline (Timeline.cs, the one the
// sounds use), and an entry plays only while its caster is still here and alive; a world that stops takes the show's entries back (Clear), a
// mod that unloads drops them with the mod's tick handler. A piece that loops is always played with a length.
//
// The maths is free of the game (ILookWorld), so the tests record exactly what a player would get. Places follow tools/looks.py, which films
// the recipes: the caster's hand 0.38 m right, 1.25 up, 0.45 ahead; a hit at 1.05 over the feet; a line to 1.15; "up" and "ahead" from where
// the spell is, turned with the caster.
using System.Numerics;
using Kiln;

namespace MoreSpells;

internal enum LookImpact { Hit, Heal, Buff, Landed }

/// <summary>What the show needs of the server's world. The game is <see cref="GameLookWorld"/>; the tests record it.</summary>
internal interface ILookWorld
{
    /// <summary>Where somebody's feet are; null when they are gone.</summary>
    WorldPosition? Feet(EntityId who);
    /// <summary>The caster is still here and alive.</summary>
    bool Here(EntityId caster);
    /// <summary>There is life to draw out of what <paramref name="caster"/> struck: a creature or a player, not furniture.</summary>
    bool HasLife(EntityId caster, EntityId struck);
    /// <summary>Which way somebody faces, radians about +y (0 = +z), when the game can tell.</summary>
    float? Facing(EntityId who);
    /// <summary>The place the caster aims at within <paramref name="range"/> metres; <paramref name="through"/>: past anybody who stands in
    /// the way.</summary>
    WorldPosition? Aim(EntityId caster, float range, bool through = false);
    /// <summary>Where the caster's view starts (level with them, never behind) and which way it goes, when the game can tell.</summary>
    (WorldPosition From, Vector3 Way)? View(EntityId caster);
    /// <summary>The ground at or under a point, within <paramref name="down"/> metres (null: none). False: the game can't say in this step.</summary>
    bool Ground(WorldPosition from, float down, out WorldPosition? ground);
    void Play(LookPart part, WorldPosition at, Quaternion turn, float scale, TimeSpan? lifetime);
    void PlayOn(LookPart part, EntityId on, Slot slot, float height, TimeSpan lifetime);
    /// <summary>The camera's kick and the breath of colour of <paramref name="spell"/>'s class, to whoever is near <paramref name="at"/>.</summary>
    void Kick(LookSpell spell, WorldPosition at);
    /// <summary>As <see cref="Play"/>, for a piece that may have to move or end before its time. Null: it wasn't played.</summary>
    ILookPiece? Hold(LookPart part, WorldPosition at, Quaternion turn, float scale, TimeSpan lifetime);
    /// <summary>The action somebody is in and when it started, when the game can tell: a beam lasts as long as it does.</summary>
    (uint Sequence, long Started)? ActionOf(EntityId who);
    /// <summary>What <paramref name="caster"/> has called with <paramref name="spell"/> and is there, the newest last.</summary>
    IReadOnlyList<EntityId> Called(EntityId caster, string spell);
}

/// <summary>A piece that is playing and can still be told something.</summary>
internal interface ILookPiece
{
    /// <summary>False: it cannot be moved where it plays, and stays where it is.</summary>
    bool Move(WorldPosition at, Quaternion turn);
    void Stop();
}

internal sealed class LookShow(ILookWorld world, Timeline? timeline = null, Func<long>? clock = null, Action<Exception>? failed = null)
{
    internal const float HandRight = 0.38f, HandUp = 1.25f, HandAhead = 0.45f;
    /// <summary>Over the feet: a hit, the end of a line, what somebody wears.</summary>
    internal const float Body = 1.05f, Chest = 1.15f, WornHeight = 1.0f;
    /// <summary>A release this soon after the last of the same spell by the same caster is the same held stream.</summary>
    internal const int StreamMs = 700;
    internal const int DedupMs = 200, BoltLandsMs = 1000;
    private const float GroundDown = 6, Degrees = MathF.PI / 180;
    /// <summary>A piece that loops and that nothing gave a length.</summary>
    private const float LoopSeconds = 4;

    /// <summary>The game's Meteor bursts this long after its release, where its sound does (the copy reports no landing).</summary>
    internal const int MeteorBurstMs = 500;
    /// <summary>A held beam nobody saw begin ends when it has struck nothing for this long; the longest one is drawn at all.</summary>
    internal const int BeamSilenceMs = 1000, BeamLimitMs = 60_000;
    /// <summary>How far a held beam reaches, in metres (all of ours are copies of the game's one), and how often one that strikes nobody asks
    /// the world how far it gets: in between it goes as far as it did, wherever its caster turns.</summary>
    internal const float BeamReach = 20;
    private const int BeamAskMs = 100;
    /// <summary>A held beam strikes four times a second: somebody it hasn't struck for this long is out of it.</summary>
    private const int BeamOffMs = 600;
    /// <summary>What comes again "every" so often from the ticks of a zone or beam may come this much early, so that a tick a little ahead
    /// of its time doesn't cost a whole beat.</summary>
    private const int EarlyMs = 100;
    /// <summary>How often a held beam's piece arrives in the hand (Drain Life's drops start 0.6 s apart).</summary>
    private const int GiftMs = 600;
    /// <summary>What a cast calls is there within this long, or not at all.</summary>
    internal const int CalledMs = 2000;
    /// <summary>A held line the game had no room for is tried again this much later.</summary>
    private const int BeamRetryMs = 500;
    /// <summary>A piece on a foe that shows longer than this is not laid on them again while it does.</summary>
    private const int LongHitMs = 2500;
    /// <summary>A zone still there this long before its end has lived its life: it may be gone a moment before its last piece is due.
    /// A blow due earlier asks the zone at its own time, as its sound does (SoundDesk.Blows).</summary>
    private const int EndingMs = 150;
    /// <summary>What a moving zone carries goes a tenth faster than the zone, to take up late steps; farther off than this it jumps.</summary>
    private const float CatchUp = 1.1f, LeapMetres = 3;
    /// <summary>What travels stays on the ground under it: how often it asks for that, and how fast it goes up and down, metres a second.</summary>
    private const int FloorAskMs = 200;
    private const float FloorSpeed = 2.5f;
    /// <summary>A carried piece that cannot be moved is played again no more often than this.</summary>
    private const int ReplayMs = 250;
    /// <summary>How many pieces on struck foes may be showing at once, over all casts: the only part of a look that grows with the number
    /// of foes. The game has room for only so many effects and gives a new one none when it is out, so past this a further foe gets no
    /// piece of the show's. What a spell places, throws or draws is never held back.</summary>
    internal const int MostOnFoes = 96;
    /// <summary>How often the show asks the world for the ground in one step. All mods share a small budget of such questions per step, and
    /// the spells' own code needs it (where Blink may land, where Meteor Swarm falls): a piece past this waits for the next step.</summary>
    internal const int AsksAStep = 12;

    private readonly Timeline _timeline = timeline ?? new Timeline();
    private readonly Action<Exception> _failed = failed ?? (ex => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw());
    private long _stepped;
    private readonly Dictionary<(string Moment, string Spell, int Part, EntityId A, EntityId B), long> _last = [];
    private readonly List<(string Piece, WorldPosition At, long Until)> _marks = [];
    private readonly List<long> _onFoes = [];   // when each piece on a struck foe is over
    private long _tidied;
    private int _asked;   // for the ground, in this step
    // what stays only while something else does (a zone's looping pieces, a beam's line): each step it follows, or it is over
    private readonly List<Staying> _staying = [];
    // one owner on the timeline per caster, so that what is still to come of theirs can be taken off it
    private readonly Dictionary<EntityId, object> _lives = [];
    private readonly Dictionary<(string Spell, EntityId Caster), Beam> _beams = [];

    private sealed class Staying(ILookPiece piece)
    {
        internal ILookPiece Piece = piece;
        /// <summary>What was called and has this look (<see cref="Called"/>).</summary>
        internal (EntityId Of, string Piece) On;
        /// <summary>False: it is over.</summary>
        internal Func<Staying, bool> Follow = _ => false;
    }

    /// <summary>One held beam (or breath), for as long as its caster holds it.</summary>
    private sealed class Beam
    {
        /// <summary>The action its caster was in as it began, when the game can tell (standing idle is none): in another one it is let go.
        /// Not when that action started: a held cast goes round in a loop, and one let go and taken up again at once may as well be the same beam.</summary>
        internal uint? Action;
        /// <summary>Its cast was seen: it is there until it is let go, whether it strikes or not.</summary>
        internal bool Cast;
        internal long Ends, Struck, Asked;
        /// <summary>When it last struck something with life in it: only that gives anything back.</summary>
        internal long Fed = long.MinValue / 2;
        internal EntityId Target;
        internal WorldPosition End;
        internal Vector3 Way;
        internal float Far = BeamReach;
    }

    /// <summary>How many pieces are held right now.</summary>
    internal int Holding => _staying.Count;

    /// <summary>Milliseconds: the game's clock, else (in tests) what <see cref="Step"/> has been given.</summary>
    private long Now => clock?.Invoke() ?? _stepped;

    /// <summary>A zone spell whose zone says itself where and when it appeared (<see cref="Zone"/>): its place pieces wait for that.</summary>
    internal Func<LookSpell, bool> Signalled { get; set; } = _ => false;

    /// <summary>Something to do <paramref name="ms"/> milliseconds from now, while <paramref name="caster"/> is here. False from
    /// <paramref name="act"/>: again in the next step.</summary>
    internal void After(int ms, EntityId caster, Func<bool> act)
    {
        if (!_lives.TryGetValue(caster, out var life)) _lives[caster] = life = new object();
        void Do()
        {
            if (world.Here(caster) && !act()) _timeline.At(Now + 1, Do, life);
        }
        _timeline.At(Now + Math.Max(ms, 0), Do, life);
    }

    /// <summary><paramref name="who"/> died or left: nothing that was still to come of their spells happens, also if they are back by
    /// then. The sounds say when (SpellSounds.Gone), so that a late blow is seen exactly when it is heard.</summary>
    internal void Gone(EntityId who)
    {
        if (_lives.Remove(who, out var life)) _timeline.Cancel(life);
        foreach (var key in _beams.Keys.Where(k => k.Caster == who).ToList())
            if (_beams.Remove(key, out var beam)) beam.Ends = 0;
    }

    /// <summary>Each server step (<paramref name="ms"/>: the time since the last, where there is no clock).</summary>
    internal void Step(long ms = 0)
    {
        _stepped += Math.Max(ms, 0);
        _asked = 0;
        _timeline.Run(Now, _failed);
        for (var i = _staying.Count - 1; i >= 0; i--)
        {
            var stays = _staying[i];
            var on = false;
            try { on = stays.Follow(stays); }
            catch (Exception ex) { _failed(ex); }
            if (on) continue;
            stays.Piece.Stop();
            _staying.RemoveAt(i);
        }
        if (Now - _tidied > 10_000) Tidy();
    }

    /// <summary>The world is gone: nothing that waits may play, and nothing that is held stays.</summary>
    internal void Clear()
    {
        foreach (var life in _lives.Values) _timeline.Cancel(life);
        _lives.Clear();
        foreach (var stays in _staying) stays.Piece.Stop();
        _staying.Clear();
        _beams.Clear();
        _last.Clear();
        _marks.Clear();
        _onFoes.Clear();
    }

    private void Tidy()
    {
        _tidied = Now;
        foreach (var old in _last.Where(l => Now - l.Value > 60_000).Select(l => l.Key).ToList()) _last.Remove(old);
        _marks.RemoveAll(m => m.Until < Now);
        foreach (var key in _beams.Where(b => Over(b.Key.Caster, b.Value)).Select(b => b.Key).ToList()) _beams.Remove(key);
    }

    private bool Fresh((string, string, int, EntityId, EntityId) key, double window)
    {
        if (_last.TryGetValue(key, out var at) && Now - at < window) return false;
        _last[key] = Now;
        return true;
    }

    // ------------------------------------------------------------------------------------------------------- a cast -----

    /// <summary>Somebody released <paramref name="spell"/>. <paramref name="aim"/> is the way they look, when the game says, and
    /// <paramref name="count"/> how many bolts fly.</summary>
    internal void Cast(LookSpell spell, EntityId caster, Vector3? aim, int count = 1)
    {
        if (world.Feet(caster) is not { } feet) return;
        var yaw = Heading(aim) ?? world.Facing(caster) ?? 0;
        var release = ("release", spell.Name, 0, caster, EntityId.None);
        var stream = _last.TryGetValue(release, out var last) && Now - last < StreamMs;
        _last[release] = Now;

        if (!stream)
            foreach (var part in spell.Cast)
                After(part.At, caster, () =>
                {
                    if (world.Feet(caster) is not { } now) return true;
                    if (part.Unmoved && !part.Line) world.PlayOn(part, caster, Slot.HandR, 0, Held(part, spell));
                    else return Stand(spell, caster, part, Hand(now, yaw), yaw);
                    return true;
                });

        if (Channelled(spell)) Take(spell, caster, aim, cast: true);
        if (AtOnce(spell) is var (reach, through))
        {
            var end = End(caster, Hand(feet, yaw), aim is { } way && way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : Forward(yaw), reach, through);
            foreach (var part in Rays(spell, count)) After(part.At, caster, () => { Line(spell, caster, part, end); return true; });
        }

        if (Raises(spell)) return;   // where the allies get up, not here (Raised)

        // a spell on the caster alone: what it leaves worn (and no block or code of a status attaches) is on them
        if (spell.Delivery == "self" && !stream)
            foreach (var part in spell.Wear) Worn(spell, caster, caster, part);

        if (spell.Delivery == "zone" && Signalled(spell)) return;   // as the zone appears (Zone)

        // where the spell happens: the aimed place, else at the caster
        WorldPosition? there = spell.Aim > 0 ? world.Aim(caster, spell.Aim) : feet;
        if (there is not { } anchor) return;
        if (spell.Ahead != 0) anchor = Plus(anchor, Forward(yaw) * spell.Ahead);
        // what is called to stand there wears it (Spiritual Weapon's totem, which never walks)
        if (spell.Delivery == "summon" && !stream)
            foreach (var part in spell.Wear)
                if (part.Seconds <= 0) Called(spell, caster, part with { Up = part.Up + WornHeight }, anchor, yaw);
                else After(part.At, caster, () => Stand(spell, caster, part with { Up = part.Up + WornHeight }, anchor, yaw, ground: true));
        Places(spell, caster, anchor, Hand(feet, yaw), yaw, stream, zone: null);
    }

    /// <summary>A look that stays with what was called (Spiritual Weapon's blade on its totem) for as long as that is there. It stands upright over
    /// the ground ahead of the caster: Kiln puts the called thing itself along the caster's view, so it hangs higher or lower and leans as they
    /// look up or down, and a look on it would too.</summary>
    private void Called(LookSpell spell, EntityId caster, LookPart part, WorldPosition anchor, float yaw)
    {
        var late = Now + part.At + CalledMs;
        After(part.At, caster, () =>
        {
            var its = world.Called(caster, spell.Name).LastOrDefault(c => !_staying.Exists(s => s.On == (c, part.Piece)));
            if (its.IsNone) return Now >= late;
            if (!Spot(part, anchor, yaw, ground: true, out var spot, out var turned)) return false;
            if (spot is not { } at || world.Hold(part, at, Turn(turned, part.Pitch * Degrees), 1, Held(part, spell)) is not { } piece) return true;
            // the look ends by itself when its time is up; until the called thing goes too, no later cast may take it for its own
            _staying.Add(new Staying(piece) { On = (its, part.Piece), Follow = _ => world.Feet(its) != null });
            return true;
        });
    }

    /// <summary>The bolts that are there at once, as they are let go, from the hand to where they end, whether they strike or not: how far
    /// they reach (their blocks' range) and whether they go on through a foe. Any other bolt's line comes as it strikes.</summary>
    internal static (float Reach, bool Through)? AtOnce(LookSpell spell) => spell.Name switch
    {
        "lightning-bolt" => (30, true),
        "thorn-lash" => (20, false),
        "scorching-ray" => (32, false),   // its three lines are the recipe's, one for each ray
        "disintegrate" => (50, false),    // nothing else of it is seen on its way
        _ => null,
    };

    /// <summary>The lines of a bolt that is there at once: the recipe's, and one more for each ray a perk adds to a fan (Scorching Ray's two).
    /// Kiln sends the extra ones out in pairs, right and left, each pair as much farther out as the first; so do their lines.</summary>
    internal static IEnumerable<LookPart> Rays(LookSpell spell, int count)
    {
        foreach (var part in spell.Trace) yield return part;
        var drawn = spell.Trace.Count;
        if (drawn == 0 || spell.Trace.MaxBy(t => MathF.Abs(t.Yaw)) is not { Yaw: not 0 } outer) yield break;   // one bolt, however many lines draw it
        for (var i = drawn; i < count; i++)
            yield return outer with { Yaw = MathF.Abs(outer.Yaw) * ((i + 1) / 2) * (i % 2 == 0 ? -1 : 1), At = spell.Trace[i % drawn].At + 85 };
    }

    /// <summary>Where a bolt let go toward <paramref name="way"/> ends: at what the caster aims at, else as far as it reaches. Where the view
    /// meets nothing the game names the ground below the view's end instead, which isn't on the bolt's way.</summary>
    private WorldPosition End(EntityId caster, WorldPosition hand, Vector3 way, float reach, bool through)
    {
        if (world.Aim(caster, reach, through) is { } aimed)
        {
            var to = Minus(aimed, hand);
            var along = Vector3.Dot(to, way);
            if (along > 0 && (to - way * along).Length() < 2) return aimed;
        }
        return Plus(hand, way * reach);
    }

    /// <summary><paramref name="caster"/>'s spell has its zone, <paramref name="zone"/>, at <paramref name="at"/>: what it places is there.
    /// The zone's marks along its way start here too.</summary>
    internal void Zone(LookSpell spell, EntityId caster, EntityId zone, WorldPosition at)
    {
        if (world.Feet(caster) is not { } feet) return;
        var yaw = Heading(Minus(at, feet)) ?? world.Facing(caster) ?? 0;
        Places(spell, caster, at, Hand(feet, yaw), yaw, stream: false, zone);
        for (var i = 0; i < spell.Land.Count; i++)
            if (spell.Land[i].Every > 0) Trail(spell, caster, zone, spell.Land[i], i, at, yaw);
    }

    /// <summary>What a spell places at <paramref name="anchor"/>, and the kick that comes with its cast. <paramref name="zone"/>: the zone
    /// that said it is there, which what is placed lives and moves with.</summary>
    private void Places(LookSpell spell, EntityId caster, WorldPosition anchor, WorldPosition hand, float yaw, bool stream, EntityId? zone)
    {
        for (var i = 0; i < spell.Place.Count; i++)
        {
            var part = spell.Place[i];
            if (part.Every > 0 && Channelled(spell)) continue;   // breathed for as long as it is held (Take)
            // a held stream plays a piece again only as its last play fades
            if (!Fresh(("place", spell.Name, i, caster, EntityId.None), stream ? 800 * Math.Max(part.Seconds, 1) : 0)) continue;
            // out of a cone comes from the hand; what stands on the ground stands at the feet
            var from = spell.Delivery == "cone" && !part.Low && !part.Flat ? hand : anchor;
            // a zone made ahead of its caster is already there when it says so: what travels with it starts where it is
            if (zone is { } its && (part.Moves == null || part.Seconds <= 0)) InZone(spell, caster, its, part, anchor, yaw);
            else if (part.Moves is { } moves) Travel(spell, caster, part, (moves.Speed, zone == null ? moves.Ahead : 0), anchor, yaw, zone);
            else
                foreach (var at in Times(part, spell.Seconds)) After(at, caster, () => Stand(spell, caster, part, from, yaw));
        }
        // a copy of the game's spell reports no landing to kick at, so its kick is the cast's
        if (spell.Kick != null && (spell.Kick == "cast" || spell.Delivery == "copy") && !Drives(spell) && !stream)
            foreach (var blow in spell.Blows)
            {
                bool Kick() { world.Kick(spell, anchor); return true; }
                if (zone is { } its) InLife(spell, caster, its, blow, Kick);
                else After(blow + (spell.Name == "meteor" ? MeteorBurstMs : 0), caster, Kick);
            }
    }

    /// <summary>As <see cref="After"/>, for what a zone brings <paramref name="at"/> ms into its life: nothing, once it has ended early.</summary>
    private void InLife(LookSpell spell, EntityId caster, EntityId zone, int at, Func<bool> act)
    {
        var ask = Math.Clamp((int)(spell.Seconds * 1000) - EndingMs, 0, Math.Max(at, 0));
        if (ask >= at)
        {
            After(at, caster, () => at > 0 && world.Feet(zone) == null || act());
            return;
        }
        var lived = false;
        After(ask, caster, () => { lived = world.Feet(zone) != null; return true; });
        After(at, caster, () => !lived || act());
    }

    /// <summary>A piece of a zone that says where it is. It plays only while the zone is there; one that loops goes along with it and ends
    /// with it.
    /// A moving zone only jumps, a step at a time (Flaming Sphere: a metre each quarter second): what it carries goes to where it was
    /// last put at the zone's own speed, turned the way it goes. So it is seen moving, is never ahead of where the zone hurts, at most a
    /// step behind, and ends where the zone stands.</summary>
    private void InZone(LookSpell spell, EntityId caster, EntityId zone, LookPart part, WorldPosition spawned, float yaw)
    {
        var ends = Now + (long)(spell.Seconds * 1000);
        foreach (var at in Times(part, spell.Seconds))
            InLife(spell, caster, zone, at, () =>
            {
                var there = world.Feet(zone);
                var here = there ?? spawned;
                if (part.Seconds > 0) return Stand(spell, caster, part, here, yaw);
                if (there == null) return true;
                // a zone made ahead of its caster hangs at the height of their hand, and one that travels keeps the height it began at
                var rides = part.Moves != null;
                if (!Spot(part, here, yaw, ground: rides, out var spot, out var turned)) return false;
                if (spot is not { } placed) return true;
                var until = part.For > 0 ? Math.Min(Now + part.For, ends) : ends;
                if (until <= Now) return true;
                var turn = Turn(turned, part.Pitch * Degrees);
                if (world.Hold(part, placed, turn, 1, TimeSpan.FromMilliseconds(until - Now)) is not { } piece) return true;
                var off = Minus(placed, here);
                WorldPosition shown = placed, drawn = placed;   // where it should be by now, and where its playing effect is
                var speed = part.Moves?.Speed ?? 0;
                long stepped = Now, replayed = Now, asked = Now;
                var (floor, under) = (placed.Y, here);          // how high it rides, and where that was asked
                _staying.Add(new Staying(piece)
                {
                    Follow = stays =>
                    {
                        if (Now >= until || world.Feet(zone) is not { } now) return false;
                        var goal = Plus(now, off);
                        var passed = (Now - stepped) / 1000f;
                        var reach = speed * CatchUp * passed;
                        stepped = Now;
                        if (rides)
                        {
                            if (Now - asked >= FloorAskMs && Level(now, under) > 0.15 && _asked < AsksAStep)
                            {
                                _asked++;
                                asked = Now;
                                if (world.Ground(Plus(now, new Vector3(0, 1.5f, 0)), GroundDown, out var ground))
                                {
                                    under = now;
                                    if (ground is { } g) floor = g.Y + part.Up;
                                }
                            }
                            // up and down at a pace of its own: a step of the ground is ridden over, not jumped
                            var pace = Math.Max(FloorSpeed, speed * CatchUp) * passed;   // as fast as the zone, on any slope
                            var climb = Math.Clamp(floor - shown.Y, -pace, pace);
                            shown = new WorldPosition(shown.X, shown.Y + climb, shown.Z);
                            goal = new WorldPosition(goal.X, shown.Y, goal.Z);
                        }
                        var away = shown.DistanceTo(goal);
                        if (away >= 0.005)
                        {
                            var next = speed <= 0 || away <= reach || away > LeapMetres ? goal : Plus(shown, Minus(goal, shown) * (float)(reach / away));
                            if (speed > 0 && Heading(Minus(next, shown)) is { } going) turn = Turn(going + part.Yaw * Degrees, part.Pitch * Degrees);
                            shown = next;
                        }
                        if (drawn.DistanceTo(shown) < 0.005) return true;
                        if (stays.Piece.Move(shown, turn))
                        {
                            drawn = shown;
                            return true;
                        }
                        // where a playing effect cannot be moved, it is played again where it is by then
                        if (Now - replayed < ReplayMs || world.Hold(part, shown, turn, 1, TimeSpan.FromMilliseconds(until - Now)) is not { } anew)
                            return true;
                        (replayed, drawn) = (Now, shown);
                        stays.Piece.Stop();
                        stays.Piece = anew;
                        return true;
                    },
                });
                return true;
            });
    }

    /// <summary>A piece that goes along with a zone that travels: played again where the zone is by then, each play as the last one fades.</summary>
    private void Travel(LookSpell spell, EntityId caster, LookPart part, (float Speed, float Ahead) moves, WorldPosition from, float yaw, EntityId? zone)
    {
        var step = part.Every > 0 ? part.Every : part.Seconds > 0 ? Math.Max((int)(part.Seconds * 700), 250) : 1000;
        // a piece that loops has to be told when to stop, or every step would add one more for the whole zone
        var one = part.Seconds > 0 ? part : part with { For = step + 250 };
        for (var at = part.At; at < Math.Max(spell.Seconds * 1000, part.At + 1); at += step)
        {
            var spot = Plus(from, Forward(yaw) * (moves.Ahead + moves.Speed * at / 1000f));
            bool Show() => Stand(spell, caster, one, spot, yaw, ground: true);
            if (zone is { } its) InLife(spell, caster, its, at, Show);
            else After(at, caster, Show);
        }
    }

    // ------------------------------------------------------------------------------------ what the spells' own code flies -----

    /// <summary>The spell's own code throws it from the sky (Meteor Swarm): it says when each one lands (<see cref="Landed"/>).</summary>
    internal static bool Drives(LookSpell spell) => spell.Fly.Count > 0 && spell.Delivery != "projectile";
    /// <summary>The spell's own code says whom it raised (<see cref="Raised"/>): its look is there, not at the caster.</summary>
    internal static bool Raises(LookSpell spell) => spell.Name == "resurrection";
    /// <summary>The spell's own code puts its "wear" on the caster (Blade Barrier's ring of swords): nobody it strikes wears it.</summary>
    internal static bool Rings(LookSpell spell) => spell.Name == "blade-barrier";

    /// <summary>The parts of one blow of several: "nth" names a blow, and after the highest number named they start again from the first.</summary>
    internal static IEnumerable<LookPart> Nth(IReadOnlyList<LookPart> parts, int i)
    {
        var most = 0;
        foreach (var part in parts) most = Math.Max(most, part.Nth);
        return parts.Where(p => p.Nth == 0 || (most > 0 && p.Nth == i % most + 1));
    }

    /// <summary>Blow <paramref name="i"/> (0 the first) of a spell its own code flies came down at <paramref name="spot"/>.</summary>
    internal void Landed(LookSpell spell, EntityId caster, WorldPosition spot, int i)
    {
        var yaw = world.Feet(caster) is { } feet ? Heading(Minus(spot, feet)) ?? 0 : 0;
        if (spell.Kick != null) After(0, caster, () => { world.Kick(spell, spot); return true; });
        foreach (var part in Nth(spell.Land, i))
            foreach (var at in Times(part, 0))
                After(at, caster, () => Stand(spell, caster, part, spot, yaw));
    }

    /// <summary><paramref name="ally"/> gets up by <paramref name="caster"/>'s spell: what the recipe places and what it does to them, there.</summary>
    internal void Raised(LookSpell spell, EntityId caster, EntityId ally)
    {
        if (world.Feet(ally) is not { } feet) return;
        var yaw = world.Facing(ally) ?? 0;
        foreach (var part in spell.Place.Concat(spell.Land))
            After(part.At, caster, () => Stand(spell, caster, part, feet, yaw));
        foreach (var part in spell.Hit)
            After(part.At, caster, () => Stand(spell, caster, part, part.Low || part.Flat ? feet : Plus(feet, new Vector3(0, Body, 0)), yaw));
        foreach (var part in spell.Wear) Worn(spell, caster, ally, part);
        if (spell.Kick != null)
            foreach (var blow in spell.Blows) After(blow, caster, () => { world.Kick(spell, feet); return true; });
    }

    /// <summary>A blow of <paramref name="caster"/>'s own landed on <paramref name="target"/> while a status of the spell was on: the game
    /// reports no spell impact for it, so the status's effect says so.</summary>
    internal void Struck(LookSpell spell, EntityId caster, EntityId target)
    {
        if (world.Feet(caster) is not { } feet || world.Feet(target) is not { } struck) return;
        var yaw = Heading(Minus(struck, feet)) ?? world.Facing(caster) ?? 0;
        for (var i = 0; i < spell.Hit.Count; i++)
        {
            var part = spell.Hit[i];
            if (!Fresh(("strike", spell.Name, i, caster, target), DedupMs) || !Room(part, spell, part.At)) continue;
            var on = part.Low || part.Flat ? struck : Plus(struck, new Vector3(0, Body, 0));
            After(part.At, caster, () => Stand(spell, caster, part, on, yaw));
        }
    }

    /// <summary>A blow of <paramref name="caster"/>'s that a block's effect struck at <paramref name="end"/> (Shape Earth's dig): the line
    /// from the hand to it, which no spell impact brings.</summary>
    internal void Reached(LookSpell spell, EntityId caster, WorldPosition end) => Draw(spell, caster, caster, EntityId.None, end);

    private void Worn(LookSpell spell, EntityId caster, EntityId wearer, LookPart part)
    {
        var life = Held(part, spell);
        After(part.At, caster, () =>
        {
            if (world.Feet(wearer) != null) world.PlayOn(part, wearer, Slot.Root, WornHeight + part.Up, life);
            return true;
        });
    }

    /// <summary>When a part plays, in milliseconds after its moment: once, or with "every" again and again while its place lasts.</summary>
    internal static IEnumerable<int> Times(LookPart part, float seconds)
    {
        yield return part.At;
        if (part.Every <= 0) yield break;
        for (var at = part.At + part.Every; at < seconds * 1000; at += part.Every) yield return at;
    }

    // ----------------------------------------------------------------------------------------------------- an impact -----

    /// <summary>A spell of <paramref name="caster"/> struck <paramref name="target"/> (none: the ground, at <paramref name="position"/>).
    /// <paramref name="delivery"/> is the bolt, beam or zone that did.</summary>
    internal void Impact(LookSpell spell, LookImpact kind, EntityId caster, EntityId delivery, EntityId target, WorldPosition position)
    {
        if (Drives(spell)) return;   // its own code says where it lands
        if (world.Feet(caster) is not { } feet) return;
        WorldPosition struck = kind == LookImpact.Landed ? position
            : target.IsNone ? position : world.Feet(target) ?? position;
        if (struck == default) return;   // a status reports no place, and whom it was put on is gone
        var yaw = Heading(Minus(struck, feet)) ?? world.Facing(caster) ?? 0;
        var bolt = spell.Delivery == "projectile";

        if (spell.Trace.Count > 0 && kind != LookImpact.Buff && spell.Delivery != "self" && AtOnce(spell) == null)
            Draw(spell, caster, delivery, bolt || kind == LookImpact.Landed ? EntityId.None : target,   // a bolt has one line, to where it stops
                kind == LookImpact.Landed ? struck : Plus(struck, new Vector3(0, Chest, 0)));

        // a held beam strikes four times a second: what it does only after a while (Ice Beam's freeze) comes once, and only if it is still
        // on them then
        var beam = spell.Delivery == "copy" && kind is LookImpact.Landed or LookImpact.Hit;
        var strikes = ("beam", spell.Name, 0, delivery, target);
        bool On() => _last.TryGetValue(strikes, out var at) && Now - at <= BeamOffMs;
        var began = !On();
        if (beam) _last[strikes] = Now;

        var shakes = spell.Kick == "land" && spell.Delivery != "copy";
        if ((spell.Land.Count > 0 || shakes) && kind is LookImpact.Landed or LookImpact.Hit
            && Fresh(("land", spell.Name, 0, delivery, bolt ? EntityId.None : target), bolt ? BoltLandsMs : DedupMs))
        {
            if (shakes) After(0, caster, () => { world.Kick(spell, struck); return true; });
            foreach (var part in spell.Land)
            {
                if (part.Every > 0 || AtHand(spell, part)) continue;
                if (!beam || part.At <= BeamOffMs) After(part.At, caster, () => Stand(spell, caster, part, struck, yaw));
                else if (began && !target.IsNone)
                    After(part.At, caster, () => !On() || Stand(spell, caster, part, world.Feet(target) ?? struck, yaw));
            }
        }

        // what lands again and again is dropped on its own beat, however many foes a tick touches
        if (kind is LookImpact.Landed or LookImpact.Hit)
            for (var i = 0; i < spell.Land.Count; i++)
            {
                var part = spell.Land[i];
                if (part.Every <= 0) continue;
                if (spell.Delivery == "zone") Trail(spell, caster, delivery, part, i, struck, yaw);
                else if (Fresh(("beat", spell.Name, i, delivery, EntityId.None), part.Every - EarlyMs))
                    After(part.At, caster, () => Stand(spell, caster, part, struck, yaw));
            }

        if (kind == LookImpact.Landed || target.IsNone) return;
        if (spell.Delivery == "self") return;   // nothing strikes but the cast itself, which has played it all

        var waited = spell.Wave is { } wave ? Front(wave.Size, wave.Speed, feet.DistanceTo(struck)) : 0;
        for (var i = 0; i < spell.Hit.Count; i++)
        {
            var part = spell.Hit[i];
            // a long one (Web's threads) is not laid on the same foe again while it still shows, however often the zone strikes
            var shows = part.Seconds > 0 || part.For > 0 ? Held(part, spell).TotalMilliseconds : 0;
            // the rays of one fan strike together: the recipe's flames are for all of them
            var by = AtOnce(spell) != null ? caster : delivery;
            if (!Fresh(("hit", spell.Name, i, by, target), part.Every > 0 ? part.Every - EarlyMs : shows > LongHitMs ? shows - DedupMs : DedupMs)) continue;
            if (!Room(part, spell, part.At + waited)) continue;
            var on = part.Low || part.Flat ? struck : Plus(struck, new Vector3(0, Body, 0));
            After(part.At + waited, caster, () => beam && part.At > 0 && !On() || Stand(spell, caster, part, on, yaw));
        }

        for (var i = 0; !Rings(spell) && i < spell.Wear.Count; i++)
        {
            var part = spell.Wear[i];
            if (!Fresh(("wear", spell.Name, i, target, EntityId.None), Held(part, spell).TotalMilliseconds - DedupMs)) continue;
            if (Room(part, spell, part.At)) Worn(spell, caster, target, part);
        }
    }

    /// <summary>Whether one more piece may go on a struck foe; it is counted until it is over.</summary>
    private bool Room(LookPart part, LookSpell spell, int wait)
    {
        _onFoes.RemoveAll(end => end <= Now);
        if (_onFoes.Count >= MostOnFoes) return false;
        _onFoes.Add(Now + wait + (long)Held(part, spell).TotalMilliseconds);
        return true;
    }

    /// <summary>Marks a zone leaves along its way (Flaming Sphere's fire). The game tells a mod of the zone only as it strikes, so the trail
    /// starts with the first foe it touches and then follows the zone itself until its time is up.</summary>
    private void Trail(LookSpell spell, EntityId caster, EntityId delivery, LookPart part, int index, WorldPosition first, float yaw)
    {
        var end = (_last.TryGetValue(("release", spell.Name, 0, caster, EntityId.None), out var cast) ? cast : Now) + (long)(spell.Seconds * 1000);
        if (!Fresh(("trail", spell.Name, index, delivery, EntityId.None), Math.Max(end - Now, 1))) return;
        var one = part.Seconds > 0 ? part : part with { For = part.Every };
        void Drop(WorldPosition spot, int wait) => After(wait, caster, () =>
        {
            if (!Stand(spell, caster, one, spot, yaw, ground: true)) return false;
            if (Now + one.Every < end)
                After(one.Every, caster, () =>
                {
                    if (world.Feet(delivery) is { } here) Drop(here, 0);   // gone with the zone
                    return true;
                });
            return true;
        });
        Drop(first, part.At);
    }

    private void Draw(LookSpell spell, EntityId caster, EntityId delivery, EntityId target, WorldPosition end)
    {
        if (Channelled(spell))
        {
            // the last blow of one just let go does not light it again
            if (_beams.TryGetValue((spell.Name, caster), out var gone) && gone.Cast && Over(caster, gone) && Now - gone.Ends < BeamSilenceMs) return;
            var beam = Take(spell, caster, null, cast: false);
            (beam.Target, beam.End, beam.Struck) = (target, end, Now);
            if (world.HasLife(caster, target)) beam.Fed = Now;
            return;
        }
        for (var i = 0; i < spell.Trace.Count; i++)
        {
            var part = spell.Trace[i];
            // what strikes again and again has its line again as the last one fades, or at the recipe's "every"
            var again = part.Every > 0 ? part.Every - EarlyMs : 800 * Math.Max(part.Seconds, 0.25f);
            if (!Fresh(("trace", spell.Name, i, delivery, target), again)) continue;
            After(part.At, caster, () => { Line(spell, caster, part, end); return true; });
        }
    }

    // ------------------------------------------------------------------------------------------------------ playing -----

    /// <summary>A part at <paramref name="origin"/>, set ahead and up as it says and turned with the caster.</summary>
    private bool Stand(LookSpell spell, EntityId caster, LookPart part, WorldPosition origin, float yaw, bool ground = false)
    {
        if (!Spot(part, origin, yaw, ground, out var spot, out var turned)) return false;
        if (spot is not { } at || part.Flat && !Mark(part, at)) return true;
        var lifetime = part.For > 0 || part.Seconds <= 0 ? Held(part, spell) : (TimeSpan?)null;
        world.Play(part, at, Turn(turned, part.Pitch * Degrees), part.Line ? (part.Long > 0 ? part.Long : 10) / 10 : 1, lifetime);
        return true;
    }

    /// <summary>Where a part set ahead, aside and up from <paramref name="origin"/> is (null: nowhere it can be). False: the game can't
    /// say in this step.</summary>
    private bool Spot(LookPart part, WorldPosition origin, float yaw, bool ground, out WorldPosition? spot, out float turned)
    {
        spot = null;
        turned = yaw + part.Yaw * Degrees;
        var at = Plus(origin, Forward(turned) * part.Ahead + Right(yaw) * part.Side);
        // a piece set to a side has a spot of its own, on its own ground
        if (part.Low || part.Flat || part.Side != 0 || ground)
        {
            if (_asked >= AsksAStep) return false;
            _asked++;
            if (!world.Ground(Plus(at, new Vector3(0, 1.5f, 0)), GroundDown, out var under)) return false;
            if (under is { } floor) at = new WorldPosition(at.X, floor.Y, at.Z);
            else if (part.Flat) return true;   // a mark with no ground to lie on
        }
        spot = Plus(at, new Vector3(0, part.Up, 0));
        return true;
    }

    /// <summary>A mark isn't laid twice on the same spot while the first one still shows: a stream of darts leaves one scorch.</summary>
    private bool Mark(LookPart part, WorldPosition at)
    {
        var near = Math.Max(0.8, part.Size ?? 1);
        if (_marks.Any(m => m.Until > Now && m.Piece == part.Piece && m.At.DistanceTo(at) < near)) return false;
        if (_marks.Count > 200) _marks.RemoveRange(0, 100);
        _marks.Add((part.Piece, at, Now + (long)(500 * Math.Max(part.Seconds, 1))));
        return true;
    }

    /// <summary>A line piece from the caster's hand to <paramref name="end"/>.</summary>
    private void Line(LookSpell spell, EntityId caster, LookPart part, WorldPosition end)
    {
        if (Aimed(caster, part, end) is not var (from, turn, length)) return;
        var lifetime = part.For > 0 || part.Seconds <= 0 ? Held(part, spell) : (TimeSpan?)null;
        world.Play(part, from, turn, length / 10, lifetime);
    }

    /// <summary>How a line piece lies from the caster's hand to <paramref name="end"/>, and how long it is.</summary>
    private (WorldPosition From, Quaternion Turn, float Length)? Aimed(EntityId caster, LookPart part, WorldPosition end)
    {
        if (world.Feet(caster) is not { } feet) return null;
        var toward = Heading(Minus(end, feet)) ?? world.Facing(caster) ?? 0;
        var from = Plus(Hand(feet, toward), Forward(toward) * part.Ahead + new Vector3(0, part.Up, 0));
        var d = Minus(end, from);
        var flat = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        if (d.Length() < 0.05f) return null;
        var turn = Turn(MathF.Atan2(d.X, d.Z) + part.Yaw * Degrees, MathF.Atan2(d.Y, flat) + part.Pitch * Degrees);
        return (from, turn, part.Long > 0 ? part.Long : d.Length());
    }

    /// <summary>A "cast-" piece belongs in the caster's hand: where a held beam's "land" names one (Drain Life), it is what comes back
    /// along the beam, not something that lands on the foe.</summary>
    private static bool AtHand(LookSpell spell, LookPart part) => spell.Delivery != "projectile" && part.Piece.StartsWith("cast-", StringComparison.Ordinal)
        && spell.Trace.Any(Loops);

    private static bool Loops(LookPart part) => part.Line && part.Seconds <= 0 && part.For <= 0;

    // --------------------------------------------------------------------------------------------------- what is held -----

    /// <summary>A copy of the game's spell that is held (Fire Breath, Ice Beam, Drain Life): its recipe has a line, or something it breathes
    /// again and again. Its look begins with the cast and lasts until it is let go, also where it meets nobody.</summary>
    internal static bool Channelled(LookSpell spell) => spell.Delivery == "copy" && (spell.Trace.Count > 0 || spell.Place.Any(p => p.Every > 0));

    /// <summary>The beam <paramref name="caster"/> holds: the one that is there, else a new one, with its lines and what it breathes.</summary>
    private Beam Take(LookSpell spell, EntityId caster, Vector3? aim, bool cast)
    {
        var key = (spell.Name, caster);
        if (_beams.TryGetValue(key, out var held) && !Over(caster, held))
        {
            held.Cast |= cast;
            return held;
        }
        var beam = _beams[key] = new Beam
        {
            Action = world.ActionOf(caster) is { Sequence: not 0 } action ? action.Sequence : null, Cast = cast,
            Struck = Now, Ends = Now + BeamLimitMs, Asked = Now - BeamAskMs,
            Way = aim is { } way && way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : Forward(world.Facing(caster) ?? 0),
        };
        var drawsBack = true;
        foreach (var part in spell.Trace)
            if (Loops(part))
            {
                HoldLine(spell, caster, part, beam, drawsBack);
                drawsBack = false;
            }
            else Again(caster, beam, part.At, part.Every > 0 ? part.Every : (int)(800 * Math.Max(part.Seconds, 0.25f)), () => Line(spell, caster, part, End(caster, beam)));
        foreach (var part in spell.Place)
            if (part.Every > 0) Again(caster, beam, part.At, part.Every, () => Breathe(spell, caster, part, beam));
        return beam;
    }

    /// <summary>Let go: the caster is in another action, or none, or gone. A beam whose cast was not seen, or whose caster's action the game
    /// can't tell, also ends when it has struck nothing for a while. Over once is over for good: the next cast is the same action again.</summary>
    private bool Over(EntityId caster, Beam beam)
    {
        if (Now < beam.Ends && world.Here(caster)
            && (beam.Action == null || world.ActionOf(caster)?.Sequence == beam.Action)
            && (beam.Cast && beam.Action != null || Now - beam.Struck <= BeamSilenceMs)) return false;
        beam.Ends = Math.Min(beam.Ends, Now);
        return true;
    }

    /// <summary>Something a held beam does <paramref name="at"/> ms from now and then every <paramref name="every"/> ms, until it is let go.</summary>
    private void Again(EntityId caster, Beam beam, int at, int every, Action play) => After(at, caster, () =>
    {
        if (Over(caster, beam)) return true;
        play();
        Again(caster, beam, every, every, play);
        return true;
    });

    /// <summary>The caster's view now, else the way they looked as they cast, from their hand.</summary>
    private (WorldPosition From, Vector3 Way) View(EntityId caster, Beam beam)
    {
        if (world.View(caster) is { } view && view.Way.LengthSquared() > 1e-6f)
        {
            beam.Way = Vector3.Normalize(view.Way);
            return (view.From, beam.Way);
        }
        return (world.Feet(caster) is { } feet ? Hand(feet, Heading(beam.Way) ?? 0) : beam.End, beam.Way);
    }

    /// <summary>Where a held beam ends now: at the foe it strikes, else where its caster looks, at the first thing in the way or as far as it
    /// reaches.</summary>
    private WorldPosition End(EntityId caster, Beam beam)
    {
        if (!beam.Target.IsNone && Now - beam.Struck <= (beam.Cast ? BeamOffMs : BeamSilenceMs) && world.Feet(beam.Target) is { } there)
            return Plus(there, new Vector3(0, Chest, 0));
        if (!beam.Cast) return beam.End;
        var (from, way) = View(caster, beam);
        if (Now - beam.Asked >= BeamAskMs)
        {
            beam.Asked = Now;
            if (world.Aim(caster, BeamReach) is { } aimed)
            {
                // where the view meets nothing the game names the ground below its end, which isn't on the way
                var to = Minus(aimed, from);
                var along = Vector3.Dot(to, way);
                beam.Far = along > 0.5f && (to - way * along).Length() < 1.5f ? Math.Min(along, BeamReach) : BeamReach;
            }
        }
        return Plus(from, way * beam.Far);
    }

    /// <summary>One puff of what is breathed: from the hand, the way the caster looks by then, up or down too.</summary>
    private void Breathe(LookSpell spell, EntityId caster, LookPart part, Beam beam)
    {
        if (world.Feet(caster) is not { } feet) return;
        var way = View(caster, beam).Way;
        var yaw = Heading(way) ?? world.Facing(caster) ?? 0;
        Stand(spell, caster, part with { Pitch = part.Pitch + MathF.Asin(Math.Clamp(way.Y, -1, 1)) / Degrees }, Hand(feet, yaw), yaw);
    }

    /// <summary>A held beam's looping line: one for as long as it is held, from the hand to where it ends now.</summary>
    private void HoldLine(LookSpell spell, EntityId caster, LookPart part, Beam beam, bool drawsBack) => After(part.At, caster, () =>
    {
        if (Over(caster, beam)) return true;
        if (Aimed(caster, part, End(caster, beam)) is not var (from, turn, length)
            || world.Hold(part, from, turn, length / 10, TimeSpan.FromMilliseconds(beam.Ends - Now)) is not { } piece)
        {
            After(BeamRetryMs, caster, () => { HoldLine(spell, caster, part with { At = 0 }, beam, drawsBack); return true; });
            return true;
        }
        var (at, way) = (from, turn);
        var (given, played) = (Now, Now);
        _staying.Add(new Staying(piece)
        {
            Follow = stays =>
            {
                if (Over(caster, beam) || Aimed(caster, part, End(caster, beam)) is not var (from, turn, now)) return false;
                // what the beam draws out of a foe arrives in the hand, again and again, the first after it has had the way there. Off a
                // bookshelf nothing does: it heals nobody (CoreSpells), and must not look as if it did
                if (Now - beam.Fed >= BeamOffMs) given = Now;
                else if (drawsBack && Now - given >= GiftMs && world.Feet(caster) is { } feet)
                {
                    given = Now;
                    var yaw = Heading(Minus(End(caster, beam), feet)) ?? 0;
                    foreach (var gift in spell.Land.Where(g => AtHand(spell, g))) Stand(spell, caster, gift, Hand(feet, yaw), yaw);
                }
                // a playing piece keeps its length: a line that has become much longer or shorter is played anew, and so is one that
                // has turned where a playing effect cannot be moved
                if (Math.Abs(now - length) <= Math.Max(0.6f, length * 0.15f) || Now - played < ReplayMs)
                {
                    if (from.DistanceTo(at) <= 0.02 && MathF.Abs(Quaternion.Dot(turn, way)) >= 0.99999f) return true;
                    if (stays.Piece.Move(from, turn))
                    {
                        (at, way) = (from, turn);
                        return true;
                    }
                    if (Now - played < ReplayMs) return true;
                }
                if (world.Hold(part, from, turn, now / 10, TimeSpan.FromMilliseconds(beam.Ends - Now)) is not { } anew) return true;
                stays.Piece.Stop();
                (stays.Piece, length, at, way, played) = (anew, now, from, turn, Now);
                return true;
            },
        });
        return true;
    });

    /// <summary>How long a play that needs a length lasts: the recipe's "for", else one play of the piece, else the spell's place.</summary>
    internal static TimeSpan Held(LookPart part, LookSpell spell) => TimeSpan.FromSeconds(part.For > 0 ? part.For / 1000.0
        : part.Seconds > 0 ? part.Seconds : spell.Seconds > 0 ? spell.Seconds : LoopSeconds);

    // ----------------------------------------------------------------------------------------------------------- maths -----

    /// <summary>When the front of a wave of light (kit-wave-light) is <paramref name="metres"/> out, in milliseconds.</summary>
    internal static int Front(float size, float speed, double metres)
    {
        var share = Math.Clamp(metres / (10 * Math.Max(size, 0.01f)), 0, 0.97);
        return (int)(-Math.Log(1 - share) / (1.3 * Math.Max(speed, 0.01f)) * 1000);
    }

    /// <summary>How far apart two places are on the map.</summary>
    private static double Level(WorldPosition a, WorldPosition b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    internal static float? Heading(Vector3? way) => way is { } v && v.X * v.X + v.Z * v.Z > 1e-6f ? MathF.Atan2(v.X, v.Z) : null;
    internal static Vector3 Forward(float yaw) => new(MathF.Sin(yaw), 0, MathF.Cos(yaw));
    internal static Vector3 Right(float yaw) => new(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
    /// <summary>Yaw about +y, then tilted up by <paramref name="pitch"/> (radians), as tools/looks.py turns a piece.</summary>
    internal static Quaternion Turn(float yaw, float pitch) => Quaternion.CreateFromYawPitchRoll(yaw, -pitch, 0);
    internal static WorldPosition Hand(WorldPosition feet, float yaw) =>
        Plus(feet, Right(yaw) * HandRight + new Vector3(0, HandUp, 0) + Forward(yaw) * HandAhead);
    internal static WorldPosition Plus(WorldPosition p, Vector3 v) => new(p.X + v.X, p.Y + v.Y, p.Z + v.Z);
    internal static Vector3 Minus(WorldPosition a, WorldPosition b) => new((float)(a.X - b.X), (float)(a.Y - b.Y), (float)(a.Z - b.Z));
}
